// Helpers shared by the partner puppet and the guest's copies of the host's
// NPCs: spawning, steering towards network positions, and a damage trap that
// reports hits instead of letting the local game decide who dies.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class Peds
    {
        public const float TeleportDistance = 8f;   // further than this: snap, don't walk
        public static int RetaskEveryMs = 150;      // re-issuing a task every frame resets its animation

        // RDO corrects a remote ped on a coarse tick and lets the walk play.
        // Restarting the task every frame is what made copies slide and cut through cover.
        const int MeshHoldMs = 200;
        const int HorseHoldMs = 200;
        struct Step { public float Gap; public bool Mesh; }
        static readonly Dictionary<int, Step> _step = new Dictionary<int, Step>();
        static bool _meshSaid;

        static bool SceneQuiet() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.SceneSettling || MissionProbe.ReleaseTick;

        // Model streaming is asynchronous; ask and check, giving up after a
        // short wait so a bad model can't hang the game tick.
        public static bool Load(uint model)
        {
            if (model == 0 || !new Model(model).IsInCdImage) return false;
            if (!STREAMING.IS_MODEL_A_PED(model) && !STREAMING.IS_MODEL_A_VEHICLE(model)) return false;   // no props from the wire
            if (STREAMING.HAS_MODEL_LOADED(model)) return true;
            STREAMING.REQUEST_MODEL(model, false);
            for (int i = 0; i < 20 && !STREAMING.HAS_MODEL_LOADED(model); i++) Script.Yield();
            return STREAMING.HAS_MODEL_LOADED(model);
        }

        // A ped that only does what we tell it. 0 if the model isn't available.
        // Every ped the mod made (copies, stand-ins, their horses, wagon drivers, carried bodies, ambushers): mission
        // entities like the game's own script peds, so MirrorWorld's hiding of a guest's own script people must skip them.
        public static readonly HashSet<int> Ours = new HashSet<int>();

        // Closed while a story swap or a loading screen is up, and for two seconds after (src/Net/WorldGate.cs).
        // CREATE_PED in that window aborted the script on a rejoin (Erekle 0.9.0-beta.27).
        public static readonly WorldGate Gate = new WorldGate();

        public static int Spawn(uint model, Vector3 at, float heading)
        {
            if (!Gate.Open || !STREAMING.IS_MODEL_A_PED(model) || !Load(model)) return 0;
            int ped = PED.CREATE_PED(model, at, heading, false, false, false, false);
            STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(model);
            if (ped == 0) return 0;
            PED._SET_RANDOM_OUTFIT_VARIATION(ped, true);   // script peds are invisible without an outfit
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, true, true);
            ENTITY.SET_ENTITY_LOAD_COLLISION_FLAG(ped, true);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, true);
            PED.SET_PED_KEEP_TASK(ped, true);
            Ours.Add(ped);
            if (Ours.Count > 4096) Ours.RemoveWhere(h => !Exists(h));   // handles of peds gone some other way
            return ped;
        }

        // Asks for the model and returns 0 until it is loaded. Does not yield, and does not create anyone on a quiet hold.
        public static int TrySpawn(uint model, Vector3 at, float heading)
        {
            if (!Gate.Open || MissionProbe.QuietNatives) return 0;
            if (model == 0 || !STREAMING.IS_MODEL_A_PED(model) || !new Model(model).IsInCdImage) return 0;
            if (!STREAMING.HAS_MODEL_LOADED(model))
            {
                STREAMING.REQUEST_MODEL(model, false);
                return 0;
            }
            int ped = PED.CREATE_PED(model, at, heading, false, false, false, false);
            if (ped == 0) return 0;
            PED._SET_RANDOM_OUTFIT_VARIATION(ped, true);
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, true, true);
            ENTITY.SET_ENTITY_LOAD_COLLISION_FLAG(ped, true);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, true);
            PED.SET_PED_KEEP_TASK(ped, true);
            Ours.Add(ped);
            return ped;
        }

        public static bool Exists(int ped) => ped != 0 && ENTITY.DOES_ENTITY_EXIST(ped);

        public static unsafe uint CurrentWeapon(int ped)
        {
            uint hash = 0;
            if (WEAPON.GET_CURRENT_PED_WEAPON(ped, &hash, true, 5, false) && LassoThrow.IsLasso(hash))
                return hash;
            try
            {
                uint held = WEAPON._GET_PED_CURRENT_HELD_WEAPON(ped);
                if (held != 0 && LassoThrow.IsLasso(held)) return held;
            }
            catch (System.Exception) { }
            hash = 0;
            return WEAPON.GET_CURRENT_PED_WEAPON(ped, &hash, true, 0, false) ? hash : 0;
        }

        static readonly Dictionary<int, int> _coil = new Dictionary<int, int>();
        static readonly Dictionary<int, int> _coilBorn = new Dictionary<int, int>();

        // True only when a coil object exists. A weapon hash is not one: the
        // stand-in can read as holding the lasso while the hand is empty.
        // RDO keeps it on WEAPON_ATTACH_POINT_LASSO (5). If that object never
        // appears, the lasso weapon object goes on PH_R_Hand, the hand bone
        // the scripts attach to. Giving it again every tick restarts the draw.
        public static unsafe bool DrawLasso(int ped, uint weapon)
        {
            if (ped == 0 || !LassoThrow.IsLasso(weapon)) return false;
            try
            {
                if (TASK.IS_PED_IN_WRITHE(ped) || PED.IS_PED_RAGDOLL(ped)) return false;
            }
            catch (System.Exception) { }
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon))
            {
                WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false);
                return false;
            }
            PED.SET_PED_CONFIG_FLAG(ped, 249, false);
            if (!WEAPON.HAS_PED_GOT_WEAPON(ped, weapon, 0, false))
                WEAPON.GIVE_WEAPON_TO_PED(ped, weapon, 1, true, false, 5, false, 0.5f, 1f, 0, false, 0f, false);
            int coil = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 5);
            if (!Exists(coil) && CurrentWeapon(ped) != weapon)
            {
                WEAPON.SET_CURRENT_PED_WEAPON(ped, weapon, true, 5, false, false);
                WEAPON.SET_PED_CURRENT_WEAPON_VISIBLE(ped, true, false, false, false);
                coil = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 5);
            }
            if (Exists(coil))
            {
                ENTITY.SET_ENTITY_VISIBLE(coil, true);
                StowCoil(ped);
                return true;
            }
            if (_coil.TryGetValue(ped, out int made) && Exists(made)) return true;
            if (_coilBorn.TryGetValue(ped, out int born) && unchecked(System.Environment.TickCount - born) < 8000)
                return false;
            var at = ENTITY.GET_ENTITY_COORDS(ped, true, true);
            int obj = WEAPON._CREATE_WEAPON_OBJECT(weapon, 1, at, true, 1f);
            if (!Exists(obj)) return false;
            int bone = ENTITY.GET_ENTITY_BONE_INDEX_BY_NAME(ped, "PH_R_Hand");
            if (bone < 0) { int gone = obj; ENTITY.DELETE_ENTITY(&gone); return false; }
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(obj, true, true);
            ENTITY.ATTACH_ENTITY_TO_ENTITY(obj, ped, bone, 0f, 0f, 0f, 0f, 0f, 0f, false, false, false, false, 2, true, false, false);
            ENTITY.SET_ENTITY_VISIBLE(obj, true);
            _coil[ped] = obj;
            _coilBorn[ped] = System.Environment.TickCount;
            return true;
        }

        public static unsafe void StowCoil(int ped)
        {
            _coilBorn.Remove(ped);
            if (!_coil.TryGetValue(ped, out int obj)) return;
            _coil.Remove(ped);
            if (Exists(obj)) ENTITY.DELETE_ENTITY(&obj);
        }

        public static Vector3 Position(int ped) => ENTITY.GET_ENTITY_COORDS(ped, true, true);

        public static void Delete(int ped)
        {
            Ours.Remove(ped);
            if (Exists(ped)) Entity.FromHandle(ped)?.Delete();
        }

        // Walks, runs or rides `ped` towards a networked position. Horses use
        // wider gait bands. Returns the new last-task time.
        // standing: whether the ped already has its standing order (callers
        // reset lastTaskMs to 0 after giving it any other task).
        public static long Steer(int ped, Vec3 position, Vec3 velocity, float heading, bool horse, long lastTaskMs, ref bool standing, long now)
        {
            if (LocalRide(ped)) return lastTaskMs;
            var target = CoopScript.ToGame(position);
            float gap = Position(ped).DistanceTo(target);
            float speed = velocity.Length;
            if (lastTaskMs == 0) standing = false;

            float snapAt = TeleportDistance * (horse ? 2f : 1f);
            if (!horse && gap > 12f)
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                standing = false;
                return 0;
            }
            if (gap > 48f && !ENTITY.IS_ENTITY_ON_SCREEN(ped))
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                standing = false;
                return 0;
            }
            // Close and already walking: match the packet's velocity. A new path
            // every tick is what makes a copy arrive late. RedM's position node
            // does this, and the walk they already have keeps playing.
            if (!horse && gap < 2.5f && gap > 0.2f && speed > 0.8f && lastTaskMs != 0 && now - lastTaskMs < MeshHoldMs)
            {
                var v = CoopScript.ToGame(velocity);
                var pull = target - Position(ped);
                ENTITY.SET_ENTITY_VELOCITY(ped, new Vector3(v.X + pull.X * 2f, v.Y + pull.Y * 2f, v.Z));
                return lastTaskMs;
            }
            if (!horse && speed < 0.3f && MissionProbe.StoryMission && gap >= 0.6f && gap < 8f)
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                if (!standing) TASK.TASK_STAND_STILL(ped, -1);
                standing = true;
                return now;
            }
            if (speed < 0.3f && gap < (horse ? 1f : 0.6f))
            {
                float turn = ((heading - ENTITY.GET_ENTITY_HEADING(ped)) % 360f + 540f) % 360f - 180f;
                if (System.Math.Abs(turn) > 30f) TASK.TASK_ACHIEVE_HEADING(ped, heading, 1500);
                else if (!standing) TASK.TASK_STAND_STILL(ped, -1);
                else return lastTaskMs;
                standing = true;
                return now;
            }
            if (Stuck(ped, gap, now))
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                _stuckCount++;
                if (now - _stuckLogMs > 5000)
                {
                    CoopScript.Log($"steer: {_stuckCount} ped(s) stuck walking short of where they should be (a door or something only in this game?): moved there; last {(horse ? "a horse" : "a ped")} {gap:0.0} m short");
                    _stuckLogMs = now; _stuckCount = 0;
                }
                standing = false;
                return 0;
            }

            // Blend 1 = walk, 2 = run/canter, 3 = sprint/gallop. RAGE sets this on the
            // task that is already playing. A new task every packet is what slid them.
            float blend = gap > snapAt ? 3f
                        : horse ? (speed > 14f ? 4f : speed > 9f ? 3f : speed > 3.5f ? 2f : 1f)
                                : (speed > 5.5f ? 3f : speed > 2.2f ? 2f : 1f);
            int hold = horse ? HorseHoldMs : MeshHoldMs;
            if (!standing && lastTaskMs != 0 && now - lastTaskMs < hold && gap < (horse ? 10f : 8f))
            {
                Pace(ped, blend);
                return lastTaskMs;
            }

            var ahead = CoopScript.ToGame(position + velocity * (horse ? 0.2f : 0.08f));
            bool mesh = false;
            if (!horse && !SceneQuiet())
            {
                mesh = true;
                if (_step.TryGetValue(ped, out var prev) && prev.Mesh && gap > prev.Gap - 0.25f)
                    mesh = false;
            }
            if (mesh)
            {
                TASK.TASK_FOLLOW_NAV_MESH_TO_COORD(ped, ahead, blend, -1, 1.0f, 4, 40000f);
                if (!_meshSaid)
                {
                    _meshSaid = true;
                    CoopScript.Log("path: on-foot copies follow the navmesh, and that walk is left alone until the route changes");
                }
            }
            else TASK.TASK_GO_STRAIGHT_TO_COORD(ped, ahead, blend, -1, heading, horse ? 0.5f : 0.2f, 0);
            _step[ped] = new Step { Gap = gap, Mesh = mesh };
            if (_step.Count > 400) _step.Clear();
            standing = false;
            return now;
        }

        static bool LocalRide(int ped)
        {
            if (ped == 0) return false;
            int me = PLAYER.PLAYER_PED_ID();
            if (me == 0) return false;
            if (ped == me) return true;
            return PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == ped;
        }

        static void Pace(int ped, float blend)
        {
            if (SceneQuiet() || !Exists(ped)) return;
            PED.SET_PED_MAX_MOVE_BLEND_RATIO(ped, blend);
            TASK.SET_PED_DESIRED_MOVE_BLEND_RATIO(ped, blend);
        }

        // A mounted ped ridden after a networked position by ordering the rider, never the horse, and never moved by
        // coordinates (that would throw off whoever sits behind): ride double. Returns the new last-task time.
        public const int StuckMs = 1500;
        static long _stuckLogMs = -10000; static int _stuckCount;
        public const float StuckGap = 1.5f, StuckMoved = 0.3f;
        static readonly System.Collections.Generic.Dictionary<int, (RDR2.Math.Vector3 at, long since)> _stuck = new System.Collections.Generic.Dictionary<int, (RDR2.Math.Vector3, long)>();

        // True once a ped kept StuckGap or more from where it's sent and moved less than StuckMoved for StuckMs.
        static bool Stuck(int ped, float gap, long now)
        {
            var at = Position(ped);
            if (gap < StuckGap || !_stuck.TryGetValue(ped, out var s) || at.DistanceTo(s.at) > StuckMoved)
            {
                if (_stuck.Count > 256) _stuck.Clear();
                _stuck[ped] = (at, now);
                return false;
            }
            if (now - s.since < StuckMs) return false;
            _stuck.Remove(ped);
            return true;
        }

        // A reload the other screen can see. Infinite ammo makes the task do nothing,
        // so the clip is emptied first and the game's own reload is started once.
        public static void StartReload(int ped, uint gun, int rounds = 0)
        {
            if (ped == 0 || gun == 0 || LassoThrow.IsLasso(gun)) return;
            try
            {
                if (!WEAPON.IS_WEAPON_VALID(gun) || !WEAPON.IS_WEAPON_A_GUN(gun) || WEAPON.IS_WEAPON_BOW(gun)) return;
                if (!WEAPON.HAS_PED_GOT_WEAPON(ped, gun, 0, false))
                    WEAPON.GIVE_WEAPON_TO_PED(ped, gun, 12, false, true, 0, false, 0.5f, 1f, 0, false, 0f, false);
                WEAPON.SET_CURRENT_PED_WEAPON(ped, gun, false, 0, false, false);
                ShowClip(ped, gun, rounds);
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
                if (CoverReload.Stay(PED.IS_PED_IN_COVER(ped, false, false)))
                    TASK.TASK_STAY_IN_COVER(ped);
                TASK.TASK_RELOAD_WEAPON(ped, true);
                WEAPON._MAKE_PED_RELOAD(ped);
            }
            catch (System.Exception) { }
        }

        public static void EmptyClip(int ped, uint gun) => ShowClip(ped, gun, 0);

        public static void ShowClip(int ped, uint gun, int rounds)
        {
            WEAPON.SET_PED_INFINITE_AMMO(ped, false, gun);
            int clip = WEAPON.GET_MAX_AMMO_IN_CLIP(ped, gun, true);
            if (clip < 1) clip = 6;
            int show = ClipSync.Rounds(rounds, clip);
            WEAPON.SET_PED_AMMO(ped, gun, clip);
            WEAPON.SET_AMMO_IN_CLIP(ped, gun, show);
        }

        public static int ReloadKind(uint gun)
        {
            try
            {
                if (gun == 0 || !WEAPON.IS_WEAPON_VALID(gun)) return DualWield.Sidearm;
                if (WEAPON.IS_WEAPON_SHOTGUN(gun)) return DualWield.Shotgun;
                if (WEAPON.IS_WEAPON_REPEATER(gun) || WEAPON.IS_WEAPON_RIFLE(gun) || WEAPON._IS_WEAPON_SNIPER(gun))
                    return DualWield.Longarm;
            }
            catch (System.Exception) { }
            return DualWield.Sidearm;
        }

        public static long SteerRider(int rider, Vec3 position, Vec3 velocity, float heading, long lastTaskMs, ref bool standing, long now)
        {
            if (LocalRide(rider)) return lastTaskMs;
            if (lastTaskMs == 0) standing = false;
            float gap = Position(rider).DistanceTo(CoopScript.ToGame(position));
            float speed = velocity.Length;
            if (speed < 0.3f && gap < 1.5f)
            {
                if (standing) return lastTaskMs;
                TASK.TASK_STAND_STILL(rider, -1);
                standing = true;
                return now;
            }
            float blend = speed > 14f ? 4f : speed > 9f ? 3f : speed > 3.5f ? 2f : 1f;
            if (!standing && lastTaskMs != 0 && now - lastTaskMs < HorseHoldMs && gap < 10f)
            {
                Pace(rider, blend);
                return lastTaskMs;
            }
            var ahead = CoopScript.ToGame(position + velocity * 0.35f);
            TASK.TASK_GO_STRAIGHT_TO_COORD(rider, ahead, blend, -1, heading, 0.5f, 0);
            standing = false;
            return now;
        }

        // In the water the walk task stays on the surface. This one may swim. A hold keeps the walk.
        public static long SwimTo(int ped, Vec3 position, Vec3 velocity, float heading, long lastTaskMs, ref bool standing, long now, bool horse = false)
        {
            if (!Exists(ped) || LocalRide(ped)) return lastTaskMs;
            var target = CoopScript.ToGame(position);
            float gap = Position(ped).DistanceTo(target);
            float speed = velocity.Length;
            if (gap > 12f)
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                standing = false;
                return 0;
            }
            if (speed < 0.3f && gap < 1.2f)
            {
                if (!standing) TASK.TASK_STAND_STILL(ped, -1);
                standing = true;
                return now;
            }
            if (lastTaskMs != 0 && now - lastTaskMs < 800 && gap < 6f)
            {
                var v = CoopScript.ToGame(velocity);
                ENTITY.SET_ENTITY_VELOCITY(ped, new Vector3(v.X, v.Y, v.Z));
                return lastTaskMs;
            }
            var ahead = CoopScript.ToGame(position + velocity * 0.35f);
            float blend = SwimShare.Stroke(horse, speed);
            TASK.TASK_GO_TO_COORD_ANY_MEANS(ped, ahead, blend, 0, false, 0, 0.5f);
            standing = false;
            return now;
        }

        // The vehicle a ped sits in, or 0.
        public static int VehicleOf(int ped) =>
            Exists(ped) && PED.IS_PED_IN_ANY_VEHICLE(ped, false) ? PED.GET_VEHICLE_PED_IS_IN(ped, false) : 0;

        // Seat index of `ped` in `vehicle` (-1 = driver), or sbyte.MinValue.
        public static sbyte SeatOf(int vehicle, int ped)
        {
            int n = VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle);
            bool boat = false;
            try { boat = VEHICLE.IS_THIS_MODEL_A_BOAT(ENTITY.GET_ENTITY_MODEL(vehicle)); }
            catch (System.Exception) { boat = false; }
            int last = SeatShare.LastPassenger(boat, n);
            for (int seat = -1; seat <= last; seat++)
                if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped) return (sbyte)seat;
            return sbyte.MinValue;
        }

        static readonly Dictionary<int, int> _seatPose = new Dictionary<int, int>();

        // The sit, on the owner's own ped, when the seat says they are in it and the body is still standing.
        public static void SeatPose(int ped, int vehicle, int seat)
        {
            if (!Exists(ped) || !Exists(vehicle)) return;
            int now = System.Environment.TickCount;
            if (_seatPose.TryGetValue(ped, out int at) && unchecked(now - at) < 2000) return;
            _seatPose[ped] = now;
            if (_seatPose.Count > 400) _seatPose.Clear();
            if (PED.IS_PED_SITTING_IN_VEHICLE(ped, vehicle)) return;
            PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
        }

        static readonly Dictionary<int, long> _boarding = new Dictionary<int, long>();

        // True while the get-in animation is still playing. The caller does not warp them beside the wagon then.
        public static bool Boarding(int ped) => _boarding.ContainsKey(ped);

        // Puts `ped` in a seat unless it is already there; false while the seat is taken.
        const float BoardWithin = 8f, StillBelow = 1f;
        const int BoardMs = 6000;
        static int _walkedIn, _putIn, _seatTaken;
        static long _boardLogMs;

        // Next to a still wagon the copy climbs in. Far off, moving, or still out after BoardMs, they are put in the seat.
        // An invisible occupant is cleared so a mission seat can be taken. True while they are on the way in.
        public static bool SitIn(int ped, int vehicle, int seat, long now)
        {
            if (!Exists(ped) || !Exists(vehicle)) return false;
            int maxSeats = VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle);
            bool boat = false;
            try { boat = VEHICLE.IS_THIS_MODEL_A_BOAT(ENTITY.GET_ENTITY_MODEL(vehicle)); }
            catch (System.Exception) { boat = false; }
            if (!SeatShare.Fits(boat, seat, maxSeats)) return false;
            int there = VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat);
            if (there == ped)
            {
                if (_boarding.Remove(ped)) _walkedIn++;
                PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);
                if (!PED.IS_PED_SITTING_IN_VEHICLE(ped, vehicle)) SeatPose(ped, vehicle, seat);
                return true;
            }
            if (there != 0)
            {
                if (there == PLAYER.PLAYER_PED_ID() || ENTITY.IS_ENTITY_VISIBLE(there))
                {
                    if (_seatTaken++ % 50 == 0) CoopScript.Log($"boarding: seat {seat} of {ENTITY.GET_ENTITY_MODEL(vehicle):X8} is taken by {(Ours.Contains(there) ? "another copy" : "one of this game's own people")} ({ENTITY.GET_ENTITY_MODEL(there):X8}); {ENTITY.GET_ENTITY_MODEL(ped):X8} stays out ({_seatTaken}x)");
                    return false;
                }
                Delete(there);
            }
            bool near = Position(ped).DistanceTo(ENTITY.GET_ENTITY_COORDS(vehicle, true, true)) < BoardWithin && ENTITY.GET_ENTITY_SPEED(vehicle) < StillBelow;
            if (near && !PED.IS_PED_IN_ANY_VEHICLE(ped, false))
            {
                if (!_boarding.TryGetValue(ped, out long since))
                {
                    if (_boarding.Count > 256) _boarding.Clear();
                    _boarding[ped] = now;
                    TASK.TASK_ENTER_VEHICLE(ped, vehicle, BoardMs, seat, 1f, 1, 0);
                    return true;
                }
                if (now - since < BoardMs) return true;
            }
            _boarding.Remove(ped);
            _putIn++;
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, true);
            PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
            if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) != ped)
                TASK.TASK_WARP_PED_INTO_VEHICLE(ped, vehicle, seat);
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);
            if (now - _boardLogMs > 60000) { _boardLogMs = now; CoopScript.Log($"boarding: copies climbed in {_walkedIn}x, put in their seat {_putIn}x (far, moving or stuck), seat taken {_seatTaken}x"); }
            return VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped || PED.IS_PED_IN_VEHICLE(ped, vehicle, false);
        }

        // Damage trap: a huge health pool so the local game never kills the
        // ped; each tick the lost health is read, reported and refilled.
        public const int TrapHealth = 10000;

        public static void ArmTrap(int ped)
        {
            ENTITY.SET_ENTITY_INVINCIBLE(ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, true);
            PED.SET_PED_MAX_HEALTH(ped, TrapHealth);
            ENTITY.SET_ENTITY_HEALTH(ped, TrapHealth, 0);
        }

        // Damage dealt by a ped since the last check (0 if none). `attacker`
        // restricts it to one ped; `ignore` skips one ped (friendly fire).
        public static unsafe int TakeTrapped(int ped, int attacker, int ignore, out int bone, ICollection<int> ignoreAlso = null)
        {
            bone = 0;
            int health = ENTITY.GET_ENTITY_HEALTH(ped);
            if (health >= TrapHealth) return 0;

            bool byPed = attacker != 0
                ? ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, attacker, true, true)
                : ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ANY_PED(ped);
            if (ignore != 0 && ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, ignore, true, true)) byPed = false;
            if (byPed && ignoreAlso != null) foreach (int h in ignoreAlso) if (ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, h, true, true)) { byPed = false; break; }   // only once damaged: rare

            int b = 0;
            if (PED.GET_PED_LAST_DAMAGE_BONE(ped, &b)) bone = b;

            ENTITY.SET_ENTITY_HEALTH(ped, TrapHealth, 0);
            ENTITY.CLEAR_ENTITY_LAST_DAMAGE_ENTITY(ped);
            PED.CLEAR_PED_LAST_DAMAGE_BONE(ped);
            return byPed ? TrapHealth - health : 0;
        }
    }
}
