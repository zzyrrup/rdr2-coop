// What a partner carries, as their game sends it (0.8.0, [Visuals] Carrying): PlayerState.Carrying is
// the model (for a pelt stowed on a horse, the pelt's item hash) and CarryKind says where it is.
// These rules decide where our copy of it goes; pure, so they're tested without the game.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class Carry
    {
        public const byte Nothing = 0, Shoulder = 1, Horse = 2;   // CarryKind place, in the low two bits
        // What the pickup is doing, in bits 2-4. Held is 0, so a plain Shoulder (1) or Horse (2) is unchanged.
        public const byte PhaseHeld = 0, PhasePickup = 1, PhaseDrop = 2, PhaseThrow = 3, PhaseStow = 4, PhaseUnstow = 5;
        // eCarriableState values the game reports (GET_CARRIABLE_ENTITY_STATE).
        const int StatePickup = 4, StateDrop = 6, StateStow = 8, StateUnstow = 9;

        // Low two bits are the place. Anything else (0, 3, a 0.7.x zero) is nothing.
        public static byte Place(byte kind)
        {
            byte p = (byte)(kind & 3);
            return p == Shoulder || p == Horse ? p : Nothing;
        }

        public static byte Phase(byte kind) => (byte)((kind >> 2) & 7);
        // Bits 5-6 are the horse slot (0 centre, 1 left, 2 right). Bit 7 set: a hogtied person, not a dead body.
        public static int Slot(byte kind) => (kind >> 5) & 3;
        public static bool Hogtied(byte kind) => (kind & 128) != 0;

        public static byte Pack(byte place, byte phase, int slot, bool hogtied)
        {
            if (place != Shoulder && place != Horse) return Nothing;
            if (phase > PhaseUnstow) phase = PhaseHeld;
            if (slot < 0) slot = 0;
            if (slot > 3) slot = 3;
            return (byte)(place | ((phase & 7) << 2) | ((slot & 3) << 5) | (hogtied ? 128 : 0));
        }

        // _GET_OPTIMAL_CARRY_CONFIG index. 0 is the shoulder. 1 is hogtied, and only for a living person.
        // 2 is stowed on a mount. Asking a horse for 0 is the shoulder pose stuck through its side.
        public static int ConfigIndex(byte place, bool hogtied)
        {
            if (hogtied) return 1;
            return place == Horse ? 2 : 0;
        }

        // The game's carriable state, plus whether the body is already moving fast (a throw, not a put-down).
        public static byte PhaseOf(int state, bool fast)
        {
            if (state == StatePickup) return PhasePickup;
            if (state == StateDrop) return fast ? PhaseThrow : PhaseDrop;
            if (state == StateStow) return PhaseStow;
            if (state == StateUnstow) return PhaseUnstow;
            return PhaseHeld;
        }

        // What the game says is in their hands. On a horse that is the saddle load. On foot it is the shoulder.
        public static byte CapturedPlace(bool riding, bool inHand) =>
            !inHand ? Nothing : riding ? Horse : Shoulder;

        // On the shoulder only on foot (not riding, behind a rider, in a vehicle, down or dead). A horse's load stays on
        // their horse, ridden or waiting for them ([Visuals] Horses); with no horse of theirs here it shows
        // nowhere. Players on 0.7.x send 0 and a bad packet anything at all: both mean nothing.
        public static byte Where(PlayerState s)
        {
            if (s.Carrying == 0) return Nothing;
            byte place = Place(s.CarryKind);
            if (place == Horse) return Horse;
            bool onFoot = !s.Mounted && s.RidingWith == 0 && s.VehicleId == 0 && (s.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0;
            return place == Shoulder && onFoot ? Shoulder : Nothing;
        }

        // Where a pinned copy sits when the game won't run the carry task. Bone ids are the game's
        // (SKEL_Spine3, SKEL_Saddle). One pose per place: calling it again is the same attach, so it doesn't twitch.
        public struct Hitch
        {
            public int Bone;
            public float X, Y, Z, Pitch, Roll, Yaw;
        }

        public static Hitch Pin(byte place, int slot, bool human, bool animal)
        {
            if (place == Horse)
            {
                // Sides hang on the flank, legs down. The centre one lies across the rump, up on the
                // horse: the old pose sat the origin in the saddle, so the legs came out through the barrel.
                if (slot == 1 || slot == 2)
                {
                    float side = slot == 1 ? -0.48f : 0.48f;
                    return new Hitch { Bone = 29245, X = side, Y = -0.18f, Z = 0.12f, Pitch = 0f, Roll = 90f, Yaw = 0f };
                }
                return new Hitch { Bone = 29245, X = 0f, Y = -0.52f, Z = 0.46f, Pitch = 0f, Roll = human ? 90f : 80f, Yaw = 90f };
            }
            return new Hitch { Bone = 14413, X = 0.05f, Y = 0.12f, Z = 0.18f, Pitch = 0f, Roll = human ? 90f : 0f, Yaw = animal ? 80f : 0f };
        }

        // Which of the things a horse carries is the biggest (by size); -1 when there are none.
        public static int Biggest(IList<float> sizes)
        {
            int best = -1;
            float most = 0f;
            for (int i = 0; i < sizes.Count; i++)
            {
                float v = float.IsNaN(sizes[i]) ? -1f : sizes[i];   // a bad size still counts, but loses
                if (best < 0 || v > most) { best = i; most = v; }
            }
            return best;
        }
    }
}
