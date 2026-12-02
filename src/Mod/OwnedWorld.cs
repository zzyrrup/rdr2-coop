// The area this game runs: tells the players sharing it about the NPCs near
// any of them, and applies their hits to the real NPCs. This game is the only
// one that decides what those NPCs do.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class OwnedWorld
    {
        readonly EntityIds _ids = new EntityIds();
        readonly int _intervalMs;
        uint _seq;
        long _lastSendMs;
        WorldSnapshot _lastSent;
        bool _haveSent, _saidResend;
        int _myHorse, _lastMount;
        HashSet<int> _vehicles = new HashSet<int>();
        long _lastCountLogMs;
        readonly List<int> _trainIds = new List<int>();   // engines sent last round, kept in the id map
        // Per engine: the carriage list sent (its config) and a new one waiting to hold still. A train's carriages
        // appear over a few frames: sending each in-between list made a guest's game build the train again each
        // time, and the first copy sometimes stayed as a second train (30 Oct: "train dupe glitch").
        readonly Dictionary<int, (string sent, uint config, string waiting, int since)> _trainCars = new Dictionary<int, (string, uint, string, int)>();
        const int TrainSettleMs = 1500;
        // Shots are counted every frame: IS_PED_SHOOTING is true only around
        // the frame a bullet leaves, which 20 Hz snapshots would mostly miss.
        List<int> _tracked = new List<int>();
        readonly HashSet<int> _pinned = new HashSet<int>();
        bool _pinSaid;
        readonly Dictionary<int, byte> _shots = new Dictionary<int, byte>();
        readonly Dictionary<int, long> _lastShotMs = new Dictionary<int, long>();
        readonly HashSet<int> _wasShooting = new HashSet<int>();

        public OwnedWorld(int hz) { _intervalMs = 1000 / Math.Max(1, hz); }

        // The owned-area line just logged. That tick does not read a name or share a wound.
        public bool LoggedThisTick { get; private set; }

        /// <summary>Bubbles: what our mirrors of other games made (copies, their wagons, stand-in drivers, trains),
        /// set each tick. Never ours to send (it would echo back to its owner), never deleted as a stray copy.</summary>
        public static readonly HashSet<int> Skip = new HashSet<int>();

        // followers: the players showing our area, with their puppets here; everyone: every player's puppet here.
        long _idNow;

        public void Tick(ServerLink link, IDictionary<byte, Puppet> followers, IEnumerable<Puppet> everyone, IList<Vec3> followerPositions, long now)
        {
            LoggedThisTick = false;
            _idNow = now;
            // A story cutscene owns these people. Scanning them, and deleting one the scene just made, closed the host
            // a second into SAL1_INT (the Valentine saloon, someone talking to Arthur). The guest is playing that scene.
            // EntityHold stays on the prompt and label reads. A checkpoint used to stop
            // this send for the whole fight: the next checkpoint reset the hold, so every
            // mission left the guest with no one to fight. The first 8 s resends the last
            // set, with no new questions about script peds. Then the live set goes out.
            if (MissionProbe.InMissionScene || MissionProbe.HostQuiet
                || MissionProbe.SceneSettling || MissionProbe.ReleaseTick)
            {
                if (MissionProbe.InMissionScene) _tracked.Clear();
                return;
            }
            if (MissionProbe.ScanHold)
            {
                Resend(link, followers, now);
                return;
            }
            // A door shop still owns the people in that room. RedM would move the
            // town to the player who is outside. Until then the last snapshot holds,
            // and this frame does not ask the shop's peds anything.
            if (CoopScript.DoorShop())
            {
                Resend(link, followers, now);
                return;
            }
            CoopScript.Trace("owned: shots");
            CountShots(now);
            CoopScript.Trace("owned: stealth");
            if (MissionProbe.StoryMission) WatchForGuests(followers.Values, now);
            CoopScript.Trace("owned: scan");
            if (now - _lastSendMs < _intervalMs || followers.Count == 0) return;
            _lastSendMs = now;

            var me = Game.Player.Character;
            int meH = me.Handle;
            // The others already draw our horse under our puppet, and their own
            // characters as they are; none of those are NPCs.
            int myMount = me.IsOnMount && me.CurrentMount != null ? me.CurrentMount.Handle : 0;
            _myHorse = Game.Player.ActiveHorse?.Handle ?? 0;
            _lastMount = PED._GET_LAST_MOUNT(meH);   // any horse we got off (stolen, hired): the followers' stand-in horse waits for it too
            var skip = new HashSet<int> { meH, myMount };
            foreach (var p in everyone) { skip.Add(p.Handle); skip.Add(p.HorseHandle); }   // a player who isn't following us (paused, say) is no NPC either
            skip.UnionWith(WaitingHorses.All);   // partners' waiting horses, wherever those partners are now
            Carrying.Skip(skip);   // carried things travel on the stand-ins instead

            var scanAt = followerPositions.Select(CoopScript.ToGame).Concat(new[] { me.Position }).ToList();
            var candidates = new List<Candidate>();
            foreach (int h in EntityScan.Peds(scanAt, EntitySelector.StayRadius))
            {
                if (skip.Contains(h) || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                if (Skip.Contains(h)) continue;   // a linked game's copy (bubbles): theirs, not ours
                if (MirrorWorld.IsCopyGroup(h)) { Peds.Delete(h); continue; }   // a leftover copy (live ones are in Skip, above) is not one of our NPCs: never sent, removed
                // Harnessed draft horses come with the copy of their wagon.
                if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                // A card table's players stay in our game (each game seats its own; copies would sit on theirs), unless they fight.
                if (TableGames.CardPlayer(h) && !PED.IS_PED_IN_COMBAT(h, 0)) continue;
                if (ShopStaff.Is(h)) continue;   // each game keeps its own clerk; a copy cannot open the shop
                bool fighting = IsHostile(h, meH, followers.Values);
                candidates.Add(new Candidate
                {
                    Handle = h,
                    Position = CoopScript.ToNet(Peds.Position(h)),
                    MountHandle = PED.IS_PED_ON_MOUNT(h) ? PED.GET_MOUNT(h) : 0,
                    Dead = ENTITY.IS_ENTITY_DEAD(h),
                    Hostile = MissionCombat.CanFight(fighting, MissionRoles.Side(h), MissionProbe.StoryMission,
                        PED.IS_PED_HUMAN(h) && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h), PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, meH) >= 4),
                    Key = MissionCombat.SendFirst(MissionProbe.StoryMission, MissionRoles.Known(h),
                        PED.IS_PED_HUMAN(h) && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h), Cutscenes.HostParts.Contains(h), fighting)
                        || EnrageDetail.Tagged(h),
                });
            }

            var points = new List<Vec3>(followerPositions) { CoopScript.ToNet(me.Position) };
            // Bubbles: every linked game sends its own world, so each sends less the more there are (all of it to one, half to three).
            var picked = EntitySelector.Pick(candidates, points, MirrorWorld.Bubbles ? WorldSnapshot.MaxEntities * 2 / (followers.Count + 1) : WorldSnapshot.MaxEntities, _tracked);

            CoopScript.Trace("owned: vehicles");
            // Vehicles: ours and the followers' first, then those carrying NPCs we send.
            var playerVehicles = new HashSet<int> { Peds.VehicleOf(meH) };
            foreach (var p in followers.Values) playerVehicles.Add(Peds.VehicleOf(p.Handle));
            var carriers = new HashSet<int>(picked.Select(Peds.VehicleOf));
            var vehicleCandidates = new List<VehicleCandidate>();
            var allVehicles = EntityScan.Vehicles(scanAt, 300f).Where(v => !Skip.Contains(v)).ToList();   // wide: a train's engine can be far from its carriages; never a linked game's copies
            foreach (int vh in allVehicles)
            {
                if (!Peds.Exists(vh) || VEHICLE.IS_THIS_MODEL_A_TRAIN(ENTITY.GET_ENTITY_MODEL(vh))) continue;   // trains: later
                vehicleCandidates.Add(new VehicleCandidate
                {
                    Handle = vh,
                    Position = CoopScript.ToNet(Peds.Position(vh)),
                    HasPlayer = playerVehicles.Contains(vh),
                    HasPickedPed = carriers.Contains(vh),
                });
            }
            var pickedVehicles = VehicleSelector.Pick(vehicleCandidates, points, WorldSnapshot.MaxVehicles);
            _vehicles = new HashSet<int>(pickedVehicles);
            _ids.KeepOnly(picked.Concat(pickedVehicles).Concat(_trainIds).ToList(), now);
            _trainIds.Clear();
            _tracked = picked;
            foreach (var h in _shots.Keys.Where(h => !picked.Contains(h)).ToList())
            {
                _shots.Remove(h);
                _lastShotMs.Remove(h);
                _wasShooting.Remove(h);
            }
            var byHandle = new Dictionary<int, Candidate>();
            foreach (var c in candidates) byHandle[c.Handle] = c;
            HoldInWorld(picked, byHandle);

            var trains = DescribeTrains(allVehicles, points);   // first: whoever sits in an engine rides in its copy
            int striking = 0;
            if (meH != 0 && (PED.IS_PED_IN_MELEE_COMBAT(meH) || PED.IS_PED_PERFORMING_MELEE_ACTION(meH, 1, 0)))
                striking = PED.GET_MELEE_TARGET_FOR_PED(meH);
            var list = new List<EntityState>(picked.Count);
            foreach (int h in picked) list.Add(Describe(h, byHandle[h], meH, link.MyId, followers, now, striking));
            var vehicles = pickedVehicles.Select(DescribeVehicle).ToList();
            LoggedThisTick = false;
            if (now - _lastCountLogMs > 5000)
            {
                _lastCountLogMs = now;
                LoggedThisTick = true;
                // No second vehicle-pool walk here. That native is what this line did,
                // and the host died on the clothes read that followed it (7:47:30 PM).
                // The name read is the next native, and the host died on this line at 9:13:01 PM.
                CoopScript.Log($"owned area: {candidates.Count} NPC candidates -> {picked.Count} sent; " +
                    $"{vehicleCandidates.Count} vehicle candidates (of {allVehicles.Count} vehicles) -> {pickedVehicles.Count} sent; " +
                    $"players at {string.Join(" ", points)}; followers {followers.Count}");
            }
            CoopScript.Trace("owned: send");
            var shot = new WorldSnapshot { Seq = ++_seq, Entities = list, Vehicles = vehicles, Trains = trains };
            _lastSent = shot;
            _haveSent = list.Count > 0;
            _saidResend = false;
            link.SendWorld(shot);
            if (LoggedThisTick || HoldNewcomer(followers.Count)) return;
            Reactions.Finish();
            SendLooks(link, picked, list, followers.Count, now);
            ShareWounds(link, picked, list, followers, meH);
            SendNames(link, picked, list, now);
        }

        // The checkpoint frame asks nothing new. The people already in the fight stay
        // on the guest's screen until the live scan is safe again.
        public void Keep(ServerLink link, long now) => Resend(link, null, now);

        void Resend(ServerLink link, IDictionary<byte, Puppet> followers, long now)
        {
            if (!_haveSent || link == null || now - _lastSendMs < _intervalMs) return;
            if (followers != null && followers.Count == 0) return;
            _lastSendMs = now;
            var shot = _lastSent;
            shot.Seq = ++_seq;
            link.SendWorld(shot);
            if (_saidResend) return;
            _saidResend = true;
            CoopScript.Log("mission fight: the people already in it stay on the guest while the checkpoint settles");
        }

        // Names enRage gives our NPCs (nemeses, people met), for the partners'
        // name tags: every 3 s when they changed.
        string _namesSent = "";
        long _lastNamesMs;
        int _nameEpoch;

        void SendNames(ServerLink link, List<int> handles, List<EntityState> states, long now)
        {
            if (now - _lastNamesMs < 3000) return;
            _lastNamesMs = now;
            var nameOf = AppDomain.CurrentDomain.GetData("rdr2coop.nameOf") as Func<int, string>;
            var tagOf = AppDomain.CurrentDomain.GetData("rdr2coop.tagOf") as Func<int, string>;
            // The patch's nameOf only answers for someone already met. Story gang (Bill, Dutch, Strauss)
            // are named in enRage before that, and the host's own cards show them. Read those records too.
            if (nameOf == null && tagOf == null && !EnrageDetail.Present) return;
            var lines = new List<string>();
            for (int i = 0; i < states.Count && i < handles.Count; i++)
            {
                if (states[i].Dead) continue;
                int h = handles[i];
                if (PED.IS_PED_A_PLAYER(h)) continue;
                var puppets = AppDomain.CurrentDomain.GetData("rdr2coop.puppets") as int[];
                if (puppets != null && Array.IndexOf(puppets, h) >= 0) continue;
                string spoken = nameOf != null ? nameOf(h) : null;
                string tag = tagOf != null ? tagOf(h) : EnrageDetail.Tag(h);
                if (string.IsNullOrEmpty(spoken)) spoken = EnrageDetail.Name(h);
                var plate = NemesisTag.From(spoken, tag);
                string line = NemesisTag.Line(states[i].Id, plate);
                if (line != null) lines.Add(line);
            }
            string text = string.Join("\n", lines);
            if (text == _namesSent) return;
            _namesSent = text;
            if (_nameEpoch == int.MaxValue) _nameEpoch = 0;
            foreach (string page in NemesisTag.Pages(lines, ++_nameEpoch, NoticeMsg.MaxBytes))
                link.SendNotice(Protocol.Broadcast, NoticeKind.Names, page);
        }

        // A player joining changes the follower count. The clothes read and the
        // name read on that frame closed the host (the owned-area line was the
        // last thing she wrote). Positions still go out. Clothes and names wait.
        int _heldFollowers = -1;
        int _holdLooksUntil;

        bool HoldNewcomer(int followers)
        {
            if (followers != _heldFollowers)
            {
                _heldFollowers = followers;
                _holdLooksUntil = Environment.TickCount + 15000;
                return true;
            }
            return _holdLooksUntil != 0 && unchecked(Environment.TickCount - _holdLooksUntil) < 0;
        }

        // Full looks (clothes, hats, faces, a horse's saddle and tack): too big for
        // every snapshot, so each NPC's once, then again only if it changed (one
        // re-check per second, round the list). All again when a player joins.
        readonly Dictionary<ushort, uint> _lookSent = new Dictionary<ushort, uint>();
        int _lookFollowers = -1, _lookCheck;
        long _lastLookCheckMs;

        void SendLooks(ServerLink link, List<int> handles, List<EntityState> states, int followers, long now)
        {
            if (followers != _lookFollowers || _lookSent.Count > 400) { _lookSent.Clear(); _lookFollowers = followers; }
            int recheck = now - _lastLookCheckMs > 1000 && states.Count > 0 ? _lookCheck++ % states.Count : -1;
            if (recheck >= 0) _lastLookCheckMs = now;
            for (int i = 0; i < states.Count && i < handles.Count; i++)
            {
                var e = states[i];
                if (e.Dead || (_lookSent.ContainsKey(e.Id) && i != recheck)) continue;
                int h = handles[i];
                if (!Peds.Exists(h)) continue;
                if (!PED.IS_PED_HUMAN(h) && !PED._IS_THIS_MODEL_A_HORSE(e.Model)) continue;
                var look = Looks.Capture(h);
                uint sig = look.Signature();
                if (_lookSent.TryGetValue(e.Id, out uint had) && had == sig) continue;
                _lookSent[e.Id] = sig;
                link.SendEntityLook(e.Id, look);
                return;   // one per snapshot keeps the extra traffic small
            }
        }

        void CountShots(long now)
        {
            foreach (int h in _tracked)
            {
                bool shooting = Peds.Exists(h) && PED.IS_PED_SHOOTING(h);
                if (shooting && !_wasShooting.Contains(h))
                {
                    _shots[h] = (byte)((_shots.TryGetValue(h, out var n) ? n : 0) + 1);
                    _lastShotMs[h] = now;
                }
                if (shooting) _wasShooting.Add(h); else _wasShooting.Remove(h);
            }
        }

        // Law, a body, or a mission face the owner already sent. The population
        // stream is what deletes them on one screen. A mission entity stays while
        // anyone in the session is still in RedM's bubble. Ambient townsfolk are left alone.
        void HoldInWorld(List<int> picked, Dictionary<int, Candidate> byHandle)
        {
            var keep = new HashSet<int>();
            foreach (int h in picked)
            {
                if (!byHandle.TryGetValue(h, out var c) || (!c.Hostile && !c.Dead && !c.Key)) continue;
                if (!_pinned.Contains(h) && _pinned.Count >= 48) continue;
                if (Peds.Exists(h) && !ENTITY.IS_ENTITY_A_MISSION_ENTITY(h))
                {
                    ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);
                    _pinned.Add(h);
                    if (!_pinSaid)
                    {
                        _pinSaid = true;
                        CoopScript.Log("redm: the people in the fight stay in the world");
                    }
                }
                if (_pinned.Contains(h)) keep.Add(h);
            }
            foreach (int h in _pinned.Where(id => !keep.Contains(id)).ToList())
            {
                _pinned.Remove(h);
                if (!Peds.Exists(h)) continue;
                int handle = h;
                unsafe { ENTITY.SET_ENTITY_AS_NO_LONGER_NEEDED(&handle); }
            }
        }

        EntityState Describe(int h, Candidate c, int meH, byte myId, IDictionary<byte, Puppet> followers, long now, int striking)
        {
            var e = new EntityState
            {
                Id = _ids.IdFor(h, now),
                Model = ENTITY.GET_ENTITY_MODEL(h),
                Position = c.Position,
                Heading = ENTITY.GET_ENTITY_HEADING(h),
                Velocity = CoopScript.ToNet(ENTITY.GET_ENTITY_VELOCITY(h, 0)),
                MountId = c.MountHandle != 0 && _ids.TryGet(c.MountHandle, out var mid) ? mid : (ushort)0,
            };
            int max = Math.Max(1, ENTITY.GET_ENTITY_MAX_HEALTH(h, false));
            e.HealthPct = (byte)Math.Max(0, Math.Min(100, ENTITY.GET_ENTITY_HEALTH(h) * 100 / max));
            if (c.Dead) e.Flags |= EntityFlags.Dead;
            if (c.Hostile) e.Flags |= EntityFlags.Hostile;
            if (ENTITY.GET_IS_ANIMAL(h)) e.Flags |= EntityFlags.Animal;
            if (PED.IS_PED_FLEEING(h)) e.Flags |= EntityFlags.Fleeing;
            if (h == _myHorse || h == _lastMount) e.Flags |= EntityFlags.PlayerHorse;
            else if (MAP._DOES_ENTITY_HAVE_BLIP(h)) e.Flags |= EntityFlags.Blipped;
            if (!c.Dead && (MissionProbe.StoryMission || MissionRoles.Known(h)) && MissionAlly(h, meH, c.Hostile, out _)) e.Flags |= EntityFlags.Protected;
            e.Outfit = PED._GET_PED_META_OUTFIT_HASH(h);
            if (!c.Dead) e.Action = ActionOf(h, out e.Scenario);
            if (!c.Dead && e.Action == EntityAction.None && h != 0 && h == striking) e.Action = EntityAction.Struck;
            // A scared ped can still be marked as sitting a scenario. Sending that keeps
            // the other screen in the old animation while this one is already running.
            if (!c.Dead && (e.Flags & EntityFlags.Fleeing) != 0
                && (e.Action == EntityAction.Scenario || e.Action == EntityAction.Cower || e.Action == EntityAction.Frozen))
                e.Action = EntityAction.None;
            int veh = Peds.VehicleOf(h);
            if (veh != 0 && (_vehicles.Contains(veh) || (Sync.Trains && _trainIds.Contains(veh))))   // a wagon we send, or a train's engine
            {
                sbyte seat = Peds.SeatOf(veh, h);
                if (seat != sbyte.MinValue) { e.VehicleId = _ids.IdFor(veh, now); e.Seat = seat; }
            }

            if (!c.Dead && PED.IS_PED_HUMAN(h))
            {
                e.Weapon = Peds.CurrentWeapon(h);
                e.Shots = _shots.TryGetValue(h, out var shots) ? shots : (byte)0;
                if (_lastShotMs.TryGetValue(h, out var last) && now - last < 1000) e.Flags |= EntityFlags.Shooting;
                if (PED.IS_PED_IN_COMBAT(h, meH)) e.Aim = myId;
                foreach (var kv in followers)
                    if (Peds.Exists(kv.Value.Handle) && PED.IS_PED_IN_COMBAT(h, kv.Value.Handle)) { e.Aim = kv.Key; break; }
            }
            return e;
        }

        const int HandsUpTask = 0;   // CTaskHandsUp in the game's task list

        internal static EntityAction ActionOf(int h, out uint scenario)
        {
            scenario = 0;
            if (PED.IS_PED_HOGTIED(h)) return EntityAction.Hogtied;
            if (PED.IS_PED_LASSOED(h)) return EntityAction.Lassoed;
            if (PED.IS_PED_INCAPACITATED(h)) return EntityAction.KnockedOut;
            if (PED.GET_PED_IS_BEING_GRAPPLED(h)) return EntityAction.Grappled;
            if (PED.IS_PED_RAGDOLL(h) || TASK.IS_PED_IN_WRITHE(h) || PED.IS_PED_PRONE(h)) return EntityAction.Ragdoll;
            if (PED._IS_PED_COWERING(h)) return EntityAction.Cower;
            if (TASK.GET_IS_TASK_ACTIVE(h, HandsUpTask)) return EntityAction.HandsUp;
            if (!PED.IS_PED_USING_ANY_SCENARIO(h)) return EntityAction.None;
            // Benches, rails and counters are scenario points; the rest run in place.
            scenario = (uint)TASK._GET_SCENARIO_POINT_TYPE_PED_IS_USING(h);
            if (scenario == 0) scenario = PED._GET_ACTIVE_DYNAMIC_SCENARIO(h);
            return scenario != 0 ? EntityAction.Scenario : EntityAction.None;
        }

        VehicleState DescribeVehicle(int v)
        {
            uint model = ENTITY.GET_ENTITY_MODEL(v);
            var rot = ENTITY.GET_ENTITY_ROTATION(v, 2);
            var s = new VehicleState
            {
                Id = _ids.IdFor(v, _idNow),
                Model = model,
                Position = CoopScript.ToNet(Peds.Position(v)),
                Rotation = new Vec3(rot.X, rot.Y, rot.Z),
                Velocity = CoopScript.ToNet(ENTITY.GET_ENTITY_VELOCITY(v, 0)),
            };
            int max = Math.Max(1, ENTITY.GET_ENTITY_MAX_HEALTH(v, false));
            s.HealthPct = (byte)Math.Max(0, Math.Min(100, ENTITY.GET_ENTITY_HEALTH(v) * 100 / max));
            if (VEHICLE.IS_DRAFT_VEHICLE(v)) s.Flags |= VehicleFlags.Draft;
            if (MAP._DOES_ENTITY_HAVE_BLIP(v)) s.Flags |= VehicleFlags.Blipped;
            if (VEHICLE.IS_THIS_MODEL_A_BOAT(model)) s.Flags |= VehicleFlags.Boat;
            if (ENTITY.IS_ENTITY_DEAD(v) || !VEHICLE.IS_VEHICLE_DRIVEABLE(v, false, false)) s.Flags |= VehicleFlags.Destroyed;
            return s;
        }

        // Trains near the players, as configuration + engine position + speed.
        List<TrainState> DescribeTrains(List<int> vehicles, IList<Vec3> points)
        {
            var trainParts = vehicles.Where(v => Peds.Exists(v) && VEHICLE.IS_THIS_MODEL_A_TRAIN(ENTITY.GET_ENTITY_MODEL(v))).ToList();
            if (trainParts.Count == 0) return new List<TrainState>();
            var carriagesOf = new Dictionary<int, List<int>>();
            var isCarriage = new HashSet<int>();
            foreach (int v in trainParts)
            {
                int n = VEHICLE._GET_TRAIN_CARRIAGE_TRAILER_NUMBER(v);
                var list = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    int c = VEHICLE.GET_TRAIN_CARRIAGE(v, i);
                    if (c != 0 && c != v) { list.Add(c); isCarriage.Add(c); }
                }
                carriagesOf[v] = list;
            }
            var result = new List<TrainState>();
            foreach (int gone in _trainCars.Keys.Where(e => !carriagesOf.ContainsKey(e)).ToList()) _trainCars.Remove(gone);
            foreach (int engine in trainParts.Where(v => !isCarriage.Contains(v))
                         .OrderBy(v => points.Min(p => Vec3.Distance(CoopScript.ToNet(Peds.Position(v)), p)))
                         .Take(WorldSnapshot.MaxTrains))
            {
                var models = carriagesOf[engine].Select(c => ENTITY.GET_ENTITY_MODEL(c)).ToList();
                string key = string.Join(",", models);
                int tick = Environment.TickCount;
                _trainCars.TryGetValue(engine, out var tc);
                if (key != tc.sent)
                {
                    if (key != tc.waiting) { tc.waiting = key; tc.since = tick; }
                    else if (unchecked(tick - tc.since) >= TrainSettleMs) { tc.sent = key; tc.config = TrainConfigs.For(engine, models); }
                    _trainCars[engine] = tc;
                }
                uint config = tc.config;   // the settled list's (until then nothing, or the one sent before)
                if (config == 0) continue;
                var vel = ENTITY.GET_ENTITY_VELOCITY(engine, 0);
                var fwd = ENTITY.GET_ENTITY_FORWARD_VECTOR(engine);
                result.Add(new TrainState
                {
                    Id = _ids.IdFor(engine, _idNow),
                    Config = config,
                    Position = CoopScript.ToNet(Peds.Position(engine)),
                    Speed = vel.X * fwd.X + vel.Y * fwd.Y + vel.Z * fwd.Z,
                    Direction = VEHICLE._GET_TRAIN_DIRECTION(engine),
                    Cars = (byte)System.Math.Min(255, models.Count),
                });
                _trainIds.Add(engine);
            }
            return result;
        }

        // Our id for a vehicle (ours to send: a player is in it), for the state
        // we broadcast, and the real vehicle behind an id a follower reports.
        public ushort IdForVehicle(int vehicle) => vehicle == 0 ? (ushort)0 : _ids.IdFor(vehicle, _idNow);
        public int VehicleHandle(ushort id) => id == 0 ? 0 : _ids.HandleFor(id);
        public int PedOf(ushort id) => id == 0 ? 0 : _ids.HandleFor(id);
        /// <summary>The id an entity we send goes by, or 0 when we don't send it.</summary>
        public ushort IdOf(int handle) => _ids.TryGet(handle, out var id) ? id : (ushort)0;

        internal static bool IsHostile(int h, int meH, IEnumerable<Puppet> puppets) =>
            PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, meH) == 5   // 5 = hate
            || PED.IS_PED_IN_COMBAT(h, meH)
            || puppets.Any(p => Peds.Exists(p.Handle) && PED.IS_PED_IN_COMBAT(h, p.Handle));

        // Shared with enRage's co-op patch: which weapon a partner's last hit on
        // an NPC came from (its damage event can't tell for relayed hits).
        static Dictionary<int, uint> HitWeapons
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData("rdr2coop.hitWeapons") is Dictionary<int, uint> d))
                    AppDomain.CurrentDomain.SetData("rdr2coop.hitWeapons", d = new Dictionary<int, uint>());
                if (d.Count > 512) d.Clear();
                return d;
            }
        }

        // A hit another player landed on one of our NPCs. Their puppet here is
        // credited, so the NPC (and enRage) blame them, not us.
        // An NPC near us fighting us right now (the host's down state: when the fight's over). Every 500 ms at most.
        bool _combat;
        long _combatAt = -1000;
        public bool CombatNear(RDR2.Math.Vector3 at, float radius, long now)
        {
            if (now - _combatAt < 500) return _combat;
            _combatAt = now;
            int me = PLAYER.PLAYER_PED_ID();
            _combat = EntityScan.Peds(new[] { at }, radius).Any(h => Peds.Exists(h) && !PED.IS_PED_A_PLAYER(h) && !ENTITY.IS_ENTITY_DEAD(h) && PED.IS_PED_IN_COMBAT(h, me));
            return _combat;
        }

        public void ApplyHit(Hit hit, Puppet shooter)
        {
            int ped = _ids.HandleFor(hit.EntityId);
            if (ped == 0 || !Peds.Exists(ped))
            {
                if (_goneHits.Count > 256) _goneHits.Clear();
                if (_goneHits.Add(hit.EntityId))
                    CoopScript.Log($"guest hit dropped: entity {hit.EntityId} is not in this world");
                return;
            }
            if (ENTITY.IS_ENTITY_DEAD(ped)) return;
            if (ped == (Game.Player.ActiveHorse?.Handle ?? 0)) return;   // never our own horse
            if (ShopStaff.Is(ped)) return;   // the clerk's own script: damaging them closed the gunsmith
            int damage = hit.Bone == Hit.HeadBone ? Math.Max((int)hit.Damage, 1000) : hit.Damage;
            int me = Game.Player.Character.Handle;
            int inflictor = shooter?.Handle ?? 0;
            if (MissionProbe.StoryMission || MissionRoles.Known(ped))   // stranger missions and encounters the map knows too
            {
                bool hostile = IsHostile(ped, me, shooter != null ? new[] { shooter } : new Puppet[0]);
                bool ally = MissionAlly(ped, me, hostile, out int rel);
                bool credit = MissionCombat.CreditHost(hostile, MissionRoles.Side(ped), hit.Damage == Hit.Kill);
                LogMissionHit(ped, rel, hostile, ally, credit);
                if (ally) return;
                // Missions check "killed by the player" on named enemies. A mapped
                // enemy, a ped already in the fight, or a blow that killed the copy
                // is the host's. A quiet unmapped guard stays the guest's: crediting
                // the host before the fight starts fails a stealth mission.
                if (credit) inflictor = me;
            }
            HitWeapons[ped] = hit.Weapon;   // enRage's damage event has no weapon for script damage
            bool fists = BrawlStrike.Fists(hit.Weapon, Unarmed);
            // The knife, the punch, or the bullet's own flinch. A ragdoll here
            // was cancelling that scene.
            int scene = Reactions.Play(ped, inflictor, hit.Damage, hit.Bone, hit.Weapon);
            if (fists) AUDIO.PLAY_PAIN(ped, 8, 1f, false, false);
            bool meleeScene = scene >= Reactions.MeleeMs;
            PED.APPLY_DAMAGE_TO_PED(ped, meleeScene ? System.Math.Min(damage, 80) : damage, 0, hit.Bone, inflictor);
            bool person = PED.IS_PED_HUMAN(ped);
            if (hit.Damage == Hit.Kill)
            {
                // The knife scene is left to play. The body drops once it has.
                if (meleeScene) Reactions.QueueKill(ped, inflictor);
                else ENTITY.SET_ENTITY_HEALTH(ped, 0, inflictor);
                if (person) Blood.Pool(ped);
            }
            else if (!person && fists && Peds.Exists(ped) && !ENTITY.IS_ENTITY_DEAD(ped) && Peds.Exists(inflictor))
            {
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
                TASK.TASK_COMBAT_PED(ped, inflictor, 0, 16);
            }
        }

        static uint _unarmed;
        static uint Unarmed
        {
            get
            {
                if (_unarmed == 0) _unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
                return _unarmed;
            }
        }

        // Hurting a story mission's ally (or an ally's horse) fails the mission for everyone, so a guest's hits on
        // allies are dropped, and their copies can't be hurt (EntityFlags.Protected). Only allies: mission enemies
        // often aren't "hostile" yet (no hate, not fighting the host), and guests' shots used to do nothing to them (bug #8).
        static bool MissionAlly(int ped, int me, bool hostile, out int rel)
        {
            rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(ped, me);
            var mapped = MissionRoles.Side(ped);   // the mission map, when it's sure (MissionRoles.cs)
            if (mapped != MissionRole.None) return mapped == MissionRole.Ally && !hostile;
            return !hostile && (rel < 2 || PED.IS_PED_GROUP_MEMBER(ped, PLAYER.GET_PLAYER_GROUP(PLAYER.PLAYER_ID()), false))
                   && (PED.IS_PED_HUMAN(ped) || PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(ped)));
        }

        // What happened to a guest's hit in a story mission, once per NPC and decision.
        readonly Dictionary<int, bool> _missionHitLogged = new Dictionary<int, bool>();
        readonly HashSet<int> _grappleSaid = new HashSet<int>();
        int _grapplePed;
        int _grappleMs;
        readonly HashSet<ushort> _goneHits = new HashSet<ushort>();
        void LogMissionHit(int ped, int rel, bool hostile, bool ally, bool credit)
        {
            if (_missionHitLogged.TryGetValue(ped, out bool was) && was == ally) return;
            if (_missionHitLogged.Count > 256) _missionHitLogged.Clear();
            _missionHitLogged[ped] = ally;
            CoopScript.Log($"mission: guest hit on {ENTITY.GET_ENTITY_MODEL(ped):X8} (relationship {rel}, hostile {hostile}, map {MissionRoles.Side(ped)}, mission entity {ENTITY.IS_ENTITY_A_MISSION_ENTITY(ped)}): " +
                           (ally ? "an ally, ignored" : credit ? "applied, credited to us (the host)" : "applied, credited to the guest"));
        }

        // A player just hurt one of our NPCs. The other screen's copy of that same body
        // gets the blood and, for a head shot, the HeadBleed round. Not on the log tick:
        // that tick does not take another native.
        void ShareWounds(ServerLink link, List<int> handles, List<EntityState> states, IDictionary<byte, Puppet> followers, int meH)
        {
            if (meH == 0 || followers.Count == 0) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            for (int i = 0; i < states.Count && i < handles.Count; i++)
            {
                int h = handles[i];
                if (!Peds.Exists(h) || !PED.IS_PED_HUMAN(h)) continue;
                if (!ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(h, meH, true, true)) continue;
                int bone = 0;
                unsafe { PED.GET_PED_LAST_DAMAGE_BONE(h, &bone); }
                ENTITY.CLEAR_ENTITY_LAST_DAMAGE_ENTITY(h);
                bool dead = ENTITY.IS_ENTITY_DEAD(h);
                short dmg = dead ? Hit.Kill : (short)(bone == Hit.HeadBone ? 80 : 24);
                uint weapon = Peds.CurrentWeapon(meH);
                foreach (var kv in followers)
                    link.SendHit(kv.Key, states[i].Id, dmg, bone, weapon);
            }
        }

        // The rope task only lands when the stand-in is next to the ped. Never the local player.
        static void Beside(int ped, int target)
        {
            if (ped == 0 || ped == PLAYER.PLAYER_PED_ID() || !Peds.Exists(ped) || !Peds.Exists(target)) return;
            var at = Peds.Position(target);
            if (Peds.Position(ped).DistanceTo(at) <= 2.4f) return;
            ENTITY.SET_ENTITY_COORDS(ped, new RDR2.Math.Vector3(at.X + 1.2f, at.Y, at.Z), false, false, false, false);
        }

        // A guest hogtied or lassoed their copy of one of our NPCs: the real one gets the same rope.
        public void ApplyAction(GuestAction a, Puppet actor)
        {
            bool held = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (a.Kind == ActionKind.Lasso)
            {
                if (held) return;
                int caught = _ids.HandleFor(a.EntityId);
                if (!Peds.Exists(caught) || ENTITY.IS_ENTITY_DEAD(caught) || PED.IS_PED_LASSOED(caught) || PED.IS_PED_HOGTIED(caught)) return;
                int who = actor != null && actor.Exists ? actor.Handle : 0;
                PED._SET_PED_CAN_BE_LASSOED(caught, true);
                PED.SET_PED_CAN_RAGDOLL(caught, true);
                if (!MissionProbe.StoryMission)
                    PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(caught, false);
                if (Peds.Exists(who))
                {
                    Beside(who, caught);
                    Peds.DrawLasso(who, LassoThrow.Lasso);
                    PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(who, false);
                    PED.SET_PED_KEEP_TASK(who, true);
                    TASK.TASK_LASSO_PED(who, caught);
                }
                CoopScript.Log($"lassoed {ENTITY.GET_ENTITY_MODEL(caught):X8} for a guest");
                return;
            }
            if (a.Kind != ActionKind.Hogtie && a.Kind != ActionKind.Knockout && a.Kind != ActionKind.Grapple) return;
            if (held && a.Kind == ActionKind.Hogtie) return;
            int ped = _ids.HandleFor(a.EntityId);
            if (!Peds.Exists(ped) || ENTITY.IS_ENTITY_DEAD(ped)) return;
            int me = Game.Player.Character.Handle;
            bool hostile = IsHostile(ped, me, actor != null ? new[] { actor } : new Puppet[0]);
            if ((MissionProbe.StoryMission || MissionRoles.Known(ped)) && MissionAlly(ped, me, hostile, out _))
            {
                // A liked stranger is not Lenny. A tackle on him used to die here
                // because his relationship is friendly. Only the mission's own
                // people, and the posse, stay out of a grapple.
                bool gang = MissionRoles.Side(ped) == MissionRole.Ally
                    || PED.IS_PED_GROUP_MEMBER(ped, PLAYER.GET_PLAYER_GROUP(PLAYER.PLAYER_ID()), false);
                if (a.Kind == ActionKind.Hogtie || gang)
                {
                    CoopScript.Log($"mission: ignored a guest {a.Kind} on ally {ENTITY.GET_ENTITY_MODEL(ped):X8}");
                    return;
                }
            }
            // In a story mission only enemies and people on the run: tying up an
            // ally fails it for everyone. Knockouts and grapples use the same ally rule above.
            if (a.Kind == ActionKind.Hogtie)
            {
                if (PED.IS_PED_HOGTIED(ped)) return;
                if (MissionProbe.StoryMission && !PED.IS_PED_FLEEING(ped) && !hostile
                    && MissionRoles.Side(ped) != MissionRole.Enemy)
                {
                    CoopScript.Log($"mission: ignored a guest hogtie on non-hostile {ENTITY.GET_ENTITY_MODEL(ped):X8}");
                    return;
                }
                PED._SET_PED_CAN_BE_LASSOED(ped, true);
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
                int tier = actor != null && actor.Exists ? actor.Handle : 0;
                if (Peds.Exists(tier))
                {
                    Beside(tier, ped);
                    Peds.DrawLasso(tier, LassoThrow.Lasso);
                    PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(tier, false);
                    PED.SET_PED_KEEP_TASK(tier, true);
                    TASK.TASK_HOGTIEABLE(ped);
                    TASK.TASK_HOGTIE_TARGET_PED(tier, ped);
                }
                if (!PED.IS_PED_HOGTIED(ped) && !PED.IS_PED_BEING_HOGTIED(ped))
                    TASK.TASK_KNOCKED_OUT_AND_HOGTIED(ped, 0f, 1);
                CoopScript.Log($"hogtied {ENTITY.GET_ENTITY_MODEL(ped):X8} for a guest");
                return;
            }
            if (a.Kind == ActionKind.Knockout)
            {
                TASK.TASK_KNOCKED_OUT(ped, 0f, false);
                CoopScript.Log($"mission combat: knocked out {ENTITY.GET_ENTITY_MODEL(ped):X8} for a guest");
                return;
            }
            int grappler = actor != null && actor.Exists ? actor.Handle : 0;
            PED.SET_PED_CAN_RAGDOLL(ped, true);
            if (Peds.Exists(grappler))
            {
                var pedAt = ENTITY.GET_ENTITY_COORDS(ped, true, false);
                if (Peds.Position(grappler).DistanceTo(pedAt) > 2.5f)
                    ENTITY.SET_ENTITY_COORDS(grappler, pedAt.X, pedAt.Y, pedAt.Z, false, false, false, false);
                bool hold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene;
                if (!hold) TASK.CLEAR_PED_TASKS_IMMEDIATELY(ped, false, true);
                TASK.TASK_PUT_PED_DIRECTLY_INTO_GRAPPLE(grappler, ped, MISC.GET_HASH_KEY("AR_GRAPPLE_FRONT_FROM_FRONT"), 0.2f, 0f, false, 0);
                _grapplePed = ped;
                _grappleMs = Environment.TickCount;
            }
            else PED.SET_PED_TO_RAGDOLL(ped, 2200, 2200, 0, false, false, null);
            if (_grappleSaid.Count > 256) _grappleSaid.Clear();
            if (_grappleSaid.Add(ped))
                CoopScript.Log($"mission combat: grapple on {ENTITY.GET_ENTITY_MODEL(ped):X8} for a guest");
        }

        // Stealth: our mission's scripts only watch for us, so when one of our
        // unfriendly NPCs has a guest in plain sight for a second, it goes for
        // them, which the mission sees as being found out.
        const float SpotRange = 40f;
        const int SpotAfterMs = 1000;
        readonly Dictionary<int, long> _seeingSince = new Dictionary<int, long>();
        long _lastWatchMs, _lastWatchLog;

        void WatchForGuests(IEnumerable<Puppet> guests, long now)
        {
            if (now - _lastWatchMs < 250) return;
            _lastWatchMs = now;
            int me = Game.Player.Character.Handle;
            var ps = guests.Where(p => p.Exists).ToList();
            foreach (int h in _tracked)
            {
                if (!Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) { _seeingSince.Remove(h); continue; }
                int rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me);
                Puppet seen = null;
                foreach (var p in ps)
                {
                    if (Peds.Position(h).DistanceTo(p.Position) > SpotRange) continue;
                    if (PED.IS_PED_IN_COMBAT(h, 0))
                    {
                        // Already on Arthur. Register the guest as well, so the
                        // task the mission gave is not replaced and the guest is in it.
                        PED.REGISTER_TARGET(h, p.Handle, true);
                        if (now - _lastWatchLog > 5000)
                        {
                            _lastWatchLog = now;
                            CoopScript.Log($"mission fight: {ENTITY.GET_ENTITY_MODEL(h):X8} also targets the guest");
                        }
                        seen = p;
                        break;
                    }
                    if (PED.IS_TARGET_PED_IN_PERCEPTION_AREA(h, p.Handle, -1f, -1f, -1f, -1f)
                        && ENTITY.HAS_ENTITY_CLEAR_LOS_TO_ENTITY(h, p.Handle, 17)
                        && PED.CAN_PED_SEE_ENTITY(h, p.Handle, true, false) == 1) { seen = p; break; }
                }
                if (seen == null) { _seeingSince.Remove(h); continue; }
                if (PED.IS_PED_IN_COMBAT(h, 0)) { _seeingSince.Remove(h); continue; }
                if (rel < 4)   // 4 dislike, 5 hate: only those raise the alarm
                {
                    if (now - _lastWatchLog > 5000) { _lastWatchLog = now; CoopScript.Log($"stealth: {ENTITY.GET_ENTITY_MODEL(h):X8} sees a guest but its relationship to us is {rel}: ignored"); }
                    continue;
                }
                if (!_seeingSince.TryGetValue(h, out long since)) { _seeingSince[h] = now; continue; }
                if (now - since < SpotAfterMs) continue;
                _seeingSince.Remove(h);
                TASK.TASK_COMBAT_PED(h, seen.Handle, 0, 16);
                CoopScript.Log($"stealth: {ENTITY.GET_ENTITY_MODEL(h):X8} spotted a guest");
            }
        }
    }
}
