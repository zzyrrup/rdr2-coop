// A timed showdown on the contest panel. The format is a number in the open
// params. Players report "s N". The higher score at the bell wins. A tie is a draw.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public sealed class Showdown : Contest
    {
        public const int LengthMs = 90_000;
        public static readonly string[] Formats =
        {
            "Name Your Weapon", "Make It Count", "Most Wanted", "Plunder",
            "Public Enemy", "Overrun", "Up in Smoke", "Hostile Territory",
        };

        public override string Kind => "showdown";

        readonly Dictionary<byte, (int score, long at)> _scores = new Dictionary<byte, (int, long)>();
        string _result;
        int _format, _score;
        bool _dirty;
        long _start = -1;

        public static string Params(int format) => format.ToString();

        public static bool TryFormat(string prms, out int format)
        {
            format = 0;
            return int.TryParse(prms ?? "", out format) && format >= 0 && format < Formats.Length;
        }

        public static string Title(int format) => format >= 0 && format < Formats.Length ? Formats[format] : Formats[0];

        // A kill's points for the formats that score bodies. The others score a live number instead.
        public static int Point(int format, bool human, bool namedWeapon, bool smokeWeapon, bool inTerritory)
        {
            if (format == 0) return namedWeapon ? (human ? 2 : 1) : 0;
            if (format == 1) return human ? 3 : 1;
            if (format == 4) return human ? 1 : 0;
            if (format == 6) return smokeWeapon ? 2 : 0;
            if (format == 7) return inTerritory ? 1 : 0;
            return 0;
        }

        public static bool LiveScore(int format) => format == 2 || format == 3 || format == 5;

        public override void Begin(IList<byte> players, string prms, long now)
        {
            TryFormat(prms, out _format);
            _start = now;
        }

        public override void OnReport(byte from, string data, long now)
        {
            if (_result != null) return;
            var p = (data ?? "").Split(' ');
            if (p.Length != 2 || p[0] != "s" || !int.TryParse(p[1], out int n)) return;
            if (n < 0) n = 0;
            if (n > 9999) n = 9999;
            if (_scores.TryGetValue(from, out var had) && had.score == n) return;
            _scores[from] = (n, now);
        }

        public override void Tick(long now)
        {
            if (_result != null || _start < 0) return;
            if (now - _start < LengthMs) return;
            byte win = 0;
            int best = -1;
            bool tie = false;
            foreach (var kv in _scores)
            {
                if (kv.Value.score > best) { best = kv.Value.score; win = kv.Key; tie = false; }
                else if (kv.Value.score == best) tie = true;
            }
            _result = tie || best <= 0 ? "draw" : "won " + win + " " + best;
        }

        public override bool Over => _result != null;
        public override string Standings()
        {
            var parts = new List<string> { Title(_format) };
            foreach (var kv in _scores) parts.Add(kv.Key + ":" + kv.Value.score);
            return string.Join(" ", parts);
        }
        public override string Results() => _result ?? "draw";
        public override void Left(byte player, long now) { }

        public override void Start(string prms, long now)
        {
            TryFormat(prms, out _format);
            _start = now;
        }

        public void Add(int points)
        {
            if (points <= 0 || LiveScore(_format)) return;
            _score += points;
            if (_score > 9999) _score = 9999;
            _dirty = true;
        }

        public void Note(int score)
        {
            if (!LiveScore(_format)) return;
            if (score < 0) score = 0;
            if (score > 9999) score = 9999;
            if (score == _score) return;
            _score = score;
            _dirty = true;
        }

        public int Format => _format;
        public long StartedAt => _start;

        public override string Report(long now)
        {
            if (!_dirty || _start < 0) return null;
            _dirty = false;
            return "s " + _score;
        }

        public override IList<(string text, int tone)> Lines(string standings, long now)
        {
            int left = _start < 0 ? LengthMs / 1000 : (int)((LengthMs - (now - _start)) / 1000);
            if (left < 0) left = 0;
            string row = _result == null ? Title(_format) + "  " + left + "s" : Results();
            return new List<(string, int)> { (row, _result != null && Winner(_result) == Me ? 4 : 3) };
        }

        public override void End(string results) { _result = results; }

        public override byte Winner(string results)
        {
            var p = (results ?? "").Split(' ');
            if (p.Length < 2 || p[0] != "won" || !byte.TryParse(p[1], out byte id) || id == 0 || id == Protocol.Broadcast) return 0;
            return id;
        }
    }
}
