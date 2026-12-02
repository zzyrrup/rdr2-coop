// The other screen's version of a hit. A knife plays the knife scene on the
// stand-in and on the person it lands on. A bullet is a real projectile, so the
// flinch and the blood are the game's. A killing head shot pops the head.
// A hit this game already landed is left alone: that animation is the real one.
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class Reactions
    {
        public const int MeleeMs = 1800;
        public const int ShotMs = 500;

        // How long the body should be left to the animation. 0 means nothing was played.
        public static int Play(int victim, int attacker, short damage, int bone, uint weapon)
        {
            if (victim == 0 || Quiet() || !Peds.Exists(victim) || !PED.IS_PED_HUMAN(victim)) return 0;
            int me = PLAYER.PLAYER_PED_ID();
            bool head = bone == Hit.HeadBone;
            bool killed = damage == Hit.Kill;
            bool melee = MeleeWeapon(weapon);
            // Our own swing is already on this ped. A second one cancels it.
            if (me != 0 && attacker != me && ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(victim, me, true, true))
            {
                Blood.Spray(victim, head, weapon, false);
                return 0;
            }
            var kind = HitPlay.Choose(melee, head, killed);
            if (kind == HitPlay.Kind.Melee)
            {
                if (attacker != 0 && Peds.Exists(attacker)) Knife(attacker, victim, weapon);
                Blood.Spray(victim, false, weapon, false);
                return MeleeMs;
            }
            if (kind == HitPlay.Kind.HeadPop)
            {
                Blood.Pop(victim, weapon);
                return ShotMs;
            }
            Shot(victim, attacker, bone, weapon);
            Blood.Spray(victim, head, weapon, false);
            return ShotMs;
        }

        public static void Knife(int attacker, int victim, uint weapon)
        {
            if (!Peds.Exists(attacker) || !Peds.Exists(victim) || Quiet()) return;
            var at = Peds.Position(victim);
            if (Peds.Position(attacker).DistanceTo(at) > 2.4f)
                ENTITY.SET_ENTITY_COORDS(attacker, at.X, at.Y, at.Z, false, false, false, false);
            if (weapon != 0 && !BrawlStrike.Fists(weapon, Unarmed()))
            {
                if (!WEAPON.HAS_PED_GOT_WEAPON(attacker, weapon, 0, false))
                    WEAPON.GIVE_WEAPON_TO_PED(attacker, weapon, 1, true, false, 0, false, 0.5f, 1f, 0, false, 0f, false);
                WEAPON.SET_CURRENT_PED_WEAPON(attacker, weapon, true, 0, false, false);
            }
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(attacker, false);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(victim, false);
            PED.SET_PED_CAN_RAGDOLL(victim, true);
            bool knife = weapon != 0 && !BrawlStrike.Fists(weapon, Unarmed()) && WEAPON.IS_WEAPON_MELEE_WEAPON(weapon);
            uint style = MISC.GET_HASH_KEY(knife && Behind(attacker, victim) ? "AR_STEALTH_KILL" : "AR_GRAPPLE_FRONT_FROM_FRONT");
            TASK.TASK_PUT_PED_DIRECTLY_INTO_MELEE(attacker, victim, style, 0f, 0.2f, false, 0);
            if (!_knifeSaid)
            {
                _knifeSaid = true;
                CoopScript.Log(knife ? "melee: the knife is on this screen" : "melee: the strike is on this screen");
            }
        }

        static void Shot(int victim, int attacker, int bone, uint weapon)
        {
            if (weapon == 0 || BrawlStrike.Fists(weapon, Unarmed())) weapon = 0x169F59F7;
            if (WEAPON.IS_WEAPON_MELEE_WEAPON(weapon)) return;
            Vector3 at = bone != 0 ? PED.GET_PED_BONE_COORDS(victim, bone, 0f, 0f, 0f) : Peds.Position(victim);
            if (at.X * at.X + at.Y * at.Y + at.Z * at.Z < 1f) at = Peds.Position(victim) + new Vector3(0f, 0f, 1f);
            Vector3 from;
            if (attacker != 0 && Peds.Exists(attacker))
            {
                from = Peds.Position(attacker) + new Vector3(0f, 0f, 1.2f);
                if (from.DistanceTo(at) < 0.4f) from = at + ENTITY.GET_ENTITY_FORWARD_VECTOR(victim) * 0.6f;
            }
            else from = at + ENTITY.GET_ENTITY_FORWARD_VECTOR(victim) * 0.6f;
            PED.SET_PED_CAN_RAGDOLL(victim, true);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(victim, false);
            // One point of damage. The health is applied by the game that owns the ped.
            // This round is the flinch, the spray, and the sound of the hit.
            MISC.SHOOT_SINGLE_BULLET_BETWEEN_COORDS(from, at, 1, true, weapon, 0, false, false, 900f, false);
        }

        static bool Behind(int attacker, int victim)
        {
            var fwd = ENTITY.GET_ENTITY_FORWARD_VECTOR(victim);
            var to = Peds.Position(attacker) - Peds.Position(victim);
            float len = to.Length();
            if (len < 0.05f) return false;
            return (fwd.X * to.X + fwd.Y * to.Y) / len < -0.25f;
        }

        static bool MeleeWeapon(uint weapon)
        {
            if (BrawlStrike.Fists(weapon, Unarmed())) return true;
            return weapon != 0 && WEAPON.IS_WEAPON_MELEE_WEAPON(weapon);
        }

        static uint _unarmed;
        static uint Unarmed()
        {
            if (_unarmed == 0) _unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            return _unarmed;
        }

        static bool _knifeSaid;
        static readonly System.Collections.Generic.List<(int Ped, int Killer, int At)> _finish = new System.Collections.Generic.List<(int, int, int)>();

        public static void QueueKill(int ped, int killer)
        {
            if (ped == 0) return;
            if (_finish.Count > 32) _finish.RemoveAt(0);
            _finish.Add((ped, killer, System.Environment.TickCount));
        }

        // A killing knife is allowed to finish its scene, then the body drops.
        public static void Finish()
        {
            if (_finish.Count == 0 || Quiet()) return;
            int now = System.Environment.TickCount;
            for (int i = _finish.Count - 1; i >= 0; i--)
            {
                var f = _finish[i];
                if (unchecked(now - f.At) < 1100) continue;
                _finish.RemoveAt(i);
                if (!Peds.Exists(f.Ped) || ENTITY.IS_ENTITY_DEAD(f.Ped)) continue;
                ENTITY.SET_ENTITY_HEALTH(f.Ped, 0, f.Killer);
                Blood.Pool(f.Ped);
            }
        }

        static bool Quiet() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
    }
}
