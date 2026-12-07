// A ride the map threw into the air, or a packet that skipped a field.
// A gallop is about 17 m/s. Anything much faster, or a sudden climb, is the
// pause map (or a bad packet), and it is not applied.
using System;

namespace RDR2Coop.Net
{
    public static class RideGuard
    {
        public const float MaxSpeed = 32f;

        public static Vec3 Calm(Vec3 v)
        {
            if (float.IsNaN(v.X) || float.IsNaN(v.Y) || float.IsNaN(v.Z)
                || float.IsInfinity(v.X) || float.IsInfinity(v.Y) || float.IsInfinity(v.Z))
                return new Vec3();
            if (v.Z > 6f) v.Z = 6f;
            if (v.Z < -12f) v.Z = -12f;
            float s = v.Length;
            if (s <= MaxSpeed || s < 0.001f) return v;
            float k = MaxSpeed / s;
            return new Vec3(v.X * k, v.Y * k, v.Z * k);
        }

        // from/to are one rider (or their horse) a short time apart.
        // A mountain takes longer than this, and a fall goes down, not up.
        public static bool Thrown(Vec3 from, Vec3 to, Vec3 velocity, float dt)
        {
            if (float.IsNaN(to.X) || float.IsNaN(to.Y) || float.IsNaN(to.Z)) return true;
            if (float.IsNaN(velocity.X) || float.IsNaN(velocity.Y) || float.IsNaN(velocity.Z)) return true;
            if (velocity.Length > 40f || velocity.Z > 18f) return true;
            float dz = to.Z - from.Z;
            if (dz > 18f && dt < 30f) return true;
            if (dt < 0.5f && Vec3.Distance(from, to) > 30f) return true;
            return false;
        }
    }
}
