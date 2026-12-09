// Shared session work that stays on the notices we already send.
// A goods bar, a wagon load, a mash, a collector week, and three camp games.
using System;
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class SessionRoles
    {
        public const int GoodsMax = 100, WagonMax = 5, PrisonersMax = 2, BottlesMax = 10, CollectMax = 12;
        public const int CentPerGood = 200, MashCost = 200, TonicCost = 300, MashMs = 60000, FeudMs = 180000;

        public static readonly string[] Cards = { "Focus", "Iron Lung", "Winning Streak", "Fool Me Once" };

        public static string Card(int dayOfYear)
        {
            if (dayOfYear < 0) dayOfYear = 0;
            return Cards[dayOfYear % Cards.Length];
        }

        public static bool FeudOn(long started, long now) =>
            started > 0 && now >= started && now - started < FeudMs;

        public static readonly string[] Sets =
        {
            "tarot", "coins", "fossils", "eggs", "flowers", "bottles", "arrowheads", "jewelry", "heirlooms",
        };

        public static string Week(int dayOfYear)
        {
            if (dayOfYear < 0) dayOfYear = 0;
            return Sets[(dayOfYear / 7) % Sets.Length];
        }

        public static int Donate(int goods, int stars)
        {
            if (goods < 0) goods = 0;
            int add = stars >= 2 ? 3 : stars == 1 ? 2 : 1;
            int next = goods + add;
            return next > GoodsMax ? GoodsMax : next;
        }

        public static int Stow(int cargo, int fromGoods)
        {
            if (cargo < 0) cargo = 0;
            if (fromGoods <= 0 || cargo >= WagonMax) return cargo;
            return cargo + 1;
        }

        public static int AfterStow(int goods) => goods <= 0 ? 0 : goods - 1;

        public static int Prisoner(int held)
        {
            if (held < 0) held = 0;
            return held >= PrisonersMax ? PrisonersMax : held + 1;
        }

        public static int SaleCents(int goods) => goods <= 0 ? 0 : goods * CentPerGood;

        public static bool MashReady(long started, long now) =>
            started > 0 && now >= started && now - started >= MashMs;

        public static int Bottle(int bottles, bool ready)
        {
            if (bottles < 0) bottles = 0;
            if (!ready || bottles >= BottlesMax) return bottles;
            return bottles + 1;
        }

        public static int Drink(int bottles) => bottles <= 0 ? 0 : bottles - 1;

        public static int Collect(int had)
        {
            if (had < 0) had = 0;
            return had >= CollectMax ? CollectMax : had + 1;
        }
    }

    public static class CampGames
    {
        public static int Knife(int seed) => Math.Abs(seed % 5) + 1;

        public static bool HitKnife(int seed, int finger) =>
            finger >= 1 && finger <= 5 && finger == Knife(seed);

        // 1 you win, -1 you lose, 0 a tie.
        public static int Wrestle(int mine, int theirs)
        {
            if (mine < 0) mine = 0;
            if (theirs < 0) theirs = 0;
            if (mine == theirs) return 0;
            return mine > theirs ? 1 : -1;
        }

        public static int Shoes(float mine, float theirs)
        {
            if (mine < 0f) mine = 0f;
            if (theirs < 0f) theirs = 0f;
            if (Math.Abs(mine - theirs) < 0.05f) return 0;
            return mine < theirs ? 1 : -1;
        }
    }

    public static class CampLife
    {
        public const int StewCost = 100, DefenseMs = 120000, KingsMs = 60000, ButcherCents = 150;

        public static bool DefenseOn(long started, long now) =>
            started > 0 && now >= started && now - started < DefenseMs;

        // 1 still mounted, 0 thrown. Same result is a draw.
        public static int Kings(int mine, int theirs)
        {
            if (mine == theirs) return 0;
            return mine > theirs ? 1 : -1;
        }

        // 1 honor up, -1 honor down. They have to agree.
        public static int Honor(int mine, int theirs) =>
            (mine == 1 || mine == -1) && mine == theirs ? mine : 0;

        public static string Clip(string text, int max)
        {
            text = (text ?? "").Trim();
            if (text.Length > max) text = text.Substring(0, max);
            return text.Replace(" ", "-");
        }

        public static int ButcherPay(int goods) => goods <= 0 ? 0 : goods * ButcherCents;
    }

    // A weekly Nazar stop, a spray after too many animals, a posse bank, and a pamphlet.
    // Town spots are map marks. Nothing is spawned.
    public static class SessionWeek
    {
        public const int SprayAt = 8, CoffeeCents = 50, WhiteMs = 180000, BankMax = 100000, JobsPerRank = 3;

        static readonly string[] Towns =
        {
            "Valentine", "Rhodes", "Saint-Denis", "Blackwater", "Strawberry", "Tumbleweed",
        };

        // Town squares. The same week is the same stop on both screens.
        static readonly float[] Spots =
        {
            -180f, 627f, 114f,
            1229f, -1279f, 76f,
            2632f, -1225f, 53f,
            -813f, -1324f, 43f,
            -1791f, -386f, 160f,
            -5512f, -2953f, -2f,
        };

        public static int WeekIndex(int dayOfYear)
        {
            if (dayOfYear < 0) dayOfYear = 0;
            return (dayOfYear / 7) % Towns.Length;
        }

        public static string NazarTown(int dayOfYear) => Towns[WeekIndex(dayOfYear)];

        public static Vec3 NazarAt(int dayOfYear)
        {
            int i = WeekIndex(dayOfYear) * 3;
            return new Vec3(Spots[i], Spots[i + 1], Spots[i + 2]);
        }

        public static bool KnownTown(string name, out Vec3 at)
        {
            at = default;
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < Towns.Length; i++)
            {
                if (!string.Equals(Towns[i], name, StringComparison.OrdinalIgnoreCase)) continue;
                at = new Vec3(Spots[i * 3], Spots[i * 3 + 1], Spots[i * 3 + 2]);
                return true;
            }
            return false;
        }

        public static bool Spray(int animals) => animals > 0 && animals % SprayAt == 0;

        public static int Rank(int jobs) => jobs <= 0 ? 0 : jobs / JobsPerRank;

        public static int Apply(int bank, int delta)
        {
            long n = (long)bank + delta;
            if (n < 0) n = 0;
            if (n > BankMax) n = BankMax;
            return (int)n;
        }

        public static bool CanDraw(int bank, int cents) => cents > 0 && bank >= cents;

        // express, split point, incendiary, or small game. Anything else is not a pamphlet we share.
        public static string Pamphlet(string name)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            if (name == "express" || name == "split" || name == "incendiary" || name == "small") return name;
            return null;
        }
    }

    // One school, said when someone starts fishing. A stride that is a teleport is not saddle time.
    public static class FishSchool
    {
        public static string Line(float x, float y, float z) =>
            "school " + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out Vec3 at)
        {
            at = default;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("school ")) return false;
            var bits = text.Split(' ');
            if (bits.Length < 4) return false;
            if (!float.TryParse(bits[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(bits[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(bits[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                return false;
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return false;
            if (Math.Abs(x) > 20000f || Math.Abs(y) > 20000f || Math.Abs(z) > 20000f) return false;
            at = new Vec3(x, y, z);
            return true;
        }

        // A step while mounted. Under a metre is noise. Over 40 metres in one sample is a teleport.
        public static int Step(float metres) => metres >= 1f && metres <= 40f ? (int)metres : 0;
    }

    // A wilderness camp is a mark both can ride to. Nothing is spawned.
    public static class CampPitch
    {
        public static string Line(float x, float y, float z) =>
            "camp " + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out Vec3 at)
        {
            at = default;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("camp ")) return false;
            var bits = text.Split(' ');
            if (bits.Length < 4) return false;
            if (!float.TryParse(bits[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(bits[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(bits[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                return false;
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return false;
            if (Math.Abs(x) > 20000f || Math.Abs(y) > 20000f || Math.Abs(z) > 20000f) return false;
            at = new Vec3(x, y, z);
            return true;
        }
    }

    // A group photograph. A mark for a minute. Nothing is spawned.
    public static class PhotoShot
    {
        public static string Line(float x, float y, float z) =>
            "photo " + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out Vec3 at)
        {
            at = default;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("photo ")) return false;
            var bits = text.Split(' ');
            if (bits.Length < 4) return false;
            if (!float.TryParse(bits[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(bits[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(bits[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                return false;
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return false;
            if (Math.Abs(x) > 20000f || Math.Abs(y) > 20000f || Math.Abs(z) > 20000f) return false;
            at = new Vec3(x, y, z);
            return true;
        }
    }

    // Bait is a mark. No animal is spawned.
    public static class BaitSpot
    {
        public static string Line(float x, float y, float z) =>
            "bait " + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " " + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out Vec3 at)
        {
            at = default;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("bait ")) return false;
            var bits = text.Split(' ');
            if (bits.Length < 4) return false;
            if (!float.TryParse(bits[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(bits[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(bits[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                return false;
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return false;
            if (Math.Abs(x) > 20000f || Math.Abs(y) > 20000f || Math.Abs(z) > 20000f) return false;
            at = new Vec3(x, y, z);
            return true;
        }
    }

    // One legendary name for the session. Letters only, so a notice cannot carry a second sentence.
    public static class LegendBook
    {
        public static string Clean(string name)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            if (name.Length < 3 || name.Length > 16) return null;
            for (int i = 0; i < name.Length; i++)
                if (!char.IsLetter(name[i])) return null;
            return name;
        }

        public static bool Take(ISet<string> had, string name)
        {
            if (had == null || string.IsNullOrEmpty(name) || had.Contains(name)) return false;
            had.Add(name);
            return true;
        }
    }
}
