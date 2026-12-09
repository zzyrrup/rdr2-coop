using System;
// Which story mission is running in this game, read from outside: each
// mission is its own game script, so a running thread of one of these names
// means that mission is on. Also checks once that global 35 holds the player's
// ped, as the public decompiled scripts for 1491.50 say, which tells us the
// globals in those scripts line up with the installed game.
using System.Collections.Generic;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionProbe
    {
        internal static readonly string[] Names =
        {
            "winter1", "winter2", "winter4", "mudtown1", "mudtown2", "mudtown3", "mudtown3b", "mudtown4", "mudtown5",
            "mary1", "mary3", "saloon1", "utopia1", "utopia2", "sean1", "bounty1", "reverend1", "hunting1",
            // A Fisher of Men. Jack's ride starts fishing_core, and that script is also the
            // free-roam fishing activity. Named here, the mission stays one shared story
            // instead of each game keeping its own world for the whole trip.
            "feud1",
            "grays1", "grays2", "grays3", "braithwaites1", "braithwaites2", "braithwaites3", "trelawny1",
            "mob1", "mob2", "mob3", "mob4", "mob5", "odriscolls1", "odriscolls3", "odriscolls4", "odriscolls5",
            "industry1", "industry3", "saint_denis1", "susan1", "guama1", "guama2", "guama3", "fussar1", "fussar2",
            "smuggler2", "gang1", "gang2", "gang3", "cornwall1", "train_robbery1", "train_robbery2", "train_robbery3",
            "train_robbery4", "native1", "native2", "native3", "native_son1", "native_son2", "native_son3",
            "finale1", "finale2", "finale3", "marston1", "marston2", "marston4", "marston5_1", "marston5_2", "marston5_3",
            "laramie1", "marston6", "marston7", "marston8", "beechers2_2", "abigail2_1", "sadie2", "sadie3", "sadie4",
            "sadie5", "dreamanim",
        };

        readonly List<(string name, uint hash)> _missions = new List<(string, uint)>();
        long _lastCheckMs = -1000;
        bool _checkedGlobal;

        public string Running { get; private set; }   // null when no story mission runs
        public static string RunningName { get; private set; }

        // Global indices from the 1491.50 scripts (Global_N.f_k = N + k;
        // Global_N[i /*size*/].f_k = N + 1 + size * i + k). Only used once the
        // self-check says they fit this game.
        const int StoryMissionTable = 1835011, StoryMissionSize = 74;   // [79]: .f_3 script name
        const int StageInfo = 1572864;          // .f_8 mission record, .f_9 checkpoint, .f_10 next stage
        const int SceneHandle = 43800, SceneLabelGlobal = 43802;   // the anim scene story cutscenes play in

        public static bool GlobalsOk { get; private set; }
        public static bool InMissionScene { get; private set; }   // a story cutscene (anim scene) is playing
        // Set once the host has sent the scene. Later frames read the scene handle only:
        // another native in that tick is what closes her (SAL1_INT, 0xc0000005 in NativeCall).
        public static bool HostQuiet { get; private set; }
        static int _quietReleaseAt, _settleUntil;
        // A few seconds after a story scene: handles in the mission script are still
        // being torn down. Asking the game about them is the access violation.
        public static bool SceneSettling => _settleUntil != 0 && unchecked(Environment.TickCount - _settleUntil) < 0;
        // Giving a stand-in a weapon in the seconds after a story scene closed the host
        // (MUD3B_INT, the knife in Cruzzy's hand, 8:35 PM). The give waits this out.
        public static bool WeaponQuiet => _weaponQuietUntil != 0 && unchecked(Environment.TickCount - _weaponQuietUntil) < 0;
        static int _weaponQuietUntil;
        static void HoldWeapons()
        {
            int until = Environment.TickCount + 20000;
            if (_weaponQuietUntil == 0 || unchecked(until - _weaponQuietUntil) > 0) _weaponQuietUntil = until;
        }
        // The frame a story script starts or stops. A checkpoint retry is that frame,
        // and the rest of the tick on it closed both games.
        public static bool RestartHold => _restartUntil != 0 && unchecked(Environment.TickCount - _restartUntil) < 0;
        public static bool ScriptStarted { get; private set; }
        static int _restartUntil;
        static bool _scriptGone;
        public static void HoldRestart()
        {
            int until = Environment.TickCount + 8000;
            if (_restartUntil == 0 || unchecked(until - _restartUntil) > 0) _restartUntil = until;
        }

        // A checkpoint number moving while the script keeps running (the saloon
        // door, an objective reached) leaves script handles unsafe. The 4 s hold
        // ended and the next prompts line was the last thing she wrote before
        // the crash (15:38:55). After MCS4 the same thing ran in a burst
        // (8→9→10→23→24→25, one step each time the 20 s ended) and the first
        // full tick after the last hold was the prompts line, an 80 s gap, and
        // the process. Twenty seconds with no new natives. Entity questions
        // stay off for two minutes. Ride 2 died on the tick that minute ended,
        // as Find Lenny became Go to Lenny.
        public static void HoldBrief()
        {
            int until = Environment.TickCount + 20000;
            if (_restartUntil == 0 || unchecked(until - _restartUntil) > 0) _restartUntil = until;
            HoldEntities(120000);
        }

        // Label and Deaths must not ask about script-slot handles while this is set.
        public static bool EntityHold => _entityUntil != 0 && unchecked(Environment.TickCount - _entityUntil) < 0;
        static int _entityUntil;
        public static void HoldEntities(int ms)
        {
            int until = Environment.TickCount + ms;
            if (_entityUntil == 0 || unchecked(until - _entityUntil) > 0) _entityUntil = until;
        }
        public static void BeginQuiet()
        {
            if (!InMissionScene) return;
            if (!HostQuiet) _quietReleaseAt = 0;
            HostQuiet = true;
        }
        public static int Checkpoint { get; private set; } = -1;  // the stage engine's checkpoint, -1 when it has none
        // Set when the checkpoint number moves while the script keeps running. CoopScript
        // pauses recorder entity questions, then clears it.
        public static bool CheckpointMoved;
        public static int Scene { get; private set; }             // ... its anim scene
        public static string SceneLabel { get; private set; }     // ... and label (cutscene@<label>)
        // Testing ([Testing] CutsceneAsStory, Mod/CutsceneTest.cs): a scene the test plays counts as a story cutscene of TestMission.
        internal static int TestScene;
        internal static string TestLabel, TestMission;
        public static bool StoryMission => _storyMission;
        // The first full tick after a hold: still no scan, no prompt walk, no part query.
        public static bool ReleaseTick { get; private set; }
        // New work (posse jobs, loot, support, a scripted conversation) stays off these ticks.
        public static bool QuietNatives => EntityHold || RestartHold || HostQuiet || InMissionScene || ReleaseTick || SceneSettling;
        static bool QuietForObjective() => RestartHold || HostQuiet || SceneSettling || ReleaseTick || EntityHold || InMissionScene;

        // The sentence on the mission card. Empty while a stranger's script is only
        // keeping him in the world. The same read MissionAssist uses for the shared line.
        static bool ObjectiveShown()
        {
            try
            {
                string text = RDR2.Native.Function.Call<string>(0x15A4461BEB788096);
                if (string.IsNullOrEmpty(text)) return false;
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '~')
                    {
                        int j = text.IndexOf('~', i + 1);
                        if (j < 0) return false;
                        i = j;
                        continue;
                    }
                    if (!char.IsWhiteSpace(text[i])) return true;
                }
                return false;
            }
            catch (Exception) { return false; }
        }
        static bool _wasHold;
        static bool _storyMission;
        string _liveCompanion;   // a companion strand that has actually started (an objective or a cutscene)
        string _ambient;         // the strand whose thread is up while nobody is in it, logged once
        int _lastCheckpoint = -2;
        string _lastScene;
        const int PromptTable = 1945188, PromptSize = 18;   // [n]: .f_3 prompt, .f_4 control, .f_6 point, .f_9 radius, .f_11 ped
        long _lastPromptScan;
        string _lastPrompts = "";

        public MissionProbe()
        {
            // Main story scripts, then every companion, stranger, bounty and collectible
            // strand the mission map knows. A Fisher of Men is rcm_abigail11, not a name in
            // the main table, and the same is true of the rest of a playthrough outside
            // that table. Checked after the main names, so a chapter mission wins when both
            // are running. Camp ambushes and random beats stay free roam.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in Names) Add(seen, n);
            foreach (var n in MissionMap.Scripts())
                if (MissionMap.CompanionScript(n)) Add(seen, n);
        }

        void Add(HashSet<string> seen, string name)
        {
            if (string.IsNullOrEmpty(name) || !seen.Add(name)) return;
            _missions.Add((name, MISC.GET_HASH_KEY(name)));
        }

        // True for a main-story script or a companion strand. Used so those people are
        // read before a camp ambush fills the mission map's few slots.
        public static bool IsStoryScript(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (MissionMap.CompanionScript(name)) return true;
            for (int i = 0; i < Names.Length; i++)
                if (name.Equals(Names[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Returns true when the running mission changed.
        public bool Tick(long now)
        {
            bool holdNow = HostQuiet || RestartHold || EntityHold || InMissionScene;
            ReleaseTick = _wasHold && !holdNow;
            _wasHold = holdNow;
            ScriptStarted = false;
            if (HostQuiet)
            {
                // No anim natives here. A checkpoint change during SAL1_INT was treated as
                // the scene ending, and the full tick about 11 seconds in closed her.
                // Only a cleared scene handle or a cleared label ends it. A different
                // label is the next scene: stay quiet, and say so without asking the scene
                // which ped is in it. Two seconds later the yellow line is read again.
                int scene = TestScene != 0 ? TestScene : GlobalsOk ? GInt(SceneHandle) : 0;
                string label = scene == 0 ? null : GlobalText(SceneLabelGlobal, 24);
                bool over = scene == 0 || (label != null && label.Length == 0);
                if (!over)
                {
                    _quietReleaseAt = 0;
                    if (scene != 0) Scene = scene;
                    NoteNewScene(scene, label);
                    return false;
                }
                if (_quietReleaseAt == 0) _quietReleaseAt = Environment.TickCount;
                if (unchecked(Environment.TickCount - _quietReleaseAt) < 2000) return false;
                HostQuiet = false;
                InMissionScene = false;
                Scene = 0;
                SceneLabel = null;
                _settleUntil = Environment.TickCount + 5000;
                HoldWeapons();
                if (_lastScene != null) CoopScript.Log($"story cutscene over: {_lastScene}");
                _lastScene = null;
                CoopScript.StartTrace();
                return false;
            }
            if (!_checkedGlobal)
            {
                _checkedGlobal = true;
                int g = GInt(35), me = PLAYER.PLAYER_PED_ID();
                string mud = GlobalText(StoryMissionTable + 1 + StoryMissionSize * 4 + 3, 32);
                GlobalsOk = g == me && mud == "mudtown1";
                CoopScript.Log($"script globals: global 35 = {g}, player ped = {me}, mission table [4] = '{mud}' -> " +
                               (GlobalsOk ? "decompiled 1491.50 globals match this game" : "globals DON'T match (different build?): global reads off"));
#if !NET48
                unsafe
                {
                    // Logged once: does this game leave leftovers in the upper half of a yes/no answer (read from the lower
                    // half since 1 Nov; before, every check said yes in those games)? IS_PED_SWIMMING is false here.
                    ulong* r = RDR2DN.NativeFunc.Invoke(0x9DE327631295B4C2, (ulong)me);
                    if (r != null)
                    {
                        bool readsFalse = *(int*)r == 0;
                        YesNoTrusted = readsFalse;
                        CoopScript.Log($"native answers: IS_PED_SWIMMING raw {*r:X16}: upper half " + ((*r >> 32) != 0 ? "NOT clear (leftovers: yes/no answers are read from the lower half)" : "clear")
                            + (readsFalse ? "; a false answer still reads false" : "; a false answer did not read false: new yes/no globals stay unused"));
                    }
                }
#endif
            }
            if (RestartHold)
            {
                if (now - _lastCheckMs >= 1000) { _lastCheckMs = now; NoteRunning(); }
                // The scene can start during these 20 s. Asking it nothing: the label
                // global is enough. Waiting until the hold ended is why MCS4 began
                // on the guest with the host already 9 s in.
                int scene = TestScene != 0 ? TestScene : GlobalsOk ? GInt(SceneHandle) : 0;
                string label = scene == 0 ? null : TestScene != 0 ? TestLabel : GlobalText(SceneLabelGlobal, 24);
                NoteNewScene(scene, label);
                return false;
            }
            if (GlobalsOk) ReadStage();
            if (RestartHold || EntityHold) return false;
            if (GlobalsOk && _storyMission && !InMissionScene && !SceneSettling && !ReleaseTick && now - _lastPromptScan > 2000) { _lastPromptScan = now; ReadPrompts(); }
            if (now - _lastCheckMs < 1000) return false;
            _lastCheckMs = now;
            return NoteRunning();
        }

        // A label that was not the last scene. Same label again is not a new scene:
        // the global still names the one that just ended, and announcing it at
        // time 0 made the guest build it a second time.
        void NoteNewScene(int scene, string label)
        {
            if (scene == 0 || string.IsNullOrEmpty(label) || label == _lastScene) return;
            Scene = scene;
            InMissionScene = true;
            SceneLabel = label;
            CoopScript.Log($"story cutscene playing: {label}");
            CoopScript.StartTrace();
            _lastScene = label;
        }

        bool NoteRunning()
        {
            string running = null;
            foreach (var m in _missions)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(m.hash) > 0) { running = m.name; break; }
            // rcm_herbalist_camp stays running so William can stand at his camp. That thread
            // is not a mission, and treating it as one put the gold card up in free roam,
            // spawned a second of every person, and rebuilt the rider's clothes into a T-pose.
            if (running != null && MissionMap.CompanionScript(running))
            {
                bool already = string.Equals(_liveCompanion, running, StringComparison.OrdinalIgnoreCase);
                bool scene = InMissionScene;
                bool objective = (already || scene || QuietForObjective()) ? false : ObjectiveShown();
                if (!MissionMap.CountsAsPlaying(running, scene, already, objective))
                {
                    if (_ambient != running)
                    {
                        _ambient = running;
                        CoopScript.Log($"story script {running} is up with no mission on the screen: free roam");
                    }
                    running = null;
                }
                else _liveCompanion = running;
            }
            if (_liveCompanion != null && !string.Equals(running, _liveCompanion, StringComparison.OrdinalIgnoreCase))
                _liveCompanion = null;
            if (running != null) _ambient = null;
            _storyMission = running != null;
            if (running == Running) return false;
            bool stopped = running == null && Running != null;
            bool cameBack = running != null && Running == null && _scriptGone;
            CoopScript.Log(running != null ? $"story mission running: {running}" : $"story mission ended: {Running}");
            // The first start of a mission is the ride. A stop is the fail screen,
            // and the next start is the checkpoint retry: that frame closed both games.
            // A brand-new script's peds are the same hazard as the ones a cutscene just released:
            // the sight check one second after the herbalist camp started closed the host (9:28 PM).
            if (running != null) HoldWeapons();
            if (stopped || cameBack) HoldRestart();
            if (stopped) _scriptGone = true;
            else if (running != null) _scriptGone = false;
            ScriptStarted = running != null;
            Running = RunningName = running;
            return true;
        }

        // Story cutscenes are anim scenes (not the game's "cutscene" system, so
        // ScriptHookRDR2DotNet's cutscene check misses them); the stage engine keeps its checkpoint in
        // globals. Read-only.
        void ReadStage()
        {
            int scene = TestScene != 0 ? TestScene : GInt(SceneHandle);
            InMissionScene = scene != 0 && ANIMSCENE.DOES_ANIM_SCENE_EXIST(scene) && ANIMSCENE.IS_ANIM_SCENE_RUNNING(scene, false);
            Scene = scene;
            string label = !InMissionScene ? null : TestScene != 0 ? TestLabel : GlobalText(SceneLabelGlobal, 24);
            SceneLabel = label;
            if (label != _lastScene)
            {
                if (label == null && _lastScene != null) HoldWeapons();
                CoopScript.Log(label != null ? $"story cutscene playing: {label}" : $"story cutscene over: {_lastScene}");
                CoopScript.StartTrace();   // missions start and end around cutscenes: trace those moments too
                _lastScene = label;
            }
            int checkpoint = GInt(StageInfo + 9);
            if (checkpoint >= -1 && checkpoint < 64) Checkpoint = checkpoint;
            if (checkpoint != _lastCheckpoint && checkpoint >= -1 && checkpoint < 64)
            {
                bool advance = _lastCheckpoint >= -1 && _storyMission;
                CoopScript.Log($"mission stage: record {GInt(StageInfo + 8)}, checkpoint {checkpoint}, next {GInt(StageInfo + 10)}");
                _lastCheckpoint = checkpoint;
                if (advance)
                {
                    HoldBrief();
                    CheckpointMoved = true;
                    CoopScript.Log("mission stage: holding the tick while the checkpoint settles");
                }
            }
        }

        // Controls of the mission prompts near a point: a guest doing her step presses these as her.
        public static List<uint> PromptControlsNear(RDR2.Math.Vector3 at, float radius)
        {
            var list = new List<uint>();
            if (!GlobalsOk) return list;
            int count = Math.Min(Math.Max(GInt(PromptTable), 0), 64);
            for (int n = 0; n < count && list.Count < 3; n++)
            {
                int b = PromptTable + 1 + PromptSize * n;
                int prompt = GInt(b + 3);
                if (prompt == 0 || !HUD._UI_PROMPT_IS_VALID(prompt) || !HUD._UI_PROMPT_IS_ACTIVE(prompt)) continue;
                uint control = (uint)GInt(b + 4);
                if (control == 0 || list.Contains(control)) continue;
                var p = GVec(b + 6);
                float reach = Math.Max(radius, GFloat(b + 9) + 3f);
                if (at.DistanceTo(p) > reach) continue;
                list.Add(control);
            }
            return list;
        }

        // Log-only for now: the mission's interaction prompts (talk, loot...)
        // as the shared prompt table holds them, to work out how a guest standing
        // at one could press it.
        void ReadPrompts()
        {
            int count = Math.Min(GInt(PromptTable), 64);
            var parts = new List<string>();
            for (int n = 0; n < count; n++)
            {
                int b = PromptTable + 1 + PromptSize * n;
                int prompt = GInt(b + 3);
                if (prompt == 0 || !HUD._UI_PROMPT_IS_VALID(prompt)) continue;
                var at = GVec(b + 6);
                parts.Add($"#{n} prompt {prompt} active {HUD._UI_PROMPT_IS_ACTIVE(prompt)} control {(uint)GInt(b + 4):X8} " +
                          $"at {at} r {GFloat(b + 9):0.0} ped {GInt(b + 11)}");
            }
            string line = string.Join("; ", parts);
            if (line == _lastPrompts) return;
            _lastPrompts = line;
            CoopScript.Log($"mission prompts ({parts.Count} of {count} slots): {line}");
        }

        // Globals read through their raw address: ScriptHookRDR2DotNet builds made after
        // its 2.2.0 release (still calling themselves 2.2.0) dropped Global.GetInt/GetFloat/GetVector3.
        /// <summary>A known-false yes/no still read false. Until then a new yes/no global is not used.</summary>
        public static bool YesNoTrusted { get; private set; }

        /// <summary>A yes/no script global. False until <see cref="YesNoTrusted"/>, so a stuck "yes" is not a new answer.</summary>
        public static bool YesNo(int global) => YesNoTrusted && GInt(global) != 0;

        internal static unsafe int GInt(int global) { var p = (int*)Game.GetGlobalPtr(global).MemoryAddress; return p == null ? 0 : *p; }
        internal static unsafe float GFloat(int global) { var p = (float*)Game.GetGlobalPtr(global).MemoryAddress; return p == null ? 0f : *p; }
        static unsafe RDR2.Math.Vector3 GVec(int global)
        {
            var p = (float*)Game.GetGlobalPtr(global).MemoryAddress;   // x, y, z each in its own 8-byte slot
            return p == null ? default(RDR2.Math.Vector3) : new RDR2.Math.Vector3(p[0], p[2], p[4]);
        }

        // Text stored inline in globals (8-byte slots), as the scripts keep labels.
        internal static unsafe string GlobalText(int global, int maxBytes)
        {
            byte* p = (byte*)Game.GetGlobalPtr(global).MemoryAddress;
            if (p == null) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < maxBytes && p[i] != 0; i++) sb.Append((char)p[i]);
            return sb.ToString();
        }
    }
}
