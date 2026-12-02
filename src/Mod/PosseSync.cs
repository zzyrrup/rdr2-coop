// The host's mission score, the completion card, and a greet, an antagonize or a whistle,
// on both games. The host never triggers music itself: her mission script already did, and a
// second trigger would replace that piece. The guest plays the same event name. Nothing here
// calls the game while a story scene is up or in the few seconds after it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class PosseSync
    {
        const int MusicEveryMs = 1000, MusicAgainMs = 8000, SayGapMs = 1500;

        string _mission;
        bool _tracking;
        int _startMs, _startCash, _startHonor, _startKills, _startHeads;
        int _seq, _musicSeq = -1, _endAt, _decideAt, _snapAt, _sendFailAt;
        bool _gapFail, _partnerUp, _missionHeld;
        string _sent, _playing;
        long _musicMs = -MusicEveryMs, _sentMs = -MusicAgainMs, _sayMs = -SayGapMs;
        Vec3? _last;
        PossePlay.Recap _card;
        int _cardUntil;
        string _recapLine;
        string _sharedCard;
        int _recapAgain;
        PossePlay.Fail _fail;
        int _failUntil;
        bool _failPending, _failHeld, _waitHost;
        readonly HashSet<string> _refused = new HashSet<string>();
        readonly List<(byte who, int which)> _due = new List<(byte, int)>();
        readonly RdoFeel _feel = new RdoFeel();
        byte _painWho;
        int _painId = -1;
        bool _voiceSaid;
        uint _greet, _antag, _whistle;
        long _lipsMs = -1000, _lipsSend = -1000, _heardUntil;
        int _roadAt;
        bool _roadSaid;
        string _lipsSent;
        bool _lipsPlayer, _lipsWas, _guestLips;
        PossePlay.Speaker[] _lips;
        int _lipsUntil, _lookMs, _mood;
        bool _moodReady;
        int _lipsFail;
        int _faceArthur, _faceOther;
        string _caption, _capSent;
        int _captionUntil, _capSend;
        uint _capMiss;
        readonly PossePlay.Reel _lines = new PossePlay.Reel();
        bool _cueQueued;
        int _cueAt;
        PossePlay.Dlg _cue;
        readonly HashSet<uint> _gaveUp = new HashSet<uint>();
        int _dlgEpoch, _dlgGen, _dlgSeq, _dlgCp = int.MinValue, _dlgStart, _dlgResend, _dlgIndex = -1, _dlgChoices;
        uint _spokenId, _dlgHash;
        string _dlgMission = "", _dlgRoot = "", _dlgSpeaker = "", _dlgText = "", _lineKey = "";
        readonly string[] _dlgChoice = new string[PossePlay.Reel.MaxChoices];
        bool _dlgOpen;
        string _textMission, _textExtra;
        bool _capAsked, _rideLogged;
        string _playRoot, _convoSent;
        int _playIndex = -1, _playMiss, _playScanAt, _convoCursor, _convoSentAt;
        uint _convoScript;
        List<string> _convoNames;
        bool _convoFoundLog, _sideReady;
        List<(string name, uint hash)> _sideScripts;
        string _pendingRoot, _hearRoot;
        int _pendingIndex, _pendingAt, _hearIndex = -1, _hearTries;
        bool _hearStarted;
        string _hearFail;
        public bool Heard { get; private set; }   // someone in her mission is speaking right now

        // True for the first moments after her mission card arms. That tick closed her.
        public bool FreshMission(int ms) => _tracking && unchecked(Environment.TickCount - _startMs) < ms;
        public bool WaitingOnFail => _waitHost || _failHeld;
        // True once the stop is settled. The four-second wait keeps the speech tap up.
        public bool ReleaseTap => _decideAt == 0 && _endAt == 0;
        public static bool CompleteCard { get; private set; }

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = false)]
        static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out int read);

        static readonly Color Gold = Color.FromArgb(240, 229, 184, 75);
        static readonly Color Paper = Color.FromArgb(235, 242, 242, 242);

        public void Tick(ServerLink link, int myPed, IDictionary<byte, Puppet> puppets, SpeechTap speech, long now, bool partnerUp)
        {
            _partnerUp = partnerUp;
            if (link.IAmHost && _recapAgain != 0 && unchecked(Environment.TickCount - _recapAgain) >= 0)
            {
                bool showing = _cardUntil != 0 && unchecked(Environment.TickCount - _cardUntil) < 0
                    && !string.IsNullOrEmpty(_recapLine);
                if (showing)
                {
                    _recapAgain = Environment.TickCount + 5000;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, _recapLine);
                }
                else _recapAgain = 0;
            }
            bool quiet = MissionProbe.InMissionScene || MissionProbe.HostQuiet || MissionProbe.SceneSettling;
            if (!link.IAmHost) DrainCue(link, puppets, speech);
            string running = MissionProbe.RunningName;
            if (link.IAmHost)
            {
                if (quiet) { _last = null; Heard = false; }
                else if (running != null)
                {
                    if (_failHeld)
                    {
                        // The script is back after the fail screen, and the fragile
                        // frames have already been skipped. This position is the checkpoint.
                        _failHeld = false;
                        _startMs = Environment.TickCount;
                        _rideLogged = false;
                        _last = null;
                        SendFail(link, myPed, false);
                    }
                    if (_endAt != 0)
                    {
                        _endAt = 0;
                        _decideAt = 0;
                        _gapFail = true;
                        _sendFailAt = Environment.TickCount + 1000;   // a teleport in this second is the checkpoint
                        CoopScript.Log("mission reloaded: " + running + " is back, not the end");
                    }
                    if (!_tracking) Begin(running);
                    else if (_mission != null && !running.Equals(_mission, StringComparison.OrdinalIgnoreCase))
                    {
                        Finish(link);
                        Begin(running);
                    }
                    _mission = running;
                    // The first tick after the scene wait closed her three times, on the
                    // line after this card. No speech, combat or reload natives until
                    // that tick has been survived.
                    if (!_rideLogged)
                    {
                        _rideLogged = true;
                        CoopScript.Log("mission tick: past the scene wait");
                    }
                    // Asking a ped if it is talking, the moment Lenny's line played,
                    // closed her. The ride does not do that. Her speakers are sent
                    // for the whole mission, and the line text is read off Arthur
                    // only, never off the companion who is speaking. The score cue
                    // is just the event name, with no combat question.
                    if (now - _musicMs >= MusicEveryMs)
                    {
                        _musicMs = now;
                        string ev = PossePlay.Music(_mission, MissionProbe.Checkpoint, false, false);
                        if (ev != null && (ev != _sent || now - _sentMs >= MusicAgainMs))
                        {
                            if (ev != _sent) _seq++;
                            _sent = ev;
                            _sentMs = now;
                            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, PossePlay.MusicLine(_seq, ev));
                        }
                    }
                    if (!FreshMission(20000)) WatchSnap(link, myPed);
                    // Her speakers, from this block: it is the one that kept running
                    // while the other audio tick never started the listener.
                    if (!FreshMission(2000)) ShareLine(link, myPed, now);
                    else Heard = false;
                    if (!FreshMission(2000) && speech != null) speech.Mission(link);
                    if (_sendFailAt != 0 && unchecked(Environment.TickCount - _sendFailAt) >= 0)
                    {
                        _sendFailAt = 0;
                        if (HoldForRevive(_gapFail)) _gapFail = false;
                        else
                        {
                            SendFail(link, myPed, _gapFail);
                            _gapFail = false;
                        }
                    }
                }
                else if (_tracking)
                {
                    Heard = false;
                    _last = null;
                    // The stop frame is not the card and not the fail. A script that
                    // comes back is a checkpoint. One that stays gone, with her alive
                    // and the fail camera off, is the shared complete card.
                    if (_decideAt == 0)
                    {
                        _decideAt = Environment.TickCount + PossePlay.EndDecideMs;
                        if (_endAt == 0) _endAt = Environment.TickCount;
                        CoopScript.Log("mission script stopped: waiting to see if it reloads");
                    }
                    bool settling = MissionProbe.HostQuiet || MissionProbe.RestartHold || MissionProbe.InMissionScene;
                    int elapsed = _endAt == 0 ? 0 : unchecked(Environment.TickCount - _endAt);
                    if (!settling && elapsed >= PossePlay.EndDecideMs && !_failHeld)
                    {
                        int ped = myPed != 0 ? myPed : Game.Player.Character.Handle;
                        bool dead = ped != 0 && ENTITY.IS_ENTITY_DEAD(ped);
                        bool failCam = CAM.IS_DEATH_FAIL_CAMERA_RUNNING();
                        if (PossePlay.Ended(elapsed, false, dead, failCam) == true) { _decideAt = 0; _endAt = 0; Finish(link); }
                        else if (HoldForRevive(dead || failCam))
                        {
                            _endAt = Environment.TickCount;
                            _decideAt = _endAt + PossePlay.EndDecideMs;
                        }
                        else
                        {
                            _decideAt = 0;
                            _endAt = 0;
                            _failHeld = true;
                            SendFail(link, myPed, true);
                        }
                    }
                }
                else if (myPed != 0 && LiveLines())
                    ShareLine(link, myPed, now);   // camp, the road, a stranger: no story script required
            }
            if (!link.IAmHost && _failPending && !quiet) ApplyFail();
            if (!quiet && !(link.IAmHost && FreshMission(20000)))
            {
                Mouths(link, puppets);
                Talk(link, myPed, now);
                _feel.Tick(link, myPed, puppets, now);
                _feel.Play(puppets);
                for (int i = 0; i < _due.Count; i++)
                {
                    Puppet puppet;
                    if (puppets != null && puppets.TryGetValue(_due[i].who, out puppet) && puppet.Exists
                        && !SpeechTap.AudioLive)
                    {
                        Play(puppet.Handle, _due[i].which);
                        if (_due[i].which == 2) puppet.CallHorse(now);
                        if (!_voiceSaid)
                        {
                            _voiceSaid = true;
                            CoopScript.Log("voice: her line plays here, from the game, not a relay");
                        }
                    }
                }
                _due.Clear();
                if (_painId >= 0 && puppets != null && puppets.TryGetValue(_painWho, out var hurt) && hurt.Exists && !SpeechTap.AudioLive)
                    AUDIO.PLAY_PAIN(hurt.Handle, _painId, 1f, false, false);
                _painId = -1;
            }
            bool cinematic = Cutscenes.Playing || MissionProbe.InMissionScene;
            bool failing = _waitHost || (!quiet && _failUntil != 0 && unchecked(Environment.TickCount - _failUntil) < 0);
            if (!cinematic && failing) DrawFail();
            else if (!cinematic && _failUntil != 0 && unchecked(Environment.TickCount - _failUntil) >= 0) _failUntil = 0;
            if (cinematic && _cardUntil != 0 && unchecked(Environment.TickCount - _cardUntil) >= 0)
                _cardUntil = Environment.TickCount + PossePlay.ShowMs;
            if (failing) _cardUntil = 0;
            else if (!quiet && !cinematic && _cardUntil != 0 && unchecked(Environment.TickCount - _cardUntil) < 0) DrawCard();
            else if (!cinematic && _cardUntil != 0 && unchecked(Environment.TickCount - _cardUntil) >= 0) _cardUntil = 0;
            CompleteCard = !failing && !quiet && !cinematic && _cardUntil != 0 && unchecked(Environment.TickCount - _cardUntil) < 0;
            if (CompleteCard) MissionAssist.CompleteBand(true);
            else MissionAssist.CompleteBand(false);
            if (!link.IAmHost && _lines.Visible(Environment.TickCount))
                DrawSpoken(_lines.Speaker, _lines.Text, true);
            else if (!quiet && _captionUntil != 0 && unchecked(Environment.TickCount - _captionUntil) < 0 && (!link.IAmHost || ShowCaption(link)))
                DrawCaption();
            else if (_captionUntil != 0 && unchecked(Environment.TickCount - _captionUntil) >= 0) { _caption = null; _captionUntil = 0; }
        }

        public void OnNotice(byte from, string text, ServerLink link)
        {
            _feel.OnNotice(from, text, link);
            if (text != null && text.StartsWith("convo ", StringComparison.Ordinal))
            {
                if (link.IAmHost || from != link.HostId) return;
                string rest = text.Substring(6);
                if (rest == "end")
                {
                    StopHeard();
                    _pendingRoot = null;
                    CoopScript.Log("speech: her conversation ended");
                    return;
                }
                int sp = rest.LastIndexOf(' ');
                int index;
                if (sp <= 0 || !int.TryParse(rest.Substring(sp + 1), out index)) return;
                string root = rest.Substring(0, sp);
                if (!LooksLikeConvo(root)) return;
                NoteConvo(root, index);
                return;
            }
            int seq;
            string ev;
            if (PossePlay.TryMusic(text, out seq, out ev))
            {
                if (link.IAmHost || from != link.HostId || seq < _musicSeq) return;
                _musicSeq = seq;
                if (ev == _playing || MissionProbe.InMissionScene || MissionProbe.SceneSettling) return;
                AUDIO.PREPARE_MUSIC_EVENT(ev);
                if (ev == "MP_BH_MISSION_COMPLETE_MUSIC") CompleteScene();   // player_camp
                if (!AUDIO.TRIGGER_MUSIC_EVENT(ev))
                {
                    if (_refused.Add(ev)) CoopScript.Log("posse music: " + ev + " is not a piece in this game");
                    return;
                }
                _playing = ev;
                CoopScript.Log("posse music: " + ev);
                return;
            }
            PossePlay.Recap card;
            if (PossePlay.TryRecap(text, out card))
            {
                if (from != link.HostId || link.IAmHost) return;
                if (PossePlay.AlreadyShared(_sharedCard, text)) return;
                _sharedCard = text;
                _card = card;
                _cardUntil = Environment.TickCount + PossePlay.ShowMs;
                CoopScript.Log("mission complete: " + card.Mission + " " + card.Rank);
                return;
            }
            PossePlay.Fail fail;
            if (PossePlay.TryFail(text, out fail))
            {
                if (link.IAmHost || from != link.HostId) return;
                if (!fail.Failed && fail.Checkpoint < 0 && fail.X == 0f && fail.Y == 0f && fail.Z == 0f)
                {
                    _waitHost = false;
                    _failPending = false;
                    _failUntil = 0;
                    CoopScript.Log("mission failed: she left the fail screen");
                    return;
                }
                _fail = fail;
                _cardUntil = 0;
                if (fail.Failed)
                {
                    _waitHost = true;
                    _failPending = false;
                    CoopScript.Log("mission failed: waiting for her to retry or restart");
                    return;
                }
                _waitHost = false;
                _failPending = true;
                _failUntil = Environment.TickCount + PossePlay.ReloadHoldMs;
                CoopScript.Log("checkpoint: " + fail.Mission + " " + fail.Checkpoint + " at " + fail.X + " " + fail.Y);
                _lines.Clear();
                return;
            }
            PossePlay.Dlg spoken;
            if (PossePlay.TryDlg(text, out spoken))
            {
                if (link.IAmHost || from != link.HostId) return;
                if (spoken.Choice)
                {
                    if (_lines.Offer(spoken, Environment.TickCount))
                        CoopScript.Log("conversation choice: " + (spoken.ChoiceIndex + 1) + " " + spoken.Text);
                    return;
                }
                if (_lines.Offer(spoken, Environment.TickCount) && !spoken.Advance && !spoken.End)
                {
                    if (spoken.Epoch > 0)
                        CoopScript.Log("conversation: e" + spoken.Epoch + " g" + spoken.Generation + " s" + spoken.Seq
                            + " " + (string.IsNullOrEmpty(spoken.Root) ? "-" : spoken.Root) + " #" + spoken.LineIndex);
                    CoopScript.Log("her line: " + (string.IsNullOrEmpty(spoken.Speaker) ? "" : spoken.Speaker + " ") + spoken.Text);
                    if (!string.IsNullOrEmpty(spoken.Text))
                    {
                        _cue = spoken;
                        _cueQueued = true;
                        _cueAt = Environment.TickCount;
                    }
                }
                else if (spoken.End && _lines.Seq == spoken.Seq)
                    CoopScript.Log("her line ended");
                return;
            }
            bool lipsPlayer;
            PossePlay.Speaker[] lips;
            if (PossePlay.TryLips(text, out lipsPlayer, out lips))
            {
                if (link.IAmHost || from != link.HostId) return;
                bool talking = lipsPlayer || (lips != null && lips.Length > 0);
                _lipsPlayer = lipsPlayer;
                _lips = lips;
                _lipsUntil = talking ? Environment.TickCount + 1200 : 0;
                if (talking && !_guestLips) CoopScript.Log("her speech: mouths moving with it");
                _guestLips = talking;
                if (!talking) { _caption = null; _captionUntil = 0; }
                return;
            }
            string caption;
            if (PossePlay.TryCaption(text, out caption))
            {
                if (link.IAmHost || from != link.HostId) return;
                if (caption == _caption) { _captionUntil = Environment.TickCount + 2500; return; }
                _caption = caption;
                _captionUntil = Environment.TickCount + 2500;
                CoopScript.Log("her line: " + caption);
                return;
            }
            if (text != null && text.StartsWith("pain ") && from != link.MyId)
            {
                int pain;
                if (int.TryParse(text.Substring(5), out pain) && pain >= 0 && pain <= 12)
                {
                    _painWho = from;
                    _painId = pain;
                }
                return;
            }
            int say = PossePlay.ParseSay(text);
            if (say < 0 || from == link.MyId || _due.Count > 8) return;
            _due.Add((from, say));
        }

        public void Clear()
        {
            _tracking = false;
            _mission = null;
            _sent = null;
            _playing = null;
            _cardUntil = 0;
            _recapAgain = 0;
            _recapLine = null;
            _sharedCard = null;
            _failUntil = 0;
            _failPending = false;
            _failHeld = false;
            _waitHost = false;
            _musicSeq = -1;
            _endAt = 0;
            _decideAt = 0;
            _sendFailAt = 0;
            _gapFail = false;
            _last = null;
            _due.Clear();
            _lipsSent = null;
            _painId = -1;
            _lipsPlayer = false;
            _lipsWas = false;
            _guestLips = false;
            _lips = null;
            _lipsUntil = 0;
            _caption = null;
            _capSent = null;
            _captionUntil = 0;
            _capAsked = false;
            _rideLogged = false;
            Heard = false;
            _lines.Clear();
            _cueQueued = false;
            _dlgOpen = false;
            _dlgHash = 0;
            _dlgSeq = 0;
            _dlgEpoch = 0;
            _dlgGen = 0;
            _dlgCp = int.MinValue;
            _dlgIndex = -1;
            _dlgChoices = 0;
            _dlgMission = "";
            _dlgRoot = "";
            _dlgSpeaker = "";
            _dlgText = "";
            _lineKey = "";
            ClearChoices();
            _playRoot = null;
            _convoSent = null;
            _convoNames = null;
            _pendingRoot = null;
            _hearRoot = null;
            _hearStarted = false;
            _hearFail = null;
            _textExtra = null;
        }

        // Arthur, or Lenny (and the other named riders) while a line is actually
        // playing. Scripted mission lines often sit in a conversation without
        // IS_ANY_SPEECH_PLAYING. The room stays off the wire between lines.
        void ShareLine(ServerLink link, int myPed, long now)
        {
            if (now - _lipsMs < 400 || myPed == 0) return;
            _lipsMs = now;
            if (!_roadSaid)
            {
                _roadSaid = true;
                CoopScript.Log("speech: the road is up, listening for lines");
            }
            AskSpeechText();
            bool player = false;
            int other = 0;
            string cap = null;
            try
            {
                player = LineLive(myPed);
                other = SpeakerNear(myPed);
                if (player) cap = CaptionOf(myPed, true);
                else if (other != 0) cap = CaptionOf(other, false);
            }
            catch (Exception) { cap = null; player = false; other = 0; }
            bool live = player || other != 0;
            if (live) _heardUntil = now + 1500;
            Heard = live || unchecked(now - _heardUntil) < 0;
            string heard = null;
            int heardLine = -1;
            bool ended = false;
            bool anyTalk = live || _playRoot != null;
            if (!anyTalk)
            {
                try { anyTalk = AUDIO._IS_ANY_CONVERSATION_PLAYING(true); }
                catch (Exception) { anyTalk = false; }
            }
            if (anyTalk)
            {
                try { heard = PlayingConversation(out heardLine, out ended); }
                catch (Exception) { heard = null; }
            }
            if (cap == null && heard != null)
                cap = ConversationCaption(heard, heardLine, player ? myPed : other, player);
            var who = new List<PossePlay.Speaker>();
            if (other != 0)
            {
                try
                {
                    var p = ENTITY.GET_ENTITY_COORDS(other, true, false);
                    who.Add(new PossePlay.Speaker { Model = ENTITY.GET_ENTITY_MODEL(other), X = p.X, Y = p.Y, Z = p.Z });
                }
                catch (Exception) { }
            }
            string line = PossePlay.LipsLine(player, who.ToArray());
            if (!live)
            {
                if (_lipsSent != "lips 0 0")
                {
                    _lipsSent = "lips 0 0";
                    _lipsWas = false;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, _lipsSent);
                }
            }
            else if (line != _lipsSent || now - _lipsSend >= 500)
            {
                _lipsSent = line;
                _lipsSend = now;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, line);
                if (!_lipsWas) CoopScript.Log(player ? "mission speech: arthur is talking" : "mission speech: a companion is talking");
                _lipsWas = true;
            }
            NoteEpoch(link);
            if (!live && heard == null && _dlgOpen) EndDlg(link);
            else if (cap != null) SendDlg(link, cap);
            else if (_dlgOpen) SendOpen(link, false);
            if (heard != null) SendConvo(link, heard, heardLine);
            else if (ended && _convoSent != null)
            {
                _convoSent = null;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "convo end");
                CoopScript.Log("conversation: hers ended");
            }
        }

        // A guest who joins mid-line gets the open conversation. Same sequence, so a
        // guest who already has it does not play it again.
        public void ResendOpen(ServerLink link)
        {
            if (link == null || !link.IAmHost) return;
            SendOpen(link, true);
        }

        // A checkpoint moving on, or another mission, retires the line she was on.
        void NoteEpoch(ServerLink link)
        {
            string mission = MissionProbe.RunningName;
            if (string.IsNullOrEmpty(mission)) mission = "STORY";
            int cp = MissionProbe.Checkpoint;
            if (mission == _dlgMission && cp == _dlgCp) return;
            if (_dlgOpen) EndDlg(link);
            if (mission != _dlgMission) _dlgEpoch++;
            if (_dlgEpoch < 1) _dlgEpoch = 1;
            _dlgMission = mission;
            _dlgCp = cp;
            _dlgGen++;
            _dlgSeq = 0;
            _dlgHash = 0;
            _dlgRoot = "";
            _dlgIndex = -1;
            _dlgText = "";
            ClearChoices();
            string moved = PossePlay.DlgGen(mission, _dlgGen);
            if (moved != null && link != null)
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, moved);
        }

        void SendDlg(ServerLink link, string cap)
        {
            string sentence;
            if (!PossePlay.TryCaption(cap, out sentence) || _spokenId == 0) return;
            if (_spokenId == _dlgHash)
            {
                if (_dlgOpen) SendOpen(link, false);
                return;
            }
            string speaker = "";
            int colon = sentence.IndexOf(':');
            if (colon > 0 && colon < 24)
            {
                speaker = sentence.Substring(0, colon).Trim();
                sentence = sentence.Substring(colon + 1).Trim();
            }
            string root;
            int index;
            if (!PossePlay.SplitLine(_lineKey, out root, out index)) { root = ""; index = -1; }
            if (_dlgOpen) EndDlg(link);
            _dlgSeq++;
            _dlgStart = Environment.TickCount;
            _dlgRoot = root ?? "";
            _dlgIndex = index;
            _dlgChoices = 0;
            _dlgSpeaker = speaker;
            _dlgText = sentence;
            TakeChoices(_lineKey, sentence);
            _dlgHash = _spokenId;
            _dlgOpen = true;
            if (!SendOpen(link, true))
            {
                _dlgOpen = false;
                _dlgHash = 0;
                _dlgText = "";
                ClearChoices();
                _dlgSeq--;
            }
        }

        // The same sequence again, with the age filled in. A guest who already
        // showed it keeps that copy. A guest who missed it still has one conversation.
        bool SendOpen(ServerLink link, bool force)
        {
            if (!_dlgOpen || link == null || string.IsNullOrEmpty(_dlgText) || _dlgHash == 0) return false;
            int now = Environment.TickCount;
            if (!force && unchecked(now - _dlgResend) < 0) return true;
            int age = unchecked(now - _dlgStart);
            if (age < 0) age = 0;
            if (age > PossePlay.Reel.MaxMs) { EndDlg(link); return false; }
            int epoch = _dlgEpoch < 1 ? 1 : _dlgEpoch;
            string wire = PossePlay.DlgEvent(_dlgMission, epoch, _dlgGen < 1 ? 1 : _dlgGen, _dlgSeq, _dlgRoot, _dlgIndex, _dlgStart, _dlgHash, _dlgSpeaker, _dlgChoices, age, _dlgText);
            if (wire == null) return false;
            _dlgResend = now + 2000;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, wire);
            for (int i = 0; i < _dlgChoices && i < _dlgChoice.Length; i++)
            {
                string option = PossePlay.DlgChoice(_dlgMission, epoch, _dlgGen < 1 ? 1 : _dlgGen, _dlgSeq, i, _dlgChoice[i]);
                if (option != null) link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, option);
            }
            if (force) CoopScript.Log(age == 0 ? "conversation: " + wire : "conversation: still open, sent again");
            return true;
        }

        // SAL1_RIDE_LN1_C1 and the next few, and only while the tick is allowed to read text.
        // A missing label ends the list. Prompt handles are not walked.
        void TakeChoices(string lineKey, string spoken)
        {
            ClearChoices();
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || Cutscenes.Playing)
                return;
            for (int n = 1; n <= PossePlay.Reel.MaxChoices; n++)
            {
                string key = PossePlay.ChoiceLabel(lineKey, n);
                if (key == null) break;
                string raw = null;
                try
                {
                    if (!HUD.DOES_TEXT_LABEL_EXIST(key)) break;
                    raw = HUD.GET_FILENAME_FOR_AUDIO_CONVERSATION(key);
                }
                catch (Exception) { break; }
                string cap = PossePlay.CaptionLine(raw);
                string sentence;
                if (cap == null || !PossePlay.TryCaption(cap, out sentence)) break;
                if (sentence == spoken) break;
                _dlgChoice[n - 1] = sentence;
                _dlgChoices = n;
            }
        }

        void ClearChoices()
        {
            _dlgChoices = 0;
            for (int i = 0; i < _dlgChoice.Length; i++) _dlgChoice[i] = null;
        }

        void EndDlg(ServerLink link)
        {
            if (!_dlgOpen) return;
            string wire = PossePlay.DlgEnd(_dlgMission, _dlgGen, _dlgSeq);
            _dlgOpen = false;
            _dlgText = "";
            ClearChoices();
            _dlgResend = 0;
            if (wire != null && link != null) link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, wire);
        }

        // A line is live: ambient speech, scripted speech, or a conversation turn.
        static bool LineLive(int ped)
        {
            if (ped == 0) return false;
            if (AUDIO.IS_ANY_SPEECH_PLAYING(ped)) return true;
            if (AUDIO.IS_SCRIPTED_SPEECH_PLAYING((ulong)ped)) return true;
            return AUDIO._IS_PED_IN_ANY_CONVERSATION(ped, false);
        }

        // A guest joined while the world was still coming in. The speech scan
        // waits. Three sessions died on that scan about 20 s after the script
        // started, which is when it used to begin, with the guest already here.
        public void HoldLines(int ms)
        {
            int until = Environment.TickCount + (ms < 1000 ? 1000 : ms);
            if (_roadAt == 0 || unchecked(until - _roadAt) > 0) _roadAt = until;
        }

        // The load is still bringing the world in for a while after the screen
        // looks up. Asking who is talking in that window closed her game.
        public bool LiveLines()
        {
            try
            {
                var me = Game.Player.Character;
                if (me == null || !me.Exists() || !PLAYER.IS_PLAYER_CONTROL_ON(Game.Player.Handle)) return false;
                if (CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_IN() || CAM.IS_SCREEN_FADING_OUT()) return false;
                if (STREAMING.IS_LOAD_SCENE_ACTIVE()) return false;
            }
            catch (Exception) { return false; }
            // The clock starts once the screen is actually up, not from the
            // first tick of a load. A guest pushes it out further (HoldLines).
            if (_roadAt == 0) _roadAt = Environment.TickCount + 20000;
            return unchecked(Environment.TickCount - _roadAt) >= 0;
        }

        // A person near Arthur with a sentence actually playing. A conversation
        // that has not started, and asking it of every ped in the load, closed her.
        static int SpeakerNear(int myPed)
        {
            var me = ENTITY.GET_ENTITY_COORDS(myPed, true, false);
            var list = EntityScan.Peds(new[] { me }, 40f);
            int seen = 0;
            for (int i = 0; i < list.Count && seen < 8; i++)
            {
                int h = list[i];
                if (h == 0 || h == myPed || !ENTITY.DOES_ENTITY_EXIST(h) || ENTITY.IS_ENTITY_DEAD(h)) continue;
                if (!PED.IS_PED_HUMAN(h) || PED.IS_PED_A_PLAYER(h)) continue;
                seen++;
                if (AUDIO.IS_ANY_SPEECH_PLAYING(h)) return h;
            }
            return 0;
        }

        // Her mission plays the line on her peds. The playing line's hash is the subtitle,
        // sent as "cap ...". Mouths move for the same stretch. Nothing here runs during a scene.
        void ShareLips(ServerLink link, int myPed, long now)
        {
            if (now - _lipsMs < 400) return;
            _lipsMs = now;
            try
            {
                bool player = myPed != 0 && Talking(myPed);
                // The first seconds after the scene are when her game closed. Mouths
                // still go out. The line lookup and the audio listener wait.
                bool cooled = !FreshMission(15000);
                var who = new List<PossePlay.Speaker>();
                string cap = null;
                if (myPed != 0)
                {
                    var me = ENTITY.GET_ENTITY_COORDS(myPed, true, false);
                    var list = EntityScan.Peds(new[] { me }, 40f);
                    int seen = 0;
                    foreach (int h in list)
                    {
                        if (seen++ >= 16) break;
                        if (h == 0 || h == myPed || !Talking(h) || ENTITY.IS_ENTITY_DEAD(h)) continue;
                        var p = ENTITY.GET_ENTITY_COORDS(h, true, false);
                        who.Add(new PossePlay.Speaker { Model = ENTITY.GET_ENTITY_MODEL(h), X = p.X, Y = p.Y, Z = p.Z });
                        if (cooled && cap == null && Speaking(h)) cap = CaptionOf(h, false);
                        if (who.Count >= PossePlay.LipsMax) break;
                    }
                }
                if (cooled && cap == null && myPed != 0 && Speaking(myPed)) cap = CaptionOf(myPed, true);
                bool talking = player || who.Count > 0;
                Heard = talking && cooled;
                if (talking && cap == null)
                {
                    if (_capMiss == 1) CoopScript.Log("caption: the playing line has no subtitle text");
                    if (_capMiss < 2) _capMiss++;
                }
                else _capMiss = 0;
                ShareCaption(link, cap, talking, now);
                string line = PossePlay.LipsLine(player, who.ToArray());
                if (!talking)
                {
                    if (_lipsSent == "lips 0 0") return;
                    _lipsSent = "lips 0 0";
                    _lipsWas = false;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, _lipsSent);
                    return;
                }
                if (line == _lipsSent && now - _lipsSend < 500) return;
                _lipsSent = line;
                _lipsSend = now;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, line);
                if (!_lipsWas) CoopScript.Log(player ? "mission speech: arthur is talking" : "mission speech: a companion is talking");
                _lipsWas = true;
            }
            catch (Exception ex)
            {
                if (_lipsFail++ == 0) CoopScript.Log("speech share failed: " + ex.Message);
            }
        }

        void ShareCaption(ServerLink link, string cap, bool talking, long now)
        {
            if (!talking || cap == null)
            {
                _capSent = null;
                return;
            }
            if (cap == _capSent && now - _capSend < 1500) return;
            _capSent = cap;
            _capSend = (int)now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, cap);
            CoopScript.Log("caption: " + cap);
        }

        // A line is actually playing, not merely a conversation that has not started a sentence.
        static bool Speaking(int ped)
        {
            return AUDIO.IS_ANY_SPEECH_PLAYING(ped) || AUDIO.IS_SCRIPTED_SPEECH_PLAYING((ulong)ped);
        }

        // The hash of the line this ped is speaking, then the subtitle that hash names.
        // The character-name natives are not used: a null string from one of them closed her.
        // The label pointer is copied with a checked read, so a missing label is skipped.
        unsafe string CaptionOf(int ped, bool player)
        {
            if (!_capAsked)
            {
                _capAsked = true;
                CoopScript.Log("caption: reading the playing line");
            }
            ulong raw = SpeechValue(0x4A98E228A936DBCC, ped);
            ulong alt = raw == 0 ? SpeechValue(0x6BFFB7C276866996, ped) : 0;
            string text = Words(raw) ?? Words(alt);
            if (text == null && raw != 0) text = WordsAgain((uint)raw);
            if (text == null && alt != 0) text = WordsAgain((uint)alt);
            _lineKey = text != null && PossePlay.IsLabelKey(text) ? text : "";
            string resolved = _lineKey.Length > 0 ? ResolveLabel(text) : null;
            text = PossePlay.Spoken(text, resolved);
            if (text == null)
            {
                if (_capMiss == 0) CoopScript.Log("caption: the line has no subtitle text (" + raw.ToString("X") + " " + alt.ToString("X") + ")");
                if (_capMiss < 3) _capMiss++;
                return null;
            }
            _spokenId = raw <= uint.MaxValue && raw != 0 ? (uint)raw : alt <= uint.MaxValue && alt != 0 ? (uint)alt : Fnv(text);
            if (text.StartsWith("cap ")) text = text.Substring(4);
            _capMiss = 0;
            string who = CastName(ped, player);
            if (who.Length > 0 && text.IndexOf(':') < 0) text = who + ": " + text;
            return PossePlay.CaptionLine(text);
        }

        static unsafe ulong SpeechValue(ulong hash, int ped)
        {
            try
            {
                ulong* ret = RDR2DN.NativeFunc.Invoke(hash, (ulong)ped);
                return ret == null ? 0 : *ret;
            }
            catch (Exception) { return 0; }
        }

        // The speech native returns either a label hash or the text itself.
        static string Words(ulong raw)
        {
            if (raw == 0) return null;
            if (raw > 0x100000000UL)
            {
                string direct = ReadCString(unchecked((long)raw));
                if (Sentence(direct)) return direct;
            }
            string known = HashText((uint)raw);
            if (Sentence(known)) return known;
            string label = LabelOf((uint)raw);
            return Sentence(label) ? label : null;
        }

        // The line's hash is only a sentence once that mission's text is loaded.
        // The block is asked for by name. Nothing in it is guessed into a line.
        void AskSpeechText()
        {
            string mission = MissionProbe.RunningName;
            if (string.IsNullOrEmpty(mission)) mission = SideRunning();
            if (string.IsNullOrEmpty(mission) || mission == _textMission) return;
            _textMission = mission;
            var names = new List<string>
            {
                mission, mission + "aud", mission + "_aud",
                mission.ToUpperInvariant(), mission.ToUpperInvariant() + "AUD",
            };
            // saloon1's dialogue keys are SAL1_*: that block name is short.
            if (mission.Equals("saloon1", StringComparison.OrdinalIgnoreCase))
            {
                names.Clear();
                names.Add("saloon1");
                names.Add("saloon1aud");
                names.Add("SAL1");
                names.Add("SAL1AUD");
                names.Add("saloon1_aud");
            }
            if (mission.StartsWith("rcm_", StringComparison.OrdinalIgnoreCase) && mission.Length > 4)
            {
                string rest = mission.Substring(4);
                names.Add(rest);
                names.Add(rest.ToUpperInvariant());
                string trimmed = rest;
                while (trimmed.Length > 0 && char.IsDigit(trimmed[trimmed.Length - 1]))
                    trimmed = trimmed.Substring(0, trimmed.Length - 1);
                trimmed = trimmed.Trim('_');
                if (trimmed.Length > 2)
                {
                    names.Add(trimmed);
                    names.Add(trimmed.ToUpperInvariant());
                }
            }
            RequestBlocks(names);
            CoopScript.Log("caption: asked for the " + mission + " lines");
        }

        // The conversation the host's mission has actually started. The speech hash
        // on the ped is not a subtitle until this block is loaded, and a side job
        // never has MissionProbe.RunningName, so the old caption path stayed empty.
        string PlayingConversation(out int line, out bool ended)
        {
            line = -1;
            ended = false;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || Cutscenes.Playing)
                return null;
            if (!string.IsNullOrEmpty(_playRoot))
            {
                bool on = false;
                try
                {
                    on = AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_playRoot)
                        || AUDIO._IS_SCRIPTED_CONVERSION_ONGOING(_playRoot);
                }
                catch (Exception) { on = false; }
                if (on)
                {
                    _playMiss = 0;
                    try { line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(_playRoot); }
                    catch (Exception) { line = _playIndex; }
                    if (line < 0) line = 0;
                    _playIndex = line;
                    return _playRoot;
                }
                _playMiss++;
                if (_playMiss < 3)
                {
                    line = _playIndex < 0 ? 0 : _playIndex;
                    return _playRoot;
                }
                _playRoot = null;
                _playIndex = -1;
                _playMiss = 0;
                ended = true;
            }
            int now = Environment.TickCount;
            if (unchecked(now - _playScanAt) < 500) return null;
            _playScanAt = now;
            if (!ScriptMemory.Ready) return null;
            uint script = MissionScript();
            if (script == 0) return null;
            if (_convoNames == null || script != _convoScript || _convoNames.Count == 0)
            {
                var found = CollectConvoNames(script);
                if (found.Count == 0)
                {
                    if (!_convoFoundLog)
                    {
                        _convoFoundLog = true;
                        CoopScript.Log("conversation: no dialogue names in her mission script yet");
                    }
                    return null;
                }
                _convoNames = found;
                _convoScript = script;
                _convoCursor = 0;
                CoopScript.Log("conversation: " + found.Count + " names in her mission script");
            }
            int n = _convoNames.Count;
            int batch = n < 40 ? n : 40;
            for (int i = 0; i < batch; i++)
            {
                string name = _convoNames[_convoCursor % n];
                _convoCursor++;
                bool on = false;
                try
                {
                    on = AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(name)
                        || AUDIO._IS_SCRIPTED_CONVERSION_ONGOING(name);
                }
                catch (Exception) { on = false; }
                if (!on) continue;
                _playRoot = name;
                _playMiss = 0;
                try { line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(name); }
                catch (Exception) { line = 0; }
                if (line < 0) line = 0;
                _playIndex = line;
                ended = false;
                CoopScript.Log("conversation: she is in " + name + " line " + line);
                return name;
            }
            return null;
        }

        void SendConvo(ServerLink link, string root, int index)
        {
            if (link == null || string.IsNullOrEmpty(root)) return;
            if (index < 0) index = 0;
            string key = root + " " + index;
            int now = Environment.TickCount;
            if (key == _convoSent && unchecked(now - _convoSentAt) < 500) return;
            bool first = _convoSent == null || _convoSent.Length < root.Length + 1 || !_convoSent.StartsWith(root + " ", StringComparison.Ordinal);
            _convoSent = key;
            _convoSentAt = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "convo " + key);
            if (first) CoopScript.Log("conversation: sent " + key);
        }

        string ConversationCaption(string root, int line, int ped, bool player)
        {
            if (string.IsNullOrEmpty(root)) return null;
            if (line < 0) line = 0;
            AskRootText(root);
            string key = root + "_LN" + (line + 1);
            string text = ResolveLabel(key);
            if (!Sentence(text) && line > 0)
            {
                key = root + "_LN" + line;
                text = ResolveLabel(key);
            }
            if (!Sentence(text))
            {
                try
                {
                    int h = AUDIO._0x254B0241E964B450(root, line);
                    if (h != 0) text = WordsAgain(unchecked((uint)h));
                }
                catch (Exception) { text = null; }
                if (Sentence(text) && PossePlay.IsLabelKey(text))
                {
                    key = text;
                    text = ResolveLabel(text);
                }
            }
            if (!Sentence(text) || PossePlay.IsLabelKey(text)) return null;
            _lineKey = PossePlay.IsLabelKey(key) ? key : "";
            _spokenId = Fnv(root + "#" + line);
            string who = ped != 0 ? CastName(ped, player) : "";
            if (who.Length > 0 && text.IndexOf(':') < 0) text = who + ": " + text;
            return PossePlay.CaptionLine(text);
        }

        void AskRootText(string root)
        {
            int u = root.IndexOf('_');
            string pre = u > 2 ? root.Substring(0, u) : root;
            if (pre == _textExtra) return;
            _textExtra = pre;
            RequestBlocks(new[] { pre, pre + "aud", pre + "AUD", pre + "_aud", root });
            CoopScript.Log("caption: asked for " + pre);
        }

        static void RequestBlocks(IList<string> names)
        {
            if (names == null) return;
            try
            {
                for (int i = 0; i < names.Count; i++)
                {
                    string n = names[i];
                    if (string.IsNullOrEmpty(n)) continue;
                    if (HUD._DOES_TEXT_BLOCK_EXIST(n)) HUD.TEXT_BLOCK_REQUEST(n);
                }
            }
            catch (Exception) { }
        }

        uint MissionScript()
        {
            string story = MissionProbe.RunningName;
            if (!string.IsNullOrEmpty(story))
            {
                uint h = MISC.GET_HASH_KEY(story);
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(h) > 0) return h;
            }
            EnsureSides();
            for (int i = 0; i < _sideScripts.Count; i++)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(_sideScripts[i].hash) > 0)
                    return _sideScripts[i].hash;
            return 0;
        }

        string SideRunning()
        {
            EnsureSides();
            for (int i = 0; i < _sideScripts.Count; i++)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(_sideScripts[i].hash) > 0)
                    return _sideScripts[i].name;
            return null;
        }

        void EnsureSides()
        {
            if (_sideReady) return;
            _sideReady = true;
            _sideScripts = new List<(string name, uint hash)>();
            foreach (var n in MissionMap.Scripts())
                if (MissionCard.SideScript(n)) _sideScripts.Add((n, MISC.GET_HASH_KEY(n)));
        }

        static List<string> CollectConvoNames(uint script)
        {
            var list = new List<string>();
            int size, sp;
            int info = ScriptMemory.Info(script, out size, out sp);
            int slots = sp > 0 ? sp : size;
            if (info < 0 || slots <= 0) slots = 2048;
            if (slots > 6000) slots = 6000;
            var buf = new ulong[256];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int at = 0; at < slots && list.Count < 240; at += 256)
            {
                int count = slots - at;
                if (count > 256) count = 256;
                if (ScriptMemory.Read(script, at, buf, 0, count) <= 0) break;
                for (int i = 0; i < count && list.Count < 240; i++)
                {
                    string s = SlotString(buf, i);
                    if (!LooksLikeConvo(s)) continue;
                    if (seen.Add(s)) list.Add(s);
                }
            }
            return list;
        }

        static string SlotString(ulong[] mem, int at)
        {
            if (mem == null || at < 0 || at >= mem.Length) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < 40; i++)
            {
                int slot = at + (i / 8);
                if (slot >= mem.Length) break;
                byte b = (byte)(mem[slot] >> (8 * (i % 8)));
                if (b == 0) break;
                if (b < 32 || b > 126) return "";
                sb.Append((char)b);
            }
            return sb.ToString();
        }

        static bool LooksLikeConvo(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 6 || s.Length > 32) return false;
            char a = s[0];
            if (!((a >= 'A' && a <= 'Z') || (a >= 'a' && a <= 'z'))) return false;
            bool under = false, digit = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_') { under = true; continue; }
                if (c >= '0' && c <= '9') { digit = true; continue; }
                if (c >= 'A' && c <= 'Z') continue;
                if (c >= 'a' && c <= 'z') continue;
                return false;
            }
            if (!under || !digit) return false;
            if (s.StartsWith("cs_", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("p_", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("a_", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("s_", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("u_", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("mp_", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        void NoteConvo(string root, int index)
        {
            if (!LooksLikeConvo(root)) return;
            if (index < 0) index = 0;
            if (root != _pendingRoot)
                CoopScript.Log("speech: her conversation " + root);
            _pendingRoot = root;
            _pendingIndex = index;
            _pendingAt = Environment.TickCount;
        }

        void PumpConvo(ServerLink link, IDictionary<byte, Puppet> puppets)
        {
            if (string.IsNullOrEmpty(_pendingRoot)) return;
            if (unchecked(Environment.TickCount - _pendingAt) > 12000)
            {
                StopHeard();
                _pendingRoot = null;
                return;
            }
            int ped = 0;
            Puppet hp;
            if (puppets != null && link != null && puppets.TryGetValue(link.HostId, out hp) && hp.Exists)
                ped = hp.Handle;
            HearConvo(_pendingRoot, _pendingIndex, ped);
        }

        void HearConvo(string root, int index, int ped)
        {
            if (string.IsNullOrEmpty(root)) return;
            if (index < 0) index = 0;
            try
            {
                if (root != _hearRoot)
                {
                    if (_hearStarted && !string.IsNullOrEmpty(_hearRoot))
                        AUDIO.STOP_SCRIPTED_CONVERSATION(_hearRoot, true, false);
                    _hearRoot = root;
                    _hearIndex = -1;
                    _hearStarted = false;
                    _hearTries = 0;
                    AUDIO.CREATE_NEW_SCRIPTED_CONVERSATION(root);
                    if (ped != 0) AUDIO.ADD_PED_TO_CONVERSATION(root, ped, "ARTHUR");
                    int u = root.IndexOf('_');
                    string pre = u > 2 ? root.Substring(0, u) : root;
                    AUDIO.REQUEST_SCRIPT_AUDIO_BANK(pre);
                    AUDIO.REQUEST_SCRIPT_AUDIO_BANK(root);
                    AUDIO.PRELOAD_SCRIPT_CONVERSATION(root, true, true, true);
                }
                bool loaded = AUDIO.IS_SCRIPTED_CONVERSATION_LOADED(root);
                if (!loaded && _hearTries < 15)
                {
                    _hearTries++;
                    if (_hearTries == 8)
                        AUDIO.PRELOAD_SCRIPT_CONVERSATION(root, true, true, true);
                    return;
                }
                if (!_hearStarted)
                {
                    AUDIO.START_SCRIPT_CONVERSATION(root, true, true, true);
                    _hearStarted = true;
                    bool playing = false;
                    try { playing = AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(root); }
                    catch (Exception) { playing = false; }
                    CoopScript.Log(playing
                        ? "speech: playing her conversation " + root
                        : "speech: started her conversation " + root);
                    if (!playing && ped != 0)
                    {
                        string cue = root + "_LN" + (index + 1);
                        if (AUDIO.DOES_CONTEXT_EXIST_FOR_THIS_PED(ped, cue, false))
                        {
                            Speak(ped, cue);
                            CoopScript.Log("speech: local cue " + cue);
                        }
                    }
                }
                if (index != _hearIndex)
                {
                    try { AUDIO._0x40CA665AB9D8D505(root, index); }
                    catch (Exception) { }
                    _hearIndex = index;
                    CoopScript.Log("speech: her line " + root + " #" + index);
                }
            }
            catch (Exception e)
            {
                if (_hearFail != root)
                {
                    _hearFail = root;
                    CoopScript.Log("speech: conversation " + e.Message);
                }
                _hearRoot = root;
                _hearStarted = true;
            }
        }

        void StopHeard()
        {
            try
            {
                if (_hearStarted && !string.IsNullOrEmpty(_hearRoot))
                    AUDIO.STOP_SCRIPTED_CONVERSATION(_hearRoot, true, false);
            }
            catch (Exception) { }
            _hearStarted = false;
            _hearIndex = -1;
            _hearTries = 0;
            _hearRoot = null;
        }

        static uint Fnv(string s)
        {
            uint h = 2166136261;
            for (int i = 0; i < s.Length; i++) h = (h ^ s[i]) * 16777619;
            return h == 0 ? 1 : h;
        }

        // After the text block has had a moment to load, try the hash again.
        static string WordsAgain(uint hash)
        {
            if (hash == 0) return null;
            string known = HashText(hash);
            if (Sentence(known)) return known;
            string label = LabelOf(hash);
            if (Sentence(label)) return label;
            if (!string.IsNullOrEmpty(label) && PossePlay.IsLabelKey(label))
            {
                string line = ResolveLabel(label);
                if (Sentence(line)) return line;
            }
            return null;
        }

        static string HashText(uint hash)
        {
            try { return HUD.GET_STRING_FROM_HASH_KEY(hash); }
            catch (Exception) { return null; }
        }

        static bool Sentence(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 2 || s == "NULL") return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '~' || c == '<' || c == '>') continue;
                if (char.IsLetter(c)) return true;
            }
            return false;
        }

        static unsafe string ReadCString(long p)
        {
            if (p < 0x10000 || p > 0x7FFFFFFFFFFFL) return null;
            var buf = new byte[200];
            int n;
            if (!ReadProcessMemory(GetCurrentProcess(), new IntPtr(p), buf, buf.Length, out n) || n < 2) return null;
            int len = 0;
            while (len < n && buf[len] != 0)
            {
                byte c = buf[len];
                if (c < 32 && c != 9) return null;
                len++;
            }
            if (len < 2) return null;
            return Encoding.UTF8.GetString(buf, 0, len);
        }

        static string ResolveLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            try
            {
                string line = HUD.GET_FILENAME_FOR_AUDIO_CONVERSATION(label);
                if (!string.IsNullOrEmpty(line) && line != "NULL" && !PossePlay.IsLabelKey(line)) return line;
            }
            catch (Exception) { }
            return null;
        }

        static unsafe string LabelOf(uint hash)
        {
            ulong* ret;
            try { ret = RDR2DN.NativeFunc.Invoke(0xBD5DD5EAE2B6CE14, (ulong)hash); }
            catch (Exception) { return null; }
            if (ret == null) return null;
            return ReadCString(unchecked((long)(*ret)));
        }

        static string CastName(int ped, bool player)
        {
            if (player) return "Arthur";
            uint model = ENTITY.GET_ENTITY_MODEL(ped);
            if (model == 0) return "";
            if (model == MISC.GET_HASH_KEY("CS_Lenny") || model == MISC.GET_HASH_KEY("Lenny")) return "Lenny";
            if (model == MISC.GET_HASH_KEY("CS_Dutch") || model == MISC.GET_HASH_KEY("Dutch")) return "Dutch";
            if (model == MISC.GET_HASH_KEY("CS_MollyOshea") || model == MISC.GET_HASH_KEY("MollyOshea")) return "Molly";
            if (model == MISC.GET_HASH_KEY("CS_HoseaMatthews") || model == MISC.GET_HASH_KEY("HoseaMatthews")) return "Hosea";
            if (model == MISC.GET_HASH_KEY("CS_MicahBell") || model == MISC.GET_HASH_KEY("MicahBell")) return "Micah";
            if (model == MISC.GET_HASH_KEY("CS_JohnMarston") || model == MISC.GET_HASH_KEY("JohnMarston")) return "John";
            if (model == MISC.GET_HASH_KEY("CS_BillWilliamson") || model == MISC.GET_HASH_KEY("BillWilliamson")) return "Bill";
            if (model == MISC.GET_HASH_KEY("CS_CharlesSmith") || model == MISC.GET_HASH_KEY("CharlesSmith")) return "Charles";
            if (model == MISC.GET_HASH_KEY("CS_JavierEscuella") || model == MISC.GET_HASH_KEY("JavierEscuella")) return "Javier";
            if (model == MISC.GET_HASH_KEY("CS_Sean") || model == MISC.GET_HASH_KEY("Sean")) return "Sean";
            if (model == MISC.GET_HASH_KEY("CS_MrsAdler") || model == MISC.GET_HASH_KEY("MrsAdler")) return "Sadie";
            if (model == MISC.GET_HASH_KEY("CS_AbigailRoberts") || model == MISC.GET_HASH_KEY("AbigailRoberts")) return "Abigail";
            if (model == MISC.GET_HASH_KEY("CS_Uncle") || model == MISC.GET_HASH_KEY("Uncle")) return "Uncle";
            return "";
        }

        static bool ShowCaption(ServerLink link)
        {
            if (link == null || !link.IAmHost) return true;
            try { return !HUD.IS_SUBTITLE_PREFERENCE_SWITCHED_ON(); }
            catch (Exception) { return true; }
        }

        void DrawCaption()
        {
            string text = _caption;
            if (string.IsNullOrEmpty(text)) return;
            string speaker = "";
            int colon = text.IndexOf(':');
            if (colon > 0 && colon < 24)
            {
                speaker = text.Substring(0, colon).Trim();
                text = text.Substring(colon + 1).Trim();
            }
            DrawSpoken(speaker, text, false);
        }

        // Bottom centre, the way a spoken line sits. Not drawn while his own
        // game is already showing a scripted line, so the two don't stack.
        void DrawSpoken(string speaker, string text, bool choices)
        {
            if (Cutscenes.Playing || MissionProbe.InMissionScene) return;
            try
            {
                int me = PLAYER.PLAYER_PED_ID();
                if (me != 0 && AUDIO.IS_SCRIPTED_SPEECH_PLAYING((ulong)me)) return;
            }
            catch (Exception) { }
            var lines = PossePlay.Present(speaker, text);
            if (lines == null) return;
            int nChoice = 0;
            if (choices)
                for (int i = 0; i < PossePlay.Reel.MaxChoices; i++)
                    if (!string.IsNullOrEmpty(_lines.Choice(i))) nChoice++;
            float y = (lines.Length > 1 ? 0.888f : 0.912f) - 0.028f * nChoice;
            for (int i = 0; i < lines.Length; i++)
            {
                float x = Ui.Mid(0.5f, lines[i].Plain, 0.35f);
                Ui.Subtitle(lines[i].Marked, lines[i].Plain, x, y, 0.35f);
                y += 0.030f;
            }
            if (!choices) return;
            for (int i = 0; i < PossePlay.Reel.MaxChoices; i++)
            {
                string option = _lines.Choice(i);
                if (string.IsNullOrEmpty(option)) continue;
                string row = (i + 1).ToString() + "  " + option;
                var shown = PossePlay.Present("", row);
                if (shown == null) continue;
                float x = Ui.Mid(0.5f, shown[0].Plain, 0.32f);
                Ui.Subtitle(shown[0].Marked, shown[0].Plain, x, y, 0.32f);
                y += 0.028f;
            }
        }

        static bool Talking(int ped)
        {
            if (AUDIO.IS_ANY_SPEECH_PLAYING(ped)) return true;
            if (AUDIO.IS_SCRIPTED_SPEECH_PLAYING((ulong)ped)) return true;
            return AUDIO._IS_PED_IN_ANY_CONVERSATION(ped, false);
        }

        void Mouths(ServerLink link, IDictionary<byte, Puppet> puppets)
        {
            if (link.IAmHost || _lipsUntil == 0 || unchecked(Environment.TickCount - _lipsUntil) >= 0)
            {
                if (!link.IAmHost) ClearFace();
                return;
            }
            try
            {
                if (!_moodReady)
                {
                    _mood = (int)MISC.GET_HASH_KEY("MoodTalking");
                    _moodReady = true;
                }
                int arthur = 0;
                if (_lipsPlayer && puppets != null && puppets.TryGetValue(link.HostId, out var hp) && hp.Exists)
                {
                    arthur = hp.Handle;
                    Face(arthur);
                }
                int other = 0;
                if (_lips != null)
                {
                    for (int i = 0; i < _lips.Length; i++)
                    {
                        int ped = Near(_lips[i]);
                        if (ped == 0) continue;
                        Face(ped);
                        if (other == 0) other = ped;
                    }
                }
                _faceArthur = arthur;
                _faceOther = other;
                if (arthur != 0 && other != 0 && unchecked(Environment.TickCount - _lookMs) > 1500)
                {
                    _lookMs = Environment.TickCount;
                    TASK.TASK_LOOK_AT_ENTITY(arthur, other, 2000, 0, 2, 0);
                    TASK.TASK_LOOK_AT_ENTITY(other, arthur, 2000, 0, 2, 0);
                }
            }
            catch (Exception ex)
            {
                if (_lipsFail++ == 0) CoopScript.Log("speech mouths failed: " + ex.Message);
            }
        }

        void Face(int ped)
        {
            if (ped == 0) return;
            PED._REQUEST_PED_FACIAL_MOOD_THIS_FRAME(ped, (uint)_mood, 6);
            try { PED.SET_FACIAL_IDLE_ANIM_OVERRIDE(ped, "mood_talking_normal", "face_human@gen_male@base"); }
            catch (Exception) { }
        }

        void ClearFace()
        {
            if (_faceArthur == 0 && _faceOther == 0) return;
            try
            {
                if (_faceArthur != 0 && ENTITY.DOES_ENTITY_EXIST(_faceArthur)) PED.CLEAR_FACIAL_IDLE_ANIM_OVERRIDE(_faceArthur);
                if (_faceOther != 0 && _faceOther != _faceArthur && ENTITY.DOES_ENTITY_EXIST(_faceOther)) PED.CLEAR_FACIAL_IDLE_ANIM_OVERRIDE(_faceOther);
            }
            catch (Exception) { }
            _faceArthur = 0;
            _faceOther = 0;
        }

        static int Near(PossePlay.Speaker s)
        {
            var at = new RDR2.Math.Vector3(s.X, s.Y, s.Z);
            var list = EntityScan.Peds(new[] { at }, 15f);
            int best = 0;
            float bestD = 15f;
            foreach (int h in list)
            {
                if (h == 0 || !ENTITY.DOES_ENTITY_EXIST(h) || ENTITY.GET_ENTITY_MODEL(h) != s.Model) continue;
                var p = ENTITY.GET_ENTITY_COORDS(h, true, false);
                float dx = p.X - at.X, dy = p.Y - at.Y, dz = p.Z - at.Z;
                float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d < bestD) { bestD = d; best = h; }
            }
            return best;
        }

        void WatchSnap(ServerLink link, int ped)
        {
            if (ped == 0) return;
            var p = Game.Player.Character.Position;
            var here = new Vec3(p.X, p.Y, p.Z);
            if (_last.HasValue && PossePlay.IsReload(Vec3.Distance(_last.Value, here)) && unchecked(Environment.TickCount - _snapAt) >= 0)
            {
                _sendFailAt = 0;
                bool deadNow = ENTITY.IS_ENTITY_DEAD(ped);
                if (HoldForRevive(_gapFail || deadNow)) _gapFail = false;
                else
                {
                    SendFail(link, ped, _gapFail || deadNow);
                    _gapFail = false;
                }
            }
            _last = here;
        }

        // One player down, with someone still up, is a revive. It does not fail her mission.
        bool HoldForRevive(bool wouldFail)
        {
            if (!PartyDown.KeepMission(wouldFail, _partnerUp)) { _missionHeld = false; return false; }
            if (!_missionHeld)
            {
                _missionHeld = true;
                CoopScript.Log("down: a partner is still up; her mission stays");
            }
            return true;
        }

        void SendFail(ServerLink link, int ped, bool failed)
        {
            _snapAt = Environment.TickCount + PossePlay.ReloadHoldMs;
            int handle = ped != 0 ? ped : Game.Player.Character.Handle;
            var p = Game.Player.Character.Position;
            float h = ENTITY.GET_ENTITY_HEADING(handle);
            string line = PossePlay.FailLine(failed, _mission, MissionProbe.Checkpoint, p.X, p.Y, p.Z, h);
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, line);
            _cardUntil = 0;
            _fail = new PossePlay.Fail { Failed = failed, Mission = _mission, Checkpoint = MissionProbe.Checkpoint, X = p.X, Y = p.Y, Z = p.Z, Heading = h };
            _failUntil = Environment.TickCount + PossePlay.ReloadHoldMs;
            CoopScript.Log((failed ? "mission failed" : "checkpoint") + ": guests reload at " + p.X + " " + p.Y);
        }

        void ApplyFail()
        {
            _failPending = false;
            var f = _fail;
            if (f.X == 0f && f.Y == 0f && f.Z == 0f) return;
            var host = new PlayerState { Position = new Vec3(f.X, f.Y, f.Z), Heading = f.Heading };
            MissionParty.MoveTo(host);
            CoopScript.Log("reloaded beside her checkpoint");
        }

        void Begin(string mission)
        {
            _tracking = true;
            _mission = mission;
            _startMs = Environment.TickCount;
            _startCash = MONEY._MONEY_GET_CASH_BALANCE();
            _startHonor = MissionProbe.GInt(HonorTag.Global);
            _startKills = Stats.Get("kills.human");
            _startHeads = Stats.Get("kills.head");
            _sent = null;
            CoopScript.Log("mission card armed: " + mission);
        }

        // player_camp names the two scenes that open the mission-complete card.
        static void CompleteScene()
        {
            if (MissionProbe.InMissionScene || MissionProbe.SceneSettling || MissionProbe.EntityHold
                || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.ReleaseTick)
                return;
            try
            {
                AUDIO.START_AUDIO_SCENE("Mission_Complete_Sounds");
                AUDIO.START_AUDIO_SCENE("Mission_Complete_Enter");
            }
            catch { }
        }

        void Finish(ServerLink link)
        {
            _tracking = false;
            _failHeld = false;
            _waitHost = false;
            _failUntil = 0;
            _failPending = false;
            _decideAt = 0;
            _endAt = 0;
            int seconds = _startMs == 0 ? 0 : Math.Max(0, (Environment.TickCount - _startMs) / 1000);
            int cents = MONEY._MONEY_GET_CASH_BALANCE() - _startCash;
            int honor = MissionProbe.GInt(HonorTag.Global) - _startHonor;
            int kills = Math.Max(0, Stats.Get("kills.human") - _startKills);
            int heads = Math.Max(0, Math.Min(kills, Stats.Get("kills.head") - _startHeads));
            var card = new PossePlay.Recap
            {
                Mission = _mission,
                Seconds = seconds,
                Cents = cents,
                Honor = honor,
                Kills = kills,
                Heads = heads,
                Rank = PossePlay.Rank(seconds, heads),
            };
            _card = card;
            _cardUntil = Environment.TickCount + PossePlay.ShowMs;
            _recapLine = PossePlay.RecapLine(card);
            _recapAgain = Environment.TickCount + 5000;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, _recapLine);
            string stop = PossePlay.Music(_mission, 0, false, true);
            if (stop != null)
            {
                _seq++;
                _sent = stop;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, PossePlay.MusicLine(_seq, stop));
            }
            _seq++;
            _sent = "MP_BH_MISSION_COMPLETE_MUSIC";   // net_fetch
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, PossePlay.MusicLine(_seq, _sent));
            CompleteScene();   // player_camp Mission_Complete_Sounds, Mission_Complete_Enter
            int cheer = RdoFeel.Index("GENERIC_CHEER");   // net_coach_holdup
            if (cheer >= 0) link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rdo " + cheer.ToString());
            CoopScript.Log("mission complete: " + card.Mission + " " + card.Rank + " " + seconds + "s");
        }

        void Talk(ServerLink link, int myPed, long now)
        {
            if (myPed == 0 || ENTITY.IS_ENTITY_DEAD(myPed) || Cutscenes.Playing || MissionProbe.InMissionScene) return;
            if (_greet == 0)
            {
                _greet = MISC.GET_HASH_KEY("INPUT_INTERACT_LOCKON_POS");
                _antag = MISC.GET_HASH_KEY("INPUT_INTERACT_LOCKON_NEG");
                _whistle = MISC.GET_HASH_KEY("INPUT_WHISTLE");
            }
            int which = -1;
            if (_greet != 0 && Pressed(_greet)) which = 0;
            else if (_antag != 0 && Pressed(_antag)) which = 1;
            else if (_whistle != 0 && Pressed(_whistle)) which = 2;
            if (which < 0 || unchecked((int)now - (int)_sayMs) < SayGapMs) return;
            _sayMs = now;
            string line = PossePlay.SayLine(which);
            if (line == null) return;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, line);
            if (which == 0 || which == 1)
            {
                int gesture = EmoteList.Gesture(which == 0 ? "Greet" : "Antagonize");
                if (gesture >= 0) link.SendNotice(Protocol.Broadcast, NoticeKind.Emote, EmoteList.Line(gesture));
            }
            CoopScript.Log(which == 2 ? "whistle sent" : "voice sent: " + PossePlay.Talk[which]);
        }

        static bool Pressed(uint control) =>
            PAD.IS_CONTROL_JUST_PRESSED(0, control) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, control);

        static void Play(int ped, int which)
        {
            if (which == 2)
            {
                TASK.TASK_WHISTLE_ANIM(ped, 0, 0);   // WHISTLE_MAIN. The line is rdo 14 or 16.
                return;
            }
            if (which == 0 || which == 1) return;   // the line is an rdo cue (net_fetch, beat_moonshine_camp)
            if (which < 0 || which >= PossePlay.Talk.Length) return;
            Speak(ped, PossePlay.Talk[which]);
        }

        // ScriptedSpeechParams is 8 slots of 8 bytes (0x40). The line is read during the call.
        static unsafe void Speak(int ped, string line)
        {
            if (ped == 0 || string.IsNullOrEmpty(line)) return;
            if (!AUDIO.DOES_CONTEXT_EXIST_FOR_THIS_PED(ped, line, false)) return;
            IntPtr a = Marshal.StringToHGlobalAnsi(line);
            try
            {
                ulong* p = stackalloc ulong[8];
                p[0] = (ulong)a.ToInt64();
                p[1] = 0;
                p[2] = 1;
                p[3] = MISC.GET_HASH_KEY("SPEECH_PARAMS_FORCE");
                p[4] = 0;
                p[5] = 1;
                p[6] = 1;
                p[7] = 1;
                AUDIO.PLAY_PED_AMBIENT_SPEECH_NATIVE(ped, p);
            }
            finally { Marshal.FreeHGlobal(a); }
        }

        void DrawCard()
        {
            var c = _card;
            GRAPHICS.DRAW_RECT(0.5f, 0.20f, 0.40f, 0.15f, 6, 5, 4, 188, false, false);
            GRAPHICS.DRAW_RECT(0.5f, 0.128f, 0.40f, 0.0025f, 229, 184, 75, 220, false, false);
            string head = "MISSION COMPLETE";
            Ui.Text(head, Ui.Mid(0.5f, head, 0.22f), 0.138f, 0.22f, Gold, Ui.TitleFont);
            string name = (string.IsNullOrEmpty(c.Mission) ? "STORY" : c.Mission) + "   " + c.Rank;
            Ui.Text(name, Ui.Mid(0.5f, name, 0.20f), 0.168f, 0.20f, Paper, Ui.TitleFont);
            int s = c.Seconds < 0 ? 0 : c.Seconds;
            string clock = (s / 60).ToString() + ":" + (s % 60).ToString("00");
            string money = (c.Cents < 0 ? "-$" : "$") + (Math.Abs(c.Cents) / 100.0).ToString("0.00");
            string honor = (c.Honor > 0 ? "+" : "") + c.Honor.ToString();
            string row = clock + "    " + money + "    HONOR " + honor;
            Ui.Text(row, Ui.Mid(0.5f, row, 0.18f), 0.198f, 0.18f, Paper, Ui.TitleFont);
            string shots = c.Kills.ToString() + " KILLS    " + c.Heads.ToString() + " HEADSHOTS";
            Ui.Text(shots, Ui.Mid(0.5f, shots, 0.18f), 0.224f, 0.18f, Gold, Ui.TitleFont);
        }

        // Queued on whatever tick the line arrived, including the quiet one.
        // Spoken only on a full tick, after the holds. Her frames stay if this game has no cue.
        void DrainCue(ServerLink link, IDictionary<byte, Puppet> puppets, SpeechTap speech)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || Cutscenes.Playing)
            {
                if (_hearStarted) StopHeard();
                return;
            }
            PumpConvo(link, puppets);
            if (!_cueQueued) return;
            _cueQueued = false;
            if (unchecked(Environment.TickCount - _cueAt) > 8000) return;
            if (!string.IsNullOrEmpty(_cue.Root))
            {
                NoteConvo(_cue.Root, _cue.LineIndex);
                return;
            }
            if (_cue.LineId == 0 || string.IsNullOrEmpty(_cue.Text) || _gaveUp.Contains(_cue.LineId)) return;
            int ped = 0;
            if (puppets != null && puppets.TryGetValue(link.HostId, out var hp) && hp.Exists) ped = hp.Handle;
            if (ped == 0 || ENTITY.IS_ENTITY_DEAD(ped)) return;
            bool ok = false;
            try { ok = AUDIO.DOES_CONTEXT_EXIST_FOR_THIS_PED(ped, _cue.Text, false); }
            catch (Exception) { ok = false; }
            if (!ok)
            {
                if (_gaveUp.Add(_cue.LineId))
                    CoopScript.Log("speech: line " + _cue.LineId.ToString("X8") + " uses her frames");
                return;
            }
            Speak(ped, _cue.Text);
            if (speech != null) speech.PreferLocal(5000);
            CoopScript.Log("speech: local cue " + _cue.LineId.ToString("X8"));
        }

        // Called while the rest of the tick is held. No game natives: the frame a
        // story script starts or stops is what closed both games.
        public void Hold(ServerLink link, int _)
        {
            if (link == null) return;
            if (link.IAmHost && _dlgOpen) EndDlg(link);
            if (link.IAmHost && _tracking && MissionProbe.RunningName == null && !_failHeld && _decideAt == 0)
            {
                _decideAt = Environment.TickCount + PossePlay.EndDecideMs;
                if (_endAt == 0) _endAt = Environment.TickCount;
                CoopScript.Log("mission script stopped: waiting to see if it reloads");
            }
            if (_waitHost && !Cutscenes.Playing && !MissionProbe.InMissionScene) DrawFail();
        }

        void DrawFail()
        {
            if (Cutscenes.Playing || MissionProbe.InMissionScene) return;
            var f = _fail;
            bool fail = f.Failed;
            GRAPHICS.DRAW_RECT(0.5f, 0.20f, 0.46f, fail ? 0.145f : 0.11f, 28, 8, 6, 200, false, false);
            GRAPHICS.DRAW_RECT(0.5f, fail ? 0.131f : 0.148f, 0.46f, 0.0025f, 196, 96, 84, 230, false, false);
            string head = fail ? "MISSION FAILED" : "CHECKPOINT";
            Ui.Text(head, Ui.Mid(0.5f, head, 0.24f), fail ? 0.142f : 0.158f, 0.24f, Color.FromArgb(235, 242, 220, 200), Ui.TitleFont);
            string sub = fail ? "WAIT FOR THE HOST" : "RELOADING TOGETHER";
            Ui.Text(sub, Ui.Mid(0.5f, sub, 0.18f), fail ? 0.176f : 0.192f, 0.18f, Paper, Ui.TitleFont);
            if (!fail) return;
            string row = "retry the checkpoint or restart the mission";
            Ui.Text(row, Ui.Mid(0.5f, row, 0.16f), 0.206f, 0.16f, Gold, Ui.TitleFont);
        }
    }
}
