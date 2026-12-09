// Stage 2: the host's NPCs as seen by the guest, and hits sent back.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RDR2Coop.Net
{
    [Flags]
    public enum EntityFlags : byte
    {
        None = 0,
        Dead = 1,
        Hostile = 2,      // hates or is fighting a player
        Shooting = 4,     // fired within the last second
        Animal = 8,
        Fleeing = 16,
        PlayerHorse = 32, // the host's own horse: shown, never hurt through co-op
        Blipped = 64,     // marked on the owner's map (mission characters, targets, enemies)
        Protected = 128,  // a story mission's ally: the owner's game ignores guests' hits on it, so copies can't be hurt
    }

    // What an NPC is busy with, beyond moving: copies act it out.
    public enum EntityAction : byte
    {
        None = 0,
        Scenario = 1,     // sitting, leaning, smoking, working...: Scenario says which
        HandsUp = 2,
        Cower = 3,
        Ragdoll = 4,      // knocked over, falling
        Hogtied = 5,
        Grappled = 6,     // tackled or held: the copy stays in the hold
        KnockedOut = 7,   // fistfight knockout: stays down on every screen
        Struck = 8,       // the owner just punched this ped: the copy flinches
        Lassoed = 9,      // the rope is on them; older builds treat an unknown action as down
        Fighting = 10,    // unarmed or melee brawling with the player Aim names
        Scripted = 11,    // a mission move-network, or the script froze the ped (RDO's Frozen, which that line never sent)
        Climbing = 12,    // a climb, a vault, or a ladder. Lassoer 1 = the ladder
        Swimming = 13,
        InCover = 14,     // Lassoer 1 = facing left
        Reloading = 15,
        Crouching = 16,   // still steers while they move
        Jumping = 17,     // a jump or a dive
    }

    public struct EntityState
    {
        public ushort Id;           // host-assigned, stable while the entity exists
        public EntityFlags Flags;
        public uint Model;
        public Vec3 Position;
        public float Heading;       // degrees
        public Vec3 Velocity;
        public byte HealthPct;      // 0-100 of max health
        public ushort MountId;      // Id of the horse it rides, 0 = on foot
        public uint Weapon;         // weapon hash in hand, 0 = none
        public byte Aim;            // player id the NPC is fighting, 0 = none
        public byte Shots;          // running count of shots fired (wraps at 256)
        public ushort VehicleId;    // vehicle it sits in (same id space), 0 = none
        public sbyte Seat;          // -1 = driver
        public uint Outfit;         // meta-ped outfit it wears, 0 = unknown
        public EntityAction Action;
        public uint Scenario;       // scenario type hash when Action is Scenario
        public byte Lassoer;        // Action Lassoed: player id holding the rope, 255 = an NPC, 0 = none (0.9.0-beta.8.7)

        public bool Dead => (Flags & EntityFlags.Dead) != 0;

        // The outfit already on this player's horse in the world snapshot. A wild
        // horse, a dead one, a different breed, or one too far away is not it.
        public const float OutfitMetres = 15f;

        public static uint PlayerOutfit(uint model, Vec3 at, IList<EntityState> rows)
        {
            if (model == 0 || rows == null) return 0;
            uint found = 0;
            float best = OutfitMetres;
            for (int i = 0; i < rows.Count; i++)
            {
                var e = rows[i];
                if (e.Dead || e.Model != model || e.Outfit == 0) continue;
                if ((e.Flags & EntityFlags.PlayerHorse) == 0) continue;
                float d = Vec3.Distance(e.Position, at);
                if (d < best) { best = d; found = e.Outfit; }
            }
            return found;
        }

        // 40 bytes on the wire: positions relative to the packet's origin. The last byte is who holds the rope.
        public const int WireSize = 2 + 1 + 4 + 6 + 2 + 3 + 1 + 2 + 4 + 1 + 1 + 2 + 1 + 4 + 1 + 4 + 1;

        internal void Write(BinaryWriter w, Vec3 origin)
        {
            w.Write(Id);
            w.Write((byte)Flags);
            w.Write(Model);
            Compact.WritePosition(w, Position, origin);
            w.Write((ushort)(((Heading % 360f) + 360f) % 360f * 100f));
            Compact.WriteVelocity(w, Velocity);
            w.Write(HealthPct);
            w.Write(MountId);
            w.Write(Weapon);
            w.Write(Aim);
            w.Write(Shots);
            w.Write(VehicleId);
            w.Write(Seat);
            w.Write(Outfit);
            w.Write((byte)Action);
            w.Write(Scenario);
            w.Write(Lassoer);
        }

        internal static EntityState Read(BinaryReader r, Vec3 origin) => new EntityState
        {
            Id = r.ReadUInt16(),
            Flags = (EntityFlags)r.ReadByte(),
            Model = r.ReadUInt32(),
            Position = Compact.ReadPosition(r, origin),
            Heading = r.ReadUInt16() / 100f,
            Velocity = Compact.ReadVelocity(r),
            HealthPct = r.ReadByte(),
            MountId = r.ReadUInt16(),
            Weapon = r.ReadUInt32(),
            Aim = r.ReadByte(),
            Shots = r.ReadByte(),
            VehicleId = r.ReadUInt16(),
            Seat = r.ReadSByte(),
            Outfit = r.ReadUInt32(),
            Action = (EntityAction)r.ReadByte(),
            Scenario = r.ReadUInt32(),
            Lassoer = r.ReadByte(),
        };
    }

    // Small encodings: positions as 2 cm steps from an origin (+-655 m),
    // velocities as 0.25 m/s steps (+-31.75 m/s), angles as hundredths.
    public static class Compact
    {
        public const float PositionStep = 0.02f;
        public const float MaxOffset = short.MaxValue * PositionStep;   // ~655 m
        public const float VelocityStep = 0.25f;

        public static bool InRange(Vec3 p, Vec3 origin) =>
            Math.Abs(p.X - origin.X) < MaxOffset && Math.Abs(p.Y - origin.Y) < MaxOffset && Math.Abs(p.Z - origin.Z) < MaxOffset;

        static short Step(float v, float step) => (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(v / step)));

        internal static void WritePosition(BinaryWriter w, Vec3 p, Vec3 o)
        {
            w.Write(Step(p.X - o.X, PositionStep)); w.Write(Step(p.Y - o.Y, PositionStep)); w.Write(Step(p.Z - o.Z, PositionStep));
        }

        internal static Vec3 ReadPosition(BinaryReader r, Vec3 o) =>
            new Vec3(o.X + r.ReadInt16() * PositionStep, o.Y + r.ReadInt16() * PositionStep, o.Z + r.ReadInt16() * PositionStep);

        static sbyte Vel(float v) => (sbyte)Math.Max(sbyte.MinValue, Math.Min(sbyte.MaxValue, Math.Round(v / VelocityStep)));

        internal static void WriteVelocity(BinaryWriter w, Vec3 v) { w.Write(Vel(v.X)); w.Write(Vel(v.Y)); w.Write(Vel(v.Z)); }

        internal static Vec3 ReadVelocity(BinaryReader r) =>
            new Vec3(r.ReadSByte() * VelocityStep, r.ReadSByte() * VelocityStep, r.ReadSByte() * VelocityStep);

        // Degrees in (-180, 180] as hundredths in a short.
        internal static short Angle(float deg)
        {
            float d = ((deg % 360f) + 540f) % 360f - 180f;
            return (short)Math.Round(d * 100f);
        }
    }

    [Flags]
    public enum VehicleFlags : byte
    {
        None = 0,
        Destroyed = 1,
        Boat = 2,
        Train = 4,
        Draft = 8,        // pulled by horses (wagons, carts, stagecoaches)
        Blipped = 16,     // marked on the owner's map (mission wagons, targets)
    }

    public struct VehicleState
    {
        public ushort Id;           // shares the id space with EntityState
        public uint Model;
        public Vec3 Position;
        public Vec3 Rotation;       // pitch, roll, yaw in degrees
        public Vec3 Velocity;
        public VehicleFlags Flags;
        public byte HealthPct;

        public const int WireSize = 2 + 4 + 6 + 6 + 3 + 1 + 1;   // 23

        internal void Write(BinaryWriter w, Vec3 origin)
        {
            w.Write(Id);
            w.Write(Model);
            Compact.WritePosition(w, Position, origin);
            w.Write(Compact.Angle(Rotation.X)); w.Write(Compact.Angle(Rotation.Y)); w.Write(Compact.Angle(Rotation.Z));
            Compact.WriteVelocity(w, Velocity);
            w.Write((byte)Flags);
            w.Write(HealthPct);
        }

        internal static VehicleState Read(BinaryReader r, Vec3 origin) => new VehicleState
        {
            Id = r.ReadUInt16(),
            Model = r.ReadUInt32(),
            Position = Compact.ReadPosition(r, origin),
            Rotation = new Vec3(r.ReadInt16() / 100f, r.ReadInt16() / 100f, r.ReadInt16() / 100f),
            Velocity = Compact.ReadVelocity(r),
            Flags = (VehicleFlags)r.ReadByte(),
            HealthPct = r.ReadByte(),
        };
    }

    // A train, sent as its configuration (which carriages) plus where it is on
    // the track and how fast it goes; the other game builds its own copy.
    public struct TrainState
    {
        public ushort Id;           // shares the id space with the others
        public uint Config;         // train configuration hash
        public Vec3 Position;       // the engine
        public float Speed;         // m/s, signed: + = the train's own direction
        public bool Direction;
        public byte Cars;

        public const int WireSize = 2 + 4 + 6 + 2 + 1 + 1;   // 16

        internal void Write(BinaryWriter w, Vec3 origin)
        {
            w.Write(Id);
            w.Write(Config);
            Compact.WritePosition(w, Position, origin);
            w.Write((short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(Speed * 100f))));
            w.Write((byte)(Direction ? 1 : 0));
            w.Write(Cars);
        }

        internal static TrainState Read(BinaryReader r, Vec3 origin) => new TrainState
        {
            Id = r.ReadUInt16(),
            Config = r.ReadUInt32(),
            Position = Compact.ReadPosition(r, origin),
            Speed = r.ReadInt16() / 100f,
            Direction = r.ReadByte() != 0,
            Cars = r.ReadByte(),
        };
    }

    public struct WorldSnapshot
    {
        public uint Seq;
        public byte Part, PartCount;   // a snapshot is sent as one or more packets
        public List<EntityState> Entities;
        public List<VehicleState> Vehicles;
        public List<TrainState> Trains;
        public const int MaxEntities = 192;   // a big gunfight reaches the guests whole; story people still go first
        public const int MaxParts = 16;   // more than a full snapshot ever needs
        public const int MaxVehicles = 16;
        public const int MaxTrains = 4;
    }

    // Puts a snapshot's parts back together. A snapshot with a lost part is
    // dropped (the next one is 50 ms away), never shown half-empty.
    public sealed class WorldAssembler
    {
        sealed class Pending
        {
            public uint Seq;
            public WorldSnapshot[] Parts;
            public int Have;
        }

        readonly Dictionary<byte, Pending> _bySender = new Dictionary<byte, Pending>();
        readonly Dictionary<byte, uint> _lastDone = new Dictionary<byte, uint>();

        public bool Add(byte from, WorldSnapshot part, out WorldSnapshot whole)
        {
            whole = default(WorldSnapshot);
            if (part.PartCount == 0 || part.Part >= part.PartCount) return false;
            if (_lastDone.TryGetValue(from, out var done) && part.Seq <= done) return false;
            if (!_bySender.TryGetValue(from, out var p) || part.Seq > p.Seq)
                _bySender[from] = p = new Pending { Seq = part.Seq, Parts = new WorldSnapshot[part.PartCount] };
            else if (part.Seq < p.Seq || p.Parts.Length != part.PartCount) return false;
            if (p.Parts[part.Part].PartCount != 0) return false;   // duplicate
            p.Parts[part.Part] = part;
            if (++p.Have < p.Parts.Length) return false;

            whole = new WorldSnapshot { Seq = p.Seq, PartCount = 1, Entities = new List<EntityState>(),
                                        Vehicles = new List<VehicleState>(), Trains = new List<TrainState>() };
            foreach (var x in p.Parts)
            {
                whole.Entities.AddRange(x.Entities ?? new List<EntityState>());
                whole.Vehicles.AddRange(x.Vehicles ?? new List<VehicleState>());
                whole.Trains.AddRange(x.Trains ?? new List<TrainState>());
            }
            // Whatever the sender claimed, never more than a full snapshot.
            whole.Entities = whole.Entities.Take(WorldSnapshot.MaxEntities).ToList();
            whole.Vehicles = whole.Vehicles.Take(WorldSnapshot.MaxVehicles).ToList();
            whole.Trains = whole.Trains.Take(WorldSnapshot.MaxTrains).ToList();
            _bySender.Remove(from);
            _lastDone[from] = p.Seq;
            return true;
        }

        public void Forget(byte from)
        {
            _bySender.Remove(from);
            _lastDone.Remove(from);
        }
    }

    // One piece of a character's look: the model part, its textures and colours.
    public struct MetaTag
    {
        public uint Drawable, Albedo, Normal, Material, Palette;
        public byte Tint0, Tint1, Tint2;
        public const int WireSize = 5 * 4 + 3;
    }

    // A player's whole look, sent when it changes (and now and then for late
    // joiners) so the others' puppets wear the same clothes. A horse's tack goes
    // as an EntityLook with id 0 instead (CoopScript MountLookId).
    public struct Appearance
    {
        public uint Model;
        public List<MetaTag> Tags;
        public const int MaxTags = 48;

        // Cheap fingerprint to notice changes. The order the game lists the pieces in isn't
        // stable for every outfit, so each piece is hashed on its own and the hashes are added:
        // the same pieces in another order give the same signature.
        public uint Signature()
        {
            uint h = 2166136261u ^ Model;
            foreach (var t in Tags ?? new List<MetaTag>())
            {
                uint p = 2166136261u;
                foreach (uint v in new[] { t.Drawable, t.Albedo, t.Normal, t.Material, t.Palette, (uint)(t.Tint0 | t.Tint1 << 8 | t.Tint2 << 16) })
                    p = (p ^ v) * 16777619u;
                h += p;
            }
            return h;
        }
    }

    // A knocked-off hat is fewer pieces. That rebuild waits less than a whole outfit change.
    public static class LookPace
    {
        public static int WaitMs(int had, int have) => have < had ? 400 : 5000;
    }

    // A herd that is already running keeps its pace. One that has only turned takes the owner's heading.
    public static class HerdRun
    {
        public static Vec3 Run(Vec3 velocity, float headingDeg, bool fleeing)
        {
            if (!fleeing || velocity.Length >= 1f) return velocity;
            double r = headingDeg * Math.PI / 180.0;
            return new Vec3((float)Math.Sin(r) * 3f, (float)Math.Cos(r) * 3f, velocity.Z);
        }
    }

    // When to send our look: the first time, when it has changed and held for two looks in a
    // row, and now and then for late joiners. A look that reads differently every time (some
    // outfits do) is never sent twice a second: every send makes the others rebuild the
    // stand-in's clothes, which freezes it in a T-pose while it keeps happening.
    public sealed class LookSender
    {
        public const int RepeatMs = 4000;   // clothes and facial hair again, not twice a second
        uint _sent, _pending;
        long _sentAt = long.MinValue / 2;   // "long ago" without overflowing now - _sentAt

        public uint Sent => _sent;

        /// <summary>True when this look should go out now; changed says whether it's a new look (for the log).</summary>
        public bool ShouldSend(uint sig, long now, out bool changed)
        {
            bool due = now - _sentAt >= RepeatMs;
            if (_sent == 0)
            {
                changed = true;
                _sent = sig; _pending = 0; _sentAt = now;
                return true;
            }
            changed = false;
            // A mustache or coat that reads differently for one look stays unsent.
            // The repeat publishes only the look that held.
            if (sig != _sent && sig != _pending) { _pending = sig; return false; }
            if (sig != _sent) changed = true;
            else if (!due) return false;
            _sent = sig; _pending = 0; _sentAt = now;
            return true;
        }

        /// <summary>Someone joined: our look goes out again at the next look.</summary>
        public void Resend() { _sentAt = long.MinValue / 2; }
    }

    // A hit, either on an NPC (sent to the game that runs it) or on a player's
    // character in someone else's world (sent to that player, EntityId 0).
    public struct Hit
    {
        public uint Seq;            // per sender; each hit is sent twice, receiver drops repeats
        public ushort EntityId;
        public short Damage;
        public int Bone;
        public uint Weapon;         // what the shooter had in hand (0 = unknown), for enRage's grudges

        public const int HeadBone = 21030;   // SKEL_Head
        public const short Kill = short.MaxValue;   // we killed our copy outright (fists, a finishing move): the owner's NPC dies too
        public const int MaxDamage = 1000;          // no gun does more
        /// <summary>A hit's damage worth applying: a gun's, or the kill marker. Anything else is a bad packet.</summary>
        public static bool Sane(short damage) => damage >= 1 && (damage <= MaxDamage || damage == Kill);
    }

    // A mission coach belongs to the host's world. The guest does not drive it,
    // and a second one of theirs is not the coach the party uses.
    public static class CoachShare
    {
        public static bool HostDrives(bool story, int hostVehicle, int thisVehicle, bool draft) =>
            story && draft && hostVehicle != 0 && hostVehicle == thisVehicle;

        public static bool SecondCoach(bool story, bool draft, bool sameModelNear, bool playerInside) =>
            story && draft && sameModelNear && !playerInside;

        // The owner's wagon is already wrecked. The copy is wrecked once, not every tick.
        public static bool Wreck(bool destroyed, bool already) => destroyed && !already;

        // A dented body is the health both screens keep. A body the game did not report is not a wreck.
        public static byte Dent(int entityPct, float body, float bodyFull)
        {
            if (entityPct < 0) entityPct = 0;
            if (entityPct > 100) entityPct = 100;
            if (float.IsNaN(body) || body <= 1f || bodyFull <= 1f) return (byte)entityPct;
            int bodyPct = (int)(body * 100f / bodyFull);
            if (bodyPct < 0) bodyPct = 0;
            if (bodyPct > 100) bodyPct = 100;
            return (byte)Math.Min(entityPct, bodyPct);
        }

        public static float Body(byte pct, float full)
        {
            if (full <= 1f) full = 1000f;
            if (pct > 100) pct = 100;
            return full * pct / 100f;
        }
    }

    // A swim or a dive. The stand-in may enter the water instead of running over it.
    public static class SwimShare
    {
        public static bool In(PoseFlags pose) =>
            (pose & (PoseFlags.Swimming | PoseFlags.Diving)) != 0;

        // Under the surface is a swim even when the surface stroke is not set.
        public static bool StrokePose(bool swimming, bool underwater) => swimming || underwater;

        public static float Stroke(bool horse, float speed)
        {
            if (float.IsNaN(speed) || speed < 0f) speed = 0f;
            if (horse) return speed < 1.2f ? 1.2f : speed > 4f ? 4f : speed;
            return speed > 3.5f ? 2f : 1f;
        }
    }

    // One person to a seat. The same vehicle and the same seat is already taken.
    public static class SeatShare
    {
        public static bool Taken(ushort vehicle, int seat, ushort mine, int mySeat) =>
            vehicle != 0 && vehicle == mine && seat == mySeat;

        // A canoe can report no passenger seats and still have the second seat. A wagon uses the count it reports.
        public static int LastPassenger(bool boat, int maxPassengers)
        {
            if (maxPassengers < 0) maxPassengers = 0;
            int last = maxPassengers - 1;
            if (boat && last < 0) return 0;
            return last;
        }

        public static bool Fits(bool boat, int seat, int maxPassengers) =>
            seat >= -1 && seat <= LastPassenger(boat, maxPassengers);
    }

    // A draft team that is short a horse. The harness index is the one that is gone.
    public static class TeamLoose
    {
        public static bool Short(int expected, int actual) =>
            expected > 0 && actual >= 0 && actual < expected;

        public static int LooseIndex(int expected, int actual)
        {
            if (!Short(expected, actual)) return -1;
            int index = expected - 1;
            if (index > 3) index = 3;
            return index;
        }

        public static string Line(int index) =>
            "team " + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("team ")) return false;
            if (!int.TryParse(text.Substring(5), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out index))
                return false;
            return index >= 0 && index <= 3;
        }
    }

    // A hogtied person on the shoulder. State 5 is carried by a person. State 7 is the horse, and that place is not guessed.
    public static class ShoulderCarry
    {
        public const int ByPerson = 5;
        public const int OnHorse = 7;
        public const int BeingCut = 10;

        public static bool OnShoulder(int state) => state == ByPerson;

        public static bool StowedOnHorse(int state) => state == OnHorse;

        public static bool Cutting(int state) => state == BeingCut;

        public static string Line(bool on) => on ? "shoulder" : "shoulder 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "shoulder";
            return on || text == "shoulder 0";
        }
    }

    public static class ShoulderHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // The combat-ready walk. Action mode counts. First person counts only with a weapon out.
    public static class StanceWalk
    {
        public static bool Ready(bool actionMode, bool firstPerson, bool armed) =>
            actionMode || (firstPerson && armed);

        public static string Line(bool on) => on ? "stance" : "stance 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "stance";
            return on || text == "stance 0";
        }
    }

    public static class StanceHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    public static class CutHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;

        public static string Line(bool on) => on ? "free" : "free 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "free";
            return on || text == "free 0";
        }
    }

    // Hands up, cowering, or being dragged. The hands task index is the one the crowd scan already uses.
    public static class BodyYield
    {
        public const int HandsTask = 0;

        public static bool Hands(bool taskActive) => taskActive;

        public static bool Cowering(bool cowering) => cowering;

        public static bool Dragged(bool dragged) => dragged;

        public static string HandsLine(bool on) => on ? "hands" : "hands 0";

        public static string CowerLine(bool on) => on ? "cower" : "cower 0";

        public static string DragLine(bool on) => on ? "pulled" : "pulled 0";

        public static bool ReadHands(string text, out bool on)
        {
            on = text == "hands";
            return on || text == "hands 0";
        }

        public static bool ReadCower(string text, out bool on)
        {
            on = text == "cower";
            return on || text == "cower 0";
        }

        public static bool ReadDrag(string text, out bool on)
        {
            on = text == "pulled";
            return on || text == "pulled 0";
        }
    }

    // A horse standing in a scenario. The hash is the one the owner's horse is already using. 0 clears it.
    public static class HorseGraze
    {
        public static bool Resting(bool scenario, uint hash, float speed) =>
            scenario && hash != 0 && !float.IsNaN(speed) && speed >= 0f && speed < 0.5f;

        public static string Line(uint hash) =>
            "graze " + hash.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out uint hash)
        {
            hash = 0;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("graze ")) return false;
            return uint.TryParse(text.Substring(6), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out hash);
        }
    }

    public static class GrazeHeard
    {
        static byte _who;
        static uint _hash;

        public static void Hear(byte who, uint hash)
        {
            if (who == 0) return;
            _who = who;
            _hash = hash;
        }

        public static uint Hash(byte who) => who != 0 && who == _who ? _hash : 0;
    }

    // A horse on the ground, still alive. A dead horse is not rolled.
    public static class HorseRoll
    {
        public static bool Rolling(bool ragdoll, bool dead) => ragdoll && !dead;

        public static string Line(bool on) => on ? "roll" : "roll 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "roll";
            return on || text == "roll 0";
        }
    }

    public static class RollHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Studying when that is a task and not already a scenario the pose carries.
    public static class StudyPose
    {
        public static bool Inspecting(bool task, uint scenario) => task && scenario == 0;

        public static string Line(bool on) => on ? "study" : "study 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "study";
            return on || text == "study 0";
        }
    }

    public static class StudyHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // The twirl kit they already have equipped. 0 takes it off. The spin itself is not guessed.
    public static class GunTrick
    {
        public static string Line(uint hash) => "twirl " + hash;

        public static bool Read(string text, out uint hash)
        {
            hash = 0;
            if (text == null || !text.StartsWith("twirl ")) return false;
            return uint.TryParse(text.Substring(6), out hash);
        }
    }

    public static class TwirlHeard
    {
        static byte _who;
        static uint _hash;
        static bool _set;

        public static void Hear(byte who, uint hash)
        {
            if (who == 0) return;
            _who = who;
            _hash = hash;
            _set = true;
        }

        public static bool For(byte who, out uint hash)
        {
            hash = who != 0 && who == _who && _set ? _hash : 0;
            return who != 0 && who == _who && _set;
        }
    }

    // Brushing or patting. The interaction type hash is not in this tree, so the stand-in only stays put.
    public static class HorsePat
    {
        public static bool Patting(bool running) => running;

        public static string Line(bool on) => on ? "pat" : "pat 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "pat";
            return on || text == "pat 0";
        }
    }

    public static class PatHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // The five grapple styles named on the setter. Anything else stays local.
    public static class GrappleHold
    {
        public static bool Known(uint style, uint face, uint back, uint wall, uint drag, uint mounted) =>
            style != 0 && (style == face || style == back || style == wall || style == drag || style == mounted);

        public static string Line(uint style) => "grip " + style;

        public static bool Read(string text, out uint style)
        {
            style = 0;
            if (text == null || !text.StartsWith("grip ")) return false;
            return uint.TryParse(text.Substring(5), out style);
        }
    }

    public static class GripHeard
    {
        static byte _who;
        static uint _style;

        public static void Hear(byte who, uint style)
        {
            if (who == 0) return;
            _who = who;
            _style = style;
        }

        public static uint Style(byte who) => who != 0 && who == _who ? _style : 0;
    }

    // Fatally hurt, and not already the downed or dead flag.
    public static class FatalFall
    {
        public static bool Falling(bool fatal, bool dead) => fatal && !dead;

        public static string Line(bool on) => on ? "fatal" : "fatal 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "fatal";
            return on || text == "fatal 0";
        }
    }

    public static class FatalHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Pulled off a horse. A voluntary get-off is the dismount the packet already sends.
    public static class HorseJack
    {
        public static bool Off(bool jacked, bool mounted) => jacked && mounted;

        public static string Line(bool on) => on ? "jacked" : "jacked 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "jacked";
            return on || text == "jacked 0";
        }
    }

    public static class JackHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Poor, good, or perfect on the hide. The enum is 0, 1, 2.
    public static class PeltWear
    {
        public static bool Known(int cleanliness) => cleanliness >= 0 && cleanliness <= 2;

        public static string Line(int cleanliness) => "hide " + cleanliness;

        public static bool Read(string text, out int cleanliness)
        {
            cleanliness = -1;
            if (text == null || !text.StartsWith("hide ")) return false;
            return int.TryParse(text.Substring(5), out cleanliness) && Known(cleanliness);
        }
    }

    public static class HideHeard
    {
        static byte _who;
        static int _clean = -1;

        public static void Hear(byte who, int cleanliness)
        {
            if (who == 0 || !PeltWear.Known(cleanliness)) return;
            _who = who;
            _clean = cleanliness;
        }

        public static int Clean(byte who) => who != 0 && who == _who ? _clean : -1;
    }

    // Common, rare, or legendary. The enum is 0, 1, 2.
    public static class AnimalRank
    {
        public const int Common = 0, Rare = 1, Legendary = 2;

        public static bool Known(int rank) => rank >= Common && rank <= Legendary;

        public static string Line(int rank) => "rare " + rank;

        public static bool Read(string text, out int rank)
        {
            rank = -1;
            if (text == null || !text.StartsWith("rare ")) return false;
            return int.TryParse(text.Substring(5), out rank) && Known(rank);
        }
    }

    public static class RareHeard
    {
        static byte _who;
        static int _rank = -1;

        public static void Hear(byte who, int rank)
        {
            if (who == 0 || !AnimalRank.Known(rank)) return;
            _who = who;
            _rank = rank;
        }

        public static int Rank(byte who) => who != 0 && who == _who ? _rank : -1;
    }

    // A wild horse runs and bucks until it is no longer wild. The copy is the horse already there.
    public static class HorseWild
    {
        public static bool Untamed(bool wild, bool horse) => wild && horse;

        public static string Line(bool on) => on ? "wild" : "wild 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "wild";
            return on || text == "wild 0";
        }
    }

    public static class WildHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Bonding rank. The attribute is PA_BONDING, the eighth entry, and a horse's rank runs 0 through 4.
    public static class HorseBond
    {
        public const int Index = 7;
        public const int Max = 4;

        public static bool Known(int rank) => rank >= 0 && rank <= Max;

        public static string Line(int rank) => "bond " + rank;

        public static bool Read(string text, out int rank)
        {
            rank = -1;
            if (text == null || !text.StartsWith("bond ")) return false;
            return int.TryParse(text.Substring(5), out rank) && Known(rank);
        }
    }

    public static class BondHeard
    {
        static byte _who;
        static int _rank = -1;

        public static void Hear(byte who, int rank)
        {
            if (who == 0 || !HorseBond.Known(rank)) return;
            _who = who;
            _rank = rank;
        }

        public static int Rank(byte who) => who != 0 && who == _who ? _rank : -1;
    }

    // Courage, agility, speed, and acceleration. The attributes are PA_COURAGE through PA_ACCELERATION.
    public static class HorsePace
    {
        public const int Courage = 3, Agility = 4, Speed = 5, Accel = 6;
        public const int Max = 10;

        public static bool Known(int rank) => rank >= 0 && rank <= Max;

        public static bool Pair(int courage, int agility, int speed, int accel) =>
            Known(courage) && Known(agility) && Known(speed) && Known(accel);

        public static string Line(int courage, int agility, int speed, int accel) =>
            "pace " + courage + " " + agility + " " + speed + " " + accel;

        public static bool Read(string text, out int courage, out int agility, out int speed, out int accel)
        {
            courage = agility = speed = accel = -1;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("pace ")) return false;
            string[] bits = text.Substring(5).Split(' ');
            if (bits.Length != 4) return false;
            return int.TryParse(bits[0], out courage) && int.TryParse(bits[1], out agility)
                && int.TryParse(bits[2], out speed) && int.TryParse(bits[3], out accel)
                && Pair(courage, agility, speed, accel);
        }
    }

    public static class PaceHeard
    {
        static byte _who;
        static int _courage = -1, _agility = -1, _speed = -1, _accel = -1;

        public static void Hear(byte who, int courage, int agility, int speed, int accel)
        {
            if (who == 0 || !HorsePace.Pair(courage, agility, speed, accel)) return;
            _who = who;
            _courage = courage;
            _agility = agility;
            _speed = speed;
            _accel = accel;
        }

        public static bool For(byte who, out int courage, out int agility, out int speed, out int accel)
        {
            if (who != 0 && who == _who && HorsePace.Pair(_courage, _agility, _speed, _accel))
            {
                courage = _courage;
                agility = _agility;
                speed = _speed;
                accel = _accel;
                return true;
            }
            courage = agility = speed = accel = -1;
            return false;
        }
    }

    // The health and stamina rings. The fill is already a byte. These are PA_HEALTH and PA_STAMINA, 0 through 10.
    public static class HorseRings
    {
        public const int Health = 0, Stamina = 1;
        public const int Max = 10;

        public static bool Known(int rank) => rank >= 0 && rank <= Max;

        public static bool Pair(int health, int stamina) => Known(health) && Known(stamina);

        public static string Line(int health, int stamina) => "rings " + health + " " + stamina;

        public static bool Read(string text, out int health, out int stamina)
        {
            health = stamina = -1;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("rings ")) return false;
            string[] bits = text.Substring(6).Split(' ');
            if (bits.Length != 2) return false;
            return int.TryParse(bits[0], out health) && int.TryParse(bits[1], out stamina) && Pair(health, stamina);
        }
    }

    public static class RingsHeard
    {
        static byte _who;
        static int _health = -1, _stamina = -1;

        public static void Hear(byte who, int health, int stamina)
        {
            if (who == 0 || !HorseRings.Pair(health, stamina)) return;
            _who = who;
            _health = health;
            _stamina = stamina;
        }

        public static bool For(byte who, out int health, out int stamina)
        {
            if (who != 0 && who == _who && HorseRings.Pair(_health, _stamina))
            {
                health = _health;
                stamina = _stamina;
                return true;
            }
            health = stamina = -1;
            return false;
        }
    }

    // Mud on the horse. The same 0 through 255 the rider's clothes already use.
    public static class HorseMud
    {
        public const int Max = 255;

        public static bool Known(int level) => level >= 0 && level <= Max;

        public static string Line(int level) => "mud " + level;

        public static bool Read(string text, out int level)
        {
            level = -1;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("mud ")) return false;
            return int.TryParse(text.Substring(4), out level) && Known(level);
        }
    }

    public static class MudHeard
    {
        static byte _who;
        static int _level = -1;

        public static void Hear(byte who, int level)
        {
            if (who == 0 || !HorseMud.Known(level)) return;
            _who = who;
            _level = level;
        }

        public static int Level(byte who) => who != 0 && who == _who ? _level : -1;
    }

    // Using an item on foot. The item task stays out. The stand-in holds still for it.
    public static class ItemUse
    {
        public static bool Using(bool interaction, bool dead, bool mounted) => interaction && !dead && !mounted;

        public static string Line(bool on) => on ? "use" : "use 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "use";
            return on || text == "use 0";
        }
    }

    public static class UseHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // The gun is in the holster. Aiming has it back in the hand.
    public static class Holstered
    {
        public static bool Away(bool holstered, bool aiming) => holstered && !aiming;

        public static string Line(bool on) => on ? "sheath" : "sheath 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "sheath";
            return on || text == "sheath 0";
        }
    }

    public static class SheathHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Setting a charge. The plant task can leave a second bomb, so the stand-in only stays put.
    public static class BombPlant
    {
        public static bool Planting(bool task) => task;

        public static string Line(bool on) => on ? "plant" : "plant 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "plant";
            return on || text == "plant 0";
        }
    }

    public static class PlantHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Breaking a horse. The enum value is ATS_BREAKING_ACTIVE. The rear is action 1.
    public static class HorseBreak
    {
        public const int Active = 6;

        public static bool Breaking(int state, bool mounted) => state == Active && mounted;

        public static string Line(bool on) => on ? "buck" : "buck 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "buck";
            return on || text == "buck 0";
        }
    }

    public static class BuckHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Thrown from a wagon. A horse jack is a different notice.
    public static class WagonKnock
    {
        public static bool Thrown(bool inVehicle, bool ragdoll, bool dead) => inVehicle && ragdoll && !dead;

        public static string Line(bool on) => on ? "knock" : "knock 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "knock";
            return on || text == "knock 0";
        }
    }

    public static class KnockHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    // Human brawling styles named on the setter. Animal styles stay off the stand-in.
    public static class BrawlStyle
    {
        static readonly uint[] Human =
        {
            0x69C76C14u, 0x3900654Cu, 0x4514DB61u, 0x6A3BB2C2u, 0x4DAFDD84u, 0xD0CECFF2u,
            0x1F0BB27Au, 0x25B5F931u, 0x78BAEF07u, 0xF9E77D2Du, 0x687BF19Fu, 0x3C6A802Fu,
            0xC4CABB1Bu, 0x431AEF77u,
        };

        public static bool HumanStyle(uint style)
        {
            if (style == 0) return false;
            for (int i = 0; i < Human.Length; i++) if (Human[i] == style) return true;
            return false;
        }

        public static string Line(uint style) => "style " + style;

        public static bool Read(string text, out uint style)
        {
            style = 0;
            if (text == null || !text.StartsWith("style ")) return false;
            return uint.TryParse(text.Substring(6), out style) && HumanStyle(style);
        }
    }

    public static class StyleHeard
    {
        static byte _who;
        static uint _style;

        public static void Hear(byte who, uint style)
        {
            if (who == 0 || !BrawlStyle.HumanStyle(style)) return;
            _who = who;
            _style = style;
        }

        public static uint Style(byte who) => who != 0 && who == _who ? _style : 0;
    }

    // Getting up after a fall. The get-up is the game's own. This only stops the walk.
    public static class GettingUp
    {
        public static bool Rising(bool gettingUp, bool dead, bool mounted) => gettingUp && !dead && !mounted;

        public static string Line(bool on) => on ? "rise" : "rise 0";

        public static bool Read(string text, out bool on)
        {
            on = text == "rise";
            return on || text == "rise 0";
        }
    }

    public static class RiseHeard
    {
        static byte _who;
        static bool _on;

        public static void Hear(byte who, bool on)
        {
            if (who == 0) return;
            _who = who;
            _on = on;
        }

        public static bool On(byte who) => who != 0 && who == _who && _on;
    }

    public static class YieldHeard
    {
        const int HandsBit = 1, CowerBit = 2, DragBit = 4;
        static readonly System.Collections.Generic.Dictionary<byte, int> _mode = new System.Collections.Generic.Dictionary<byte, int>();

        public static void Hands(byte who, bool on) => Set(who, HandsBit, on);

        public static void Cower(byte who, bool on) => Set(who, CowerBit, on);

        public static void Drag(byte who, bool on) => Set(who, DragBit, on);

        public static bool HandsOn(byte who) => Has(who, HandsBit);

        public static bool CowerOn(byte who) => Has(who, CowerBit);

        public static bool DragOn(byte who) => Has(who, DragBit);

        static void Set(byte who, int bit, bool on)
        {
            if (who == 0) return;
            _mode.TryGetValue(who, out int mode);
            mode = on ? mode | bit : mode & ~bit;
            if (mode == 0) _mode.Remove(who);
            else _mode[who] = mode;
        }

        static bool Has(byte who, int bit) => who != 0 && _mode.TryGetValue(who, out int mode) && (mode & bit) != 0;
    }

    public static class TeamHeard
    {
        public static byte Who;
        public static int Index = -1;
        public static long Until;

        public static void Hear(byte who, int index, long now)
        {
            if (who == 0 || index < 0 || index > 3) return;
            Who = who;
            Index = index;
            Until = now + 8000;
        }

        public static bool For(byte who, long now, out int index)
        {
            index = Index;
            return who != 0 && who == Who && index >= 0 && now < Until;
        }

        public static void Spent(byte who)
        {
            if (who == Who) Until = 0;
        }
    }

    // A player horse that is already dead, with no body left here, is not spawned again.
    public static class HorseStay
    {
        public static bool LeaveDead(bool playerHorse, bool dead, bool haveBody) =>
            playerHorse && dead && !haveBody;
    }

    // The saddle horse, the active horse, and the one being ridden stay. A handle change during a mount does not swap them.
    // The extra horse sometimes appears a few seconds after the mount. The watch stays open for that.
    public static class HorseWatch
    {
        public const int Ms = 12000;
    }

    public static class HorseKeep
    {
        public static bool Spare(bool saddle, bool active, bool riding) => saddle || active || riding;

        public static bool PutBack(bool stillSaddle, float fromMount, float fromWhereItWas) =>
            stillSaddle && !float.IsNaN(fromMount) && !float.IsNaN(fromWhereItWas) && fromMount > 12f && fromWhereItWas > 12f;
    }

    // A one-frame drop of the host's story share does not bring the guest's own mission people back.
    public static class StoryFlicker
    {
        public const int GraceMs = 1500;

        public static bool Still(bool sharing, long lastShared, long now)
        {
            if (sharing) return true;
            if (lastShared == 0) return false;
            long age = unchecked(now - lastShared);
            return age >= 0 && age < GraceMs;
        }
    }

    // A reload that starts while they are already in cover stays there. The standing reload is the one out of cover.
    public static class CoverReload
    {
        public static bool Stay(bool inCover) => inCover;
    }

    // The fuse is lit before the weapon packet arrives. The stick is in the hand for those four seconds.
    public static class FuseHeard
    {
        public const int HoldMs = 4000;
        static byte _who;
        static long _until;

        public static void Hear(byte who, long now)
        {
            if (who == 0) return;
            _who = who;
            _until = now + HoldMs;
        }

        public static bool Lit(byte who, long now) => who != 0 && who == _who && now < _until;

        public static uint Hand(uint packetWeapon, uint dynamite, bool lit) =>
            lit && dynamite != 0 && packetWeapon != dynamite ? dynamite : packetWeapon;
    }
}
