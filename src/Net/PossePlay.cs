// Shared mission feel (the score, the completion card, the posse tether, a greet or a whistle).
// Pure: the game side is src/Mod/PosseSync.cs. Notices are NoticeKind.Atmosphere.
// "music <seq> <EVENT>" the host's current piece, played on the guest only.
// "recap <MISSION> <seconds> <cents> <honor> <kills> <heads> <GOLD|SILVER|BRONZE>"
// "say <0 greet, 1 antagonize, 2 whistle>"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RDR2Coop.Net
{
    public static class PossePlay
    {
        public const float WarnMetres = 75f;   // RDO's "return to the mission area" starts here
        public const float BesideMetres = 4f;  // how far beside the host a second player is set, clear of them
        public const float TravelMetres = 200f;   // a fade that lands at least this far is a fast travel
        public const int WarnMs = 10000;       // then the guest is set back on their horse beside the host
        public const int ShowMs = 14000;       // the completion card stays up about as long as Online's
        public const int HeadBone = 21030;     // SKEL_Head

        public static bool Warn(bool mission, float metres) =>
            mission && metres > WarnMetres && metres < 20000f;

        // Inside the gap the party already leaves beside the host. Those two do not shove.
        public static bool SharesGround(Vec3 a, Vec3 b) => Vec3.Distance(a, b) < BesideMetres;

        // The fade has ended and they are a long way from where it started.
        // Still black, a short fade, or a jump that never faded is not an arrival.
        // The guest watches the host. A guest's own jump is not this.
        public static bool HostArrived(bool wasFaded, bool fadedNow, float metres) =>
            wasFaded && !fadedNow && metres >= TravelMetres;

        // A checkpoint fade holds the guest even after a cutscene has released.
        // A host who is down is not a fade. The mission still runs only on the host.
        public static bool GuestHolds(bool faded, bool cutscene, bool mission, bool downOrDead, bool cutsceneReleased)
        {
            if (downOrDead) return false;
            if ((faded || cutscene) && !cutsceneReleased) return true;
            return faded && mission;
        }

        // The game's spawn walks a guest through several points while the host's story loads.
        // They are placed once, after they have stood still, or when the wait is up.
        public const int SpawnStillMs = 1500;
        public const int SpawnWaitMs = 12000;
        public static bool SpawnReady(bool pedReady, float hopMetres, long stillMs, long waitedMs)
        {
            if (waitedMs >= SpawnWaitMs) return true;
            return pedReady && hopMetres < 2f && stillMs >= SpawnStillMs;
        }

        // The same recap line is the card they already have. A different line is a new card.
        public static bool AlreadyShared(string have, string line) =>
            !string.IsNullOrEmpty(line) && have == line;

        public static bool BringBack(bool mission, float metres, long warnedMs) =>
            Warn(mission, metres) && warnedMs >= WarnMs;

        public static int SecondsLeft(long warnedMs)
        {
            int left = (int)((WarnMs - warnedMs + 999) / 1000);
            return left < 0 ? 0 : left;
        }

        // The piece the guest should be hearing. saloon1's script uses the SAL1_ names.
        // Every other mission is asked for by its own script name plus a stem. The game
        // ignores a name it does not have, so a miss does not start the wrong score.
        public static string Music(string mission, int checkpoint, bool combat, bool ended)
        {
            if (string.IsNullOrEmpty(mission)) return null;
            if (mission.Equals("saloon1", StringComparison.OrdinalIgnoreCase))
            {
                if (ended) return "SAL1_STOP";
                if (combat) return "SAL1_FIGHT";
                return "SAL1_START";
            }
            string stem = mission.ToUpperInvariant();
            if (!Token(stem)) return null;
            if (ended) return stem + "_STOP";
            if (combat) return stem + "_FIGHT";
            if (checkpoint <= 0) return stem + "_START";
            return stem + "_" + checkpoint.ToString(CultureInfo.InvariantCulture);
        }

        public static string MusicLine(int seq, string ev) =>
            "music " + seq.ToString(CultureInfo.InvariantCulture) + " " + ev;

        public static bool TryMusic(string text, out int seq, out string ev)
        {
            seq = 0;
            ev = null;
            var f = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 3 || f[0] != "music") return false;
            if (!int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out seq) || seq < 0 || seq > 1000000) return false;
            if (!Token(f[2])) return false;
            ev = f[2];
            return true;
        }

        public struct Recap
        {
            public string Mission;
            public int Seconds, Cents, Honor, Kills, Heads;
            public string Rank;
        }

        // Online's three ranks, from the clock and whether a shot was a headshot.
        public static string Rank(int seconds, int heads)
        {
            if (seconds > 0 && seconds <= 12 * 60 && heads >= 1) return "GOLD";
            if (seconds > 0 && seconds <= 20 * 60) return "SILVER";
            return "BRONZE";
        }

        // How long a stopped story script is watched before it is an ending.
        // The stop frame itself is never the card: that frame closed both games.
        public const int EndDecideMs = 4000;

        // null: still the wait. false: the script came back, she died, or the
        // fail camera is up. true: it stayed gone and she is alive.
        public static bool? Ended(int elapsedMs, bool scriptBack, bool dead, bool failCam)
        {
            if (scriptBack || dead || failCam) return false;
            if (elapsedMs < EndDecideMs) return null;
            return true;
        }

        public static string RecapLine(Recap r)
        {
            string mission = string.IsNullOrEmpty(r.Mission) ? "STORY" : r.Mission.ToUpperInvariant();
            if (!Token(mission)) mission = "STORY";
            string rank = r.Rank ?? Rank(r.Seconds, r.Heads);
            if (rank != "GOLD" && rank != "SILVER" && rank != "BRONZE") rank = Rank(r.Seconds, r.Heads);
            return string.Format(CultureInfo.InvariantCulture, "recap {0} {1} {2} {3} {4} {5} {6}",
                mission, Clamp(r.Seconds, 0, 86400), Clamp(r.Cents, -10000000, 10000000), Clamp(r.Honor, -99, 99),
                Clamp(r.Kills, 0, 999), Clamp(r.Heads, 0, 999), rank);
        }

        public static bool TryRecap(string text, out Recap r)
        {
            r = new Recap();
            var f = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 8 || f[0] != "recap" || !Token(f[1])) return false;
            if (f[7] != "GOLD" && f[7] != "SILVER" && f[7] != "BRONZE") return false;
            int seconds, cents, honor, kills, heads;
            if (!Num(f[2], out seconds) || !Num(f[3], out cents) || !Num(f[4], out honor) || !Num(f[5], out kills) || !Num(f[6], out heads)) return false;
            if (seconds < 0 || seconds > 86400 || kills < 0 || kills > 999 || heads < 0 || heads > kills) return false;
            if (cents < -10000000 || cents > 10000000 || honor < -99 || honor > 99) return false;
            r.Mission = f[1];
            r.Seconds = seconds;
            r.Cents = cents;
            r.Honor = honor;
            r.Kills = kills;
            r.Heads = heads;
            r.Rank = f[7];
            return true;
        }

        // 0 greet, 1 antagonize, 2 the horse whistle (an animation, not a speech line).
        // 3 yes, 4 no, 5 help, 6 wait, 7 follow, 8 enemy. Chat /yes and the rest.
        public static readonly string[] Talk =
        {
            "GENERIC_HOWS_IT_GOING", "GENERIC_CURSE_MED", "",
            "GENERIC_THANKS", "GENERIC_GOODBYE", "GENERIC_SHOCKED_MED",
            "GENERIC_CHEER", "GENERIC_HOWS_IT_GOING", "GENERIC_FRIGHTENED_MED",
        };

        public static string SayLine(int index) =>
            index >= 0 && index < Talk.Length ? "say " + index.ToString(CultureInfo.InvariantCulture) : null;

        public static int ParseSay(string text)
        {
            var f = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 2 || f[0] != "say") return -1;
            int i;
            if (!int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out i) || i < 0 || i >= Talk.Length) return -1;
            return i;
        }

        public const float ReloadMetres = 45f;     // one tick: a checkpoint put her back, not a horse's stride
        public const int ReloadHoldMs = 8000;      // the script vanishing for less than this is a reload, not the end
        public const float WithHostMetres = 30f;   // after a shared cutscene the guest has to be this close, and in it

        public struct Fail
        {
            public bool Failed;   // the mission failed; false is a checkpoint move that kept the same attempt
            public string Mission;
            public int Checkpoint;
            public float X, Y, Z, Heading;
        }

        // The guest is in her mission when this session is up and her game says so: the mission flag on her
        // player, or a live objective. This game's own story flag is not hers.
        public static bool InMission(bool connected, bool hostInMission, bool hasObjective) =>
            connected && (hostInMission || hasObjective);

        // After a shared cutscene: not in it yet, or still left where the scene started.
        public static bool MustJoin(bool afterCutscene, bool inMission, float metresFromHost) =>
            afterCutscene && (!inMission || metresFromHost > WithHostMetres);

        public static bool Pull(bool afterCutscene, float metresFromHost) =>
            afterCutscene && metresFromHost > WithHostMetres && metresFromHost < 20000f;

        public static bool IsReload(float jumpedMetres) =>
            jumpedMetres >= ReloadMetres && jumpedMetres < 20000f;

        // Who is speaking on the host, so the other games move those mouths.
        // "lips <arthur 0|1> <count> <model> <x> <y> <z> ..." up to four companions.
        // "cap <sentence>" is the subtitle on her screen for that same line.
        public struct Speaker
        {
            public uint Model;
            public float X, Y, Z;
        }

        public const int LipsMax = 4;

        public static string LipsLine(bool player, Speaker[] who)
        {
            int n = who == null ? 0 : who.Length;
            if (n > LipsMax) n = LipsMax;
            var sb = new StringBuilder();
            sb.Append("lips ");
            sb.Append(player ? '1' : '0');
            sb.Append(' ');
            sb.Append(n.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < n; i++)
            {
                sb.Append(' ');
                sb.Append(who[i].Model.ToString(CultureInfo.InvariantCulture));
                sb.Append(' ');
                sb.Append(who[i].X.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(' ');
                sb.Append(who[i].Y.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(' ');
                sb.Append(who[i].Z.ToString("0.0", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static bool TryLips(string text, out bool player, out Speaker[] who)
        {
            player = false;
            who = null;
            var p = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 3 || p[0] != "lips" || (p[1] != "0" && p[1] != "1")) return false;
            int n;
            if (!Num(p[2], out n) || n < 0 || n > LipsMax || p.Length != 3 + n * 4) return false;
            var list = new Speaker[n];
            for (int i = 0; i < n; i++)
            {
                int b = 3 + i * 4;
                uint model;
                float x, y, z;
                if (!uint.TryParse(p[b], NumberStyles.Integer, CultureInfo.InvariantCulture, out model) || model == 0) return false;
                if (!Flt(p[b + 1], out x) || !Flt(p[b + 2], out y) || !Flt(p[b + 3], out z)) return false;
                list[i] = new Speaker { Model = model, X = x, Y = y, Z = z };
            }
            player = p[1] == "1";
            who = list;
            return true;
        }

        // A dialogue label (SAL1_RIDE_LN1) is not the sentence. The game turns that key into the line.
        public static bool IsLabelKey(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 3 || s.Length > 80) return false;
            bool under = false, space = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_') under = true;
                else if (c == ' ') space = true;
                else if (c == ':' || c == '.' || c == ',' || c == '\'' || c == '?' || c == '!') return false;
            }
            return under && !space;
        }

        // raw is what the speech native returned. resolved is that key turned into words.
        public static string Spoken(string raw, string resolved)
        {
            if (IsLabelKey(raw)) return CaptionLine(resolved);
            return CaptionLine(raw);
        }

        // The sentence under the ride. Markup and a label key (SAL1_RIDE_LN1) are not a caption.
        public static string CaptionLine(string sentence)
        {
            string s = Plain(sentence);
            if (!Sentence(s)) return null;
            return "cap " + s;
        }

        public static bool TryCaption(string text, out string sentence)
        {
            sentence = null;
            if (text == null || !text.StartsWith("cap ")) return false;
            string s = Plain(text.Substring(4));
            if (!Sentence(s)) return false;
            sentence = s;
            return true;
        }

        static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length && sb.Length < 180; i++)
            {
                char c = text[i];
                if (c == '~')
                {
                    int j = text.IndexOf('~', i + 1);
                    if (j < 0) break;
                    i = j;
                    continue;
                }
                if (c == '<' || c == '>' || c == '\r' || c == '\n' || c == '|') continue;
                if (c < ' ') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        static bool Sentence(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 2 || s.Length > 180) return false;
            if (s == "NULL") return false;
            bool space = false, lower = false, underscore = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == ' ') space = true;
                else if (c == '_') underscore = true;
                else if (c >= 'a' && c <= 'z') lower = true;
            }
            if (underscore && !space) return false;
            return space || lower || s.Length <= 12;
        }

        public static string FailLine(bool failed, string mission, int checkpoint, float x, float y, float z, float heading)
        {
            string name = string.IsNullOrEmpty(mission) ? "STORY" : mission.ToUpperInvariant();
            if (!Token(name)) name = "STORY";
            int cp = checkpoint < -1 ? -1 : checkpoint > 63 ? 63 : checkpoint;
            heading = heading % 360f;
            if (heading < 0f) heading += 360f;
            return string.Format(CultureInfo.InvariantCulture, "fail {0} {1} {2} {3:0.0} {4:0.0} {5:0.0} {6:0.0}",
                failed ? 1 : 0, name, cp, ClampF(x), ClampF(y), ClampF(z), heading);
        }

        public static bool TryFail(string text, out Fail f)
        {
            f = new Fail();
            var p = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 8 || p[0] != "fail" || (p[1] != "0" && p[1] != "1") || !Token(p[2])) return false;
            int cp;
            float x, y, z, h;
            if (!Num(p[3], out cp) || cp < -1 || cp > 63) return false;
            if (!Flt(p[4], out x) || !Flt(p[5], out y) || !Flt(p[6], out z) || !Flt(p[7], out h)) return false;
            if (h < 0f || h > 360f) return false;
            f.Failed = p[1] == "1";
            f.Mission = p[2];
            f.Checkpoint = cp;
            f.X = x;
            f.Y = y;
            f.Z = z;
            f.Heading = h;
            return true;
        }

        static bool Token(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 48) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!(c >= 'A' && c <= 'Z') && !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_') return false;
            }
            return true;
        }

        static bool Num(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

        static bool Flt(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && Math.Abs(v) <= 20000f;

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        static float ClampF(float v)
        {
            if (float.IsNaN(v)) return 0f;
            if (v < -20000f) return -20000f;
            if (v > 20000f) return 20000f;
            return v;
        }

        // One conversation event from her game, after the sentence is resolved.
        // The subtitle is a field of the event. It is not the event.
        // "dlg v <mission> <epoch> <generation> <seq> <root|-> <lineIndex> <startTick> <lineId> <speaker|-> <choices> <ageMs> <sentence>"
        // "dlg b <mission> <generation> <seq> <ageMs> <lineId> <speaker|-> <sentence>" still parses.
        // "dlg e <mission> <generation> <seq>" closes it. A later generation
        // (the next checkpoint) drops anything still showing.
        public struct Dlg
        {
            public bool End;
            public bool Advance;
            public string Mission;
            public int Epoch;
            public int Generation;
            public int Seq;
            public int AgeMs;
            public int StartTick;
            public int LineIndex;
            public int ChoiceCount;
            public int ChoiceIndex;
            public bool Choice;
            public uint LineId;
            public string Root;
            public string Speaker;
            public string Text;
        }

        // A speech label such as SAL1_RIDE_LN1. The part before _LN is the
        // conversation root and the digits are the line index. A sentence is not a root.
        public static bool SplitLine(string label, out string root, out int index)
        {
            root = null;
            index = -1;
            if (!IsLabelKey(label)) return false;
            int at = label.LastIndexOf("_LN", StringComparison.Ordinal);
            if (at <= 0 || at + 3 >= label.Length) return false;
            for (int i = at + 3; i < label.Length; i++)
                if (label[i] < '0' || label[i] > '9') return false;
            if (!int.TryParse(label.Substring(at + 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) return false;
            if (index < 0 || index > 999) { index = -1; return false; }
            root = label.Substring(0, at);
            if (!Token(root)) { root = null; index = -1; return false; }
            return true;
        }

        // Choice count is how many choices were read. Zero means none were read.
        // Prompt lists are not walked from here.
        public static string DlgEvent(string mission, int epoch, int generation, int seq, string root, int lineIndex, int startTick, uint lineId, string speaker, int choices, int ageMs, string text)
        {
            if (!Token(mission) || epoch < 1 || epoch > 9999 || generation < 1 || generation > 9999 || seq < 1 || seq > 99999) return null;
            if (ageMs < 0 || ageMs > 60000 || lineId == 0 || lineIndex < -1 || lineIndex > 999 || choices < 0 || choices > 8) return null;
            string who = SpeakerToken(speaker);
            string body = StripCodes(text);
            if (!HasLetter(body) || IsLabelKey(body) || IsNullLine(body) || IsBareHash(body)) return null;
            if (body.Length > 160) body = body.Substring(0, 160);
            string r = !string.IsNullOrEmpty(root) && Token(root) ? root : "-";
            return string.Format(CultureInfo.InvariantCulture, "dlg v {0} {1} {2} {3} {4} {5} {6} {7:X8} {8} {9} {10} {11}",
                mission, epoch, generation, seq, r, lineIndex, startTick, lineId, who, choices, ageMs, body);
        }

        // The line's own choice labels, SAL1_RIDE_LN1_C1 onward. Not a prompt list.
        public static string ChoiceLabel(string lineKey, int n)
        {
            if (n < 1 || n > Reel.MaxChoices || !IsLabelKey(lineKey)) return null;
            string key = lineKey + "_C" + n.ToString(CultureInfo.InvariantCulture);
            if (!IsLabelKey(key)) return null;
            return key;
        }

        // One choice under the open line. Index is 0..3.
        public static string DlgChoice(string mission, int epoch, int generation, int seq, int index, string text)
        {
            if (!Token(mission) || epoch < 1 || epoch > 9999 || generation < 1 || generation > 9999 || seq < 1 || seq > 99999) return null;
            if (index < 0 || index >= Reel.MaxChoices) return null;
            string body = StripCodes(text);
            if (!HasLetter(body) || IsLabelKey(body) || IsNullLine(body) || IsBareHash(body)) return null;
            if (body.Length > 80) body = body.Substring(0, 80);
            return string.Format(CultureInfo.InvariantCulture, "dlg o {0} {1} {2} {3} {4} {5}",
                mission, epoch, generation, seq, index, body);
        }

        public static string DlgBegin(string mission, int generation, int seq, int ageMs, uint lineId, string speaker, string text)
        {
            if (!Token(mission) || generation < 1 || generation > 9999 || seq < 1 || seq > 99999) return null;
            if (ageMs < 0 || ageMs > 60000 || lineId == 0) return null;
            string who = SpeakerToken(speaker);
            string body = StripCodes(text);
            if (!HasLetter(body) || IsLabelKey(body) || IsNullLine(body)) return null;
            if (body.Length > 160) body = body.Substring(0, 160);
            return string.Format(CultureInfo.InvariantCulture, "dlg b {0} {1} {2} {3} {4:X8} {5} {6}",
                mission, generation, seq, ageMs, lineId, who, body);
        }

        public static string DlgEnd(string mission, int generation, int seq)
        {
            if (!Token(mission) || generation < 1 || generation > 9999 || seq < 1 || seq > 99999) return null;
            return string.Format(CultureInfo.InvariantCulture, "dlg e {0} {1} {2}", mission, generation, seq);
        }

        // The checkpoint moved. Older lines are finished. A line already showing
        // in this generation is left up: this is not an end.
        public static string DlgGen(string mission, int generation)
        {
            if (!Token(mission) || generation < 1 || generation > 9999) return null;
            return string.Format(CultureInfo.InvariantCulture, "dlg g {0} {1}", mission, generation);
        }

        public static bool TryDlg(string text, out Dlg line)
        {
            line = new Dlg();
            var p = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 4 && p[0] == "dlg" && p[1] == "g" && Token(p[2]))
            {
                int moved;
                if (!Num(p[3], out moved) || moved < 1 || moved > 9999) return false;
                line.Mission = p[2];
                line.Generation = moved;
                line.Advance = true;
                return true;
            }
            if (p.Length >= 14 && p[0] == "dlg" && p[1] == "v" && Token(p[2]))
            {
                int epoch, genV, seqV, lineIndex, startTick, choices, ageV;
                uint idV;
                if (!Num(p[3], out epoch) || epoch < 1 || epoch > 9999) return false;
                if (!Num(p[4], out genV) || genV < 1 || genV > 9999) return false;
                if (!Num(p[5], out seqV) || seqV < 1 || seqV > 99999) return false;
                if (p[6] != "-" && !Token(p[6])) return false;
                if (!Num(p[7], out lineIndex) || lineIndex < -1 || lineIndex > 999) return false;
                if (!Num(p[8], out startTick)) return false;
                if (!uint.TryParse(p[9], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out idV) || idV == 0) return false;
                if (p[10] != "-" && !SpeakerOk(p[10])) return false;
                if (!Num(p[11], out choices) || choices < 0 || choices > 8) return false;
                if (!Num(p[12], out ageV) || ageV < 0 || ageV > 60000) return false;
                var said = new StringBuilder();
                for (int i = 13; i < p.Length; i++)
                {
                    if (said.Length > 0) said.Append(' ');
                    said.Append(p[i]);
                }
                string heard = StripCodes(said.ToString());
                if (!HasLetter(heard) || IsLabelKey(heard) || IsNullLine(heard) || IsBareHash(heard)) return false;
                line.Mission = p[2];
                line.Epoch = epoch;
                line.Generation = genV;
                line.Seq = seqV;
                line.Root = p[6] == "-" ? "" : p[6];
                line.LineIndex = lineIndex;
                line.StartTick = startTick;
                line.LineId = idV;
                line.Speaker = p[10] == "-" ? "" : p[10];
                line.ChoiceCount = choices;
                line.AgeMs = ageV;
                line.Text = heard;
                return true;
            }
            if (p.Length >= 8 && p[0] == "dlg" && p[1] == "o" && Token(p[2]))
            {
                int epochO, genO, seqO, indexO;
                if (!Num(p[3], out epochO) || epochO < 1 || epochO > 9999) return false;
                if (!Num(p[4], out genO) || genO < 1 || genO > 9999) return false;
                if (!Num(p[5], out seqO) || seqO < 1 || seqO > 99999) return false;
                if (!Num(p[6], out indexO) || indexO < 0 || indexO >= Reel.MaxChoices) return false;
                var picked = new StringBuilder();
                for (int i = 7; i < p.Length; i++)
                {
                    if (picked.Length > 0) picked.Append(' ');
                    picked.Append(p[i]);
                }
                string option = StripCodes(picked.ToString());
                if (!HasLetter(option) || IsLabelKey(option) || IsNullLine(option) || IsBareHash(option)) return false;
                line.Mission = p[2];
                line.Epoch = epochO;
                line.Generation = genO;
                line.Seq = seqO;
                line.ChoiceIndex = indexO;
                line.Choice = true;
                line.Text = option;
                return true;
            }
            if (p.Length < 5 || p[0] != "dlg" || !Token(p[2])) return false;
            int gen, seq;
            if (!Num(p[3], out gen) || gen < 1 || gen > 9999) return false;
            if (!Num(p[4], out seq) || seq < 1 || seq > 99999) return false;
            line.Mission = p[2];
            line.Generation = gen;
            line.Seq = seq;
            if (p[1] == "e" && p.Length == 5) { line.End = true; return true; }
            if (p[1] != "b" || p.Length < 9) return false;
            int age;
            uint id;
            if (!Num(p[5], out age) || age < 0 || age > 60000) return false;
            if (!uint.TryParse(p[6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id) || id == 0) return false;
            if (p[7] != "-" && !SpeakerOk(p[7])) return false;
            var sb = new StringBuilder();
            for (int i = 8; i < p.Length; i++)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(p[i]);
            }
            string body = StripCodes(sb.ToString());
            if (!HasLetter(body) || IsLabelKey(body) || IsNullLine(body)) return false;
            line.AgeMs = age;
            line.LineId = id;
            line.Speaker = p[7] == "-" ? "" : p[7];
            line.Text = body;
            return true;
        }

        // The guest's copy of the line. One at a time, in sequence, and gone
        // when the checkpoint generation moves on.
        public sealed class Reel
        {
            public const int MaxMs = 8000;
            public const int MaxChoices = 4;
            public int Generation { get; private set; }
            public int Seq { get; private set; }
            public string Mission { get; private set; }
            public string Speaker { get; private set; }
            public string Text { get; private set; }
            public bool Showing { get; private set; }
            readonly string[] _choice = new string[MaxChoices];
            int _shownAt;
            uint _shownLine;

            public string Choice(int index) => index >= 0 && index < MaxChoices ? _choice[index] : null;

            public bool Offer(Dlg line, int now)
            {
                if (line.Mission == null || line.Generation < 1) return false;
                if (line.Choice)
                {
                    if (!Showing || line.Generation != Generation || line.Seq != Seq) return false;
                    if (line.ChoiceIndex < 0 || line.ChoiceIndex >= MaxChoices || string.IsNullOrEmpty(line.Text)) return false;
                    if (_choice[line.ChoiceIndex] == line.Text) return false;
                    _choice[line.ChoiceIndex] = line.Text;
                    return true;
                }
                if (line.Advance)
                {
                    if (Mission != null && line.Mission != Mission)
                    {
                        Generation = 0;
                        Seq = 0;
                        Showing = false;
                        ClearChoices();
                    }
                    if (line.Generation <= Generation) return false;
                    Generation = line.Generation;
                    Mission = line.Mission;
                    Seq = 0;
                    _shownLine = 0;
                    Showing = false;
                    ClearChoices();
                    return true;
                }
                if (line.Seq < 1) return false;
                if (Mission != null && line.Mission != Mission)
                {
                    Generation = 0;
                    Seq = 0;
                    _shownLine = 0;
                    Showing = false;
                }
                if (line.Generation < Generation) return false;
                if (line.Generation > Generation)
                {
                    Generation = line.Generation;
                    Seq = 0;
                    _shownLine = 0;
                    Showing = false;
                }
                Mission = line.Mission;
                if (line.End)
                {
                    if (!Showing || line.Seq != Seq) return false;
                    Showing = false;
                    ClearChoices();
                    return true;
                }
                if (line.Seq <= Seq || string.IsNullOrEmpty(line.Text)) return false;
                if (line.AgeMs >= MaxMs) return false;
                if (line.LineId != 0 && line.LineId == _shownLine) return false;
                Seq = line.Seq;
                Speaker = line.Speaker ?? "";
                Text = line.Text;
                _shownLine = line.LineId;
                Showing = true;
                ClearChoices();
                int age = line.AgeMs < 0 ? 0 : line.AgeMs > MaxMs ? MaxMs : line.AgeMs;
                _shownAt = now - age;
                return true;
            }

            public bool Visible(int now)
            {
                if (!Showing) return false;
                if (unchecked(now - _shownAt) > MaxMs) { Showing = false; return false; }
                return true;
            }

            public void Clear()
            {
                Showing = false;
                Seq = 0;
                Generation = 0;
                Mission = null;
                Speaker = null;
                Text = null;
                _shownLine = 0;
                ClearChoices();
            }

            void ClearChoices()
            {
                for (int i = 0; i < _choice.Length; i++) _choice[i] = null;
            }
        }

        // 0 means the byte was not on the packet. A real reading is 1 (empty) through 255 (full).
        public static class HorseVitals
        {
            public static byte Pack(float fraction)
            {
                if (float.IsNaN(fraction) || float.IsInfinity(fraction) || fraction < 0f) fraction = 0f;
                if (fraction > 1f) fraction = 1f;
                int b = (int)Math.Round(fraction * 254f) + 1;
                if (b < 1) b = 1;
                if (b > 255) b = 255;
                return (byte)b;
            }

            public static int Core(byte packed)
            {
                if (packed == 0) return 0;
                int c = (packed * 100 + 254) / 255;
                if (c < 1) c = 1;
                if (c > 100) c = 100;
                return c;
            }
        }

        public struct Shown
        {
            public string Marked;
            public string Plain;
        }

        // Speaker name in the game's subtitle colour, then the sentence in white.
        // Two lines at most. Colour codes in the sentence itself are not kept.
        public static Shown[] Present(string speaker, string sentence)
        {
            string body = StripCodes(sentence);
            if (!HasLetter(body) || IsBareHash(body) || IsNullLine(body)) return null;
            if (body.Length > 160) body = body.Substring(0, 160);
            string second;
            string first = Wrap(body, 54, out second);
            string who = SpeakerToken(speaker);
            if (who == "-") who = "";
            var lines = new List<Shown>();
            var top = new Shown();
            top.Plain = who.Length == 0 ? first : who + " " + first;
            top.Marked = who.Length == 0 ? "~COLOR_WHITE~" + first : "~COLOR_SUBTITLE_SPEAKER~" + who + "~COLOR_WHITE~ " + first;
            lines.Add(top);
            if (second != null)
            {
                var more = new Shown();
                more.Plain = second;
                more.Marked = "~COLOR_WHITE~" + second;
                lines.Add(more);
            }
            return lines.ToArray();
        }

        static string SpeakerToken(string speaker)
        {
            if (!SpeakerOk(speaker)) return "-";
            return speaker;
        }

        static bool SpeakerOk(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 24) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!(c >= 'A' && c <= 'Z') && !(c >= 'a' && c <= 'z')) return false;
            }
            return true;
        }

        static string StripCodes(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length && sb.Length < 180; i++)
            {
                char c = text[i];
                if (c == '~')
                {
                    int j = text.IndexOf('~', i + 1);
                    if (j < 0) break;
                    i = j;
                    continue;
                }
                if (c == '<' || c == '>' || c == '|' || c == '\r' || c == '\n') continue;
                if (c < ' ') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // An unresolved subtitle id (B327D325). Not a sentence, and not one we invent.
        public static bool IsNullLine(string s) =>
            s != null && s.Trim().Equals("NULL", StringComparison.OrdinalIgnoreCase);

        public static bool IsBareHash(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 6 || s.Length > 8) return false;
            bool digit = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
                if (!hex) return false;
                if (c >= '0' && c <= '9') digit = true;
            }
            return digit;
        }

        static bool HasLetter(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) return true;
            return false;
        }

        static string Wrap(string text, int width, out string rest)
        {
            rest = null;
            if (text.Length <= width) return text;
            int cut = text.LastIndexOf(' ', width);
            if (cut < 12) cut = width;
            rest = text.Substring(cut).Trim();
            if (rest.Length > width) rest = rest.Substring(0, width);
            if (rest.Length == 0) rest = null;
            return text.Substring(0, cut).Trim();
        }
    }
}
