// Story mission dialogue in guests' games ([Gameplay] MissionDialogue; the notice and table: src/Net/Conversation.cs).
// Host: while a story mission runs and something talks, asks the game which of the mission's conversation names is
// playing (a batch a tick), then follows that one: its line, paused or not, over; says so twice a second. Guest in the
// mission party, near the host: makes the same conversation in our game with the host's stand-in as the host's
// character and copies of the same people (by model) as the others, the stand-in for anyone without a copy, and plays
// it, skipping to the host's line when we come in late and pausing when the host's mission pauses it. Not during a
// story cutscene here: those carry their own dialogue.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionDialogue
    {
        public static bool On = true;
        /// <summary>Testing ([Testing] DialogueAsMission=): with no story mission running, look for this mission's conversations.</summary>
        public static string TestMission;
        const int ScanBatch = 48, LoadMs = 8000, CopyReach = 60, EndHoldMs = 1000;

        // Host
        string _mission, _root, _sentRoot;
        string[] _roots = new string[0];
        int _scanAt, _sentLine = int.MinValue, _latchedLine = int.MinValue;
        bool _sentPaused;
        DialogueChoice _sentChoice, _latched;
        uint _antagonize, _defuse;
        long _lastSentMs, _talkSinceMs = -1, _endSinceMs = -1;
        readonly HashSet<string> _unknownLogged = new HashSet<string>();

        // Guest
        ConversationMsg _last;
        long _lastAtMs;
        string _playing, _failed;
        int _step;   // 1 loading, 2 playing, 3 ours is over (wait for the host's next)
        long _stepMs;
        bool _paused, _caughtUp, _noStandInLogged;
        int _lastLine = int.MinValue, _choiceAt = int.MinValue;
        bool _offerSaid;
        readonly List<(string name, int ped)> _cast = new List<(string, int)>();
        readonly HashSet<int> _heard = new HashSet<int>();

        public string ActiveRoot => _root ?? _playing;
        public int ActiveLine => _root != null ? _sentLine : _lastLine;

        public void HostTick(ServerLink link, string mission, bool hosting, long now)
        {
            if (MissionProbe.QuietNatives) return;
            mission = mission ?? TestMission;
            if (!On || !hosting || link.Roster.Count < 2 || mission == null) { HostEnd(link, null); _mission = null; return; }
            if (mission != _mission)
            {
                HostEnd(link, null);
                _mission = mission; _roots = Conversations.Roots(mission); _scanAt = 0; _talkSinceMs = -1;
                CoopScript.Log($"dialogue: {mission} has {_roots.Length} conversation names to look for");
            }
            if (_root != null)
            {
                bool created = AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(_root), playing = AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_root);
                int line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(_root);
                var (ended, paused) = Conversations.State(created, playing, line);
                var choice = ReadChoice(line);
                // An antagonize or defuse prompt is not the end. The guest stays in the scene until the choice plays and the host ends it.
                if (choice == DialogueChoice.Offer) _endSinceMs = -1;
                // Over once it stays over for a moment: between its lines (and just after it starts) the game can say
                // "not playing" for a tick, and an end sent then stops the guests' copy while it's still loading.
                if (ended && choice != DialogueChoice.Offer && _endSinceMs < 0) _endSinceMs = now;
                if (!ended || choice == DialogueChoice.Offer) _endSinceMs = -1;
                if (ended && choice != DialogueChoice.Offer && now - _endSinceMs >= EndHoldMs) { HostEnd(link, "over"); return; }
                if (ended && choice != DialogueChoice.Offer) return;
                if (line != _sentLine || paused != _sentPaused || choice != _sentChoice || now - _lastSentMs >= ConversationMsg.SendEveryMs)
                {
                    if (paused != _sentPaused) CoopScript.Log($"dialogue: {_root} {(paused ? "paused" : "goes on")} at line {line}");
                    if (choice == DialogueChoice.Offer && _sentChoice != DialogueChoice.Offer)
                        CoopScript.Log($"dialogue: {_root} offers antagonize or defuse at line {line}");
                    if (choice == DialogueChoice.Antagonize || choice == DialogueChoice.Defuse)
                        CoopScript.Log($"dialogue: {_root} plays {(choice == DialogueChoice.Antagonize ? "antagonize" : "defuse")} at line {line}");
                    Send(link, line, paused, choice, now);
                }
                return;
            }
            if (_roots.Length == 0 || !AUDIO._IS_ANY_CONVERSATION_PLAYING(false)) { _talkSinceMs = -1; return; }
            if (_talkSinceMs < 0) _talkSinceMs = now;
            for (int k = 0; k < Math.Min(ScanBatch, _roots.Length); k++)
            {
                string r = _roots[_scanAt++ % _roots.Length];
                if (!AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(r)) continue;
                _root = r; _sentRoot = r; _talkSinceMs = -1;
                int line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(r);
                CoopScript.Log($"dialogue: {mission}'s {r} is playing here (line {line}): sending it to the party");
                Send(link, line, false, DialogueChoice.None, now);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Conversation, Msg(line, false, DialogueChoice.None).Write());
                return;
            }
            // Something has talked for a while and none of the mission's names is playing: ambient talk, or a
            // conversation the table misses. Logged once a mission, so a log shows which.
            if (now - _talkSinceMs > 8000 && _unknownLogged.Add(mission))
                CoopScript.Log($"dialogue: something talks in {mission} for 8 s and none of its {_roots.Length} conversation names is playing (ambient talk, or one the table misses)");
        }

        ConversationMsg Msg(int line, bool paused, DialogueChoice choice) => new ConversationMsg
        {
            Mission = _mission, Root = _root, Line = line, Paused = paused, Choice = choice,
            Player = Conversations.PlayerName(ENTITY.GET_ENTITY_MODEL(PLAYER.PLAYER_PED_ID()) == MISC.GET_HASH_KEY("player_three")),
        };

        // Antagonize is the lock-on negative, defuse the lock-on positive. A press is kept until the line moves,
        // so a guest that hears the notice a moment later still plays that response.
        DialogueChoice ReadChoice(int line)
        {
            if (_antagonize == 0)
            {
                _antagonize = MISC.GET_HASH_KEY("INPUT_INTERACT_LOCKON_NEG");
                _defuse = MISC.GET_HASH_KEY("INPUT_INTERACT_LOCKON_POS");
            }
            bool ant = PAD.IS_CONTROL_JUST_PRESSED(0, _antagonize) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, _antagonize);
            bool def = PAD.IS_CONTROL_JUST_PRESSED(0, _defuse) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, _defuse);
            if (ant) { _latched = DialogueChoice.Antagonize; _latchedLine = line; }
            else if (def) { _latched = DialogueChoice.Defuse; _latchedLine = line; }
            if (_latched != DialogueChoice.None && _latchedLine == line) return _latched;
            if (line != _latchedLine) _latched = DialogueChoice.None;
            bool offered = PAD.IS_CONTROL_ENABLED(0, _antagonize) || PAD.IS_CONTROL_ENABLED(0, _defuse);
            return offered ? DialogueChoice.Offer : DialogueChoice.None;
        }

        void Send(ServerLink link, int line, bool paused, DialogueChoice choice, long now)
        {
            link.SendNotice(Protocol.Broadcast, NoticeKind.Conversation, Msg(line, paused, choice).Write());
            _sentLine = line; _sentPaused = paused; _sentChoice = choice; _lastSentMs = now;
        }

        void HostEnd(ServerLink link, string why)
        {
            if (_sentRoot != null)
            {
                if (why != null) CoopScript.Log($"dialogue: {_sentRoot} {why}");
                string end = new ConversationMsg { Root = _sentRoot, End = true }.Write();
                link.SendNotice(Protocol.Broadcast, NoticeKind.Conversation, end);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Conversation, end);
            }
            _root = null; _sentRoot = null; _sentLine = int.MinValue; _sentPaused = false; _sentChoice = DialogueChoice.None;
            _latched = DialogueChoice.None; _latchedLine = int.MinValue; _endSinceMs = -1;
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId) return;
            var m = ConversationMsg.Read(text);
            if (m == null) return;
            _last = m; _lastAtMs = now;
        }

        /// <summary>Guest side, every tick. member: we're in the host's mission party and close by.</summary>
        public void GuestTick(bool member, MirrorWorld mirror, Func<byte, int> standIn, byte host, long now)
        {
            if (MissionProbe.QuietNatives) return;
            bool want = On && member && _last != null && !_last.End && now - _lastAtMs < ConversationMsg.StaleMs && !Cutscenes.Playing;
            if (_playing != null && (!want || _last.Root != _playing))
                Stop(!want ? (Cutscenes.Playing ? "a cutscene plays" : "the host's is over") : "the host moved on to " + _last.Root);
            if (!want) { if (_last == null || _last.End) _failed = null; return; }
            if (_failed == _last.Root) return;
            if (_playing == null) { Begin(mirror, standIn(host), now); return; }   // no stand-in yet (after a cutscene, a move): next tick
            if (_step == 1)
            {
                if (AUDIO.IS_SCRIPTED_CONVERSATION_LOADED(_playing))
                {
                    AUDIO.START_PRELOADED_CONVERSATION(_playing);
                    CoopScript.Log($"dialogue: {_playing} loaded in {now - _stepMs} ms, playing here (the host at line {_last.Line})");
                    _step = 2; _stepMs = now; _caughtUp = false; _paused = false; _lastLine = int.MinValue;
                }
                else if (now - _stepMs > LoadMs) Fail("it didn't load in time");
                return;
            }
            if (_step != 2) return;
            bool playing = AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_playing);
            int line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(_playing);
            if (!_caughtUp && line >= 0)
            {
                int skip = Conversations.Skip(_last.Line, line);
                if (skip > 0)
                {
                    AUDIO.SKIP_TO_NEXT_SCRIPTED_CONVERSATION_LINE(_playing);
                    CoopScript.Log($"dialogue: {_playing} skipping line {line} toward host line {_last.Line}");
                }
                else _caughtUp = true;
            }
            foreach (var (name, ped) in _cast)
                if (Peds.Exists(ped) && AUDIO.IS_ANY_SPEECH_PLAYING(ped) && _heard.Add(ped))
                    CoopScript.Log($"dialogue: {_playing}: {(ped == _cast[0].ped ? "the host's stand-in" : "the copy for " + name)} talks (line {line})");
            if (line != _lastLine && line >= 0) { _lastLine = line; CoopScript.Log($"dialogue: {_playing} line {line} here, the host's {_last.Line}"); }
            if (_last.Choice == DialogueChoice.Offer && !_offerSaid)
            {
                _offerSaid = true;
                CoopScript.Log($"dialogue: {_playing} stays in the scene: the host is offered antagonize or defuse");
            }
            if (_last.Choice != DialogueChoice.Offer) _offerSaid = false;
            if ((_last.Choice == DialogueChoice.Antagonize || _last.Choice == DialogueChoice.Defuse) && _choiceAt != _last.Line && playing)
            {
                _choiceAt = _last.Line;
                AUDIO.SKIP_TO_NEXT_SCRIPTED_CONVERSATION_LINE(_playing);
                CoopScript.Log($"dialogue: {_playing} plays the host's {(_last.Choice == DialogueChoice.Antagonize ? "antagonize" : "defuse")} (line {_last.Line})");
                _step = 2;
            }
            if (_last.Paused && !_paused && (playing || line >= 0))
            {
                AUDIO.PAUSE_SCRIPTED_CONVERSATION(_playing, true, true, false, true); _paused = true;
                CoopScript.Log($"dialogue: {_playing} paused here at line {line}, as the host's");
            }
            else if (!_last.Paused && _paused)
            {
                AUDIO.RESTART_SCRIPTED_CONVERSATION(_playing); _paused = false; _stepMs = now;
                CoopScript.Log($"dialogue: {_playing} goes on here, as the host's");
            }
            if (!_paused && !playing && line < 0 && now - _stepMs > 3000 && _last.Choice != DialogueChoice.Offer)
            {
                if (_lastLine == int.MinValue) { Fail("it loaded but never started: a speaker it needs may be missing from its names"); return; }
                CoopScript.Log($"dialogue: {_playing} over here (last line {_lastLine}; the host at line {_last.Line})");
                AUDIO.STOP_SCRIPTED_CONVERSATION(_playing, false, true);
                _step = 3;   // the host's goes on a little longer, or the end notice is on its way: don't play it twice
            }
        }

        void Begin(MirrorWorld mirror, int stand, long now)
        {
            string root = _last.Root;
            if (stand == 0 || !Peds.Exists(stand))
            {
                if (!_noStandInLogged) CoopScript.Log($"dialogue: the host's {root} waits for the host's stand-in to be here");
                _noStandInLogged = true;
                return;
            }
            _noStandInLogged = false;
            var cast = Conversations.Cast(_last.Mission, _last.Player);
            var copies = new List<(int ped, uint model, float dist)>();
            var at = Peds.Position(stand);
            foreach (int h in mirror.CopyHandles())
                if (ENTITY.IS_ENTITY_A_PED(h) && !ENTITY.IS_ENTITY_DEAD(h))
                {
                    float d = (Peds.Position(h) - at).Length();
                    if (d < CopyReach) copies.Add((h, ENTITY.GET_ENTITY_MODEL(h), d));
                }
            if (AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(root)) AUDIO.STOP_SCRIPTED_CONVERSATION(root, false, true);
            AUDIO._CLEAR_CONVERSATION_HISTORY_FOR_SCRIPTED_CONVERSATION(root);
            if (!AUDIO.CREATE_NEW_SCRIPTED_CONVERSATION(root)) { Fail("the game wouldn't make it", root); return; }
            var byCopy = new List<string>();
            _cast.Clear(); _heard.Clear();
            foreach (string name in cast)
            {
                int ped = stand;
                if (name != _last.Player)
                {
                    var models = Conversations.ModelsOf(name).Select(m => MISC.GET_HASH_KEY(m)).ToArray();
                    var c = copies.Where(x => models.Contains(x.model)).OrderBy(x => x.dist).FirstOrDefault();
                    if (c.ped != 0) { ped = c.ped; byCopy.Add($"{name} ({c.model:X8})"); }
                }
                AUDIO.ADD_PED_TO_CONVERSATION(root, ped, name);
                _cast.Add((name, ped));
            }
            AUDIO.PRELOAD_SCRIPT_CONVERSATION(root, true, true, false);
            _playing = root; _step = 1; _stepMs = now;
            CoopScript.Log($"dialogue: making the host's {root} ({_last.Mission}) here: {cast.Count} names, by copies: " +
                           (byCopy.Count == 0 ? "none" : string.Join(", ", byCopy)) + ", the rest by the host's stand-in");
        }

        void Fail(string why, string root = null)
        {
            root = root ?? _playing;
            CoopScript.Log($"dialogue: the host's {root} can't play here ({why})");
            Stop(null);
            _failed = root;
        }

        public void Stop(string why)
        {
            if (why == "session ended") { _last = null; _failed = null; }
            if (_playing == null) { _cast.Clear(); _heard.Clear(); _lastLine = int.MinValue; return; }
            if (why != null) CoopScript.Log($"dialogue: {_playing} stopped here ({why})");
            if (AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(_playing)) AUDIO.STOP_SCRIPTED_CONVERSATION(_playing, false, true);
            _playing = null; _step = 0; _paused = false; _caughtUp = false; _lastLine = int.MinValue; _choiceAt = int.MinValue; _offerSaid = false;
            _cast.Clear(); _heard.Clear();
        }
    }
}
