// Story-mode co-op for up to 4 players through a relay server (server/relay.py,
// or the one built into this mod: BuiltInServer).
// Every game runs the area around its own player; when players are close, one
// game runs the shared area (the host's if the host is there, so its story and
// enRage world are the one you share) and the others show copies of its NPCs.
// Each player sees the others as puppets; hits go to the game that owns the NPC
// or, for NPC hits on a player, to that player.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;
using LinkState = RDR2Coop.Net.LinkState;
using Appearance = RDR2Coop.Net.Appearance;
using Screen = RDR2.UI.Screen;

namespace RDR2Coop.Mod
{
    public class CoopScript : Script
    {
        sealed class Remote
        {
            public Interpolator Interp;
            public Puppet Puppet;
            public int FarBlip;            // their marker while too far for a puppet
            public int HeatBlip;           // a mark while the law is on them
            public int SkinBlip;           // a mark while they are skinning
            public long FarBlipMs;
            public bool FarMission;        // friendly-objective modifier is on that blip
            public PlayerState Last;
            public bool HasLast;
            public long HeardMs;           // their last position's arrival: silent too long = away (paused)
            public long LastDriveMs;
            public Appearance Look;
            public long LookAppliedMs = long.MinValue / 2;   // "long ago": now - long.MinValue overflows to a negative and the clothes never went on
            public bool HasLook;
            public uint AppliedLook;
            public int AppliedTags;
            public uint AppliedWeapon;     // the weapon their puppet holds
            public uint AppliedOffhand;    // the left-hand gun, 0 = one gun
            public long WeaponTryMs, WeaponWaitSince = -1;
            public long LassoSince;
            public uint LoggedWeapon;      // diagnostics (0.9.0): said once per weapon and once for aiming
            public bool LoggedAim;
            public Appearance MountLook;   // their own horse's look (saddle, coat...)
            public bool HasMountLook;
            public uint AppliedMountLook;
            public long MountLookMs = long.MinValue / 2;
            public uint AppliedMountOutfit;
            public int AppliedMountHorse;
            public long BindSince;
            public bool BindSaid, QuietSaid, DeadSaid;
            public int Fire;
            public Vec3 Anchor;
            public long AnchorMs;
            public bool HasAnchor, WildSaid;
        }

        const int StaleWorldMs = 3000;    // bubbles: a linked game's world older than this is dropped
        const float PuppetRange = 400f;   // further than this: no puppet (the area isn't loaded)
        const ushort MountLookId = 0;     // EntityLook id meaning "the sender's own horse" (NPC ids start at 1)
        // The online room list (list-server/). ListServer= in the ini overrides; "off" turns it off.
        const string DefaultListServer = ListAddress.Primary;   // workers.dev as the fallback (ListAddress)

        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Dictionary<byte, Remote> _remotes = new Dictionary<byte, Remote>();
        ServerLink _link;
        BuiltInServer _builtIn;
        ServerBrowser _browser;
        Updater _updater;
        Keys _browserKey;          // None: the status key pressed twice opens the browser
        int _lastStatusKey;
        string _iniPath, _name = "", _password = "";
        LogSender _logs;   // beta builds: opt-in log uploads (Net/LogShare.cs)
        bool _preferHost;
        // Our own server's settings, kept for "Host your own game here" after joining someone else's.
        int _hostPort;
        string _hostPassword = "", _roomName = "", _listServer = "";
        bool _upnpOn, _public;
        OwnedWorld _owned;
        MirrorWorld _mirror;
        // Bubbles ([Gameplay] Bubbles, src/Net/Bubbles.cs): one mirror per linked player, our own world always on.
        readonly Dictionary<byte, MirrorWorld> _bubbleMirrors = new Dictionary<byte, MirrorWorld>();
        readonly Dictionary<byte, MirrorWorld> _guestLaw = new Dictionary<byte, MirrorWorld>();
        readonly HashSet<byte> _linked = new HashSet<byte>();
        bool _bubbleMode;
        readonly DoublesSync _doubles = new DoublesSync();
        readonly BubbleCrowd _crowd = new BubbleCrowd();
        byte _owner;                 // whose game runs our area (our own id when ours)
        byte _rosterHost;
        bool _menuLater, _menuWaitSaid, _notSendingSaid, _shopOpen, _atDoor, _atBox, _wasDrinking, _wasEating, _wasSmoke, _wasGuitar, _fuse, _rope, _eye;
        Vector3 _doorPos;
        float _doorHeading;
        uint _drink, _eat, _smoke, _guitar, _crouchInspect;
        long _reloadFrom;
        int _reloadFor;
        string _status = "";
        int _callAt;
        string _callWhere = "";
        bool _noAnswerSaid;
        string _lastRoomName;
        Dictionary<string, string> _saveOnJoin;
        bool Calling() => _link != null && _link.State != LinkState.Connected && _callAt != 0 && !_noAnswerSaid
            && unchecked(Environment.TickCount - _callAt) < 15000;
        uint _appearAs;
        Keys _teleportKey, _statusKey, _spawnWagonKey, _spawnTrainKey, _partyKey, _clockKey, _pokerFoldKey, _pokerDeckKey, _pokerAwayKey;
        int _clockHour = 13;
        readonly MissionParty _party = new MissionParty();
        readonly DownState _down = new DownState();
        readonly RideDouble _ride = new RideDouble();   // sitting behind a partner on their horse
        readonly RdoFeel _feel = new RdoFeel();          // lines the RDO scripts name, on the other screen
        readonly TableGames _tables = new TableGames();   // poker, blackjack...: co-op stands back while we play
        Keys _reviveKey, _travelKey, _nemesisKey;
        readonly CutsceneTest _cutsceneTest = new CutsceneTest();
        readonly SoftsaveProbe _softsave = new SoftsaveProbe();
        readonly Cutscenes _cutscenes = new Cutscenes();
        readonly MissionDialogue _dialogue = new MissionDialogue();
        readonly MissionRoles _missionRoles = new MissionRoles();
        readonly DialogueListener _dialogueLog = new DialogueListener();
        readonly Achievements _achievements = new Achievements();
        HostWorld _hostWorld;
        bool _travelPending, _teleportPending, _wildSent;
        Vector3 _teleportAt;
        string _teleportName = "";
        long _rejectSince;
        Vec3 _rejectAt;
        readonly MissionProbe _missionProbe = new MissionProbe();
        MissionRecorder _missionRec;   // beta logs on: the memory of game scripts that start while we play, for mapping them (Net/MissionTape.cs)
        readonly MissionBlock _missionBlock = new MissionBlock();
        readonly MissionAssist _assist = new MissionAssist();
        readonly PosseSync _posse = new PosseSync();
        readonly PosseJobs _jobs = new PosseJobs();
        readonly PosseCombat _combat = new PosseCombat();
        readonly PosseHud _hud = new PosseHud();
        readonly PosseLoot _loot = new PosseLoot();
        readonly PosseTravel _travel = new PosseTravel();
        readonly TeamSupport _support = new TeamSupport();
        readonly Campfires _campfires = new Campfires();
        readonly HorseStow _horseStow = new HorseStow();
        bool _inviteShown;
        bool _rideFrame;
        readonly SpeechTap _speech = new SpeechTap();
        readonly MissionCompanion _companions = new MissionCompanion();   // guests play the mission's companions on the host's screen
        readonly Chat _chat = new Chat();
        readonly EnrageLink _enrage = new EnrageLink();   // run from the tick: waiting inside a key handler isn't safe
        readonly EnvSync _env = new EnvSync();
        readonly PartyList _partyList = new PartyList();
        readonly Scoreboard _scoreboard = new Scoreboard();   // the session's kills, downs, revives, winnings, contest wins
        readonly Contests _contests = new Contests();   // races, duels, shooting, hunting: the mod's contests
        readonly Spectator _spectate = new Spectator();   // watching a partner while we're down or dead
        readonly Pings _pings = new Pings(); readonly MoneyGifts _gifts = new MoneyGifts();   // "look here" pings, giving a partner money
        readonly EmoteMenu _emotes = new EmoteMenu();   // wave, point, laugh...: partners see them
        readonly Tables _modTables = new Tables();   // the mod's own card and dice tables (poker, blackjack...)
        readonly GamePoker _gamePoker = new GamePoker();   // guests in card players' seats at the game's own poker
        readonly Waypoints _waypoints = new Waypoints();
        readonly Explosions _explosions = new Explosions();
        readonly LawSync _law = new LawSync();
        readonly DoorSync _doors = new DoorSync();
        long _lastMountCheck, _lastMountSent;
        uint _mountSig;
        Vector3 _travelTo;
        string _travelName = "";
        long _lastRevivePrompt;
        bool _enrageNoticeShown;
        long _lastLookCheck;
        int _lookPieces;
        bool _carriedGun;
        uint _unarmed;
        readonly LookSender _lookSender = new LookSender();
        int _sendEveryMs = 33, _smoothingMs = 70;
        uint _seq;
        long _lastSendMs, _lastTickMs;
        PlayerState _sentState;
        bool _haveState;
        long _drunkMs, _wantedMs;
        byte _drunkByte, _wantedShown;
        int _wantedMirrored = -1;
        bool _drunkOn;

        public CoopScript()
        {
            Interval = 0;
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;

            Log($"RDR2 Co-op {BuildInfo.Version} (protocol {Protocol.Version}), ScriptHookRDR2DotNet {typeof(Script).Assembly.GetName().Version}, {Environment.OSVersion}");
            try { Start(); }
            catch (Exception e) { Log("start failed: " + e); _status = "Co-op couldn't start: " + e.Message + " (details in scripts\\RDR2Coop.log)"; }
        }

