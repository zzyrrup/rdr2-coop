// A pelt, carcass, or person put on a partner's stand-in horse (Erekle 0.9.0). Sent straight to
// that horse's owner ("stow <seq> <hashHex> <kind>"). Protocol 13 numbers this notice 33;
// Erekle's protocol 14 uses 28, which this fork already uses for atmosphere.
using System.Globalization;

namespace RDR2Coop.Net
{
    public enum HorseStowKind : byte { Pelt = 1, Dead = 2, Hogtied = 3, Object = 4 }

    public struct HorseStowMsg
    {
        public uint Seq;
        public uint Hash;
        public HorseStowKind Kind;

        public const float MaxFromHorse = 25f;

        public static string Write(uint seq, uint hash, HorseStowKind kind) =>
            string.Format(CultureInfo.InvariantCulture, "stow {0} {1:X8} {2}", seq, hash, (byte)kind);

        public static bool Read(string text, out HorseStowMsg msg)
        {
            msg = default(HorseStowMsg);
            var f = (text ?? "").Trim().Split(' ');
            if (f.Length != 4 || f[0] != "stow") return false;
            if (!uint.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint seq) || seq == 0) return false;
            if (!uint.TryParse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hash) || hash == 0) return false;
            if (!byte.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out byte k)) return false;
            if (k < (byte)HorseStowKind.Pelt || k > (byte)HorseStowKind.Object) return false;
            msg = new HorseStowMsg { Seq = seq, Hash = hash, Kind = (HorseStowKind)k };
            return true;
        }

        public static bool WithinRange(Vec3 senderPos, Vec3 horsePos) =>
            Vec3.Distance(senderPos, horsePos) <= MaxFromHorse;
    }
}
