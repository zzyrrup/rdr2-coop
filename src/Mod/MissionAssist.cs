// Story missions from the guests' side. Between missions the host's game shares
// where its story missions start (the mission markers on its map, read from
// the story scripts' mission table: src/Net/MissionMarkers.cs). During a mission
// it shares the yellow objective blips the host's map is showing (src/Mod/YellowBlips.cs).
// Guests see her map: the fog is taken off, and the same mission pins, with no
// line through them. During a mission those pins come off and only her yellow
// line stays. A guest in the mission party who gets to
// one first used to ask the host over. That prompt moved the host and fought
// both teleports (F9, and the party's "press N to stay, Y to go now"), so it
// is off. Guests can't do a mission step (talk,
// open, pick up) for the host: the prompt only answers the host's own buttons
// where the host stands, and the scene after it moves the host's character.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionAssist
    {
        public const float DefaultRadius = 8f;   // map points don't say how big their area is
        const int SendEveryMs = 3000, ReadEveryMs = 2000, RepeatChangeMs = 10000;
        const int JoinDelayMs = 3000;   // after F3, so a teleport on the other key is not the same move

        // Host: our mission markers as last shared.
        List<Objective> _sent = new List<Objective>();
        long _lastReadMs = -ReadEveryMs, _lastSendMs, _changedMs = -RepeatChangeMs;
        int _emptyReads;
        bool _emptyPinsSaid;
        bool _fromYellow;   // the list we are holding came from her yellow line, not a camp marker
        bool _sentYellow;
        bool _saloonLogged;
        string _objectiveSent = "";
        string _objective = "";
        string _beatShown = "";
        bool _sawGoLenny;
        string _heldLine;
        public static bool OwnHorse { get; private set; }
        string _detail = "";   // "saloon1 2": her mission and its stage, beside the sentence
        Vec3? _route;
        public System.Windows.Forms.Keys Key = System.Windows.Forms.Keys.F5;
        public System.Windows.Forms.Keys JoinKey = System.Windows.Forms.Keys.F3;
        bool _hostBusy;
        Vec3? _assistAt;
        string _assistName = "";
        bool _assistPending;
        long _assistSentMs = -10000, _objectiveHoldMs = -SendEveryMs;
        int _pressFrames;

        // Guest: the host's markers drawn here.
        public static bool HasFeed { get; private set; }     // her objective or a yellow pin is on this screen
        public static bool GuestRoute { get; private set; }  // the yellow line owns the GPS, not a map waypoint
        public static string FeedScript { get; private set; } = "";   // her script id, for the Chapter 1 gate
        public static bool CardShown { get; private set; }
        public static float CardTop { get; private set; }
        static bool _objectiveBand, _completeBand;

        public static void ObjectiveBand(bool on)
        {
            _objectiveBand = on;
            if (_completeBand) return;
            CardShown = on;
            CardTop = on ? 0.095f : 0f;
        }

        public static void CompleteBand(bool on)
        {
            _completeBand = on;
            if (on) { CardShown = true; CardTop = 0.28f; return; }
            CardShown = _objectiveBand;
            CardTop = _objectiveBand ? 0.095f : 0f;
        }
        bool _inMission;
        string _posseChip = "";
        bool _lineMode;    // her yellow line. Otherwise the mission pins on her map, with no route through them.
        bool _emptyRouteSaid;
        string _pinnedFor = "";
        bool _hostInMission, _sawHostMission;
        bool _mapShown;
        bool _inCut, _guestCut;
        List<Objective> _theirs = new List<Objective>();
        byte _theirsFrom;
        readonly List<int> _marks = new List<int>();
        long _assistGoAt;
        bool _moving;
        public bool MayStart = true;   // false until both players have readied, when there are two
        bool _readySaid;

        // Host side, every tick.
        public void HostTick(ServerLink link, Func<byte, PlayerState?> stateOf, long now)
        {
            // SAL1_INT: the notice had just gone out, and the next native in this tick closed her
            // game. The last pins and the last sentence keep going out. The map and the objective
            // line are read again the moment the scene ends. No blip calls on the way in.
            // A checkpoint burst (MCS4: 8→9→10→23→24→25) is the same kind of frame for a
            // minute after the last jump. The sentence is read again once the 20 s quiet
            // ends, so "Find Lenny" can move on. The yellow pins stay the last ones.
            if (MissionProbe.InMissionScene || MissionProbe.RestartHold)
            {
                _pressFrames = 0;
                HoldShares(link, now);
                return;
            }
            if (MissionProbe.EntityHold)
            {
                ShareObjective(link);
                HoldShares(link, now);
                return;
            }
            if (_theirsFrom != 0) ClearMarks();   // we host now: the old host's markers go
            HideHerMap();
            if (_assistPending && !MayStart)
            {
                if (!MissionProbe.ReleaseTick) SayReady();
            }
            else if (_assistPending)
            {
                if (_assistGoAt == 0)
                {
                    _assistGoAt = now + JoinDelayMs;
                    Say($"Co-op: joining {_assistName} at this step in a moment");
                }
                if (now >= _assistGoAt)
                {
                    _assistPending = false;
                    _assistGoAt = 0;
                    _readySaid = false;
                    if (!MissionProbe.InMissionScene && _assistAt.HasValue)
                    {
                        var dest = CoopScript.ToGame(_assistAt.Value);
                        if (Game.Player.Character.Position.DistanceTo(dest) > 18f)
                            GoTo(dest, _assistName, $"Co-op: {_assistName} is doing this step with you");
                        else Say($"Co-op: {_assistName} is doing this step with you");
                        _pressFrames = 45;
                        _saidPress = false;
                        CoopScript.Log($"mission step: with {_assistName} at {dest}");
                    }
                }
            }
            if (MissionProbe.InMissionScene) _pressFrames = 0;
            else if (_pressFrames > 0 && !MayStart) { if (!MissionProbe.ReleaseTick) SayReady(); }
            else if (_pressFrames > 0) { _readySaid = false; _pressFrames--; PressStep(); }
            if (now - _lastReadMs >= ReadEveryMs)
            {
                _lastReadMs = now;
                // Between missions: where they start. During one: the yellow objectives on our map.
                var list = new List<Objective>();
                bool story = MissionProbe.StoryMission;
                string side = story ? null : SideScriptNow(now);
                bool sideJob = MissionCard.SideScript(side);
                // The sentence can be up before the side-script scan names the job.
                // "Go to Carmody Dell" is that case: the route has to be the yellow pin.
                bool objectiveUp = _objective.Length > 0;
                bool fromScript = false;
                bool viaGps = false;
                bool triedGps = false;
                // The saloon ride is a known door. Do not make probe pins for it:
                // those stayed on her map as extra destinations, and the read
                // came back empty so the guest never got the line.
                bool saloon = story && (SaloonText(_objective) || SaloonRide());
                if (Sync.Markers && !MissionProbe.SceneSettling && !saloon)
                {
                    var near = CoopScript.ToNet(Game.Player.Character.Position);
                    list = story || sideJob || objectiveUp ? YellowBlips.Read(near, DefaultRadius)
                         : MissionProbe.GlobalsOk ? MissionMarkers.Read(MissionProbe.GInt, MissionProbe.GFloat, near, DefaultRadius)
                         : list;
                    // The saloon door is a known point. Every other objective is the
                    // pin the mission script itself created, the same route the guest got
                    // on the ride to Valentine.
                    bool mapQuiet = MissionProbe.HostQuiet || MissionProbe.InMissionScene
                        || MissionProbe.RestartHold || MissionProbe.EntityHold || MissionProbe.ReleaseTick;
                    if ((story || sideJob || objectiveUp) && !mapQuiet)
                    {
                        string script = story ? MissionProbe.RunningName : side;
                        var pins = YellowBlips.ScriptPins(script, near, DefaultRadius);
                        if (pins.Count > 0) { list = pins; fromScript = true; }
                    }
                    // The line she is actually following. Its far end is the waypoint,
                    // for every objective, not only the Valentine door.
                    if (objectiveUp && !mapQuiet && Game.Player.Character != null)
                    {
                        triedGps = true;
                        var here = Game.Player.Character.Position;
                        if (YellowBlips.GpsEnd(here, out var end))
                        {
                            list.Clear();
                            list.Add(new Objective { Position = CoopScript.ToNet(end), Radius = DefaultRadius });
                            fromScript = false;
                            viaGps = true;
                        }
                        else if (HorseObjective(_objective))
                        {
                            int horse = PLAYER.GET_MOUNT_OWNED_BY_PLAYER(Game.Player.Handle);
                            if (horse == 0) horse = PED._GET_LAST_MOUNT(PLAYER.PLAYER_PED_ID());
                            if (horse != 0 && ENTITY.DOES_ENTITY_EXIST(horse))
                            {
                                var c = ENTITY.GET_ENTITY_COORDS(horse, true, false);
                                list.Clear();
                                list.Add(new Objective { Position = CoopScript.ToNet(c), Radius = DefaultRadius });
                                fromScript = false;
                                viaGps = true;
                            }
                        }
                    }
                }
                if (saloon)
                {
                    list.Clear();
                    list.Add(new Objective { Position = SaloonDoor, Radius = DefaultRadius });
                    _fromYellow = true;
                    if (!_saloonLogged)
                    {
                        _saloonLogged = true;
                        CoopScript.Log("yellow line: Valentine saloon door");
                    }
                }
                bool lineRead = story || sideJob || objectiveUp;
                if (!lineRead) _fromYellow = false;
                else if (list.Count > 0) _fromYellow = true;
                if (lineRead && objectiveUp && triedGps && list.Count == 0 && !_emptyRouteSaid)
                {
                    _emptyRouteSaid = true;
                    CoopScript.Log("yellow line: the objective is up and the GPS route has no end yet");
                }
                if (list.Count > 0) _emptyRouteSaid = false;
                // A camp marker from before the mission is not her yellow line. Holding it
                // put a pin on Dutch for the whole ride to the saloon. An empty read of the
                // line itself is kept, so one failed read does not take the saloon off.
                // The same sentence keeps the pin it already found. A new sentence does not
                // keep the previous destination.
                bool findLenny = story && _objective.IndexOf("lenny", StringComparison.OrdinalIgnoreCase) >= 0;
                bool sameSentence = objectiveUp && _pinnedFor.Length > 0 && _pinnedFor == _objective;
                bool hold = list.Count == 0 && _sent.Count > 0 && _fromYellow
                    && (MissionProbe.SceneSettling || findLenny || sameSentence || (!objectiveUp && ++_emptyReads <= 8));
                if (hold) list = _sent;
                else if (list.Count == 0) _emptyReads = 0;
                else
                {
                    _emptyReads = 0;
                    if (objectiveUp) _pinnedFor = _objective;
                }
                // Find Lenny is the search inside, not the street door from the ride.
                if (story && StoryBeat.Rank(_objective) == StoryBeat.FindLenny)
                    list = WithoutDoor(list);
                ShareObjective(link);
                if (story && _objective.IndexOf("lenny", StringComparison.OrdinalIgnoreCase) >= 0 && list.Count > 0)
                {
                    var widened = new List<Objective>(list.Count);
                    foreach (var o in list)
                    {
                        var n = o;
                        n.Radius = StoryBeat.SearchRadius;
                        widened.Add(n);
                    }
                    list = widened;
                }
                if (!MissionMarkers.Same(list, _sent) || _fromYellow != _sentYellow)
                {
                    _sent = list;
                    _sentYellow = _fromYellow;
                    _changedMs = now;
                    _lastSendMs = -SendEveryMs;
                    string where = _sent.Count > 0
                        ? " at " + _sent[0].Position.X.ToString("0.#") + " " + _sent[0].Position.Y.ToString("0.#")
                        : "";
                    CoopScript.Log($"our mission markers for the guests: {_sent.Count}" + where +
                                   (_sentYellow ? " (yellow line during the mission" + (viaGps ? ", along her GPS route" : fromScript ? ", from the mission script" : "") + ")" : " (mission pins on her map)"));
                }
            }
            // Again every few seconds for anyone who joined since (and a few times after a change, in case one got lost).
            // As a MissionStep notice, which 0.7.x ignores: it reads the Objectives packet as a running mission's
            // objectives, and would redraw them each time and keep asking us over from camp.
            if ((_sent.Count > 0 || now - _changedMs < RepeatChangeMs) && now - _lastSendMs >= SendEveryMs)
            {
                link.SendNotice(Protocol.Broadcast, NoticeKind.MissionStep, MarkerPayload());
                _lastSendMs = now;
            }
            HoldObjective(link, now);
            // The objective sentence is already known during the post-scene wait.
            // Send the door then, so the guest has the line before that wait ends.
            if (MissionProbe.StoryMission && StoryBeat.Rank(_objective) != StoryBeat.FindLenny && SaloonText(_objective))
            {
                var door = new List<Objective> { new Objective { Position = SaloonDoor, Radius = DefaultRadius } };
                if (!MissionMarkers.Same(door, _sent) || !_sentYellow)
                {
                    _sent = door;
                    _sentYellow = true;
                    _fromYellow = true;
                    _changedMs = now;
                    _lastSendMs = now;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.MissionStep, MarkerPayload());
                    if (!_saloonLogged)
                    {
                        _saloonLogged = true;
                        CoopScript.Log("yellow line: Valentine saloon door");
                    }
                }
            }
            // Her own mission already draws the gold objective. A second card from
            // us on that same tick, the first one after a scene, closed her game.

        }

        // Guest side, every tick.
        public void GuestTick(ServerLink link, bool partyMember, PlayerState? host, long now)
        {
            if (_theirsFrom != 0 && _theirsFrom != link.HostId) { ClearMarks(); _objective = ""; _detail = ""; }
            ShowHerMap();
            _hostBusy = host.HasValue && (host.Value.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0;
            HasFeed = _objective.Length > 0 || _detail.Length > 0 || _theirs.Count > 0;
            bool hostMission = host.HasValue && (host.Value.Flags & StateFlags.InMission) != 0;
            if (_sawHostMission && !hostMission)
            {
                ClearMarks();
                ClearRoute();
                _objective = "";
                _detail = "";
            }
            _sawHostMission = hostMission;
            _hostInMission = hostMission;
            _inMission = PossePlay.InMission(link.State == LinkState.Connected, hostMission, HasFeed);
            string hostName = Plain(link.NameOf(link.HostId));
            _posseChip = _inMission && hostName.Length > 0 && hostName != "?"
                ? "WITH " + (hostName.Length > 12 ? hostName.Substring(0, 12) : hostName).ToUpperInvariant()
                : "";
            // Her mission is the only one on the map. The other story pins come off
            // until she is between missions again.
            if (hostMission && !_lineMode)
            {
                if (_marks.Count > 0) ClearMarks();
                ClearRoute();
            }
            DrawObjective();
            RouteToObjective();
        }

        // An older host's objective packet is the start list, never a route through every mission.
        public void OnObjectives(byte from, List<Objective> list, ServerLink link) =>
            DrawMarkers(from, list, false, link);

        public void OnMarkers(byte from, string text, ServerLink link)
        {
            bool line = MissionMarkers.LineMode(text);
            DrawMarkers(from, MissionMarkers.Parse(MissionMarkers.Body(text), DefaultRadius), line, link);
        }

        void DrawMarkers(byte from, List<Objective> list, bool line, ServerLink link)
        {
            if (from != link.HostId || link.IAmHost || !Sync.Markers) return;
            if (Cutscenes.Playing) return;
            list = list ?? new List<Objective>();
            if (!line && _hostInMission)
            {
                ClearMarks();
                ClearRoute();
                return;
            }
            if (line && list.Count == 0 && (_objective.Length > 0 || _hostInMission))
            {
                if (!_emptyPinsSaid)
                {
                    _emptyPinsSaid = true;
                    CoopScript.Log("no marker from her game yet");
                    CoopScript.Say("Co-op: no marker from her game yet");
                }
                if (_theirs.Count > 0) return;   // one empty read keeps the last pins
            }
            else if (list.Count > 0) _emptyPinsSaid = false;
            if (from == _theirsFrom && line == _lineMode && MissionMarkers.Same(list, _theirs)) return;   // the host repeats its list every few seconds
            ClearMarks();
            _theirs = list;
            _theirsFrom = from;
            _lineMode = line;
            // Between missions: her gold mission circles, numbered, with no line through them.
            // During one: the yellow objective pin, and the line is drawn from it.
            uint style = MISC.GET_HASH_KEY(line ? "BLIP_STYLE_OBJECTIVE" : "BLIP_STYLE_MISSION");
            string who = Plain(link.NameOf(from));
            for (int i = 0; i < _theirs.Count; i++)
            {
                var o = _theirs[i];
                var at = CoopScript.ToGame(o.Position);
                int b = line && o.Radius >= 15f ? MAP.BLIP_ADD_FOR_RADIUS(style, at, o.Radius) : 0;
                if (b == 0) b = MAP.BLIP_ADD_FOR_COORDS(style, at);
                if (b == 0) continue;
                MAP._SET_BLIP_NAME(b, line ? (who.Length == 0 ? "objective" : who + "'s objective") : (i + 1).ToString());
                if (line) MAP.BLIP_ADD_MODIFIER(b, 0x900A4D0A);   // BLIP_MODIFIER_FORCE_GPS
                _marks.Add(b);
            }
            if (!line) ClearRoute();
            CoopScript.Log(line
                ? $"{link.NameOf(from)}'s yellow line: {_theirs.Count}"
                : $"{link.NameOf(from)}'s mission pins: {_theirs.Count}");
        }

        // The sentence on the host's screen ("Ride to the saloon in Valentine"). The guest draws it
        // and follows the pin; the mission still advances on her Arthur.
        public void OnObjective(string text)
        {
            string raw = text ?? "";
            if (string.IsNullOrEmpty(raw.Trim()))
            {
                if (_objective.Length == 0 && _detail.Length == 0) return;
                _objective = "";
                _detail = "";
                _beatShown = "";
                FeedScript = "";
                CoopScript.Log("host's objective cleared");
                return;
            }
            int n = raw.IndexOf('\n');
            string detail = n < 0 ? "" : raw.Substring(n + 1).Trim();
            string sentence = Clean(n < 0 ? raw : raw.Substring(0, n));
            // A debt, or any other small job, is not a Quiet Time step. The Lenny
            // order would keep the saloon line up over "collect the debt".
            string line = MissionCard.SideScript(detail)
                ? sentence
                : StoryBeat.Next(_beatShown, sentence, ref _sawGoLenny);
            _beatShown = line;
            OwnHorse = StoryBeat.Rank(line) == StoryBeat.Mount;
            if (line == _objective && detail == _detail) return;
            _objective = line;
            _detail = detail;
            var script = detail.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            FeedScript = script.Length > 0 ? script[0] : "";
            CoopScript.Log(line.Length == 0 ? "host's objective cleared" : "host's objective: " + line);
        }

        // No game calls. Used while the whole tick is quiet (a scene, or the 20 s
        // after a checkpoint moves). The last pins and the last sentence keep going.
        public void QuietTick(ServerLink link, long now) => HoldShares(link, now);

        // No game calls. The guest keeps her pins and her sentence through the scene.
        void HoldShares(ServerLink link, long now)
        {
            if (_sent.Count > 0 && now - _lastSendMs >= SendEveryMs)
            {
                link.SendNotice(Protocol.Broadcast, NoticeKind.MissionStep, MarkerPayload());
                _lastSendMs = now;
            }
            HoldObjective(link, now);
        }

        void HoldObjective(ServerLink link, long now)
        {
            if (_objectiveSent.Length == 0 || now - _objectiveHoldMs < SendEveryMs) return;
            _objectiveHoldMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Objective, _objectiveSent);
        }

        void ShareObjective(ServerLink link)
        {
            string hud = "";
            try { hud = Clean(RDR2.Native.Function.Call<string>(0x15A4461BEB788096)); }
            catch (Exception e) { CoopScript.Log("mission objective: " + e.Message); hud = ""; }
            bool story = MissionProbe.StoryMission;
            // An empty read while the story mission is still on (the fade after the
            // Dutch scene) was wiping "Ride to the Valentine saloon" off the guest.
            // A smaller job shows whatever the host's screen is showing, including nothing.
            string line = MissionCard.Line(story, hud, Sentence(_objectiveSent));
            string raw = line;
            if (story) line = StoryBeat.Next(_beatShown, line, ref _sawGoLenny);
            if (line != raw && _heldLine != raw)
            {
                _heldLine = raw;
                CoopScript.Log("objective: " + raw + " held; the card stays on " + line);
            }
            if (line == raw) _heldLine = null;
            _beatShown = line;
            OwnHorse = StoryBeat.Rank(line) == StoryBeat.Mount;
            bool lennyStep = raw.IndexOf("lenny", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("lenny", StringComparison.OrdinalIgnoreCase) >= 0;
            string payload = line;
            if (story && !string.IsNullOrEmpty(MissionProbe.RunningName))
            {
                int cp = MissionProbe.Checkpoint;
                string detail = cp >= 0 && cp < 64 ? MissionProbe.RunningName + " " + cp : MissionProbe.RunningName;
                payload = (line.Length > 0 ? line + "\n" : "\n") + detail;
            }
            else if (!story)
            {
                string side = SideScriptNow(Environment.TickCount);
                if (line.Length > 0 && MissionCard.SideScript(side)) payload = line + "\n" + side;
            }
            if (payload == _objectiveSent) return;
            // Find Lenny becoming Go to Lenny was the tick that scanned the saloon
            // and closed the host. The sentence still goes out. The entity calls stay off.
            if (lennyStep && line != _objective) MissionProbe.HoldEntities(90000);
            _objectiveSent = payload;
            _objective = line;
            FeedScript = story ? (MissionProbe.RunningName ?? "") : SideScriptNow(Environment.TickCount) ?? "";
            int cut = payload.IndexOf('\n');
            _detail = cut < 0 ? "" : payload.Substring(cut + 1).Trim();
            link.SendNotice(Protocol.Broadcast, NoticeKind.Objective, payload);
            CoopScript.Log(line.Length == 0 ? "mission objective cleared" : "mission objective: " + line);
        }

        // Street door of the Valentine saloon. The ride objective is this point.
        static readonly Vec3 SaloonDoor = new Vec3(-312.3f, 805.5f, 118.9f);

        static List<Objective> WithoutDoor(List<Objective> list)
        {
            if (list == null || list.Count == 0) return list;
            var kept = new List<Objective>(list.Count);
            foreach (var o in list)
                if (Math.Abs(o.Position.X + 312.3f) > 1f || Math.Abs(o.Position.Y - 805.5f) > 1f) kept.Add(o);
            return kept;
        }

        // The ride to the Valentine saloon is a coord pin. The guest gets that
        // door from the objective sentence, with no blip calls on her side.
        static bool SaloonRide()
        {
            string line = "";
            try { line = Clean(RDR2.Native.Function.Call<string>(0x15A4461BEB788096)); }
            catch (Exception) { line = ""; }
            return SaloonText(line);
        }

        static bool HorseObjective(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            string s = line.ToLowerInvariant();
            return s.Contains("mount") || s.Contains("horse");
        }

        static bool SaloonText(string line)
        {
            if (!string.Equals(MissionProbe.RunningName, "saloon1", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(line)) return false;
            string s = line.ToLowerInvariant();
            return s.Contains("valentine") && s.Contains("saloon");
        }

        static string MissionTitle(string script) => MissionCard.Title(script);

        List<(string name, uint hash)> _sideScripts;
        string _sideNow;
        long _sideMs = -1000;

        // The rcm_ script running here (a debt, a stranger mission), or null.
        // Not the main story list: those already have a card.
        string SideScriptNow(long now)
        {
            if (now - _sideMs < 1000) return _sideNow;
            _sideMs = now;
            _sideNow = null;
            if (MissionProbe.RestartHold || MissionProbe.EntityHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene)
                return null;
            if (_sideScripts == null)
            {
                _sideScripts = new List<(string, uint)>();
                foreach (var n in MissionMap.Scripts())
                    if (MissionCard.SideScript(n)) _sideScripts.Add((n, MISC.GET_HASH_KEY(n)));
            }
            foreach (var s in _sideScripts)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(s.hash) > 0)
                {
                    _sideNow = s.name;
                    break;
                }
            return _sideNow;
        }

        static string Sentence(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return "";
            int n = payload.IndexOf('\n');
            return n < 0 ? payload : payload.Substring(0, n);
        }

        // Online's mission card. Gold is the game's objective gold, the face is the
        // same title face as the pause menu, and the pill says whether this game is
        // actually running her mission.
        static readonly System.Drawing.Color Gold = System.Drawing.Color.FromArgb(240, 229, 184, 75);      // #E5B84B
        static readonly System.Drawing.Color Paper = System.Drawing.Color.FromArgb(235, 242, 242, 242);    // #F2F2F2
        static readonly System.Drawing.Color Inked = System.Drawing.Color.FromArgb(235, 196, 214, 150);
        static readonly System.Drawing.Color Out = System.Drawing.Color.FromArgb(230, 196, 96, 84);

        void DrawObjective()
        {
            // The letterboxed scene still had the mission card on it. The guest's
            // own probe is not in that scene; the cutscene we started is.
            if ((_objective.Length == 0 && _detail.Length == 0) || MissionProbe.InMissionScene || Cutscenes.Playing || _hostBusy)
            { ObjectiveBand(false); return; }
            ObjectiveBand(true);
            string mission = "";
            var bits = _detail.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (bits.Length > 0) mission = bits[0];
            bool mine = _inMission;
            string chip = !mine ? "NOT IN THE MISSION" : (_posseChip.Length > 0 ? _posseChip : "IN THE MISSION");
            string head = MissionTitle(mission);

            GRAPHICS.DRAW_RECT(0.5f, 0.046f, 0.52f, 0.058f, 6, 5, 4, 168, false, false);
            GRAPHICS.DRAW_RECT(0.5f, 0.018f, 0.52f, 0.002f, 229, 184, 75, 210, false, false);
            Ui.Text(head, Ui.Mid(0.5f, head, 0.18f), 0.022f, 0.18f, Gold, Ui.TitleFont);

            string obj = _objective.Length == 0 ? "" : _objective.ToUpperInvariant();
            float scale = obj.Length > 42 ? 0.24f : 0.28f;
            float half = obj.Length * scale * 0.0064f;
            float left = 0.5f - half;
            if (obj.Length > 0)
            {
                GRAPHICS.DRAW_RECT(left - 0.012f, 0.052f, 0.006f, 0.010f, 229, 184, 75, 230, false, false);
                Ui.Text(obj, left, 0.042f, scale, Paper, Ui.TitleFont);
            }
            float chipScale = 0.16f;
            float chipHalf = chip.Length * chipScale * 0.0064f;
            float chipMid = Math.Min(0.90f, 0.5f + half + 0.04f + chipHalf);
            GRAPHICS.DRAW_RECT(chipMid, 0.050f, chipHalf * 2f + 0.018f, 0.018f, mine ? 28 : 48, mine ? 24 : 12, mine ? 10 : 8, 200, false, false);
            Ui.Text(chip, chipMid - chipHalf, 0.044f, chipScale, mine ? Inked : Out, Ui.TitleFont);
        }

        // Her yellow line, every pin that is actually on it. The game clears the line
        // when a cutscene ends, so it is put back every couple of seconds. A dot on
        // someone at camp is not in this list.
        readonly List<Vec3> _drew = new List<Vec3>();
        void RouteToObjective()
        {
            // The mission pins stay as pins. Only her yellow line takes the GPS.
            // Not rebuilt every tick: the game keeps the road until the point moves
            // or a cutscene has just ended and wiped it.
            GuestRoute = _lineMode && _theirs.Count > 0;
            bool cut = MissionProbe.InMissionScene || MissionProbe.SceneSettling || Cutscenes.Playing;
            bool leftCut = (_inCut && !cut) || (Cutscenes.Released && !_guestCut);
            _inCut = cut;
            if (Cutscenes.Released) _guestCut = true;
            else _guestCut = false;
            if (!_lineMode || _theirs.Count == 0) { ClearRoute(); return; }
            if (cut) return;
            bool moved = _drew.Count != _theirs.Count;
            if (!moved)
            {
                for (int i = 0; i < _theirs.Count; i++)
                    if (Vec3.Distance(_drew[i], _theirs[i].Position) > 2f) { moved = true; break; }
            }
            if (!moved && !leftCut && _drew.Count > 0) return;
            ClearRoute();
            MAP.SET_GPS_FLAGS(0, 0f);
            MAP.START_GPS_MULTI_ROUTE(MISC.GET_HASH_KEY("COLOR_YELLOW"), true, true);
            foreach (var o in _theirs)
            {
                float z = Ground(o.Position.X, o.Position.Y, o.Position.Z);
                MAP.ADD_POINT_TO_GPS_MULTI_ROUTE(o.Position.X, o.Position.Y, z, false);
                _drew.Add(new Vec3(o.Position.X, o.Position.Y, o.Position.Z));
            }
            MAP.SET_GPS_MULTI_ROUTE_RENDER(true);
            _route = _theirs[0].Position;
            CoopScript.Log(leftCut
                ? $"GPS route along the host's yellow line ({_theirs.Count}) after the cutscene"
                : $"GPS route along the host's yellow line ({_theirs.Count})");
        }

        static float Ground(float x, float y, float z)
        {
            if (z != 0f) return z;
            float g;
            unsafe
            {
                if (!MISC.GET_GROUND_Z_FOR_3D_COORD(x, y, 1000f, &g, false)) return z;
            }
            return g;
        }

        void ClearRoute()
        {
            _drew.Clear();
            if (_route == null) return;
            if (!MissionProbe.InMissionScene && !MissionProbe.SceneSettling) MAP.CLEAR_GPS_MULTI_ROUTE();
            _route = null;
        }

        // ~COLOR_OBJECTIVE~ and the like come out, the words stay.
        static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length && sb.Length < 160; i++)
            {
                if (text[i] == '~')
                {
                    int j = text.IndexOf('~', i + 1);
                    if (j < 0) break;
                    i = j;
                    continue;
                }
                sb.Append(text[i]);
            }
            return sb.ToString().Trim();
        }

        // Guest, at her step: F5 brings her Arthur here and she does the talk, the arrival, or the pickup.
        public bool OnAssistKey(System.Windows.Forms.Keys key, ServerLink link)
        {
            if (key != Key || Key == System.Windows.Forms.Keys.None) return false;
            if (_theirs.Count == 0 && _objective.Length == 0) return false;
            if (_hostBusy) { Say("Co-op: wait until her scene ends"); return true; }
            if (!NearStep()) { Say("Co-op: get to the mission step first"); return true; }
            long now = Environment.TickCount;
            if (unchecked((int)now - (int)_assistSentMs) < 8000) { Say("Co-op: give her a moment"); return true; }
            _assistSentMs = now;
            var at = CoopScript.ToNet(Game.Player.Character.Position);
            link.SendNotice(link.HostId, NoticeKind.Assist, WaypointNotice.Encode(at));
            Say($"Co-op: bringing {link.NameOf(link.HostId)} to this step");
            CoopScript.Log("mission step: asked the host to do it here");
            return true;
        }

        public void OnAssist(byte from, string text, ServerLink link)
        {
            if (!Sync.MissionSteps || !link.IAmHost || MissionProbe.InMissionScene || _moving || _assistPending || Activities.Busy) return;
            if (!WaypointNotice.TryParse(text, out var at) || !at.HasValue) return;
            _assistAt = at;
            _assistName = link.NameOf(from);
            _assistPending = true;
            _assistGoAt = 0;
            CoopScript.Log($"{_assistName} is at the step: going there");
        }

        bool NearStep()
        {
            if (_theirs.Count == 0) return false;
            var me = Game.Player.Character.Position;
            return _theirs.Any(o => me.DistanceTo(CoopScript.ToGame(o.Position)) <= Math.Max(o.Radius + 25f, 40f));
        }

        void PressStep()
        {
            var me = Game.Player.Character.Position;
            int n = 0;
            foreach (uint control in MissionProbe.PromptControlsNear(me, 12f))
            {
                PAD.SET_CONTROL_VALUE_NEXT_FRAME(0, control, 1f);
                n++;
            }
            if (n > 0 && !_saidPress) { _saidPress = true; CoopScript.Log($"mission step: pressing {n} prompts"); }
        }

        bool _saidPress;

        void SayReady()
        {
            if (_readySaid) return;
            _readySaid = true;
            Say("Co-op: press Y when you're ready. The mission waits until both of you are.");
        }

        public void OnAtObjective(byte from, ServerLink link, long now)
        {
        }

        // A teleport to a partner cancels a join that has not moved yet.
        public void CancelJoin()
        {
            if (_moving) return;
            _assistPending = false;
            _assistGoAt = 0;
        }

        // True when the key was ours.
        public bool OnKey(System.Windows.Forms.Keys key)
        {
            return false;   // the marker join no longer takes a key; F9 and the party's Y/N teleport do
        }

        // Someone joined or came back: the next tick sends the list we already have, mission or not.
        public void Resend() { _lastSendMs = -SendEveryMs; _objectiveSent = ""; }

        // Session over or the mod stopping: our markers go, and a move cut off half way doesn't leave the screen black.
        public void Clear()
        {
            ClearMarks();
            _objective = "";
            _detail = "";
            _objectiveSent = "";
            FeedScript = "";
            HasFeed = false;
            GuestRoute = false;
            CardShown = false;
            CardTop = 0f;
            _objectiveBand = false;
            _completeBand = false;
            _inMission = false;
            _lineMode = false;
            HideHerMap();
            ClearRoute();
            _assistGoAt = 0;
            _assistPending = false;
            _pressFrames = 0;
            if (_moving) { _moving = false; CAM.DO_SCREEN_FADE_IN(0); }
        }

        void ClearMarks()
        {
            foreach (var b in _marks) { int x = b; Blips.Remove(ref x); }
            _marks.Clear();
            _theirs = new List<Objective>();
            _theirsFrom = 0;
            _lineMode = false;
        }

        // "map" or "line", then the coordinates. An empty list still says which it is,
        // so the guest takes the other missions off when hers starts.
        string MarkerPayload() => MissionMarkers.Pack(_sent, _sentYellow);

        // Her map is drawn in her save. While this game is in her session the fog
        // stays off, so the pause map is the same ground she sees. It comes back
        // when the session ends. Not during a scene: a map call then is the one
        // that has closed her.
        void ShowHerMap()
        {
            if (MissionProbe.InMissionScene || MissionProbe.SceneSettling) return;
            MAP.SET_MINIMAP_HIDE_FOW(true);
            _mapShown = true;
        }

        // Called after a session ends as well: a scene can block the first try.
        public void RestoreMap() => HideHerMap();

        void HideHerMap()
        {
            if (!_mapShown) return;
            if (MissionProbe.InMissionScene || MissionProbe.SceneSettling || MissionProbe.HostQuiet) return;
            MAP.SET_MINIMAP_HIDE_FOW(false);
            _mapShown = false;
        }

        // Next to the player who asked, horse and all, behind a fade.
        void GoTo(Vector3 near, string name, string line = null)
        {
            var me = Game.Player.Character;
            int mover = RideDouble.Mover(me);
            var at = near + new Vector3(2f, 2f, 0f);
            _moving = true;
            CAM.DO_SCREEN_FADE_OUT(300);
            for (int i = 0; i < 20 && !CAM.IS_SCREEN_FADED_OUT(); i++) Script.Yield();
            STREAMING.REQUEST_COLLISION_AT_COORD(at);
            ENTITY.SET_ENTITY_COORDS(mover, at, false, false, false, false);
            for (int i = 0; i < 60 && !ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover); i++) Script.Yield();
            CAM.DO_SCREEN_FADE_IN(600);
            _moving = false;
            Say(line ?? $"Co-op: joined {name} at the mission marker");
            CoopScript.Log($"moved to {name} at the mission marker {at}");
        }

        // The subtitles carry partners' names: no game markup (~ < >) in them.
        static void Say(string text) { CoopScript.Say(Plain(text)); }

        static string Plain(string s) => new string((s ?? "").Where(c => c != '~' && c != '<' && c != '>').ToArray());   // names come from strangers
    }
}