        void Start()
        {
            // The game runs .NET with SSL 3 and TLS 1.0 only (seen under Proton; Windows without strong
            // crypto set does the same): GitHub, where updates come from, wants TLS 1.2.
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            // BaseDirectory is the folder the mod's DLL is in (scripts\); the settings may sit beside it or one level down.
            string iniPath = Path.Combine(BaseDirectory, "scripts", "RDR2Coop.ini");
            if (!File.Exists(iniPath)) iniPath = Path.Combine(BaseDirectory, "RDR2Coop.ini");
            if (!File.Exists(iniPath)) iniPath = Path.Combine(BaseDirectory, "..", "scripts", "RDR2Coop.ini");   // our .NET 9 loader: the DLL is in RDR2Coop\, the settings stay in scripts\
            if (!File.Exists(iniPath)) Log("settings file not found next to the game or in scripts\\; using defaults");
            var ini = Ini.Load(iniPath);
            _iniPath = iniPath;
            string name = ini.Get("Coop", "Name", Environment.UserName);
            string server = ini.Get("Coop", "Server", "127.0.0.1");
            int port = ini.Get("Coop", "Port", ServerLink.DefaultPort);
            if (!ServerLink.UsablePort(port)) { Log($"settings: Port {port} isn't a port (1-65535): using {ServerLink.DefaultPort}"); port = ServerLink.DefaultPort; }
            if (!ServerLink.UsableServer(server)) { Log($"settings: Server '{server}' isn't an address to join: using 127.0.0.1"); server = "127.0.0.1"; }
            string password = ini.Get("Coop", "Password", "");
            bool preferHost = ini.Get("Coop", "PreferHost", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);
            string appearAs = ini.Get("Coop", "AppearAs", "");
            ListAddress.Log = Log;
            string listServer = RoomList.ListServerFrom(ini.Get("Coop", "ListServer", ""), DefaultListServer, out string listNote);
            if (listNote != null) { Log(listNote); Say("Co-op: using the mod's list"); }
            _listServer = listServer;
            _public = ini.Get("Coop", "Public", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);
            _upnpOn = !ini.Get("Coop", "UPnP", "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase);
            _roomName = ini.Get("Coop", "RoomName", name + "'s game");
            bool runServer = ini.Get("Coop", "RunServer", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);
            _hostPort = runServer ? port : ini.Get("Coop", "HostPort", ServerLink.DefaultPort);
            if (!ServerLink.UsablePort(_hostPort)) { Log($"settings: HostPort {_hostPort} isn't a port (1-65535): using {ServerLink.DefaultPort}"); _hostPort = ServerLink.DefaultPort; }
            _hostPassword = runServer ? password : ini.Get("Coop", "HostPassword", "");
            if (runServer)
            {
                _builtIn = StartOwnServer(password);
                server = "127.0.0.1";   // our own server (or whatever already runs on that port here)
            }
            _appearAs = 0;
            if (!string.IsNullOrWhiteSpace(appearAs))
            {
                uint named = MISC.GET_HASH_KEY(appearAs.Trim());
                if (STREAMING.IS_MODEL_A_PED(named)) _appearAs = named;
                else Log($"AppearAs={appearAs.Trim()} is not a ped model; using the player model");
            }
            SelfLook.Want(_appearAs);
            _teleportKey = ParseKey(ini.Get("Keys", "TeleportToPartner", "F9"), Keys.F9);
            _statusKey = ParseKey(ini.Get("Keys", "ShowStatus", "F10"), Keys.F10);
            _spawnWagonKey = ParseKey(ini.Get("Keys", "SpawnWagon", ""), Keys.None);   // testing aids: off unless set in the ini
            _spawnTrainKey = ParseKey(ini.Get("Keys", "SpawnTrain", ""), Keys.None);
            _clockKey = ParseKey(ini.Get("Keys", "SetClock", ""), Keys.None);
            _pokerFoldKey = ParseKey(ini.Get("Keys", "PokerForceFold", ""), Keys.None);
            _pokerDeckKey = ParseKey(ini.Get("Keys", "PokerDeckTest", ""), Keys.None);
            _pokerAwayKey = ParseKey(ini.Get("Keys", "PokerSendAway", ""), Keys.None);
            _cutsceneTest.Key = ParseKey(ini.Get("Keys", "CutsceneTest", ""), Keys.None);   // testing: plays [Testing] CutsceneLabel on its own (Mod/CutsceneTest.cs)
            _cutsceneTest.Configure(ini);
            _softsave.Key = ParseKey(ini.Get("Keys", "SoftsaveProbe", ""), Keys.None);
            _softsave.DumpKey = ParseKey(ini.Get("Keys", "SoftsaveDump", ""), Keys.None);   // testing: this world's save globals to scripts\RDR2Coop.worlddump.bin
            _softsave.InjectKey = ParseKey(ini.Get("Keys", "SoftsaveInject", ""), Keys.None);   // testing: that dump's world into this game, our own player data kept   // testing: the game's menu-less restore, round trip (Mod/SoftsaveProbe.cs)   // testing: a random card player at the game's poker leaves after this hand   // testing: the next hand at the game's poker comes from the mod's deck   // testing: the next card player to act at the game's poker folds
            PokerWatch.On = ini.Get("Testing", "PokerTrace", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);   // records the game's own poker (scripts\RDR2Coop.poker.log)   // testing aid: the hour [Testing] ClockHour= says (camp poker: 11-16 or 21-01)
            if (!int.TryParse(ini.Get("Testing", "ClockHour", "13"), out _clockHour) || _clockHour < 0 || _clockHour > 23) _clockHour = 13;
            _partyKey = ParseKey(ini.Get("Keys", "MissionParty", ""), Keys.None);   // F8 is ScriptHookRDR2DotNet's console: the co-op menu has it
            _reviveKey = ParseKey(ini.Get("Keys", "Revive", "F7"), Keys.F7);
            _assist.Key = ParseKey(ini.Get("Keys", "MissionStep", "F5"), Keys.F5);
            _chat.Key = ParseKey(ini.Get("Keys", "Chat", "T"), Keys.T);   // T: free in story mode (Red Dead Online's chat key)
            _ride.Key = ParseKey(ini.Get("Keys", "RideDouble", ""), Keys.None);   // the game's mount key by their horse does it too
            _travelKey = ParseKey(ini.Get("Keys", "TravelTo", ""), Keys.None);
            _nemesisKey = ParseKey(ini.Get("Keys", "Nemeses", "F11"), Keys.F11);
            _browserKey = ParseKey(ini.Get("Keys", "ServerBrowser", ""), Keys.None);   // Home, F6...: taken by the game
            _partyList.Key = ParseKey(ini.Get("Keys", "PartyList", ""), Keys.None);
            _scoreboard.Key = ParseKey(ini.Get("Keys", "Scoreboard", ""), Keys.None);
            _pings.Key = ParseKey(ini.Get("Keys", "Ping", ""), Keys.None);
            _emotes.Key = ParseKey(ini.Get("Keys", "EmoteMenu", ""), Keys.None);
            _browser = new ServerBrowser(listServer, IsOwnServer, () => _builtIn == null, () => _hostPassword,
                                         () => _link != null && _link.IAmHost ? (_party.IsHosting ? "Mission party: on (switch off)" : "Mission party: off (switch on)") : null,
                                         () => _party.Toggle(_link), _browserKey != Keys.None ? _browserKey : _statusKey,
                                         () => _hostWorld?.InHostStory == true ? null : _updater?.MenuLabel,
                                         () => { if (_hostWorld?.InHostStory != true) _updater?.Begin(); },
                                         StopHosting);
            _spectate.Key = _teleportKey; ServerBrowser.Extras.Add(new MenuExtra(() => _spectate.MenuLabel, () => _spectate.MenuAct(), help: () => "Watch a partner through their camera while you're down or dead."));
            ServerBrowser.Extras.Add(new MenuExtra(() => _emotes.MenuLabel(_link), () => _emotes.Open(), help: () => "Wave, tip your hat, point, clap and more. Your partners see it."));
            // Not while we're in the host's story as a guest: our own story comes back through this version's leave.
            ServerBrowser.Extras.Add(new MenuExtra(() => _hostWorld?.InHostStory == true || MissionProbe.StoryMission ? null : _updater?.SwitchLabel, () => { if (_hostWorld?.InHostStory != true && !MissionProbe.StoryMission) _updater?.Switch(); }, MenuExtra.More, () => _updater?.SwitchHelp));
            ServerBrowser.Extras.Add(new MenuExtra(() => _hostWorld?.InHostStory == true || MissionProbe.StoryMission ? null : _updater?.RcLabel, () => { if (_hostWorld?.InHostStory != true && !MissionProbe.StoryMission) _updater?.SwitchRc(); }, MenuExtra.More, () => _updater?.RcHelp));
            ServerBrowser.Extras.Add(new MenuExtra(() => _logs?.MenuLabel, () => _logs?.Toggle(), MenuExtra.More, () => "Sends your co-op logs to the developer so bugs get found and fixed sooner. Addresses and folders are removed first. Enter switches it on or off."));
            Contests.Register("race", () => new Race(), Races.Setup, Races.View);
            Contests.Register("hunting", () => new Hunting(), Hunts.Setup, Hunts.View);
            Contests.Register("shooting", () => new Shooting(), Shootings.Setup, Shootings.View);
            Func<byte, int> standIn = id => _remotes.TryGetValue(id, out var sr) && sr.Puppet != null && sr.Puppet.Exists ? sr.Puppet.Handle : 0;   // a partner's stand-in here (0: none), for the duel to aim at
            Contests.Register("duel", () => new Duel(), done => Duels.Setup(done, _link, standIn), (c, now) => Duels.View(c, now, standIn));
            Contests.Register("showdown", () => new Showdown(), Showdowns.Setup, Showdowns.View);
            ServerBrowser.Extras.Add(new MenuExtra(() => _pings.MenuLabel(_link), () => _pings.Request(), help: () => "Marks the spot you're looking at, so your partners can see where you mean."));
            ServerBrowser.Extras.Add(new MenuExtra(() => _gifts.MenuLabel(_link), () => _gifts.MenuAct(_link), help: () => "Give some of your money to a partner, up to $10,000 at a time."));
            ServerBrowser.Extras.Add(new MenuExtra(
                () => _link != null && _link.State == LinkState.Connected && !MissionProbe.StoryMission && !HostWorld.Swapping ? "Posse job: clear a hideout" : null,
                () => { if (!_jobs.Request(PosseJobKind.Hideout, _clock.ElapsedMilliseconds)) Say("Co-op: a hideout job can't start now"); },
                help: () => "A free-roam fight at a nearby camp. The host starts it. A guest asks the host. A story mission keeps it off."));
            ServerBrowser.Extras.Add(new MenuExtra(
                () => _link != null && _link.State == LinkState.Connected && !MissionProbe.StoryMission && !HostWorld.Swapping ? "Posse job: bounty" : null,
                () => { if (!_jobs.Request(PosseJobKind.Bounty, _clock.ElapsedMilliseconds)) Say("Co-op: a bounty can't start now"); },
                help: () => "Ride out, take the outlaw, and bring them in. The host starts it. A guest asks the host."));
            ServerBrowser.Extras.Add(new MenuExtra(
                () => _link != null && _link.IAmHost && _link.Roster.Count > 1 && !MissionProbe.StoryMission ? "Posse: rest until morning" : null,
                () => _travel.Begin(_link, true, MissionProbe.QuietNatives || MissionProbe.StoryMission, _clock.ElapsedMilliseconds),
                help: () => "Everyone says yes, then the host's clock moves to morning."));
            ServerBrowser.Extras.Add(new MenuExtra(
                () => _link != null && _link.IAmHost && _link.Roster.Count > 1 && !MissionProbe.StoryMission ? "Posse: travel to the waypoint" : null,
                () => _travel.Begin(_link, false, MissionProbe.QuietNatives || MissionProbe.StoryMission, _clock.ElapsedMilliseconds),
                help: () => "Set a waypoint. Everyone says yes, then the posse goes there together."));
            ServerBrowser.Extras.Add(new MenuExtra(() => _gamePoker.MenuLabel(_link), () => _gamePoker.MenuAct(_link), help: () => "Take a card player's seat at the host's poker table: the game deals you in and you play their chips."));
            ServerBrowser.Extras.Add(new MenuExtra(() => _achievements.MenuLabel(), () => _achievements.MenuOpen(_link, _hostWorld), MenuExtra.PlayTogether, () => _achievements.MenuHelp()));
            if (ini.Get("Games", "HighCard", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase)) Tables.Register("highcard", () => new HighCard());   // the tables' sample game
            Tables.Register("dice", () => new LiarsDice());
            Tables.Register("dominoes", () => new Dominoes());
            Tables.Register("blackjack", () => new Blackjack());
            Tables.Register("poker", () => new Poker());
            SettingsTab.Register(_iniPath, fresh =>   // F10 > Settings: on/off ones now; name and hosting ones at the next join or host
            {
                Visuals.Load(fresh); Sync.Load(fresh); Extras.Load(fresh); Games.Load(fresh);
                _name = fresh.Get("Coop", "Name", _name);
                _roomName = fresh.Get("Coop", "RoomName", _name + "'s game");
                _public = fresh.Get("Coop", "Public", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);
                _upnpOn = !fresh.Get("Coop", "UPnP", "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase);
                _preferHost = fresh.Get("Coop", "PreferHost", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);
                string appear = fresh.Get("Coop", "AppearAs", "").Trim();
                _appearAs = 0;
                if (appear.Length > 0)
                {
                    uint named = MISC.GET_HASH_KEY(appear);
                    if (STREAMING.IS_MODEL_A_PED(named)) _appearAs = named;
                    else Log($"AppearAs={appear} is not a ped model; using the player model");
                }
                SelfLook.Want(_appearAs);
            }, () => _link != null && _link.State == LinkState.Connected);
            ServerBrowser.Extras.Add(new MenuExtra(() => PlayerTruce.ParleyLabel,
                () => { PlayerTruce.Start(); if (_link != null) _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "parley"); Say("Co-op: hold fire for 60 seconds"); },
                help: () => "A 60 second truce between the two of you. You cannot hurt each other. Everyone else still can. A story mission ends it."));
            ServerBrowser.Extras.Add(new MenuExtra(() => PlayerTruce.FireLabel,
                () => PlayerTruce.FriendlyFire = !PlayerTruce.FriendlyFire,
                help: () => "Shots between the two of you. Off during a story mission. On in free roam unless you switch it off."));
            ServerBrowser.Extras.Add(new MenuExtra(() => "enRage (optional)",
                () => Say("Co-op: enRage is optional. You do not need it to play. The host's copy can name people."),
                MenuExtra.More, () => "enRage is optional. It is not required, and a missing copy is not an error."));
            ServerBrowser.Extras.Add(new MenuExtra(() => "Support the mod (ko-fi.com/rdr2_coop)",
                () => Say("Co-op is free. Tips at ko-fi.com/rdr2_coop go, every one, to the Wildlife Conservation Society. Thank you!"), MenuExtra.PlayTogether,
                () => "The mod is free. Every tip at ko-fi.com/rdr2_coop goes to the Wildlife Conservation Society."));   // registered last: the Session tab's last row
            ServerBrowser.Status = () => _link == null ? null
                : _link.State != LinkState.Connected ? "Not connected (" + _link.State + ")"
                : string.Join(", ", _link.Roster.Select(p => p.Name + (p.Role == PlayerRole.Host ? " (host)" : "")))
                  + "    this area: " + (_owner == 0 ? "-" : _owner == _link.MyId ? "your game" : _link.NameOf(_owner) + "'s game")
                  + (_hostWorld?.Status is string hw ? "    " + hw : "");
            string dll = Path.Combine(BaseDirectory, "RDR2Coop.dll");   // beside the copy that is running
            if (!File.Exists(dll))
            {
                string under = Path.Combine(BaseDirectory, "scripts", "RDR2Coop.dll");
                if (File.Exists(under) && under.IndexOf("scripts\\scripts", StringComparison.OrdinalIgnoreCase) < 0
                    && under.IndexOf("scripts/scripts", StringComparison.OrdinalIgnoreCase) < 0)
                    dll = under;
            }
            _updater = new Updater(dll,
                                   !ini.Get("Coop", "UpdateCheck", "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase));
            var to = ini.Get("Testing", "TravelTo", "-283,790,118").Split(',');
            _travelTo = to.Length == 3 && float.TryParse(to[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tx)
                && float.TryParse(to[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ty)
                && float.TryParse(to[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tz)
                ? new Vector3(tx, ty, tz) : new Vector3(-283f, 790f, 118f);
            _travelName = ini.Get("Testing", "TravelName", "Valentine");
            Visuals.Load(ini);
            Sync.Load(ini);
            Extras.Load(ini);
            Games.Load(ini);
            TraceOn = ini.Get("Testing", "TraceJoins", "No").StartsWith("y", StringComparison.OrdinalIgnoreCase);

            int sendHz = Clamp(ini.Get("Net", "SendHz", 40), 5, 60);
            int worldHz = Clamp(ini.Get("Net", "WorldHz", 30), 2, 30);
            _smoothingMs = Clamp(ini.Get("Net", "SmoothingMs", 50), 0, 500);
            Peds.RetaskEveryMs = Clamp(ini.Get("Net", "RetaskMs", 150), 50, 1000);
            MirrorWorld.DriveMode = ini.Get("Net", "DriveMode", MirrorWorld.DriveMode);
            MirrorWorld.VehicleMode = ini.Get("Net", "VehicleMode", MirrorWorld.VehicleMode).ToLowerInvariant();
            _sendEveryMs = 1000 / sendHz;
            Log($"settings {iniPath} (exists {File.Exists(iniPath)}): name {name}, server {server}:{port}, " +
                $"prefer host {preferHost}, send {sendHz} Hz, world {worldHz} Hz, smoothing {_smoothingMs} ms, retask {Peds.RetaskEveryMs} ms");
            if (password.Length == 0) Log("no Password set in RDR2Coop.ini; the server will refuse us");
            try
            {
                string gameDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName), shr = Path.Combine(gameDir, "ScriptHookRDR2.dll");
                Log(OtherMods.Describe(gameDir));
#if !NET48
                // Our loader only (the author, 1 Nov: "force anyone using our mod to use our loader"): ScriptHookRDRDotNet
                // ran scripts\ mods like enRage outside it, unpatched (two testers). Off, like the move to
                // the loader does; it's already loaded, so it goes at the next start.
                string shdn = Path.Combine(gameDir, "ScriptHookRDRDotNet.asi");
                if (File.Exists(shdn))
                    try { File.Delete(shdn + ".off"); File.Move(shdn, shdn + ".off"); _shdnOff = true; Log("ScriptHookRDRDotNet.asi switched off (.off): scripts\\ mods run through the co-op loader from the next start"); }
                    catch (Exception e) { Log("ScriptHookRDRDotNet.asi couldn't be switched off (" + e.Message + ")"); }
#endif
                Log(File.Exists(shr) ? $"ScriptHookRDR2.dll {FileVersionInfo.GetVersionInfo(shr).FileVersion}, {new FileInfo(shr).Length} bytes" : "ScriptHookRDR2.dll: not in the game folder");
            }
            catch (Exception e) { Log("other mods: couldn't look (" + e.GetType().Name + ")"); }

            _owned = new OwnedWorld(worldHz);
            _hostWorld = new HostWorld(id => _remotes.TryGetValue(id, out var hr) && hr.HasLast ? hr.Last : (PlayerState?)null);
            _achievements.AtStart();
            _hostWorld.BeforeOwnRestore = () => _achievements.RestoreOwnRatings("before own-world restore");
            _hostWorld.AtStart(_clock.ElapsedMilliseconds);
            _mirror = new MirrorWorld(_smoothingMs);
            _name = name;
            _logs = new LogSender(iniPath, ini, name, BuildInfo.Version, _clock.ElapsedMilliseconds, () => _clock.ElapsedMilliseconds);
            // Off unless asked for (#101, 4 Dec): with it on, 8.4% of story cutscenes ended in a crash (154 of 1,832 in 3 days
            // of logs) against 1.3% with it off (300 of 23,567).
            _missionRec = new MissionRecorder(_logs.On && ini.Get("Testing", "RecordMissions", "No").Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase),
                                              ini.Get("Testing", "KeepRecordings", "No").Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase),
                                              ini.Get("Testing", "RecordAllScripts", "No").Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase));
            _preferHost = preferHost;
            _password = password;
            if (!runServer && !Resolves(server))
            {
                // Server= isn't an address (often the room's name, as the browser shows it): stay on, not connected,
                // so F10 works, and look for a room by that name to join.
                Log($"Server={server} in RDR2Coop.ini isn't an address this PC can find: looking for a room called that");
                _status = $"Co-op: no server '{(server.Length > 20 ? server.Substring(0, 20) : server)}'. Looking for a game called that...";
                Say(_status);
                string wanted = server;
                System.Threading.Tasks.Task.Run(() =>
                {
                    var rooms = new List<Room>();
                    try { rooms.AddRange(RoomList.QueryLan(ServerLink.DefaultPort)); } catch (Exception e) { Log("room by name, home network: " + e.Message); }
                    try { if (_listServer != null) rooms.AddRange(RoomList.FetchOnline(_listServer)); } catch (Exception e) { Log("room by name, online list: " + e.Message); }
                    _roomByName = RoomList.FindByName(rooms, wanted) ?? new Room { Name = null };
                    _roomByNameWanted = wanted;
                });
                server = "127.0.0.1";
            }
            _autoServer = server;
            _autoPort = port;
            _autoPassword = password;
            _autoConnect = true;   // the first tick connects, unless an intro or story cutscene is still playing
        }

        volatile Room _roomByName;   // the room Server= named (Name null: none found), set by the lookup above
        string _roomByNameWanted, _byNameNote;   // the note: shown 3 times, 6 s apart, once you move after loading (and on the status key)
        bool _autoConnect, _joinHeldLogged, _roomHeldLogged;
        string _autoServer, _autoPassword;
        int _autoPort;
        int _byNameNoteLeft;
#if !NET48
        bool _shdnOff;   // ScriptHookRDRDotNet.asi was switched off at this start: the restart popup says so
#endif
        long _byNameNoteMs;

        static bool Resolves(string host)
        {
            if (System.Net.IPAddress.TryParse(host, out _)) return true;
            try { return System.Net.Dns.GetHostAddresses(host).Length > 0; } catch (Exception) { return false; }
        }

        // The tick side of the lookup: join the room it found, or say how to pick one.
        void JoinRoomByName()
        {
            var room = _roomByName;
            if (room == null) return;
            if (room.Name != null && JoinGuard.Wait(MissionProbe.InMissionScene, CutsceneGate.GameCutscene()))
            {
                if (!_roomHeldLogged)
                {
                    _roomHeldLogged = true;
                    Log("join held: an intro or story cutscene is playing: joining the room when it ends");
                    Say("Co-op: a cutscene is playing - joining when it ends");
                }
                return;
            }
            if (_roomHeldLogged) { _roomHeldLogged = false; Log("join held: the cutscene is over: joining the room"); }
            _roomByName = null;
            if (room.Name == null)
            {
                Log($"no room called '{_roomByNameWanted}' found");
                string shortName = _roomByNameWanted.Length > 20 ? _roomByNameWanted.Substring(0, 20) : _roomByNameWanted;
                _byNameNote = $"Co-op: no game called '{shortName}'. Press {_statusKey} twice to pick one";   // subtitles cut off long lines
                _byNameNoteLeft = 3;
                return;
            }
            Log($"Server= named the room '{room.Name}': joining it");
            SwitchTo(room, _password);
        }

        // The saved server, once no intro or story cutscene is playing.
        void TryAutoConnect()
        {
            if (!_autoConnect || _link != null) return;
            if (JoinGuard.Wait(MissionProbe.InMissionScene, CutsceneGate.GameCutscene()))
            {
                if (!_joinHeldLogged)
                {
                    _joinHeldLogged = true;
                    Log("join held: an intro or story cutscene is playing: connecting when it ends");
                    Say("Co-op: a cutscene is playing - joining when it ends");
                }
                return;
            }
            if (_joinHeldLogged) Log("join held: the cutscene is over: connecting");
            _joinHeldLogged = false;
            Connect(_autoServer, _autoPort, _autoPassword);
        }

        void Connect(string server, int port, string password)
        {
            _autoConnect = false;
            _link = new ServerLink(_name, _preferHost, password, server, port, _listServer.Length > 0 ? _listServer : null, Log) { Build = BuildInfo.Version + " " + LogSender.Build };

            _link.Joined += () =>
            {
                _callAt = 0;
                _noAnswerSaid = false;
                if (!string.IsNullOrEmpty(_lastRoomName)) ServerBrowser.LastJoined = _lastRoomName;
                if (_saveOnJoin != null)
                {
                    try { Ini.SetCoop(_iniPath, _saveOnJoin); }
                    catch (Exception e) { Log("couldn't save the room to the settings file: " + e.Message); }
                    _saveOnJoin = null;
                }
                string hostName = _link.Roster.Find(e => e.Id == _link.HostId).Name;
                if (string.IsNullOrEmpty(hostName)) hostName = string.IsNullOrEmpty(_lastRoomName) ? server : _lastRoomName;
                _status = $"Co-op: {_name} joined, host {hostName}";
                Say(_status);
                Log($"joined room {(string.IsNullOrEmpty(_lastRoomName) ? server : _lastRoomName)} at {server}:{port} as {_name}, host {hostName}");
            };
            _link.RosterChanged += OnRoster;
            _link.Disconnected += reason =>
            {
                _saveOnJoin = null;
                string why = reason ?? "";
                bool refused = why.IndexOf("refused:", StringComparison.OrdinalIgnoreCase) >= 0;
                if (refused) { _callAt = 0; _noAnswerSaid = true; }
                else if (!string.IsNullOrEmpty(_password))
                {
                    ServerBrowser.RejoinPassword = _password;
                    ServerBrowser.RejoinWhere = _callWhere;
                    ServerBrowser.RejoinUntil = Environment.TickCount + 30000;
                }
                ClearSession();
                if (why.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _password = "";
                    _status = "Co-op: password";
                }
                else if (why.IndexOf("version", StringComparison.OrdinalIgnoreCase) >= 0)
                    _status = "Co-op: " + why;
                else _status = "Co-op: " + why;
                Say(_status);
                Log("disconnected: " + why);
            };
            _link.StateReceived += (from, s, at) =>
            {
                var r = RemoteFor(from);
                r.Interp.Push(s, at);
                r.Last = s;
                r.HasLast = true;
                r.HeardMs = at;
            };
            _link.WorldReceived += (from, w, at) =>
            {
                if (_bubbleMode) { if (_linked.Contains(from)) BubbleMirror(from).Push(w, at); }
                else if (from == _owner && _owner != _link.MyId) _mirror.Push(w, at);
                else if (from != _link.MyId && from != _owner) GuestLaw(from).Push(w, at);
            };
            _link.HitReceived += OnHit;
            _link.ObjectivesReceived += (from, list) => _assist.OnObjectives(from, list, _link);   // a 0.7.x host's; ours come as a MissionStep notice
            _link.SpeechReceived += (from, seq, pcm) =>
            {
                if (from == _link.HostId && !_link.IAmHost) _speech.Hear(seq, pcm);
            };
            _link.NoticeReceived += (from, n) =>
            {
                if (n.Kind == NoticeKind.Chat && n.Text == "could not bring them in") { Say("Co-op: could not bring them in"); return; }
                if (n.Kind == NoticeKind.Chat) { _chat.OnNotice(from, n, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Atmosphere && n.Text == "parley") { PlayerTruce.Start(); Say("Co-op: hold fire for 60 seconds"); return; }
                if (n.Kind == NoticeKind.Atmosphere && PartyLines.ReadCores(n.Text, out string cores)) { CoreHeard.Hear(from, n.Text); _partyList.Note(from, cores); return; }
                if (n.Kind == NoticeKind.Atmosphere && SessionLife.Take(n.Text, _clock.ElapsedMilliseconds, from)) return;
                if (n.Kind == NoticeKind.Atmosphere && n.Text != null && n.Text.StartsWith("rdo ")) { _feel.OnNotice(from, n.Text, _link); return; }
                if (n.Kind == NoticeKind.Clock) { if (from == _link.HostId && !_link.IAmHost) _env.OnClock(n.Text, _owner == _link.HostId); return; }
                if (n.Kind == NoticeKind.Waypoint) { _waypoints.OnNotice(from, n.Text, _link); return; }
                if (n.Kind == NoticeKind.Explosion) { _explosions.OnNotice(from, n.Text, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Law) { _law.OnNotice(from, n.Text, _link, _owner, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Door) { _doors.OnNotice(from, n.Text, _link, _owner, _remotes.TryGetValue(from, out var dr) && dr.HasLast ? dr.Last : (PlayerState?)null, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.MissionStep) { _assist.OnMarkers(from, n.Text, _link); return; }   // her map pins, or her yellow line
                if (n.Kind == NoticeKind.Objective) { if (from == _link.HostId) _assist.OnObjective(n.Text); return; }
                if (n.Kind == NoticeKind.Assist) { if (_link.IAmHost) _assist.OnAssist(from, n.Text, _link); return; }
                if (n.Kind == NoticeKind.Atmosphere) { _posse.OnNotice(from, n.Text, _link); return; }
                if (n.Kind == NoticeKind.Score) { _scoreboard.OnNotice(from, n.Text, _link, _owner, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.EntityKeys) { _doubles.OnNotice(from, n.Text); return; }
                if (n.Kind == NoticeKind.WorldShare) { _hostWorld.OnNotice(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Cutscene) { _cutscenes.OnNotice(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Dialogue) { _dialogue.OnNotice(from, _link.HostId, n.Text, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Pause) { SlowMo.OnPause(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.SlowMo) { SlowMo.OnNotice(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Achievement) { _achievements.OnNotice(from, n.Text, _link, _hostWorld); return; }
                if (n.Kind == NoticeKind.Campfire) { _campfires.OnNotice(from, n.Text, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.PosseJob) { _jobs.OnNotice(from, n.Text, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.PosseLoot) { _loot.OnNotice(from, n.Text); return; }
                if (n.Kind == NoticeKind.TeamSupport) { _support.OnNotice(from, n.Text); return; }
                if (n.Kind == NoticeKind.ReadyCheck)
                {
                    _travel.OnNotice(from, n.Text, _link, MissionProbe.QuietNatives || MissionProbe.StoryMission, _clock.ElapsedMilliseconds);
                    return;
                }
                if (n.Kind == NoticeKind.HorseStow)
                {
                    int meh = PLAYER.PLAYER_PED_ID();
                    int mount = meh != 0 && PED.IS_PED_ON_MOUNT(meh) ? PED.GET_MOUNT(meh) : 0;
                    _horseStow.OnNotice(from, n.Text, _link,
                        _remotes.TryGetValue(from, out var hs) && hs.HasLast ? hs.Last : (PlayerState?)null,
                        meh, mount, _clock.ElapsedMilliseconds);
                    return;
                }
                if (n.Kind == NoticeKind.Ping) { _pings.OnNotice(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Money) { _gifts.OnNotice(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Emote) { _emotes.OnNotice(from, n.Text, _link, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.Contest) { _contests.OnNotice(from, n.Text, _link, id => _remotes.TryGetValue(id, out var cr) && cr.HasLast ? cr.Last.Position : (Vec3?)null, _clock.ElapsedMilliseconds); return; }
                if (n.Kind == NoticeKind.GamePoker) { _gamePoker.OnNotice(from, n.Text, id => _remotes.TryGetValue(id, out var gp) && gp.HasLast ? gp.Last.Position : (Vec3?)null); return; }
                if (n.Kind == NoticeKind.Table) { _modTables.OnNotice(from, n.Text, _link, id => _remotes.TryGetValue(id, out var tr) && tr.HasLast ? tr.Last.Position : (Vec3?)null, _clock.ElapsedMilliseconds); return; }
                // The host's game has us playing one of its mission's companions (0.9.0-beta.8.6).
                if (n.Kind == NoticeKind.Companion) { if (from == _link.HostId) Say($"Co-op: you're playing {n.Text} in {_link.NameOf(from)}'s mission"); return; }
                // One receiver for every activity: the tables seat them, and the line shows once (not at each table game's 5 s repeat).
                if (n.Kind == NoticeKind.Activity) { if (_tables.OnNotice(from, n.Text, _clock.ElapsedMilliseconds)) Activities.OnNotice(from, _link.NameOf(from), n.Text, _clock.ElapsedMilliseconds); return; }
                _enrage.OnNotice(from, n, _link, _clock.ElapsedMilliseconds);
            };
            _link.ActionReceived += (from, a) =>
            {
                // Migration (bubbles): a linked game hands us one of its ambient people (Grant), answers
                // ours (Taken: bind our real ped to its stream id), or hands one back (Return: unbind).
                if (a.Kind == ActionKind.Grant)
                {
                    if (_bubbleMode && _linked.Contains(from))
                    {
                        int ped = BubbleMirror(from).OnGrant(a.EntityId, _clock.ElapsedMilliseconds);
                        if (ped != 0) _link.SendAction(from, ActionKind.Taken, a.EntityId, _owned.IdForPed(ped, _clock.ElapsedMilliseconds));
                    }
                    return;
                }
                if (a.Kind == ActionKind.Taken)
                {
                    if (_bubbleMode && _linked.Contains(from))
                    {
                        int ped = _owned.OnTaken(from, a, _clock.ElapsedMilliseconds);
                        if (ped != 0) BubbleMirror(from).Bind(a.Extra, ped, ENTITY.GET_ENTITY_MAX_HEALTH(ped, false));
                    }
                    return;
                }
                if (a.Kind == ActionKind.Return)
                {
                    ushort gid = _owned.OnReturn(from, a, _clock.ElapsedMilliseconds);
                    if (gid != 0 && _bubbleMirrors.TryGetValue(from, out var bm)) bm.Unbind(gid);
                    return;
                }
                if (_remotes.TryGetValue(from, out var r) && r.HasLast && (_bubbleMode ? _linked.Contains(from) : _owner == _link.MyId && r.Last.Following == _link.MyId))
                    _owned.ApplyAction(a, r.Puppet);
            };
            _link.EntityLookReceived += (from, id, a) =>
            {
                if (id == MountLookId) { var r = RemoteFor(from); r.MountLook = a; r.HasMountLook = true; return; }
                if (_bubbleMode) { if (_linked.Contains(from)) BubbleMirror(from).OnLook(id, a); }
                else if (from == _owner && _owner != _link.MyId) _mirror.OnLook(id, a);
            };
            _link.AppearanceReceived += (from, a) =>
            {
                var r = RemoteFor(from);
                r.Look = a;
                r.HasLook = true;
            };
            _link.PartyReceived += (from, m) =>
            {
                if (m.Kind == PartyKind.AtObjective) { if (!Activities.Busy) _assist.OnAtObjective(from, _link, _clock.ElapsedMilliseconds); return; }   // no moves mid-activity
                if (m.Kind == PartyKind.Revive)
                {
                    if (m.Members != null && m.Members.Contains(_link.MyId) && _down.IsDown)
                        _down.GetUp(null, $"{_link.NameOf(from)} revived you");
                    return;
                }
                _party.OnMessage(from, m, _link);
            };

            _callAt = Environment.TickCount;
            _callWhere = server + ":" + port;
            _noAnswerSaid = false;
            _status = "Co-op: calling " + _callWhere;
            Log(_status);
            Say(_status);
        }

        // Everything that belonged to the session we were in.
        void ClearSession()
        {
            PickList.Close();
            if (_hostWorld == null || !_hostWorld.InHostStory) _missionBlock.Restore();
            _party.Leave(true);   // a reconnect accepts the host's mission party again
            _dialogue.Reset();
            _companions.Clear();
            _chat.Clear();
            if (_down.IsDown) _down.GetUp(null, "disconnected");
            foreach (var r in _remotes.Values) { r.Puppet?.Delete(); Blips.Remove(ref r.FarBlip); Blips.Remove(ref r.HeatBlip); Blips.Remove(ref r.SkinBlip); }
            _remotes.Clear();
            _assist.Clear();
            _speech.Stop();
            _ride.Clear();
            _enrage.Clear();
            _waypoints.Clear();
            _explosions.Clear();
            _law.Clear();
            Melee.Clear();   // our melee defence back to full
            _doors.Clear();
            _tables.Clear();
            _scoreboard.Clear();
            _contests.Clear(_link);
            _spectate.Stop();
            _achievements.Clear();
            _pings.Clear(); _gifts.Clear();   // gifts nobody answered come back
            SessionLife.Clear();
            _emotes.Clear();
            _modTables.Clear(_link);
            _gamePoker.Clear();
            AppDomain.CurrentDomain.SetData("rdr2coop.puppets", null);   // stale handles could be reused by new peds
            AppDomain.CurrentDomain.SetData("rdr2coop.copies", null);
            AppDomain.CurrentDomain.SetData("rdr2coop.puppetNames", null);
            _sharedPuppets = new int[0]; _sharedCopies = new int[0]; _sharedNames = new string[0];
            _mirror.Clear();
            ClearBubbleMirrors();
            _owned.Clear();   // migration loans: the mirrors' Clear already handed the peds back
            _owner = 0;
        }

        // From the server browser: leave this session (and stop our own server,
        // since we're joining someone else's) and join the picked room. The
        // choice is saved, so the next start goes straight back there.
        BuiltInServer StartOwnServer(string password)
        {
            var b = BuiltInServer.Start(_hostPort, password, _upnpOn, _roomName, _public && _listServer.Length > 0 ? _listServer : null, _listServer.Length > 0 ? _listServer : null, out string why);
            if (why != null) { Log(why); Say(why); }
            return b;
        }

        // From the server browser: leave the room we're in and host our own
        // game again (our server, our story world).
        void HostOwn(string password)
        {
            if (string.IsNullOrEmpty(password)) password = _hostPassword;   // Enter on an empty box keeps the saved one
            if (string.IsNullOrEmpty(password)) { Say("Co-op: your game needs a room password to host"); return; }
            Log("browser: hosting our own game again");
            _link?.Dispose();
            ClearSession();
            _builtIn?.Dispose();
            _hostPassword = _password = password;
            _builtIn = StartOwnServer(password);
            try
            {
                Ini.SetCoop(_iniPath, new Dictionary<string, string> { { "RunServer", "Yes" }, { "Server", "127.0.0.1" }, { "Port", _hostPort.ToString() },
                                                                       { "Password", password }, { "HostPassword", password }, { "HostPort", _hostPort.ToString() } });
            }
            catch (Exception e) { Log("couldn't save hosting to the settings file: " + e.Message); }
            Connect("127.0.0.1", _hostPort, password);
        }

        // The menu's "Stop hosting": our server and the session close; we play on our own until we host or join again.
        // shortcut: not saved to the settings file, so the next game start hosts again; save it if players ask.
        void StopHosting()
        {
            Log("browser: stopped hosting");
            _link?.Dispose();
            ClearSession();
            _builtIn?.Dispose();
            _builtIn = null;
            Say("Co-op: stopped hosting. You're playing on your own; F10 twice to host again or join a game.");
        }

        void SwitchTo(Room room, string password)
        {
            if (room.HostHere) { HostOwn(password); return; }
            if (Calling()) { Log("join: already calling " + _callWhere); Say("Co-op: already calling " + _callWhere); return; }
            if (!MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet && !MissionProbe.InMissionScene
                && (CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT() || CAM.IS_SCREEN_FADING_IN()))
            {
                Say("Co-op: wait until you can move");
                return;
            }
            Log($"browser: joining '{room.Name}' at {room.Address}:{room.Port}");
            _link?.Dispose();
            ClearSession();
            _builtIn?.Dispose();
            _builtIn = null;
            _password = password;
            _lastRoomName = room.Name;
            // Written once the join lands. A refusal leaves the previous Server= alone.
            _saveOnJoin = new Dictionary<string, string> { { "Server", room.Address }, { "Port", room.Port.ToString() },
                                                           { "Password", password }, { "RunServer", "No" },
                                                           { "HostPassword", _hostPassword }, { "HostPort", _hostPort.ToString() } };
            Connect(room.Address, room.Port, password);
        }

        bool IsOwnServer(Room r)
        {
            var b = _builtIn;
            if (b == null || r.Port != b.Port) return false;
            if (!r.Lan) return r.Address == b.ListedAs;   // our own listing in the online list
            if (!System.Net.IPAddress.TryParse(r.Address, out var a)) return false;
            return System.Net.IPAddress.IsLoopback(a) ||
                   System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()).Any(x => x.Equals(a));
        }

        Remote RemoteFor(byte id)
        {
            if (!_remotes.TryGetValue(id, out var r))
                _remotes[id] = r = new Remote { Interp = new Interpolator(_smoothingMs) };
            return r;
        }

        void OnRoster()
        {
            StartTrace();
            Trace("roster");
            var ids = new HashSet<byte>(_link.Roster.Select(e => e.Id));
            var before = new HashSet<byte>(_remotes.Keys);
            bool left = false;
            foreach (var id in _remotes.Keys.Where(id => !ids.Contains(id)).ToList())
            {
                left = true;
                _hostWorld?.OnRosterLeft(id);
                _loot.Drop(id);
                _support.Drop(id);
                _owned.DropGuest(id, _clock.ElapsedMilliseconds);   // its migration loans end (its mirror's Clear hands the peds back)
                _remotes[id].Puppet?.Delete();
                Blips.Remove(ref _remotes[id].FarBlip);
                Blips.Remove(ref _remotes[id].HeatBlip);
                Blips.Remove(ref _remotes[id].SkinBlip);
                _remotes.Remove(id);
            }
            _waypoints.OnRoster(ids);
            _tables.OnRoster(ids);
            _scoreboard.OnRoster(ids);
            _contests.OnRoster(ids, _link, _clock.ElapsedMilliseconds);
            _pings.OnRoster(ids);
            _campfires.OnRoster(ids);
            _horseStow.OnRoster(ids);
            _modTables.OnRoster(ids, _link, _clock.ElapsedMilliseconds);
            _gamePoker.OnRoster(ids);
            string who = string.Join(", ", _link.Roster.Select(e => e.Name + (e.Role == PlayerRole.Host ? " (host)" : "")));
            bool hostClosed = !_link.IAmHost && _rosterHost != 0 && !_link.Roster.Any(e => e.Id == _rosterHost);
            if (hostClosed) { _mirror.Clear(); Say("Co-op: the host closed. You're in your own world."); }
            else Say("Co-op: " + who);
            _rosterHost = _link.HostId;
            Log("roster: " + who);
            _party.OnRoster(_link);
            if (_link.IAmHost)
            {
                _assist.Resend();   // the list they had, including a mission's yellow objectives
                _posse.ResendOpen(_link);
                bool arrived = false;
                foreach (byte id in ids)
                {
                    if (id == _link.MyId || before.Contains(id)) continue;
                    arrived = true;
                    _hostWorld?.OnRosterBack(id);   // back on the diff stream; no world swap and no save
                }
                if (MissionProbe.StoryMission)
                {
                    if (arrived) Log("rejoin: a guest is back; her mission and the save stay");
                    else if (left) Log("rejoin: a guest left; her mission and the save stay");
                }
            }
            _partyList.Show(_clock.ElapsedMilliseconds);
            _lookSender.Resend();   // newcomers need our look
        }

        // ScriptHookRDR2DotNet stops a script for good when its tick throws (F10 then
        // does nothing at all): log the error, show it, and carry on instead.
        void OnTick(object sender, EventArgs e)
        {
            try { _logs?.Tick(_clock.ElapsedMilliseconds); TickBody(); }
            // The loader's abort (the mod closing) goes on to the loader, which stops the script: not an error (30 Oct).
            catch (Exception ex) when (ex.GetType().Name != "ScriptAbortedException") { TickFailed(ex); }
        }

        string _lastError = "";
        long _lastErrorMs;

        void TickFailed(Exception ex)
        {
            long now = _clock.ElapsedMilliseconds;
            string key = ex.GetType().Name + ": " + ex.Message;
            if (key == _lastError && now - _lastErrorMs < 60000) return;   // the same error every tick: once a minute
            _lastError = key;
            _lastErrorMs = now;
            Log("error in the tick: " + ex);
            if (ex is FileNotFoundException missing && (missing.FileName ?? "").StartsWith("System.", StringComparison.Ordinal))
            {
                // A file of the mod's own .NET runtime is gone (an unfinished copy or an antivirus; 6 players, 4 Dec): joining
                // a host's world then fails every tick. Say what to do instead of the bare error.
                string file = missing.FileName.Split(',')[0] + ".dll";
                Log($"install: {file} is missing from the mod's files (RDR2Coop\\runtime): reinstall needed");
                Say($"Co-op: the mod's files are incomplete ({file} is missing; an antivirus or an unfinished copy?). Run RDR2CoopSetup.exe again or copy the whole RDR2Coop folder from the zip, then restart the game.");
            }
            else Say("Co-op error: " + key + " (details in scripts\\RDR2Coop.log)");
            _logs?.OnError(now);
        }

        void TickBody()
        {
            long now = _clock.ElapsedMilliseconds;
            _missionProbe.Tick(now);   // before the join: a cutscene on the first frames holds it
            AppDomain.CurrentDomain.SetData("rdr2coop.story", MissionProbe.StoryMission ? "yes" : null);
            if (AppDomain.CurrentDomain.GetData("rdr2coop.insertRefused") != null)
            {
                AppDomain.CurrentDomain.SetData("rdr2coop.insertRefused", null);
                Log("Co-op: finish or leave the mission first");
                Say("Co-op: finish or leave the mission first");
            }
            if (MissionProbe.CheckpointMoved)
            {
                MissionProbe.CheckpointMoved = false;
                _missionRec?.PauseNatives(now, 20000);
            }
            // His own story script starting while he is waiting on her fail is the
            // same fragile frame. The ride's first start is not.
            if (MissionProbe.ScriptStarted && _posse.WaitingOnFail) MissionProbe.HoldRestart();
            // The frame SAL1_INT starts does get the notice out. The next native after that
            // closed her, and asking the scene if it was still running a few seconds later
            // closed her again. Until the mission globals say the scene is over, and for two
            // seconds after that, this tick only keeps the link, the scene, her pins and her
            // objective sentence. Then the yellow line is read again.
            if (MissionProbe.HostQuiet || MissionProbe.RestartHold)
            {
                Trace("tick: scene quiet");
                if (_link != null)
                {
                    _link.Poll(now);
                    // A checkpoint retry is not a scene. The frame the script comes
                    // back closed both games, so this tick does not ask about
                    // people, blips, or the scene. It does keep her last position
                    // going out: twenty seconds of silence made the guest the
                    // area owner, and Find Lenny stopped where it was.
                    if (_link.IAmHost && _link.State == LinkState.Connected)
                    {
                        _cutscenes.HoldNotice(_link, now);
                        // Her speakers stay on through the settle and the scene. This
                        // reads the capture map only. Asking the game who is talking
                        // here is what closed her, and stopping the send for those
                        // 20 s is the 501-frame hole on his side.
                        if (MissionProbe.RunningName != null)
                            _speech.Tick(_link, true, false);
                        if (_haveState && now - _lastSendMs >= _sendEveryMs)
                        {
                            _lastSendMs = now;
                            var held = _sentState;
                            held.TimeMs = (int)now;
                            _link.SendState(held);
                        }
                        _waypoints.Tick(_link, now);
                        _assist.QuietTick(_link, now);
                    }
                    _posse.Hold(_link, 0);
                }
                return;
            }
            TryAutoConnect();
            if (_link == null) { _hostWorld?.Tick(null, now); return; }
            if (_travelPending) { _travelPending = false; TravelTo(_travelTo, _travelName); }
            if (_teleportPending && !MissionProbe.InMissionScene && !MissionProbe.HostQuiet && !Cutscenes.Playing)
            {
                _teleportPending = false;
                TravelTo(_teleportAt, _teleportName, "teleported to");
            }
            if (_roomByName != null) JoinRoomByName();
            long gap = _lastTickMs == 0 ? 0 : now - _lastTickMs;
            _lastTickMs = now;
            if (gap > 2000)
            {
                // The gap was ours (pause menu, alt-tab, loading): the receiver dropped the partners'
                // positions meanwhile, so give them a fresh 20 s before they count as away, and
                // models asked for just before it their 15 s again.
                Log($"tick gap {gap} ms (pause menu, alt-tab or loading)");
                foreach (var r in _remotes.Values) r.HeardMs = now;
                _mirror.AfterGap();
                foreach (var bm in _bubbleMirrors.Values) bm.AfterGap();
            }
            _missionRoles.Tick(now);
            _dialogueLog.Tick(now);
            _missionRec?.Tick(now, h => _remotes.Values.Any(r => r.Puppet != null && r.Puppet.Handle == h) ? "partner" : null);
            if (!Sync.OwnMissionsAsGuest && _link != null && _link.State == LinkState.Connected && !_link.IAmHost)
                _cutscenes.SilenceLive();
            var meTick = Game.Player?.Character;
            bool playerDead = meTick != null && meTick.Exists() && ENTITY.IS_ENTITY_DEAD(meTick.Handle);
            bool blockOwn = StoryPull.ShouldBlockOwnMissions(
                Sync.OwnMissionsAsGuest,
                _link != null && _link.State == LinkState.Connected && !_link.IAmHost,
                _hostWorld != null && _hostWorld.InHostStory,
                _hostWorld != null && _hostWorld.RestartingOwnMission);
            bool allowFlowSuppress = StoryPull.ShouldSuppressFlow(
                blockOwn,
                _hostWorld != null && _hostWorld.InHostStory,
                _hostWorld != null && _hostWorld.RestartingOwnMission,
                playerDead);
            _missionBlock.Tick(blockOwn, allowFlowSuppress, now);
            OwnMissionWarning(now);
            PlayerTruce.ClearIfStory();
            _tables.Tick(_link, now);
            Activities.Tick(_link, now);   // after the tables: its Busy counts theirs
            string note = _builtIn?.TakeNote();
            if (note != null) Say(note);
            var meNow = Game.Player.Character;
            if (meNow != null && meNow.Exists()) { string un = _updater?.TakeNote(); if (un != null) Say(un); }   // not over a loading screen
            if (meNow != null && meNow.Exists() && !PickList.IsOpen && _updater?.TakeMoved() == true)   // the new loader is in place
                PickList.Open("Co-op: restart the game", new List<(string, Action)> { ("OK, I'll restart the game", null) }, null,
                              "Co-op moved to its new loader. Close the game and start it again (Insert isn't enough). Settings stay.", 5000);
#if !NET48
            if (_shdnOff && meNow != null && meNow.Exists() && !PickList.IsOpen)
            {
                _shdnOff = false;
                PickList.Open("Co-op: restart the game", new List<(string, Action)> { ("OK, I'll restart the game", null) }, null,
                              "Co-op switched off ScriptHookRDRDotNet: your scripts\\ mods (like enRage) run through the co-op loader from now on. Close the game and start it again (Insert isn't enough).", 5000);
            }
#endif
            if (_byNameNoteLeft > 0 && meNow != null && meNow.Exists() && now > 15000 && now - _byNameNoteMs > 6000 && (_byNameNoteLeft < 3 || ENTITY.GET_ENTITY_SPEED(meNow.Handle) > 0.5f)) { _byNameNoteMs = now; _byNameNoteLeft--; Say(_byNameNote); }   // the game hides the text while you stand idle after loading: from the first move
            if (_menuLater && _haveState && (_sentState.Flags & StateFlags.ScreenFaded) == 0
                && !MissionProbe.HostQuiet && !MissionProbe.RestartHold && !MissionProbe.EntityHold && !MissionProbe.InMissionScene)
            {
                _menuLater = false;
                _menuWaitSaid = false;
                _browser.Toggle();
            }
            if (PickList.IsOpen) PickList.Tick();
            if (_browser.IsOpen)
            {
                var room = _browser.Tick(_password, out string pw);
                if (room != null) SwitchTo(room, pw);
            }
            _chat.Tick(_link, now);
            PokerWatch.Tick(now);
            _cutsceneTest.Tick(now);
            _softsave.Tick(now);
            PokerWatch.FrameTick();
            if (!_enrageNoticeShown && now > 20000)   // once, when the game is up: the loader found an enRage the co-op patch doesn't fit
            {
                _enrageNoticeShown = true;
                if (AppDomain.CurrentDomain.GetData("rdr2coop.enrageNotice") is string notice) { Say(notice); Log(notice); }
            }
            Trace("tick: poll");
            _link.Poll(now);
            if (gap > 2000) _explosions.Clear();   // partners' blasts kept while we were frozen: long over, not into the game now
            Trace("tick: host world");
            _hostWorld.Tick(_link, now);   // every frame, connected or not: a dropped link takes the guest's own story back
            // A story swap or a loading screen, and two seconds after: CREATE_PED in that window aborted a rejoin.
            int gate = Peds.Gate.Update(now, HostWorld.Swapping || DLC.GET_IS_LOADING_SCREEN_ACTIVE());
            if (gate != 0 && _link.State == LinkState.Connected)
                Log(gate < 0 ? "world gate: closed (" + (HostWorld.Swapping ? "story swap" : "loading screen") + "): no copies or stand-ins until the world settles"
                             : "world gate: open again");
            _achievements.Tick(_link, _hostWorld, now);
            SlowMo.Tick(_link, now);
#if !NET48
            EnrageGuest.Tick(_link.State == LinkState.Connected && !_link.IAmHost && _link.Roster.Count > 1, now);
#endif
            if (_link.State != LinkState.Connected)
            {
                if (!_noAnswerSaid && _callAt != 0 && unchecked(Environment.TickCount - _callAt) >= 15000)
                {
                    _noAnswerSaid = true;
                    _status = "Co-op: sent, no reply from " + _callWhere;
                    Log("sent, no reply from " + _callWhere);
                    Say(_status);
                }
                _assist.RestoreMap();
                return;
            }
            if (!Peds.Gate.Open) return;

            var me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            byte myId = _link.MyId;
            var myPos = ToNet(me.Position);

            Trace("tick: authority");
            // Whose game runs our area?
            var others = new Dictionary<byte, OtherPlayer>();
            foreach (var kv in _remotes)
                if (kv.Value.HasLast)
                {
                    long silent = now - kv.Value.HeardMs;
                    bool cutsceneHold = (kv.Value.Last.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0 && silent < Authority.CutsceneAwayMs;
                    // An alt-tab under 3 minutes is a pause. The guest does not become the area owner for it.
                    bool hostPause = kv.Key == _link.HostId && silent < Authority.CutsceneAwayMs;
                    others[kv.Key] = new OtherPlayer { Position = kv.Value.Last.Position, Following = kv.Value.Last.Following,
                                                       Away = silent > Authority.AwayMs && !cutsceneHold && !hostPause };
                }
            byte owner = Authority.Pick(myId, myPos, _link.HostId, others, _owner == 0 ? myId : _owner);
            if (Activities.Busy && !Tables.Seated && !MissionProbe.StoryMission) owner = myId;   // in a mini-game or activity our own game runs our area (a mod table, and a story mission, keep the shared world)

            // Bubbles: our own world always runs; linked players' worlds show next to it. The old area owner stays only
            // as the lead (trains, doors, law, respawn) and for the host's story missions (strict follow, as before).
            bool hostInMission = _remotes.TryGetValue(_link.HostId, out var hm) && hm.HasLast && (hm.Last.Flags & StateFlags.InMission) != 0;
            bool hostAway = !_remotes.TryGetValue(_link.HostId, out var missionHost) || !missionHost.HasLast
                || now - missionHost.HeardMs > Authority.AwayMs;
            owner = Authority.HoldMission(owner, myId, _link.HostId, hostInMission, hostAway);
            bool nearHost = owner == _link.HostId;   // the host's game runs our area (Authority's own distance), as strict follow always meant
            // Every player in the session has to have it on (StateFlags.Bubbles), or the old shared area runs for everyone
            // (someone still joining, with no state yet, doesn't flip it off for a frame).
            bool everyone = _link.Roster.Where(p => p.Id != myId).All(p => !_remotes.TryGetValue(p.Id, out var br) || !br.HasLast || (br.Last.Flags & StateFlags.Bubbles) != 0);
            bool bubble = Sync.Bubbles && everyone && !Bubbles.StrictFollow(_link.IAmHost, _party.IsMember, hostInMission, nearHost);
            if (bubble != _bubbleMode)
            {
                Log(bubble ? "bubbles: on (our own world runs, linked players' worlds show alongside)"
                    : !Sync.Bubbles ? "bubbles: off" : !everyone ? "bubbles: off for now (not everyone in the session has [Gameplay] Bubbles=Yes)" : "bubbles: off for now (strict follow: the host's story mission)");
                if (bubble) _mirror.Clear(); else ClearBubbleMirrors();
                _bubbleMode = bubble;
                MirrorWorld.Bubbles = bubble;
            }
            if (bubble)
            {
                var was = new HashSet<byte>(_linked);
                _linked.Clear();
                foreach (var kv in others) if (Bubbles.Linked(myPos, kv.Value, was.Contains(kv.Key))) _linked.Add(kv.Key);
                foreach (var id in _linked.Where(id => !was.Contains(id))) Log($"bubbles: linked with {_link.NameOf(id)}");
                foreach (var id in was.Where(id => !_linked.Contains(id))) { Log($"bubbles: unlinked from {(_link.NameOf(id) is var who && who != "?" ? who : $"player {id} (left)")}"); _doubles.Forget(id); if (_bubbleMirrors.TryGetValue(id, out var gone)) { gone.Clear(); _bubbleMirrors.Remove(id); } }
            }
            bool hostPaused = false;
            if (!_link.IAmHost && _remotes.TryGetValue(_link.HostId, out var pausedHost) && pausedHost.HasLast)
            {
                long silent = now - pausedHost.HeardMs;
                hostPaused = owner == _link.HostId && silent > Authority.AwayMs && silent < Authority.CutsceneAwayMs;
            }
            if (hostPaused != MirrorWorld.AllowAmbient)
                Log(hostPaused ? "pause: the host is paused: our nearby world runs" : "pause: the host is back: our nearby crowd goes, so hers is not doubled");
            MirrorWorld.AllowAmbient = hostPaused;
            if (owner != _owner)
            {
                if (!bubble) _mirror.Clear();
                if (_owner != 0 && !bubble) Say(owner == myId ? "Co-op: your game runs this area" : $"Co-op: sharing {_link.NameOf(owner)}'s world");
                string why = owner != myId || _link.IAmHost ? ""
                    : Activities.Busy && !Tables.Seated ? " (we're busy with an activity: our game runs it)"
                    : $" ({Authority.WhyOwn(myPos, _link.HostId, others, _owner == 0 ? myId : _owner)})";
                Log($"area owner {_owner} -> {owner}{why}");
                _owner = owner;
            }

            AimSender.CountShots(me.Handle);
            if (!MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet
                && !MissionProbe.InMissionScene && !MissionProbe.ReleaseTick)
            {
                bool door = DoorShop();
                if (door && !_atDoor)
                {
                    _doorPos = me.Position;
                    _doorHeading = me.Heading;
                    _atDoor = true;
                    Log(ShopTill.ParkOutside(InStory(), GunsmithOpen()) ? "shop: waiting at the door" : "shop: gun store, the other screen sees inside");
                    var here = me.Position;
                    long cell = SessionBoard.Cell(here.X, here.Y, here.Z);
                    int till = SessionLife.Till(cell, false);
                    if (till == 1)
                    {
                        _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, ShopTill.Line(cell));
                        Say("Co-op: the register is yours.");
                    }
                    else if (till < 0) Say("Co-op: that register is already taken.");
                }
                else if (!door) _atDoor = false;
                bool box = OtherShop();
                if (box && !_atBox)
                {
                    _atBox = true;
                    var here = me.Position;
                    long cell = SessionBoard.Cell(here.X, here.Y, here.Z);
                    int till = SessionLife.Till(cell, false);
                    if (till == 1)
                    {
                        _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, ShopTill.Line(cell));
                        Say("Co-op: that counter is yours.");
                    }
                    else if (till < 0) Say("Co-op: that counter is already taken.");
                }
                else if (!box) _atBox = false;
            }
            if (now - _lastSendMs >= _sendEveryMs)
            {
                _lastSendMs = now;
                Trace("tick: capture");
                var s = Capture(me, now);
                s.Following = owner == myId ? (byte)0 : owner;
                if (Sync.Bubbles) s.Flags |= StateFlags.Bubbles;
                int veh = Peds.VehicleOf(me.Handle);
                if (veh != 0)
                {
                    int named = veh;
                    int carriage = -1;
                    bool rideHeld = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                        || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
                    if (!rideHeld && TrainDrive.PartOf(veh, out int engine, out carriage)) named = engine;
                    // Vehicle ids live in the area owner's id space. A carriage uses its engine's id.
                    if (bubble)
                    {
                        // Bubbles: every game has its own vehicles; say whose world this one is in.
                        s.VehicleOwner = myId;
                        s.VehicleId = 0;
                        if (OwnedWorld.Skip.Contains(named) || OwnedWorld.Skip.Contains(veh))
                        {
                            foreach (var kv in _bubbleMirrors)
                            {
                                ushort vid = kv.Value.IdOfVehicle(named);
                                if (vid == 0) vid = kv.Value.IdOfVehicle(veh);
                                if (vid != 0) { s.VehicleOwner = kv.Key; s.VehicleId = vid; break; }
                            }
                        }
                        else s.VehicleId = _owned.IdForVehicle(named);
                    }
                    else { s.VehicleOwner = owner; s.VehicleId = owner == myId ? _owned.IdForVehicle(named) : _mirror.IdOfVehicle(named); }
                    s.Seat = Peds.SeatOf(veh, me.Handle);
                    if (carriage >= 0) s.Seat = (sbyte)Math.Min(127, carriage + 1);   // seat > 0 is that carriage; 0 is its first bench
                    if (s.Seat == -1)
                    {
                        // We drive: the game that owns the vehicle steers its real one after ours
                        // (a train by our seat alone: older versions would push it like a wagon).
                        if (!Sync.Trains || !TrainDrive.IsTrain(veh)) s.Flags |= StateFlags.Driving;
                        s.MountPosition = ToNet(Peds.Position(veh));
                        s.MountHeading = ENTITY.GET_ENTITY_ROTATION(veh, 2).Z;
                        s.Velocity = ToNet(ENTITY.GET_ENTITY_VELOCITY(veh, 0));
                    }
                }
                Activities.Outgoing(ref s);
                if (_atDoor)
                {
                    if (ShopTill.ParkOutside(InStory(), GunsmithOpen()))
                    {
                        s.Position = ToNet(_doorPos);
                        s.Heading = _doorHeading;
                        s.Velocity = default(Vec3);
                        s.Flags &= ~(StateFlags.ScreenFaded | StateFlags.InCutscene | StateFlags.Mounted | StateFlags.Driving);
                        s.MountModel = 0;
                        s.VehicleId = 0;
                        s.Seat = 0;
                    }
                    else s.Flags &= ~(StateFlags.ScreenFaded | StateFlags.InCutscene);
                }
                if (HUD.IS_PAUSE_MENU_ACTIVE() && _haveState)
                {
                    var keep = _sentState;
                    keep.Seq = s.Seq;
                    keep.TimeMs = s.TimeMs;
                    keep.Health = s.Health;
                    keep.Shots = s.Shots;
                    s = keep;
                    if (!_wildSent)
                    {
                        _wildSent = true;
                        Log("map: kept the ride; the pause map does not move anyone");
                    }
                }
                else if (_haveState)
                {
                    float dt = Math.Max(0.016f, _sendEveryMs / 1000f);
                    var from = (_sentState.Flags & StateFlags.Mounted) != 0 ? _sentState.MountPosition : _sentState.Position;
                    var to = (s.Flags & StateFlags.Mounted) != 0 ? s.MountPosition : s.Position;
                    if (RideGuard.Thrown(from, to, s.Velocity, dt))
                    {
                        bool climb = to.Z - from.Z > 18f;
                        if (_rejectSince == 0 || Vec3.Distance(_rejectAt, to) > 3f)
                        {
                            _rejectAt = to;
                            _rejectSince = now;
                        }
                        bool settled = !climb && now - _rejectSince >= 1000;
                        if (!settled)
                        {
                            s.Position = _sentState.Position;
                            s.MountPosition = _sentState.MountPosition;
                            s.Heading = _sentState.Heading;
                            s.MountHeading = _sentState.MountHeading;
                            s.Velocity = default(Vec3);
                            s.Flags = (s.Flags & ~StateFlags.Mounted) | (_sentState.Flags & StateFlags.Mounted);
                            s.MountModel = _sentState.MountModel;
                            s.RidingWith = _sentState.RidingWith;
                            if (!_wildSent)
                            {
                                _wildSent = true;
                                Log("map: kept the last position; the ride had been thrown");
                            }
                        }
                        else _rejectSince = 0;
                    }
                    else { _wildSent = false; _rejectSince = 0; }
                }
                s.Velocity = RideGuard.Calm(s.Velocity);
                _sentState = s;
                _haveState = true;
                _link.SendState(s);
            }
            if (_link.State == LinkState.Connected && now - _lastSendMs > 2000 && (_lastSendMs != 0 || now > 5000) && !_notSendingSaid)
            {
                _notSendingSaid = true;
                Log("not sending");
            }

            Trace("tick: look");
            SelfLook.Tick(now);
            // A shop's preview changes every click. The worn set goes out when the shop closes.
            bool shopHeld = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene;
            bool shop = shopHeld ? _shopOpen : ShopOpen();
            if (shop) _shopOpen = true;
            else if (_shopOpen) { _shopOpen = false; _lookSender.Resend(); }
            // Our look, when it changes. Not on a hold: capturing the look is a native.
            // With AppearAs, only while we are wearing that model.
            bool lookHeld = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!shop && !lookHeld && (_appearAs == 0 || ENTITY.GET_ENTITY_MODEL(me.Handle) == _appearAs) && now - _lastLookCheck > 2000)
            {
                _lastLookCheck = now;
                var look = Looks.Capture(me.Handle);
                if (_appearAs != 0) look.Model = _appearAs;   // the named model, with the clothes we are wearing
                if (_lookSender.ShouldSend(look.Signature(), now, out bool changed))
                {
                    if (changed) Log($"our look: {look.Tags.Count} pieces");
                    _link.SendAppearance(look);
                }
                int pieces = look.Tags == null ? 0 : look.Tags.Count;
                if (DropStay.HatFell(_lookPieces, pieces))
                {
                    var hat = me.Position;
                    _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, DropStay.Line('h', hat.X, hat.Y, hat.Z));
                }
                _lookPieces = pieces;
            }

            // Our own horse's look, while we ride it (a horse's look is an EntityLook with id 0).
            if (!lookHeld && now - _lastMountCheck > 2000)
            {
                _lastMountCheck = now;
                int mount = me.IsOnMount && me.CurrentMount != null && RideDouble.With == 0 ? me.CurrentMount.Handle : 0;   // riding double: not our horse
                if (mount != 0)
                {
                    var look = Looks.Capture(mount);
                    uint sig = look.Signature();
                    if (sig != _mountSig || now - _lastMountSent > 15000)
                    {
                        _mountSig = sig;
                        _lastMountSent = now;
                        _link.SendEntityLook(MountLookId, look);
                    }
                }
            }

            // Puppets for everyone close enough to be in a loaded area.
            var puppets = new Dictionary<byte, Puppet>();
            foreach (var kv in _remotes)
            {
                var r = kv.Value;
                if (!r.HasLast || Vec3.Distance(r.Last.Position, myPos) > PuppetRange)
                {
                    r.Puppet?.Delete();
                    r.Puppet = null;
                    FarMarker(r, kv.Key, now);
                    ShowHeat(r);
                    ShowSkin(r);
                    continue;
                }
                Blips.Remove(ref r.FarBlip);   // close enough: the puppet carries their marker
                ShowHeat(r);
                ShowSkin(r);
                r.FarMission = false;
                var st = r.Interp.Sample(now);
                st.Velocity = RideGuard.Calm(st.Velocity);
                var stood = (st.Flags & StateFlags.Mounted) != 0 ? st.MountPosition : st.Position;
                if (r.HasAnchor)
                {
                    float dt = Math.Max(0.016f, (now - r.AnchorMs) / 1000f);
                    if (RideGuard.Thrown(r.Anchor, stood, st.Velocity, dt))
                    {
                        if ((st.Flags & StateFlags.Mounted) != 0) st.MountPosition = r.Anchor;
                        else st.Position = r.Anchor;
                        st.Velocity = default(Vec3);
                        if (!r.WildSaid)
                        {
                            r.WildSaid = true;
                            Log($"{_link.NameOf(kv.Key)}: ignored a jump (the map, or a packet that skipped)");
                        }
                    }
                    else
                    {
                        if (Vec3.Distance(r.Anchor, stood) > 0.5f) r.AnchorMs = now;
                        r.Anchor = stood;
                        r.WildSaid = false;
                    }
                }
                else { r.Anchor = stood; r.AnchorMs = now; r.HasAnchor = true; }
                if (r.Puppet == null || r.Puppet.PedModel != st.PedModel)
                {
                    Trace($"puppet {kv.Key}: spawn");
                    r.Puppet?.Delete();
                    r.Puppet = Puppet.Spawn(st.PedModel, ENTITY.GET_ENTITY_MODEL(me.Handle), ToGame(st.Position), st.Heading, _link.NameOf(kv.Key));
                    r.AppliedLook = 0;
                    r.AppliedTags = 0;
                    r.AppliedWeapon = 0;
                    r.AppliedOffhand = 0;
                    if (r.Puppet == null) continue;   // model still streaming; try next tick
                }
                // Their clothes, once we have them (only for the same model).
                // Same look again: a fight can drop the coat or the mustache off the stand-in.
                // Rebuilding the clothes resets the pose, so not more than once in 5 s, and not on a hold.
                bool wornHeld = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                    || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
                // Rebuilding clothes resets the pose. An unchanged outfit used to be rebuilt
                // every 8 s, so the stand-in froze in a T-pose on a loop, and a rider came off.
                bool ridingNow = r.HasLast && (r.Last.Flags & StateFlags.Mounted) != 0;
                bool wornAgain = r.HasLook && (r.Look.Signature() != r.AppliedLook || (!ridingNow && now - r.LookAppliedMs > 60000));
                int pieceWait = LookPace.WaitMs(r.AppliedTags, r.Look.Tags == null ? 0 : r.Look.Tags.Count);
                if (!wornHeld && wornAgain && r.Look.Model == r.Puppet.PedModel && now - r.LookAppliedMs > pieceWait)
                {
                    Trace($"puppet {kv.Key}: look");
                    Looks.Apply(r.Puppet.Handle, r.Look);
                    if ((st.Pose & PoseFlags.Crouching) != 0
                        && !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet && !MissionProbe.InMissionScene)
                        PED._SET_PED_CROUCH_MOVEMENT(r.Puppet.Handle, true, 0, false);   // a rebuild stands them up
                    r.AppliedLook = r.Look.Signature();
                    r.AppliedTags = r.Look.Tags == null ? 0 : r.Look.Tags.Count;
                    r.LookAppliedMs = now;
                    Log($"{_link.NameOf(kv.Key)}'s look applied ({r.Look.Tags.Count} pieces)");
                }
                // The weapon in their hand (the author: "add the showing of the weapons").
                bool weaponQuiet = MissionProbe.QuietNatives || MissionProbe.WeaponQuiet;
                if (r.Last.Weapon != 0 && r.Last.Weapon != r.LoggedWeapon) { r.LoggedWeapon = r.Last.Weapon; Log($"{_link.NameOf(kv.Key)} holds weapon {r.Last.Weapon:X8}"); }
                if (!weaponQuiet && (r.Last.Pose & PoseFlags.Aiming) != 0 && !r.LoggedAim) { r.LoggedAim = true; Log($"{_link.NameOf(kv.Key)} aims (weapon {r.Last.Weapon:X8}; their stand-in holds {Peds.CurrentWeapon(r.Puppet.Handle):X8})"); }
                r.Puppet.Tackling = (st.Pose & PoseFlags.Tackling) != 0;
                bool rearLasso = r.Last.RidingWith != 0 && (r.Last.Pose & PoseFlags.Aiming) != 0 && LassoThrow.IsLasso(r.Last.Weapon);
                if (rearLasso) { if (r.LassoSince == 0) r.LassoSince = now; }
                else r.LassoSince = 0;
                bool lassoFlicker = rearLasso && LassoThrow.RearFlicker(true, true, true, now - r.LassoSince);
                r.Puppet.Lassoing = !lassoFlicker && LassoThrow.IsLasso(st.Weapon)
                    && (st.Pose & (PoseFlags.Aiming | PoseFlags.Lassoing | PoseFlags.Hogtying | PoseFlags.Dragging)) != 0;
                if (_dynamite == 0) _dynamite = MISC.GET_HASH_KEY("WEAPON_THROWN_DYNAMITE");
                bool fuseQuiet = weaponQuiet || MissionProbe.EntityHold || MissionProbe.RestartHold
                    || MissionProbe.HostQuiet || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
                bool fuseLit = !fuseQuiet && FuseHeard.Lit(kv.Key, now);
                uint hand = FuseHeard.Hand(r.Last.Weapon, _dynamite, fuseLit);
                uint offhand = fuseLit && hand != r.Last.Weapon ? 0u : r.Last.Offhand;
                bool aimingNow = (st.Pose & PoseFlags.Aiming) != 0;
                if (!weaponQuiet && !lassoFlicker)
                    r.Puppet.ShowSheath(SheathHeard.On(kv.Key), aimingNow);
                if (r.Puppet.PullWeapon) { r.AppliedWeapon = 0; r.Puppet.TookWeapon(); }
                if (!weaponQuiet && !lassoFlicker && (hand != r.AppliedWeapon || offhand != r.AppliedOffhand) && now - r.WeaponTryMs > 300)
                {
                    r.WeaponTryMs = now;
                    bool main = hand == r.AppliedWeapon || r.Puppet.ShowWeapon(hand);
                    bool off = main && r.Puppet.ShowOffhand(hand, offhand);
                    if (main && off)
                    {
                        if (offhand != 0 && offhand != r.AppliedOffhand)
                            Log($"{_link.NameOf(kv.Key)} dual wields {offhand:X8} with {hand:X8}");
                        r.AppliedWeapon = hand;
                        r.AppliedOffhand = offhand;
                        r.WeaponWaitSince = -1;
                    }
                    else if (r.WeaponWaitSince < 0) r.WeaponWaitSince = now;
                    else if (now - r.WeaponWaitSince > 5000) { Log($"weapon {r.Last.Weapon:X8} for {_link.NameOf(kv.Key)} not shown in 5 s (asset loaded {WEAPON._HAS_WEAPON_ASSET_LOADED(r.Last.Weapon)}, their stand-in holds {Peds.CurrentWeapon(r.Puppet.Handle):X8}); still trying"); r.WeaponWaitSince = now; }
                }
                if (!weaponQuiet && !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet
                    && !MissionProbe.InMissionScene && !MissionProbe.ReleaseTick)
                    r.Puppet.ShowSling(SlingHeard.For(kv.Key));
                if (Visuals.Wear) Wear.Show(kv.Key, r.Puppet.Handle, r.AppliedLook, r.Last, now);   // wet, muddy or bloody clothes
                bool hold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene;
                bool riding = (r.Last.Flags & StateFlags.Mounted) != 0 || r.Last.RidingWith != 0;
                bool quiet = r.HasLast && now - r.HeardMs > (riding ? 15000 : 2000);
                if (quiet && !r.QuietSaid) { r.QuietSaid = true; Log($"{_link.NameOf(kv.Key)} is not sending"); }
                if (!hold && quiet)
                {
                    r.Puppet.SetShown(false);   // no packet for 2s: hidden, not frozen on the road
                    continue;
                }
                if (!hold) r.Puppet.SetShown(true);
                if ((r.Last.Flags & StateFlags.Dead) != 0 && !r.DeadSaid)
                {
                    r.DeadSaid = true;
                    Log($"stand-in {_link.NameOf(kv.Key)} dead");
                }
                if (!r.DeadSaid && !hold && r.Last.Velocity.Length > 1f && ENTITY.GET_ENTITY_SPEED(r.Puppet.Handle) < 0.2f)
                {
                    if (r.BindSince == 0) r.BindSince = now;
                    else if (!r.BindSaid && now - r.BindSince >= 3000)
                    {
                        r.BindSaid = true;
                        Log($"stand-in {_link.NameOf(kv.Key)} bind pose 3s, outfit {r.AppliedLook:X8}");
                        r.Interp.Snap();
                        st = r.Interp.Sample(now);
                    }
                }
                else r.BindSince = 0;
                Trace($"puppet {kv.Key}: follow");
                AimAtBody(ref st);
                int vehicle = VehicleFor(r.Last, kv.Key, owner, myId);
                if (!hold && !MissionProbe.ReleaseTick && !MissionProbe.StoryMission && vehicle != 0
                    && TeamHeard.For(kv.Key, now, out int looseHarness))
                {
                    try
                    {
                        if (VEHICLE.IS_DRAFT_VEHICLE(vehicle))
                        {
                            VEHICLE._SET_DRAFT_VEHICLE_ANIMALS_CAN_DETACH(vehicle, true);
                            VEHICLE._DETACH_DRAFT_VEHICLE_HARNESS_FROM_INDEX(vehicle, looseHarness);
                            TeamHeard.Spent(kv.Key);
                        }
                    }
                    catch (Exception) { }
                }
                bool missingCarriage = false;
                int ride = vehicle;
                var aboard = st;
                if (vehicle != 0 && st.Seat > 0 && TrainDrive.IsTrain(vehicle))
                {
                    if (hold || MissionProbe.ReleaseTick) missingCarriage = true;
                    else
                    {
                        int car = VEHICLE.GET_TRAIN_CARRIAGE(vehicle, st.Seat - 1);
                        if (car == 0) missingCarriage = true;
                        else { ride = car; aboard.Seat = 0; }   // the carriage's own first bench, not the engine
                    }
                }
                Activities.ShowFire(r.Puppet, st, ref r.Fire);
                r.Puppet.Who = kv.Key;
                if (missingCarriage && !hold)
                {
                    var beside = Peds.Position(vehicle);
                    ENTITY.SET_ENTITY_COORDS(r.Puppet.Handle, new Vector3(beside.X + 2.5f, beside.Y, beside.Z), false, false, false, false);
                }
                // Sitting behind someone (ride double): seated, not steered; its shots still show.
                if (missingCarriage) { }   // beside the train: not seated in the air, and not steered
                else if (_ride.Carry(kv.Key, r.Puppet, st, myId, _remotes.TryGetValue(st.RidingWith, out var rider) ? rider.Puppet : null, now))
                {
                    r.Puppet.ShowShots(st, now);
                    r.Puppet.RearAim(st, now);
                    r.Puppet.ShowDrag(st, now);
                }
                else if (Activities.PartnerFishing(kv.Key) && !MissionProbe.StoryMission)
                {
                    if (!hold) Activities.ShowFishing(r.Puppet, st, now);
                }
                else if (SeatShare.Taken(aboard.VehicleId, aboard.Seat, _sentState.VehicleId, _sentState.Seat)
                    && aboard.VehicleOwner == _sentState.VehicleOwner)
                    r.Puppet.Follow(aboard, now, 0);   // that seat is ours
                else if (!_tables.Sit(kv.Key, r.Puppet, st, now)) r.Puppet.Follow(aboard, now, ride);   // at a card table: seated there, not steered
                r.Puppet.Carried.Show(r.Puppet, st, now);   // what they carry (Visuals.Carrying): no order of its own, it rides along whichever of those steered
                if (!hold && !MissionProbe.ReleaseTick && !MissionProbe.WeaponQuiet && !MissionProbe.StoryMission)
                    WagonLoad.Show(kv.Key, st.VehicleId != 0 ? ride : 0);
                // Their horse's saddle is the look already on the horse packet. The outfit
                // is the one already on their horse in the world snapshot, and only that.
                int horse = r.Puppet.HorseHandle;
                bool quietScene = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                    || MissionProbe.ReleaseTick || Cutscenes.Playing;
                bool horseInScene = horse != 0 && Cutscenes.Scripted.Contains(horse);
                bool scene = quietScene || horseInScene;
                if (!scene && horse != 0)
                {
                    var world = _bubbleMode ? (_bubbleMirrors.TryGetValue(kv.Key, out var bm) ? bm : null)
                        : kv.Key == _owner && _owner != _link.MyId ? _mirror : null;
                    var at = (st.Flags & StateFlags.Mounted) != 0 ? st.MountPosition : st.Position;
                    uint outfit = world != null ? world.PlayerHorseOutfit(r.Puppet.HorseModel, at) : 0;
                    if (outfit != 0 && (outfit != r.AppliedMountOutfit || horse != r.AppliedMountHorse))
                    {
                        Looks.EquipOutfit(horse, outfit);
                        r.AppliedMountOutfit = outfit;
                        r.AppliedMountHorse = horse;
                        r.AppliedMountLook = 0;
                    }
                }
                bool riderOn = (st.Flags & StateFlags.Mounted) != 0;
                bool tackAgain = r.HasMountLook && (r.MountLook.Signature() != r.AppliedMountLook || horse != r.AppliedMountHorse || (!riderOn && now - r.MountLookMs > 60000));
                if (!scene && horse != 0 && r.HasMountLook && r.MountLook.Model == r.Puppet.HorseModel
                    && tackAgain && now - r.MountLookMs > 5000)
                {
                    Looks.Apply(horse, r.MountLook);
                    r.AppliedMountLook = r.MountLook.Signature();
                    r.AppliedMountHorse = horse;
                    r.MountLookMs = now;
                    Log($"{_link.NameOf(kv.Key)}'s horse look applied ({r.MountLook.Tags.Count} pieces)");
                }
                // Our game runs the area and they drive one of our real vehicles:
                // it follows the copy they steer in their game (a train by its speed alone).
                bool ourVehicle = VehicleWorld(r.Last, kv.Key) == myId;   // the vehicle is ours: they drive its copy (or our area's one)
                bool train = ourVehicle && vehicle != 0 && TrainDrive.IsTrain(vehicle);
                bool rideHeld = hold || MissionProbe.ReleaseTick;
                if (!rideHeld && train && Sync.Trains && VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, -1) == r.Puppet.Handle) TrainDrive.FollowDriver(vehicle, st);
                if (!rideHeld && ourVehicle && vehicle != 0 && Peds.Exists(vehicle) && !train && (st.Flags & StateFlags.Driving) != 0
                    && VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, -1) == r.Puppet.Handle)
                {
                    var target = ToGame(st.MountPosition);
                    // Host water only while this game is the host and owns the area. Otherwise the height they sent stays.
                    bool hostAuthority = _link.IAmHost && owner == myId;
                    if (hostAuthority && VEHICLE.IS_THIS_MODEL_A_BOAT(ENTITY.GET_ENTITY_MODEL(vehicle)) && MirrorWorld.WaterAt(target, out float water)) target = new Vector3(target.X, target.Y, water);
                    VehicleSteer.Glide(vehicle, ENTITY.GET_ENTITY_MODEL(vehicle), target, Peds.Position(vehicle), ToGame(st.Velocity),
                        st.MountHeading, !VEHICLE.IS_THIS_MODEL_A_BOAT(ENTITY.GET_ENTITY_MODEL(vehicle)),
                        VEHICLE.IS_DRAFT_VEHICLE(vehicle), r.Puppet.Handle, ref r.LastDriveMs, now);
                }
                Trace($"puppet {kv.Key}: catch hits");
                r.Puppet.SetCatchHits(bubble ? _linked.Contains(kv.Key) : owner == myId && r.Last.Following == myId);
                r.Puppet.AllowLock();
                string lockName = _link.NameOf(kv.Key);
                if (!(_link.IAmHost && MissionProbe.EntityHold)
                    && !Cutscenes.Playing && !Cutscenes.Scripted.Contains(r.Puppet.Handle)
                    && !string.IsNullOrEmpty(lockName) && lockName != "?")
                    PED._SET_PED_PROMPT_NAME(r.Puppet.Handle, lockName);
                puppets[kv.Key] = r.Puppet;
            }
            _law.ShowPursuit(puppets, id => _remotes.TryGetValue(id, out var wr) && wr.HasLast ? wr.Last : (PlayerState?)null, now);
            _law.WatchLocal(_link, now);
            // The browser has the keys. In a mini-game or activity (a card table, fishing, the bath...) no ride starts
            // (and F stays the game's): it counts as being down.
            if (!_browser.IsOpen) _ride.Tick(me.Handle, _down.IsDown || Activities.Busy, puppets, id => _remotes[id].Last, _link, now);
            HorseDup.Tick(now);
            Trace("tick: share with enRage");
            ShareWithEnrage(puppets.Where(kv => kv.Value.Exists).Select(kv => (kv.Value.Handle, _link.NameOf(kv.Key))), (bubble ? _bubbleMirrors.Values.SelectMany(m => m.CopyHandles()) : _mirror.CopyHandles()).Concat(Carrying.Copies), now);

            Melee.Tick(Sync.Brawling && !bubble && owner != myId);

            if (bubble)
            {
                BubbleTick(me, myId, myPos, owner, puppets, others, now);
            }
            else if (owner == myId)
            {
                if (!_mirror.Empty) _mirror.Clear();   // copies belong to a follower only, whatever path made us the owner
                var followers = new Dictionary<byte, Puppet>();
                var positions = new List<Vec3>();
                foreach (var kv in puppets)
                {
                    if (_remotes[kv.Key].Last.Following != myId) continue;
                    followers[kv.Key] = kv.Value;
                    var followed = _remotes[kv.Key].Last;
                    positions.Add(followed.Position);
                    if ((followed.Pose & PoseFlags.Aiming) != 0)
                    {
                        float aimD = Vec3.Distance(followed.Position, followed.AimAt);
                        if (aimD > 8f && aimD < 160f) positions.Add(followed.AimAt);
                    }
                }
                Trace("tick: owned area");
                _owned.Tick(_link, followers, puppets.Values, positions, now);
                TickGuestLaw(puppets, now);
                // The owned-area line is the last thing that tick does. Law, doors, and
                // the hit read are the natives that followed it (9:13:01 PM).
                if (!_owned.LoggedThisTick)
                {
                    if (!MissionProbe.EntityHold)
                    {
                        _law.OwnerTick(_link, followers, now);
                        _doors.Tick(_link, owner, positions, now);
                    }
                    Trace("tick: take hits");
                    foreach (var kv in followers)
                    {
                        int damage = kv.Value.TakeHits(PlayerTruce.AllowHit ? 0 : me.Handle, out int bone);
                        if (damage > 0)
                        {
                            _link.SendHit(kv.Key, 0, (short)Math.Min(damage, short.MaxValue), bone);
                            Blood.Spray(kv.Value.Handle, bone == Hit.HeadBone);
                        }
                    }
                }
            }
            else
            {
                Trace("tick: mirror");
                ushort hostCoach = 0;
                if (MissionProbe.StoryMission && _remotes.TryGetValue(owner, out var coachOwner) && coachOwner.HasLast
                    && (coachOwner.Last.Flags & StateFlags.Driving) != 0 && coachOwner.Last.VehicleId != 0
                    && (coachOwner.Last.VehicleOwner == 0 || coachOwner.Last.VehicleOwner == owner))
                    hostCoach = coachOwner.Last.VehicleId;
                _mirror.Tick(_link, owner, puppets, now, hostCoach);
                if (!_bubbleMode) _owned.SendGuestLaw(_link, puppets, now);
                TickGuestLaw(puppets, now);
                _doors.Tick(_link, owner, null, now);
            }
            Trace("tick: explosions");
            _explosions.Tick(_link, me, owner, puppets, id => _remotes.TryGetValue(id, out var x) && x.HasLast ? x.Last : (PlayerState?)null, now);

            PlayerState? hostState = _remotes.TryGetValue(_link.HostId, out var hr) && hr.HasLast ? hr.Last : (PlayerState?)null;
            if (!_link.IAmHost && hostState.HasValue && MissionProbe.StoryMission)
                ShareDrunk(me.Handle, hostState.Value.Drunk, now);
            if (owner != myId && _remotes.TryGetValue(owner, out var area) && area.HasLast)
                ShareWanted(area.Last, now);
            Trace("tick: party");
            _party.Tick(_link, TableGames.Busy ? null : hostState, now, _down.IsDown);   // at a table: no fading or fetching us
            _assist.MayStart = _party.MayStartMission;
            Trace("tick: cutscenes");
            if (_link.IAmHost) _cutscenes.HostTick(_link, _owned, _missionProbe.Running ?? MissionProbe.TestMission, _party.IsHosting, now);
            else _cutscenes.GuestTick(_party.IsMember && _party.Near, bubble ? BubbleMirror(_link.HostId) : _mirror, id => _remotes.TryGetValue(id, out var cr) && cr.Puppet != null && cr.Puppet.Exists ? cr.Puppet.Handle : 0, _link.HostId, now);
            if (_link.IAmHost) _dialogue.HostTick(_link, _owned, _missionProbe.Running ?? MissionProbe.TestMission, _party.IsHosting, now);
            else _dialogue.GuestTick(Sync.MissionDialogue && (_hostWorld?.InHostStory == true && !HostWorld.Swapping) && _party.IsMember && _party.Near && !Cutscenes.Playing && !MissionProbe.InMissionScene,
                                     bubble ? BubbleMirror(_link.HostId) : _mirror, id => _remotes.TryGetValue(id, out var dr) && dr.Puppet != null && dr.Puppet.Exists ? dr.Puppet.Handle : 0, _link.HostId, now);
            Trace("tick: waypoints");
            _waypoints.Tick(_link, now);
            Trace("tick: mission assist");
            if (_link.IAmHost) _assist.HostTick(_link, id => _remotes.TryGetValue(id, out var x) && x.HasLast ? x.Last : (PlayerState?)null, now);
            else _assist.GuestTick(_link, _party.IsMember, hostState, now);
            _companions.HostTick(_link, _party, id => _remotes.TryGetValue(id, out var x) && x.HasLast ? x.Last : (PlayerState?)null,
                                 id => _remotes.TryGetValue(id, out var x) ? x.Puppet : null, now);   // no-op unless we're the host mid-mission
            if (_link.IAmHost && MissionProbe.InMissionScene) { MissionProbe.BeginQuiet(); return; }
            bool partnerUp = false;
            foreach (var kv in _remotes)
            {
                if (!kv.Value.HasLast) continue;
                if ((kv.Value.Last.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0) { partnerUp = true; break; }
            }
            bool worldBusy = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!worldBusy)
            {
                _campfires.Tick(_link, me, id => _remotes.TryGetValue(id, out var cf) && cf.HasLast ? cf.Last : (PlayerState?)null, now);
                _horseStow.Tick(_link, puppets, now);
            }
            if (!_inviteShown && _link.IAmHost && _builtIn != null && !string.IsNullOrEmpty(_builtIn.ListedAs))
            {
                _inviteShown = true;
                InviteBanner.Show(_builtIn.ListedAs, 20000);
            }
            InviteBanner.Tick(_browser.IsOpen || PickList.IsOpen);
            HitMarker.Draw();
            _posse.Tick(_link, me.Handle, puppets, _speech, now, partnerUp);
            if (!MissionProbe.QuietNatives && !Cutscenes.Playing)
            {
                _feel.Tick(_link, me.Handle, puppets, now);
                _feel.Play(puppets);
                Reactions.Finish();
                SessionLife.Tick(_link, me.Handle, me.Position, now);
            }
            if (!MissionProbe.QuietNatives)
            {
                Func<byte, PlayerState?> stateOf = id => _remotes.TryGetValue(id, out var pr) && pr.HasLast ? pr.Last : (PlayerState?)null;
                Func<byte, Puppet> puppetOf = id => _remotes.TryGetValue(id, out var pr) ? pr.Puppet : null;
                Func<int, ushort> copyOf = h =>
                {
                    if (_link.IAmHost) return _owned.IdOf(h);
                    var world = bubble && _linked.Contains(_link.HostId) ? BubbleMirror(_link.HostId) : _mirror;
                    return world == null ? (ushort)0 : world.NetId(h);
                };
                _jobs.Tick(_link, _owned, stateOf, puppetOf, _down.IsDown, now, copyOf);
                if (owner == myId) _combat.Tick(puppets, myId, _link.IAmHost, _down.IsDown, stateOf, id => _link.NameOf(id), now);
                _travel.Tick(_link, MissionProbe.StoryMission, now);
                if (_haveState)
                {
                    var self = _sentState;
                    if (_down.IsDown) self.Flags |= StateFlags.Downed;
                    _loot.Tick(_link, self, stateOf, now);
                    _support.Tick(_link, self, stateOf, _down, now);
                    _hud.Tick(_link, myPos, stateOf, id => id == _link.HostId ? "Host" : "Guest",
                        DownedNear(me.Position), _reviveKey.ToString(), _link.IAmHost ? "Host" : "Guest", _jobs.Objective, now);
                }
            }
            // Her speakers, for the whole mission. Not gated on "someone is talking":
            // that question is what closed her when Lenny spoke. Half a second after
            // the card, so it is not on the tick that used to die.
            _speech.Tick(_link, _posse.Heard, MissionProbe.InMissionScene || MissionProbe.HostQuiet || _posse.FreshMission(500), _posse.ReleaseTap);
            Trace("tick: enRage link");
            _enrage.Tick(_link, _down.IsDown, now);
            // A saloon full of enRage plates is the nametag spam. The partner's
            // own tag still draws. Not during her mission, and not on a letterbox.
            if (!Cutscenes.Playing && !MissionProbe.StoryMission)
            {
                if (bubble) { if (_linked.Contains(_link.HostId) && !TableGames.Busy) _enrage.DrawNames(_link.HostId, BubbleMirror(_link.HostId).HandleOf); }
                else if (owner != myId && !TableGames.Busy) _enrage.DrawNames(owner, _mirror.HandleOf);
            }
            // Not on her for the first seconds after a scene: that tick is the one
            // that closed her. His side keeps it, including her gang and the NPCs
            // copied onto his game.
            if (!MissionProbe.InMissionScene && !MissionProbe.SceneSettling
                && !(_link.IAmHost && _posse.FreshMission(20000)))
            {
                int pl = PLAYER.PLAYER_ID();
                PLAYER.SET_PLAYER_LOCKON(pl, true);
                PLAYER.SET_LOCKON_TO_FRIENDLY_PLAYERS(pl, true);
                if (!_link.IAmHost) Puppet.AllowPlayerLock(me.Handle);
            }
            if (Visuals.Names && !TableGames.Busy && !Cutscenes.Playing)
                NameTags.Draw(puppets, _link.NameOf, me.Position, id => _remotes.TryGetValue(id, out var nr) && nr.HasLast ? nr.Last.Honor : (byte)0);
            if (_link.IAmHost) _env.HostTick(_link, now);

            Trace("tick: down");
            // Down / revive.
            Vector3? ownerPos = owner != myId && _remotes.TryGetValue(owner, out var or) && or.HasLast ? ToGame(or.Last.Position) : (Vector3?)null;
            bool ownerHidden = owner != myId && _remotes.TryGetValue(owner, out var oh) && oh.HasLast && (oh.Last.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0;
            // Party down (26 Oct): everyone in the session can go down; the game's own death only once all are down.
            var partnerIds = _link.Roster.Where(p => p.Id != myId).Select(p => p.Id).ToList();
            bool allOthersDown = PartyDown.AllDown(partnerIds.Select(id => _remotes.TryGetValue(id, out var dr) && dr.HasLast && (dr.Last.Flags & (StateFlags.Downed | StateFlags.Dead)) != 0));
            bool settle = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene;
            bool fight = false;
            if (!settle)
                fight = bubble ? _owned.CombatNear(me.Position, 60f, now) || _bubbleMirrors.Values.Any(m => m.CombatNear(me.Position, 150f))
                       : owner != myId ? _mirror.CombatNear(me.Position, 150f) : _owned.CombatNear(me.Position, 60f, now);
            if (!TableGames.Busy) _down.Tick(owner != myId, ownerPos, fight, ownerHidden, _link.NameOf(owner), partnerIds.Count, allOthersDown, now);
            if (_down.IsDown) SessionLife.Bleed(_link, _down.SecondsLeft(now), now);
            _spectate.Tick(_down.IsDown || me.IsDead, _link, id => _remotes.TryGetValue(id, out var sr) && sr.Puppet != null && sr.Puppet.Exists ? sr.Puppet.Handle : 0, now);
            var downed = DownedNear(me.Position);
            if (downed != 0 && now - _lastRevivePrompt > 2000)
            {
                _lastRevivePrompt = now;
                Say($"Co-op: press {_reviveKey} to revive {_link.NameOf(downed)}");
            }
            Trace("tick: party list");
            if (!_browser.IsOpen) _partyList.Tick(_link, id =>   // hidden while the co-op menu is open: it sat over the menu's corner
                 _remotes.TryGetValue(id, out var pl) && pl.HasLast ? pl.Last : (PlayerState?)null, me, _down.IsDown, now,
                 id => _remotes.TryGetValue(id, out var pr) && pr.HasLast && now - pr.HeardMs > 2500 && now - pr.HeardMs < Authority.AwayMs,
                 PlayerTruce.HoldFire);
            Kills.Tick(_link, bubble || owner == myId, me.Handle, puppets, now);
            _scoreboard.Tick(_link, now, _contests.Showing);   // the contest panel has the slot while it shows
            _contests.Tick(_link, myPos, now);
            _pings.Tick(_link, me, now); _gifts.Tick(_link, now);
            _emotes.Tick(_link, me.Handle, _down.IsDown, puppets, now);
            _gamePoker.Tick(_link, myPos, id => _remotes.TryGetValue(id, out var gt) && gt.HasLast ? gt.Last.Position : (Vec3?)null, now);
            _modTables.Tick(_link, myPos, id => _remotes.TryGetValue(id, out var tr) && tr.HasLast ? tr.Last.Position : (Vec3?)null, _down.IsDown, _browser.IsOpen, now);
            if (_link.IAmHost && _posse.FreshMission(20000) && !_rideFrame)
            {
                _rideFrame = true;
                Log("mission tick: frame done");
            }
            Trace("tick: end");
            // Last in this tick. A mission script can set the scale after the early
            // call, and the next frame was still at half speed. Shared slow motion
            // is applied again so that pace is the one that sticks.
            SlowMo.Tick(_link, now);
        }

        // enRage (with its co-op patch) reads these from the script domain: the
        // other players' characters count as "you" (with their names, for
        // per-player grudges), copies count as nobody. New arrays each time
        // (never edited in place); only when they change.
        long _lastShareMs;
        int[] _sharedPuppets = new int[0], _sharedCopies = new int[0];
        string[] _sharedNames = new string[0];

        void ShareWithEnrage(IEnumerable<(int handle, string name)> puppets, IEnumerable<int> copies, long now)
        {
            if (now - _lastShareMs < 250) return;
            _lastShareMs = now;
            var list = puppets.OrderBy(p => p.handle).ToList();
            var p2 = list.Select(p => p.handle).ToArray();
            var names = list.Select(p => p.name).ToArray();
            var c = copies.OrderBy(h => h).ToArray();
            AppDomain.CurrentDomain.SetData("rdr2coop.myName", _link.NameOf(_link.MyId));
            if (!names.SequenceEqual(_sharedNames)) { _sharedNames = names; AppDomain.CurrentDomain.SetData("rdr2coop.puppetNames", names); }
            if (!p2.SequenceEqual(_sharedPuppets)) { _sharedPuppets = p2; AppDomain.CurrentDomain.SetData("rdr2coop.puppets", p2); }
            if (!c.SequenceEqual(_sharedCopies)) { _sharedCopies = c; AppDomain.CurrentDomain.SetData("rdr2coop.copies", c); }
        }

        // A player who is down within reach of us, or 0.
        byte DownedNear(Vector3 at)
        {
            foreach (var kv in _remotes)
                if (kv.Value.HasLast && (kv.Value.Last.Flags & StateFlags.Downed) != 0 && kv.Value.Puppet != null
                    && kv.Value.Puppet.Exists && kv.Value.Puppet.Position.DistanceTo(at) < 2.5f)
                    return kv.Key;
            return 0;
        }

        // The local vehicle (real when our game runs the area, else a copy) a
        // remote player says they sit in, if we share the same area owner.
        MirrorWorld BubbleMirror(byte id)
        {
            if (!_bubbleMirrors.TryGetValue(id, out var m)) _bubbleMirrors[id] = m = new MirrorWorld(_smoothingMs);
            return m;
        }

        MirrorWorld GuestLaw(byte id)
        {
            if (!_guestLaw.TryGetValue(id, out var m)) _guestLaw[id] = m = new MirrorWorld(_smoothingMs);
            return m;
        }

        // Riders a player who is not running this area sent. Shown beside our own world.
        // A story mission and Split up already carry people their own way, so these copies go.
        void TickGuestLaw(Dictionary<byte, Puppet> puppets, long now)
        {
            if (_guestLaw.Count == 0) return;
            if (_bubbleMode || MissionProbe.StoryMission)
            {
                foreach (var m in _guestLaw.Values) m.Clear();
                _guestLaw.Clear();
                return;
            }
            foreach (var kv in _guestLaw.ToList())
            {
                if (now - kv.Value.NewestMs > StaleWorldMs)
                {
                    kv.Value.Clear();
                    _guestLaw.Remove(kv.Key);
                    continue;
                }
                kv.Value.TickLaw(_link, kv.Key, puppets, now);
            }
        }

        void ClearBubbleMirrors()
        {
            _doubles.ShowAll();
            _crowd.Clear();
            foreach (var m in _bubbleMirrors.Values) m.Clear();
            _bubbleMirrors.Clear();
            _linked.Clear();
            OwnedWorld.Skip.Clear();
        }

        // Bubbles: our own world for the linked players, their worlds as copies, the lead's jobs (law, doors) as before,
        // and the crowd rule: near a higher-priority linked player our game stops spawning ambient life and retires its
        // own off-screen ambient people there (never one on screen, fighting, fleeing, tied or dead).
        void BubbleTick(Ped me, byte myId, Vec3 myPos, byte lead, Dictionary<byte, Puppet> puppets, Dictionary<byte, OtherPlayer> others, long now)
        {
            TickGuestLaw(puppets, now);
            var linkedPuppets = puppets.Where(kv => _linked.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            var positions = new List<Vec3>();
            foreach (byte id in linkedPuppets.Keys)
            {
                var st = _remotes[id].Last;
                positions.Add(st.Position);
                if ((st.Pose & PoseFlags.Aiming) != 0)
                {
                    float aimD = Vec3.Distance(st.Position, st.AimAt);
                    if (aimD > 8f && aimD < 160f) positions.Add(st.AimAt);
                }
            }
            // A linked game whose world stopped arriving (a cutscene, a loading screen, a stall): its copies go and it
            // stops counting for the crowd and the trains, until its world comes again.
            var live = new HashSet<byte>();
            foreach (byte id in _linked)
            {
                var m = BubbleMirror(id);
                if (now - m.NewestMs <= StaleWorldMs) { live.Add(id); continue; }
                if (!m.Empty) { m.Clear(); Log($"bubbles: {_link.NameOf(id)}'s world stopped arriving: their copies removed until it does"); }
            }
            OwnedWorld.Skip.Clear();
            foreach (var m in _bubbleMirrors.Values) OwnedWorld.Skip.UnionWith(m.MadeHandles());
            OwnedWorld.Skip.UnionWith(_doubles.Hidden);   // our people hidden as doubles: never sent either
            Trace("tick: owned (bubbles)");
            _owned.Tick(_link, linkedPuppets, puppets.Values, positions, now);
            if (!_owned.LoggedThisTick)
            {
                foreach (var kv in linkedPuppets)
                {
                    int damage = kv.Value.TakeHits(PlayerTruce.AllowHit ? 0 : me.Handle, out int bone, OwnedWorld.Skip);   // our NPCs hurting their stand-in: theirs to feel (copies' hits are their own games')
                    if (damage > 0)
                    {
                        _link.SendHit(kv.Key, 0, (short)Math.Min(damage, short.MaxValue), bone);
                        Blood.Spray(kv.Value.Handle, bone == Hit.HeadBone);
                    }
                }
                if (!MissionProbe.EntityHold)
                {
                    if (lead == myId) { _law.OwnerTick(_link, linkedPuppets, now); _doors.Tick(_link, lead, positions, now); }
                    else _doors.Tick(_link, lead, null, now);
                }
            }
            Trace("tick: mirrors (bubbles)");
            foreach (byte id in live) BubbleMirror(id).Tick(_link, id, puppets, now);
            Trace("tick: doubles (bubbles)");
            _doubles.Tick(_link, _owned, live, BubbleMirror, myPos, now);

            var linkedOthers = others.Where(kv => live.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            int horse = Game.Player.ActiveHorse?.Handle ?? 0, mount = me.IsOnMount && me.CurrentMount != null ? me.CurrentMount.Handle : 0;
            var keep = new HashSet<int>(puppets.Values.SelectMany(p => new[] { p.Handle, p.HorseHandle })) { me.Handle, horse, mount, PED._GET_LAST_MOUNT(me.Handle) };
            Trace("tick: crowd (bubbles)");
            _crowd.Tick(myId, myPos, _link.HostId, linkedOthers, keep, new List<Vec3>(positions) { myPos }, now);
        }

        int VehicleFor(PlayerState st, byte remoteId, byte owner, byte myId)
        {
            if (st.VehicleId == 0) return 0;
            byte inWorld = VehicleWorld(st, remoteId);
            if (inWorld == myId) return _owned.VehicleHandle(st.VehicleId);   // one of ours: they sit in (or drive) our real one
            if (_bubbleMode) return _linked.Contains(inWorld) ? BubbleMirror(inWorld).VehicleHandle(st.VehicleId) : 0;
            return inWorld == owner ? _mirror.VehicleHandle(st.VehicleId) : 0;
        }

        // Whose world a player's vehicle id is in, in either mode (older versions send no owner: their area owner's).
        static byte VehicleWorld(PlayerState st, byte remoteId) => st.VehicleOwner != 0 ? st.VehicleOwner : st.Following != 0 ? st.Following : remoteId;

        // A hit on one of our NPCs (when our game runs the area), or an NPC in
        // someone else's game hitting our character (EntityId 0).
        long _hitLogMs;
        void OnHit(byte from, Hit hit)
        {
            if (!Hit.Sane(hit.Damage)) return;
            long nowMs = _clock.ElapsedMilliseconds;
            if (nowMs - _hitLogMs > 1000) { _hitLogMs = nowMs; Log($"hit from {_link.NameOf(from)}: entity {hit.EntityId}, damage {hit.Damage} (we run area {_owner}, they follow {(_remotes.TryGetValue(from, out var rr) && rr.HasLast ? rr.Last.Following : -1)})"); }
            if (hit.EntityId != 0)
            {
                bool woundHeld = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                    || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
                if (!woundHeld)
                {
                    int body = _bubbleMode && _bubbleMirrors.TryGetValue(from, out var woundMirror)
                        ? woundMirror.BodyOf(hit.EntityId) : _mirror.BodyOf(hit.EntityId);
                    if (body != 0)
                    {
                        int attacker = _remotes.TryGetValue(from, out var ownerHit) && ownerHit.Puppet != null && ownerHit.Puppet.Exists ? ownerHit.Puppet.Handle : 0;
                        int scene = Reactions.Play(body, attacker, hit.Damage, hit.Bone, hit.Weapon);
                        if (scene == 0) Blood.Spray(body, hit.Bone == Hit.HeadBone, hit.Weapon, true);
                    }
                }
                // Only players in our area can shoot our NPCs.
                if (_remotes.TryGetValue(from, out var r) && r.HasLast && (_bubbleMode ? _linked.Contains(from) : _owner == _link.MyId && r.Last.Following == _link.MyId))
                {
                    int victim = _owned.PedOf(hit.EntityId);
                    // Burning here: our fire burns it (a partner's fire bottle is made here too), so their copy's burns would count twice.
                    if (Sync.Explosions && Peds.Exists(victim) && FIRE.IS_ENTITY_ON_FIRE(victim)) return;
                    _law.BeforeGuestHit(from, victim, _clock.ElapsedMilliseconds);   // the crime is theirs, not ours
                    _owned.ApplyHit(hit, r.Puppet);
                    // The same body on the shooter's screen. Their copy already took the
                    // bullet; this puts the blood and the HeadBleed round on it too.
                    if (!woundHeld && !_bubbleMode && Peds.Exists(victim))
                        _link.SendHit(from, hit.EntityId, hit.Damage, hit.Bone, hit.Weapon);
                }
                else if (_owned.OwnsGuestLaw(hit.EntityId) && _remotes.TryGetValue(from, out var lawFrom))
                {
                    _law.BeforeGuestHit(from, _owned.GuestLawPed(hit.EntityId), _clock.ElapsedMilliseconds);
                    _owned.ApplyHit(hit, lawFrom.Puppet);
                }
                return;
            }
            // Only the game that runs our area has NPCs that can reach us.
            if ((_bubbleMode ? !_linked.Contains(from) : from != _owner) || _down.IsDown || TableGames.Busy) return;   // the card games make us invincible at the table too
            var me = Game.Player.Character;
            if (me == null || !me.Exists() || me.IsDead) return;
            if (_down.WouldFinish(hit.Damage)) { _down.GoDown($"hit by an NPC in {_link.NameOf(from)}'s game"); return; }
            PED.APPLY_DAMAGE_TO_PED(me.Handle, hit.Damage, 0, hit.Bone, 0);
            Blood.Spray(me.Handle, hit.Bone == Hit.HeadBone, hit.Weapon, true);
        }

        PlayerState Capture(Ped me, long now)
        {
            var s = new PlayerState
            {
                Seq = ++_seq,
                TimeMs = (int)now,
                PedModel = _appearAs != 0 ? _appearAs : ENTITY.GET_ENTITY_MODEL(me.Handle),
                Position = Cutscenes.KeepPlace ? ToNet(Cutscenes.KeptPlace) : ToNet(me.Position),
                Heading = me.Heading,
                Velocity = Cutscenes.KeepPlace ? new Vec3(0f, 0f, 0f) : ToNet(me.Velocity),
            };
            if (me.IsDead) s.Flags |= StateFlags.Dead;
            bool deathFade = me.IsDead || _down.IsDown || (!(me.IsDead || _down.IsDown) && CAM.IS_DEATH_FAIL_CAMERA_RUNNING());
            if (MissionProbe.InMissionScene && !deathFade) s.Flags |= StateFlags.InCutscene;
            if (MissionProbe.StoryMission && (_link == null || _link.IAmHost || Sync.OwnMissionsAsGuest)) s.Flags |= StateFlags.InMission;
            if (!TableGames.Busy && !deathFade && (CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT()))
                s.Flags |= StateFlags.ScreenFaded;   // a table game's fades aren't a mission's, nor is a death screen: partners don't black out for it
            if (_down.IsDown) s.Flags |= StateFlags.Downed;

            var horse = !Cutscenes.KeepPlace && me.IsOnMount ? me.CurrentMount : null;
            if (horse != null && horse.Exists())
            {
                s.Flags |= StateFlags.Mounted;
                s.MountModel = ENTITY.GET_ENTITY_MODEL(horse.Handle);
                s.MountPosition = ToNet(horse.Position);
                s.MountHeading = horse.Heading;
                s.Velocity = ToNet(horse.Velocity);
                NoteSpeed(horse.Velocity.Length(), now);
            }
            else NoteSpeed(me.Velocity.Length(), now);
            _ride.Fill(ref s);   // behind a partner on their horse: sent on foot, RidingWith set
            s.Health = _partyList.Health(me.Handle, now);
            s.Pose |= Stance.Read(me.Handle, now);
            if (Visuals.Wear) Wear.Ours(me.Handle, now, ref s);
            if (Visuals.Emotes) s.Scenario = Emotes.Ours(me.Handle, now);
            Carrying.Capture(me.Handle, s.Mounted ? horse.Handle : 0, ref s, now);
            int honor = MissionProbe.GInt(HonorTag.Global);
            if ((honor < -8 || honor > 8) && !_honorScaleLogged)
            {
                _honorScaleLogged = true;
                Log($"honor: global {HonorTag.Global} is {honor} (the tag uses -8 to 8, so this is clamped)");
            }
            s.Honor = HonorTag.Pack(honor);
            float drunk = 0f;
            try { drunk = PED._GET_PED_DRUNKNESS(me.Handle); }
            catch (Exception) { drunk = 0f; }
            if (float.IsNaN(drunk) || drunk < 0f) drunk = 0f;
            if (drunk > 1f) drunk = 1f;
            s.Drunk = (byte)(drunk * 255f);
            bool quietHorse = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.ReleaseTick;
            bool horseHeld = quietHorse || MissionProbe.InMissionScene;
            if (horseHeld)
            {
                if (!quietHorse && (s.Flags & StateFlags.Mounted) != 0 && horse != null && horse.Exists())
                {
                    s.HorseHealth = HorseByte(horse.Handle, true);
                    s.HorseStamina = HorseByte(horse.Handle, false);
                }
                else
                {
                    s.HorseHealth = _sentState.HorseHealth;
                    s.HorseStamina = _sentState.HorseStamina;
                }
                s.Wanted = _sentState.Wanted;
                s.Weapon = _sentState.Weapon;
                s.Offhand = _sentState.Offhand;
                s.Shots = _sentState.Shots;
                s.AimAt = _sentState.AimAt;
                s.AimEntity = _sentState.AimEntity;
                s.Clip = _sentState.Clip;
                s.Pose = (s.Pose & ~(PoseFlags.Aiming | PoseFlags.Tackling | PoseFlags.Lassoing | PoseFlags.Hogtying | PoseFlags.Reloading | PoseFlags.Skinning | PoseFlags.Dragging)) | (_sentState.Pose & (PoseFlags.Aiming | PoseFlags.Tackling | PoseFlags.Lassoing | PoseFlags.Hogtying | PoseFlags.Reloading | PoseFlags.Skinning | PoseFlags.Dragging));
            }
            else
            {
                if ((s.Flags & StateFlags.Mounted) != 0 && horse != null && horse.Exists())
                {
                    s.HorseHealth = HorseByte(horse.Handle, true);
                    s.HorseStamina = HorseByte(horse.Handle, false);
                }
                try { s.Wanted = WantedShare.Pack(LAW.GET_WANTED_SCORE(PLAYER.PLAYER_ID())); }
                catch (Exception) { s.Wanted = _sentState.Wanted; }
                s.Weapon = WeaponInHand(me.Handle);
                NoteGunFell(me, s.Weapon);
                NoteFuse(s.Weapon);
                NoteAmmo(me.Handle, s.Weapon);
                NoteSling(me.Handle, s.Weapon);
                NoteHaul(me.Handle);
                NoteEye();
                NoteWheel(me.Handle);
                AimSender.Capture(ref s, horse != null && horse.Exists() ? horse.Handle : 0);
                try
                {
                    bool onHorse = horse != null && horse.Exists();
                    if (BrawlStrike.Send(onHorse, PED.GET_MELEE_TARGET_FOR_PED(me.Handle) != 0, Lunging(me.Handle), Grappling(me.Handle)))
                        s.Pose |= PoseFlags.Tackling;
                }
                catch (Exception) { }
                try
                {
                    if (s.Weapon == LassoThrow.Lasso || s.Weapon == LassoThrow.Reinforced)
                    {
                        int caught = PED._GET_LASSO_TARGET(me.Handle);
                        bool held = caught != 0 && Peds.Exists(caught) && !ENTITY.IS_ENTITY_DEAD(caught);
                        bool tying = held && PED.IS_PED_BEING_HOGTIED(caught);
                        if (HogtieBind.Send(s.Weapon, tying))
                        {
                            s.Pose |= PoseFlags.Hogtying;
                            s.AimAt = ToNet(Peds.Position(caught));
                        }
                        else if (LassoThrow.Send(s.Weapon, held))
                        {
                            s.Pose |= PoseFlags.Lassoing;
                            s.AimAt = ToNet(Peds.Position(caught));
                            if (s.Weapon == LassoThrow.Reinforced && !_rope
                                && !MissionProbe.StoryMission && !MissionProbe.EntityHold && !MissionProbe.InMissionScene)
                            {
                                _rope = true;
                                _link?.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rope");
                                Say("Co-op: reinforced rope.");
                            }
                        }
                        else if (LassoThrow.Winding(s.Weapon, (s.Pose & PoseFlags.Aiming) != 0
                            || PAD.IS_CONTROL_PRESSED(0, LassoThrow.AimControl)
                            || PAD.IS_CONTROL_PRESSED(0, LassoThrow.HorseAimControl), false, false))
                        {
                            s.Pose |= PoseFlags.Aiming;
                            if (Vec3.Distance(s.AimAt, s.Position) < 1.5f)
                                s.AimAt = Aim.Along(ToNet(CAM.GET_GAMEPLAY_CAM_COORD()), ToNet(CAM.GET_GAMEPLAY_CAM_ROT(2)));
                        }
                        if (!held) _rope = false;
                    }
                }
                catch (Exception) { }
                s.Offhand = LassoThrow.IsLasso(s.Weapon) ? 0 : OffhandInHand(me.Handle, s.Weapon);
                try
                {
                    bool going = PED.IS_PED_RELOADING(me.Handle);
                    if (going && ReloadCue.Send(true, s.Weapon)
                        && (_reloadFrom == 0 || now - _reloadFrom > _reloadFor + 400))
                    {
                        _reloadFrom = now;
                        _reloadFor = DualWield.ReloadMs(Peds.ReloadKind(s.Weapon), s.Offhand != 0);
                    }
                    if (_reloadFrom != 0 && now - _reloadFrom < _reloadFor && ReloadCue.Send(true, s.Weapon))
                        s.Pose |= PoseFlags.Reloading;
                    else if (!going)
                        _reloadFrom = 0;
                }
                catch (Exception) { }
                try
                {
                    int loot = PED.GET_PED_LOOT_STATUS_MP(me.Handle);
                    if (loot >= 1 && loot <= 3)
                    {
                        int target = PED.GET_LOOTING_PICKUP_TARGET_ENTITY(me.Handle);
                        if (target != 0 && ENTITY.IS_ENTITY_A_PED(target))
                        {
                            s.Pose |= PoseFlags.Skinning;
                            if (Peds.Exists(target)) s.AimAt = ToNet(Peds.Position(target));
                        }
                        else if (s.Scenario == 0)
                        {
                            if (_crouchInspect == 0) _crouchInspect = MISC.GET_HASH_KEY("WORLD_HUMAN_CROUCH_INSPECT");
                            s.Scenario = _crouchInspect;
                        }
                    }
                }
                catch (Exception) { }
                try
                {
                    if (PED._IS_PED_DRAGGING(me.Handle))
                    {
                        s.Pose |= PoseFlags.Dragging;
                        int dragged = PED._GET_LASSO_TARGET(me.Handle);
                        if (dragged != 0 && Peds.Exists(dragged)) s.AimAt = ToNet(Peds.Position(dragged));
                    }
                }
                catch (Exception) { }
                s.AimEntity = AimId(me.Handle);
                s.Clip = ClipNow(me.Handle, s.Weapon);
            }
            NoteHands(me.Handle);
            return s;
        }

        void NoteGunFell(Ped me, uint weapon)
        {
            if (_unarmed == 0) _unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            bool gun = weapon != 0 && weapon != _unarmed && !LassoThrow.IsLasso(weapon);
            bool rag = false, fall = false;
            try
            {
                rag = PED.IS_PED_RAGDOLL(me.Handle);
                fall = PED.IS_PED_FALLING(me.Handle);
            }
            catch (Exception) { }
            if (DropStay.GunFell(_carriedGun, !gun, rag, fall))
            {
                _carriedGun = false;
                if (_link != null)
                {
                    var at = me.Position;
                    _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, DropStay.Line('g', at.X, at.Y, at.Z));
                }
                return;
            }
            if (gun) _carriedGun = true;
            else if (!rag && !fall) _carriedGun = false;
        }

        uint _dynamite, _ammo;
        int _wheelMask;

        // The cook-off, said once when the stick comes out. The throw is still the explosion notice.
        void NoteFuse(uint weapon)
        {
            if (_dynamite == 0) _dynamite = MISC.GET_HASH_KEY("WEAPON_THROWN_DYNAMITE");
            if (weapon != _dynamite) { _fuse = false; return; }
            if (_fuse || _link == null) return;
            if (MissionProbe.StoryMission || MissionProbe.EntityHold || MissionProbe.InMissionScene || MissionProbe.WeaponQuiet) return;
            _fuse = true;
            _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "fuse");
            Say("Co-op: the fuse is lit.");
        }

        // The ammo type in the gun they are holding. Said when it changes, not every tick.
        void NoteAmmo(int ped, uint weapon)
        {
            if (ped == 0 || weapon == 0 || LassoThrow.IsLasso(weapon) || _link == null) return;
            if (MissionProbe.StoryMission || MissionProbe.EntityHold || MissionProbe.InMissionScene
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            uint ammo = 0;
            try { ammo = WEAPON.GET_PED_AMMO_TYPE_FROM_WEAPON(ped, weapon); }
            catch (Exception) { return; }
            if (ammo == 0 || ammo == _ammo) return;
            _ammo = ammo;
            _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, AmmoShare.Line(ammo));
        }

        // A rifle, repeater, shotgun, sniper, or bow they are not holding. It goes on the shoulder or the bow point.
        uint _sling;
        bool _slingKnown;

        void NoteSling(int ped, uint inHand)
        {
            if (ped == 0 || _link == null) return;
            if (MissionProbe.StoryMission || MissionProbe.EntityHold || MissionProbe.InMissionScene
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            uint backup = 0;
            try { backup = WEAPON.GET_PED_BACKUP_WEAPON(ped, false); }
            catch (Exception) { return; }
            uint show = 0;
            if (backup != 0 && backup != inHand)
            {
                bool longArm = false, bow = false;
                try
                {
                    bow = WEAPON.IS_WEAPON_BOW(backup);
                    longArm = Sling.LongArm(WEAPON.IS_WEAPON_RIFLE(backup), WEAPON.IS_WEAPON_REPEATER(backup), WEAPON.IS_WEAPON_SHOTGUN(backup), WEAPON._IS_WEAPON_SNIPER(backup));
                }
                catch (Exception) { return; }
                if (Sling.Point(bow, longArm) != 0) show = backup;
            }
            if (_slingKnown && show == _sling) return;
            _slingKnown = true;
            _sling = show;
            _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Sling.Line(show));
        }

        // The biggest animal, fish, or horse in the wagon. A person is not sent.
        uint _haul;
        bool _haulKnown;

        void NoteHaul(int ped)
        {
            if (ped == 0 || _link == null) return;
            if (MissionProbe.StoryMission || MissionProbe.EntityHold || MissionProbe.InMissionScene
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet)
            {
                if (_haulKnown && _haul != 0) { _haul = 0; _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Haul.Line(0)); }
                return;
            }
            uint show = 0;
            try
            {
                if (PED.IS_PED_IN_ANY_VEHICLE(ped, false))
                {
                    int veh = PED.GET_VEHICLE_PED_IS_IN(ped, false);
                    if (veh != 0 && VEHICLE.IS_DRAFT_VEHICLE(veh) && !VEHICLE.IS_THIS_MODEL_A_TRAIN(ENTITY.GET_ENTITY_MODEL(veh)))
                        show = BiggestLoad(veh);
                }
            }
            catch (Exception) { return; }
            if (_haulKnown && show == _haul) return;
            _haulKnown = true;
            _haul = show;
            _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Haul.Line(show));
        }

        static uint BiggestLoad(int veh)
        {
            int set = ItemSets.Get(ItemSets.Carrying);
            var models = new List<uint>();
            var sizes = new List<float>();
            try
            {
                PED.FIND_ALL_ATTACHED_CARRIABLE_ENTITIES(veh, set);
                int n = Math.Min(ITEMSET.GET_ITEMSET_SIZE(set), 8);
                for (int i = 0; i < n; i++)
                {
                    int e = MISC._GET_ENTITY_FROM_ITEM(ITEMSET.GET_INDEXED_ITEM_IN_ITEMSET(i, set));
                    if (e == 0 || !ENTITY.DOES_ENTITY_EXIST(e) || Carrying.Copies.Contains(e)) continue;
                    bool human = ENTITY.IS_ENTITY_A_PED(e) && PED.IS_PED_HUMAN(e);
                    uint model = ENTITY.GET_ENTITY_MODEL(e);
                    bool animal = Hunting.Points(model) > 0;
                    bool fish = Fish.Is(model);
                    bool horse = PED._IS_THIS_MODEL_A_HORSE(model);
                    if (human || (STREAMING.IS_MODEL_A_PED(model) && !Haul.Cargo(false, animal, fish, horse))) continue;
                    if (!STREAMING.IS_MODEL_A_PED(model) && STREAMING.IS_MODEL_A_VEHICLE(model)) continue;
                    var x = Carrying.ExtentOf(model);
                    models.Add(model);
                    sizes.Add(x.X * x.Y * x.Z);
                }
            }
            finally { ItemSets.Done(set); }
            int best = Carry.Biggest(sizes);
            return best >= 0 ? models[best] : 0;
        }

        // Eagle eye starting or stopping. The other screen paints the stand-in, not the crowd.
        void NoteEye()
        {
            if (_link == null || MissionProbe.StoryMission || MissionProbe.EntityHold
                || MissionProbe.InMissionScene || MissionProbe.WeaponQuiet) return;
            bool on = false;
            try { on = PLAYER._IS_SECONDARY_SPECIAL_ABILITY_ACTIVE(PLAYER.PLAYER_ID()); }
            catch (Exception) { return; }
            if (on == _eye) return;
            _eye = on;
            _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, on ? "eye" : "eye off");
        }

        // A wheel that is already off the wagon you are in. Said once per wheel until it is back.
        void NoteWheel(int ped)
        {
            if (ped == 0 || _link == null || MissionProbe.StoryMission || MissionProbe.EntityHold
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            int veh = 0;
            try { veh = PED.GET_VEHICLE_PED_IS_IN(ped, false); }
            catch (Exception) { return; }
            if (veh == 0) { _wheelMask = 0; return; }
            var pos = Peds.Position(veh);
            for (int i = 0; i < 4; i++)
            {
                bool gone = false;
                try { gone = VEHICLE._IS_VEHICLE_WHEEL_DESTROYED(veh, i); }
                catch (Exception) { return; }
                int bit = 1 << i;
                if (!gone) { _wheelMask &= ~bit; continue; }
                if ((_wheelMask & bit) != 0) continue;
                _wheelMask |= bit;
                _link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, WheelShare.Line(i, pos.X, pos.Y, pos.Z));
            }
        }

        static byte ClipNow(int ped, uint gun)
        {
            if (ped == 0 || gun == 0 || LassoThrow.IsLasso(gun)) return 255;
            try
            {
                if (!WEAPON.IS_WEAPON_A_GUN(gun)) return 255;
                int ammo = 0;
                unsafe
                {
                    if (!WEAPON.GET_AMMO_IN_CLIP(ped, &ammo, gun) || ammo < 0) ammo = 0;
                }
                if (ammo > 60) ammo = 60;
                return (byte)ammo;
            }
            catch (Exception) { return 255; }
        }

        ushort AimId(int self)
        {
            int aimed = 0;
            try
            {
                unsafe
                {
                    if (!PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(PLAYER.PLAYER_ID(), &aimed) || aimed == 0 || aimed == self)
                        return 0;
                }
            }
            catch (Exception) { return 0; }
            if (!Peds.Exists(aimed)) return 0;
            ushort id = _owned.IdOf(aimed);
            if (id == 0) id = _mirror.IdOfPed(aimed);
            if (id == 0)
                foreach (var kv in _bubbleMirrors)
                {
                    id = kv.Value.IdOfPed(aimed);
                    if (id != 0) break;
                }
            return id;
        }

        void AimAtBody(ref PlayerState st)
        {
            if (st.AimEntity == 0) return;
            int body = _owned.PedOf(st.AimEntity);
            if (body == 0) body = _mirror.BodyOf(st.AimEntity);
            if (body == 0)
                foreach (var kv in _bubbleMirrors)
                {
                    body = kv.Value.BodyOf(st.AimEntity);
                    if (body != 0) break;
                }
            if (body != 0 && Peds.Exists(body)) st.AimAt = ToNet(Peds.Position(body));
        }

        void ShowHeat(Remote r)
        {
            bool hot = r.HasLast && r.Last.WantedKnown && r.Last.Wanted > 0 && !MissionProbe.StoryMission;
            if (!hot) { Blips.Remove(ref r.HeatBlip); return; }
            var at = ToGame(r.Last.Position);
            try
            {
                if (r.HeatBlip == 0 || !MAP.DOES_BLIP_EXIST(r.HeatBlip))
                {
                    r.HeatBlip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_ENEMY"), at);
                    if (r.HeatBlip != 0) { MAP._SET_BLIP_NAME(r.HeatBlip, "Law"); Blips.Mine.Add(r.HeatBlip); }
                }
                else MAP.SET_BLIP_COORDS(r.HeatBlip, at);
            }
            catch (Exception) { Blips.Remove(ref r.HeatBlip); }
        }

        // A mark while they skin, so the other can ride to the same animal.
        // Quiet during a story hold. The mark is on the partner, not a mission ped.
        void ShowSkin(Remote r)
        {
            bool skin = r.HasLast && (r.Last.Pose & PoseFlags.Skinning) != 0
                && !MissionProbe.InMissionScene && !MissionProbe.EntityHold && !MissionProbe.ReleaseTick;
            if (!skin) { Blips.Remove(ref r.SkinBlip); return; }
            var at = ToGame(r.Last.Position);
            try
            {
                if (r.SkinBlip == 0 || !MAP.DOES_BLIP_EXIST(r.SkinBlip))
                {
                    r.SkinBlip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_OBJECTIVE"), at);
                    if (r.SkinBlip != 0) { MAP._SET_BLIP_NAME(r.SkinBlip, "Skin"); Blips.Mine.Add(r.SkinBlip); }
                }
                else MAP.SET_BLIP_COORDS(r.SkinBlip, at);
            }
            catch (Exception) { Blips.Remove(ref r.SkinBlip); }
        }

        // The horse's own bars. 0 stays "not sent". Empty is 1, full is 255.
        static byte HorseByte(int ped, bool health)
        {
            try
            {
                float fraction;
                if (health)
                {
                    int max = PED.GET_PED_MAX_HEALTH(ped);
                    if (max <= 0) return 0;
                    int now = ENTITY.GET_ENTITY_HEALTH(ped);
                    if (now < 0) now = 0;
                    fraction = now / (float)max;
                }
                else fraction = PED._GET_PED_STAMINA_NORMALIZED(ped);
                return PossePlay.HorseVitals.Pack(fraction);
            }
            catch (Exception) { return 0; }
        }

        // A tonic, a bite, a smoke, or a guitar: one notice on the rising edge.
        // The item staying in the hand does not send again. Cores are not read.
        void NoteHands(int ped)
        {
            if (_link == null || _down.IsDown || Cutscenes.Playing
                || MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene)
                return;
            if (_drink == 0)
            {
                _drink = MISC.GET_HASH_KEY("WORLD_HUMAN_DRINKING");
                _eat = MISC.GET_HASH_KEY("WORLD_HUMAN_EATING");
                _smoke = MISC.GET_HASH_KEY("WORLD_HUMAN_SMOKE");
                _guitar = MISC.GET_HASH_KEY("WORLD_HUMAN_SIT_GUITAR");
            }
            Hand(ped, _drink, ref _wasDrinking, "Drink");
            Hand(ped, _eat, ref _wasEating, "Eat");
            Hand(ped, _smoke, ref _wasSmoke, "Smoke");
            Hand(ped, _guitar, ref _wasGuitar, "Guitar");
        }

        void Hand(int ped, uint hash, ref bool was, string label)
        {
            if (hash == 0) return;
            bool on = PED.IS_PED_USING_SCENARIO_HASH(ped, hash);
            if (on && !was)
            {
                int i = EmoteList.Index(label);
                if (i >= 0) _link.SendNotice(Protocol.Broadcast, NoticeKind.Emote, EmoteList.Line(i));
            }
            was = on;
        }

        // The area owner's wanted score, including a clear. A story mission keeps its own law.
        // Not on a hold tick: that tick does not take a new native.
        void ShareWanted(PlayerState st, long now)
        {
            if (!st.WantedKnown || !Sync.Law) return;
            if ((st.Flags & StateFlags.InMission) != 0 || MissionProbe.StoryMission) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            if (now - _wantedMs < 500 && st.Wanted == _wantedShown) return;
            _wantedMs = now;
            int mine;
            try { mine = LAW.GET_WANTED_SCORE(PLAYER.PLAYER_ID()); }
            catch (Exception) { return; }
            if (mine < 0) mine = 0;
            int next = WantedShare.Next(mine, st.Wanted, true, _wantedMirrored);
            _wantedShown = st.Wanted;
            if (next == 0 && mine > 0 && _law.OwnHeat(now)) return;
            if (next == mine)
            {
                if (next == st.Wanted) _wantedMirrored = next;
                return;
            }
            try
            {
                if (next == 0) LAW.CLEAR_WANTED_SCORE(PLAYER.PLAYER_ID());
                else LAW.SET_WANTED_SCORE(PLAYER.PLAYER_ID(), next);
            }
            catch (Exception) { return; }
            _wantedMirrored = next;
            Log(next == 0 ? "wanted: the area is clear" : $"wanted: the area's score is {next}");
        }

        // The guest's own Arthur stays sober unless we set it: the story only
        // drinks on the host. Not during a scene, and not on the checkpoint
        // frame. The camera shake is hers; the stand-in gets the same ped.
        void ShareDrunk(int ped, byte level, long now)
        {
            if (ped == 0 || MissionProbe.InMissionScene || MissionProbe.RestartHold || MissionProbe.HostQuiet) return;
            if (now - _drunkMs < 500 && level == _drunkByte) return;
            _drunkMs = now;
            if (level != _drunkByte) Log(level >= 16 ? $"drunk: her level {level}" : "drunk: sober");
            _drunkByte = level;
            bool on = level >= 16;
            float amount = level / 255f;
            try
            {
                PED._SET_PED_DRUNKNESS(ped, on, amount);
                AUDIO.SET_PED_IS_DRUNK(ped, on);
                if (on)
                {
                    if (!CAM.IS_GAMEPLAY_CAM_SHAKING()) CAM.SHAKE_GAMEPLAY_CAM("DRUNK_SHAKE", Math.Min(1f, amount));
                    else CAM.SET_GAMEPLAY_CAM_SHAKE_AMPLITUDE(Math.Min(1f, amount));
                }
                else if (_drunkOn) CAM.STOP_GAMEPLAY_CAM_SHAKING(true);
                _drunkOn = on;
            }
            catch (Exception e) { Log("drunk: " + e.Message); }
        }

        // A guest whose own game is already in a story mission. Starting points are already moved, but a
        // script that is already running keeps spawning its people on top of the host's (the herbalist camp
        // over Madi's wagon, 6 Dec). Chapter 1 is the whole save until the snow ends, so that one is left
        // running. Every other mission is asked to end, and the host's story is taken once the fragile
        // window has passed. Never while we are already in the host's story: that script is the shared mission.
        bool _honorScaleLogged, _speedCapSaid;
        long _fastSince;
        string _ownMissionWarned;
        long _ownMissionSaid, _ownReleaseMs;
        void OwnMissionWarning(long now)
        {
            // Joining the host's story ends it when StoryPull is on. The warning stays off while that is running.
            string running = _link != null && _link.State == LinkState.Connected && !_link.IAmHost && !Sync.OwnMissionsAsGuest
                             && (!HostWorld.EndsOwnMissions || (_hostWorld != null && _hostWorld.StoryPullTimedOut)) ? _missionProbe.Running : null;
            if (running == null) { _ownMissionWarned = null; return; }
            bool snow = MissionMap.SnowChapter(running);
            if (running != _ownMissionWarned)
            {
                _ownMissionWarned = running;
                _ownMissionSaid = long.MinValue / 2;
                _ownReleaseMs = 0;
                Log(snow
                    ? $"own story mission running as a guest: {running}: chapter 1 stays until the snow is over"
                    : $"own story mission running as a guest: {running}: ending it so the host's story can be played");
            }
            bool quiet = MissionProbe.InMissionScene || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.SceneSettling || MissionProbe.WeaponQuiet || MissionProbe.ReleaseTick;
            if (!snow && !quiet && now - _ownReleaseMs >= 2000)
            {
                _ownReleaseMs = now;
                SCRIPTS._REQUEST_THREAD_EXIT_FOR_ALL_THREADS_WITH_THIS_NAME(MISC.GET_HASH_KEY(running));
                Log($"own mission: asking {running} to end");
            }
            if (now - _ownMissionSaid < 30000) return;
            _ownMissionSaid = now;
            Say(snow
                ? $"Co-op: chapter 1 is still running on your save. Finish the snow, or load a save after it, to play in {_link.NameOf(_link.HostId)}'s story."
                : $"Co-op: ending your mission ({running}) so you can play in {_link.NameOf(_link.HostId)}'s story.");
        }

        // A speed mod is only noted, and only after the real velocity stays over a stock gallop.
        void NoteSpeed(float speed, long now)
        {
            if (speed <= 12f) { _fastSince = 0; return; }
            if (_fastSince == 0) _fastSince = now;
            if (_speedCapSaid || now - _fastSince < 5000) return;
            _speedCapSaid = true;
            Log("other mods: speed cap off");
        }

        // The weapon actually in the hand. A gun in the holster is not one.
        // Not called on a hold tick.
        static unsafe uint WeaponInHand(int ped)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            try
            {
                uint held = WEAPON._GET_PED_CURRENT_HELD_WEAPON(ped);
                if (held != 0 && held != unarmed) return held;
                if (!WEAPON.IS_PED_ARMED(ped, 7)) return 0;
            }
            catch (Exception) { }
            uint w = 0;
            if (!WEAPON.GET_CURRENT_PED_WEAPON(ped, &w, true, 0, false)) return 0;
            return w == unarmed ? 0 : w;
        }

        // The gun in the left hand. A holstered second revolver stays on the hip and is not this.
        // Two of the same gun still count.
        static unsafe uint OffhandInHand(int ped, uint primary)
        {
            try
            {
                bool twoHanded = primary != 0 && WEAPON._IS_WEAPON_TWO_HANDED(primary);
                int right = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 0);
                int left = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 1);
                uint off = 0;
                bool read = WEAPON.GET_CURRENT_PED_WEAPON(ped, &off, true, 1, false);
                bool sidearm = read && off != 0 && WEAPON.IS_WEAPON_A_GUN(off) && WEAPON._IS_WEAPON_ONE_HANDED(off)
                    && !WEAPON._IS_WEAPON_TWO_HANDED(off) && !WEAPON.IS_WEAPON_BOW(off);
                return DualWield.Pick(primary, off, left != 0 && left != right, twoHanded, sidearm);
            }
            catch (Exception) { return 0; }
        }

        static bool Lunging(int ped)
        {
            if (ped == 0) return false;
            int[] bits = { 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096 };
            for (int i = 0; i < bits.Length; i++)
                if (PED.IS_PED_PERFORMING_MELEE_ACTION(ped, bits[i], 0)) return true;
            return false;
        }

        static bool Grappling(int ped)
        {
            int target = PED.GET_MELEE_TARGET_FOR_PED(ped);
            return target != 0 && PED.GET_PED_IS_BEING_GRAPPLED(target) && PED._GET_PED_GRAPPLER(target) == ped;
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            TableGames.Answering = true;   // what our keys answer shows even at a card table
            if (_link == null)
            {
                // Start failed: the status key says why.
                if (e.KeyCode == (_statusKey == Keys.None ? Keys.F10 : _statusKey) && _status.Length > 0) Say(_status);
                return;
            }
            if (_chat.OnKey(e.KeyCode, _link, _browser.IsOpen || PickList.IsOpen, _clock.ElapsedMilliseconds)) return;
            if (PickList.IsOpen) { PickList.OnKey(e.KeyCode); return; }
            if (_browser.IsOpen && (e.KeyCode == _browserKey || e.KeyCode == _statusKey)) { _browser.Toggle(); return; }
            if (_browserKey != Keys.None && e.KeyCode == _browserKey) { _browser.Toggle(); return; }
            if (_browser.OnKey(e.KeyCode)) return;
            if (_logs != null && _logs.OnKey(e.KeyCode)) return;   // the beta-logs question comes before every other Y/N
            if (_hostWorld != null && _hostWorld.OnKey(e.KeyCode)) return;   // bring back the last session's checkpoint?
            if (TableGames.Busy && (e.KeyCode == Keys.Y || e.KeyCode == Keys.N)) return;   // the questions they answer wait too
            if (Activities.Busy && (e.KeyCode == _teleportKey || e.KeyCode == _travelKey || e.KeyCode == _ride.Key)) { Say("Co-op: finish what you're doing first"); return; }
            if (_partyKey != Keys.None && e.KeyCode == _partyKey) { _party.Toggle(_link); return; }
            if (_partyList.OnKey(e.KeyCode)) return;
            if (_scoreboard.OnKey(e.KeyCode)) return;
            if (_spectate.OnKey(e.KeyCode)) return;   // down or dead: the teleport key picks a partner to watch, Esc stops
            if (_pings.OnKey(e.KeyCode)) return;
            if (_cutsceneTest.OnKey(e.KeyCode, _clock.ElapsedMilliseconds)) return;
            if (_softsave.OnKey(e.KeyCode, _clock.ElapsedMilliseconds)) return;
            if (_emotes.OnKey(e.KeyCode)) return;
            if (_travel.OnKey(e.KeyCode, _link, MissionProbe.QuietNatives || MissionProbe.StoryMission, _clock.ElapsedMilliseconds)) return;
            if (e.KeyCode == _travelKey) { _travelPending = true; return; }
            if (e.KeyCode == _nemesisKey && _enrage.RequestList(_link)) { Say($"Co-op: asking {_link.NameOf(_link.HostId)}'s enRage about your nemeses"); return; }
            if (!_link.IAmHost && _assist.OnAssistKey(e.KeyCode, _link)) return;
            if (e.KeyCode == _reviveKey)
            {
                if (MissionProbe.QuietNatives) return;
                byte target = DownedNear(Game.Player.Character.Position);
                if (target != 0)
                {
                    _support.Interact(target);
                    if (_support.Phase == "helping") return;
                    _link.SendParty(new PartyMsg { Kind = PartyKind.Revive, Members = new List<byte> { target } });
                    Say($"Co-op: you revived {_link.NameOf(target)}");
                    Stats.Add("revives");
                    return;
                }
                _support.Interact(0);
                return;
            }
            if (_ride.OnKey(e.KeyCode)) return;
            if (!Activities.Busy && !_party.MayStartMission && e.KeyCode == Keys.Y) { _party.OnKey(e.KeyCode, _link); return; }
            if (!Activities.Busy && _assist.OnKey(e.KeyCode)) return;
            if (e.KeyCode == Keys.Y || e.KeyCode == Keys.N) _party.OnKey(e.KeyCode, _link);
            if (e.KeyCode == Keys.C && InviteBanner.Showing && _builtIn != null && !string.IsNullOrEmpty(_builtIn.ListedAs))
            {
                Say(ClipboardText.Set(_builtIn.ListedAs) ? "Co-op: address copied" : "Co-op: couldn't copy the address");
                return;
            }
            if (e.KeyCode == _statusKey)
            {
                if (Calling() && _browserKey == Keys.None && Environment.TickCount - _lastStatusKey < 3000)
                {
                    _lastStatusKey = 0;
                    _saveOnJoin = null;
                    _link?.Dispose();
                    _callAt = 0;
                    _noAnswerSaid = true;
                    _status = "Co-op: join cancelled";
                    Say(_status);
                    Log(_status);
                    return;
                }
                if (_browserKey == Keys.None && Environment.TickCount - _lastStatusKey < 3000)
                {
                    _lastStatusKey = 0;
                    if ((_haveState && (_sentState.Flags & StateFlags.ScreenFaded) != 0)
                        || MissionProbe.HostQuiet || MissionProbe.RestartHold || MissionProbe.EntityHold || MissionProbe.InMissionScene)
                    {
                        _menuLater = true;
                        if (!_menuWaitSaid)
                        {
                            _menuWaitSaid = true;
                            Log("menu: waiting, the screen is faded");
                            Say("Co-op: the menu waits until the screen is back");
                        }
                        return;
                    }
                    _browser.Toggle();
                    return;
                }
                _lastStatusKey = Environment.TickCount;
                if (_link.IAmHost && _builtIn != null && !string.IsNullOrEmpty(_builtIn.ListedAs))
                    InviteBanner.Show(_builtIn.ListedAs, 12000);
                _partyList.Show(_clock.ElapsedMilliseconds);
                string players = string.Join(", ", _link.Roster.Select(p => p.Name + (p.Role == PlayerRole.Host ? " (host)" : "")
                                                                            + _tables.Doing(p.Id, _link.MyId, _clock.ElapsedMilliseconds)));
                string area = _owner == 0 ? "-" : _owner == _link.MyId ? "your game" : _link.NameOf(_owner) + "'s game";
                Say((_byNameNote != null ? _byNameNote + " | " : "") + $"Co-op {BuildInfo.Version}: {_link.State} | players: {players} | this area: {area} | NPC copies: {_mirror.Count} | {_party.Status}" +
                    (_hostWorld?.Status is string hws ? " | " + hws : "") +
                    (_builtIn != null ? " | " + _builtIn.Status : "") + (_hostWorld?.InHostStory == true || _updater?.Available == null ? "" : $" | {_updater.Available} is out: F10 twice > Update") +
                    (_browserKey == Keys.None ? $" | {_statusKey} again: server browser" : "") + (_logs?.Status(_clock.ElapsedMilliseconds) is string ls ? " | " + ls : ""));
            }
            else if (e.KeyCode == _pokerFoldKey) Say(PokerWatch.ArmFold());
            else if (e.KeyCode == _pokerDeckKey) Say(PokerWatch.ArmDeck());
            else if (e.KeyCode == _pokerAwayKey) Say(PokerWatch.SendAway());
            else if (e.KeyCode == _clockKey)
            {
                CLOCK.SET_CLOCK_TIME(_clockHour, 0, 0);   // a partner hosting sends their clock again: this is for testing alone
                Say($"Co-op: the time is now {_clockHour:00}:00");
                Log($"testing: clock set to {_clockHour:00}:00");
            }
            else if (e.KeyCode == _spawnWagonKey)
            {
                // Testing aid: a coach (or cart) with its horses, 8 m ahead.
                var me = Game.Player.Character;
                var at = me.Position + me.ForwardVector * 8f;
                foreach (var name in new[] { "stagecoach001x", "cart01", "wagon02x" })
                {
                    uint model = MISC.GET_HASH_KEY(name);
                    if (!Peds.Gate.Open || !Peds.Load(model)) continue;
                    int veh = VEHICLE.CREATE_VEHICLE(model, at, me.Heading, false, false, false, false);
                    STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(model);
                    if (veh == 0) continue;
                    Say("Co-op: spawned " + name);
                    Log("spawned " + name);
                    return;
                }
                Say("Co-op: no wagon model could be loaded");
            }
            else if (e.KeyCode == _spawnTrainKey)
            {
                // Testing aid: a passenger train at our feet (stand on the rails), rolling at 8 m/s.
                var me = Game.Player.Character;
                int train = TrainConfigs.Create(TrainConfigs.Default, me.Position, true, true);
                if (train == 0) { Say("Co-op: no train - see RDR2Coop.log"); return; }
                VEHICLE.SET_TRAIN_SPEED(train, 8f);
                VEHICLE.SET_TRAIN_CRUISE_SPEED(train, 8f);
                me.Position = me.Position + new Vector3(0f, 0f, 0f) + me.RightVector * 6f;   // step off the track
                Say("Co-op: spawned a train");
                Log("spawned a test train");
            }
            else if (e.KeyCode == _teleportKey) RequestTeleport();
        }

        void OnAborted(object sender, EventArgs e)
        {
            _hostWorld?.OnAbort();   // never leave the player frozen behind a restore's black screen
            _achievements.OnAbort();
            SelfLook.Stop();
            SlowMo.Stop();
            AppDomain.CurrentDomain.FirstChanceException -= OnFirstChance;   // Insert loads a new copy of the mod: one trace each
            PickList.Close();
            _logs?.OnStop();
            foreach (var r in _remotes.Values) { r.Puppet?.Delete(); Blips.Remove(ref r.FarBlip); Blips.Remove(ref r.HeatBlip); Blips.Remove(ref r.SkinBlip); }
            _mirror?.Clear();
            ClearBubbleMirrors();
            _waypoints.Clear();
            _explosions.Clear();   // nobody stays fire- and explosion-proof
            Melee.Clear();         // nor with their melee defence lowered
            _assist?.Clear();
            _speech?.Stop();
            _missionBlock.Restore();   // a guest's own missions back before the mod goes
            _dialogue.Reset();
            _doors.Clear();    // doors back as our own game had them
            _party?.Leave();   // never leave us faded, frozen or without control
            _contests.Clear(_link);   // the contest we host is called off; its blips and markers go
            _spectate.Stop();   // the game's own camera back
            _pings.Clear(); _gifts.Clear();   // gifts nobody answered come back
            SessionLife.Clear();
            _emotes.Clear();
            EntityScan.Release();
            _campfires.Clear();
            _horseStow.Clear();
            _jobs.Clear();
            _loot.Clear();
            _travel.Clear();
            _support.Clear();
            _combat.Clear();
            _dialogue.Reset();
            _modTables.Clear(_link);   // we get up; the table we host closes
            _chat.Clear();
            if (_down != null && _down.IsDown) _down.GetUp(null, "co-op stopped");
            _link?.Dispose();
            _builtIn?.Dispose();
            _updater?.Stop();
            AppDomain.CurrentDomain.SetData("rdr2coop.puppets", null);
            AppDomain.CurrentDomain.SetData("rdr2coop.copies", null);
        }

        // Too far away for a puppet: a named marker at where they are, moved once a
        // second, so the map shows everyone in the session wherever they ride.
        void FarMarker(Remote r, byte id, long now)
        {
            if (!r.HasLast) { Blips.Remove(ref r.FarBlip); r.FarMission = false; return; }
            // A letterbox or a checkpoint settle does not move or create the pin.
            if (Cutscenes.Playing || MissionProbe.InMissionScene
                || MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet)
                return;
            if (r.FarBlip == 0 || !MAP.DOES_BLIP_EXIST(r.FarBlip))
            {
                r.FarBlip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_FRIENDLY"), ToGame(r.Last.Position));
                r.FarMission = false;
                if (r.FarBlip != 0) { MAP._SET_BLIP_NAME(r.FarBlip, NameTag.Blip(_link.NameOf(id))); Blips.Mine.Add(r.FarBlip); }
                r.FarBlipMs = now;
            }
            else if (now - r.FarBlipMs > 1000)
            {
                MAP.SET_BLIP_COORDS(r.FarBlip, ToGame(r.Last.Position));
                r.FarBlipMs = now;
            }
            if (r.FarBlip == 0) return;
            bool story = MissionProbe.StoryMission;
            if (story == r.FarMission) return;
            r.FarMission = story;
            if (story) MAP.BLIP_ADD_MODIFIER(r.FarBlip, 0xC586CF7A);
            else MAP.BLIP_REMOVE_MODIFIER(r.FarBlip, 0xC586CF7A);
        }

        static uint[] _shopScripts;

        // True while a shop script is running. Not asked during a hold: the last answer stands.
        static bool ShopOpen()
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene) return false;
            if (_shopScripts == null)
            {
                _shopScripts = new[]
                {
                    "shop_barber", "shop_butcher", "shop_doctor", "shop_gunsmith", "shop_horse_shop",
                    "shop_general", "shop_tailor", "shop_trapper", "shop_pearson", "shop_fence",
                }.Select(MISC.GET_HASH_KEY).ToArray();
            }
            foreach (uint h in _shopScripts)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(h) > 0) return true;
            return false;
        }

        static uint[] _doorShops, _otherShops;
        static uint _gunsmith;

        bool InStory() => MissionProbe.StoryMission || (_hostWorld != null && _hostWorld.InHostStory);

        // The Valentine gun store script. A story visit (John, the catalogue) is not parked at the door.
        bool GunsmithOpen()
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return false;
            if (_gunsmith == 0) _gunsmith = MISC.GET_HASH_KEY("shop_gunsmith");
            return SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(_gunsmith) > 0;
        }

        // A lockbox, a general store, a doctor, a butcher, a fence, the trapper, or a catalogue.
        // Not the four door shops. One take, said once. The stand-in is not parked at the door.
        internal static bool OtherShop()
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return false;
            if (_otherShops == null)
            {
                _otherShops = new[]
                {
                    "shop_camp_lockbox", "shop_general", "shop_doctor", "shop_butcher",
                    "shop_fence", "shop_trapper", "shop_pearson", "shop_post_office", "shop_photo_studio",
                    "shop_train_station", "shop_newspaper_boy", "shop_hotel",
                    "shop_market", "shop_bait", "shop_dynamic", "vanhorntradingpost",
                    "bigvalleytrapper", "dakotarivertrapper", "roanoketrapper", "talltreestrapper",
                }.Select(MISC.GET_HASH_KEY).ToArray();
            }
            foreach (uint h in _otherShops)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(h) > 0) return true;
            return false;
        }


