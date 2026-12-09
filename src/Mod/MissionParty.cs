// Mission party: on by default (the author, 25 Oct: "you are in one by default"). The host's
// game starts it as soon as a second player is on the server, and everyone who joins is in;
// the host can switch it off and on from the co-op menu (F10 twice). Members
// are kept with the host: their screen goes black while the host is in a cutscene or a faded
// transition (drawn by the mod with a line saying why, bug #23: the game's own fade hid any text), and they are put next to the host when it ends or whenever the host ends up far
// away (fast travel, mission skips). A member who is far from the host when that would happen
// is asked first (FollowPrompt: 30 s, N stays put for 5 minutes, Y goes now); one close by is
// in the host's world already and just follows. The mission itself only runs in the host's
// game; members take part through the copied NPCs and vehicles.
using System;
using System.Collections.Generic;
using System.Drawing;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionParty
    {
        enum Mode { None, Hosting, Member }

        const float FarDistance = Authority.LeaveRadius;   // past this we're out of the host's world anyway
        const int MaxRewardCents = 50000;   // one payment: no story mission pays more than $500 at once

        Mode _mode;
        uint _partyId;
        byte _host;
        readonly HashSet<byte> _members = new HashSet<byte>();
        long _lastSay;
        bool _hostOff;         // the host switched the party off: don't start it again until they switch it on
        readonly FollowPrompt _prompt = new FollowPrompt();
        bool _hidden;          // our screen is faded and we are frozen for the host's cutscene
        bool _require, _hostWasScene, _sawRelease;
        int _lastCash = -1;
        readonly Random _rng = new Random();
        bool _rejoin;          // our last session ended while we were in a party: the next invite is a reconnect
        bool _sawHostFade;
        Vec3 _fadeFrom;
        bool _travelDue;       // the host's fade landed far away: bring us once, after it ends

        public bool IsMember => _mode == Mode.Member;
        public bool Near { get; private set; }   // a member within reach of the host (not asked to come over first)
        public bool IsHosting => _mode == Mode.Hosting;
        public bool MayStartMission { get; private set; } = true;   // two players: false until both have readied
        readonly MissionReady _ready = new MissionReady();
        readonly List<byte> _roster = new List<byte>();
        bool _wasStory;
        long _readySay;
        /// <summary>Who's in (host side): companion play assigns each of them a mission ped.</summary>
        public IReadOnlyCollection<byte> Members => _members;
        public string Status => _mode == Mode.Hosting ? $"mission party on ({_members.Count} with you)"
                              : _mode == Mode.Member ? (_prompt.Asking ? "asked to go to the host (Y/N)" : "in the host's mission party")
                              : _hostOff ? "mission party off" : "no mission party";

        // Host (co-op menu, F10 twice): switches the party off (nobody follows you) or back on.
        public void Toggle(ServerLink link)
        {
            if (!link.IAmHost) { Say("Co-op: only the host starts missions"); return; }
            if (_mode == Mode.Hosting) { _hostOff = true; End(link, "mission party off: nobody follows you now"); }
            else { _hostOff = false; Start(link, false); }
        }

        void Start(ServerLink link, bool auto)
        {
            _mode = Mode.Hosting;
            _rejoin = false;
            _lastCash = MONEY._MONEY_GET_CASH_BALANCE();
            Money.Given = 0;   // what the mod paid before the party is in _lastCash already
            _partyId = (uint)_rng.Next(1, int.MaxValue);
            _members.Clear();
            link.SendParty(new PartyMsg { Kind = PartyKind.Invite, PartyId = _partyId });
            Say(auto ? "Co-op: mission party on - everyone follows you into missions (switch it off from the co-op menu, F10 twice)"
                     : "Co-op: mission party on - everyone follows you into missions");
            CoopScript.Log($"party {_partyId}: on{(auto ? " (a second player is here)" : "")}");
        }

        void End(ServerLink link, string why)
        {
            if (_mode == Mode.Hosting) link.SendParty(new PartyMsg { Kind = PartyKind.End, PartyId = _partyId });
            Leave();
            _mode = Mode.None;
            Say("Co-op: " + why);
        }

        // Y/N while "going to the host in N s" is on screen.
        public void OnKey(System.Windows.Forms.Keys key, ServerLink link)
        {
            if (key == System.Windows.Forms.Keys.Y && _roster.Count > 1 && !MayStartMission)
            {
                SendReady(link);
                return;
            }
            if (_mode != Mode.Member) return;
            if (key == System.Windows.Forms.Keys.N && _prompt.Decline(Environment.TickCount))
            {
                link.SendParty(new PartyMsg { Kind = PartyKind.Decline, PartyId = _partyId });
                Say($"Co-op: staying here; you're asked again in {FollowPrompt.StayMs / 60000} minutes (or when {link.NameOf(_host)} is far again)");
            }
            else if (key == System.Windows.Forms.Keys.Y && _prompt.Accept()) _goNow = true;
        }
        bool _goNow;

        // Host: the roster changed. Drop anyone who left, then invite again so a guest who
        // reconnected (new id, membership cleared) is put back in this same party. Amount is
        // 1 while a story mission is on, so they hear that with the invite.
        public void OnRoster(ServerLink link)
        {
            if (_mode != Mode.Hosting) return;
            var roster = new HashSet<byte>();
            foreach (var e in link.Roster) roster.Add(e.Id);
            var keep = PartyResume.StillHere(_members, roster, link.MyId);
            bool fewer = keep.Count != _members.Count;
            _members.Clear();
            foreach (var id in keep) _members.Add(id);
            bool mission = MissionProbe.StoryMission;
            link.SendParty(new PartyMsg { Kind = PartyKind.Invite, PartyId = _partyId, Amount = mission ? 1 : 0 });
            CoopScript.Log($"party {_partyId}: resync: {keep.Count} still with you, invite sent again" +
                           (fewer ? " (someone had left)" : "") + (mission ? " (a story mission is on)" : ""));
        }

        public void OnMessage(byte from, PartyMsg m, ServerLink link)
        {
            switch (m.Kind)
            {
                case PartyKind.Invite when from == link.HostId:
                    CoopScript.Log($"party {m.PartyId}: invited by {link.NameOf(from)}");
                    if (!PartyResume.AcceptInvite(_mode == Mode.Member, _partyId, m.PartyId)) break;   // already in this one
                    bool again = _rejoin;
                    _rejoin = false;
                    _mode = Mode.Member;   // in by default: the prompt asks before any move while far away
                    _partyId = m.PartyId;
                    _host = from;
                    _prompt.Reset();
                    link.SendParty(new PartyMsg { Kind = PartyKind.Accept, PartyId = _partyId });
                    if (again)
                    {
                        CoopScript.Log($"party {m.PartyId}: resync: back in the mission party" + (m.Amount != 0 ? " (a story mission is on)" : ""));
                        Say($"Co-op: back in {link.NameOf(from)}'s mission party" + (m.Amount != 0 ? " (a story mission is on)" : ""));
                    }
                    else Say($"Co-op: you're in {link.NameOf(from)}'s mission party (you're asked before being moved to them from far away)");
                    break;
                case PartyKind.Accept when _mode == Mode.Hosting && m.PartyId == _partyId:
                    _members.Add(from);
                    link.SendParty(new PartyMsg { Kind = PartyKind.Members, PartyId = _partyId, Members = new List<byte>(_members) });
                    Say($"Co-op: {link.NameOf(from)} joined the mission");
                    break;
                case PartyKind.Decline when _mode == Mode.Hosting && m.PartyId == _partyId:
                    Say($"Co-op: {link.NameOf(from)} stays where they are for now");
                    break;
                case PartyKind.Reward when _mode == Mode.Member && from == _host && m.PartyId == _partyId && m.Amount > 0:
                    int amount = Math.Min(m.Amount, MaxRewardCents);
                    if ((long)MONEY._MONEY_GET_CASH_BALANCE() + amount > int.MaxValue / 2) break;   // never near an overflow
                    MONEY._MONEY_INCREMENT_CASH_BALANCE(amount, MISC.GET_HASH_KEY("ADD_REASON_DEFAULT"));
                    Say($"Co-op: mission money shared: +${amount / 100.0:0.00}");
                    CoopScript.Log($"party {_partyId}: received ${amount / 100.0:0.00}");
                    break;
                case PartyKind.End when from == _host && m.PartyId == _partyId:
                    Leave();
                    _mode = Mode.None;
                    Say($"Co-op: {link.NameOf(from)} ended the mission party");
                    break;
                case PartyKind.Ready:
                    if (_partyId != 0 && m.PartyId != 0 && m.PartyId != _partyId) break;
                    if (from == 0 || from == link.MyId) break;
                    if (!_ready.Mark(from)) break;
                    RefreshReady();
                    CoopScript.Log(MayStartMission ? $"mission ready: {link.NameOf(from)} too; both ready" : $"mission ready: {link.NameOf(from)}");
                    if (MayStartMission) Say("Co-op: both ready. The mission can start.");
                    break;
            }
        }

        void SendReady(ServerLink link)
        {
            if (link.MyId == 0 || _ready.Has(link.MyId)) return;
            _ready.Mark(link.MyId);
            RefreshReady();
            link.SendParty(new PartyMsg { Kind = PartyKind.Ready, PartyId = _partyId });
            Say(MayStartMission ? "Co-op: both ready. The mission can start." : "Co-op: you're ready. The mission waits for them.");
            CoopScript.Log(MayStartMission ? "mission ready: both" : "mission ready: us");
        }

        // The ready-up gate is off. It held a mission that had already started and
        // printed "the mission waits for them" over the objective. A mission plays
        // as soon as the host is in it.
        void RefreshReady() => MayStartMission = true;

        void NoteReady(ServerLink link, bool story, long now)
        {
            if (!story && _wasStory) _ready.Reset();   // the next mission asks again
            _wasStory = story;
            _roster.Clear();
            foreach (var e in link.Roster) if (e.Id != 0 && !_roster.Contains(e.Id)) _roster.Add(e.Id);
            if (link.MyId != 0 && !_roster.Contains(link.MyId)) _roster.Add(link.MyId);
            RefreshReady();
            // Free roam has no mission to join. The line stays off so it does not
            // take Y from the teleport countdown while their world is loading.
            if (!story || MayStartMission || _roster.Count <= 1) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            if (now - _readySay < 4000) return;
            _readySay = now;
            Say(_ready.Has(link.MyId)
                ? "Co-op: you're ready. The mission waits for them."
                : "Co-op: press Y when you're ready. The mission waits until both of you are.");
        }

        // hostState: the host's latest state (null if we have none yet).
        // guestDown: this player is down, so a travel bring waits until they are up.
        public void Tick(ServerLink link, PlayerState? hostState, long now, bool guestDown = false)
        {
            if (HostWorld.Swapping) return;   // the host's story is being swapped in: the screen and the player are the restore's
            if (HostWorld.Settling)
            {
                // The load places them once, after the game's spawn has stopped walking.
                // A fade on the host's first packet used to move them before that, and again after.
                if (_hidden) Show();
                _travelDue = false;
                _prompt.Tick(false, now);
                return;
            }
            bool story = MissionProbe.StoryMission || (hostState.HasValue && (hostState.Value.Flags & StateFlags.InMission) != 0);
            NoteReady(link, story, now);
            if (_mode == Mode.Hosting)
            {
                if (!link.IAmHost) { End(link, "you're no longer the host"); return; }
                if (MissionProbe.InMissionScene || Cutscenes.Playing) return;
                // Money the host makes in a story mission goes to every member too (not free-roam cash: the party is always on).
                // Not what the mod paid us (gifts, a gift back, the mod's tables): a Give the balance doesn't show yet counts next tick
                // (shortcut: cash spent in the same tick as a Give stays counted as mod money, so that much mission money isn't shared).
                int cash = MONEY._MONEY_GET_CASH_BALANCE(), rise = cash - _lastCash, share = rise - Money.Given;
                Money.Given = Math.Max(0, Money.Given - Math.Max(0, rise));
                if (_lastCash >= 0 && share > 0 && _members.Count > 0 && !Activities.Busy && MissionProbe.StoryMission)   // card winnings (the game's tables or the mod's) aren't mission money
                {
                    link.SendParty(new PartyMsg { Kind = PartyKind.Reward, PartyId = _partyId, Amount = share });
                    CoopScript.Log($"party {_partyId}: shared ${share / 100.0:0.00}");
                }
                _lastCash = cash;
                return;   // this game is the host: a guest's travel does not move it
            }
            if (link.IAmHost)
            {
                if (_mode == Mode.None && !_hostOff && link.Roster.Count > 1) Start(link, true);   // on by default once someone else is here
                if (_mode != Mode.Hosting && _mode != Mode.None) { Leave(); _mode = Mode.None; }
                return;
            }

            if (_mode != Mode.Member || hostState == null) return;
            if (link.HostId != _host) { Leave(); _mode = Mode.None; return; }
            if (Activities.Busy) { Show(); _prompt.Tick(false, now); return; }   // in a mini-game or activity: no fades or moves till it's over

            var host = hostState.Value;
            // A host who's down or dead isn't in a cutscene, whatever their screen shows: we stay free to revive them.
            bool hostHidden = (host.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0 && (host.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0;
            bool hostFaded = (host.Flags & StateFlags.ScreenFaded) != 0 && (host.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0;
            if (hostFaded && !_sawHostFade) _fadeFrom = host.Position;
            if (PossePlay.HostArrived(_sawHostFade, hostFaded, Vec3.Distance(_fadeFrom, host.Position))) _travelDue = true;
            _sawHostFade = hostFaded;
            var me = Game.Player.Character;
            var here = Cutscenes.KeepPlace ? Cutscenes.KeptPlace : me.Position;
            bool far = here.DistanceTo(CoopScript.ToGame(host.Position)) > FarDistance;
            Near = !far;
            NoteScene(host, now);

            // Far from the host and about to be faded out or moved: ask first. Close by, we're in their world already.
            // During her mission the timer does not drag them. Y still goes. Nothing restarts the mission.
            // Both have to be ready before that mission fetches anyone. While that question is up, or while
            // their world is still on the way, this countdown stays off: Y belongs to the mission, and the
            // load already brings us over.
            bool heldBack = story && !MayStartMission;
            bool wanted = far && !_hidden && !_require && !heldBack && !HostWorld.Taking;
            bool go = _prompt.Tick(wanted, now, !story) || (_goNow && wanted && !heldBack);
            _goNow = false;
            if (wanted && !go && !_travelDue)
            {
                if (heldBack) return;   // Y readies them; the mission is not fetched yet
                if (_prompt.Asking && now - _lastSay > 2500)   // keep the question on screen: other subtitles would replace it
                {
                    _lastSay = now;
                    if (story)
                        Say($"Co-op: {link.NameOf(_host)} is far. Press Y to go to them. Staying does not restart the mission.");
                    else
                        Say($"Co-op: going to {link.NameOf(_host)} in {_prompt.SecondsLeft(now)} s - press N to stay here, Y to go now");
                }
                return;
            }

            bool hostDown = (host.Flags & (StateFlags.Downed | StateFlags.Dead)) != 0;
            bool hostMission = (host.Flags & StateFlags.InMission) != 0;
            if (PossePlay.GuestHolds(hostFaded, (host.Flags & StateFlags.InCutscene) != 0 && !hostDown, hostMission, hostDown, Cutscenes.Released))
            {
                Hide();
                if (Cutscenes.Playing) return;   // the host's cutscene plays here too (Cutscenes.cs): no black screen
                DrawWaiting(link.NameOf(_host), (host.Flags & StateFlags.InCutscene) != 0);
                return;
            }
            if (_hidden)
            {
                // The cutscene or transition is over: join the host, then show.
                // Not until both have readied: the mission does not fetch them early.
                // A fast travel waits while this player is down.
                bool waitTravel = _travelDue && (guestDown || TravelHeld());
                var back = Cutscenes.KeepPlace ? Cutscenes.KeptPlace : me.Position;
                if (!heldBack && !waitTravel && !HostWorld.Taking && back.DistanceTo(CoopScript.ToGame(host.Position)) > 20f && !SnowBlocked(host))
                {
                    if (MoveTo(host, link)) _travelDue = false;
                }
                Show();
                return;
            }
            if (RequireAfterScene(host, me, link, now)) return;
            if (_travelDue && !hostHidden && !HostWorld.Taking)
            {
                // After the host has arrived. Not during the fade, a hold, or the release tick.
                if (TravelHeld()) return;
                if (guestDown) return;
                if (SnowBlocked(host)) { _travelDue = false; return; }
                if (MoveTo(host, link))
                {
                    _travelDue = false;
                    Say($"Co-op: {link.NameOf(_host)} travelled. You're with them.");
                }
                return;
            }
            if (heldBack) return;
            if (far && !HostWorld.Taking && !SnowBlocked(host))
            {
                CAM.DO_SCREEN_FADE_OUT(300);
                for (int i = 0; i < 20 && !CAM.IS_SCREEN_FADED_OUT(); i++) Script.Yield();
                MoveTo(host, link);
                CAM.DO_SCREEN_FADE_IN(800);
                Say($"Co-op: brought you back to {link.NameOf(_host)}");
            }
        }

        static bool TravelHeld() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;

        void Hide()
        {
            if (_hidden) return;
            _hidden = true;
            var me = Game.Player.Character;
            ENTITY.FREEZE_ENTITY_POSITION(me.Handle, true);   // the black screen is drawn each tick (DrawWaiting), not the game's fade
            CoopScript.Log("mission party: host in a cutscene or loading: screen black with a message, us frozen");
            ENTITY.SET_ENTITY_INVINCIBLE(me.Handle, true);
            PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, false, 0, false);
        }

        void Show()
        {
            if (!_hidden) return;
            _hidden = false;
            var me = Game.Player.Character;
            ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
            ENTITY.SET_ENTITY_INVINCIBLE(me.Handle, false);
            PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, true, 0, false);
            CAM.DO_SCREEN_FADE_IN(800);   // only does anything if the game itself faded us meanwhile
            CoopScript.Log("mission party: the host's cutscene or loading is over: screen back, us free");
        }

        // Our own black screen with a line on top, every tick while hidden: the game's screen fade
        // covers script text, so players saw plain black and thought the game had hung.
        static void DrawWaiting(string host, bool cutscene)
        {
            GRAPHICS.DRAW_RECT(0.5f, 0.5f, 1f, 1f, 0, 0, 0, 255, true, false);
            string who = string.IsNullOrEmpty(host) ? "She" : host;
            string line = cutscene ? who + " is in a cutscene." : who + " is loading.";
            const string next = "You'll join them when it ends.";
            Ui.Text(line, 0.5f - line.Length * 0.00875f * 0.55f, 0.45f, 0.55f, Color.FromArgb(255, 235, 225, 200));
            Ui.Text(next, 0.5f - next.Length * 0.00875f * 0.4f, 0.5f, 0.4f, Color.FromArgb(220, 200, 190, 170));
        }

        // reconnect: the session dropped (not the host ending the party). Membership is cleared so the
        // host's next invite, same party id and all, is accepted and puts us back in.
        public void Leave(bool reconnect = false)
        {
            if (reconnect && _mode != Mode.None) _rejoin = true;
            Show();
            _members.Clear();
            _prompt.Reset();
            _require = false;
            _hostWasScene = false;
            _sawRelease = false;
            if (!reconnect) return;
            _mode = Mode.None;
            _partyId = 0;
            _host = 0;
        }

        void NoteScene(PlayerState host, long now)
        {
            bool scene = (host.Flags & StateFlags.InCutscene) != 0;
            if (Cutscenes.Released && !_sawRelease) _require = true;
            _sawRelease = Cutscenes.Released;
            if (_hostWasScene && !scene) _require = true;
            _hostWasScene = scene;
        }

        // The scene ended. They keep walking. A checkpoint still shares her position.
        // This does not restart the mission to fetch someone.
        bool RequireAfterScene(PlayerState host, Ped me, ServerLink link, long now)
        {
            NoteScene(host, now);
            if (!_require || (host.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0) return false;
            _require = false;
            CoopScript.Log("mission: cutscene over; they walk, the mission stays");
            return false;
        }

        // Beside the host, on the ground, clear of their horse and of a fail
        // volume sitting on their feet. A spot that never loads leaves the
        // guest where they are. It does not fail the mission.
        internal static bool MoveTo(PlayerState host, ServerLink link = null)
        {
            var me = Game.Player.Character;
            if (me == null || !me.Exists()) return false;
            double r = host.Heading * Math.PI / 180.0;
            var at = CoopScript.ToGame(host.Position) + new Vector3((float)Math.Cos(r) * PossePlay.BesideMetres, (float)Math.Sin(r) * PossePlay.BesideMetres, 0f);
            int mover = RideDouble.Mover(me);
            STREAMING.REQUEST_COLLISION_AT_COORD(at);
            for (int i = 0; i < 60 && !ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover); i++) Script.Yield();
            if (!ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover))
            {
                CoopScript.Log("party: could not bring them in");
                if (link != null && !link.IAmHost) link.SendNotice(link.HostId, NoticeKind.Chat, "could not bring them in");
                return false;
            }
            ENTITY.SET_ENTITY_COORDS(mover, at, false, false, false, false);
            CoopScript.Log($"party: on the ground beside the host at {at}");
            return true;
        }

        bool _snowSaid;
        bool SnowBlocked(PlayerState host)
        {
            if (!StoryBeat.Blocked(MissionProbe.RunningName, MissionAssist.FeedScript, host.Position)) return false;
            if (!_snowSaid)
            {
                _snowSaid = true;
                Say("Co-op: Chapter 1 can't take a second player. Load Chapter 2.");
                CoopScript.Log("chapter 1: not moving a second player into the snow");
            }
            return true;
        }

        static void Say(string text) { CoopScript.Say(text); }
    }
}
