// Session ideas that do not need a new packet. Chat words, one carcass,
// a hideout that stays clear, the day's three chores, and the event on the hour.
using System;
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class SessionBoard
    {
        public static readonly string[] Dailies =
        {
            "Skin 3 animals",
            "Ride with a partner",
            "Win a hand at a table",
            "Bring in a bounty",
            "Clear a hideout",
            "Revive your partner",
            "Sell a carcass",
            "Catch a fish",
            "Share a tonic",
            "Finish a job together",
            "Land a headshot",
            "Sit a fire after dark",
        };

        public static readonly string[] Events =
        {
            "Trade route",
            "Manhunt",
            "Salvage",
            "Condor egg",
            "Dispatch rider",
            "Fool's gold",
            "Day of reckoning",
            "Protect the legendary",
        };

        public static string[] Three(int dayOfYear)
        {
            if (dayOfYear < 0) dayOfYear = 0;
            int n = Dailies.Length;
            int a = dayOfYear % n;
            int b = (a + 5) % n;
            int c = (a + 9) % n;
            if (b == a) b = (a + 1) % n;
            if (c == a || c == b) c = (b + 1) % n;
            return new[] { Dailies[a], Dailies[b], Dailies[c] };
        }

        public static string EventAt(int hour)
        {
            if (hour < 0) hour = 0;
            return Events[hour % Events.Length];
        }

        // Matches the extra lines on PossePlay.Talk: 3 yes through 8 enemy.
        public static int Quick(string word)
        {
            switch ((word ?? "").Trim().ToLowerInvariant())
            {
                case "yes": return 3;
                case "no": return 4;
                case "help": return 5;
                case "wait": return 6;
                case "follow": return 7;
                case "enemy": return 8;
                default: return -1;
            }
        }

        public static long Cell(float x, float y, float z)
        {
            long ix = (long)Math.Round(x / 4.0);
            long iy = (long)Math.Round(y / 4.0);
            long iz = (long)Math.Round(z / 4.0);
            return (ix << 42) ^ (iy << 21) ^ iz;
        }

        public static bool Take(HashSet<long> had, long cell)
        {
            if (had == null || had.Contains(cell)) return false;
            had.Add(cell);
            return true;
        }

        public const int HideoutMs = 20 * 60 * 1000;

        public static bool HideoutHot(long clearedAt, long now) =>
            clearedAt != 0 && now >= clearedAt && now - clearedAt < HideoutMs;

        public static int Share(int cents, int players)
        {
            if (players < 1) players = 1;
            if (cents <= 0) return 0;
            return cents / players;
        }

        // Ped quality: 0 poor, 1 good, 2 perfect. Anything else is poor.
        public static string Star(int quality) => quality == 1 ? "good" : quality == 2 ? "perfect" : "poor";

        public static int StarOf(string name) => name == "good" ? 1 : name == "perfect" ? 2 : 0;
    }

    // One register. 1 = this player takes it, 0 = they already have it, -1 = the other player has it.
    public static class ShopTill
    {
        public static int Claim(bool fromPartner, bool known, bool mine)
        {
            if (!known) return fromPartner ? -1 : 1;
            if (mine && !fromPartner) return 0;
            return -1;
        }

        public static string Line(long cell) => "till " + cell.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out long cell)
        {
            cell = 0;
            if (text == null || !text.StartsWith("till ")) return false;
            return long.TryParse(text.Substring(5), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out cell);
        }
    }
}
