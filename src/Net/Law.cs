// Crimes in a shared area (0.8.0, switch [Gameplay] Law): which crime a partner's
// hit on one of our NPCs counts as, the Law notice that tells them about it (their
// own game then charges them), and a cap on how many such notices a game takes in.
// Pure .NET so it can be tested; the game side is src/Mod/Law.cs.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace RDR2Coop.Net
{
    public static class LawRules
    {
        // The game's crime hashes (joaat of CRIME_..., as LAW::_REPORT_CRIME takes them).
        public const uint Murder = 0xE28ECE7E, MurderLaw = 0x7797FCE7, AssaultLaw = 0xD7466D7C;

        // What our game could charge us with when it applies a partner's hit: kept
        // off us for a moment after one lands.
        public static readonly uint[] FromHits =
        {
            0x0BADC882 /* CRIME_ASSAULT */, Murder, AssaultLaw, MurderLaw, 0x5098CC5A /* CRIME_UNARMED_ASSAULT */,
            0xC4736181 /* CRIME_ASSAULT_HORSE */, 0xC7261D79 /* CRIME_MURDER_HORSE */,
            0x18DA55EE /* CRIME_ASSAULT_ANIMAL */, 0x48F59A66 /* CRIME_MURDER_ANIMAL */,
            0xCCE1CCBD /* CRIME_ASSAULT_LIVESTOCK */, 0x9569C546 /* CRIME_MURDER_LIVESTOCK */,
        };

        // Lawmen, as Rockstar's own scripts tell them: their default relationship group.
        public const uint RelCop = 0x2A318608, RelGuamaLaw = 0x065A12C3;

        // The same joaat the game's GET_HASH_KEY uses (Jenkins, over the lower-case name).
        public static uint Joaat(string text) => CampPlay.Hash(text);

        // The crimes we pass on, in players' words; null for anything else.
        public static string Name(uint crime) =>
            crime == Murder ? "killing someone" : crime == MurderLaw ? "killing a lawman" : crime == AssaultLaw ? "attacking a lawman" : null;

        // A pulled-up bandana or the mask chat leaves the face off the report.
        public static bool FaceCovered(bool chatMask, bool masksCategory) => chatMask || masksCategory;

        // The crime a partner committed with their hits on one of our NPCs, if anyone
        // saw it (src/Mod/Law.cs looks), or 0. provoked: it wasn't fighting any of us
        // when their first hit landed.
        public static uint For(bool human, bool lawman, bool killed, bool provoked, bool inMission)
        {
            if (inMission || !human) return 0;                 // missions run their own law; animals and horses
            if (lawman) return killed ? MurderLaw : provoked ? AssaultLaw : 0;   // killing a lawman always counts
            return killed && provoked ? Murder : 0;            // killing someone who fought you is self-defence
        }
    }

    // The story game's own law response. Riders are the game's peds, not ones we create.
    // A killing or a shot at a lawman asks for the combat response. Anything else asks for none.
    public static class LawDispatch
    {
        public const float Near = 45f, Ideal = 80f, Far = 140f;
        public const int AgainMs = 45000;

        public static uint Combat => LawRules.Joaat("LAW_CUSTOM_COMBAT");

        public static uint Response(uint crime) =>
            crime == LawRules.Murder || crime == LawRules.MurderLaw || crime == LawRules.AssaultLaw ? Combat : 0;

        // One request while nobody is already riding out, then again after the gap.
        public static bool Due(long now, long last, bool incidentActive)
        {
            if (incidentActive) return false;
            if (last <= 0) return true;
            return now >= last && now - last >= AgainMs;
        }

        // A quarter of the poster, at least $5, and never more than $100 for one chat bribe.
        public static int BribeCents(int bountyDollars)
        {
            if (bountyDollars < 1) bountyDollars = 5;
            int cents = bountyDollars * 25;
            if (cents < 500) cents = 500;
            if (cents > 10000) cents = 10000;
            return cents;
        }
    }

    // The story law regions, as the game names them. An unknown hash is no place.
    public static class LawRegions
    {
        public static string Name(uint hash)
        {
            switch (hash)
            {
                case 0xA7A3F0C3: case 0x123582FE: return "Valentine";
                case 0x68CAFD50: return "Annesburg";
                case 0xF0B90756: return "Armadillo";
                case 0x60D4886D: case 0x66553576: return "Blackwater";
                case 0x89222928: case 0xB1181671: return "Rhodes";
                case 0x5CF7C268: return "Saint Denis";
                case 0x4FD5331A: return "the Saint Denis countryside";
                case 0xDD932620: return "Strawberry";
                case 0x0EFAF8DC: return "Tumbleweed";
                case 0x619B528E: return "Van Horn";
                case 0xAD14DA65: return "the Heartlands";
                case 0x5FDD9717: return "Scarlett Meadows";
                case 0xB20573FA: case 0x9862FF7C: return "the Great Plains";
                case 0xBB936031: return "the Grizzlies";
                case 0xD939B758: case 0x084B17DF: return "Tall Trees";
                case 0x46386A9A: return "Roanoke Ridge";
                case 0x3DF1559A: return "Big Valley";
                case 0x80966B1C: return "Bayou Nwa";
                case 0x1D6AED8E: return "Bluegill Marsh";
                case 0x81A78306: return "Cumberland Forest";
                case 0x200DFF42: return "Guarma";
                case 0x2B6BBA52: return "Sisika";
                case 0x5C069DF3: return "Emerald Ranch";
                case 0xC64808D3: return "Lagras";
                case 0x3D0C2EB6: case 0x61C450F3: return "Thieves Landing";
                case 0x7A976E02: return "Wapiti";
                case 0x0AF25192: return "Fort Wallace";
                case 0x2B3E1822: return "Butcher Creek";
                default: return null;
            }
        }

        // The same region is said again after the party has left it. Staying in it is quiet.
        public static bool Say(string place, string last, bool stillHere) =>
            !string.IsNullOrEmpty(place) && (place != last || !stillHere);

        // "place Valentine" from the host. Anything else is not a region line.
        public static bool Place(string text, out string name)
        {
            name = null;
            if (text == null || !text.StartsWith("place ")) return false;
            name = text.Substring(6).Trim();
            if (name.Length < 2 || name.Length > 40) return false;
            foreach (char c in name)
                if (c < ' ' || c > '~') return false;
            return true;
        }
    }

    // NoticeKind.Law text: "<crime hex> <x> <y> <z>" (where it happened), from the
    // game that runs the area to the player who did it.
    public static class LawNotice
    {
        public static string Format(uint crime, Vec3 at) =>
            string.Format(CultureInfo.InvariantCulture, "{0:X8} {1:0} {2:0} {3:0}", crime, at.X, at.Y, at.Z);

        // Fields after the fourth are left for newer versions.
        public static bool TryParse(string text, out uint crime, out Vec3 at)
        {
            at = default(Vec3);
            var f = (text ?? "").Split(' ');
            if (f.Length < 4 || !uint.TryParse(f[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out crime)
                || LawRules.Name(crime) == null) { crime = 0; return false; }
            var v = new float[3];
            for (int i = 0; i < 3; i++)
                if (!float.TryParse(f[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])
                    || float.IsNaN(v[i]) || Math.Abs(v[i]) > 20000f) { crime = 0; return false; }
            at = new Vec3(v[0], v[1], v[2]);
            return true;
        }
    }

    // Crimes from the network may be wrong or hostile: at most PerMinute are taken in.
    public sealed class LawGate
    {
        public const int PerMinute = 8;
        readonly Queue<long> _taken = new Queue<long>();

        public bool Allow(long now)
        {
            while (_taken.Count > 0 && now - _taken.Peek() >= 60000) _taken.Dequeue();
            if (_taken.Count >= PerMinute) return false;
            _taken.Enqueue(now);
            return true;
        }
    }

    // Riders from a player who is not running the area. Their ids sit above anything
    // the area owner's stream uses, so a hit on one of them is theirs and a hit on
    // the owner's people is not.
    public sealed class LawRoster
    {
        public const ushort First = 48000;
        public const ushort Last = 49023;

        readonly Dictionary<int, ushort> _byHandle = new Dictionary<int, ushort>();
        readonly Dictionary<ushort, int> _byId = new Dictionary<ushort, int>();
        ushort _next = First;

        public static bool IsLawId(ushort id) => id >= First && id <= Last;

        public ushort IdFor(int handle)
        {
            if (handle == 0) return 0;
            if (_byHandle.TryGetValue(handle, out var id)) return id;
            if (_byId.Count >= Last - First) return 0;
            do
            {
                id = _next++;
                if (_next > Last) _next = First;
            }
            while (_byId.ContainsKey(id));
            _byHandle[handle] = id;
            _byId[id] = handle;
            return id;
        }

        public int HandleFor(ushort id)
        {
            if (!IsLawId(id)) return 0;
            return _byId.TryGetValue(id, out var h) ? h : 0;
        }

        public void KeepOnly(ICollection<int> handles)
        {
            var drop = new List<int>();
            foreach (var h in _byHandle.Keys)
                if (handles == null || !handles.Contains(h)) drop.Add(h);
            foreach (var h in drop)
            {
                _byId.Remove(_byHandle[h]);
                _byHandle.Remove(h);
            }
        }
    }

    // A copy's map mark. The enemy X is the game's own blip copied onto whoever
    // happened to have one. Story targets keep it. Free-roam people do not.
    public static class CopyMark
    {
        public static bool Show(bool story, bool marked, bool dead) => story && marked && !dead;
    }

    // An enemy with no clothes, or one the game left invisible, has to be shown.
    public static class PedDress
    {
        public static bool Reveal(bool visible, int parts) => !visible || parts <= 0;

        public static bool Randomize(int parts) => parts <= 0;
    }
}
