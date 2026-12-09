// Partners aim and fire (0.8.0, [Visuals] Aiming). We send whether we aim, where at
// (what we're locked on to or aiming at, else a point 50 m along the camera) and a
// count of our shots. Their stand-in raises its gun to that point, walking too, and
// each shot is the game's own bullet at 0 damage (Gunfire.cs): the weapon's own sound,
// tracer and impact, while the damage only ever comes from the shooter's own game.
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    // Our side: what goes into the state we send.
    static class AimSender
    {
        static byte _shots;
        static bool _wasShooting;
        static int _firedAt;

        /// <summary>A shot left this gun in the last few seconds. The mission score uses it. No extra native there.</summary>
        public static bool RecentlyFired => _firedAt != 0 && unchecked(System.Environment.TickCount - _firedAt) < 4000;

        // Every frame: IS_PED_SHOOTING is true only around the frame a shot leaves.
        // Counted even when the aim pose is off, so the other screen still sees the shot.
        public static void CountShots(int me)
        {
            bool shooting = PED.IS_PED_SHOOTING(me);
            if (shooting && !_wasShooting) { _shots++; _firedAt = System.Environment.TickCount; }
            _wasShooting = shooting;
        }

        // Once Weapon is filled in.
        public static unsafe void Capture(ref PlayerState s, int ownMount = 0)
        {
            if (!Visuals.Aiming) return;
            s.Shots = _shots;
            if (s.Weapon == 0) return;   // aiming empty-handed only picks someone to talk to
            int player = Game.Player.Handle;
            bool locked = PLAYER.IS_PLAYER_TARGETTING_ANYTHING(player);
            bool fromCover = false, bowReady = false, sky = false, fromSeat = false;
            try
            {
                int ped = PLAYER.PLAYER_PED_ID();
                fromCover = PED.IS_PED_AIMING_FROM_COVER(ped);
                bowReady = WEAPON.IS_WEAPON_BOW(s.Weapon) && WEAPON.IS_PED_WEAPON_READY_TO_SHOOT(ped);
                sky = TASK.GET_IS_PED_AIMING_IN_THE_AIR(ped);
                fromSeat = TASK.IS_DRIVEBY_TASK_UNDERNEATH_DRIVING_TASK(ped)
                    || TASK.IS_MOUNTED_WEAPON_TASK_UNDERNEATH_DRIVING_TASK(ped);
            }
            catch (System.Exception) { }
            if (!Aim.Raised(locked, PLAYER.IS_PLAYER_FREE_AIMING(player), fromCover, bowReady, sky, fromSeat)) return;
            s.Pose |= PoseFlags.Aiming;
            int target = 0;
            bool on = locked ? PLAYER.GET_PLAYER_TARGET_ENTITY(player, &target) : PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(player, &target);
            bool ownHorse = ownMount != 0 && target == ownMount;
            s.AimAt = on && Peds.Exists(target) && !ownHorse ? CoopScript.ToNet(Peds.Position(target))
                    : Aim.Along(CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_COORD()), CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_ROT(2)));
            // The "target" can be our own horse or wagon (aiming from the saddle or a seat): that's a point on
            // ourselves, which partners' games refuse ("the aim point is on the stand-in"). Aim along the camera then.
            if (Vec3.Distance(s.AimAt, s.Position) < 1.5f)
                s.AimAt = Aim.Along(CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_COORD()), CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_ROT(2)));
        }
    }

    // Their side, one per stand-in.
    sealed class PuppetAim
    {
        // TASK_GO_TO_COORD_WHILE_AIMING_AT_COORD by hash: ScriptHookRDR2DotNet declares its floats as integers.
        const ulong GoWhileAiming = 0x11315AB3385B8AC0;
        const uint BurstFire = 0xD6FF6D61;   // FIRING_PATTERN_BURST_FIRE, what Rockstar passes; unused, it never shoots
        readonly Gunfire _fire = new Gunfire();   // their shots as real 0-damage bullets (Gunfire.cs)

        int _lastShots = -1;
        bool _aiming, _still;   // it has our aim order; the standing one
        Vec3 _aimedAt;
        long _seenMs, _nextMs;

        // On foot: true while it aims (its aim order then also walks it, in place of Steer's).
        public bool OnFoot(int ped, PlayerState s, long now, ref long lastTaskMs)
        {
            if (now - _seenMs > 250) Stop(ref lastTaskMs);   // it rode, sat or lay down meanwhile: start afresh
            _seenMs = now;
            if (Lasso(ped, s, now, false, false)) { lastTaskMs = now; return true; }
            if (Activities.RodHash != 0 && s.Weapon == Activities.RodHash) return Stop(ref lastTaskMs);   // fishing is not a fight
            if (!Visuals.Aiming || (s.Pose & PoseFlags.Aiming) == 0 || s.Weapon == 0) return Stop(ref lastTaskMs);
            if (now < _nextMs) return _aiming;
            _nextMs = now + Peds.RetaskEveryMs;

            var from = CoopScript.ToNet(Peds.Position(ped));
            float gap = Vec3.Distance(from, s.Position);
            if (gap > Peds.TeleportDistance)
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, CoopScript.ToGame(s.Position), s.Heading, false, false, false);
                from = s.Position;
            }
            uint held = Peds.CurrentWeapon(ped);   // what ShowWeapon gave it (checked), not the hash off the wire
            // Far behind: Steer catches it up first. Guns and bows only, not a lasso or dynamite.
            // Whatever gun the stand-in ended up holding aims (the game sometimes keeps the previous one in hand for a
            // while after a weapon change, or hands out a base model for a unique variant); only no gun at all stops it.
            if (held != s.Weapon && held != _mismatchLogged) { _mismatchLogged = held; CoopScript.Log($"aiming with the stand-in's {held:X8} while they hold {s.Weapon:X8}"); }
            string why = Vec3.Distance(from, s.AimAt) < 1f ? "the aim point is on the stand-in"
                       : held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held)) ? $"the stand-in holds {held:X8}, not a gun or bow" : null;
            if (why != null)
            {
                if (s.Weapon != _whyLogged) { _whyLogged = s.Weapon; CoopScript.Log($"no aim shown for weapon {s.Weapon:X8}: {why}"); }   // diagnostics (0.9.0), once per weapon
                return Stop(ref lastTaskMs);
            }

            bool still = s.Velocity.Length < 0.3f && gap < 0.6f;
            if (still)
            {
                if (_aiming && _still && !Aim.Moved(from, _aimedAt, s.AimAt)) return true;
                TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, -1, false, false);
            }
            else
            {
                // As Steer walks it: to a little ahead of them, walking or jogging (nobody sprints aiming).
                var to = s.Position + s.Velocity * 0.5f;
                Function.Call(GoWhileAiming, ped, to.X, to.Y, to.Z, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, s.Velocity.Length > 2.2f ? 2f : 1f,
                              false, 0.2f, 0.2f, false, 0, false, BurstFire, 0);
            }
            _aiming = true;
            _still = still;
            _aimedAt = s.AimAt;
            lastTaskMs = now;
            return true;
        }

        // Horseback: the horse keeps its steer. The rider aims with the same gun
        // the host has in hand, at the host's point, and that task is not restarted
        // every frame. A hold does not start it.
        public void Mounted(int ped, PlayerState s, long now)
        {
            if (Lasso(ped, s, now, true, false)) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            bool aim = Visuals.Aiming && (s.Pose & PoseFlags.Aiming) != 0 && s.Weapon != 0;
            if (!aim)
            {
                if (_horseAim && now - _horseAimMs > 400)
                {
                    _horseAim = false;
                    TASK.CLEAR_PED_TASKS(ped, false, false);
                }
                return;
            }
            _horseAimMs = now;
            uint held = Peds.CurrentWeapon(ped);
            // The gun in the hand, after the draw. The task is the game's mounted aim.
            if (held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held))) return;
            if (Vec3.Distance(CoopScript.ToNet(Peds.Position(ped)), s.AimAt) < 1.5f) return;
            if (_horseAim && !Aim.Moved(CoopScript.ToNet(Peds.Position(ped)), _aimedAt, s.AimAt) && now < _nextMs) return;
            _nextMs = now + 1000;
            TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, -1, false, false);
            _horseAim = true;
            _aimedAt = s.AimAt;
        }

        bool _horseAim;
        long _horseAimMs;
        bool _rearAim, _rearHolster;
        long _rearNext, _rearHolsterMs;
        Vec3 _rearAt;

        // The rear seat of a shared horse. The solo mounted aim above is left as it is.
        // A holster puts the gun away without clearing the seat.
        long _rearLassoSince;

        public void Rear(int ped, PlayerState s, long now)
        {
            bool lasso = LassoThrow.IsLasso(s.Weapon);
            bool aiming = (s.Pose & PoseFlags.Aiming) != 0;
            if (lasso && aiming)
            {
                if (_rearLassoSince == 0) _rearLassoSince = now;
                if (LassoThrow.RearFlicker(true, true, true, now - _rearLassoSince)) return;
            }
            else _rearLassoSince = 0;
            if (Lasso(ped, s, now, true, false)) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            bool gun = s.Weapon != 0 && s.Weapon != unarmed
                && s.Weapon != LassoThrow.Lasso && s.Weapon != LassoThrow.Reinforced
                && (WEAPON.IS_WEAPON_A_GUN(s.Weapon) || WEAPON.IS_WEAPON_BOW(s.Weapon));
            bool aim = Visuals.Aiming && (s.Pose & PoseFlags.Aiming) != 0 && gun;
            if (!aim)
            {
                if (_rearAim)
                {
                    _rearAim = false;
                    _rearHolster = true;
                    _rearHolsterMs = now;
                    WEAPON._HOLSTER_PED_WEAPONS(ped, false, false, false, false);
                }
                else if (!gun && !_rearHolster)
                {
                    uint held = Peds.CurrentWeapon(ped);
                    if (held != 0 && held != unarmed && (WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held)))
                    {
                        _rearHolster = true;
                        _rearHolsterMs = now;
                        WEAPON._HOLSTER_PED_WEAPONS(ped, false, false, false, true);
                    }
                }
                else if (_rearHolster && now - _rearHolsterMs > 1500) _rearHolster = false;
                return;
            }
            _rearHolster = false;
            uint inHand = Peds.CurrentWeapon(ped);
            if (inHand == 0 || !(WEAPON.IS_WEAPON_A_GUN(inHand) || WEAPON.IS_WEAPON_BOW(inHand))) return;
            if (Vec3.Distance(CoopScript.ToNet(Peds.Position(ped)), s.AimAt) < 1.5f) return;
            if (_rearAim && !Aim.Moved(CoopScript.ToNet(Peds.Position(ped)), _rearAt, s.AimAt) && now < _rearNext) return;
            _rearNext = now + 1000;
            TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, -1, false, false);
            _rearAim = true;
            _rearAt = s.AimAt;
        }

        bool _opAim;
        long _opNext;
        Vec3 _opAt;

        // The rider in the saddle of a shared horse. Same gun and point as the solo
        // mounted aim. True while that aim owns the rider, so the steer waits.
        // It does not clear tasks: the passenger stays in the seat behind.
        public bool Operator(int ped, PlayerState s, long now)
        {
            if (Lasso(ped, s, now, true, true)) return true;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return _opAim;
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            bool gun = s.Weapon != 0 && s.Weapon != unarmed
                && s.Weapon != LassoThrow.Lasso && s.Weapon != LassoThrow.Reinforced
                && (WEAPON.IS_WEAPON_A_GUN(s.Weapon) || WEAPON.IS_WEAPON_BOW(s.Weapon));
            bool aim = Visuals.Aiming && (s.Pose & PoseFlags.Aiming) != 0 && gun;
            if (!aim)
            {
                if (_opAim)
                {
                    _opAim = false;
                    WEAPON._HOLSTER_PED_WEAPONS(ped, false, false, false, false);
                }
                return false;
            }
            uint held = Peds.CurrentWeapon(ped);
            if (held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held))) return _opAim;
            if (Vec3.Distance(CoopScript.ToNet(Peds.Position(ped)), s.AimAt) < 1.5f) return _opAim;
            bool moving = s.Velocity.Length >= 0.3f;
            if (_opAim && !moving && !Aim.Moved(CoopScript.ToNet(Peds.Position(ped)), _opAt, s.AimAt) && now < _opNext) return true;
            if (_opAim && moving && now < _opNext && !Aim.Moved(CoopScript.ToNet(Peds.Position(ped)), _opAt, s.AimAt)) return true;
            _opNext = now + (moving ? Peds.RetaskEveryMs : 1000);
            if (!moving)
                TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, -1, false, false);
            else
            {
                float speed = s.Velocity.Length;
                float blend = speed > 14f ? 4f : speed > 9f ? 3f : speed > 3.5f ? 2f : 1f;
                var to = CoopScript.ToGame(s.MountPosition + s.Velocity * 0.6f);
                Function.Call(GoWhileAiming, ped, to.X, to.Y, to.Z, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, blend,
                              false, 0.5f, 0.5f, false, 0, false, BurstFire, 0);
            }
            _opAim = true;
            _opAt = s.AimAt;
            return true;
        }
        uint _whyLogged, _mismatchLogged;
        bool _lassoWas, _lassoSpin, _lassoSaidSpin, _lassoSaidThrow;
        long _lassoUntil, _lassoNext;
        Vec3 _lassoAt;

        // The spin, then the throw, on this stand-in. On foot, on a horse, and from
        // either seat. A shared seat is not cleared: the other rider stays on.
        // A quiet hold does not start it.
        bool Lasso(int ped, PlayerState s, long now, bool onHorse, bool driveHorse)
        {
            bool quiet = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            bool catching = (s.Pose & PoseFlags.Lassoing) != 0;
            bool tying = (s.Pose & PoseFlags.Hogtying) != 0;
            bool lasso = LassoThrow.IsLasso(s.Weapon);
            bool winding = LassoThrow.Winding(s.Weapon, (s.Pose & PoseFlags.Aiming) != 0, catching, tying);
            if (quiet)
            {
                _lassoWas = winding;
                return now < _lassoUntil;
            }
            if (tying || !lasso) { StopLasso(ped, onHorse); return false; }
            if (!Peds.DrawLasso(ped, s.Weapon)) return false;
            bool toss = LassoThrow.Throw(_lassoWas, winding, true);
            _lassoWas = winding;
            // A stand-in that is off the packet keeps walking. The spin waits until they are here,
            // and the edge is already stored, so the throw is not lost.
            var packet = CoopScript.ToGame(onHorse && s.Mounted ? s.MountPosition : s.Position);
            int body = onHorse && PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : ped;
            if (body == 0) body = ped;
            if (Peds.Position(body).DistanceTo(packet) > 3f) return false;
            if (catching || toss)
            {
                if (now < _lassoUntil) return true;
                var at = LassoPoint(ped, s);
                int mark = LassoMark(ped, at);
                if (mark != 0) TASK.TASK_LASSO_PED(ped, mark);
                else TASK.TASK_SHOOT_AT_COORD(ped, at, 700, BurstFire, 0);
                _lassoUntil = now + 900;
                _lassoSpin = false;
                if (!_lassoSaidThrow) { _lassoSaidThrow = true; CoopScript.Log("lasso: throw on the stand-in"); }
                return true;
            }
            if (now < _lassoUntil) return true;
            if (!winding) { StopLasso(ped, onHorse); return false; }
            if (_lassoSpin && now < _lassoNext && !Aim.Moved(CoopScript.ToNet(Peds.Position(ped)), _lassoAt, s.AimAt)) return true;
            _lassoNext = now + 1000;
            var aim = LassoPoint(ped, s);
            if (driveHorse && s.Mounted && s.Velocity.Length >= 0.3f)
            {
                float speed = s.Velocity.Length;
                float blend = speed > 14f ? 4f : speed > 9f ? 3f : speed > 3.5f ? 2f : 1f;
                var to = CoopScript.ToGame(s.MountPosition + s.Velocity * 0.6f);
                Function.Call(GoWhileAiming, ped, to.X, to.Y, to.Z, aim.X, aim.Y, aim.Z, blend,
                              false, 0.5f, 0.5f, false, 0, false, BurstFire, 0);
            }
            else if (!onHorse && s.Velocity.Length >= 0.3f)
            {
                var to = CoopScript.ToGame(s.Position + s.Velocity * 0.5f);
                Function.Call(GoWhileAiming, ped, to.X, to.Y, to.Z, aim.X, aim.Y, aim.Z, s.Velocity.Length > 2.2f ? 2f : 1f,
                              false, 0.2f, 0.2f, false, 0, false, BurstFire, 0);
            }
            else TASK.TASK_AIM_GUN_AT_COORD(ped, aim, -1, false, false);
            _lassoSpin = true;
            _lassoAt = s.AimAt;
            if (!_lassoSaidSpin) { _lassoSaidSpin = true; CoopScript.Log("lasso: wind-up on the stand-in"); }
            return true;
        }

        void StopLasso(int ped, bool onHorse)
        {
            _lassoWas = false;
            if (!_lassoSpin) return;
            _lassoSpin = false;
            if (onHorse) WEAPON._HOLSTER_PED_WEAPONS(ped, false, false, false, false);
        }

        static Vector3 LassoPoint(int ped, PlayerState s)
        {
            var aim = CoopScript.ToGame(s.AimAt);
            if (Peds.Position(ped).DistanceTo(aim) >= 1.5f) return aim;
            return Peds.Position(ped) + ENTITY.GET_ENTITY_FORWARD_VECTOR(ped) * 8f;
        }

        static int LassoMark(int ped, Vector3 at)
        {
            int me = PLAYER.PLAYER_PED_ID();
            int mount = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
            int victim = 0;
            float best = 5f;
            foreach (int h in EntityScan.Peds(new[] { at }, best))
            {
                if (h == ped || h == me || h == mount || !Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h)) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d >= best) continue;
                best = d;
                victim = h;
            }
            return victim;
        }

        bool Stop(ref long lastTaskMs)
        {
            if (_aiming) { _aiming = false; lastTaskMs = 0; }   // Steer then gives its own order at once, ending the aim
            return false;
        }

        // Each new shot of theirs with a gun: the game's own bullet, at 0 damage, with the
        // weapon's own sound, tracer and impact (Gunfire.cs). Hits and their damage come from
        // the shooter's own game, as before; a 0-damage bullet is invisible to the damage traps.
        public void ShowShots(int ped, PlayerState s, long now)
        {
            int fired = Shots.NewShots(_lastShots, s.Shots);
            _lastShots = s.Shots;
            _fire.Add(fired);
            uint held = Peds.CurrentWeapon(ped);
            if (held == 0) held = s.Weapon;
            if (held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held) || Gunfire.Thrown(held))) { _fire.Clear(); return; }
            var target = (s.Pose & PoseFlags.Aiming) != 0 && (s.AimAt.X != 0f || s.AimAt.Y != 0f)
                ? CoopScript.ToGame(s.AimAt)
                : Gunfire.HipFireTarget(s.Position, s.Heading);
            _fire.Tick(ped, held, target, 0.15f, now);
        }
    }
}
