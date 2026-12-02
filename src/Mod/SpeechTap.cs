// The story machine's speakers, as a fallback until a dialogue-only tap exists.
// SpeechHear.exe writes 40 ms frames into a ring. This sends them in order.
// A missing frame is silence of that length, not the next syllable shoved
// against the last one. The capture is the whole default output, so music and
// the room are in it too. Nothing here calls a game native.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using RDR2Coop.Net;
#pragma warning disable CA1416 // playback is Windows-only, same as the game

namespace RDR2Coop.Mod
{
    sealed class SpeechTap
    {
        const int Frame = SpeechPace.Frame;
        const int MapBytes = SpeechPace.MapBytes;
        const uint WhdrDone = 1, WhdrPrepared = 2;

        volatile bool _playRun;
        static int _audioUntil;
        /// <summary>A speech frame was handed to the speakers in the last half second, and the last take was not a hole.</summary>
        public static bool AudioLive { get { int u = _audioUntil; return u != 0 && unchecked(Environment.TickCount - u) < 0; } }
        public static void NoteAudio(bool gap) { _audioUntil = gap ? 0 : Environment.TickCount + 500; }
        static int _localUntil;
        /// <summary>A line is playing from this game's own cue, so her frames stay quiet.</summary>
        public static bool LocalCue => _localUntil != 0 && unchecked(Environment.TickCount - _localUntil) < 0;
        public void PreferLocal(int ms)
        {
            _localUntil = Environment.TickCount + (ms < 500 ? 500 : ms);
            lock (_orderLock) _order.Reset();
            NoteAudio(true);
        }
        Thread _play;
        readonly SpeechPlay _order = new SpeechPlay();
        readonly object _orderLock = new object();
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        readonly object _wave = new object();
        string _note, _fail;
        bool _saidSend, _saidHear, _missing, _oldMap;
        int _helperAt;
        int _capFailAt = int.MinValue;
        int _lastSeq, _dropped, _saidDrop;
        MemoryMappedFile _map;
        MemoryMappedViewAccessor _view;
        Process _helper;

        public void Arm(bool on)
        {
            try { if (_view != null) _view.Write(0, on ? 1 : 0); }
            catch (Exception) { }
        }

        // Keeps the listener process up for the mission. Frames go out only
        // while someone is actually speaking (Tick).
        public void Mission(ServerLink link)
        {
            if (!Sync.Speech || link == null || !link.IAmHost || link.State != LinkState.Connected) return;
            if (!_missionSaid)
            {
                _missionSaid = true;
                CoopScript.Log("speech tap: her speakers are on");
            }
            EnsureCapture();
            if (_note != null) { CoopScript.Log(_note); _note = null; }
            if (_fail != null) { CoopScript.Log("speech tap: " + _fail); _fail = null; _capFailAt = Environment.TickCount; }
        }

        bool _missionSaid;

        public void Tick(ServerLink link, bool talking, bool quiet, bool release = true)
        {
            if (!Sync.Speech || link == null || link.State != LinkState.Connected)
            {
                Stop();
                return;
            }
            if (_note != null) { CoopScript.Log(_note); _note = null; }
            if (_fail != null) { CoopScript.Log("speech tap: " + _fail); _fail = null; _capFailAt = Environment.TickCount; }
            if (!link.IAmHost) return;
            bool mission = MissionProbe.RunningName != null;
            // The line is in her speakers for the whole mission. Gating this on
            // "someone is talking" is what left the listener off for the ride.
            // The name goes null four seconds before the recap. The tap stays up
            // through that wait so Finish can send the card first.
            if (!mission || quiet)
            {
                _live = false;
                Arm(false);
                if (!mission && release) StopCapture();
                return;
            }
            EnsureCapture();
            if (!talking)
            {
                if (_live) { _live = false; Arm(false); }
                return;
            }
            if (!_live)
            {
                _live = true;
                if (unchecked(Environment.TickCount - _sentMs) > 2000) CatchUp();
                CoopScript.Log("speech tap: a line is playing, sending that");
            }
            Arm(true);
            _sentMs = Environment.TickCount;
            SendReady(link);
        }

        bool _live;
        int _sentMs = -10000;

        void CatchUp()
        {
            try
            {
                if (_view != null && _view.ReadInt32(8) == SpeechPace.Magic) _lastSeq = _view.ReadInt32(4);
            }
            catch (Exception) { }
        }

        void SendReady(ServerLink link)
        {
            int n = 0;
            byte[] pcm;
            while (n < SpeechPace.Slots && Take(out pcm))
            {
                link.SendSpeech((uint)_lastSeq, pcm);
                n++;
                if (!_saidSend) { _saidSend = true; CoopScript.Log("speech tap: sending her audio"); }
            }
            if (_dropped >= _saidDrop + SpeechPace.Slots)
            {
                _saidDrop = _dropped;
                CoopScript.Log("speech tap: " + _dropped + " frames were missed before the tick read them");
            }
        }

