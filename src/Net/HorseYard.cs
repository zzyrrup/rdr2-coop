// Riding together, a paid horse, and a stable book. No horse is created here.
using System;

namespace RDR2Coop.Net
{
    public static class RideFormation
    {
        public static bool Known(string shape) => shape == "line" || shape == "pair" || shape == "wedge";

        // Metres right of the leader, and metres behind. Index 1 is the first rider.
        public static void Slot(string shape, int index, out float right, out float back)
        {
            if (index < 1) index = 1;
            if (shape == "pair") { right = index % 2 == 0 ? -3f : 3f; back = 0f; return; }
            if (shape == "wedge")
            {
                int row = (index + 1) / 2;
                right = (index % 2 == 0 ? -3f : 3f) * row;
                back = 4f * row;
                return;
            }
            right = 0f;
            back = 4f * index;
        }

        // Heading is degrees, the same way the game reports it: 0 faces north.
        public static Vec3 Place(Vec3 origin, float headingDeg, float right, float back)
        {
            double r = headingDeg * Math.PI / 180.0;
            float fx = (float)Math.Sin(r), fy = (float)Math.Cos(r);
            float rx = fy, ry = -fx;
            return new Vec3(origin.X + rx * right - fx * back, origin.Y + ry * right - fy * back, origin.Z);
        }
    }

    public static class HorseYard
    {
        public const int PremiumCents = 500;
        public const int CoverCents = 2000;
        public const int Slots = 4;
        public const float YardMetres = 40f;

        public static bool Covers(bool paid, bool horseDead) => paid && horseDead;

        public static int Keep(int held) => held >= Slots ? Slots : held + 1;

        public static bool AtYard(float x, float y, float z) => Near(Yards, x, y, z);

        public static bool AtButcher(float x, float y, float z) => Near(Butchers, x, y, z);

        static bool Near(float[] spots, float x, float y, float z)
        {
            for (int i = 0; i < spots.Length; i += 3)
            {
                float dx = x - spots[i], dy = y - spots[i + 1], dz = z - spots[i + 2];
                if (dx * dx + dy * dy + dz * dz <= YardMetres * YardMetres) return true;
            }
            return false;
        }

        // Valentine, Rhodes, Saint Denis, Blackwater, Strawberry, Tumbleweed, Van Horn.
        static readonly float[] Yards =
        {
            -365f, 791f, 116f,
            1433f, -1290f, 77f,
            2505f, -1460f, 46f,
            -870f, -1369f, 43f,
            -1817f, -561f, 156f,
            -5515f, -3040f, -2f,
            2967f, 790f, 51f,
        };

        // Valentine, Rhodes, Saint Denis, Strawberry, Blackwater.
        static readonly float[] Butchers =
        {
            -339f, 767f, 116f,
            1297f, -1275f, 76f,
            2816f, -1325f, 46f,
            -1753f, -392f, 156f,
            -753f, -1285f, 43f,
        };
    }

    // A rear on the horse that is already there. Throw-rider actions stay off this path.
    public static class HorseSpook
    {
        public const int Rear = 1;
        public static long Until;
        public static byte Who;

        public const float NearMetres = 12f;

        public static int Action(bool ragdoll, bool writhe, bool fleeing) =>
            ragdoll || writhe || fleeing ? Rear : 0;

        // A shot on foot, with the horse already there and close. A rider's own gun does not rear the horse they are on.
        public static bool NearShot(bool mounted, bool shooting, float metres) =>
            !mounted && shooting && !float.IsNaN(metres) && metres >= 0f && metres <= NearMetres;

        public static void Hear(byte who, long now) { Who = who; Until = now + 1200; }

        public static bool Live(byte who, long now) => who != 0 && who == Who && now < Until;
    }

    // A quick stop on the horse that is already there. Throw-rider actions stay off.
    public static class HorseCalm
    {
        public const int Stop = 3;
        public static long Until;
        public static byte Who;

        public static void Hear(byte who, long now) { Who = who; Until = now + 1200; }

        public static bool Live(byte who, long now) => who != 0 && who == Who && now < Until;
    }

    // The jump the horse they are riding already started. The copy horse takes off too.
    public static class HorseHop
    {
        public static long Until;
        public static byte Who;

        public static bool Takeoff(bool mounted, bool jumping) => mounted && jumping;

        public static void Hear(byte who, long now) { if (who == 0) return; Who = who; Until = now + 800; }

        public static bool Live(byte who, long now) => who != 0 && who == Who && now < Until;
    }

    // A feed on the horse that is already there. Nothing is spawned.
    public static class HorseFeed
    {
        public const int Cents = 25, GapMs = 20000;
        public static long Until;
        public static byte Who;

        public static bool Ready(long last, long now) => last == 0 || now - last >= GapMs;

        public static void Hear(byte who, long now) { Who = who; Until = now + 1500; }

        public static bool Live(byte who, long now) => who != 0 && who == Who && now < Until;
    }

    // Leading the horse that is already there. Nothing is spawned.
    public static class HorseLead
    {
        public static long Until;
        public static byte Who;

        public static void Hear(byte who, long now) { Who = who; Until = now + 2500; }

        public static bool Live(byte who, long now) => who != 0 && who == Who && now < Until;
    }
}
