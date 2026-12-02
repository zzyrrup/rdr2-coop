// Guests' own story missions are blocked (the author, 25 Oct: "guests own mission activations
// are just straight up blocked"). Only the host's story is the shared one, and a guest placed
// next to the host at a mission marker would otherwise start their own copy of the same
// mission on top of it (two sets of NPCs, bug #4). While we're a guest, the start point of
// every entry in the story scripts' mission table is moved far below the map, so the game's
// mission launcher never finds the player at one; the real points come back when we host
// again, leave the server, or the mod is reloaded. [Gameplay] OwnMissionsAsGuest=Yes keeps
// a guest's own missions. The table is the one MissionMarkers reads (checked against this
// game build by MissionProbe); nothing else in it is touched.
using System.Collections.Generic;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionBlock
    {
        const float Away = -9000f;      // z well under the map
        const int RescanMs = 2000;      // the scripts rewrite an entry when a mission becomes available

        readonly Dictionary<int, (float x, float y, float z)> _saved = new Dictionary<int, (float, float, float)>();
        readonly HashSet<uint> _own = new HashSet<uint>();
        bool _on, _warned, _ownReady;
        long _lastScan, _lastStop;
        string _stopped;
        /// <summary>This tick ended the guest's own mission thread. The rest of the tick stays quiet.</summary>
        public bool Killed { get; private set; }

        public bool On => _on;

        // Every tick: block while we're a guest, restore as soon as we're not.
        public void Tick(bool guest, long now)
        {
            if (!MissionProbe.GlobalsOk)
            {
                if (guest && !_warned) { _warned = true; CoopScript.Log("own missions NOT blocked as a guest: the script globals don't match this game build, so a mission started next to the host runs twice"); }
                return;
            }
            Killed = false;
            if (guest)
            {
                if (!_on || now - _lastScan > RescanMs) { _lastScan = now; Block(); }
                // A conversation volume still launches the script when the marker point
                // has been moved. That second copy is the doubled cutscene, the guest's
                // own objective, and the fail menu. The host's mission is the one that plays.
                StopOwn(now);
            }
            else if (_on) Restore();
        }

        // Story scripts and stranger jobs (rcm_). Not shops, not the main thread.
        void EnsureOwn()
        {
            if (_ownReady) return;
            _ownReady = true;
            foreach (var n in MissionProbe.Names)
                if (!string.IsNullOrEmpty(n)) _own.Add(MISC.GET_HASH_KEY(n));
            foreach (var n in MissionMap.Scripts())
            {
                if (string.IsNullOrEmpty(n)) continue;
                if (n.StartsWith("rcm_", System.StringComparison.OrdinalIgnoreCase) || _own.Contains(MISC.GET_HASH_KEY(n)))
                    _own.Add(MISC.GET_HASH_KEY(n));
            }
        }

        void StopOwn(long now)
        {
            if (MissionProbe.RestartHold || MissionProbe.EntityHold || MissionProbe.HostQuiet || MissionProbe.ScriptStarted) return;
            // While her scene is up, the guest's copy has to die the same frame it
            // starts. A half-second gap is long enough for that copy to begin the audio.
            bool hostScene = Cutscenes.Scene != 0;
            if (!hostScene && now - _lastStop < 500) return;
            _lastStop = now;
            // The load into story still owns these threads. Ending one while the
            // screen is down never finishes that load. Once the world is up, a
            // story script beside the host's is the second copy, including while
            // the host's cutscene has the guest frozen.
            var me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            if (CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_IN() || CAM.IS_SCREEN_FADING_OUT()) return;
            if (STREAMING.IS_LOAD_SCENE_ACTIVE()) return;
            EnsureOwn();
            if (_own.Count == 0) return;
            int killed = 0;
            uint which = 0;
            try
            {
                SCRIPTS.SCRIPT_THREAD_ITERATOR_RESET();
                for (int id; (id = SCRIPTS.SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID()) != 0 && killed < 8;)
                {
                    uint h = SCRIPTS._GET_HASH_OF_THREAD(id);
                    if (h == 0 || !_own.Contains(h)) continue;
                    SCRIPTS.TERMINATE_THREAD(id);
                    killed++;
                    which = h;
                }
            }
            catch (System.Exception e)
            {
                CoopScript.Log("own mission stop: " + e.Message);
                return;
            }
            if (killed == 0)
            {
                if (!hostScene) _stopped = null;
                return;
            }
            // The thread dying does not stop a scene it already started. That
            // leftover scene is the second copy of the cutscene audio.
            int ped = PLAYER.PLAYER_PED_ID();
            if (ped != 0)
            {
                AUDIO.STOP_CURRENT_PLAYING_SPEECH(ped, 0);
                AUDIO.STOP_CURRENT_PLAYING_AMBIENT_SPEECH(ped, 0);
            }
            // Her own scene is still playing on this tick. Skipping the tick
            // would freeze that playback. The start-volume kill still skips
            // the rest of the frame.
            if (!hostScene) Killed = true;
            string tag = which.ToString("X8");
            if (_stopped == tag) return;
            _stopped = tag;
            CoopScript.Log($"own mission stopped on the guest ({killed}): the host's mission is the one that plays");
        }

        unsafe void Block()
        {
            int count = System.Math.Max(0, System.Math.Min(MissionProbe.GInt(MissionMarkers.Table), 128));
            int moved = 0;
            for (int i = 0; i < count; i++)
            {
                int b = MissionMarkers.Table + 1 + MissionMarkers.EntrySize * i + MissionMarkers.StartField;
                float z = MissionProbe.GFloat(b + 2);
                if (z == Away) continue;   // already ours
                _saved[i] = (MissionProbe.GFloat(b), MissionProbe.GFloat(b + 1), z);   // the game's current point (it may have been rewritten)
                Set(b, 0f); Set(b + 1, 0f); Set(b + 2, Away);
                moved++;
            }
            if (!_on || moved > 0) CoopScript.Log($"own missions blocked as a guest ({moved} start points moved, {_saved.Count} held)");
            _on = true;
        }

        public unsafe void Restore()
        {
            foreach (var kv in _saved)
            {
                int b = MissionMarkers.Table + 1 + MissionMarkers.EntrySize * kv.Key + MissionMarkers.StartField;
                if (MissionProbe.GFloat(b + 2) != Away) continue;   // the game rewrote it meanwhile: its value wins
                Set(b, kv.Value.x); Set(b + 1, kv.Value.y); Set(b + 2, kv.Value.z);
            }
            if (_on) CoopScript.Log($"own missions back ({_saved.Count} start points restored)");
            _saved.Clear();
            _on = false;
        }

        static unsafe void Set(int global, float value)
        {
            var p = (float*)Game.GetGlobalPtr(global).MemoryAddress;
            if (p != null) *p = value;
        }
    }
}
