// Shared session work that stays on the notices we already send.
// A goods bar, a wagon load, a mash, a collector week, and three camp games.
using System;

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
}
