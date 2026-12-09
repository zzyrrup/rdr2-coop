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

        // A shotgun, dynamite, or a fire bottle ruins a good or perfect pelt. Unknown quality stays unknown.
        public static int Ruin(int quality, bool ruined)
        {
            if (quality < 0) return quality;
            if (ruined && quality > 0) return 0;
            return quality;
        }

        public static int StarOf(string name) => name == "good" ? 1 : name == "perfect" ? 2 : 0;
    }

    // A rabbit or a bird shot with an ordinary gun is a ruined pelt. A bow or a varmint rifle keeps it.
    public static class PeltRule
    {
        public static bool WrongGun(bool small, bool gun, bool bow, bool varmint) =>
            small && gun && !bow && !varmint;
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

        // A story gun store (John in Valentine) sends the real spot inside. A barber, tailor, or stable still waits at the door.
        public static bool ParkOutside(bool story, bool gunsmith) => !(story && gunsmith);

        public static string Line(long cell) => "till " + cell.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out long cell)
        {
            cell = 0;
            if (text == null || !text.StartsWith("till ")) return false;
            return long.TryParse(text.Substring(5), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out cell);
        }
    }

    // One mercy on a wounded animal. Same claim rule as a register, its own word.
    public static class MercyTake
    {
        public static string Line(long cell) => "mercy " + cell.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out long cell)
        {
            cell = 0;
            if (text == null || !text.StartsWith("mercy ")) return false;
            return long.TryParse(text.Substring(6), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out cell);
        }
    }

    // A mark the other screen can ride to. here, enemy, down, horse, or wagon.
    public static class PingShare
    {
        public static readonly string[] Words = { "here", "enemy", "down", "horse", "wagon" };

        public static string Word(string word)
        {
            word = (word ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < Words.Length; i++)
                if (Words[i] == word) return word;
            return "here";
        }

        public static string Line(string word, float x, float y, float z) =>
            "ping " + Word(word) + " "
            + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " "
            + y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " "
            + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out string word, out float x, out float y, out float z)
        {
            word = "here";
            x = y = z = 0f;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("ping ")) return false;
            var f = text.Split(' ');
            if (f.Length < 5) return false;
            word = Word(f[1]);
            return float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                && float.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y)
                && float.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z)
                && Math.Abs(x) < 20000f && Math.Abs(y) < 20000f;
        }
    }

    // A wheel that came off the wagon you are in. Index 0 through 3. The spot is the wagon.
    public static class WheelShare
    {
        public static string Line(int wheel, float x, float y, float z) =>
            "wheel " + wheel.ToString(System.Globalization.CultureInfo.InvariantCulture) + " "
            + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " "
            + y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " "
            + z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out int wheel, out float x, out float y, out float z)
        {
            wheel = 0;
            x = y = z = 0f;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("wheel ")) return false;
            var f = text.Split(' ');
            if (f.Length < 5) return false;
            return int.TryParse(f[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out wheel)
                && wheel >= 0 && wheel <= 3
                && float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                && float.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y)
                && float.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z)
                && Math.Abs(x) < 20000f && Math.Abs(y) < 20000f;
        }
    }

    public struct WheelBreak
    {
        public int Wheel;
        public float X, Y, Z;
        public bool Used;
    }

    public static class WheelHeard
    {
        public const int Max = 4;
        public static WheelBreak[] List = new WheelBreak[Max];
        public static int Count;

        public static void Hear(int wheel, float x, float y, float z)
        {
            if (wheel < 0 || wheel > 3) return;
            for (int i = 0; i < Count; i++)
                if (List[i].Wheel == wheel && Math.Abs(List[i].X - x) < 4f && Math.Abs(List[i].Y - y) < 4f) return;
            if (Count >= Max)
            {
                for (int i = 1; i < Max; i++) List[i - 1] = List[i];
                Count = Max - 1;
            }
            List[Count++] = new WheelBreak { Wheel = wheel, X = x, Y = y, Z = z };
        }

        public static void MarkUsed(int i)
        {
            if (i < 0 || i >= Count) return;
            var w = List[i];
            w.Used = true;
            List[i] = w;
        }
    }

    // Eagle eye on a partner, for a few seconds. The stand-in is the only body it paints.
    public static class EyeShare
    {
        public const int LifeMs = 8000;
        public static byte Who;
        public static long Until;

        public static void Hear(byte who, long now)
        {
            if (who == 0) return;
            Who = who;
            Until = now + LifeMs;
        }

        public static void Off(byte who)
        {
            if (who != 0 && who == Who) Until = 0;
        }

        public static bool Live(byte who, long now) =>
            who != 0 && who == Who && Until != 0 && now < Until;
    }

    // The ammo in the gun, as the game names it. 0 is not a type.
    public static class AmmoShare
    {
        public static string Line(uint hash) => "ammo " + hash.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out uint hash)
        {
            hash = 0;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("ammo ")) return false;
            return uint.TryParse(text.Substring(5), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out hash) && hash != 0;
        }
    }

    public static class AmmoHeard
    {
        public static byte Who;
        public static uint Hash;

        public static void Hear(byte who, uint hash)
        {
            if (who == 0 || hash == 0) return;
            Who = who;
            Hash = hash;
        }

        public static bool For(byte who) => who != 0 && who == Who && Hash != 0;
    }

    // A long arm or a bow the partner is not holding. It sits on the rifle or bow point, not in the hand.
    public static class Sling
    {
        public const int RiflePoint = 9;   // WEAPON_ATTACH_POINT_RIFLE
        public const int BowPoint = 7;     // WEAPON_ATTACH_POINT_BOW

        public static bool LongArm(bool rifle, bool repeater, bool shotgun, bool sniper) =>
            rifle || repeater || shotgun || sniper;

        public static int Point(bool bow, bool longArm) => bow ? BowPoint : longArm ? RiflePoint : 0;

        public static string Line(uint hash) => "sling " + hash.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out uint hash)
        {
            hash = 0;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("sling ")) return false;
            return uint.TryParse(text.Substring(6), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out hash);
        }
    }

    public static class SlingHeard
    {
        static readonly System.Collections.Generic.Dictionary<byte, uint> On = new System.Collections.Generic.Dictionary<byte, uint>();

        public static void Hear(byte who, uint hash)
        {
            if (who == 0) return;
            On[who] = hash;
        }

        public static uint For(byte who) => who != 0 && On.TryGetValue(who, out uint hash) ? hash : 0;
    }

    // One carcass or a horse in a wagon bed. A person is not a load.
    public static class Haul
    {
        public static bool Cargo(bool human, bool animal, bool fish, bool horse) =>
            !human && (animal || fish || horse);

        public static string Line(uint model) => "haul " + model.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool Read(string text, out uint model)
        {
            model = 0;
            if (string.IsNullOrEmpty(text) || !text.StartsWith("haul ")) return false;
            return uint.TryParse(text.Substring(5), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out model);
        }
    }

    public static class HaulHeard
    {
        static readonly System.Collections.Generic.Dictionary<byte, uint> On = new System.Collections.Generic.Dictionary<byte, uint>();

        public static void Hear(byte who, uint model)
        {
            if (who == 0) return;
            On[who] = model;
        }

        public static uint For(byte who) => who != 0 && On.TryGetValue(who, out uint model) ? model : 0;
    }

    // A hat or a gun on the ground. It stays at that spot until someone stands on it.
    public static class DropStay
    {
        public const int Max = 4;
        public const float PickupMetres = 1.5f;

        public static bool GunFell(bool wasGun, bool unarmedNow, bool ragdoll, bool falling) =>
            wasGun && unarmedNow && (ragdoll || falling);

        public static bool HatFell(int hadPieces, int havePieces) =>
            hadPieces > 0 && havePieces < hadPieces;

        public static string Line(char kind, float x, float y, float z) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "fell {0} {1:0.0} {2:0.0} {3:0.0}", kind == 'g' ? 'g' : 'h', x, y, z);

        public static bool Read(string text, out char kind, out Vec3 at)
        {
            kind = 'h';
            at = default(Vec3);
            var f = (text ?? "").Split(' ');
            if (f.Length < 5 || f[0] != "fell" || (f[1] != "h" && f[1] != "g")) return false;
            if (!float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z)) return false;
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return false;
            if (Math.Abs(x) > 20000f || Math.Abs(y) > 20000f || Math.Abs(z) > 20000f) return false;
            kind = f[1][0];
            at = new Vec3(x, y, z);
            return true;
        }

        public static bool Picked(Vec3 drop, Vec3 who) => Vec3.Distance(drop, who) <= PickupMetres;
    }

    // A chest on the ground, not a shop counter. Close enough to open is one take.
    public static class ChestSpot
    {
        public const float Reach = 2.2f;
        public static bool Near(float gap) => gap >= 0f && gap <= Reach;
    }
}
