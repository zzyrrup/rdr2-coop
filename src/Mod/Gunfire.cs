// Real bullets with their damage set to 0 (0.9.0-beta.8.7). Before, a stand-in's shot was a
// muzzle flash and one borrowed sound for every gun, and a copy's shots were real but aimed
// over everyone's head so they couldn't count as local hits. SHOOT_SINGLE_BULLET_BETWEEN_COORDS
// makes the game's own bullet with the weapon's own sound, tracer and impact, at 0 damage:
// nothing here is hurt by it (the damage traps read lost health, and a 0-damage bullet loses
// none), so the owner's game stays the only source of damage and nothing is counted twice.
using System;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    // One shooter: a queue of shots to show, paced so a burst arrives as a burst,
    // not as one frame of simultaneous bullets.
    sealed class Gunfire
    {
        public static float BulletSpeed = -1f;   // -1: the weapon's own speed (SHDN's ShootBullet default)
        const int IntervalMs = 90;               // a repeater's roughly 8 shots a second; bursts bunch up a little
        const int MaxQueued = 12;

        int _pending;
        int _hand;
        long _nextMs;
        readonly Random _rng = new Random();

        // shots: how many new shots the shooter made (from a wrapping counter).
        public void Add(int shots)
        {
            if (shots <= 0) return;
            _pending = Math.Min(_pending + shots, MaxQueued);
        }

        public void Clear() => _pending = 0;

        // Fires at most one queued bullet this tick. A quiet hold drops the queue:
        // that tick does not shoot.
        static uint[] _thrown;

        // A throwing knife or a tomahawk. The names are the game's. A miss is just not a throw.
        public static bool Thrown(uint weapon)
        {
            if (weapon == 0) return false;
            if (_thrown == null)
            {
                _thrown = new uint[ThrowShare.Names.Length];
                for (int i = 0; i < _thrown.Length; i++)
                    _thrown[i] = MISC.GET_HASH_KEY(ThrowShare.Names[i]);
            }
            for (int i = 0; i < _thrown.Length; i++)
                if (_thrown[i] == weapon) return true;
            return false;
        }

        public void Tick(int ped, uint weapon, Vector3 target, float spread, long now)
        {
            if (_pending <= 0 || now < _nextMs || !Peds.Exists(ped)) return;
            // A cutscene settle does not shoot. The queue stays, so the fight is still
            // there when the settle ends. A mission gunfight is not one of those settles.
            if (MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            _pending--;
            _nextMs = now + IntervalMs;
            int right = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 0);
            int left = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 1);
            int gun = right;
            if (left != 0 && left != right)
            {
                _hand++;
                if ((_hand & 1) == 1) gun = left;
            }
            int muzzle = Peds.Exists(gun) ? ENTITY.GET_ENTITY_BONE_INDEX_BY_NAME(gun, "Gun_Muzzle") : -1;
            var from = muzzle >= 0 ? ENTITY.GET_WORLD_POSITION_OF_ENTITY_BONE(gun, muzzle)
                                   : Peds.Position(ped) + new Vector3(0f, 0f, 1.4f);
            if (spread > 0f)
                target += new Vector3((float)(_rng.NextDouble() * 2 - 1) * spread,
                                      (float)(_rng.NextDouble() * 2 - 1) * spread,
                                      (float)(_rng.NextDouble() * 2 - 1) * spread * 0.5f);
            MISC.SHOOT_SINGLE_BULLET_BETWEEN_COORDS(from, target, 0, true, weapon, ped, true, false, BulletSpeed, false);
            if (muzzle >= 0 && WEAPON.IS_WEAPON_A_GUN(weapon))
            {
                var at = ENTITY.GET_OFFSET_FROM_ENTITY_GIVEN_WORLD_COORDS(gun, from);
                GRAPHICS.USE_PARTICLE_FX_ASSET("core");
                GRAPHICS.START_PARTICLE_FX_NON_LOOPED_ON_ENTITY(Flash(weapon), gun, at, new Vector3(), 1f, false, false, false);
            }
        }

        static string Flash(uint weapon) =>
            WEAPON.IS_WEAPON_SHOTGUN(weapon) ? "muz_shotgun"
            : WEAPON.IS_WEAPON_REVOLVER(weapon) || WEAPON.IS_WEAPON_PISTOL(weapon) ? "muz_revolver" : "muz_rifle";

        // Where a shot goes when the shooter wasn't aiming (hip fire): ahead of them.
        public static Vector3 HipFireTarget(Vec3 position, float heading) =>
            CoopScript.ToGame(position + new Vec3((float)-Math.Sin(heading * Math.PI / 180.0), (float)Math.Cos(heading * Math.PI / 180.0), 0f) * 30f + new Vec3(0, 0, 1.2f));
    }
}
