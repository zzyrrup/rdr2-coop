// Story-mission combat shared with guests. The owner's game still owns the real
// ped (health, death, the mission's kill counter). This only decides who is sent
// first, who a guest may lock onto, when a hit counts as the host's, and which
// brawl to tell the owner about. No game calls.
using System;

namespace RDR2Coop.Net
{
    public static class MissionCombat
    {
        // Mission cast and a story script's own people go out before townsfolk, so a
        // full snapshot doesn't drop the enemies the guest is fighting.
        public static bool SendFirst(bool storyMission, bool mapped, bool missionHuman, bool cutscenePart, bool fighting = false) =>
            mapped || cutscenePart || fighting || (storyMission && missionHuman);

        // Lock-on and the hostile copy group. A mapped ally is never one of these
        // (friendly fire fails the mission). A mapped enemy is, even before they
        // hate the host. Anyone already fighting is. A story ped the map doesn't
        // name is only when the game already dislikes the player: a companion the
        // map missed stays friendly.
        public static bool CanFight(bool fighting, MissionRole side, bool storyMission, bool missionHuman, bool disliked) =>
            side != MissionRole.Ally && (fighting || side == MissionRole.Enemy || (storyMission && missionHuman && side == MissionRole.None && disliked));

        // The mission's scripts count a kill when the host's ped is the one who did it.
        // An enemy the map names, a ped already in the fight, or a blow that already
        // killed the guest's copy is credited to the host. A quiet guard is not:
        // "killed by the player" before the fight starts fails a stealth mission.
        public static bool CreditHost(bool hostile, MissionRole side, bool killingBlow) =>
            hostile || side == MissionRole.Enemy || killingBlow;
    }

    public static class Brawl
    {
        public enum Kind { None, Grapple, Knockout }

        // One notice each. A knockout wins over a grapple still in progress: the
        // owner should put the ped down, not start another hold.
        public static Kind Notice(bool incapacitated, bool grappledByUs, bool knockoutSent, bool grappleSent)
        {
            if (incapacitated && !knockoutSent) return Kind.Knockout;
            if (grappledByUs && !grappleSent) return Kind.Grapple;
            return Kind.None;
        }
    }

    // A copy that was dead stays down through one later "alive". Two alive
    // readings in a row are the owner standing them back up. The release tick
    // does not stand the body up.
    public static class Corpse
    {
        public const int ClearReadings = 2;

        public static bool StaysDown(int aliveReadings, bool releaseTick) =>
            releaseTick || aliveReadings < ClearReadings;
    }

    public static class HitReact
    {
        // How long the copy flinches on the shooter's screen. The owner's ped takes
        // the real damage; 0 means there was no hit. A fist keeps the ped down long
        // enough to read as a punch. A bullet is a short pain, not a ragdoll.
        public static int ReactionMs(bool melee, int damage)
        {
            if (damage <= 0) return 0;
            return melee ? 350 : 120;
        }
    }

    public static class BrawlStrike
    {
        public const int FistDamage = 40;
        public const int GapMs = 420;

        // An ally and a horse stay out of the fight. Everyone else can be punched.
        public static bool Open(bool guarded, bool dead) => !guarded && !dead;

        public static bool Fists(uint weapon, uint unarmed) => weapon == 0 || (unarmed != 0 && weapon == unarmed);

        // A punch this frame. The health trap often never moves for a fist, so the
        // swing itself counts. The trap's own damage is sent instead when it did move.
        public static bool Swing(bool open, bool meleeTarget, bool performing, bool damaged, int trapped, long now, long lastMs)
        {
            if (!open || trapped > 0) return false;
            if (!(meleeTarget && performing) && !damaged) return false;
            return lastMs == 0 || now - lastMs >= GapMs;
        }

        // The other screen should show this ped fighting, not standing still.
        public static bool ShowFight(bool dead, byte aim, bool struck) => !dead && (aim != 0 || struck);