        // Barber, tailor, gunsmith, or the stable. The other screen keeps its camera
        // and sees a stand-in where we walked in. Not asked during a hold.
        internal static bool DoorShop()
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return false;
            if (_doorShops == null)
            {
                _doorShops = new[] { "shop_barber", "shop_tailor", "shop_gunsmith", "shop_horse_shop" }
                    .Select(MISC.GET_HASH_KEY).ToArray();
            }
            foreach (uint h in _doorShops)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(h) > 0) return true;
            return false;
        }

        internal static void Note(string text) { Log(text); Say(text); }

        // Testing aid: there in one go, horse and all, on the ground.
        void RequestTeleport()
        {
            if (_link == null || _link.State != LinkState.Connected) return;
            if (MissionProbe.InMissionScene || MissionProbe.HostQuiet || Cutscenes.Playing)
            {
                Say("Co-op: wait until the scene ends");
                return;
            }
            var me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            Vector3 at = default;
            string name = null;
            float heading = 0f;
            float best = float.MaxValue;
            foreach (var kv in _remotes)
            {
                var r = kv.Value;
                Vector3 p;
                if (r.Puppet != null && r.Puppet.Exists) p = r.Puppet.Position;
                else if (r.HasLast) p = ToGame(r.Last.Position);
                else continue;
                float d = p.DistanceTo(me.Position);
                if (d >= best) continue;
                best = d;
                at = p;
                name = _link.NameOf(kv.Key);
                heading = r.HasLast ? r.Last.Heading : 0f;
            }
            if (name == null) { Say("Co-op: nobody to teleport to"); return; }
            double rad = heading * Math.PI / 180.0;
            _teleportAt = at + new Vector3((float)Math.Cos(rad) * 2f, (float)Math.Sin(rad) * 2f, 0f);
            _teleportName = name;
            _teleportPending = true;
            Say("Co-op: going to " + name);
        }

        internal static unsafe void TravelTo(Vector3 at, string name, string verb = "travelled to")
        {
            var me = Game.Player.Character;
            int mover = RideDouble.Mover(me);
            CAM.DO_SCREEN_FADE_OUT(300);
            for (int i = 0; i < 20 && !CAM.IS_SCREEN_FADED_OUT(); i++) Yield();
            STREAMING.REQUEST_COLLISION_AT_COORD(at);
            ENTITY.SET_ENTITY_COORDS(mover, at, false, false, false, false);
            for (int i = 0; i < 120 && !ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover); i++) Yield();
            float z = 0f;
            if (MISC.GET_GROUND_Z_FOR_3D_COORD(at.X, at.Y, at.Z + 20f, &z, false))
                ENTITY.SET_ENTITY_COORDS(mover, new Vector3(at.X, at.Y, z + 0.5f), false, false, false, false);
            CAM.DO_SCREEN_FADE_IN(600);
            Say("Co-op: " + verb + " " + name);
        }

        static int Clamp(int v, int lo, int hi) => Math.Max(lo, Math.Min(hi, v));

        static Keys ParseKey(string s, Keys fallback) =>
            !string.IsNullOrWhiteSpace(s) && Enum.TryParse(s, true, out Keys k) ? k : fallback;

        internal static Vec3 ToNet(Vector3 v) => new Vec3(v.X, v.Y, v.Z);
        internal static Vector3 ToGame(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

        internal static void Say(string text)
        {
            if (string.IsNullOrEmpty(text) || Cutscenes.Playing || MissionProbe.InMissionScene) return;
            text = new string(text.Where(c => c != '~' && c != '<' && c != '>').ToArray());
            if (!TableGames.Hold(text)) Screen.DisplaySubtitle(text);
        }

        // [Testing] TraceJoins=Yes: for 20 s after anyone joins or leaves, or a
        // story cutscene starts or ends, log a marker before each step of the
        // tick, so the last line before a ScriptHook error names the step that failed.
        internal static bool TraceOn;
        static int _traceUntil;
        internal static void Trace(string step)
        {
            Steps.Add(step);
            if (TraceOn && Environment.TickCount - _traceUntil < 0) Log("trace " + step);
        }

        // Always on (beta): the tick's last steps, written when a native call crashes. The loader's "Caught fatal
        // unhandled exception: SEHException ... NativeCall ... DoTick" names no step of ours (64 players, 3 Dec).
        internal static readonly StepTrail Steps = new StepTrail(48);
        static int _crashTraceAt;
        static bool _crashTraced;   // int.MinValue as "never" overflowed in TickCount - it, so no trace was ever written (8 Dec)
        static void OnFirstChance(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            var ex = e.Exception;
            if (!(ex is System.Runtime.InteropServices.SEHException || ex is AccessViolationException)) return;
            if (_crashTraced && Environment.TickCount - _crashTraceAt < 60000) return;   // once a minute
            _crashTraced = true; _crashTraceAt = Environment.TickCount;
            Log($"crash trace: {ex.GetType().Name} ({ex.Message}); the tick's last steps: {Steps.Last(24)}");
        }

        internal static void StartTrace() { if (TraceOn) _traceUntil = Environment.TickCount + 20000; }

        static readonly object LogLock = new object();   // the server and UPnP threads log too

        internal static void Log(string line)
        {
            try
            {
                lock (LogLock)
                    File.AppendAllText(Path.Combine("scripts", "RDR2Coop.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine);
                MissionRecorder.OnLog(line);
            }
            catch (Exception) { }
        }
    }
}
