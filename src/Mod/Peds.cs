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

        public static unsafe uint CurrentWeapon(int ped)
        {
            uint hash = 0;
            return WEAPON.GET_CURRENT_PED_WEAPON(ped, &hash, true, 0, false) ? hash : 0;
        }

        public static Vector3 Position(int ped) => ENTITY.GET_ENTITY_COORDS(ped, true, true);

        public static void Delete(int ped)
        {
            Ours.Remove(ped);
            if (Exists(ped)) Entity.FromHandle(ped)?.Delete();
        }

        // Walks, runs or rides `ped` towards a networked position. The task is only
        // the gait. Every tick the body is pulled onto the packet, the same way a
        // wagon glides, so a horse or a runner stays within about a metre.
        // standing: whether the ped already has its standing order (callers
        // reset lastTaskMs to 0 after giving it any other task).
        public static long Steer(int ped, Vec3 position, Vec3 velocity, float heading, bool horse, long lastTaskMs, ref bool standing, long now)
        {
            var target = CoopScript.ToGame(position);
            var vel = CoopScript.ToGame(velocity);
            float gap = Position(ped).DistanceTo(target);
            float speed = velocity.Length;
            if (lastTaskMs == 0) standing = false;
            // A climb, jump or vault just took this tick: pinning would cancel it.
            bool posed = lastTaskMs != 0 && lastTaskMs == now;
            bool passenger = horse && LocalRiding(ped);

            if (!posed && !passenger && gap > (horse ? 8f : 6f))
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                ENTITY.SET_ENTITY_VELOCITY(ped, vel);
                standing = false;
                return 0;
            }
            if (!posed) Pin(ped, target, vel, heading, horse, speed, passenger);

            if (gap < (horse ? 2f : 1.2f) && now - lastTaskMs < RetaskEveryMs) return lastTaskMs;

            if (speed < 0.3f && gap < (horse ? 0.8f : 0.45f))
            {
                // One standing order, then leave it be so its idle animations
                // play; turn (walking round, not spinning) only when the
                // owner's has turned.
                float turn = ShortAngle(heading, ENTITY.GET_ENTITY_HEADING(ped));
                if (System.Math.Abs(turn) > 30f) TASK.TASK_ACHIEVE_HEADING(ped, heading, 800);
                else if (!standing) TASK.TASK_STAND_STILL(ped, -1);
                else return lastTaskMs;
                standing = true;
                return now;
            }

            // A short lead keeps the gait pointed along the path. The pin above
            // is what actually stays on the packet.
            var ahead = CoopScript.ToGame(position + velocity * (horse ? 0.25f : 0.2f));
            float blend = horse ? (speed > 14f ? 4f : speed > 9f ? 3f : speed > 3.5f ? 2f : 1f)
                                : (speed > 5.5f ? 3f : speed > 2.2f ? 2f : 1f);
            TASK.TASK_GO_STRAIGHT_TO_COORD(ped, ahead, blend, -1, heading, horse ? 0.35f : 0.15f, 0);
            standing = false;
            return now;
        }

        // A mounted ped ridden after a networked position by ordering the rider. The horse's
        // body is still pinned (velocity, not a coordinate throw) so whoever sits behind stays with it.
        public static long SteerRider(int rider, Vec3 position, Vec3 velocity, float heading, long lastTaskMs, ref bool standing, long now)
        {
            if (lastTaskMs == 0) standing = false;
            var target = CoopScript.ToGame(position);
            var vel = CoopScript.ToGame(velocity);
            float speed = velocity.Length;
            int horse = PED.IS_PED_ON_MOUNT(rider) ? PED.GET_MOUNT(rider) : 0;
            if (horse != 0) Pin(horse, target, vel, heading, true, speed, true);
            float gap = Position(rider).DistanceTo(target);
            if (gap < 1.5f && now - lastTaskMs < RetaskEveryMs) return lastTaskMs;
            if (speed < 0.3f && gap < 1.5f)
            {
                if (standing) return lastTaskMs;   // one standing order, then left be
                TASK.TASK_STAND_STILL(rider, -1);
                standing = true;
                return now;
            }
            var ahead = CoopScript.ToGame(position + velocity * 0.25f);
            float blend = speed > 14f ? 4f : speed > 9f ? 3f : speed > 3.5f ? 2f : 1f;
            TASK.TASK_GO_STRAIGHT_TO_COORD(rider, ahead, blend, -1, heading, 0.35f, 0);
            standing = false;
            return now;
        }

        // Packet velocity plus a pull onto the position. A gap closes in about a quarter
        // of a second. A horse the local player is sitting is never coordinate-snapped.
        static void Pin(int ped, Vector3 target, Vector3 velocity, float heading, bool horse, float speed, bool passenger)
        {
            if (ped == 0 || !Exists(ped)) return;
            if (!horse && (PED.IS_PED_RAGDOLL(ped) || PED.IS_PED_CLIMBING(ped) || PED.IS_PED_VAULTING(ped) || PED.IS_PED_JUMPING(ped)))
                return;
            var current = Position(ped);
            var pull = (target - current) * (horse ? 6f : 8f);
            var want = new Vector3(velocity.X + pull.X, velocity.Y + pull.Y, velocity.Z + pull.Z * 0.35f);
            float cap = Flat(velocity) + (horse ? 10f : 6f);
            float horiz = Flat(want);
            if (horiz > cap && horiz > 0.01f)
            {
                float scale = cap / horiz;
                want = new Vector3(want.X * scale, want.Y * scale, want.Z);
            }
            if (speed > 0.35f || Flat(target - current) > 0.4f)
                ENTITY.SET_ENTITY_VELOCITY(ped, want);
            if (!passenger)
            {
                float face = ENTITY.GET_ENTITY_HEADING(ped);
                float err = ShortAngle(heading, face);
                if (System.Math.Abs(err) > (horse ? 12f : 20f))
                    ENTITY.SET_ENTITY_HEADING(ped, Interpolator.LerpAngle(face, heading, horse ? 0.35f : 0.45f));
                float dz = target.Z - current.Z;
                if (System.Math.Abs(dz) > 1.1f && Flat(target - current) < 2.5f)
                    ENTITY._SET_ENTITY_COORDS_AND_HEADING_NO_OFFSET(ped, new Vector3(current.X, current.Y, target.Z), face, false, false);
            }
            if (speed > 0.4f)
            {
                float legs = horse ? System.Math.Min(3f, speed / 4f) : System.Math.Min(3f, speed / 2f);
                PED.SET_PED_MIN_MOVE_BLEND_RATIO(ped, legs);
                TASK.SET_PED_DESIRED_MOVE_BLEND_RATIO(ped, legs);
            }
        }

        static bool LocalRiding(int horse)
        {
            int me = PLAYER.PLAYER_PED_ID();
            return horse != 0 && me != 0 && PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == horse;
        }

        static float Flat(Vector3 v) => (float)System.Math.Sqrt(v.X * v.X + v.Y * v.Y);

        static float ShortAngle(float target, float current) =>
            ((target - current) % 360f + 540f) % 360f - 180f;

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

        // Puts `ped` in a seat unless it is already there; false while the seat is taken.
        // Off a hold, the get-in plays first. If it does not take, they are put in the seat.
        public static bool SitIn(int ped, int vehicle, int seat)
        {
            if (!Exists(ped) || !Exists(vehicle)) return false;
            if (seat < -1 || seat >= VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle)) return false;   // a seat from the network it hasn't got
            int there = VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat);
            if (there == ped) { _boarding.Remove(ped); return true; }
            if (there != 0) return false;
            bool held = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!held)
            {
                long now = System.Environment.TickCount;
                if (!_boarding.TryGetValue(ped, out long since))
                {
                    TASK.TASK_ENTER_VEHICLE(ped, vehicle, 3000, seat, 1.5f, 1, 0);
                    _boarding[ped] = now;
                    return false;
                }
                if (now - since < 3000 && !PED.IS_PED_IN_VEHICLE(ped, vehicle, false)) return false;
                _boarding.Remove(ped);
                TASK.TASK_WARP_PED_INTO_VEHICLE(ped, vehicle, seat);
                return VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped;
            }
            PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
            return true;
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
