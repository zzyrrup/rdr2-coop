// Story cutscenes on guests' screens (0.9.0-beta.8.4, [Gameplay] Cutscenes; the notice: src/Net/Cutscene.cs). Host:
// while a story cutscene plays (MissionProbe), says once a second which one, how far it has got, and which of our NPCs,
// horses, wagons and props play which part (the names come from the mission map, src/Net/MissionMap.cs, asked of the
// running scene). Guest in the mission party: plays the same anim scene in their own game, with the host's stand-in as
// the host's character and their copies in the other parts (parts nobody is given, the scene makes itself), our own
// character hidden; the copies and stand-in are left to the scene meanwhile (Scripted), and the scene's speed follows
// the host's. If it won't load or start, MissionParty's black screen covers it as before.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Cutscenes
    {
        public static bool On = true;
        /// <summary>Copies and stand-ins a cutscene is playing here: MirrorWorld and Puppet leave them alone.</summary>
        public static readonly HashSet<int> Scripted = new HashSet<int>();
        public static bool Playing => _scene != 0 && _started;
        /// <summary>Our copy of her cutscene has finished. The party must not leave us on the black screen while her last state still says she is in it.</summary>
        static string _doneLabel;
        public static bool Released { get; private set; }
        /// <summary>The anim scene playing on this guest, or 0. People in it are left alone (not hidden, not steered).</summary>
        public static int Scene => _scene;
        /// <summary>Host: everything in the story cutscene playing here (OwnedWorld sends them first).</summary>
        public static readonly HashSet<int> HostParts = new HashSet<int>();

        static readonly string[] PlayerParts = { "ARTHUR", "Arthur", "player_zero", "player", "JOHN", "John", "player_three" };
        const int LoadMs = 8000;

        // Host
        long _lastSentMs, _heldAtMs;
        string _sentLabel, _list;
        bool _listFromSettle;   // HoldNotice sent NormalStart before the real playback list could be read
        CutsceneMsg _held;
        ulong[] _mem;
        uint _listHash;
        int _listSlot = -1;   // where the mission keeps the playing list (the slot after it: queued phases)
        readonly List<string> _castNames = new List<string>();   // the stage engine's cast registry: the names its scenes use
        readonly ulong[] _phaseBuf = new ulong[53];

        // Guest
        CutsceneMsg _last;
        long _lastAtMs;
        static int _scene;
        static bool _started;
        static string _label;
        long _createdMs;
        bool _hidMe;
        string _failedLabel, _playing, _played;
        bool _saidReplay, _sawStart, _wasLate;
        readonly HashSet<string> _requested = new HashSet<string>();
        long _endedMs = -1;
        float _rate = 1f;

        public void HostTick(ServerLink link, OwnedWorld owned, string mission, bool hosting, long now)
        {
            // The minute after a checkpoint burst: do not ask the scene which ped
            // plays which part. That question is what listed A_M_M_VALTOWNFOLK_02
            // and then the process died on a later native in the same stretch.
            if (MissionProbe.ReleaseTick || (MissionProbe.EntityHold && !MissionProbe.InMissionScene))
            {
                QuietEnded(link);
                return;
            }
            int scene = MissionProbe.Scene;
            string label = MissionProbe.InMissionScene ? MissionProbe.SceneLabel : null;
            string missionForParts = mission;
            if (label == null && On && hosting && link.Roster.Count >= 2
                && !MissionProbe.ReleaseTick && !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet)
            {
                if (TrySideScene(out int sideScene, out string sideLabel, out string sideList, out string sideScript))
                {
                    scene = sideScene;
                    label = sideLabel;
                    missionForParts = sideScript;
                    if (!string.IsNullOrEmpty(sideList)) _list = sideList;
                }
            }
            if (!On || !hosting || link.Roster.Count < 2) label = null;
            if (label == null)
            {
                QuietEnded(link);
                return;
            }
            // The frame after the first notice closed the host. Later seconds
            // resend the same notice. They do not ask the scene who is in it.
            if (label == _sentLabel && !_listFromSettle)
            {
                Keep(link, now);
                return;
            }
            _lastSentMs = now;
            if (label != _sentLabel || _listFromSettle)
            {
                string found = PlaybackList(missionForParts, scene, label);
                _listFromSettle = false;
                if (!string.IsNullOrEmpty(found)) _list = found;
                else if (label == _sideLabel && !string.IsNullOrEmpty(_sideList)) _list = _sideList;
                else if (label != _sentLabel) _list = "NormalStart";
            }
            var m = new CutsceneMsg { Label = label, List = _list, Time = ANIMSCENE._GET_ANIM_SCENE_TIME(scene) };
            ReadPhases(scene, label, m);
            unsafe
            {
                var pos = new RDR2.Math.Vector3(); var rot = new RDR2.Math.Vector3();
                ANIMSCENE.GET_ANIM_SCENE_ORIGIN(scene, &pos, &rot, 2);
                m.Origin = CoopScript.ToNet(pos); m.Rotation = CoopScript.ToNet(rot);
            }
            int me = PLAYER.PLAYER_PED_ID();
            var unsent = new List<string>();
            // Only the cast actually in this scene. A whole mission list (saloon1's patrons, bottles
            // and props) asked of a scene that has just started closed the host's game (SAL1_INT).
            foreach (var n in PartNames(missionForParts))
            {
                int h = ANIMSCENE._GET_ANIM_SCENE_PED(scene, n, false);
                if (h <= 0) h = ANIMSCENE._GET_ANIM_SCENE_VEHICLE(scene, n, false);
                if (h <= 0) continue;
                if (h != me) HostParts.Add(h);
                if (h == me) m.Parts.Add(new KeyValuePair<string, ushort>(n, CutsceneMsg.Host));
                else if (owned.IdOf(h) is ushort id && id != 0) m.Parts.Add(new KeyValuePair<string, ushort>(n, id));
                else unsent.Add($"{n} ({ENTITY.GET_ENTITY_MODEL(h):X8}, not shared)");
            }
            if (label != _sentLabel) CoopScript.Log($"cutscene: sending {label} (playback {_list}) to the party ({m.Parts.Count} parts: {string.Join(", ", m.Parts.Select(p => p.Key))}" +
                                                    (unsent.Count > 0 ? "; in it but not shared: " + string.Join(", ", unsent) : "") + ")");
            _sentLabel = label;
            _held = m;
            _heldAtMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Cutscene, m.Write());
        }

        // The settle hold does not ask which ped plays which part. A new label still
        // goes out at time 0, so the guest starts with her instead of 9 s later.
        public void HoldNotice(ServerLink link, long now)
        {
            string label = MissionProbe.InMissionScene ? MissionProbe.SceneLabel : null;
            if (string.IsNullOrEmpty(label))
            {
                if (MissionProbe.HostQuiet)
                    Keep(link, now);
                else
                    QuietEnded(link);
                return;
            }
            if (_sentLabel == label)
            {
                Keep(link, now);
                return;
            }
            var m = new CutsceneMsg { Label = label, List = "NormalStart", Time = 0f };
            _sentLabel = label;
            _list = m.List;
            _listFromSettle = true;
            _held = m;
            _heldAtMs = now;
            _lastSentMs = now;
            CoopScript.Log($"cutscene: sending {label} during the settle, at the start (no part query)");
            link.SendNotice(Protocol.Broadcast, NoticeKind.Cutscene, m.Write());
        }

        // Later frames of the scene send this again with the clock moved on. No game calls:
        // the frame after the first notice was the one that closed the host.
        public void Keep(ServerLink link, long now)
        {
            if (_held == null || _sentLabel == null || now - _lastSentMs < CutsceneMsg.SendEveryMs) return;
            _lastSentMs = now;
            _held.Time += (now - _heldAtMs) / 1000f;
            _heldAtMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Cutscene, _held.Write());
        }

        public void QuietEnded(ServerLink link)
        {
            HostParts.Clear();
            if (_sentLabel != null)
                link.SendNotice(Protocol.Broadcast, NoticeKind.Cutscene, new CutsceneMsg { Label = _sentLabel, End = true }.Write());
            _sentLabel = null;
            _held = null;
            _listFromSettle = false;
        }

        // Player parts, then the scene's own cast. The mission table and other running scripts are
        // only a fallback, and only a few names: props the scene makes itself are not asked for.
        const int AskCap = 32;

        IEnumerable<string> PartNames(string mission)
        {
            var asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in PlayerParts) if (Take(asked, n)) yield return n;
            foreach (var n in _castNames) if (Take(asked, n)) yield return n;
            if (asked.Count >= AskCap) yield break;
            foreach (var n in MissionMap.Slots(mission)?.SelectMany(s => s.Names) ?? Enumerable.Empty<string>())
            {
                if (asked.Count >= AskCap) yield break;
                if (Take(asked, n)) yield return n;
            }
            foreach (var n in RunningPartNames())
            {
                if (asked.Count >= AskCap) yield break;
                if (Take(asked, n)) yield return n;
            }
        }

        static bool Take(HashSet<string> asked, string n)
        {
            if (asked.Count >= AskCap) return false;
            if (!Plain(n, 1, 48)) return false;
            return asked.Add(n);
        }

        // The playback list the mission chose ("NormalStart", "MultiStart"): the stage engine keeps its scene as
        // { label (4 slots), handle, second handle, playback list (8 slots) } in the mission's statics (seen in
        // mudtown3 at slot 9546); found by the handle with the label 4 slots before it. Null when not found (other builds, no script memory).
        string PlaybackList(string mission, int scene, string label)
        {
            _listSlot = -1;
            _castNames.Clear();
            if (mission == null || !ScriptMemory.Check(ScriptMemory.GameDir())) return null;
            uint hash = MISC.GET_HASH_KEY(mission);
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) return null;
            int count = Math.Min(sp > 0 && sp <= size ? sp : size, 32768);
            if (_mem == null || _mem.Length < count) _mem = new ulong[count];
            for (int at = 0; at < count; at += 16384)
                if (ScriptMemory.Read(hash, at, _mem, at, Math.Min(16384, count - at)) <= 0) return null;
            string dict = "cutscene@" + label;
            for (int i = 4; i + 10 < count; i++)
                if ((uint)_mem[i] == (uint)scene && Text(_mem, i - 4, 4) is string d && (d.Equals(label, StringComparison.OrdinalIgnoreCase) || d.Equals(dict, StringComparison.OrdinalIgnoreCase)))
                {
                    string list = Text(_mem, i + 2, 8);
                    CoopScript.Log($"cutscene: {mission} keeps {dict} at slot {i}, playback list '{list}'");
                    _listHash = hash; _listSlot = i + 2;
                    ReadCast(i - 4 - 800 + 13, count);
                    return Plain(list, 1, 32) ? list : null;   // e.g. 2-IfMUD2NotComplete
                }
            CoopScript.Log($"cutscene: {label}'s playback list not found in {mission}'s memory: NormalStart");
            return null;
        }

        int _sideScene;
        string _sideLabel, _sideList, _sideScript;
        long _sideScanMs = -1000;
        List<(string name, uint hash)> _rcm;

        // A collect-debt scene (or any other rcm_ scene) is not in the story
        // globals. The script keeps it as a label, then the scene handle, then
        // the playback list, the same layout a story mission uses.
        bool TrySideScene(out int scene, out string label, out string list, out string script)
        {
            scene = 0;
            label = null;
            list = null;
            script = null;
            long now = Environment.TickCount;
            // Once a side scene is known, do not ask it if it is still running.
            // That question a few seconds later is what closed the host. The
            // script thread ending is the sign it is over.
            if (_sideScene != 0)
            {
                if (unchecked(now - _sideScanMs) >= 1000)
                {
                    _sideScanMs = now;
                    uint sideHash = _sideScript == null ? 0 : MISC.GET_HASH_KEY(_sideScript);
                    if (sideHash == 0 || SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(sideHash) <= 0)
                    {
                        _sideScene = 0;
                        return false;
                    }
                }
                scene = _sideScene;
                label = _sideLabel;
                list = _sideList;
                script = _sideScript;
                return Plain(label, 4, 32);
            }
            if (unchecked(now - _sideScanMs) < 1000 && _sideScene == 0) return false;
            _sideScanMs = now;
            _sideScene = 0;
            script = RunningRcm();
            if (script == null || !ScriptMemory.Check(ScriptMemory.GameDir())) return false;
            uint hash = MISC.GET_HASH_KEY(script);
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) return false;
            int count = Math.Min(sp > 0 && sp <= size ? sp : size, 32768);
            if (_mem == null || _mem.Length < count) _mem = new ulong[count];
            for (int at = 0; at < count; at += 16384)
                if (ScriptMemory.Read(hash, at, _mem, at, Math.Min(16384, count - at)) <= 0) return false;
            int tried = 0;
            for (int i = 4; i + 10 < count && tried < 8; i++)
            {
                string found = Text(_mem, i - 4, 4);
                if (found.StartsWith("cutscene@", StringComparison.OrdinalIgnoreCase))
                    found = found.Substring("cutscene@".Length);
                if (!Plain(found, 4, 32)) continue;
                int handle = (int)(uint)_mem[i];
                if (handle <= 0 || handle > 300000) continue;
                tried++;
                if (!ANIMSCENE.DOES_ANIM_SCENE_EXIST(handle) || !ANIMSCENE.IS_ANIM_SCENE_RUNNING(handle, false)) continue;
                string playback = Text(_mem, i + 2, 8);
                if (!Plain(playback, 1, 32)) playback = "NormalStart";
                _sideScene = handle;
                _sideLabel = found;
                _sideList = playback;
                _sideScript = script;
                scene = handle;
                label = found;
                list = playback;
                CoopScript.Log($"cutscene: {script} is playing {found} ('{playback}')");
                return true;
            }
            return false;
        }

        readonly HashSet<int> _droppedScenes = new HashSet<int>();
        long _guestCopyMs;
        string _guestCopyLabel;

        /// <summary>While her scene is playing here, the position we report is where the guest was standing, not the spot under the map that keeps their own copy from starting.</summary>
        public static bool KeepPlace { get; private set; }
        public static RDR2.Math.Vector3 KeptPlace { get; private set; }
        bool _parked, _saidPark, _saidMiss;

        // Called before the guest's mission thread is killed, so its scene
        // handle is still in the script. The thread dying does not stop that
        // scene, and that scene is the second copy of her audio.
        public void SilenceLive()
        {
            int story = MissionProbe.Scene;
            if (story != 0 && story != _scene) DropScene(story);
            if (_scene == 0) return;
            string label = !string.IsNullOrEmpty(_label) ? _label : (_last != null && !_last.End ? _last.Label : null);
            if (!string.IsNullOrEmpty(label))
            {
                int side = SideHandle(label);
                if (side != 0 && side != _scene) DropScene(side);
                else if (side == 0 && RunningMission() != null && !_saidMiss)
                {
                    _saidMiss = true;
                    CoopScript.Log("cutscene: the guest's script is up and its scene handle was not next to " + label);
                }
            }
            if (_started) Park();
        }

        // Under the start volume for the rest of her scene. The hidden player
        // is not in the scene; the stand-in is. The volume is what launches
        // their own copy on top of hers.
        void Park()
        {
            int me = PLAYER.PLAYER_PED_ID();
            if (me == 0) return;
            if (!_parked)
            {
                KeptPlace = ENTITY.GET_ENTITY_COORDS(me, true, false);
                _parked = true;
                KeepPlace = true;
                if (!_saidPark)
                {
                    _saidPark = true;
                    CoopScript.Log("cutscene: guest left the mission start so their scene cannot play under hers");
                }
            }
            ENTITY.FREEZE_ENTITY_POSITION(me, true);
            var down = KeptPlace;
            down.Z -= 400f;
            ENTITY.SET_ENTITY_COORDS_NO_OFFSET(me, down, false, false, false);
        }

        void Unpark()
        {
            if (!_parked) return;
            int me = PLAYER.PLAYER_PED_ID();
            if (me != 0)
            {
                ENTITY.SET_ENTITY_COORDS_NO_OFFSET(me, KeptPlace, false, false, false);
                ENTITY.FREEZE_ENTITY_POSITION(me, false);
            }
            _parked = false;
            KeepPlace = false;
            _saidPark = false;
            _saidMiss = false;
        }

        // The guest's own mission starts the same scene beside the one we play
        // for the host. Killing the thread leaves that scene's audio running.
        void StopGuestCopy(long now)
        {
            if (_label != _guestCopyLabel)
            {
                _guestCopyLabel = _label;
                _droppedScenes.Clear();
                _guestCopyMs = 0;
            }
            int story = MissionProbe.Scene;
            if (story != 0 && story != _scene) DropScene(story);
            if (string.IsNullOrEmpty(_label) || now - _guestCopyMs < 200) return;
            _guestCopyMs = now;
            int side = SideHandle(_label);
            if (side != 0 && side != _scene) DropScene(side);
        }

        void DropScene(int scene)
        {
            if (scene == 0 || scene == _scene) return;
            try
            {
                if (!ANIMSCENE.DOES_ANIM_SCENE_EXIST(scene) || !_droppedScenes.Add(scene)) return;
                ANIMSCENE.FADE_ANIM_SCENE_AUDIO_OUT(scene, 0f);
                ANIMSCENE.ABORT_ANIM_SCENE(scene, false);
                ANIMSCENE._DELETE_ANIM_SCENE(scene);
                CoopScript.Log("cutscene: stopped the guest's own scene");
            }
            catch (Exception e)
            {
                CoopScript.Log("cutscene: guest scene stop: " + e.Message);
            }
        }

        // The scene handle the guest's own script stored next to this label.
        // Not our playback. One candidate, and only when the name matches.
        int SideHandle(string label)
        {
            string script = RunningMission();
            if (script == null || !ScriptMemory.Check(ScriptMemory.GameDir())) return 0;
            uint hash = MISC.GET_HASH_KEY(script);
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) return 0;
            int count = Math.Min(sp > 0 && sp <= size ? sp : size, 32768);
            if (_mem == null || _mem.Length < count) _mem = new ulong[count];
            for (int at = 0; at < count; at += 16384)
                if (ScriptMemory.Read(hash, at, _mem, at, Math.Min(16384, count - at)) <= 0) return 0;
            for (int i = 4; i + 10 < count; i++)
            {
                string found = Text(_mem, i - 4, 4);
                if (found.StartsWith("cutscene@", StringComparison.OrdinalIgnoreCase))
                    found = found.Substring("cutscene@".Length);
                if (!found.Equals(label, StringComparison.OrdinalIgnoreCase) || !Plain(found, 4, 32)) continue;
                int handle = (int)(uint)_mem[i];
                if (handle <= 0 || handle > 300000 || handle == _scene) continue;
                return handle;
            }
            return 0;
        }

        string RunningMission()
        {
            string side = RunningRcm();
            if (side != null) return side;
            return MissionProbe.RunningName;
        }

        string RunningRcm()
        {
            if (_rcm == null)
            {
                _rcm = new List<(string, uint)>();
                foreach (var n in MissionMap.Scripts())
                    if (MissionCard.SideScript(n)) _rcm.Add((n, MISC.GET_HASH_KEY(n)));
            }
            foreach (var s in _rcm)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(s.hash) > 0) return s.name;
            return null;
        }

        // The stage engine loads queued playback lists (4 names of 9 slots each, 16 slots after the list slot) and
        // writes the one it sets over the list slot; the scene goes on with the list it was made with (sent as List)
        // and the others go out as Next, for a guest whose list ends first. Only names our own scene has.
        void ReadPhases(int scene, string label, CutsceneMsg m)
        {
            if (_listSlot < 0) return;
            if (ScriptMemory.Read(_listHash, _listSlot - 6, _phaseBuf, 0, _phaseBuf.Length) <= 0) { _listSlot = -1; return; }
            string at = Text(_phaseBuf, 0, 4);
            if (!at.Equals(label, StringComparison.OrdinalIgnoreCase) && !at.Equals("cutscene@" + label, StringComparison.OrdinalIgnoreCase)) { _listSlot = -1; return; }
            string list = Text(_phaseBuf, 6, 8);   // the list slot now: the scene still plays the list it was made with (_list)
            if (list != _list && list.Length > 0 && ANIMSCENE._DOES_ANIM_SCENE_PLAY_LIST_EXIST(scene, list)) m.Next.Add(list);
            m.List = _list;
            for (int k = 0; k < 4; k++)
            {
                string n = Text(_phaseBuf, 6 + 16 + 1 + 9 * k, 8);
                if (n.Length > 0 && n != _list && !m.Next.Contains(n) && ANIMSCENE._DOES_ANIM_SCENE_PLAY_LIST_EXIST(scene, n)) m.Next.Add(n);
            }
        }

        // The stage engine's cast registry, 13 slots into its block (the label is at 800): 65 entries of 12 slots,
        // the entity then its scene name (mudtown3: Arthur, Uncle, WAGON03X, MaryBeth, Horse_01^1, p_door33x...).
        void ReadCast(int at, int count)
        {
            _castNames.Clear();
            if (at < 0 || at + 1 + 65 * 12 > count || _mem[at] != 65) return;
            for (int k = 0; k < 65; k++)
            {
                string n = Text(_mem, at + 1 + 12 * k + 1, 4);
                if (Plain(n, 1, 48)) _castNames.Add(n);
            }
            CoopScript.Log($"cutscene: the mission's cast list: {string.Join(", ", _castNames)}");
        }

        static List<(string name, uint hash)> _running;

        // Cutscene part names from every mission script that is running in this game, not only the main story list.
        static IEnumerable<string> RunningPartNames()
        {
            if (_running == null)
            {
                _running = new List<(string, uint)>();
                foreach (var n in MissionMap.Scripts()) _running.Add((n, MISC.GET_HASH_KEY(n)));
            }
            foreach (var s in _running)
            {
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(s.hash) <= 0) continue;
                var slots = MissionMap.Slots(s.name);
                if (slots == null) continue;
                foreach (var slot in slots)
                    foreach (var n in slot.Names)
                        if (!string.IsNullOrEmpty(n)) yield return n;
            }
        }

        // Script text is ASCII. A slot of 0xFF reads as ÿÿÿÿ, which is a letter,
        // and treating that as a scene name is what the host kept asking about.
        static bool Plain(string s, int min, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length < min || s.Length > max) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_' || c == '-' || c == '^') continue;
                if (c >= '0' && c <= '9') continue;
                if (c >= 'A' && c <= 'Z') continue;
                if (c >= 'a' && c <= 'z') continue;
                return false;
            }
            return true;
        }

        static string Text(ulong[] mem, int at, int slots)
        {
            var sb = new System.Text.StringBuilder();
            // A short script-memory read is smaller than the layout. Reading past it threw
            // IndexOutOfRange and skipped the rest of that tick (0.9.0-beta.8.8).
            if (at < 0 || mem == null) return "";
            for (int i = 0; i < slots * 8 && at + i / 8 < mem.Length; i++)
            {
                byte b = (byte)(mem[at + i / 8] >> (8 * (i % 8)));
                if (b == 0) break;
                sb.Append((char)b);
            }
            return sb.ToString();
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId) return;
            var m = CutsceneMsg.Read(text);
            if (m == null) return;
            if (!m.End && Released && m.Label != _doneLabel) Released = false;
            _last = m; _lastAtMs = now;
        }

        /// <summary>Guest side, every tick. member: we're in the host's mission party and close by.</summary>
        public void GuestTick(bool member, MirrorWorld mirror, Func<byte, int> standIn, byte host, long now)
        {
            // A notice older than 4 s used to delete the scene. The host's tick is
            // quiet for 20 s after a checkpoint, so the same label came back with
            // the clock already at 17 s and we built the scene again (SAL1_INT
            // three times, MCS1 and MCS3 twice). An existing scene waits 20 s,
            // and a label we already started is not built again unless she is
            // back at the beginning.
            int freshMs = _scene != 0 ? 20000 : CutsceneMsg.StaleMs;
            bool fresh = On && _last != null && !_last.End && now - _lastAtMs < freshMs;
            bool want = fresh && (member || _scene != 0);
            if ((_scene != 0 || _hidMe) && (!want || _label != _last.Label))
            {
                bool ended = _last != null && _last.End;
                string done = _label;
                Stop(want ? "the host moved on to another cutscene" : "the host's cutscene is over");
                // Her notice said the scene is over. A stale "in a cutscene" flag
                // was leaving the guest on the black screen after she was already out.
                if (ended && !string.IsNullOrEmpty(done))
                {
                    _doneLabel = done;
                    Released = true;
                }
            }
            if (!want || (!member && _scene == 0)) { if (!fresh) _failedLabel = null; return; }
            float begun = _last.Time + (now - _lastAtMs) / 1000f;
            bool atStart = begun <= 3f;
            // Time back at the opening, after she was already past it, is a new start
            // of this label only. A resend, a reconnect, or a late packet past 3s is not.
            // A notice that snaps back to 0 while this scene is already playing is a
            // resend, not a new take. Rebuilding it played the opening under the line
            // the guest had already heard. A real restart comes after this one has stopped.
            bool restart = _scene == 0 && atStart && _wasLate && _played == _last.Label;
            if (restart) { _played = null; _failedLabel = null; _saidReplay = false; }
            _wasLate = !atStart;
            _sawStart = atStart;
            if (_failedLabel == _last.Label && !restart) return;
            // A debt scene is short. Joining one a few seconds in still plays it, then the rate
            // catches the host. Past 12 s is a long story scene we were not there for (SAL1_INT).
            if (_scene == 0 && !MissionCard.Join(_last.Label, begun))
            {
                if (_played != _last.Label)
                {
                    _played = _last.Label;
                    _saidReplay = false;
                }
                if (!_saidReplay)
                {
                    _saidReplay = true;
                    CoopScript.Log($"cutscene: missed {_last.Label} (the host is already {begun:0.0} s in)");
                }
                return;
            }
            if (_scene == 0 && _played == _last.Label) return;
            if (_scene == 0)
            {
                _label = _last.Label;
                _played = _last.Label;
                _saidReplay = false;
                _scene = ANIMSCENE._CREATE_ANIM_SCENE("cutscene@" + _label, 256 | 2048, _last.List, false, true);
                if (_scene == 0 || !ANIMSCENE.DOES_ANIM_SCENE_EXIST(_scene)) { Fail("couldn't make it"); return; }
                if (_last.Origin.X != 0 || _last.Origin.Y != 0 || _last.Origin.Z != 0)   // 0,0,0: the scene's own place
                    ANIMSCENE.SET_ANIM_SCENE_ORIGIN(_scene, CoopScript.ToGame(_last.Origin), CoopScript.ToGame(_last.Rotation), 2);
                var given = BindParts(mirror, standIn, host);
                ANIMSCENE.LOAD_ANIM_SCENE(_scene);
                _createdMs = now; _started = false; _rate = 1f; _playing = _last.List; _requested.Clear(); _endedMs = -1;
                CoopScript.Log($"cutscene: playing the host's {_label} here, parts given: {(given.Count == 0 ? "none" : string.Join(", ", given))} (of {_last.Parts.Count})");
                return;
            }
            if (!ANIMSCENE.DOES_ANIM_SCENE_EXIST(_scene)) { Fail("it went away"); return; }
            float hostTime = _last.Time + (now - _lastAtMs) / 1000f;
            if (!_started)
            {
                if (!ANIMSCENE.IS_ANIM_SCENE_LOADED(_scene, true, false)) { if (now - _createdMs > LoadMs) Fail("it didn't load in time"); return; }
                int me = PLAYER.PLAYER_PED_ID();
                ENTITY.SET_ENTITY_VISIBLE(me, false);   // the host's stand-in plays the host's part; we watch
                ENTITY.SET_ENTITY_COLLISION(me, false, false);
                _hidMe = true;
                BindParts(mirror, standIn, host);   // a part that arrived while the scene loaded
                ANIMSCENE.START_ANIM_SCENE(_scene);
                _started = true;
                CoopScript.Log($"cutscene: {_label} started here {now - _createdMs} ms after the notice, the host at {hostTime:0.0} s");
                StopGuestCopy(now);
                return;
            }
            StopGuestCopy(now);
            BindParts(mirror, standIn, host);   // Strauss and the rest, once their copies exist
            // Load what the host's mission has queued. The list the scene was made with plays to its end (a mission
            // rewrites its list slot as bookkeeping: MUD3_INT is made with its 77 s "2-IfMUD2NotComplete" and the slot
            // says "NormalStart", 5.7 s, from 1 s on); only when ours ends first do we go on to the host's current one.
            foreach (var n in _last.Next.Concat(new[] { _last.List }))
                if (n != _playing && _requested.Add(n)) ANIMSCENE.REQUEST_ANIM_SCENE_PLAY_LIST(_scene, n);
            // The settle notice says NormalStart. Once the real list arrives, take it.
            // A later list is the host's choice (the beating, the threat): take that too.
            // NormalStart after the opening is the slot being rewritten, not a new scene.
            if (_playing != _last.List && !string.IsNullOrEmpty(_last.List)
                && _last.List != "NormalStart"
                && ANIMSCENE._IS_ANIM_SCENE_PLAYBACK_LIST_PHASE_LOADED(_scene, _last.List))
            {
                ANIMSCENE.SET_ANIM_SCENE_PLAY_LIST(_scene, _last.List, true);
                _playing = _last.List;
                _endedMs = -1;
                CoopScript.Log($"cutscene: {_label} onto '{_playing}' (the host's choice)");
            }
            else if (_playing != _last.List && !string.IsNullOrEmpty(_last.List)
                && ANIMSCENE._GET_ANIM_SCENE_TIME(_scene) < 2f
                && ANIMSCENE._IS_ANIM_SCENE_PLAYBACK_LIST_PHASE_LOADED(_scene, _last.List))
            {
                ANIMSCENE.SET_ANIM_SCENE_PLAY_LIST(_scene, _last.List, true);
                _playing = _last.List;
                CoopScript.Log($"cutscene: {_label} onto '{_playing}' (the list from the settle was a placeholder)");
            }
            if (ANIMSCENE.IS_ANIM_SCENE_FINISHED(_scene, false) || ANIMSCENE.HAS_ANIM_SCENE_EXITED(_scene, false))
            {
                string next = _last.Next.Concat(new[] { _last.List }).FirstOrDefault(n => n != _playing && n != "NormalStart" && ANIMSCENE._IS_ANIM_SCENE_PLAYBACK_LIST_PHASE_LOADED(_scene, n));
                if (next != null && _endedMs < 0)
                {
                    ANIMSCENE.SET_ANIM_SCENE_PLAY_LIST(_scene, next, true);
                    CoopScript.Log($"cutscene: {_label} '{_playing}' over here, on to '{next}' (the host at {hostTime:0.0} s)");
                    _playing = next;
                    _endedMs = now;   // once: if it's still over after this, the black screen
                    return;
                }
                if (_endedMs < 0) _endedMs = now;   // the host's next list may still be on its way
                if (now - _endedMs > 3000)
                {
                    float our = ANIMSCENE._GET_ANIM_SCENE_TIME(_scene);
                    // The host is still in the beating or the choice. Don't cut away yet.
                    if (MissionCard.Stay(hostTime, our, now - _lastAtMs < 4000) && now - _endedMs < 20000)
                        return;
                    Release($"it ended at {our:0.0} s ('{_playing}'), the host's is at {hostTime:0.0} s ('{_last.List}')");
                }
                return;
            }
            float rate = CutsceneMsg.Rate(hostTime, ANIMSCENE._GET_ANIM_SCENE_TIME(_scene));
            if (Math.Abs(rate - _rate) > 0.05f) { ANIMSCENE.SET_ANIM_SCENE_RATE(_scene, rate); _rate = rate; }
        }

        // Puts each named part on the copy (or the host's stand-in) and leaves MirrorWorld alone with them.
        // Called again after the scene has started: the first notice often only has Arthur, and the others
        // show up once the mission has put them in the scene.
        static string PartKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            int hat = key.IndexOf('^');
            return hat > 0 ? key.Substring(0, hat) : key;
        }

        static bool HorsePart(string key)
        {
            string n = PartKey(key);
            return n.IndexOf("HORSE", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Bottles, coins and chairs are the scene's own props. They are not a player ped.
        static bool PropPart(string key)
        {
            string n = PartKey(key);
            if (n.Length == 0 || HorsePart(key)) return false;
            if (n.StartsWith("p_", StringComparison.OrdinalIgnoreCase) || n.StartsWith("s_", StringComparison.OrdinalIgnoreCase)) return true;
            if (n.IndexOf("bottle", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("coin", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("chair", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static string PartLabel(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string n = key;
            int hat = n.IndexOf('^');
            if (hat > 0) n = n.Substring(0, hat);
            if (n.Equals("ARTHUR", StringComparison.OrdinalIgnoreCase) || n.Equals("player_zero", StringComparison.OrdinalIgnoreCase) || n.Equals("player", StringComparison.OrdinalIgnoreCase)) return "Arthur";
            if (n.Equals("JOHN", StringComparison.OrdinalIgnoreCase) || n.Equals("player_three", StringComparison.OrdinalIgnoreCase)) return "John";
            if (n.Equals("LENNY", StringComparison.OrdinalIgnoreCase) || n.Equals("CS_Lenny", StringComparison.OrdinalIgnoreCase)) return "Lenny";
            return "";
        }

        List<string> BindParts(MirrorWorld mirror, Func<byte, int> standIn, byte host)
        {
            var given = new List<string>();
            if (_last == null || _scene == 0) return given;
            bool hostBound = false;
            foreach (var p in _last.Parts)
            {
                if (PropPart(p.Key)) continue;
                if (HorsePart(p.Key) && p.Value == CutsceneMsg.Host) continue;
                int h = p.Value == CutsceneMsg.Host ? standIn(host) : mirror.HandleOf(p.Value);
                bool wagon = false;
                if (h == 0) { h = mirror.VehicleHandle(p.Value); wagon = h != 0; }
                if (h == 0 || Scripted.Contains(h)) continue;
                ANIMSCENE.SET_ANIM_SCENE_ENTITY(_scene, p.Key, h, 0);
                if (!wagon)
                {
                    string who = PartLabel(p.Key);
                    PED._SET_PED_PROMPT_NAME(h, who.Length > 0 ? who : " ");
                }
                Scripted.Add(h);
                given.Add(p.Key);
                if (p.Value == CutsceneMsg.Host) hostBound = true;
            }
            // Downes often sends no player part while the scene is settling. The
            // stand-in is Arthur, so the guest sees the beating and the choice.
            if (!hostBound && ANIMSCENE._DOES_ENTITY_WITH_ID_EXIST_IN_ANIM_SCENE(_scene, "ARTHUR"))
            {
                int h = standIn(host);
                if (h != 0 && !Scripted.Contains(h))
                {
                    ANIMSCENE.SET_ANIM_SCENE_ENTITY(_scene, "ARTHUR", h, 0);
                    PED._SET_PED_PROMPT_NAME(h, "Arthur");
                    Scripted.Add(h);
                    given.Add("ARTHUR");
                }
            }
            if (given.Count > 0 && _started)
                CoopScript.Log($"cutscene: {_label} more parts in the scene: {string.Join(", ", given)}");
            return given;
        }

        // The scene played and reached its end here. Her game may still be in it for a moment
        // (quiet mode keeps her last "in a cutscene" state). That state was leaving him on the
        // black screen after SAL1_INT. He goes back to the world instead.
        void Release(string why)
        {
            string label = _label;
            CoopScript.Log($"cutscene: {label} finished here ({why}): back in the world");
            Stop(null);
            _failedLabel = label;
            _doneLabel = label;
            Released = true;
        }

        void Fail(string why)
        {
            CoopScript.Log($"cutscene: the host's {_label} can't play here ({why}): black screen instead");
            string label = _label;
            Stop(null);
            _failedLabel = label;
        }

        public void Stop(string why)
        {
            Unpark();
            if (why != null && _scene != 0) CoopScript.Log($"cutscene: {_label} stopped here ({why})");
            if (_scene != 0 && ANIMSCENE.DOES_ANIM_SCENE_EXIST(_scene)) { ANIMSCENE.ABORT_ANIM_SCENE(_scene, false); ANIMSCENE._DELETE_ANIM_SCENE(_scene); }
            _scene = 0; _started = false; _label = null;
            Scripted.Clear();
            if (_hidMe)
            {
                int me = PLAYER.PLAYER_PED_ID();
                ENTITY.SET_ENTITY_VISIBLE(me, true);
                ENTITY.SET_ENTITY_COLLISION(me, true, true);
                _hidMe = false;
            }
        }
    }
}
