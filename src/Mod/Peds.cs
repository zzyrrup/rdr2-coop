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
        const int MeshHoldMs = 200;    // the route refreshes five times a second; a new task every packet is what slid them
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

        public static int Spawn(uint model, Vector3 at, float heading)
        {
            if (!STREAMING.IS_MODEL_A_PED(model) || !Load(model)) return 0;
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

        public static bool Exists(int ped) => ped != 0 && ENTITY.DOES_ENTITY_EXIST(ped);

        // Point 0 is the gun. The lasso is attach point 5, and a point-0 read
        // stays WEAPON_UNARMED while the coil is out. That read is what left
        // both screens saying the stand-in held A2719263.
        public static unsafe uint CurrentWeapon(int ped)
        {
            uint hash = 0;
            if (WEAPON.GET_CURRENT_PED_WEAPON(ped, &hash, true, 5, false) && WEAPON._IS_WEAPON_LASSO(hash))
                return hash;
            try
            {
                uint held = WEAPON._GET_PED_CURRENT_HELD_WEAPON(ped);
                if (held != 0 && WEAPON._IS_WEAPON_LASSO(held)) return held;
            }
            catch (System.Exception) { }
            hash = 0;
            return WEAPON.GET_CURRENT_PED_WEAPON(ped, &hash, true, 0, false) ? hash : 0;
        }

        static readonly Dictionary<int, int> _coil = new Dictionary<int, int>();

        // True only when a coil object exists. A weapon hash is not one: the
        // stand-in can read as holding the lasso while the hand is empty.
        // RDO keeps it on WEAPON_ATTACH_POINT_LASSO (5). If that object never
        // appears, the lasso weapon object goes on PH_R_Hand, the hand bone
        // the scripts attach to. Giving it again every tick restarts the draw.
        public static unsafe bool DrawLasso(int ped, uint weapon)
        {
            if (ped == 0 || !LassoThrow.IsLasso(weapon)) return false;
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon))
            {
                WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false);
                return false;
            }
            PED.SET_PED_CONFIG_FLAG(ped, 249, false);   // PCF_BlockWeaponSwitching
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
            var at = ENTITY.GET_ENTITY_COORDS(ped, true, true);
            int obj = WEAPON._CREATE_WEAPON_OBJECT(weapon, 1, at, true, 1f);
            if (!Exists(obj)) return false;
            int bone = ENTITY.GET_ENTITY_BONE_INDEX_BY_NAME(ped, "PH_R_Hand");
            if (bone < 0) { int gone = obj; ENTITY.DELETE_ENTITY(&gone); return false; }
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(obj, true, true);
            ENTITY.ATTACH_ENTITY_TO_ENTITY(obj, ped, bone, 0f, 0f, 0f, 0f, 0f, 0f, false, false, false, false, 2, true, false, false);
            ENTITY.SET_ENTITY_VISIBLE(obj, true);
            _coil[ped] = obj;
            return true;
        }

        public static unsafe void StowCoil(int ped)
        {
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
        public static long Steer(int ped, Vec3 position, Vec3 velocity, float heading, bool horse, long lastTaskMs, ref bool standing, long now, bool mesh = true)
        {
            if (LocalRide(ped)) return lastTaskMs;
            velocity = RideGuard.Calm(velocity);
            var target = CoopScript.ToGame(position);
            float gap = Position(ped).DistanceTo(target);
            float speed = velocity.Length;
            if (lastTaskMs == 0) standing = false;

            // A short gap is a run, on screen or not. A coordinate move is only when
            // they are far enough that the run cannot catch the packet.
            // A player is not put on the navmesh: the samples already are the path
            // they took, and a failed route is what slid them and then teleported them.
            float snapAt = TeleportDistance * (horse ? 2f : 1f);
            // On foot, a gap you can see is still a miss: they were standing while the packet moved.
            // A horse is not moved this way while someone can be sitting it; that throw is the old bug.
            // A player puppet gets more room, so a fence does not pop them across it.
            if (!horse && gap > (mesh ? 12f : 20f))
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                standing = false;
                return 0;
            }
            // A galloping horse leaves the camera and used to pop back at 48 m.
            // Off screen it can be further behind before one correction.
            if (gap > (horse ? 90f : 48f) && !ENTITY.IS_ENTITY_ON_SCREEN(ped))
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                standing = false;
                return 0;
            }
            // Close and already moving: match the packet's velocity. A new path
            // every tick is what makes a copy arrive late. RedM's position node
            // does this, and the walk or the gallop they already have keeps playing.
            bool close = horse ? gap < 14f && gap > 0.5f && speed > 4f : gap < 6f && gap > 0.2f && speed > 0.8f;
            if (close && lastTaskMs != 0 && now - lastTaskMs < (horse ? HorseHoldMs : MeshHoldMs))
            {
                var v = CoopScript.ToGame(velocity);
                var pull = target - Position(ped);
                float z = v.Z;
                if (horse) { if (z > 3f) z = 3f; if (z < -6f) z = -6f; }
                float gain = horse ? 1.5f : 2f;
                ENTITY.SET_ENTITY_VELOCITY(ped, new Vector3(v.X + pull.X * gain, v.Y + pull.Y * gain, z));
                return lastTaskMs;
            }
            if (speed < 0.3f && gap < (horse ? 1f : 0.6f))
            {
                // One standing order, then leave it be so its idle animations
                // play; turn (walking round, not spinning) only when the
                // owner's has turned.
                float turn = ((heading - ENTITY.GET_ENTITY_HEADING(ped)) % 360f + 540f) % 360f - 180f;
                if (System.Math.Abs(turn) > 30f) TASK.TASK_ACHIEVE_HEADING(ped, heading, 1500);
                else if (!standing) TASK.TASK_STAND_STILL(ped, -1);
                else return lastTaskMs;
                standing = true;
                return now;
            }

            // Blend 1 = walk, 2 = run/canter, 3 = sprint/gallop. 4 is not a gait:
            // the task restarted and the gallop looked like a teleport.
            float blend = gap > snapAt ? 3f
                        : horse ? (speed > 9f ? 3f : speed > 3.5f ? 2f : 1f)
                                : (speed > 5.5f ? 3f : speed > 2.2f ? 2f : 1f);
            int hold = horse ? HorseHoldMs : MeshHoldMs;
            if (!standing && lastTaskMs != 0 && now - lastTaskMs < hold && gap < (horse ? 18f : 8f))
            {
                Pace(ped, blend);
                return lastTaskMs;
            }

            // A short lead, one or two snapshots, the way a RAGE clone predicts.
            // Half a second ahead made them run past the real spot and turn around.
            // A gallop needs a little more lead or the horse never catches the packet.
            var ahead = CoopScript.ToGame(position + velocity * (horse ? 0.35f : 0.08f));
            // On foot, walk the navmesh the way RDO does, so a lawman goes around the
            // jail instead of through the wall. A mesh that made no progress (an interior
            // with no mesh) falls back to the straight walk. A player is not meshed:
            // their samples are the path, and a failed route is the teleport.
            // Horses stay on the straight order. No mesh query during a scene hold.
            bool useMesh = false;
            if (mesh && !horse && !SceneQuiet())
            {
                useMesh = true;
                if (_step.TryGetValue(ped, out var prev) && prev.Mesh && gap > prev.Gap - 0.25f)
                    useMesh = false;
            }
            if (useMesh)
            {
                // Same arguments as the game's own navmesh go-to: stop within a metre,
                // flag 4, heading 40000 so the walk does not spin at the end.
                TASK.TASK_FOLLOW_NAV_MESH_TO_COORD(ped, ahead, blend, -1, 1.0f, 4, 40000f);
                if (!_meshSaid)
                {
                    _meshSaid = true;
                    CoopScript.Log("path: on-foot copies follow the navmesh, and that walk is left alone until the route changes");
                }
            }
            else TASK.TASK_GO_STRAIGHT_TO_COORD(ped, ahead, blend, -1, heading, horse ? 0.5f : 0.2f, 0);
            _step[ped] = new Step { Gap = gap, Mesh = useMesh };
            if (_step.Count > 400) _step.Clear();
            standing = false;
            return now;
        }

        // The gait of the task already playing. A new task would restart the step.
        // Not during a scene hold: that tick stays off ped natives it did not already need.
        // The player and the horse they are sitting. A copy's steer must not take either:
        // that order is what pulled the ride backward and then stood it still.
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
        public static long SteerRider(int rider, Vec3 position, Vec3 velocity, float heading, long lastTaskMs, ref bool standing, long now)
        {
            if (LocalRide(rider)) return lastTaskMs;
            if (lastTaskMs == 0) standing = false;
            float gap = Position(rider).DistanceTo(CoopScript.ToGame(position));
            float speed = velocity.Length;
            if (speed < 0.3f && gap < 1.5f)
            {
                if (standing) return lastTaskMs;   // one standing order, then left be
                TASK.TASK_STAND_STILL(rider, -1);
                standing = true;
                return now;
            }
            float blend = speed > 9f ? 3f : speed > 3.5f ? 2f : 1f;
            if (!standing && lastTaskMs != 0 && now - lastTaskMs < HorseHoldMs && gap < 18f)
            {
                Pace(rider, blend);
                return lastTaskMs;
            }
            var ahead = CoopScript.ToGame(position + velocity * 0.35f);
            TASK.TASK_GO_STRAIGHT_TO_COORD(rider, ahead, blend, -1, heading, 0.5f, 0);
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
            for (int seat = -1; seat < n; seat++)
                if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped) return (sbyte)seat;
            return sbyte.MinValue;
        }

        static readonly Dictionary<int, long> _boarding = new Dictionary<int, long>();

        // True while the get-in animation is still playing. The caller does not warp them beside the wagon then.
        public static bool Boarding(int ped) => _boarding.ContainsKey(ped);

        // A partner who is already in this wagon on their screen. In the seat, visible,
        // and not thrown out. A hidden driver gives the seat up. The local player,
        // and anyone already sitting where we can see them, does not. False when this
        // wagon has no such seat. A hold only places them; it does not clear or delete.
        public static bool SeatPartner(int ped, int vehicle, int seat)
        {
            if (!Exists(ped) || !Exists(vehicle)) return false;
            if (seat < -1 || seat >= VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle)) return false;
            int there = VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat);
            bool held = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (there == ped)
            {
                if (!held) ShowSeated(ped, vehicle);
                return true;
            }
            int me = PLAYER.PLAYER_PED_ID();
            if (!WagonShare.TakeSeat(there != 0, there == me, there != 0 && ENTITY.IS_ENTITY_VISIBLE(there)))
                return false;
            if (held)
            {
                PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
                return true;
            }
            if (there != 0) Delete(there);
            _boarding.Remove(ped);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
            PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
            if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) != ped)
                TASK.TASK_WARP_PED_INTO_VEHICLE(ped, vehicle, seat);
            ShowSeated(ped, vehicle);
            bool sat = VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped;
            if (sat && _wagonSaid.Add(ped))
            {
                if (_wagonSaid.Count > 64) _wagonSaid.Clear();
                CoopScript.Log($"wagon: stand-in in seat {seat}");
            }
            return sat;
        }

        static readonly HashSet<int> _wagonSaid = new HashSet<int>();

        // In the seat where the camera can see them, and kept there over bumps.
        // The player beside them is not shoved out of their own seat.
        static void ShowSeated(int ped, int vehicle)
        {
            ENTITY.SET_ENTITY_VISIBLE(ped, true);
            ENTITY.RESET_ENTITY_ALPHA(ped);
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);
            int me = PLAYER.PLAYER_PED_ID();
            if (me == 0 || VehicleOf(me) != vehicle) return;
            ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(ped, me, false);
            ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(me, ped, false);
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 1);
            _shareTick = System.Environment.TickCount;
            _sharePed = me;
        }

        static int _shareTick = -1;
        static int _sharePed;

        // Called once a tick after the stand-ins. A shared wagon keeps the player
        // in their seat. Once nobody is sharing it, bumps can throw them again.
        public static void EndWagonShare()
        {
            if (_sharePed == 0 || System.Environment.TickCount == _shareTick) return;
            int me = _sharePed;
            _sharePed = 0;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            if (Exists(me)) PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 0);
        }

        // Puts `ped` in a seat unless it is already there; false while the seat is taken
        // by someone we can see. They are put in the seat. A walk up to it left wagon
        // riders stepping in place on the bed.
        public static bool SitIn(int ped, int vehicle, int seat)
        {
            if (!Exists(ped) || !Exists(vehicle)) return false;
            if (seat < -1 || seat >= VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle)) return false;
            int there = VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat);
            bool held = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (there == ped)
            {
                _boarding.Remove(ped);
                PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);
                return true;
            }
            if (there != 0)
            {
                if (there == PLAYER.PLAYER_PED_ID() || ENTITY.IS_ENTITY_VISIBLE(there)) return false;
                Delete(there);
            }
            _boarding.Remove(ped);
            if (held)
            {
                PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
                return true;
            }
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, true);
            PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
            if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) != ped)
                TASK.TASK_WARP_PED_INTO_VEHICLE(ped, vehicle, seat);
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);
            return VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped;
        }

        public static void LeftSeat(int ped) => _boarding.Remove(ped);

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