        public void Hear(uint seq, byte[] pcm)
        {
            // Cutscene dialogue already plays in this game. The relay is for live lines, so a scene drops her frames.
            if (Cutscenes.Playing || MissionProbe.InMissionScene || MissionProbe.HostQuiet)
            {
                PreferLocal(800);
                return;
            }
            if (LocalCue) return;   // this line already played here; her frames are not a second copy
            if (!Sync.Speech || pcm == null || pcm.Length < 2 || (pcm.Length & 1) != 0) return;
            if (!_saidHear) { _saidHear = true; CoopScript.Log("speech tap: playing her audio"); }
            EnsurePlay();
            lock (_orderLock) _order.Push(seq, pcm);
            _wake.Set();
        }

        public void Stop()
        {
            Arm(false);
            StopCapture();
            StopPlay();
            _saidSend = false;
        }

        bool Take(out byte[] pcm)
        {
            pcm = null;
            if (_view == null) return false;
            if (_view.ReadInt32(8) != SpeechPace.Magic)
            {
                // The listener writes the mark after the device starts. The first
                // read of a new process is not an old build.
                if (!_oldMap && _helperAt != 0 && unchecked(Environment.TickCount - _helperAt) > 2000)
                {
                    _oldMap = true;
                    Note("speech tap: the listener is still the one-slot build");
                }
                return false;
            }
            _oldMap = false;
            uint write = (uint)_view.ReadInt32(4);
            if (write == 0 || write == (uint)_lastSeq) return false;
            int lost = SpeechPace.Dropped((uint)_lastSeq, write);
            if (lost > 0) _dropped += lost;
            uint seq = SpeechPace.Resume((uint)_lastSeq, write);
            if (seq == 0 || seq > write) return false;
            int index = (int)((seq - 1) % (uint)SpeechPace.Slots);
            int at = 16 + index * SpeechPace.SlotBytes;
            int slotSeq = _view.ReadInt32(at);
            if ((uint)slotSeq != seq) { _lastSeq = (int)seq; return false; }
            int len = _view.ReadInt32(at + 4);
            if (len < 2 || len > Frame * 2 || (len & 1) != 0) { _lastSeq = (int)seq; return false; }
            var buf = new byte[len];
            _view.ReadArray(at + 8, buf, 0, len);
            if (_view.ReadInt32(at) != slotSeq) return false;
            _lastSeq = slotSeq;
            pcm = buf;
            return true;
        }

        void EnsureCapture()
        {
            if (_map == null)
            {
                try
                {
                    _map = MemoryMappedFile.CreateOrOpen("RDR2CoopSpeech", MapBytes);
                    _view = _map.CreateViewAccessor(0, MapBytes);
                }
                catch (Exception ex) { Fail(ex.Message); return; }
            }
            if (_helper != null && !_helper.HasExited) return;
            if (_helper != null && _helper.HasExited)
            {
                Fail("helper stopped");
                _helper = null;
            }
            // No failure yet is int.MinValue. Subtracting that overflows, the
            // result looks like the wait is still running, and the listener never starts.
            if (_capFailAt != int.MinValue && unchecked(Environment.TickCount - _capFailAt) < 10000) return;
            string exe = FindListener();
            if (exe == null)
            {
                if (!_missing) { _missing = true; Note("speech tap: SpeechHear.exe was not in the mod folder, so her audio stays on her machine"); }
                return;
            }
            try
            {
                foreach (var other in Process.GetProcessesByName("SpeechHear"))
                {
                    try { if (!other.HasExited) other.Kill(); }
                    catch (Exception) { }
                }
                _helper = Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = Process.GetCurrentProcess().Id.ToString(),
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                _helperAt = Environment.TickCount;
                _oldMap = false;
                CoopScript.Log("speech tap: starting the listener (" + exe + ")");
                Note("speech tap: listening beside the game");
            }
            catch (Exception ex) { Fail(ex.Message); }
        }

        void StopCapture()
        {
            try { if (_view != null) _view.Write(0, 0); }
            catch (Exception) { }
            _lastSeq = 0;
            var p = _helper;
            _helper = null;
            if (p == null) return;
            try { if (!p.HasExited) p.Kill(); }
            catch (Exception) { }
        }

        void EnsurePlay()
        {
            if (_play != null && _play.IsAlive) return;
            _playRun = true;
            _play = new Thread(PlayLoop) { IsBackground = true, Name = "rdr2coop-hear" };
            _play.Start();
        }

        void StopPlay()
        {
            if (!_playRun && (_play == null || !_play.IsAlive))
            {
                lock (_orderLock) _order.Reset();
                return;
            }
            _playRun = false;
            _wake.Set();
            var t = _play;
            if (t != null && t.IsAlive) t.Join(400);
            if (t == null || !t.IsAlive) _play = null;
            lock (_orderLock) _order.Reset();
        }

        byte[] NextFrame(bool waited)
        {
            lock (_orderLock) return _order.Take(waited);
        }