        // A tackle often never sets the grapple flag. The ped going limp, or the
        // lunging action itself, is the same hold on the owner's screen.
        public static bool Tackle(bool open, bool isTarget, bool grappledByUs, bool ragdoll, bool lunging)
        {
            if (!open || !isTarget) return false;
            return grappledByUs || ragdoll || lunging;
        }

        public static bool Again(long now, long lastMs) => lastMs == 0 || now - lastMs >= 700;

        // The pose bit. Mounted players do not tackle. A lunge or a hold on the
        // ped they are aimed at is the tackle the other game should show.
        public static bool Send(bool mounted, bool hasTarget, bool lunging, bool grappling) =>
            !mounted && hasTarget && (lunging || grappling);
    }

    public static class LassoThrow
    {
        public const uint Lasso = 0x7A8A724A;
        public const uint Reinforced = 0xD7736A50;
        public const uint AimControl = 0xF84FA74F;       // the on-foot aim that spins the lasso
        public const uint HorseAimControl = 0x61470051;  // the same spin from either seat

        public static bool IsLasso(uint weapon) => weapon == Lasso || weapon == Reinforced;

        // The pose bit. Only a lasso that already has someone, not the gun or an empty throw.
        public static bool Send(uint weapon, bool hasTarget) =>
            hasTarget && (weapon == Lasso || weapon == Reinforced);

        // The spin before the rope leaves. A hold and a knot are not the wind-up.
        public static bool Winding(uint weapon, bool aiming, bool holding, bool tying) =>
            IsLasso(weapon) && aiming && !holding && !tying;

        // Letting the spin go, with the lasso still in hand. Putting it away is not a throw.
        public static bool Throw(bool wasWinding, bool winding, bool stillLasso) =>
            wasWinding && !winding && stillLasso;
    }

    // The rope stays on the same NPC until the player who started it is finished.
    // Once the owner has shown them tied and then clears it, the tie is over.
    public static class RopeHold
    {
        public static bool Stay(bool copyTied, bool ownerTied, bool told, bool ownerHad) =>
            copyTied && (ownerTied || (told && !ownerHad));

        public static bool Done(bool ownerHad, bool ownerTied) => ownerHad && !ownerTied;
    }

    public static class HogtieBind
    {
        // The pose bit. The tie, not the catch: the lasso is already on them and the knot is going on.
        public static bool Send(uint weapon, bool beingTied) =>
            beingTied && (weapon == LassoThrow.Lasso || weapon == LassoThrow.Reinforced);
    }

    public static class ReloadCue
    {
        // The pose bit. A gun that is actually reloading. A lasso and empty hands are not a reload.
        public static bool Send(bool reloading, uint weapon) =>
            reloading && weapon != 0 && weapon != LassoThrow.Lasso && weapon != LassoThrow.Reinforced;
    }

    // The other screen did not fire this bullet. A head, a reported bone, or a weapon
    // still gets a round there. A bare flinch does not. A corpse gets every layer.
    public static class WoundMark
    {
        public const int ChestBone = 14413;   // SKEL_Spine3
        public const int Packs = 7;

        public static bool Fire(bool round, bool head, int bone, uint weapon) =>
            round && (head || bone != 0 || weapon != 0);

        public static int AimBone(bool head, int bone) =>
            bone != 0 ? bone : head ? Hit.HeadBone : ChestBone;

        // 0 front spray, 1 throat and chest, 2 face splatter, 3 face left, 4 face right,
        // 5 dead chest, 6 dead back. A live head gets the face. A live body gets the chest.
        // A corpse gets all of them, which is what the killing screen already shows.
        public static bool Pack(int index, bool round, bool head, int bone, uint weapon, bool dead)
        {
            if (index < 0 || index >= Packs) return false;
            if (dead) return true;
            if (!Fire(round, head, bone, weapon)) return false;
            if (head) return index == 2 || index == 3 || index == 4;
            return index == 0 || index == 1;
        }
    }
}
