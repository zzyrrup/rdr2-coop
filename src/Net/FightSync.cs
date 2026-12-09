// Story-mission combat shared with guests. The owner's game still owns the real
// ped (health, death, the mission's kill counter). This only decides who is sent
// first, who a guest may lock onto, when a hit counts as the host's, and which
// brawl to tell the owner about. No game calls.
using System;

namespace RDR2Coop.Net
{
    public static class MissionCombat
    {
        // Mission cast, a story script's own people, and its herd go out before townsfolk, so a
        // full snapshot doesn't drop the enemies the guest is fighting or the sheep being driven.
        public static bool SendFirst(bool storyMission, bool mapped, bool missionHuman, bool cutscenePart, bool fighting = false, bool missionAnimal = false) =>
            mapped || cutscenePart || fighting || (storyMission && (missionHuman || missionAnimal));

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

        // A kill this screen sent stays a body until the owner has them moving.
        public const float WalkSpeed = 0.4f;

        public static bool Walks(float speed) => !float.IsNaN(speed) && speed >= WalkSpeed;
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

    // A kit, a lantern, a torch, or binoculars still belong in the hand when the gun check says no.
    public static class HeldKit
    {
        public static bool Show(bool valid, bool kit, bool lantern, bool torch, bool binoculars) =>
            valid || kit || lantern || torch || binoculars;
    }

    public static class LassoThrow
    {
        public const uint Lasso = 0x7A8A724A;
        public const uint Reinforced = 0xD7736A50;
        public const uint AimControl = 0xF84FA74F;       // the on-foot aim that spins the lasso
        public const uint HorseAimControl = 0x61470051;  // the same spin from either seat

        public static bool IsLasso(uint weapon) => weapon == Lasso || weapon == Reinforced;

        public const int RearFlickerMs = 400;

        // A one-frame lasso from the rear seat, while still aiming, is the wheel passing the rope. The gun stays.
        public static bool RearFlicker(bool rearSeat, bool aiming, bool lasso, long heldMs) =>
            rearSeat && aiming && lasso && heldMs >= 0 && heldMs < RearFlickerMs;

        // Seconds the catch holds. Reinforced takes longer to break. The ordinary rope is four seconds.
        public static int BreakMs(uint weapon) => weapon == Reinforced ? 8000 : 4000;

        // The hogtie escape timer is in seconds. The ordinary rope is four. Reinforced is eight.
        public static float BreakSeconds(uint weapon) => BreakMs(weapon) / 1000f;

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

    // The rope is on them in the owner's game. The copy follows that body.
    // A still, close copy stays where the task put it.
    public static class RopeFollow
    {
        public const float Gap = 1.4f;

        public static bool Move(float gap, float speed, bool onRope) =>
            gap > Gap || (onRope && speed > 0.8f);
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

    // An aim, a fight, or getting on or off a horse. Those lines sit on top of a gunshot.
    public static class FightQuiet
    {
        public static bool Holds(int cue) =>
            cue == 8 || cue == 12 || cue == 15 || cue == 24 || cue == 31 || cue == 48;
    }

    // A knife or a tomahawk. The throw is a shot. The windup stays the aim the game already plays.
    public static class ThrowShare
    {
        public static readonly string[] Names =
        {
            "WEAPON_THROWN_THROWING_KNIVES",
            "WEAPON_THROWN_TOMAHAWK",
            "WEAPON_THROWN_TOMAHAWK_ANCIENT",
            "WEAPON_THROWN_BOLAS",
        };

        public static bool Named(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < Names.Length; i++)
                if (Names[i] == name) return true;
            return false;
        }
    }

    // What the other screen plays for a hit. A knife is the knife scene. A killing
    // head shot is the pop. Anything else is the shot's own flinch.
    public static class HitPlay
    {
        public enum Kind { Shot, Melee, HeadPop }

        public static Kind Choose(bool melee, bool head, bool killed)
        {
            if (melee) return Kind.Melee;
            if (head && killed) return Kind.HeadPop;
            return Kind.Shot;
        }
    }

    // Two guns out at once. The left-hand gun is its own object, even when both are the same revolver.
    public static class DualWield
    {
        public static uint Pick(uint primary, uint offhand, bool leftGun, bool primaryTwoHanded, bool offhandSidearm)
        {
            if (!leftGun || primaryTwoHanded || !offhandSidearm) return 0;
            if (primary == 0 || offhand == 0) return 0;
            if (primary == LassoThrow.Lasso || primary == LassoThrow.Reinforced) return 0;
            if (offhand == LassoThrow.Lasso || offhand == LassoThrow.Reinforced) return 0;
            return offhand;
        }

        public const int Sidearm = 0, Longarm = 1, Shotgun = 2;

        // How long the other screen holds the reload so a steer does not cut the animation off.
        // A rifle or a repeater is longer than a revolver. A shotgun is longer again.
        // A second gun plays after the first.
        public static int ReloadMs(int kind, bool dual)
        {
            int one = kind == Shotgun ? ShellMs * Shells(kind) : kind == Longarm ? 3600 : 2600;
            return dual ? one + 1600 : one;
        }

        public const int ShellMs = 2100;

        // A shotgun reload is two shells. A revolver or a rifle is one motion.
        public static int Shells(int kind) => kind == Shotgun ? 2 : 1;

        // A shotgun puts the shells in one at a time across the reload that is already timed.
        // Anything else returns -1 and the packet's own count stays.
        public static int ShellIn(int kind, long elapsedMs)
        {
            if (kind != Shotgun || elapsedMs < 0) return -1;
            int shells = Shells(kind);
            if (elapsedMs < ShellMs) return 0;
            if (elapsedMs < (long)ShellMs * shells) return 1;
            return shells;
        }

        public static int ReloadMs(bool dual) => ReloadMs(Sidearm, dual);
    }

    // Rounds left in the clip, on the end of player state. 255 means the packet
    // did not say, and the reload still starts from an empty gun.
    public static class ClipSync
    {
        public const int Unknown = 255;

        public static int Rounds(int sent, int max)
        {
            if (sent < 0 || sent >= Unknown) return 0;
            if (max < 1) max = 1;
            if (sent > max) return max;
            return sent;
        }
    }
}