        static string FindListener()
        {
            var dirs = new List<string>();
            void Add(string d)
            {
                if (string.IsNullOrEmpty(d)) return;
                try { d = Path.GetFullPath(d); } catch (Exception) { return; }
                if (!dirs.Contains(d)) dirs.Add(d);
            }
            Add(Path.GetDirectoryName(typeof(SpeechTap).Assembly.Location));
            Add(AppContext.BaseDirectory);
            string game = null;
            try { game = Path.GetDirectoryName(Environment.ProcessPath); } catch (Exception) { }
            Add(game);
            if (game != null) Add(Path.Combine(game, "RDR2Coop"));
            foreach (string d in dirs)
                if (File.Exists(Path.Combine(d, "SpeechHear.exe"))) return Path.Combine(d, "SpeechHear.exe");
            return null;
        }

        void Fail(string why) { _fail = why; }

        void Note(string why) { _note = why; }

        void PlayLoop()
        {
            IntPtr wave = IntPtr.Zero;
            Slot[] slots = null;
            try
            {
                var fmt = new WaveFormat
                {
                    FormatTag = 1,
                    Channels = 1,
                    SamplesPerSec = (uint)Protocol.SpeechRate,
                    BitsPerSample = 16,
                    BlockAlign = 2,
                    AvgBytesPerSec = (uint)Protocol.SpeechRate * 2
                };
                if (waveOutOpen(out wave, uint.MaxValue, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                {
                    Fail("playback didn't open");
                    return;
                }
                int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
                slots = new Slot[6];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = new Slot
                    {
                        Hdr = Marshal.AllocHGlobal(hdrSize),
                        Data = Marshal.AllocHGlobal(Frame * 2)
                    };
                }
                int saidGap = 0, saidFilled = 0;
                while (_playRun)
                {
                    byte[] pcm = NextFrame(false);
                    if (pcm == null)
                    {
                        NoteAudio(true);   // the frame that did not arrive does not move a mouth
                        _wake.WaitOne(20);
                        pcm = NextFrame(true);
                    }
                    while (pcm != null && _playRun)
                    {
                        int skip = _order.LastSkip;
                        int filled = _order.Filled;
                        if (skip > SpeechPlay.Fill)
                        {
                            saidGap = _order.Gaps;
                            saidFilled = filled;
                            Note("speech tap: skipped " + skip + " frames, the line continues");
                        }
                        else if (filled != saidFilled) saidFilled = filled;
                        if (SpeechPace.MoveMouth(pcm != null, SpeechPace.Silent(pcm))) NoteAudio(false);
                        else NoteAudio(true);
                        int slot = TakeSlot(wave, slots, hdrSize);
                        if (slot < 0) break;
                        int n = pcm.Length;
                        if (n > Frame * 2) n = Frame * 2;
                        Marshal.Copy(pcm, 0, slots[slot].Data, n);
                        var hdr = new WaveHdr { Data = slots[slot].Data, BufferLength = (uint)n };
                        Marshal.StructureToPtr(hdr, slots[slot].Hdr, false);
                        lock (_wave)
                        {
                            if (wave == IntPtr.Zero || !_playRun) break;
                            waveOutPrepareHeader(wave, slots[slot].Hdr, hdrSize);
                            waveOutWrite(wave, slots[slot].Hdr, hdrSize);
                        }
                        pcm = NextFrame(false);
                    }
                }
            }
            catch (Exception ex) { Fail(ex.Message); }
            finally
            {
                lock (_wave)
                {
                    if (wave != IntPtr.Zero)
                    {
                        waveOutReset(wave);
                        if (slots != null)
                        {
                            int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
                            for (int i = 0; i < slots.Length; i++)
                            {
                                var h = (WaveHdr)Marshal.PtrToStructure(slots[i].Hdr, typeof(WaveHdr));
                                if ((h.Flags & WhdrPrepared) != 0) waveOutUnprepareHeader(wave, slots[i].Hdr, hdrSize);
                                Marshal.FreeHGlobal(slots[i].Hdr);
                                Marshal.FreeHGlobal(slots[i].Data);
                            }
                        }
                        waveOutClose(wave);
                        wave = IntPtr.Zero;
                    }
                }
            }
        }

        static int TakeSlot(IntPtr wave, Slot[] slots, int hdrSize)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                var h = (WaveHdr)Marshal.PtrToStructure(slots[i].Hdr, typeof(WaveHdr));
                if ((h.Flags & WhdrPrepared) == 0) return i;
                if ((h.Flags & WhdrDone) != 0)
                {
                    waveOutUnprepareHeader(wave, slots[i].Hdr, hdrSize);
                    return i;
                }
            }
            return -1;
        }

        sealed class Slot
        {
            public IntPtr Hdr, Data;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WaveFormat
        {
            public ushort FormatTag, Channels;
            public uint SamplesPerSec, AvgBytesPerSec;
            public ushort BlockAlign, BitsPerSample, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WaveHdr
        {
            public IntPtr Data;
            public uint BufferLength, BytesRecorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr wave, uint device, ref WaveFormat fmt, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr wave, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr wave, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr wave, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr wave);
        [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr wave);
    }
}
