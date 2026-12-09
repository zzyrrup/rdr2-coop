// Showing an area another game runs: our own game stops spawning people, and
// the owner's NPCs are drawn as copies ("mirrors") that follow its snapshots.
// Hits on mirrors go to the owner, which decides who dies.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MirrorWorld
    {
        sealed class Mirror
        {
            public int Ped;
            public uint Model;
            public uint Weapon;
            public long LastTaskMs;
            public int Group = -1;   // -1 not set yet, 0 neutral copies, 1 hostile
            public uint Outfit;
            public int LastShots = -1;
            public long KillSentMs;      // we killed this copy (fists, a finishing move, anything): when the owner was told
            public bool KillPending;     // ... and the hit loop still has to tell them
            public bool KnockoutSent;
            public bool GrappleSent;
            public long GrappleMs;
            public long StrikeMs;
            public bool Targetable;
            public bool TargetLogged;
            public bool NameBlanked;
            public string Prompt;
            public bool BloodPool;
            public bool SeenDead;       // the owner has had this copy dead
            public int AliveReadings;   // alive readings since that death
            public long BusyUntilMs;
            public bool Standing;
            public int Blip;
            public bool HogtieSent;
            public bool OwnerRope;
            public bool ReleasedRope;
            public uint LookSig;
            public bool? Guarded;        // can't be hurt here (the owner's horse, a mission ally); null: not set yet
            public EntityAction Action;
            public uint Scenario;
            public bool Frozen;          // the copy is held where the owner's script froze it
            public byte NetState;        // the move-network state last asked for
            public bool ActionReady;     // combat-ready stance, the owner's action mode
            public bool Shown;           // clothes are on and the ped is visible
            public bool Bound;           // migration: our own real ped, driven after the stream's copy — never deleted here
            public int OldMaxHealth;     // ... its real health pool, back on it when the loan ends
            public readonly Gunfire Fire = new Gunfire();   // its shots as real 0-damage bullets
            public int Baseline = Peds.TrapHealth;          // the health its trap last knew: local hits show against it
            public byte HealthPct = 100;                    // the owner's last word on its health
            public int LassoHolder;                         // the ped we had lasso it (a puppet), for letting go
            public bool LassoSent;                          // we roped it ourselves and the owner was told
            public long KillSetMs;                          // the owner's NPC died: when we set this copy's health to 0 (once per death); -1 died here
            public long TalkSentMs;                         // our last greeting or taunt to it went out then
        }

        sealed class MirrorVehicle
        {
            public int Veh;
            public uint Model;
            public int StandIn;        // invisible local driver when the owner's has none
            public long LastDriveMs;
            public long DriverlessSinceMs = -1;
            public long LastSpeedMs;
            public long LastSnapLogMs, LastSnapMs;
            public long FarSinceMs = -1;   // first moment of the current spell more than VehicleBlockedGap off
            public int Blip;
            public bool Wrecked;
            public byte BodyPct = 255;
        }

        // How copy vehicles follow the owner's: "drive" (an AI driver chases
        // the real position) or "glide" (the body follows it exactly by
        // velocity; the horses are only told how fast to pull).
        public static string VehicleMode = "glide";

        // Measurements, logged every 10 s while copies exist.
        double _gapSum; int _gapCount; float _gapMax; int _snaps; long _lastStatsMs;

        sealed class MirrorTrain
        {
            public int Train;
            public uint Config;
            public long LastFixMs;
            public List<int> Cars = new List<int>();   // its carriages, removed with it even when the engine went first
        }

        const float TrainFixDistance = 40f;
        readonly Dictionary<ushort, MirrorTrain> _trains = new Dictionary<ushort, MirrorTrain>();
        readonly List<int> _oldTrains = new List<int>();   // copies DELETE_MISSION_TRAIN didn't remove at once (one just made): tried again
        bool _trainsOff;

        const float ClearRadius = 200f;
        const float VehicleSnapDistance = 15f;
        // Glide holds a copy within ~1 m; one more than this off for a second is blocked (rock, fence, its own team).
        const float VehicleBlockedGap = 5f;
        readonly Dictionary<ushort, MirrorVehicle> _vehicles = new Dictionary<ushort, MirrorVehicle>();
        readonly WorldBuffer _buffer;
        readonly Dictionary<ushort, Mirror> _mirrors = new Dictionary<ushort, Mirror>();
        long _hitLogMs, _deadLogMs;   // diagnostics (0.9.0): one line a second at most
        readonly Random _rng = new Random();
        const int KillWaitMs = 3000;  // a copy we killed stays down this long for the owner's game to catch up
        readonly HashSet<uint> _missingModels = new HashSet<uint>();   // not in this game's files: never tried again
        readonly RetryBook _retry = new RetryBook();                     // refused or slow for now: tried again after a wait
        readonly Dictionary<uint, long> _loadingSince = new Dictionary<uint, long>();
        readonly SpawnBudget _spawns = new SpawnBudget();   // a few new copies a frame: a town all at once refused models
        long _lastClearMs;
        readonly HashSet<int> _hidden = new HashSet<int>();

        // People we deal with ourselves (a suggestion in #suggestions, 7 Dec 2026, and 4 more players: shopkeepers, barbers and
        // the townsfolk you meet were invisible to guests but could be heard): their scripts' people stay ours, visible
        // and usable, and the owner's copy of the same person (same model, close by) isn't spawned on top of them. Logs
        // 6-7 Dec: av_barber_shaving's u_m_m_valbarber_01, shop_pearson's cs_mrpearson, spd_thomasdowne1's cs_thomasdown...
        static readonly string[] ServiceScripts =
        {
            "shop_bait", "shop_barber", "shop_butcher", "shop_doctor", "shop_dynamic", "shop_fence",
            "shop_general", "shop_gunsmith", "shop_horse_shop", "shop_horse_shop_sp", "shop_hotel", "shop_market",
            "shop_newspaper_boy", "shop_pearson", "shop_photo_studio", "shop_post_office", "shop_tailor", "shop_train_station",
            "shop_trapper", "spd_agnesdowd1", "spd_andershelgerson", "spd_armadillotowncrier", "spd_blandpreacher", "spd_blindmancassidy1",
            "spd_blindmancassidy_horse_buck", "spd_bummicky1", "spd_bummicky2", "spd_bummicky3", "spd_bummicky4", "spd_bummicky5",
            "spd_bummicky6", "spd_bummicky7", "spd_chelonianmaster1", "spd_civilwarcommando", "spd_crackpotrobot", "spd_dorotheawicklow1",
            "spd_dorotheawicklow2", "spd_endlessstrainer1", "spd_eugenicsproponent", "spd_gavin1", "spd_gavin2", "spd_giant",
            "spd_giant_birds", "spd_grizzledjon1", "spd_joebutler1", "spd_joebutler2", "spd_joebutler3", "spd_joebutler4",
            "spd_johnmadman", "spd_lillianpowell1", "spd_lillianpowell2", "spd_lillianpowell3", "spd_lillianpowell4", "spd_madscientist",
            "spd_mayorofstrawberry1", "spd_philosopher1", "spd_poorjoe1", "spd_sheriffoftumbleweed", "spd_soothsayer1", "spd_sunworshipper1",
            "spd_swampweirdo1", "spd_thomasdowne1", "spd_timothydonahue1", "spd_timothydonahue2", "spd_tinyhermit1", "spd_vampire",
            "town_secrets_er_daughter", "town_secrets_sd_trelawny", "town_secrets_strawberry", "town_secrets_val_moira", "av_barber_shaving", "av_shopkeeper_restock",
            "saloon_dining", "saloon_conversations", "bathing", "scarletthorseshop", "vanhorntradingpost", "bigvalleytrapper",
            "dakotarivertrapper", "roanoketrapper", "talltreestrapper", "generic_shop_ui_events",
        };
        static HashSet<uint> _serviceHashes;
        readonly Dictionary<int, uint> _service = new Dictionary<int, uint>();   // our kept ped -> its model
        readonly HashSet<uint> _serviceLogged = new HashSet<uint>();
        const float ServiceSame = 15f;

        static unsafe bool IsService(int h)
        {
            if (_serviceHashes == null) _serviceHashes = new HashSet<uint>(ServiceScripts.Select(n => MISC.GET_HASH_KEY(n)));
            ulong* arg = stackalloc ulong[4];
            return _serviceHashes.Contains(ENTITY._GET_ENTITY_SCRIPT(h, arg));
        }

        // The owner's copy would stand on our own shopkeeper / stranger: not spawned (true), and removed if it was.
        bool ServiceHere(EntityState e)
        {
            if (_service.Count == 0) return false;
            var at = CoopScript.ToGame(e.Position);
            foreach (var kv in _service)
                if (kv.Value == e.Model && Peds.Exists(kv.Key) && Peds.Position(kv.Key).DistanceTo(at) < ServiceSame)
                {
                    if (_serviceLogged.Add(e.Model)) CoopScript.Log($"service people: the owner's {e.Model:X8} is ours here too (ped {kv.Key}): no copy, ours stays to deal with");
                    return true;
                }
            return false;
        }
        readonly HashSet<ushort> _taken = new HashSet<ushort>();   // copy horses we got on: ours now, never copied again
        // Migration (bubbles, [Gameplay] EntityMigration): _bound = our own real peds a follower simulates
        // (driven after the follower's stream id); _sim = their peds granted to us (our game simulates them);
        // _released = stream entries of a handback, ignored until they stop coming (never a fresh copy of our own ped).
        readonly Dictionary<ushort, (int handle, int maxHealth)> _bound = new Dictionary<ushort, (int, int)>();
        readonly Dictionary<ushort, int> _sim = new Dictionary<ushort, int>();
        readonly HashSet<ushort> _released = new HashSet<ushort>();
        // Copies that wouldn't die when the owner's NPC did: removed, not spawned again until the owner says alive or it
        // leaves the stream. Health 0 every frame on a copy that wouldn't die crashed guests inside the native (#116).
        readonly HashSet<ushort> _wontDie = new HashSet<ushort>();
        const int CopyDieWaitMs = 3000;
        readonly HashSet<int> _horseLogged = new HashSet<int>();   // breeds already logged by the guest clear   // our own script-made people (camp, side quests), hidden while we show the owner's world
        static uint _neutralGroup, _hostileGroup, _allyGroup;   // the joaat of fixed names: the same for every instance; made on first use, owner or follower
        byte _myId;
        ushort _hostCoach;
        long _coachAsideMs = -2000;
        bool _coachAsideSaid;
        readonly HashSet<uint> _coachHidden = new HashSet<uint>();
        readonly HashSet<ushort> _deadHorses = new HashSet<ushort>();

        public MirrorWorld(int smoothingMs) { _buffer = new WorldBuffer(smoothingMs); }

        public void Push(WorldSnapshot w, long at) => _buffer.Push(w, at);
        public long NewestMs => _buffer.NewestMs;

        // owner: the game whose area we show; puppets: every other player here.
        ServerLink _link;
        byte _ownerId;

        /// <summary>Bubbles ([Gameplay] Bubbles, src/Net/Bubbles.cs): one of these per linked player, next to our own
        /// world; nothing of ours is suppressed, cleared or hidden here then (the crowd rule in CoopScript decides).</summary>
        public static bool Bubbles;
        bool _copiesOnly;   // a side stream (a guest's lawmen): do not touch this game's crowd, trains, or people

        /// <summary>Everything this mirror made (copies, their vehicles, stand-in drivers, trains): our own world never
        /// sends these on (bubbles).</summary>
        public IEnumerable<int> MadeHandles() =>
            _mirrors.Values.Select(m => m.Ped).Concat(_vehicles.Values.SelectMany(v => new[] { v.Veh, v.StandIn })).Concat(_trains.Values.Select(t => t.Train)).Where(h => h != 0);

        // Copies of someone else's lawmen, beside our own world. No ambient clear and no train wipe.
        public void TickLaw(ServerLink link, byte owner, IDictionary<byte, Puppet> puppets, long now)
        {
            _copiesOnly = true;
            try { Tick(link, owner, puppets, now); }
            finally { _copiesOnly = false; }
        }

        public void Tick(ServerLink link, byte owner, IDictionary<byte, Puppet> puppets, long now, ushort hostCoach = 0)
        {
            _link = link;
            _ownerId = owner;
            _hostCoach = hostCoach;
            if (!_copiesOnly && !Bubbles && !AllowAmbient) SuppressAmbient();
            if (!MissionProbe.StoryMission && _twinLogged.Count > 0) _twinLogged.Clear();
            // Sampled first: the clear keeps an ambient person one of these states is about to adopt.
            var states = _buffer.Sample(now);
            _lastStates = states;
            if (!_copiesOnly && !Bubbles && !AllowAmbient && now - _lastClearMs > 1000)
            {
                _lastClearMs = now;
                ClearLocalPeds(puppets.Values, states);
            }
            _myId = link.MyId;

            // Vehicles before people, so passengers have somewhere to sit.
            var drivenByCopy = new HashSet<ushort>(states.Where(e => e.VehicleId != 0 && e.Seat == -1 && !e.Dead).Select(e => e.VehicleId));
            var vseen = new HashSet<ushort>();
            foreach (var v in _buffer.SampleVehicles(now))
            {
                vseen.Add(v.Id);
                UpdateVehicle(v, drivenByCopy.Contains(v.Id), now);
            }
            foreach (var id in _vehicles.Keys.Where(id => !vseen.Contains(id)).ToList()) RemoveVehicle(id);
            LogStats(now);

            // Trains: none of our own while we show someone else's area.
            if (!_copiesOnly && !_trainsOff && !Bubbles) { VEHICLE.SET_RANDOM_TRAINS(false); VEHICLE.DELETE_ALL_TRAINS(); _trainsOff = true; }
            foreach (int old in _oldTrains.ToList()) { int h = old; if (Peds.Exists(h)) DeleteTrain(ref h); if (!Peds.Exists(old)) _oldTrains.Remove(old); }
            var tseen = new HashSet<ushort>();
            foreach (var t in _buffer.LatestTrains())
            {
                tseen.Add(t.Id);
                UpdateTrain(t, now);
            }
            foreach (var id in _trains.Keys.Where(id => !tseen.Contains(id)).ToList()) RemoveTrain(id);

            // A copy horse we sit on is ours from now on (the owner's game keeps its own): steered after the
            // owner's, it would throw us straight off (guests couldn't ride a horse they took, 29 Oct).
            int myPed = PLAYER.PLAYER_PED_ID();
            int myMount = PED.IS_PED_ON_MOUNT(myPed) ? PED.GET_MOUNT(myPed) : 0;
            if (myMount != 0) foreach (var kv in _mirrors.Where(kv => kv.Value.Ped == myMount).ToList()) Take(kv.Key, kv.Value);

            var seen = new HashSet<ushort>();
            // Horses first, then whoever is fighting, then animals (a herd), then the nearest. A busy town fills in a few copies a frame.
            _spawns.NewFrame();
            var meAt = Game.Player.Character != null ? Game.Player.Character.Position : Vector3.Zero;
            foreach (var e in states.OrderBy(s => s.MountId == 0 ? 0 : 1).ThenBy(s =>
                (s.Flags & EntityFlags.Hostile) != 0 ? 0 : (s.Flags & EntityFlags.Blipped) != 0 ? 1 : (s.Flags & EntityFlags.Animal) != 0 ? 2 : 3).ThenBy(s =>
            {
                var p = CoopScript.ToGame(s.Position);
                float dx = p.X - meAt.X, dy = p.Y - meAt.Y, dz = p.Z - meAt.Z;
                return dx * dx + dy * dy + dz * dz;
            }))
            {
                seen.Add(e.Id);
                Update(e, puppets, now);
            }
            foreach (var id in _mirrors.Keys.Where(id => !seen.Contains(id)).ToList()) Remove(id);
            _released.RemoveWhere(id => !seen.Contains(id));   // the handback's stream entries stopped coming
            _wontDie.RemoveWhere(id => !seen.Contains(id));
            SimTick(now);
            TalkScan(now);

            int me = PLAYER.PLAYER_PED_ID();
            int melee = me != 0 ? PED.GET_MELEE_TARGET_FOR_PED(me) : 0;
            bool swinging = me != 0 && (PED.IS_PED_PERFORMING_MELEE_ACTION(me, 1, 0) || PED.IS_PED_IN_MELEE_COMBAT(me));
            bool lunging = Lunging(me);
            foreach (var kv in _mirrors)
            {
                if (!Peds.Exists(kv.Value.Ped)) continue;
                // We killed our copy outright (a punch, a finishing move): the owner's NPC dies too (bug #9: it got back up).
                if (kv.Value.KillPending)
                {
                    kv.Value.KillPending = false;
                    int b = 0;
                    unsafe { PED.GET_PED_LAST_DAMAGE_BONE(kv.Value.Ped, &b); }
                    uint how = PED.GET_PED_CAUSE_OF_DEATH(kv.Value.Ped);
                    link.SendHit(owner, kv.Key, Hit.Kill, b, how);
                    HitMarker.Kill();
                    Blood.Spray(kv.Value.Ped, b == Hit.HeadBone, how, true);
                    CoopScript.Log($"copy {kv.Key} ({kv.Value.Model:X8}) killed in our game by us (cause {how:X8}): told {owner}'s game to kill it");
                    continue;
                }
                // Dying because the owner's NPC died: its trap health set back to 1+ here undid that health 0 every
                // frame, so the copy never died and got health 0 again each tick until the native crashed (#116).
                if (ENTITY.IS_ENTITY_DEAD(kv.Value.Ped) || kv.Value.Guarded == true || kv.Value.KillSetMs != 0) continue;
                bool incap = PED.IS_PED_INCAPACITATED(kv.Value.Ped);
                bool grappled = PED.GET_PED_IS_BEING_GRAPPLED(kv.Value.Ped) && PED._GET_PED_GRAPPLER(kv.Value.Ped) == me;
                var brawl = Brawl.Notice(incap, grappled, kv.Value.KnockoutSent, kv.Value.GrappleSent);
                if (brawl == Brawl.Kind.Knockout)
                {
                    kv.Value.KnockoutSent = true;
                    link.SendAction(owner, ActionKind.Knockout, kv.Key);
                    CoopScript.Log($"copy {kv.Key} ({kv.Value.Model:X8}) knocked out by us: told {owner}'s game");
                }
                bool horse = PED._IS_THIS_MODEL_A_HORSE(kv.Value.Model);
                bool tackled = !horse && BrawlStrike.Tackle(BrawlStrike.Open(false, false), melee == kv.Value.Ped, grappled,
                    PED.IS_PED_RAGDOLL(kv.Value.Ped), lunging);
                if (!horse && (brawl == Brawl.Kind.Grapple || tackled) && BrawlStrike.Again(now, kv.Value.GrappleMs))
                {
                    bool first = kv.Value.GrappleMs == 0 || now - kv.Value.GrappleMs > 2000;
                    kv.Value.GrappleSent = true;
                    kv.Value.GrappleMs = now;
                    kv.Value.BusyUntilMs = now + 1800;   // Steer would cancel the hold
                    link.SendAction(owner, ActionKind.Grapple, kv.Key);
                    if (first) CoopScript.Log($"copy {kv.Key} ({kv.Value.Model:X8}) tackled by us: told {owner}'s game");
                }
                int damage = Peds.TakeTrapped(kv.Value.Ped, me, 0, out int bone);
                bool fists = false;
                if (BrawlStrike.Swing(true, melee == kv.Value.Ped, swinging,
                        ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(kv.Value.Ped, me, true, true),
                        damage, now, kv.Value.StrikeMs))
                {
                    fists = true;
                    damage = BrawlStrike.FistDamage;
                    bone = 0;
                    kv.Value.StrikeMs = now;
                    ENTITY.CLEAR_ENTITY_LAST_DAMAGE_ENTITY(kv.Value.Ped);
                }
                if (damage > 0)
                {
                    uint weapon = fists ? 0 : Peds.CurrentWeapon(me);
                    int react = HitReact.ReactionMs(fists || BrawlStrike.Fists(weapon, MISC.GET_HASH_KEY("WEAPON_UNARMED")), damage);
                    if (react > 0 && !grappled)
                    {
                        AUDIO.PLAY_PAIN(kv.Value.Ped, react >= 300 ? 8 : 1, 1f, false, false);
                        if (react >= 300) PED.SET_PED_TO_RAGDOLL(kv.Value.Ped, react, react, 0, false, false, null);
                        else if (damage >= 40)
                        {
                            PED.SET_PED_CAN_RAGDOLL(kv.Value.Ped, true);
                            PED.SET_PED_TO_RAGDOLL(kv.Value.Ped, 700, 700, 0, false, false, null);
                        }
                        kv.Value.BusyUntilMs = now + react;
                    }
                    link.SendHit(owner, kv.Key, (short)Math.Min(damage, Hit.MaxDamage), bone, weapon);   // more is dropped as a bad packet
                    HitMarker.Hit();
                    Blood.Spray(kv.Value.Ped, bone == Hit.HeadBone, weapon, true);
                    if (now - _hitLogMs > 1000) { _hitLogMs = now; CoopScript.Log($"hit sent to {owner}'s game: copy {kv.Key}, damage {damage}"); }
                }
                // The owner's word on its health, applied to the trap: local hits measure against
                // the baseline, then the baseline follows the owner, so a copy limps and weakens
                // with the real one instead of standing fresh until it drops dead (v15).
                int want = Math.Max(1, kv.Value.HealthPct * (Peds.TrapHealth / 100));
                kv.Value.Baseline = want;
                if (ENTITY.GET_ENTITY_HEALTH(kv.Value.Ped) != want) ENTITY.SET_ENTITY_HEALTH(kv.Value.Ped, want, 0);
            }
        }

        // A punch is bit 1. The higher bits are the lunges and holds. A tackle
        // uses one of those, and the grapple flag often stays false.
        static bool Lunging(int me)
        {
            if (me == 0) return false;
            int[] bits = { 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096 };
            for (int i = 0; i < bits.Length; i++)
                if (PED.IS_PED_PERFORMING_MELEE_ACTION(me, bits[i], 0)) return true;
            return false;
        }

        // The owner's game says this copy's NPC lives, and it decides: up again where it fell. Removing it made it
        // vanish ("they fall off the map") and pop up again. Its trap and tasks are set again on the next update.
        const int CorpseAliveReadings = 2;

        // Beta evidence (3 Dec: copies dying on guests only, in random events, killer unknown): what killed it and where.
        static unsafe string DeathDetail(Mirror m, EntityState e)
        {
            ulong* arg = stackalloc ulong[4];
            var me = Game.Player.Character;
            return $" [model {e.Model:X8}, cause {PED.GET_PED_CAUSE_OF_DEATH(m.Ped):X8}, script {ENTITY._GET_ENTITY_SCRIPT(m.Ped, arg):X8}, " +
                   $"on fire {FIRE.IS_ENTITY_ON_FIRE(m.Ped)}, in vehicle {PED.IS_PED_IN_ANY_VEHICLE(m.Ped, false)}, owner action {e.Action}, " +
                   $"hostile {(e.Flags & EntityFlags.Hostile) != 0}, {Peds.Position(m.Ped).DistanceTo(me.Position):0} m from us]";
        }

        static bool Revive(Mirror m)
        {
            PED.RESURRECT_PED(m.Ped);
            PED.REVIVE_INJURED_PED(m.Ped);
            if (ENTITY.IS_ENTITY_DEAD(m.Ped)) return false;
            PED.CLEAR_PED_BLOOD_DAMAGE(m.Ped);
            m.BloodPool = false;
            TASK.CLEAR_PED_TASKS_IMMEDIATELY(m.Ped, false, true);
            m.KillSentMs = 0; m.KillPending = false; m.LastTaskMs = 0; m.Guarded = null; m.KnockoutSent = false; m.GrappleSent = false; m.GrappleMs = 0; m.Targetable = false;
            return true;
        }

        // Whether we caused this copy's death: the game names us as its source, or we damaged it.
        static bool KilledByUs(int ped)
        {
            int me = PLAYER.PLAYER_PED_ID();
            // Dead, we kill nobody: while players lay dead every copy that came near died "by us" (cause 0) and the
            // host's NPCs were killed with it, hundreds a minute (several testers, 31 Oct).
            if (ENTITY.IS_ENTITY_DEAD(me)) return false;
            return PED.GET_PED_SOURCE_OF_DEATH(ped) == me || ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, me, true, true);
        }

        void Update(EntityState e, IDictionary<byte, Puppet> puppets, long now)
        {
            if (PosseBountyCarry.OwnsCopy(_ownerId, e.Id, e.Model)) return;
            // The owner's own horse while they're on foot: their stand-in's horse already
            // waits where they got off (0.8.0), so a copy would be a second horse.
            if ((e.Flags & EntityFlags.PlayerHorse) != 0 && puppets.TryGetValue(_ownerId, out var op) && op.HasWaitingHorse)
            {
                if (_mirrors.ContainsKey(e.Id)) Remove(e.Id);
                return;
            }
            if ((e.Flags & EntityFlags.PlayerHorse) != 0 && e.Dead)
            {
                bool held = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                    || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
                bool listed = _mirrors.ContainsKey(e.Id);
                if (held)
                {
                    if (!listed) return;
                }
                else if (HorseStay.LeaveDead(true, true, listed && Peds.Exists(_mirrors[e.Id].Ped)))
                {
                    if (listed) Remove(e.Id);
                    if (_deadHorses.Add(e.Id)) CoopScript.Log("horse: dead on the host; not spawned again here");
                    return;
                }
            }
            if (_taken.Contains(e.Id)) return;
            if (_taken.Contains(e.Id) || _released.Contains(e.Id) || _sim.ContainsKey(e.Id)) return;
            if (ServiceHere(e)) { if (_mirrors.ContainsKey(e.Id)) Remove(e.Id); return; }
            if (!e.Dead) _wontDie.Remove(e.Id);
            else if (_wontDie.Contains(e.Id)) return;   // dead in the owner's game and wouldn't die here: no new copy
            if (!_mirrors.TryGetValue(e.Id, out var m) || m.Model != e.Model || !Peds.Exists(m.Ped))
            {
                if (m != null) Remove(e.Id);
                int ped, oldMax = 0;
                // Migration: this stream entry is our own real ped (a follower simulates it): bound, not spawned.
                bool bound = _bound.TryGetValue(e.Id, out var b) && Peds.Exists(b.handle);
                if (bound) { ped = b.handle; oldMax = b.maxHealth; }
                else if (HostWorld.Sharing && MissionProbe.StoryMission && LocalMissionTwin(e))
                {
                    // Her mission script already has this person. A copy on top of them is the pile-up.
                    return;
                }
                else
                {
                    CoopScript.Trace($"mirror {e.Id}: adopt");
                    ped = Adopt(e);   // a matching ambient ped of ours: bound, not deleted + spawned
                    if (ped == 0)
                    {
                        if (!ModelReady(e.Model, now) || !_spawns.Take()) return;
                        CoopScript.Trace($"mirror {e.Id}: spawn {e.Model:X8}");
                        ped = Peds.Spawn(e.Model, CoopScript.ToGame(e.Position), e.Heading);
                        if (ped == 0)
                        {
                            if (_retry.Failed(e.Model, now, 5000))
                                CoopScript.Log($"cannot spawn model {e.Model:X8} right now (the game holds {World.GetAllPeds().Length} people, {_hidden.Count} of ours hidden): trying again in 5 s");
                            return;
                        }
                    }
                }
                m = new Mirror { Ped = ped, Model = e.Model, Bound = bound, OldMaxHealth = oldMax };
                _mirrors[e.Id] = m;
            }
            if (Cutscenes.Scripted.Contains(m.Ped)) return;   // playing the host's cutscene here
            if (Carrying.Copies.Contains(m.Ped)) return;   // a carried body is not also walked

            // The owner's horse and a story mission's allies: shown, never hurt here, since the owner's game ignores
            // our hits on them (a copy we could kill only dropped and came back). Anyone else is damage-trapped.
            bool guarded = !e.Dead && (e.Flags & (EntityFlags.PlayerHorse | EntityFlags.Protected)) != 0;   // dead in the owner's game: dies here too
            if (m.Guarded != guarded)
            {
                Peds.ArmTrap(m.Ped);   // full trap health either way, so the hit loop never reads a guarded copy's health as damage
                if (guarded) { ENTITY.SET_ENTITY_INVINCIBLE(m.Ped, true); ENTITY.SET_ENTITY_CAN_BE_DAMAGED(m.Ped, false); }
                m.Guarded = guarded;
            }

            // The same named outfit as in the owner's game (not a random one).
            if (e.Outfit != 0 && e.Outfit != m.Outfit)
            {
                CoopScript.Trace($"mirror {e.Id}: outfit");
                Looks.EquipOutfit(m.Ped, e.Outfit);
                m.Outfit = e.Outfit;
                m.Shown = false;   // a law outfit can strip the body; dress again if it did
                m.LookSig = 0;   // the full look goes on top of the outfit again
            }
            if (_looks.TryGetValue(e.Id, out var look) && look.Model == e.Model && m.LookSig != look.Signature())
            {
                CoopScript.Trace($"mirror {e.Id}: look");
                Looks.Apply(m.Ped, look);
                m.LookSig = look.Signature();
            }

            // A spawned ped starts in its model's default group; for Arthur's
            // or gang members' models that is the player's own group, which
            // the game won't let us aim at. Copies always use our own groups.
            int group = (e.Flags & EntityFlags.Hostile) != 0 ? 1 : (e.Flags & EntityFlags.Protected) != 0 ? 2 : 0;
            if (group != m.Group)
            {
                EnsureGroups();
                PED.SET_PED_RELATIONSHIP_GROUP_HASH(m.Ped, group == 1 ? _hostileGroup : group == 2 ? _allyGroup : _neutralGroup);
                m.Group = group;
            }
            // Online lets you lock onto camp, strangers and enemies. Allies stay
            // invincible when the mission is guarding them, so the lock does not kill them.
            // The flags are put back every tick: a spawned ped loses the aim lock on its own.
            bool canLock = !e.Dead;
            if (canLock)
            {
                int me = PLAYER.PLAYER_PED_ID();
                // Free-roam law and other hostiles are shot from well past the town
                // lock range. A story mission keeps the shorter range.
                float lockMetres = !MissionProbe.StoryMission && (e.Flags & EntityFlags.Hostile) != 0 ? 110f : 45f;
                if (me != 0 && ENTITY.GET_ENTITY_COORDS(me, true, false).DistanceTo(CoopScript.ToGame(e.Position)) < lockMetres)
                {
                    bool ally = (e.Flags & (EntityFlags.Protected | EntityFlags.PlayerHorse)) != 0;
                    Puppet.AllowWorldLock(m.Ped, ally);
                    if (!ally)
                    {
                        PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(m.Ped, false);
                        PED.SET_PED_CAN_RAGDOLL(m.Ped, true);
                        ENTITY.SET_ENTITY_CAN_BE_DAMAGED(m.Ped, true);
                    }
                    // Isham Odell, Pruett Brackett, and Cynthia Paxton are ambient
                    // saloon names. One blank, after a model change clears
                    // NameBlanked, stops them. Not a scan, and not on the host
                    // during EntityHold: that tick is the one that closed her.
                    if (Cutscenes.Playing || Cutscenes.Scripted.Contains(m.Ped)) { }
                    else if (MissionProbe.EntityHold && _link != null && _link.IAmHost) { }
                    else if (MissionProbe.StoryMission)
                    {
                        // After the scene, a gang member may have their name back.
                        // Anyone else stays blank until the mission ends. No list of
                        // town names: the blank covers every stranger.
                        string gang = GangNames.From(e.Model);
                        if (gang != null)
                        {
                            if (m.Prompt != gang)
                            {
                                PED._SET_PED_PROMPT_NAME(m.Ped, gang);
                                m.Prompt = gang;
                            }
                        }
                        else if (!m.NameBlanked)
                        {
                            PED._SET_PED_PROMPT_NAME(m.Ped, " ");
                            m.NameBlanked = true;
                            m.Prompt = " ";
                        }
                    }
                    else
                    {
                        // The mission is over. A hold tick does not rename anyone.
                        bool hold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene;
                        if (!hold && m.NameBlanked)
                        {
                            PED._SET_PED_PROMPT_NAME(m.Ped, "");
                            m.Prompt = "";
                            m.NameBlanked = false;
                        }
                        if (!hold)
                        {
                            string who = GangNames.From(e.Model);
                            if (who != null && m.Prompt != who)
                            {
                                PED._SET_PED_PROMPT_NAME(m.Ped, who);
                                m.Prompt = who;
                            }
                        }
                    }
                }
            }
            else if (m.Targetable)
            {
                PED.SET_PED_CAN_BE_TARGETTED(m.Ped, false);
                PED.SET_PED_CAN_BE_TARGETTED_BY_PLAYER(m.Ped, PLAYER.PLAYER_ID(), false);
            }
            if (canLock != m.Targetable)
            {
                m.Targetable = canLock;
                if (canLock && !m.TargetLogged && (MissionProbe.StoryMission || (e.Flags & EntityFlags.Blipped) != 0))
                {
                    m.TargetLogged = true;
                    CoopScript.Log($"mission combat: copy {e.Id} ({e.Model:X8}) can be locked onto");
                }
            }

            bool hostile = (e.Flags & EntityFlags.Hostile) != 0;
            // Free roam: the yellow X was the game's own blip copied onto random people.
            // A story target still gets the mark the owner has.
            Blips.Sync(ref m.Blip, m.Ped, CopyMark.Show(MissionProbe.StoryMission, (e.Flags & EntityFlags.Blipped) != 0, e.Dead),
                       hostile ? "BLIP_STYLE_ENEMY" : "BLIP_STYLE_COMPANION");
            if (!e.Dead && !m.Shown && !MissionProbe.StoryMission && PED.IS_PED_HUMAN(m.Ped))
            {
                Looks.ShowDressed(m.Ped);
                try { m.Shown = ENTITY.IS_ENTITY_VISIBLE(m.Ped); } catch (Exception) { m.Shown = true; }
            }

            bool deadHere = ENTITY.IS_ENTITY_DEAD(m.Ped);
            if (e.Dead)
            {
                m.SeenDead = true;
                m.AliveReadings = 0;
                if (deadHere)
                {
                    if (m.KillSetMs > 0) { long took = now - m.KillSetMs; _deaths++; _deathMsSum += took; _deathMsMax = Math.Max(_deathMsMax, took); m.KillSetMs = -1; }
                }
                else if (m.KillSetMs == 0)
                {
                    if (!MissionProbe.RestartHold && !MissionProbe.HostQuiet
                        && !MissionProbe.ReleaseTick && !MissionProbe.InMissionScene)
                    {
                        PED.SET_PED_CAN_RAGDOLL(m.Ped, true);
                        PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(m.Ped, false);
                        PED.SET_PED_TO_RAGDOLL(m.Ped, 3000, 6000, 0, false, false, null);
                    }
                    CoopScript.Trace($"mirror {e.Id}: kill");
                    ENTITY.SET_ENTITY_HEALTH(m.Ped, 0, 0);
                    m.KillSetMs = Math.Max(1, now);
                }
                else if (m.KillSetMs > 0 && now - m.KillSetMs > CopyDieWaitMs && ENTITY.GET_ENTITY_HEALTH(m.Ped) > 0)
                {
                    CoopScript.Log($"copy {e.Id} ({e.Model:X8}) is dead in the owner's game but still alive here {CopyDieWaitMs / 1000} s after health 0 " +
                                   $"(health {ENTITY.GET_ENTITY_HEALTH(m.Ped)}, ragdoll {PED.IS_PED_RAGDOLL(m.Ped)}, on mount {PED.IS_PED_ON_MOUNT(m.Ped)}, " +
                                   $"in vehicle {PED.IS_PED_IN_ANY_VEHICLE(m.Ped, false)}, guarded {m.Guarded}): removed, no new copy while it stays dead");
                    Remove(e.Id);
                    _wontDie.Add(e.Id);
                    return;
                }
                if (!m.BloodPool && (e.Flags & (EntityFlags.Animal | EntityFlags.PlayerHorse | EntityFlags.Protected)) == 0)
                {
                    m.BloodPool = true;
                    Blood.Pool(m.Ped);
                    Blood.Spray(m.Ped, false);
                }
                return;
            }
            // One alive packet after a death does not stand the corpse up. Two in a
            // row do: the owner cleared it. The release tick takes no new native.
            if (deadHere && m.SeenDead)
            {
                if (MissionProbe.ReleaseTick) return;
                m.AliveReadings++;
                if (Corpse.StaysDown(m.AliveReadings, false)) return;
                if (m.KillSentMs != 0 && now - m.KillSentMs < 8000) return;
                if (m.KillSentMs != 0 && !Corpse.Walks(e.Velocity.Length)) return;
                m.SeenDead = false;
                m.KillSentMs = 0;
                m.KillPending = false;
                m.KillSetMs = 0;
                if (Revive(m)) return;
                Remove(e.Id);
                return;
            }
            m.KillSetMs = 0;
            if (deadHere && m.SeenDead && ++m.AliveReadings < CorpseAliveReadings) return;   // the owner's dead flag flickered: wait for a second reading
            bool ownerRevived = deadHere && m.SeenDead;   // the owner said dead, now says alive: not a death of ours
            m.SeenDead = false;
            if (deadHere)
            {
                if (m.KillSentMs == 0 && KilledByUs(m.Ped)) { m.KillSentMs = now; m.KillPending = true; return; }   // the hit loop tells the owner; the body stays meanwhile
                if (m.KillSentMs > 0 && now - m.KillSentMs < KillWaitMs) return;
                if (now - _deadLogMs > 1000)
                {
                    _deadLogMs = now;
                    string what = ownerRevived ? $"copy {e.Id} is alive again in the owner's game after it said dead"
                                : m.KillSentMs > 0 ? $"copy {e.Id} we killed is still alive in the owner's game after {KillWaitMs / 1000} s"
                                                   : $"copy {e.Id} died in our game but not in the owner's, and not by us (source {PED.GET_PED_SOURCE_OF_DEATH(m.Ped)})";
                    what += DeathDetail(m, e);
                    bool back = Revive(m);
                    CoopScript.Log(what + (back ? ": back on its feet where it fell" : ": the game won't revive it: removed, respawns"));
                    if (back) return;
                }
                else if (Revive(m)) return;
                Remove(e.Id); return;   // died here but not in the owner's game, and won't get up: respawn next tick
            }

            // A lasso or hogtie, whoever started it, stays on this same NPC until that
            // player finishes. A hold does not start a new rope native.
            bool ropeHeld = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!ropeHeld)
            {
                bool ownerTied = e.Action == EntityAction.Hogtied || e.Action == EntityAction.Lassoed;
                bool copyTied = Peds.Exists(m.Ped) && (PED.IS_PED_HOGTIED(m.Ped) || PED.IS_PED_LASSOED(m.Ped));
                if (ownerTied) m.OwnerRope = true;
                if (RopeHold.Done(m.OwnerRope, ownerTied))
                {
                    m.OwnerRope = false;
                    m.HogtieSent = false;
                    m.ReleasedRope = true;
                    TASK.CLEAR_PED_TASKS(m.Ped, false, false);
                }
                if (m.ReleasedRope)
                {
                    if (!copyTied) m.ReleasedRope = false;
                    else return;
                }
                else if (copyTied && !ownerTied)
                {
                    if (!m.HogtieSent)
                    {
                        var kind = PED.IS_PED_HOGTIED(m.Ped) ? ActionKind.Hogtie : ActionKind.Lasso;
                        _link?.SendAction(_ownerId, kind, e.Id);
                        m.HogtieSent = true;
                        CoopScript.Log($"{kind} copy {e.Id}: told the owner");
                    }
                    return;
                }
                else if (!copyTied) m.HogtieSent = false;
            }
            else if (PED.IS_PED_HOGTIED(m.Ped))
            {
                if (e.Action != EntityAction.Hogtied && !m.HogtieSent)
                {
                    _link?.SendAction(_ownerId, ActionKind.Hogtie, e.Id);
                    m.HogtieSent = true;
                    CoopScript.Log($"hogtied copy {e.Id}: told the owner");
                }
                return;
            }

            // We roped this copy ourselves: the owner's stand-in of us lassoes the real one.
            bool ropedByUs = PED.IS_PED_LASSOED(m.Ped) && PED._GET_LASSOER_OF_PED(m.Ped) == PLAYER.PLAYER_PED_ID();
            if (ropedByUs != m.LassoSent)
            {
                m.LassoSent = ropedByUs;
                _link?.SendAction(_ownerId, ropedByUs ? ActionKind.Lasso : ActionKind.Unlasso, e.Id);
                CoopScript.Log(ropedByUs ? $"lassoed copy {e.Id}: told the owner" : $"let go of copy {e.Id}: told the owner");
            }

            // The weapon and its shots go on before the mount and seat checks, so a rider
            // or passenger shows them too (before v15 only foot soldiers were ever armed).
            if (e.Weapon != 0 && e.Weapon != m.Weapon && WEAPON.IS_WEAPON_VALID(e.Weapon))
            {
                CoopScript.Trace($"mirror {e.Id}: weapon {e.Weapon:X8}");
                WEAPON.GIVE_WEAPON_TO_PED(m.Ped, e.Weapon, 100, true, false, 0, false, 0.5f, 1f, 0, true, 0f, false);
                WEAPON.SET_PED_INFINITE_AMMO(m.Ped, true, e.Weapon);
                WEAPON.SET_CURRENT_PED_WEAPON(m.Ped, e.Weapon, true, 0, false, false);
                m.Weapon = e.Weapon;
            }
            byte heardHp = m.HealthPct;
            var heardAct = m.Action;
            m.HealthPct = e.HealthPct;
            bool quietBrain = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            RdoBrain.Note(e);
            if (!quietBrain && !e.Dead && (e.Flags & EntityFlags.Protected) != 0)
                RdoBrain.Ally(m.Ped, e, heardHp, heardAct, now);

            int newShots = Shots.NewShots(m.LastShots, e.Shots);
            m.LastShots = e.Shots;
            if (newShots > 0 && m.Weapon != 0 && (WEAPON.IS_WEAPON_A_GUN(m.Weapon) || WEAPON.IS_WEAPON_BOW(m.Weapon) || Gunfire.Thrown(m.Weapon)))
                m.Fire.Add(newShots);
            m.Fire.Tick(m.Ped, m.Weapon, TargetOf(e, puppets), 0.25f, now);   // real 0-damage bullets; the damage comes from the owner

            if (e.MountId != 0 && _mirrors.TryGetValue(e.MountId, out var horse) && Peds.Exists(horse.Ped))
            {
                if (!PED.IS_PED_ON_MOUNT(m.Ped)) PED.SET_PED_ONTO_MOUNT(m.Ped, horse.Ped, -1, true);
                return;   // the horse's own steering moves them both
            }

            // In a vehicle: in the seat. A train carriage is sent as the car number. Sit on that car's first bench,
            // and if the bench is full stand on the car.
            if (e.VehicleId != 0)
            {
                int inside = SeatVehicle(e.VehicleId, e.Seat);
                int sit = e.Seat;
                if (inside != 0 && Sync.Trains && _trains.TryGetValue(e.VehicleId, out var ride) && inside != ride.Train)
                    sit = 0;
                if (inside != 0 && Peds.SitIn(m.Ped, inside, sit, now)) return;
                if (inside != 0 && Peds.Position(m.Ped).DistanceTo(Peds.Position(inside)) > 2f)
                    ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, Peds.Position(inside), e.Heading, false, false, false);
                return;
            }
            if (PED.IS_PED_IN_ANY_VEHICLE(m.Ped, false)
                && !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet
                && !MissionProbe.InMissionScene && !MissionProbe.ReleaseTick)
                TASK.CLEAR_PED_TASKS_IMMEDIATELY(m.Ped, false, true);   // got out in the owner's game

            bool beast = (e.Flags & EntityFlags.Animal) != 0 && !PED._IS_THIS_MODEL_A_HORSE(m.Model);
            if (!beast && e.Weapon != 0 && e.Weapon != m.Weapon && WEAPON.IS_WEAPON_VALID(e.Weapon))
            {
                if (!WEAPON._HAS_WEAPON_ASSET_LOADED(e.Weapon)) WEAPON._REQUEST_WEAPON_ASSET(e.Weapon, 31, false);
                else
                {
                    WEAPON.GIVE_WEAPON_TO_PED(m.Ped, e.Weapon, 100, true, false, 0, false, 0.5f, 1f, 0, true, 0f, false);
                    WEAPON.SET_PED_INFINITE_AMMO(m.Ped, true, e.Weapon);
                    WEAPON.SET_CURRENT_PED_WEAPON(m.Ped, e.Weapon, true, 0, false, false);
                    WEAPON.SET_PED_CURRENT_WEAPON_VISIBLE(m.Ped, true, false, false, false);
                    if (Peds.CurrentWeapon(m.Ped) == e.Weapon) m.Weapon = e.Weapon;
                }
            }

            bool fighting = (e.Flags & EntityFlags.Shooting) != 0 || e.Action == EntityAction.Grappled;
            var snap = e;
            if (_buffer.TryRaw(e.Id, out var raw)) snap = raw;
            if (fighting && Peds.Position(m.Ped).DistanceTo(CoopScript.ToGame(snap.Position)) > Peds.TeleportDistance)
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, CoopScript.ToGame(snap.Position), snap.Heading, false, false, false);
            if (now < m.BusyUntilMs) return;   // let the shots finish; a seated ped already returned
            bool combatReady = (e.Flags & (EntityFlags.Hostile | EntityFlags.Shooting)) != 0 || e.Aim != 0;
            if (combatReady != m.ActionReady)
            {
                m.ActionReady = combatReady;
                try { PED.SET_PED_USING_ACTION_MODE(m.Ped, combatReady, -1, combatReady ? "DEFAULT_ACTION" : ""); }
                catch { }
            }
            // Free roam: a hostile with a gun and a player to fight does that fight here.
            // The shots still do no damage; the owner's ped takes the hits. A story
            // mission and a hold do not get this task. Anyone mid-lasso, hogtie, or
            // another action falls through to ActOut.
            bool combatHold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!combatHold && !MissionProbe.StoryMission && e.Action == EntityAction.None
                && (e.Flags & (EntityFlags.Hostile | EntityFlags.Protected)) == EntityFlags.Hostile
                && e.Aim != 0 && e.Weapon != 0 && WEAPON.IS_WEAPON_A_GUN(e.Weapon))
            {
                int foe = FightTarget(e, puppets);
                if (foe != 0)
                {
                    if (now - m.LastTaskMs > 800)
                    {
                        m.LastTaskMs = now;
                        m.Standing = false;
                        PED.SET_PED_TO_PLAYER_WEAPON_DAMAGE_MODIFIER(m.Ped, 0f);
                        PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(m.Ped, false);
                        TASK.TASK_COMBAT_PED(m.Ped, foe, 0, 16);
                    }
                    return;
                }
            }
            if (ActOut(m, e, puppets, now)) return;

            // A fistfight in the owner's game: swing here too, without hurting this player.
            // A gun stays on the aim and shot path above.
            bool gun = e.Weapon != 0 && WEAPON.IS_WEAPON_A_GUN(e.Weapon);
            if (!gun && BrawlStrike.ShowFight(e.Dead, e.Aim, e.Action == EntityAction.Struck) && e.Action == EntityAction.None
                && (e.Flags & EntityFlags.Shooting) == 0)
            {
                int who = e.Aim == _myId ? PLAYER.PLAYER_PED_ID()
                    : puppets != null && puppets.TryGetValue(e.Aim, out var fighter) && fighter.Exists ? fighter.Handle : 0;
                if (who == 0) { /* aim is at someone this game does not have: keep walking */ }
                else
                {
                    if (now - m.LastTaskMs > 800)
                    {
                        m.LastTaskMs = now;
                        m.Standing = false;
                        PED.SET_PED_TO_PLAYER_WEAPON_DAMAGE_MODIFIER(m.Ped, 0f);
                        PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(m.Ped, false);
                        uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
                        if (e.Weapon == 0 || e.Weapon == unarmed || WEAPON.IS_WEAPON_MELEE_WEAPON(e.Weapon))
                            WEAPON.SET_CURRENT_PED_WEAPON(m.Ped, unarmed, true, 0, false, false);
                        TASK.TASK_COMBAT_PED(m.Ped, who, 0, 16);
                    }
                    return;
                }
            }

            // Between shots: aim at whoever the owner says they fight.
            if ((e.Flags & EntityFlags.Shooting) != 0 && e.Aim != 0 && e.Velocity.Length < 1f)
            {
                if (now - m.LastTaskMs < Peds.RetaskEveryMs) return;
                m.LastTaskMs = now;
                m.Standing = false;
                TASK.TASK_AIM_GUN_AT_COORD(m.Ped, TargetOf(e, puppets), 600, false, false);
                return;
            }

            // A riderless horse right next to us: we may be getting on it; held still till we're on (then Take).
            if ((e.Flags & EntityFlags.Animal) != 0 && PED._IS_THIS_MODEL_A_HORSE(m.Model) && PED._IS_MOUNT_SEAT_FREE(m.Ped, -1)
                && Peds.Position(m.Ped).DistanceTo(Game.Player.Character.Position) < 3f) return;
            bool herd = !MissionProbe.EntityHold && !MissionProbe.ReleaseTick && !MissionProbe.InMissionScene
                && (e.Flags & EntityFlags.Animal) != 0 && (e.Flags & EntityFlags.Fleeing) != 0;
            var pace = HerdRun.Run(e.Velocity, e.Heading, herd);
            m.LastTaskMs = Peds.Steer(m.Ped, e.Position, pace, e.Heading,
                (e.Flags & EntityFlags.Animal) != 0, m.LastTaskMs, ref m.Standing, now);
        }

        // Busy towns stream dozens of models in at once, often slower than a
        // few frames: keep asking on later ticks and only give up after 15 s.
        bool ModelReady(uint model, long now)
        {
            if (_missingModels.Contains(model) || !_retry.CanTry(model, now)) return false;
            if (STREAMING.HAS_MODEL_LOADED(model)) { _loadingSince.Remove(model); return true; }
            if (!_loadingSince.ContainsKey(model) && !SpawnBudget.MayLoad(_loadingSince.Count)) return false;
            if (!new Model(model).IsInCdImage) { _missingModels.Add(model); CoopScript.Log($"model {model:X8} isn't in the game files"); return false; }
            STREAMING.REQUEST_MODEL(model, false);
            if (!_loadingSince.TryGetValue(model, out long since)) _loadingSince[model] = now;
            else if (now - since > 15000)
            {
                _loadingSince.Remove(model);
                if (_retry.Failed(model, now, 60000)) CoopScript.Log($"model {model:X8} didn't load in 15 s: copies with it are invisible for now, tried again in a minute");
            }
            return false;
        }

        void UpdateVehicle(VehicleState v, bool copyDrives, long now)
        {
            if (!_vehicles.TryGetValue(v.Id, out var mv) || mv.Model != v.Model || !Peds.Exists(mv.Veh))
            {
                if (mv != null) RemoveVehicle(v.Id);
                if (!STREAMING.IS_MODEL_A_VEHICLE(v.Model)) { _missingModels.Add(v.Model); return; }
                if (!Peds.Gate.Open || !ModelReady(v.Model, now)) return;
                var at = CoopScript.ToGame(v.Position);
                if ((v.Flags & VehicleFlags.Boat) == 0) at = OnGround(at);   // our ground, not the owner's height (a wagon appeared 42 m up, 30 Oct)
                int veh = VEHICLE.CREATE_VEHICLE(v.Model, at, v.Rotation.Z, false, false, false, false);
                STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(v.Model);
                if (veh == 0)
                {
                    if (_retry.Failed(v.Model, now, 5000)) CoopScript.Log($"cannot spawn vehicle model {v.Model:X8} right now: trying again in 5 s");
                    return;
                }
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(veh, true, true);
                ENTITY.SET_ENTITY_INVINCIBLE(veh, true);   // the owner's game decides what breaks
                ENTITY.SET_ENTITY_LOAD_COLLISION_FLAG(veh, true);
                if ((v.Flags & VehicleFlags.Draft) != 0)
                {
                    VEHICLE._SET_DRAFT_VEHICLE_ANIMALS_CAN_DETACH(veh, false);
                    VEHICLE._SET_DRAFT_VEHICLE_YOKE_CAN_BREAK(veh, false);
                }
                mv = new MirrorVehicle { Veh = veh, Model = v.Model };
                _vehicles[v.Id] = mv;
            }
            if (Cutscenes.Scripted.Contains(mv.Veh)) return;   // in the host's cutscene here
            if ((v.Flags & VehicleFlags.Destroyed) == 0) mv.Wrecked = false;
            else if (CoachShare.Wreck(true, mv.Wrecked))
            {
                if (CoachHeld()) return;
                mv.Wrecked = true;
                ENTITY.SET_ENTITY_INVINCIBLE(mv.Veh, false);
                VEHICLE.SET_VEHICLE_BODY_HEALTH(mv.Veh, 0f);
                CoopScript.Log($"wagon {v.Id}: wrecked on the owner; this copy is too");
                return;
            }
            else if (mv.Wrecked) return;
            if (mv.BodyPct != v.HealthPct && !CoachHeld())
            {
                mv.BodyPct = v.HealthPct;
                try { VEHICLE.SET_VEHICLE_BODY_HEALTH(mv.Veh, CoachShare.Body(v.HealthPct, 1000f)); }
                catch (Exception) { }
            }
            if (!CoachHeld()) BreakHeardWheel(mv.Veh, v.Flags);
            Blips.Sync(ref mv.Blip, mv.Veh, (v.Flags & VehicleFlags.Blipped) != 0, "BLIP_STYLE_OBJECTIVE");

        // A wheel the owner already lost, on the copy nearest that wagon. Once.
        void BreakHeardWheel(int veh, VehicleFlags flags)
        {
            if (veh == 0 || WheelHeard.Count == 0) return;
            var pos = Peds.Position(veh);
            for (int i = 0; i < WheelHeard.Count; i++)
            {
                var w = WheelHeard.List[i];
                if (w.Used) continue;
                float dx = pos.X - w.X, dy = pos.Y - w.Y;
                if (dx * dx + dy * dy > 64f) continue;
                try
                {
                    if (!VEHICLE._IS_VEHICLE_WHEEL_DESTROYED(veh, w.Wheel))
                    {
                        if ((flags & VehicleFlags.Draft) != 0)
                            VEHICLE._BREAK_OFF_DRAFT_WHEEL(veh, w.Wheel, 1f);
                        else
                            VEHICLE._BREAK_OFF_VEHICLE_WHEEL(veh, w.Wheel);
                    }
                }
                catch (Exception) { }
                WheelHeard.MarkUsed(i);
            }
        }

            // A free-roam wagon we drive is ours until we step off. A mission coach the host
            // drives is not: the copy keeps following, and we ride rather than take the reins.
            int driverNow = VEHICLE.GET_PED_IN_VEHICLE_SEAT(mv.Veh, -1);
            bool meDriving = driverNow == PLAYER.PLAYER_PED_ID();
            bool draft = (v.Flags & VehicleFlags.Draft) != 0;
            bool hostDrives = CoachShare.HostDrives(MissionProbe.StoryMission, _hostCoach, v.Id, draft);
            if (meDriving && hostDrives)
            {
                if (CoachHeld()) return;
                if (now - _coachAsideMs >= 2000)
                {
                    _coachAsideMs = now;
                    if (!_coachAsideSaid)
                    {
                        _coachAsideSaid = true;
                        CoopScript.Log("coach: the host drives; the guest rides");
                    }
                    RideAlong(mv.Veh);
                }
            }
            else
            {
                if (!meDriving) _coachAsideSaid = false;
                if (meDriving) return;
            }

            var target = CoopScript.ToGame(v.Position);
            var current = Peds.Position(mv.Veh);
            // A boat sits on OUR water: the two games can disagree about the water level (a host's rowboat on the river
            // by Saint Denis at 49.8 while our water there was at 40.5, 30 Oct: it floated 9 m up). Small differences
            // (waves) stay the owner's.
            if ((v.Flags & VehicleFlags.Boat) != 0 && WaterAt(target, out float water) && Math.Abs(target.Z - water) > BoatOffWater)
            {
                if (now - mv.LastSnapLogMs > 30000) { mv.LastSnapLogMs = now; CoopScript.Log($"boat {v.Id} model {v.Model:X8}: the owner's height {target.Z:0.0}, our water {water:0.0}: on our water"); }
                target = new Vector3(target.X, target.Y, water);
            }
            // Wheels follow our own ground: heights differ a little between the
            // two games. Boats keep the owner's height (water is level).
            bool onGround = (v.Flags & VehicleFlags.Boat) == 0;
            float gap = onGround ? current.DistanceTo2D(target) : current.DistanceTo(target);
            // Too far off, flipped, or thrown into the air: put it back on its
            // wheels at the right spot, facing the right way.
            // (Not right after a snap: the ground there may still be streaming
            // in, and "56 m above ground" then just means "no ground yet".)
            bool upset = onGround && now - mv.LastSnapMs > 2000
                && (ENTITY.IS_ENTITY_UPSIDEDOWN(mv.Veh) || ENTITY.GET_ENTITY_HEIGHT_ABOVE_GROUND(mv.Veh) > 3f);
            // Glide pulls hard, so a copy more than 5 m off for a second is stuck on something: snap it (in view too:
            // a wagon fell 51 m behind on screen at 6 m/s before the old 60 m rule snapped it, 30 Oct).
            if (gap <= VehicleBlockedGap) mv.FarSinceMs = -1;
            else if (mv.FarSinceMs < 0) mv.FarSinceMs = now;
            // At most one snap a second: a copy where our ground hasn't loaded fell and snapped every frame (122 in 10 s, 30 Oct).
            bool snap = now - mv.LastSnapMs > 1000 && (gap > VehicleSnapDistance || (mv.FarSinceMs >= 0 && now - mv.FarSinceMs > 1000));
            if (snap || upset)
            {
                if (onGround) target = OnGround(target);
                ENTITY.SET_ENTITY_COORDS_NO_OFFSET(mv.Veh, target, false, false, false);
                if (onGround) ENTITY.SET_ENTITY_ROTATION(mv.Veh, 0f, 0f, v.Rotation.Z, 2, true);
                else ENTITY.SET_ENTITY_ROTATION(mv.Veh, v.Rotation.X, v.Rotation.Y, v.Rotation.Z, 2, true);
                ENTITY.SET_ENTITY_VELOCITY(mv.Veh, CoopScript.ToGame(v.Velocity));
                mv.LastDriveMs = 0;
                mv.LastSnapMs = now;
                mv.FarSinceMs = -1;
                _snaps++;
                if (now - mv.LastSnapLogMs > 5000)
                {
                    mv.LastSnapLogMs = now;
                    CoopScript.Log($"snapped vehicle {v.Id} model {v.Model:X8}: gap {gap:0.0} m, upside down {ENTITY.IS_ENTITY_UPSIDEDOWN(mv.Veh)}, " +
                                   $"above ground {ENTITY.GET_ENTITY_HEIGHT_ABOVE_GROUND(mv.Veh):0.0} m, owner speed {v.Velocity.Length:0.0}");
                }
                return;
            }
            _gapSum += gap; _gapCount++; if (gap > _gapMax) _gapMax = gap;

            if (VehicleMode == "glide") { Glide(mv, v, target, current, onGround, copyDrives, now); return; }

            // Someone has to hold the reins so the horses pull (or the engine of
            // a boat runs): the copy of the owner's driver, else a hidden stand-in.
            int driver = DriverFor(mv, copyDrives, now);
            if (driver == 0) return;

            // Drive like the game does: towards where the real one is heading at
            // its speed, a little faster when behind, slower when ahead.
            if (now - mv.LastDriveMs >= Peds.RetaskEveryMs * 2)
            {
                mv.LastDriveMs = now;
                var vel = CoopScript.ToGame(v.Velocity);
                float speed = new Vector3(vel.X, vel.Y, 0f).Length();
                if (speed < 0.5f && gap < 2f)
                {
                    TASK.TASK_VEHICLE_DRIVE_TO_COORD(driver, mv.Veh, current, 0f, 0UL, v.Model, DriveMode, 3f, 0f);
                }
                else
                {
                    var toTarget = target - current;
                    float ahead = speed > 0.1f ? Vector3.Dot(toTarget, vel / speed) : 0f;   // + = we're behind
                    float command = Math.Max(1f, speed + Math.Max(-2f, Math.Min(3f, ahead * 0.5f)));
                    TASK.TASK_VEHICLE_DRIVE_TO_COORD(driver, mv.Veh, target + vel * 1.5f, command, 0UL, v.Model, DriveMode, 1f, 0f);
                }
            }

            // Drifted: steer the velocity back towards the line. Built from the
            // owner's velocity (never from our current one, which would pile up
            // frame after frame) and capped, so it can't run away.
            if (gap > 4f)
            {
                var cur = ENTITY.GET_ENTITY_VELOCITY(mv.Veh, 0);
                var owner = CoopScript.ToGame(v.Velocity);
                var pull = (target - current) * 0.5f;
                var want = new Vector3(owner.X + pull.X, owner.Y + pull.Y, 0f);
                float max = new Vector3(owner.X, owner.Y, 0f).Length() + 4f;
                if (want.Length() > max) want = want.Normalized * max;
                ENTITY.SET_ENTITY_VELOCITY(mv.Veh, new Vector3(want.X, want.Y, onGround ? cur.Z : owner.Z + pull.Z));
            }
        }

        const float BoatOffWater = 1.5f;

        // The water surface below a point, probed from 50 m above it (GET_WATER_HEIGHT found none there on the river).
        internal static unsafe bool WaterAt(Vector3 at, out float height)
        {
            float h = 0f;
            bool ok = WATER.TEST_VERTICAL_PROBE_AGAINST_ALL_WATER(at.X, at.Y, at.Z + 50f, 0, &h) != 0;
            height = h;
            return ok;
        }

        void Glide(MirrorVehicle mv, VehicleState v, Vector3 target, Vector3 current, bool onGround, bool copyDrives, long now)
        {
            if (CoachHeld()) return;
            bool draft = (v.Flags & VehicleFlags.Draft) != 0;
            int driver = draft && now - mv.LastSpeedMs >= VehicleSteer.DriveEveryMs ? DriverFor(mv, copyDrives, now) : 0;
            VehicleSteer.Glide(mv.Veh, v.Model, target, current, CoopScript.ToGame(v.Velocity), v.Rotation.Z, onGround, draft, driver, ref mv.LastSpeedMs, now);
        }

        void LogStats(long now)
        {
            if (now - _lastStatsMs < 10000) return;
            _lastStatsMs = now;
            if (_gapCount > 0 || _snaps > 0)
                CoopScript.Log($"vehicles ({VehicleMode}): {_vehicles.Count} copies, gap avg {_gapSum / Math.Max(1, _gapCount):0.0} m, max {_gapMax:0.0} m, snaps {_snaps}");
            if (_spawns.Deferred > 0)
                CoopScript.Log($"copies: {_mirrors.Count} shown; {_spawns.Deferred} new ones put off this 10 s (up to {_spawns.MostInOneFrame} waiting in one frame; {SpawnBudget.PerFrame} a frame, {_loadingSince.Count} models loading)");
            _spawns.Report();
            _gapSum = 0; _gapCount = 0; _gapMax = 0; _snaps = 0;
            if (_deaths > 0)
                CoopScript.Log($"copy deaths: {_deaths} copies died here after the owner's NPC, {_deathMsSum / _deaths} ms avg, max {_deathMsMax} ms after health 0");
            _deaths = 0; _deathMsSum = 0; _deathMsMax = 0;
        }
        int _deaths; long _deathMsSum, _deathMsMax;

        static bool CoachHeld() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;

        // A passenger seat, or off the coach if every seat is taken. Not the reins.
        static void RideAlong(int veh)
        {
            int me = PLAYER.PLAYER_PED_ID();
            for (int seat = 0; seat < 4; seat++)
            {
                if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(veh, seat) == 0)
                {
                    PED.SET_PED_INTO_VEHICLE(me, veh, seat);
                    return;
                }
            }
            TASK.TASK_LEAVE_VEHICLE(me, veh, 0, 0);
        }

        // Our mission script's coach, beside the host's copy of the same one.
        bool SecondMissionCoach(int h)
        {
            if (!MissionProbe.StoryMission || !VEHICLE.IS_DRAFT_VEHICLE(h)) return false;
            if (Peds.VehicleOf(PLAYER.PLAYER_PED_ID()) == h) return false;
            uint model = ENTITY.GET_ENTITY_MODEL(h);
            var at = Peds.Position(h);
            bool near = false;
            foreach (var mv in _vehicles.Values)
            {
                if (mv.Model != model || !Peds.Exists(mv.Veh)) continue;
                if (Peds.Position(mv.Veh).DistanceTo(at) <= 40f) { near = true; break; }
            }
            return CoachShare.SecondCoach(true, true, near, false);
        }

        // Driving style for the copies' drivers (GTA-family "normal").
        public static int DriveMode = 786603;

        int DriverFor(MirrorVehicle mv, bool copyDrives, long now)
        {
            int seated = VEHICLE.GET_PED_IN_VEHICLE_SEAT(mv.Veh, -1);
            if (copyDrives)
            {
                // The copied driver sits down in the people pass; make room for it.
                if (mv.StandIn != 0) { Peds.Delete(mv.StandIn); mv.StandIn = 0; }
                return seated != mv.StandIn ? seated : 0;
            }
            if (Peds.Exists(mv.StandIn)) return mv.StandIn;
            if (seated != 0) { mv.DriverlessSinceMs = -1; return seated; }   // e.g. a player's puppet
            // Give a player's puppet a second to take the reins before a stand-in does.
            if (mv.DriverlessSinceMs < 0) mv.DriverlessSinceMs = now;
            if (now - mv.DriverlessSinceMs < 1000) return 0;
            int ped = Peds.Spawn(ENTITY.GET_ENTITY_MODEL(PLAYER.PLAYER_PED_ID()), Peds.Position(mv.Veh), 0f);
            if (ped == 0) return 0;
            ENTITY.SET_ENTITY_VISIBLE(ped, false);
            ENTITY.SET_ENTITY_INVINCIBLE(ped, true);
            PED.SET_PED_CAN_BE_TARGETTED(ped, false);
            PED.SET_PED_INTO_VEHICLE(ped, mv.Veh, -1);
            mv.StandIn = ped;
            return ped;
        }

        // Plays a scenario (sitting, leaning, a piano) where the owner's ped plays it. Played in place, one on a seat
        // or a prop sat in mid-air wherever that prop isn't here at that height (another camp, a prop not streamed,
        // the riverboat's piano with the boat elsewhere: 30 Oct, seated NPCs and a partner at a piano floating). Up
        // off the ground: our own seat or prop of any kind right there if there is one, else standing on the ground.
        internal static void PlayScenario(int ped, uint scenario, Vector3 at, float heading)
        {
            // The same scenario the owner is in, at the same spot. Every mission uses this
            // path: fishing, a chair, a piano, a camp chore. The hash is the owner's.
            if (scenario != 0)
            {
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, at, heading, false, false, false);
                TASK.TASK_START_SCENARIO_AT_POSITION(ped, scenario, at, heading, -1, false, true, null, 0f, false);
                return;
            }
            if (TASK.DOES_SCENARIO_EXIST_IN_AREA(at, 1.5f, true, 0, false))
            {
                TASK.TASK_USE_NEAREST_SCENARIO_TO_COORD_WARP(ped, at, 1.5f, -1, true, false, false, false);
                return;
            }
            ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, at, heading, false, false, false);
            TASK.TASK_STAND_STILL(ped, -1);
        }

        // The owner's script performance. A named move network is started as that network,
        // then moved into the same state. A frozen ped, or a clip the game will not name,
        // is held on the owner's mark so a walk task cannot replace it.
        static void ShowScripted(Mirror m, EntityState e, Vector3 at, bool changed)
        {
            string name = e.Scenario != 0 ? MoveNets.Name(e.Scenario) : null;
            if (name != null)
            {
                bool live = false;
                try { live = TASK.IS_TASK_MOVE_NETWORK_ACTIVE(m.Ped); } catch { }
                if (changed || !live)
                {
                    STREAMING.REQUEST_MOVE_NETWORK_DEF(name);
                    if (STREAMING.HAS_MOVE_NETWORK_DEF_LOADED(name))
                        TASK.TASK_MOVE_NETWORK_BY_NAME(m.Ped, name, 1f, false, "", 0);
                }
                if (e.Lassoer != 0 && e.Lassoer != m.NetState)
                {
                    string state = MoveNets.StateName(e.Lassoer);
                    try
                    {
                        if (state != null && TASK.IS_TASK_MOVE_NETWORK_READY_FOR_TRANSITION(m.Ped))
                        {
                            TASK.REQUEST_TASK_MOVE_NETWORK_STATE_TRANSITION(m.Ped, state);
                            m.NetState = e.Lassoer;
                        }
                    }
                    catch { }
                }
                if (Peds.Position(m.Ped).DistanceTo(at) > 1.5f)
                    ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                return;
            }
            try
            {
                if (!m.Frozen) { ENTITY.FREEZE_ENTITY_POSITION(m.Ped, true); m.Frozen = true; }
            }
            catch { }
            if (Peds.Position(m.Ped).DistanceTo(at) > 0.35f)
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
        }

        // The ground under a point (searching from a little above it), else the point.
        static unsafe Vector3 OnGround(Vector3 p)
        {
            float z = 0f;
            return MISC.GET_GROUND_Z_FOR_3D_COORD(p.X, p.Y, p.Z + 5f, &z, false) ? new Vector3(p.X, p.Y, z) : p;
        }

        void UpdateTrain(TrainState t, long now)
        {
            if (!_trains.TryGetValue(t.Id, out var mt) || mt.Config != t.Config || !Peds.Exists(mt.Train))
            {
                if (mt != null) RemoveTrain(t.Id);
                if (_missingModels.Contains(t.Config)) return;
                int train = TrainConfigs.Create(t.Config, CoopScript.ToGame(t.Position), t.Direction, false);
                if (train == 0)
                {
                    _missingModels.Add(t.Config);
                    CoopScript.Log($"cannot create train config {t.Config:X8}");
                    return;
                }
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(train, true, true);
                ENTITY.SET_ENTITY_INVINCIBLE(train, true);
                VEHICLE._SET_TRAIN_STOPS_FOR_STATIONS(train, false);   // it stops when the owner's stops
                mt = new MirrorTrain { Train = train, Config = t.Config };
                int cars = VEHICLE._GET_TRAIN_CARRIAGE_TRAILER_NUMBER(train);
                for (int i = 0; i < cars; i++) { int c = VEHICLE.GET_TRAIN_CARRIAGE(train, i); if (c != 0 && c != train) mt.Cars.Add(c); }
                _trains[t.Id] = mt;
                CoopScript.Log($"train {t.Id}: created config {t.Config:X8} with {t.Cars} cars");
            }
            // We drive this copy ourselves: the owner's train follows ours (TrainDrive).
            if (Sync.Trains && VEHICLE.GET_PED_IN_VEHICLE_SEAT(mt.Train, -1) == PLAYER.PLAYER_PED_ID()) return;

            var target = CoopScript.ToGame(t.Position);
            var current = Peds.Position(mt.Train);
            if (current.DistanceTo(target) > TrainFixDistance && now - mt.LastFixMs > 2000)
            {
                VEHICLE.SET_MISSION_TRAIN_COORDS(mt.Train, target);   // back onto the right spot of the track
                mt.LastFixMs = now;
                CoopScript.Log($"train {t.Id}: moved {current.DistanceTo(target):0} m to catch up");
            }
            // Same speed as the owner's, a little more or less to close a gap
            // along the track.
            TrainDrive.Follow(mt.Train, target, t.Speed);
        }

        unsafe void RemoveTrain(ushort id)
        {
            if (_trains.TryGetValue(id, out var mt) && Peds.Exists(mt.Train))
            {
                int h = mt.Train;
                if (Sync.Trains) TrainDrive.EmptySeats(h);   // stand-ins and copies sit in it now
                DeleteTrain(ref h);
                if (Peds.Exists(mt.Train)) { _oldTrains.Add(mt.Train); CoopScript.Log($"train {id}: the old copy is still there: removing it again"); }
            }
            // Its carriages too: an engine the game removed (out of range, say) left them standing on the track, and a
            // new copy came on top (the author in a tester's game 30 Oct, still several trains after the copies were rebuilt).
            if (mt != null)
            {
                int left = 0;
                foreach (int c in mt.Cars)
                    if (Peds.Exists(c)) { left++; Peds.Delete(c); }
                if (left > 0) CoopScript.Log($"train {id}: {left} carriages of the old copy removed");
            }
            _trains.Remove(id);
        }

        static unsafe void DeleteTrain(ref int h)
        {
            int t = h;
            VEHICLE.DELETE_MISSION_TRAIN(&t);
            h = t;
        }

        void RemoveVehicle(ushort id)
        {
            if (_vehicles.TryGetValue(id, out var mv)) { Blips.Remove(ref mv.Blip); Peds.Delete(mv.StandIn); Peds.Delete(mv.Veh); }
            _vehicles.Remove(id);
        }

        // For the state we broadcast (which copy we sit in) and for seating
        // other players' puppets in the copies.
        public int HandleOf(ushort id) => _mirrors.TryGetValue(id, out var m) && Peds.Exists(m.Ped) && !ENTITY.IS_ENTITY_DEAD(m.Ped) ? m.Ped : 0;

        public ushort IdOfPed(int handle)
        {
            if (handle == 0) return 0;
            foreach (var kv in _mirrors)
                if (kv.Value.Ped == handle) return kv.Key;
            return 0;
        }

        public ushort NetId(int handle)
        {
            if (handle == 0) return 0;
            foreach (var kv in _mirrors)
                if (kv.Value.Ped == handle) return kv.Key;
            return 0;
        }

        // The same body, still there when the hit killed it, so the blood and the head wound land on it.
        public int BodyOf(ushort id) => _mirrors.TryGetValue(id, out var m) && Peds.Exists(m.Ped) ? m.Ped : 0;

        public IEnumerable<(uint model, Vector3 pos)> CopyModels() => _mirrors.Values.Where(m => Peds.Exists(m.Ped)).Select(m => (m.Model, Peds.Position(m.Ped)));
        public IEnumerable<int> CopyHandles() => _mirrors.Values.Select(m => m.Ped).Where(Peds.Exists);

        public int VehicleHandle(ushort id) => id != 0 && _vehicles.TryGetValue(id, out var mv) && Peds.Exists(mv.Veh) ? mv.Veh
            : Sync.Trains && id != 0 && _trains.TryGetValue(id, out var mt) && Peds.Exists(mt.Train) ? mt.Train : 0;   // a train: its engine

        // The seat they sent. A train passenger is parented to that carriage only after the carriage exists.
        int SeatVehicle(ushort id, int seat)
        {
            if (id == 0) return 0;
            if (_vehicles.TryGetValue(id, out var mv) && Peds.Exists(mv.Veh)) return mv.Veh;
            if (!Sync.Trains || !_trains.TryGetValue(id, out var mt) || !Peds.Exists(mt.Train)) return 0;
            if (seat <= 0) return mt.Train;
            int i = seat - 1;
            return i >= 0 && i < mt.Cars.Count && mt.Cars[i] != 0 ? mt.Cars[i] : 0;
        }

        public ushort IdOfVehicle(int handle)
        {
            foreach (var kv in _vehicles) if (kv.Value.Veh == handle) return kv.Key;
            if (Sync.Trains) foreach (var kv in _trains) if (kv.Value.Train == handle) return kv.Key;
            return 0;
        }

        static int RoperFor(IDictionary<byte, Puppet> puppets, int owner, Vector3 at)
        {
            int best = 0;
            float bestD = 14f;
            if (puppets != null)
                foreach (var p in puppets.Values)
                {
                    if (!p.Lassoing || !p.Exists) continue;
                    float d = p.Position.DistanceTo(at);
                    if (d >= bestD) continue;
                    bestD = d;
                    best = p.Handle;
                }
            return best != 0 ? best : owner;
        }

        static bool DraggedBy(IDictionary<byte, Puppet> puppets, int ped)
        {
            if (puppets == null || ped == 0) return false;
            foreach (var p in puppets.Values)
                if (p.DragVictim == ped) return true;
            return false;
        }

        // Does what the NPC is busy with in the owner's game (sitting, leaning,
        // hands up, cowering, lying limp, brawling, on a rope). True while it is: no steering then.
        bool ActOut(Mirror m, EntityState e, IDictionary<byte, Puppet> puppets, long now)
        {
            var action = e.Action;
            if (action == EntityAction.Fighting && !Sync.Brawling) action = EntityAction.None;
            if (action == EntityAction.Lassoed && !Sync.Lasso) action = EntityAction.None;
            // Some scenarios walk about (carrying, patrolling): just follow those.
            if (action == EntityAction.Scenario && e.Velocity.Length > 0.6f) action = EntityAction.None;
            uint scenario = (action == EntityAction.Scenario || action == EntityAction.Scripted) ? e.Scenario : 0;
            bool changed = action != m.Action || scenario != m.Scenario;
            if (changed)
            {
                // Clearing the local player's own rope restarts it as a glitch. Leave that one.
                bool ours = PED._GET_LASSOER_OF_PED(m.Ped) == PLAYER.PLAYER_PED_ID();
                if (m.Action != EntityAction.None && !ours) TASK.CLEAR_PED_TASKS(m.Ped, false, false);   // stand up, hands down
                if (m.Action == EntityAction.Lassoed && m.LassoHolder != 0 && Peds.Exists(m.LassoHolder)
                    && m.LassoHolder != PLAYER.PLAYER_PED_ID())
                    TASK.CLEAR_PED_TASKS(m.LassoHolder, false, false);
                if (m.Frozen)
                {
                    try { ENTITY.FREEZE_ENTITY_POSITION(m.Ped, false); } catch { }
                    m.Frozen = false;
                }
                if (m.Action == EntityAction.Crouching && action != EntityAction.Crouching)
                    PED._SET_PED_CROUCH_MOVEMENT(m.Ped, false, 0, false);
                if (m.Action == EntityAction.InCover && action != EntityAction.InCover)
                    AICOVERPOINT.TASK_EXIT_COVER(m.Ped);
                m.LassoHolder = 0;
                m.NetState = 0;
                m.Action = action;
                m.Scenario = scenario;
                m.LastTaskMs = 0;
            }
            if (action == EntityAction.None) return false;

            var at = CoopScript.ToGame(e.Position);
            switch (action)
            {
                case EntityAction.Scenario:
                    bool drifted = !changed && now - m.LastTaskMs >= 4000 && Peds.Position(m.Ped).DistanceTo(at) >= 2.5f;
                    if (!changed && !drifted) break;
                    if (drifted) TASK.CLEAR_PED_TASKS(m.Ped, false, false);
                    PlayScenario(m.Ped, scenario, at, e.Heading);
                    m.LastTaskMs = now;
                    break;
                case EntityAction.Scripted:
                    ShowScripted(m, e, at, changed);
                    break;
                case EntityAction.Climbing:
                    if (changed)
                    {
                        if (e.Lassoer == 1) TASK.TASK_CLIMB_LADDER(m.Ped, 1f, 0UL, 0UL);
                        else TASK.TASK_CLIMB(m.Ped, true);
                    }
                    if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    break;
                case EntityAction.Swimming:
                    PED.SET_PED_CONFIG_FLAG(m.Ped, 265, false);
                    PED.SET_PED_CONFIG_FLAG(m.Ped, 266, false);
                    if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    else
                        ENTITY.SET_ENTITY_VELOCITY(m.Ped, CoopScript.ToGame(e.Velocity));
                    break;
                case EntityAction.InCover:
                    if (changed || Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        TASK.TASK_PUT_PED_DIRECTLY_INTO_COVER(m.Ped, at, -1, false, 0.5f, 1UL, e.Lassoer == 1 ? 1UL : 0UL, 0, false, false, 0UL);
                    break;
                case EntityAction.Reloading:
                    if (changed)
                    {
                        Peds.StartReload(m.Ped, e.Weapon);
                        m.LastTaskMs = now;
                    }
                    else if (m.LastTaskMs != 0 && now - m.LastTaskMs > 350 && now - m.LastTaskMs < 900
                        && !PED.IS_PED_RELOADING(m.Ped))
                    {
                        Peds.StartReload(m.Ped, e.Weapon);
                        m.LastTaskMs = now - 10000;
                    }
                    if (e.Velocity.Length > 0.4f && Peds.Position(m.Ped).DistanceTo(at) < 4f)
                        ENTITY.SET_ENTITY_VELOCITY(m.Ped, CoopScript.ToGame(e.Velocity));
                    break;
                case EntityAction.Crouching:
                    PED._SET_PED_CROUCH_MOVEMENT(m.Ped, true, 0, false);
                    if (e.Velocity.Length > 0.4f) return false;
                    if (changed) TASK.TASK_STAND_STILL(m.Ped, -1);
                    break;
                case EntityAction.Jumping:
                    if (changed) TASK.TASK_JUMP(m.Ped, true);
                    if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    break;
                case EntityAction.HandsUp:
                    if (changed) TASK.TASK_HANDS_UP(m.Ped, -1, 0, -1, false);
                    break;
                case EntityAction.Cower:
                    if (changed) TASK.TASK_COWER(m.Ped, -1, 0, null);
                    break;
                case EntityAction.KnockedOut:
                    if (changed || (now - m.LastTaskMs > 1500 && !PED.IS_PED_INCAPACITATED(m.Ped) && !PED.IS_PED_RAGDOLL(m.Ped)))
                    {
                        m.LastTaskMs = now;
                        TASK.TASK_KNOCKED_OUT(m.Ped, 0f, false);
                    }
                    if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    break;
                case EntityAction.Struck:
                    if (PED.GET_PED_IS_BEING_GRAPPLED(m.Ped)) break;
                    if (changed || now - m.LastTaskMs > 400)
                    {
                        m.LastTaskMs = now;
                        if (changed && (e.Flags & EntityFlags.Protected) == 0) Blood.Spray(m.Ped, false);
                        AUDIO.PLAY_PAIN(m.Ped, 8, 1f, false, false);
                        PED.SET_PED_TO_RAGDOLL(m.Ped, 450, 450, 0, false, false, null);
                    }
                    break;
                case EntityAction.Hogtied:
                    if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                        || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                        break;
                    if (PED._GET_LASSOER_OF_PED(m.Ped) == PLAYER.PLAYER_PED_ID()) break;
                    if (!PED.IS_PED_HOGTIED(m.Ped) && now - m.LastTaskMs > 2000)
                    {
                        m.LastTaskMs = now;
                        TASK.TASK_KNOCKED_OUT_AND_HOGTIED(m.Ped, 0f, 1);
                    }
                    // The drag used to stop here once the game said the rope was on.
                    // That left the body where it was caught, then the hogtie stood it up.
                    if (RopeFollow.Move(Peds.Position(m.Ped).DistanceTo(at), e.Velocity.Length, true))
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    break;
                case EntityAction.Lassoed:
                    if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                        || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                        break;
                    if (PED._GET_LASSOER_OF_PED(m.Ped) == PLAYER.PLAYER_PED_ID()) break;
                    bool ropeOn = PED.IS_PED_LASSOED(m.Ped) || PED.IS_PED_HOGTIED(m.Ped);
                    int roper = 0;
                    if (puppets != null && puppets.TryGetValue(_ownerId, out var ropePuppet) && ropePuppet.Exists)
                        roper = ropePuppet.Handle;
                    roper = RoperFor(puppets, roper, at);
                    if (roper != 0 && !ropeOn && now - m.LastTaskMs >= 1600)
                    {
                        m.LastTaskMs = now;
                        if (roper != PLAYER.PLAYER_PED_ID())
                        {
                            var body = Peds.Position(m.Ped);
                            if (Peds.Position(roper).DistanceTo(body) > 2.4f)
                                ENTITY.SET_ENTITY_COORDS(roper, new Vector3(body.X + 1.2f, body.Y, body.Z), false, false, false, false);
                            Peds.DrawLasso(roper, LassoThrow.Lasso);
                        }
                        PED.SET_PED_CAN_RAGDOLL(m.Ped, true);
                        PED._SET_PED_CAN_BE_LASSOED(m.Ped, true);
                        PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(m.Ped, false);
                        TASK.TASK_LASSO_PED(roper, m.Ped);
                    }
                    else if (roper != 0 && ropeOn && roper != PLAYER.PLAYER_PED_ID() && m.LassoHolder != roper)
                    {
                        m.LassoHolder = roper;
                        Peds.DrawLasso(roper, LassoThrow.Lasso);
                    }
                    if (!ropeOn && !PED.IS_PED_RAGDOLL(m.Ped) && now - m.LastTaskMs > 1600)
                    {
                        m.LastTaskMs = now;
                        PED.SET_PED_CAN_RAGDOLL(m.Ped, true);
                        PED.SET_PED_TO_RAGDOLL(m.Ped, 1200, 1200, 0, false, false, null);
                    }
                    if (RopeFollow.Move(Peds.Position(m.Ped).DistanceTo(at), e.Velocity.Length, ropeOn))
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    break;
                case EntityAction.Grappled:
                    if (now - m.LastTaskMs < 500) break;
                    m.LastTaskMs = now;
                    int grappler = 0;
                    float nearest = 4f;
                    if (puppets != null)
                        foreach (var p in puppets.Values)
                            if (p.Tackling && p.Exists)
                            {
                                float d = p.Position.DistanceTo(at);
                                if (d < nearest) { nearest = d; grappler = p.Handle; }
                            }
                    if (grappler == 0 && puppets != null && puppets.TryGetValue(_ownerId, out var ownerPuppet) && ownerPuppet.Exists)
                        grappler = ownerPuppet.Handle;
                    if (Peds.Exists(grappler))
                    {
                        if (Peds.Position(grappler).DistanceTo(at) > 2.5f)
                            ENTITY.SET_ENTITY_COORDS(grappler, at.X, at.Y, at.Z, false, false, false, false);
                        TASK.TASK_PUT_PED_DIRECTLY_INTO_GRAPPLE(grappler, m.Ped, MISC.GET_HASH_KEY("AR_GRAPPLE_FRONT_FROM_FRONT"), 0.2f, 0f, false, 0);
                    }
                    else
                    {
                        if (Peds.Position(m.Ped).DistanceTo(at) > 1.5f)
                            ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                        PED.SET_PED_TO_RAGDOLL(m.Ped, 2200, 2200, 0, false, false, null);
                    }
                    break;
                case EntityAction.Fighting:
                    {
                        // Brawling with a player in the owner's game: brawl with the same player here. Its
                        // fists can't actually hurt anyone (Melee.cs zeroes what reaches us; puppets' traps
                        // skip copies): the damage comes from the owner's game, like with bullets.
                        int enemy = FightTarget(e, puppets);
                        if (enemy == 0) return false;   // nobody here to fight: follow instead
                        if (Peds.Position(m.Ped).DistanceTo(Peds.Position(enemy)) > 25f) return false;   // too far: follow first
                        if (now - m.LastTaskMs < 800) break;
                        m.LastTaskMs = now;
                        m.Standing = false;
                        TASK.TASK_COMBAT_PED(m.Ped, enemy, 0, 16);
                        break;
                    }
                default:   // knocked over or hogtied: limp, where the owner's lies
                    if (now - m.LastTaskMs < 800) break;
                    m.LastTaskMs = now;
                    if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    PED.SET_PED_TO_RAGDOLL(m.Ped, 1500, 1500, 0, false, false, null);
                    break;
            }
            return true;
        }

        // Greetings and taunts we give a copy (v15, [Gameplay] Talk): the game answers them here
        // (a copy is a real ped, just an obedient one), and the owner is told so the real NPC
        // answers there too. A copy facing us is the visible answer while the owner's word travels.
        long _talkScanMs;
        void TalkScan(long now)
        {
            if (!Sync.Talk || Bubbles || now - _talkScanMs < 250) return;
            _talkScanMs = now;
            int me = PLAYER.PLAYER_ID();
            var mePos = Game.Player.Character.Position;
            foreach (var kv in _mirrors)
            {
                var m = kv.Value;
                if (!Peds.Exists(m.Ped) || ENTITY.IS_ENTITY_DEAD(m.Ped) || !PED.IS_PED_HUMAN(m.Ped)) continue;
                if (Peds.Position(m.Ped).DistanceTo(mePos) > 5f) continue;
                ActionKind kind;
                if (PED.GET_IS_PED_RESPONDING_TO_NEGATIVE_INTERACTION(m.Ped, me)) kind = ActionKind.Antagonize;
                else if (PED.GET_IS_PED_RESPONDING_TO_POSITIVE_INTERACTION(m.Ped, me))
                    kind = PED._IS_PED_COWERING(m.Ped) || PED.IS_PED_FLEEING(m.Ped) ? ActionKind.Defuse : ActionKind.Greet;
                else continue;
                if (now - m.TalkSentMs < 4000) continue;
                m.TalkSentMs = now;
                _link?.SendAction(_ownerId, kind, kv.Key);
                if (m.Action == EntityAction.None) TASK.TASK_TURN_PED_TO_FACE_ENTITY(m.Ped, PLAYER.PLAYER_PED_ID(), 2500, 0f, 0f, 0f);
                CoopScript.Log($"talk: a {kind.ToString().ToLowerInvariant()} for copy {kv.Key} ({m.Model:X8}): told the owner");
            }
        }

        void Fire(Mirror m, EntityState e, int count, IDictionary<byte, Puppet> puppets, long now)
        {
            Vector3 target = TargetOf(e, puppets);
            if (e.Aim != 0)   // at a player (us or a partner's stand-in): over the head; the owner's game does the damage
            {
                var from = Peds.Position(m.Ped);
                var dir = target - from;
                var side = new Vector3(-dir.Y, dir.X, 0f).Normalized;
                target = target + new Vector3(0f, 0f, 1.4f + (float)_rng.NextDouble() * 0.6f)
                                + side * (float)(_rng.NextDouble() * 2.4 - 1.2);
            }
            int duration = 200 + count * 350;
            PED.SET_PED_TO_PLAYER_WEAPON_DAMAGE_MODIFIER(m.Ped, 0f);
            TASK.TASK_SHOOT_AT_COORD(m.Ped, target, duration, 0, 0UL);
            m.BusyUntilMs = now + duration;
            m.LastTaskMs = now;
            m.Standing = false;
        }

        // Who a brawling copy goes for: us, or the stand-in of the player it fights.
        int FightTarget(EntityState e, IDictionary<byte, Puppet> puppets)
        {
            if (e.Aim == _myId) { var me = Game.Player.Character; return me != null && me.Exists() ? me.Handle : 0; }
            return e.Aim != 0 && puppets.TryGetValue(e.Aim, out var p) && p.Exists ? p.Handle : 0;
        }

        Vector3 TargetOf(EntityState e, IDictionary<byte, Puppet> puppets)
        {
            if (e.Aim == _myId) return Game.Player.Character.Position;
            if (e.Aim != 0 && puppets.TryGetValue(e.Aim, out var p) && p.Exists) return p.Position;
            // Firing at something we don't copy (another NPC): straight ahead.
            double r = e.Heading * Math.PI / 180.0;
            return CoopScript.ToGame(e.Position) + new Vector3((float)-Math.Sin(r) * 20f, (float)Math.Cos(r) * 20f, 1f);
        }

        static unsafe void EnsureGroups()
        {
            if (_neutralGroup != 0) return;
            uint n = 0, h = 0, a = 0;
            PED.ADD_RELATIONSHIP_GROUP("COOP_COPIES", &n);
            PED.ADD_RELATIONSHIP_GROUP("COOP_HOSTILE", &h);
            PED.ADD_RELATIONSHIP_GROUP("COOP_ALLY", &a);
            uint player = MISC.GET_HASH_KEY("PLAYER");
            // 1 = respect, 3 = neutral, 5 = hate; set both ways.
            // A story ally stands with every player. A hostile still fights the ally.
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(3, n, player);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(3, player, n);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(5, h, player);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(5, player, h);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(1, a, player);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(1, player, a);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(5, a, h);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(5, h, a);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(3, a, n);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(3, n, a);
            _neutralGroup = n;
            _hostileGroup = h;
            _allyGroup = a;
            CoopScript.Log($"relationship groups: copies {n:X8}, hostile {h:X8}, ally {a:X8}");
        }

        // A ped in one of our copy groups is a copy, whoever lost track of it (a delete
        // that didn't take while it was mounted or carried, an earlier owner change, an
        // earlier script instance): never a real NPC of this game.
        internal static bool IsCopyGroup(int ped)
        {
            if (_neutralGroup == 0) EnsureGroups();   // an owner that was never a follower (a reloaded script, say) sweeps the last instance's copies too
            uint g = PED.GET_PED_RELATIONSHIP_GROUP_HASH(ped);
            return g == _neutralGroup || g == _hostileGroup || g == _allyGroup;
        }

        // A paused host: the guest's own nearby people run, and the sweep stays off until she is back.
        public static bool AllowAmbient;
        long _sharedMs;

        internal static void SuppressAmbient()
        {
            PED._SET_AMBIENT_PED_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            PED.SET_SCENARIO_PED_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            PED._SET_AMBIENT_ANIMAL_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            VEHICLE.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            VEHICLE.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            VEHICLE.SET_PARKED_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME(0f);
        }

        // People our own game spawned before suppression kicked in. Card tables' players and our own peds are
        // kept. People our own scripts made (mission entities: the camp's gang, a side quest's stranger) are hidden
        // rather than deleted, since their scripts expect them, and come back when we stop showing the owner's world
        // (Clear): the owner's game sends its own copies of them, so keeping ours doubled everyone (bug #4: "when he
        // joins at the camp he sees double NPCs"). [Gameplay] OwnMissionsAsGuest=Yes keeps them as before.
        void ClearLocalPeds(IEnumerable<Puppet> puppets, List<EntityState> states)
        {
            var me = Game.Player.Character;
            var keep = new HashSet<int>(_mirrors.Values.Select(m => m.Ped)) { me.Handle };
            foreach (var p in puppets) { keep.Add(p.Handle); keep.Add(p.HorseHandle); }
            if (me.IsOnMount && me.CurrentMount != null) keep.Add(me.CurrentMount.Handle);
            var horse = Game.Player.ActiveHorse;
            if (horse != null) keep.Add(horse.Handle);
            // Our horse by every name the game has for it (the saddle horse alone missed some players' horses: 29 Oct,
            // guests who couldn't call or ride theirs), and any horse we stand at (getting on it).
            keep.Add(PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID()));
            keep.Add(PED._GET_LAST_MOUNT(me.Handle));

            foreach (int h in WaitingHorses.All) keep.Add(h);
            foreach (int h in Carrying.Copies) keep.Add(h);
            foreach (int gone in _service.Keys.Where(k => !Peds.Exists(k)).ToList()) _service.Remove(gone);
            var mePos = me.Position;
            int orphans = 0, hid = 0, removedHostile = 0, keptOwn = 0, keptShared = 0;
            long tick = System.Environment.TickCount;
            if (HostWorld.Sharing) _sharedMs = tick;
            bool keepStory = MissionProbe.StoryMission && StoryFlicker.Still(HostWorld.Sharing, _sharedMs, tick);
            foreach (int h in EntityScan.Peds(new[] { mePos }, ClearRadius))
            {
                if (keep.Contains(h) || Peds.Ours.Contains(h) || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                if (LawSync.KeepingRiders && !MissionProbe.StoryMission && LawSync.IsLawman(h)) continue;
                // The cutscene we started for the host's scene owns these people. Hiding them left Strauss
                // (and anyone else the scene spawned) standing in the idle pose, or invisible.
                if (Cutscenes.Playing && Cutscenes.Scene != 0 && ANIMSCENE.IS_ENTITY_PLAYING_ANIM_SCENE(h, Cutscenes.Scene)) continue;
                if (ShopStaff.Is(h))
                {
                    if (_hidden.Remove(h))
                    {
                        ENTITY.FREEZE_ENTITY_POSITION(h, false);
                        ENTITY.SET_ENTITY_COLLISION(h, true, true);
                        ENTITY.SET_ENTITY_VISIBLE(h, true);
                        ENTITY.RESET_ENTITY_ALPHA(h);
                    }
                    ShopStaff.Note();
                    continue;
                }
                if (IsCopyGroup(h)) orphans++;   // a copy we lost track of: a mission entity, but ours to delete
                else
                {
                    uint model = ENTITY.GET_ENTITY_MODEL(h);
                        if (PED._IS_THIS_MODEL_A_HORSE(model))
                        {
                            int rider = 0;
                            try { rider = PED._GET_RIDER_OF_MOUNT(h, false); } catch (Exception) { rider = 0; }
                            if (rider != 0 && LawSync.KeepingRiders && !MissionProbe.StoryMission && LawSync.IsLawman(rider)) continue;
                            if (Peds.Position(h).DistanceTo(mePos) < 3f) continue;   // we may be getting on it
                            // Her story is running in this game too. That horse is the mission's, not a second copy.
                            if (HostWorld.Sharing && MissionProbe.StoryMission && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h)) { keptShared++; continue; }
                        // A wagon's team: a copied wagon's horses came with it (not copies of their own), and hiding them
                        // left a horseless wagon driving along (the author in a tester's game 30 Oct). Our own wagons go with
                        // their horses below.
                        if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                        // Hidden, never removed: a removed camp horse was put straight back by the camp script, once a
                        // second (guests in the host's story stand in the same camp, 29 Oct); hidden ones come back
                        // when our game runs the area again. Logged once per breed.
                        if (Hide(h) && _horseLogged.Add((int)model)) CoopScript.Log($"guest clear: horses of breed {model:X8} hidden while showing the owner's world (ours kept: saddle {horse?.Handle ?? 0}, active {PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID())}, last {PED._GET_LAST_MOUNT(me.Handle)})");
                        continue;
                    }
                    if (TableGames.CardPlayer(h)) continue;
                    if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;   // goes with its wagon below
                    if (Peds.Position(h).DistanceTo(mePos) > ClearRadius) continue;
                    if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h))
                    {
                        if (Sync.OwnMissionsAsGuest) { keptOwn++; continue; }
                        if (keepStory) { keptShared++; continue; }
                        if (IsService(h))
                        {
                            if (!_service.ContainsKey(h))
                            {
                                _service[h] = model;
                                LogOwner(h);
                                if (_hidden.Remove(h)) { ENTITY.SET_ENTITY_VISIBLE(h, true); ENTITY.SET_ENTITY_COLLISION(h, true, true); ENTITY.FREEZE_ENTITY_POSITION(h, false); }
                                CoopScript.Log($"service people: kept ours {model:X8} (ped {h}) visible for us to deal with ({_service.Count} kept)");
                            }
                            continue;
                        }
                        // Removed, not hidden: one of ours that fights us or dislikes/hates us (hidden people still shoot and
                        // grab: a hideout's Del Lobos pinned a guest, robbers and ambushers (dislike, 4) the author, invisible,
                        // 31 Oct). The rest stay hidden: removing a horse race's 12 riders made its script put them straight back
                        // every 2 s, fresh and visible, and one of the horses killed the author. The host's copies never get here
                        // (IsCopyGroup above).
                        LogOwner(h);
                        if (BesidePartner(h, model, puppets)) continue;
                        int rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me.Handle);
                        if (rel == 4 || rel == 5 || PED.IS_PED_IN_COMBAT(h, me.Handle))
                        {
                            _hidden.Remove(h);
                            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);   // ours to delete (it's the hideout script's)
                            Peds.Delete(h);
                            removedHostile++;
                        }
                        else if (Hide(h)) hid++;
                        continue;
                    }
                    // The owner's snapshot has this very person here (same model, right spot, no copy yet):
                    // kept for Update to bind as the mirror (v14: the old delete + spawn was the visible pop).
                    if (WantedForAdoption(h, states)) continue;
                }
                if (BesidePartner(h, ENTITY.GET_ENTITY_MODEL(h), puppets)) continue;
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);   // ambient peds can only be deleted as mission entities
                Peds.Delete(h);
            }
            if (keptOwn > 0) CoopScript.Log($"guest clear: left {keptOwn} camp people up (OwnMissionsAsGuest)");
            if (keptShared > 0) CoopScript.Log($"guest clear: left {keptShared} of her mission's people (this game is in her story)");
            if (orphans > 0) CoopScript.Log($"swept {orphans} orphan copies");
            if (removedHostile > 0) CoopScript.Log($"guest clear: removed {removedHostile} of our own script-made people who fight, dislike or hate us");
            if (hid > 0) CoopScript.Log($"hid {hid} of our own script-made people (camp, side quests) while showing the owner's world ({_hidden.Count} hidden)" +
                                        (_reshown > 0 ? $", {_reshown} of them again (their script had shown them)" : ""));
            _reshown = 0;

            var keepVehicles = new HashSet<int>(_vehicles.Values.Select(v => v.Veh)) { Peds.VehicleOf(me.Handle) };
            foreach (int h in EntityScan.Vehicles(new[] { mePos }, ClearRadius))
            {
                if (keepVehicles.Contains(h) || !Peds.Exists(h)) continue;
                if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h))
                {
                    if (keepStory) continue;
                    if (!CoachHeld() && SecondMissionCoach(h) && Hide(h) && _coachHidden.Add(ENTITY.GET_ENTITY_MODEL(h)))
                        CoopScript.Log("coach: the host's stays; a second one of ours is hidden");
                    continue;
                }
                if (Peds.Position(h).DistanceTo(mePos) > ClearRadius) continue;
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);
                Peds.Delete(h);
            }
        }

        // An ambient person the owner's latest snapshot has right here (same model, no copy yet): kept so
        // Update can bind it as the mirror instead of this clear deleting it and a copy spawning on top.
        bool WantedForAdoption(int h, List<EntityState> states)
        {
            if (states.Count == 0 || ENTITY.IS_ENTITY_DEAD(h)) return false;
            uint model = ENTITY.GET_ENTITY_MODEL(h);
            var at = Peds.Position(h);
            foreach (var s in states)
                if (!s.Dead && s.Model == model && !_mirrors.ContainsKey(s.Id)
                    && (s.Flags & (EntityFlags.Protected | EntityFlags.PlayerHorse)) == 0
                    && at.DistanceTo(CoopScript.ToGame(s.Position)) <= Adoption.MaxDistance)
                    return true;
            return false;
        }

        readonly HashSet<uint> _twinLogged = new HashSet<uint>();

        // Her mission script, running in this same story, already has this person within a few steps.
        // Stealing that ped would fight the script. Spawning another one is the pile on top of hers.
        bool LocalMissionTwin(EntityState e)
        {
            var at = CoopScript.ToGame(e.Position);
            foreach (int h in EntityScan.Peds(new[] { at }, Adoption.MaxDistance))
            {
                if (!Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || Peds.Ours.Contains(h) || IsCopyGroup(h)) continue;
                if (!ENTITY.IS_ENTITY_A_MISSION_ENTITY(h) || ENTITY.GET_ENTITY_MODEL(h) != e.Model) continue;
                if (_twinLogged.Add(e.Model)) CoopScript.Log($"guest: her mission already has {e.Model:X8} here, no second copy");
                return true;
            }
            return false;
        }

        // A matching ambient ped of ours right where the owner's NPC is, bound as the mirror (v14: the old
        // delete + spawn popped in towns). Guests only: in bubbles our own people are the real world here.
        int Adopt(EntityState e)
        {
            if (_copiesOnly || Bubbles || e.Dead || (e.Flags & (EntityFlags.Protected | EntityFlags.PlayerHorse)) != 0) return 0;
            var at = CoopScript.ToGame(e.Position);
            var me = Game.Player.Character;
            var cands = new List<AdoptCandidate>();
            foreach (int h in EntityScan.Peds(new[] { at }, Adoption.MaxDistance))
            {
                if (!Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || ENTITY.IS_ENTITY_DEAD(h)) continue;
                if (Peds.Ours.Contains(h) || IsCopyGroup(h) || _hidden.Contains(h)) continue;
                if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h)) continue;   // a game script's ped: its script expects it
                if (TableGames.CardPlayer(h) || PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                uint model = ENTITY.GET_ENTITY_MODEL(h);
                if (model != e.Model) continue;
                if (PED._IS_THIS_MODEL_A_HORSE(model)
                    && (Peds.Position(h).DistanceTo(me.Position) < 3f   // we may be getting on it
                        || h == PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID())
                        || h == PED._GET_LAST_MOUNT(me.Handle))) continue;
                cands.Add(new AdoptCandidate { Handle = h, Model = model, Position = CoopScript.ToNet(Peds.Position(h)) });
            }
            int ped = Adoption.Pick(cands, e.Model, e.Position);
            if (ped == 0) return 0;
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, true, true);   // ours to steer and remove now
            Peds.Ours.Add(ped);   // never hidden or cleared as a stray while it's a mirror
            CoopScript.Log($"adopted our own {e.Model:X8} as the copy of {e.Id}: no delete + spawn");
            return ped;
        }

        // Migration, owner side: this stream id of the follower's world is our own real ped
        // (they simulate it now): Update binds it instead of spawning a copy.
        public void Bind(ushort id, int handle, int oldMaxHealth)
        {
            _bound[id] = (handle, oldMaxHealth);
            CoopScript.Log($"migration: our {handle} answers to {id} in the holder's stream");
        }

        // The holder let go: our real ped is ours again. Its stream entry can still come for a
        // round or two (their snapshot was already on the wire): ignored until it stops (_released).
        public void Unbind(ushort id)
        {
            if (!_bound.TryGetValue(id, out var b)) return;
            _bound.Remove(id);
            _released.Add(id);
            if (_mirrors.TryGetValue(id, out var m) && m.Bound)
            {
                Blips.Remove(ref m.Blip);
                _mirrors.Remove(id);
                if (Peds.Exists(m.Ped)) HandBack(id, m.Ped, m.OldMaxHealth);
            }
        }

        // Migration, follower side: the owner granted us this copy's real one: the copy IS the real
        // one for us from now on — trap and copy group off, our OwnWorld streams it as ours.
        // Returns the ped for the caller's Taken answer (0: no live copy of it, the grant lapses).
        public int OnGrant(ushort id, long now)
        {
            if (!_mirrors.TryGetValue(id, out var m) || m.Bound || !Peds.Exists(m.Ped) || ENTITY.IS_ENTITY_DEAD(m.Ped)) return 0;
            int ped = m.Ped;
            _mirrors.Remove(id);
            Blips.Remove(ref m.Blip);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(ped));   // our OwnWorld deletes copy-grouped strays
            ENTITY.SET_ENTITY_INVINCIBLE(ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, true);
            PED.SET_PED_MAX_HEALTH(ped, 300);   // the trap's pool comes off; the stream's health fraction carries over
            ENTITY.SET_ENTITY_HEALTH(ped, Math.Max(1, 300 * LastHealthPct(id) / 100), 0);
            _sim[id] = ped;
            CoopScript.Log($"migration: {id} ({m.Model:X8}) granted to us: our game simulates it now");
            return ped;
        }

        // Migrations we hold: the brawl is over when it died or we walked off. Alive, it just becomes
        // ambient here again — the owner's resumed stream adopts it as its copy (Adopt), no pop.
        void SimTick(long now)
        {
            if (_sim.Count == 0) return;
            var me = Game.Player.Character.Position;
            foreach (var kv in _sim.ToList())
            {
                bool dead = !Peds.Exists(kv.Value) || ENTITY.IS_ENTITY_DEAD(kv.Value);
                bool far = !dead && Peds.Position(kv.Value).DistanceTo(me) > 25f;
                if (!dead && !far) continue;
                _sim.Remove(kv.Key);
                _link?.SendAction(_ownerId, ActionKind.Return, kv.Key);
                CoopScript.Log($"migration: {kv.Key} handed back to the owner ({(dead ? "it died" : "we walked off")})");
            }
        }

        // A migrated real ped the follower's stream dropped: ours again, as it was (health by the
        // stream's last word). Dead in their game: dead here too.
        void HandBack(ushort id, int ped, int oldMaxHealth)
        {
            TASK.CLEAR_PED_TASKS(ped, false, false);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(ped));
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, false, true);
            if (ENTITY.IS_ENTITY_DEAD(ped)) { CoopScript.Log($"migration: {id} died out on loan"); return; }
            PED.SET_PED_MAX_HEALTH(ped, Math.Max(1, oldMaxHealth));
            ENTITY.SET_ENTITY_HEALTH(ped, Math.Max(1, oldMaxHealth * LastHealthPct(id) / 100), 0);
            ENTITY.SET_ENTITY_INVINCIBLE(ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, true);
            CoopScript.Log($"migration: {id} is ours again");
        }

        int LastHealthPct(ushort id)
        {
            foreach (var s in _lastStates) if (s.Id == id) return Math.Max(1, (int)s.HealthPct);
            return 100;
        }

        void Remove(ushort id)
        {
            if (_mirrors.TryGetValue(id, out var m))
            {
                Blips.Remove(ref m.Blip);
                if (m.Bound)   // our own real ped out on loan: handed back, never deleted
                {
                    _bound.Remove(id);
                    _released.Add(id);
                    if (Peds.Exists(m.Ped)) HandBack(id, m.Ped, m.OldMaxHealth);
                }
                else if (!PosseBountyCarry.Retain(_ownerId, id, m.Ped)) Peds.Delete(m.Ped);
            }
            _mirrors.Remove(id);
        }

        // The owner's NPCs' full looks, by snapshot id (kept while the owner stays).
        readonly Dictionary<ushort, Appearance> _looks = new Dictionary<ushort, Appearance>();

        public void OnLook(ushort id, Appearance a)
        {
            if (_looks.Count > 400) _looks.Clear();
            _looks[id] = a;
        }


        static Dictionary<uint, string> _scriptNames;
        static readonly HashSet<uint> _ownersLogged = new HashSet<uint>();
        static readonly HashSet<long> _pairLogged = new HashSet<long>();

        // A gang member standing on a partner is logged once and left where they are.
        static bool BesidePartner(int h, uint model, IEnumerable<Puppet> puppets)
        {
            if (GangNames.From(model) == null) return false;
            foreach (var p in puppets)
            {
                if (p == null || !p.Exists) continue;
                if (Peds.Position(p.Handle).DistanceTo(Peds.Position(h)) > 3f) continue;
                long key = ((long)model << 32) | ENTITY.GET_ENTITY_MODEL(p.Handle);
                if (_pairLogged.Add(key))
                    CoopScript.Log($"guest clear: gang member twice, models {model:X8} and {ENTITY.GET_ENTITY_MODEL(p.Handle):X8}");
                return true;
            }
            return false;
        }

        static unsafe void LogOwner(int h)
        {
            if (_scriptNames == null)
            {
                _scriptNames = new Dictionary<uint, string>();
                foreach (var n in MissionMap.Scripts()) _scriptNames[MISC.GET_HASH_KEY(n)] = n;
            }
            ulong* arg = stackalloc ulong[4];
            uint owner = ENTITY._GET_ENTITY_SCRIPT(h, arg);
            // Which scripts own the people we hide or remove, once each: the evidence for this rule (31 Oct).
            if (_ownersLogged.Add(owner))
                CoopScript.Log($"guest clear: people of script {owner:X8} ({(_scriptNames.TryGetValue(owner, out var name) ? name : "not in the mission map")}), " +
                               $"model {ENTITY.GET_ENTITY_MODEL(h):X8}, relationship to us {PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, Game.Player.Character.Handle)}, " +
                               $"in combat with us {PED.IS_PED_IN_COMBAT(h, Game.Player.Character.Handle)}");
        }

        // One of our own script-made people out of sight: invisible, no collision, still. True if newly hidden.
        int _reshown;   // hidden people their scripts showed again, hidden again this sweep (logged with it)

        bool Hide(int h)
        {
            // Hidden before, but its script showed it again (a camp's people start their next chore visible and moving:
            // the author in a host's camp 30 Oct, "camp members, each doing their own stuff", twice over): hidden again.
            if (!_hidden.Add(h))
            {
                if (!ENTITY.IS_ENTITY_VISIBLE(h)) return false;
                _reshown++;
            }
            ENTITY.SET_ENTITY_VISIBLE(h, false);
            ENTITY.SET_ENTITY_COLLISION(h, false, false);
            // Not frozen. A freeze stops the line they are speaking: the subtitle keeps going and the
            // voice cuts out. Invisible and with no collision, the script can finish the dialogue.
            ENTITY.FREEZE_ENTITY_POSITION(h, false);
            return true;
        }

        void ShowHidden()
        {
            if (_hidden.Count == 0) return;
            int back = 0;
            foreach (int h in _hidden)
            {
                if (!Peds.Exists(h)) continue;
                ENTITY.FREEZE_ENTITY_POSITION(h, false);
                ENTITY.SET_ENTITY_COLLISION(h, true, true);
                ENTITY.SET_ENTITY_VISIBLE(h, true);
                back++;
            }
            CoopScript.Log($"our own script-made people back: {back} of {_hidden.Count} (the rest are gone)");
            _hidden.Clear();
        }

        // A copy horse we got on: no longer a copy (no group, no trap, no blip, not steered), and that id isn't copied again.
        void Take(ushort id, Mirror m)
        {
            _mirrors.Remove(id);
            _taken.Add(id);
            Blips.Remove(ref m.Blip);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(m.Ped, PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(m.Ped));
            ENTITY.SET_ENTITY_INVINCIBLE(m.Ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(m.Ped, true);
            // shortcut: it keeps the copy's big health pool (Peds.TrapHealth), so it's hard to kill; set a real horse's health if players notice
            Peds.Ours.Add(m.Ped);   // never hidden or cleared as one of our own script-made people
            CoopScript.Log($"copy horse {id} ({m.Model:X8}) taken: we rode off on it, it's ours now");
        }

        public void Clear()
        {
            _service.Clear();
            ShowHidden();
            _taken.Clear();
            _looks.Clear();
            foreach (var kv in _sim) _link?.SendAction(_ownerId, ActionKind.Return, kv.Key);   // else the owner streams it never again
            _sim.Clear();   // the peds themselves become plain ambient here; the owner's stream re-adopts them
            _released.Clear();
            _bound.Clear();   // bound peds are handed back by the Remove loop below (Bound, never deleted)
            foreach (var id in _mirrors.Keys.ToList()) Remove(id);
            foreach (var id in _vehicles.Keys.ToList()) RemoveVehicle(id);
            foreach (var id in _trains.Keys.ToList()) RemoveTrain(id);
            foreach (int old in _oldTrains) { int h = old; if (Peds.Exists(h)) DeleteTrain(ref h); }
            _oldTrains.Clear();
            _lastStates = new List<EntityState>();
            if (_trainsOff) { VEHICLE.SET_RANDOM_TRAINS(true); _trainsOff = false; }
            _buffer.Clear();
        }

        public int Count => _mirrors.Count;
        public bool Empty => _mirrors.Count == 0 && _vehicles.Count == 0 && _trains.Count == 0 && _hidden.Count == 0;

        // After a tick gap (pause menu, alt-tab, loading): a model asked for just before
        // it hasn't really been loading all that time; give it its 15 s again.
        public void AfterGap() => _loadingSince.Clear();

        List<EntityState> _lastStates = new List<EntityState>();

        // The outfit on their horse in the snapshot we already have. 0 when that
        // packet has no outfit for a horse of this breed near them.
        public uint PlayerHorseOutfit(uint model, Vec3 at) => EntityState.PlayerOutfit(model, at, _lastStates);

        // An enemy near `p` that fights (shoots or targets a player) right now.
        public bool CombatNear(Vector3 p, float radius) => _lastStates.Any(e =>
            !e.Dead && (e.Flags & EntityFlags.Hostile) != 0 && ((e.Flags & EntityFlags.Shooting) != 0 || e.Aim != 0)
            && CoopScript.ToGame(e.Position).DistanceTo(p) < radius);
    }
}
