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
        int _myHorse, _lastMount;
        HashSet<int> _vehicles = new HashSet<int>();
        long _lastCountLogMs;
        readonly List<int> _trainIds = new List<int>();   // engines sent last round, kept in the id map
        // Per engine: the carriage list sent (its config) and a new one waiting to hold still. A train's carriages
        // appear over a few frames: sending each in-between list made a guest's game build the train again each
        // time, and the first copy sometimes stayed as a second train (30 Oct: "train dupe glitch").
        readonly Dictionary<int, (string sent, uint config, string waiting, int since)> _trainCars = new Dictionary<int, (string, uint, string, int)>();
        // Carriage handle -> engine handle and which car (0 = the engine, 1 = the first carriage).
        readonly Dictionary<int, (int engine, int car)> _onTrain = new Dictionary<int, (int, int)>();
        bool _holdTold;
        List<EntityState> _heldPeople = new List<EntityState>();
        const int TrainSettleMs = 1500;
        const float TrainJoinMetres = 150f;
        // Shots are counted every frame: IS_PED_SHOOTING is true only around
        // the frame a bullet leaves, which 20 Hz snapshots would mostly miss.
        List<int> _tracked = new List<int>();
        readonly Dictionary<int, byte> _shots = new Dictionary<int, byte>();
        readonly Dictionary<int, long> _lastShotMs = new Dictionary<int, long>();
        readonly HashSet<int> _wasShooting = new HashSet<int>();

        // Migration (bubbles, [Gameplay] EntityMigration): ambient people on loan to a follower,
        // and which of our ids went to whom with which id of theirs (hits on those forward).
        readonly LawRoster _guestLaw = new LawRoster();
        uint _lawSeq;
        long _lawSendMs = -1000, _lawLogMs;
        bool _lawSent;
        readonly MigrationTable _migration = new MigrationTable();
        readonly Dictionary<ushort, (byte guest, ushort gid)> _migratedTo = new Dictionary<ushort, (byte, ushort)>();
        ServerLink _link;

        public OwnedWorld(int hz) { _intervalMs = 1000 / Math.Max(1, hz); }

        // The owned-area line just logged. That tick does not read a name or share a wound.
        public bool LoggedThisTick { get; private set; }

        /// <summary>Bubbles: what our mirrors of other games made (copies, their wagons, stand-in drivers, trains),
        /// set each tick. Never ours to send (it would echo back to its owner), never deleted as a stray copy.</summary>
        public static readonly HashSet<int> Skip = new HashSet<int>();
        // Mission companions a guest is driving, and any ped posse combat must leave on its script task.
        public static readonly HashSet<int> CompanionSkip = new HashSet<int>();

        // The next tick sends at once, so a posse job's new actors are not held for the scan interval.
        public void ForceNext() { _lastSendMs = 0; }

        // followers: the players showing our area, with their puppets here; everyone: every player's puppet here.
        long _idNow;

        public void Tick(ServerLink link, IDictionary<byte, Puppet> followers, IEnumerable<Puppet> everyone, IList<Vec3> followerPositions, long now)
        {
            LoggedThisTick = false;
            _idNow = now;
            _link = link;
            // A story cutscene owns these people. Scanning them, and deleting one the scene just made, closed the host
            // a second into SAL1_INT (the Valentine saloon, someone talking to Arthur). The guest is playing that scene.
            if (MissionProbe.InMissionScene || MissionProbe.HostQuiet
                || MissionProbe.SceneSettling || MissionProbe.ReleaseTick)
            {
                if (MissionProbe.InMissionScene) _tracked.Clear();
                return;
            }
            // A checkpoint hold used to stop the whole scan. Pouring Forth Oil moves
            // the checkpoint as the train is boarded, and the guest kept the oil wagon
            // and never saw the train (9:07 PM). The train, and once the first twenty
            // seconds have passed, the people on it, still go out. Deletes, clothes and
            // sight checks stay off: those are what closed her.
            if (MissionProbe.RestartHold || MissionProbe.EntityHold)
            {
                HoldMission(link, followers, everyone, followerPositions, now);
                return;
            }
            CoopScript.Trace("owned: shots");
            CountShots(now);
            CoopScript.Trace("owned: stealth");
            // Asking whether a mission ped can see a guest, the moment a story scene
            // lets them go, closed the host. Sean was the last line after MUD3B_INT
            // (8:53 PM); the next ped's sight check was the access violation. The
            // wagon still streams. Sight waits out the same twenty seconds as a new weapon.
            if (MissionProbe.StoryMission && !MissionProbe.WeaponQuiet) WatchForGuests(followers.Values, now);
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

            var focus = new List<Vec3>();
            try
            {
                if (!MissionProbe.QuietNatives && !MissionProbe.WeaponQuiet
                    && (PLAYER.IS_PLAYER_FREE_AIMING(PLAYER.PLAYER_ID()) || PED.IS_PED_SHOOTING(meH)))
                {
                    var look = Aim.Along(CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_COORD()), CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_ROT(2)), 90f);
                    if (Vec3.Distance(look, CoopScript.ToNet(me.Position)) > 8f) focus.Add(look);
                }
            }
            catch (Exception) { }
            var scanAt = followerPositions.Concat(focus).Select(CoopScript.ToGame).Concat(new[] { me.Position }).ToList();
            var candidates = new List<Candidate>();
            foreach (int h in EntityScan.Peds(scanAt, EntitySelector.Radius))
            {
                if (skip.Contains(h) || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                if (Skip.Contains(h) || CompanionSkip.Contains(h) || PosseBountyCarry.IsRetained(h)) continue;   // a linked copy, a guest's companion, or a bounty this player is carrying
                if (MirrorWorld.IsCopyGroup(h)) { Peds.Delete(h); continue; }   // a leftover copy (live ones are in Skip, above) is not one of our NPCs: never sent, removed
                // Harnessed draft horses come with the copy of their wagon.
                if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                // A card table's players stay in our game (each game seats its own; copies would sit on theirs), unless they fight.
                if (TableGames.CardPlayer(h) && !PED.IS_PED_IN_COMBAT(h, 0)) continue;
                if (ShopStaff.Is(h)) continue;   // each game keeps its own clerk; a copy cannot open the shop
                bool fighting = IsHostile(h, meH, followers.Values);
                bool dead = ENTITY.IS_ENTITY_DEAD(h);
                // A story mission keeps its own law. In free roam, a lawman the game
                // has already marked, or one already fighting a player, is sent before
                // the town so the other screen gets that same rider. No new ped is made
                // here: this is the same stream every other NPC uses.
                bool law = false;
                if (!MissionProbe.StoryMission && !dead && LawSync.IsLawman(h))
                {
                    bool marked = false;
                    try { marked = MAP._DOES_ENTITY_HAVE_BLIP(h); } catch (Exception) { }
                    law = fighting || marked;
                }
                candidates.Add(new Candidate
                {
                    Handle = h,
                    Position = CoopScript.ToNet(Peds.Position(h)),
                    MountHandle = PED.IS_PED_ON_MOUNT(h) ? PED.GET_MOUNT(h) : 0,
                    Dead = dead,
                    Hostile = MissionCombat.CanFight(fighting, MissionRoles.Side(h), MissionProbe.StoryMission,
                        PED.IS_PED_HUMAN(h) && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h), PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, meH) >= 4),
                    Law = law,
                    Key = MissionCombat.SendFirst(MissionProbe.StoryMission, MissionRoles.Known(h),
                        PED.IS_PED_HUMAN(h) && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h), Cutscenes.HostParts.Contains(h), fighting,
                        !PED.IS_PED_HUMAN(h) && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h))
                        || EnrageDetail.Tagged(h),
                });
            }

            var points = new List<Vec3>(followerPositions) { CoopScript.ToNet(me.Position) };
            points.AddRange(focus);
            // Bubbles: every linked game sends its own world, so each sends less the more there are (all of it to one, half to three).
            var picked = EntitySelector.Pick(candidates, points, MirrorWorld.Bubbles ? WorldSnapshot.MaxEntities * 2 / (followers.Count + 1) : WorldSnapshot.MaxEntities);
            // Migration (bubbles, [Gameplay] EntityMigration): an ambient person a follower brawls with is
            // granted to them; out on loan, it leaves our stream (the holder's world carries it).
            if (MirrorWorld.Bubbles && Sync.EntityMigration && followers.Count > 0)
                picked = MigrationTick(link, picked, candidates, followers, now);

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

            var trains = DescribeTrains(allVehicles, points, now);   // first: whoever sits in an engine rides in its copy
            int striking = 0;
            if (meH != 0 && (PED.IS_PED_IN_MELEE_COMBAT(meH) || PED.IS_PED_PERFORMING_MELEE_ACTION(meH, 1, 0)))
                striking = PED.GET_MELEE_TARGET_FOR_PED(meH);
            var list = new List<EntityState>(picked.Count);
            foreach (int h in picked) list.Add(Describe(h, byHandle[h], meH, link.MyId, followers, now, striking));
            var vehicles = pickedVehicles.Select(v => DescribeVehicle(v, now)).ToList();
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
            link.SendWorld(new WorldSnapshot { Seq = ++_seq, Entities = list, Vehicles = vehicles, Trains = trains });
            if (LoggedThisTick) return;
            SendLooks(link, picked, list, followers.Count, now);
            ShareWounds(link, picked, list, followers, meH);
            SendNames(link, picked, list, now);
        }

        // One migration round: lapse stale grants, keep loans out of the stream, maybe grant one.
        // The granted entity KEEPS streaming until the Taken arrives (Net/Migration.cs: the follower's
        // copy of it is what its OnGrant promotes).
        List<int> MigrationTick(ServerLink link, List<int> picked, List<Candidate> candidates, IDictionary<byte, Puppet> followers, long now)
        {
            foreach (var id in _migration.Expired(now)) CoopScript.Log($"migration: the grant of {id} was never answered: stays ours");
            picked = picked.Where(h => !(_ids.TryGet(h, out var oid) && _migration.IsOut(oid))).ToList();
            var byHandle = new Dictionary<int, Candidate>();
            foreach (var c in candidates) byHandle[c.Handle] = c;
            var migratable = new List<KeyValuePair<ushort, Vec3>>();
            foreach (int h in picked)
            {
                if (!_ids.TryGet(h, out var id)) continue;   // never streamed: no id to grant yet (next round)
                var c = byHandle[h];
                if (!Migration.Migratable(PED.IS_PED_HUMAN(h), c.Dead, c.MountHandle != 0 || Peds.VehicleOf(h) != 0,
                                          ENTITY.IS_ENTITY_A_MISSION_ENTITY(h) || MissionRoles.Known(h))) continue;
                migratable.Add(new KeyValuePair<ushort, Vec3>(id, c.Position));
            }
            if (migratable.Count == 0) return picked;
            var fpos = new Dictionary<byte, Vec3>();
            foreach (var kv in followers) if (kv.Value.Exists) fpos[kv.Key] = CoopScript.ToNet(kv.Value.Position);
            var grant = _migration.Evaluate(migratable, fpos, CoopScript.ToNet(Game.Player.Character.Position), now);
            if (grant == null) return picked;
            int ped = _ids.HandleFor(grant.Value.id);
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, true, true);   // the ambient manager mustn't reclaim it while it's out
            link.SendAction(grant.Value.guest, ActionKind.Grant, grant.Value.id);
            CoopScript.Log($"migration: granted {grant.Value.id} ({ENTITY.GET_ENTITY_MODEL(ped):X8}) to {link.NameOf(grant.Value.guest)}");
            return picked;
        }

        // Our id for a ped we stream or are about to (a migration Taken answer), assigning one if new.
        public ushort IdForPed(int handle, long now) => _ids.IdFor(handle, now);

        // The holder answered our grant: its stream carries the entity under Extra from now on.
        // Returns our real ped's handle for the caller to bind (0: we don't have it any more).
        public int OnTaken(byte from, GuestAction a, long now)
        {
            int ped = _ids.HandleFor(a.EntityId);
            if (ped == 0) return 0;
            _migration.Taken(a.EntityId, from, now);
            _migratedTo[a.EntityId] = (from, a.Extra);
            CoopScript.Log($"migration: {a.EntityId} taken by {from} (their id {a.Extra})");
            return ped;
        }

        // The holder lets go: ours again (the graveyard kept its id, so the stream resumes unchanged).
        // Returns the holder's id for it, for the caller to unbind in the holder's mirror world.
        public ushort OnReturn(byte from, GuestAction a, long now)
        {
            _migration.Returned(a.EntityId, now);
            ushort gid = _migratedTo.TryGetValue(a.EntityId, out var m) ? m.gid : (ushort)0;
            _migratedTo.Remove(a.EntityId);
            CoopScript.Log($"migration: {a.EntityId} returned by {from}");
            return gid;
        }

        // A follower left or went silent: its loans end (its mirror's Clear hands the peds back).
        public void DropGuest(byte guest, long now)
        {
            foreach (var id in _migration.DropGuest(guest, now)) _migratedTo.Remove(id);
        }

        // Session over: no loans, no cooldowns (the mirrors' Clear handed any real peds back).
        public void Clear()
        {
            _migration.Clear();
            _migratedTo.Clear();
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
            int veh = Peds.VehicleOf(h);
            if (veh != 0 && Sync.Trains && _onTrain.TryGetValue(veh, out var on))
            {
                sbyte seat = on.car > 0 ? (sbyte)on.car : Peds.SeatOf(veh, h);
                if (seat != sbyte.MinValue)
                {
                    e.VehicleId = _ids.IdFor(on.engine, now);
                    e.Seat = seat;
                }
            }
            else if (veh != 0 && _vehicles.Contains(veh))
            {
                sbyte seat = Peds.SeatOf(veh, h);
                if (seat != sbyte.MinValue)
                {
                    e.VehicleId = _ids.IdFor(veh, now);
                    e.Seat = seat;
                    // The guest copy is put in this seat. The owner's ped is in the seat
                    // data and still standing: put the sit on them too. Every wagon, every mission.
                    // Not in the twenty seconds after a story scene: the mission is seating
                    // them itself (the oil wagon after MUD3B_INT), and a second sit closed her.
                    if ((MissionProbe.StoryMission || MissionRoles.Known(h)) && !MissionProbe.WeaponQuiet
                        && !PED.IS_PED_SITTING_IN_VEHICLE(h, veh))
                        Peds.SeatPose(h, veh, seat);
                }
            }

            // Who it fights (players only): for animals too, so a wolf's attack shows (v15).
            if (!c.Dead)
            {
                if (PED.IS_PED_IN_COMBAT(h, meH)) e.Aim = myId;
                foreach (var kv in followers)
                    if (Peds.Exists(kv.Value.Handle) && PED.IS_PED_IN_COMBAT(h, kv.Value.Handle)) { e.Aim = kv.Key; break; }
                // A lawman already after a player, with nobody named this frame: the copy
                // still fights the player whose game has them. A town sheriff with only a
                // badge blip is not Hostile, so this does not send him.
                if (c.Law && c.Hostile && e.Aim == 0) e.Aim = myId;
            }
            if (!c.Dead && PED.IS_PED_HUMAN(h))
            {
                e.Weapon = Peds.CurrentWeapon(h);
                e.Shots = _shots.TryGetValue(h, out var shots) ? shots : (byte)0;
                if (_lastShotMs.TryGetValue(h, out var last) && now - last < 1000) e.Flags |= EntityFlags.Shooting;
            }

            if (c.Dead) { }
            else if (Sync.Lasso && PED.IS_PED_LASSOED(h) && !PED.IS_PED_HOGTIED(h))
            {
                // On someone's rope: who holds it (a player id, 255 = an NPC), so the copies
                // can be roped by the same player's stand-in there.
                e.Action = EntityAction.Lassoed;
                e.Lassoer = LassoerId(PED._GET_LASSOER_OF_PED(h), meH, myId, followers);
            }
            else
            {
                e.Action = ActionOf(h, out e.Scenario);
                // Brawling with a player, bare-handed or with a melee weapon (a gun fights by aiming
                // and shots): the copy brawls with the same player in every game (v15).
                if (e.Action == EntityAction.None && Sync.Brawling && e.Aim != 0
                    && (e.Flags & EntityFlags.Shooting) == 0 && PED.IS_PED_IN_MELEE_COMBAT(h)
                    && (e.Weapon == 0 || e.Weapon == MISC.GET_HASH_KEY("WEAPON_UNARMED")
                        || WEAPON.IS_WEAPON_MELEE_WEAPON(e.Weapon) || WEAPON._IS_WEAPON_KNIFE(e.Weapon)))
                    e.Action = EntityAction.Fighting;
            }
            if (!c.Dead && (e.Flags & EntityFlags.Fleeing) != 0
                && (e.Action == EntityAction.Scenario || e.Action == EntityAction.Cower
                    || e.Action == EntityAction.Scripted || e.Action == EntityAction.Crouching))
            {
                e.Action = EntityAction.None;
                e.Lassoer = 0;
            }
            else if (!c.Dead && e.Action == EntityAction.Scripted && e.Scenario != 0)
            {
                try { e.Lassoer = MoveNets.StateIndex(TASK.GET_TASK_MOVE_NETWORK_STATE(h)); }
                catch { }
            }
            else if (!c.Dead && e.Action == EntityAction.InCover)
                e.Lassoer = PED.IS_PED_IN_COVER_FACING_LEFT(h) ? (byte)1 : (byte)0;
            else if (!c.Dead && e.Action == EntityAction.Climbing && PED._IS_PED_CLIMBING_LADDER(h))
                e.Lassoer = 1;

            return e;
        }

        // Which player holds this rope (their puppet's handle), 255 for an NPC, 0 for nobody we know.
        static byte LassoerId(int holder, int meH, byte myId, IDictionary<byte, Puppet> followers)
        {
            if (holder == 0) return 0;
            if (holder == meH) return myId;
            foreach (var kv in followers)
                if (kv.Value.Handle == holder || kv.Value.HorseHandle == holder) return kv.Key;
            return 255;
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
            if (PED.IS_PED_RELOADING(h)) return EntityAction.Reloading;
            if (PED.IS_PED_IN_COVER(h, false, false) || PED.IS_PED_GOING_INTO_COVER(h)) return EntityAction.InCover;
            if (PED.IS_PED_CLIMBING(h) || PED.IS_PED_VAULTING(h) || PED._IS_PED_CLIMBING_LADDER(h)) return EntityAction.Climbing;
            if (PED.IS_PED_SWIMMING(h) || PED.IS_PED_SWIMMING_UNDER_WATER(h)) return EntityAction.Swimming;
            if (PED.IS_PED_JUMPING(h) || PED.IS_PED_DIVING(h)) return EntityAction.Jumping;
            if (PED.IS_PED_USING_ANY_SCENARIO(h))
            {
                // Benches, rails and counters are scenario points; the rest run in place.
                // A scenario with no hash still counts: the copy stays on the mark instead of walking.
                scenario = (uint)TASK._GET_SCENARIO_POINT_TYPE_PED_IS_USING(h);
                if (scenario == 0) scenario = PED._GET_ACTIVE_DYNAMIC_SCENARIO(h);
                return EntityAction.Scenario;
            }
            try
            {
                if (TASK.IS_TASK_MOVE_NETWORK_ACTIVE(h))
                {
                    uint id = TASK._GET_TASK_MOVE_NETWORK_ID(h);
                    if (MoveNets.IsPerformance(id)) { scenario = id; return EntityAction.Scripted; }
                }
            }
            catch { }
            try
            {
                if (Peds.VehicleOf(h) == 0 && ENTITY._IS_ENTITY_FROZEN(h)) return EntityAction.Scripted;
            }
            catch { }
            if (ScriptClip(h)) return EntityAction.Scripted;
            if (PED.GET_PED_CROUCH_MOVEMENT(h) && !TASK.IS_PED_RUNNING(h) && !TASK.IS_PED_SPRINTING(h))
                return EntityAction.Crouching;
            return EntityAction.None;
        }

        static uint _playAnim, _playAdv, _syncScene;

        // A scripted clip the game will not name back. The copy is held on the owner's mark
        // (EntityAction.Scripted with no network hash) instead of being given a new walk.
        static bool ScriptClip(int h)
        {
            if (_playAnim == 0)
            {
                _playAnim = MISC.GET_HASH_KEY("SCRIPT_TASK_PLAY_ANIM");
                _playAdv = MISC.GET_HASH_KEY("SCRIPT_TASK_PLAY_ANIM_ADVANCED");
                _syncScene = MISC.GET_HASH_KEY("SCRIPT_TASK_SYNCHRONIZED_SCENE");
            }
            return TaskOn(h, _playAnim) || TaskOn(h, _playAdv) || TaskOn(h, _syncScene);
        }

        static bool TaskOn(int h, uint task)
        {
            try { return TASK.GET_SCRIPT_TASK_STATUS(h, task, false) == 1; }
            catch { return false; }
        }

        VehicleState DescribeVehicle(int v, long now)
        {
            uint model = ENTITY.GET_ENTITY_MODEL(v);
            var rot = ENTITY.GET_ENTITY_ROTATION(v, 2);
            var s = new VehicleState
            {
                Id = _ids.IdFor(v, now),
                Model = model,
                Position = CoopScript.ToNet(Peds.Position(v)),
                Rotation = new Vec3(rot.X, rot.Y, rot.Z),
                Velocity = CoopScript.ToNet(ENTITY.GET_ENTITY_VELOCITY(v, 0)),
            };
            int max = Math.Max(1, ENTITY.GET_ENTITY_MAX_HEALTH(v, false));
            int entityPct = Math.Max(0, Math.Min(100, ENTITY.GET_ENTITY_HEALTH(v) * 100 / max));
            float body = 1000f;
            try { body = VEHICLE.GET_VEHICLE_BODY_HEALTH(v); } catch (Exception) { body = 1000f; }
            s.HealthPct = CoachShare.Dent(entityPct, body, 1000f);
            if (VEHICLE.IS_DRAFT_VEHICLE(v)) s.Flags |= VehicleFlags.Draft;
            if (MAP._DOES_ENTITY_HAVE_BLIP(v)) s.Flags |= VehicleFlags.Blipped;
            if (VEHICLE.IS_THIS_MODEL_A_BOAT(model)) s.Flags |= VehicleFlags.Boat;
            if (ENTITY.IS_ENTITY_DEAD(v) || !VEHICLE.IS_VEHICLE_DRIVEABLE(v, false, false)) s.Flags |= VehicleFlags.Destroyed;
            return s;
        }

        // Trains near the players, as configuration + engine position + speed.
        // A flatcar the carriage list never attached still belongs to the nearest
        // engine, or to the other loose cars within reach: Pouring Forth Oil's
        // consist is that list, and "nothing close" used to drop it.
        List<TrainState> DescribeTrains(List<int> vehicles, IList<Vec3> points, long now)
        {
            _onTrain.Clear();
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
            var models = trainParts.Select(v => ENTITY.GET_ENTITY_MODEL(v)).ToList();
            var linked = trainParts.Select(v => isCarriage.Contains(v)).ToList();
            var at = trainParts.Select(v => CoopScript.ToNet(Peds.Position(v))).ToList();
            var groups = TrainMatch.Group(models, linked, at, TrainConfigs.EngineModels(), TrainJoinMetres);
            var result = new List<TrainState>();
            var alive = new HashSet<int>();
            foreach (var g in groups.OrderBy(g => points.Min(p => Vec3.Distance(at[g.anchor], p))).Take(WorldSnapshot.MaxTrains))
            {
                int engine = trainParts[g.anchor];
                alive.Add(engine);
                var cars = carriagesOf.TryGetValue(engine, out var listed) ? new List<int>(listed) : new List<int>();
                foreach (int extra in g.extra)
                {
                    int h = trainParts[extra];
                    if (!cars.Contains(h)) cars.Add(h);
                }
                var carModels = cars.Select(c => ENTITY.GET_ENTITY_MODEL(c)).ToList();
                bool mission = ENTITY.IS_ENTITY_A_MISSION_ENTITY(engine) || cars.Any(ENTITY.IS_ENTITY_A_MISSION_ENTITY);
                bool story = TrainMatch.WorthACopy(MissionProbe.StoryMission, 1 + cars.Count, mission);
                string key = string.Join(",", carModels);
                int tick = Environment.TickCount;
                _trainCars.TryGetValue(engine, out var tc);
                if (key != tc.sent)
                {
                    if (key != tc.waiting) { tc.waiting = key; tc.since = tick; }
                    else if (unchecked(tick - tc.since) >= TrainSettleMs) { tc.sent = key; tc.config = TrainConfigs.For(engine, carModels, story); }
                    _trainCars[engine] = tc;
                }
                uint config = tc.config;
                if (config == 0) continue;
                var vel = ENTITY.GET_ENTITY_VELOCITY(engine, 0);
                var fwd = ENTITY.GET_ENTITY_FORWARD_VECTOR(engine);
                result.Add(new TrainState
                {
                    Id = _ids.IdFor(engine, now),
                    Config = config,
                    Position = CoopScript.ToNet(Peds.Position(engine)),
                    Speed = vel.X * fwd.X + vel.Y * fwd.Y + vel.Z * fwd.Z,
                    Direction = VEHICLE._GET_TRAIN_DIRECTION(engine),
                    Cars = (byte)System.Math.Min(255, carModels.Count),
                });
                _trainIds.Add(engine);
                _onTrain[engine] = (engine, 0);
                for (int i = 0; i < cars.Count; i++) _onTrain[cars[i]] = (engine, i + 1);
            }
            foreach (int gone in _trainCars.Keys.Where(e => !alive.Contains(e)).ToList()) _trainCars.Remove(gone);
            return result;
        }

        // Checkpoint hold: the train and, after the first twenty seconds, the people
        // on it. No deletes, no clothes, no sight checks.
        void HoldMission(ServerLink link, IDictionary<byte, Puppet> followers, IEnumerable<Puppet> everyone, IList<Vec3> followerPositions, long now)
        {
            if (now - _lastSendMs < _intervalMs || followers.Count == 0) return;
            _lastSendMs = now;
            var me = Game.Player.Character;
            int meH = me.Handle;
            var scanAt = followerPositions.Select(CoopScript.ToGame).Concat(new[] { me.Position }).ToList();
            var points = new List<Vec3>(followerPositions) { CoopScript.ToNet(me.Position) };
            var vehicles = EntityScan.Vehicles(scanAt, 300f).Where(v => !Skip.Contains(v)).ToList();
            _trainIds.Clear();
            var trains = DescribeTrains(vehicles, points, now);
            var list = new List<EntityState>();
            var vehicleStates = new List<VehicleState>();
            if (!MissionProbe.RestartHold)
            {
                var skip = new HashSet<int> { meH };
                if (me.IsOnMount && me.CurrentMount != null) skip.Add(me.CurrentMount.Handle);
                foreach (var p in everyone) { skip.Add(p.Handle); skip.Add(p.HorseHandle); }
                var origins = new List<RDR2.Math.Vector3>(scanAt);
                foreach (var t in trains) origins.Add(CoopScript.ToGame(t.Position));
                var near = new List<(int h, float d)>();
                foreach (int h in EntityScan.Peds(origins, 160f))
                {
                    if (skip.Contains(h) || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                    if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                    var pos = CoopScript.ToNet(Peds.Position(h));
                    float d = points.Concat(trains.Select(t => t.Position)).Min(p => Vec3.Distance(pos, p));
                    near.Add((h, d));
                }
                _tracked = near.OrderBy(x => x.d).Take(WorldSnapshot.MaxEntities).Select(x => x.h).ToList();
                foreach (int h in _tracked) list.Add(LightPed(h, meH, now));
                _heldPeople = list;
            }
            else list = _heldPeople;
            var playerVehicles = new HashSet<int> { Peds.VehicleOf(meH) };
            foreach (var p in followers.Values) playerVehicles.Add(Peds.VehicleOf(p.Handle));
            var carriers = new HashSet<int>(_tracked.Select(Peds.VehicleOf));
            var vehicleCandidates = new List<VehicleCandidate>();
            foreach (int vh in vehicles)
            {
                if (!Peds.Exists(vh) || VEHICLE.IS_THIS_MODEL_A_TRAIN(ENTITY.GET_ENTITY_MODEL(vh))) continue;
                vehicleCandidates.Add(new VehicleCandidate
                {
                    Handle = vh,
                    Position = CoopScript.ToNet(Peds.Position(vh)),
                    HasPlayer = playerVehicles.Contains(vh),
                    HasPickedPed = carriers.Contains(vh),
                });
            }
            foreach (int v in VehicleSelector.Pick(vehicleCandidates, points, WorldSnapshot.MaxVehicles))
                vehicleStates.Add(DescribeVehicle(v, now));
            if (!MissionProbe.RestartHold)
                _ids.KeepOnly(_tracked.Concat(_trainIds).Concat(vehicleStates.Select(v => _ids.HandleFor(v.Id))).Where(h => h != 0).ToList(), now);
            if (!_holdTold && trains.Count > 0)
            {
                _holdTold = true;
                CoopScript.Log($"mission hold: sending {trains.Count} train(s) and {list.Count} people while the checkpoint settles");
            }
            if (now - _lastCountLogMs > 5000)
            {
                _lastCountLogMs = now;
                CoopScript.Log($"mission hold: {list.Count} people, {trains.Count} train(s); players at {string.Join(" ", points)}");
            }
            link.SendWorld(new WorldSnapshot { Seq = ++_seq, Entities = list, Vehicles = vehicleStates, Trains = trains });
        }

        EntityState LightPed(int h, int meH, long now)
        {
            var e = new EntityState
            {
                Id = _ids.IdFor(h, now),
                Model = ENTITY.GET_ENTITY_MODEL(h),
                Position = CoopScript.ToNet(Peds.Position(h)),
                Heading = ENTITY.GET_ENTITY_HEADING(h),
                Velocity = CoopScript.ToNet(ENTITY.GET_ENTITY_VELOCITY(h, 0)),
            };
            int max = Math.Max(1, ENTITY.GET_ENTITY_MAX_HEALTH(h, false));
            e.HealthPct = (byte)Math.Max(0, Math.Min(100, ENTITY.GET_ENTITY_HEALTH(h) * 100 / max));
            if (ENTITY.IS_ENTITY_DEAD(h)) e.Flags |= EntityFlags.Dead;
            else if (PED.IS_PED_HUMAN(h))
            {
                int rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, meH);
                if (PED.IS_PED_IN_COMBAT(h, meH) || rel >= 4) e.Flags |= EntityFlags.Hostile;
                else if (rel < 2) e.Flags |= EntityFlags.Protected;
                e.Weapon = Peds.CurrentWeapon(h);
            }
            int veh = Peds.VehicleOf(h);
            if (veh != 0 && _onTrain.TryGetValue(veh, out var on))
            {
                sbyte seat = on.car > 0 ? (sbyte)on.car : Peds.SeatOf(veh, h);
                if (seat != sbyte.MinValue)
                {
                    e.VehicleId = _ids.IdFor(on.engine, now);
                    e.Seat = seat;
                }
            }
            return e;
        }

        // Our id for a vehicle (ours to send: a player is in it), for the state
        // we broadcast, and the real vehicle behind an id a follower reports.
        // The people already found in the playing scene. No world scan: that scan, during SAL1_INT, closed the host.
        // A snapshot of only this cast lets the guest spawn Dutch, John, and the men holding them before the scene binds.
        public void SendSceneCast(ServerLink link, IList<int> handles, long now)
        {
            if (link == null || handles == null || handles.Count == 0) return;
            int me = PLAYER.PLAYER_PED_ID();
            var list = new List<EntityState>();
            foreach (int h in handles)
            {
                if (h == 0 || h == me || !Peds.Exists(h)) continue;
                try
                {
                    var e = new EntityState
                    {
                        Id = _ids.IdFor(h, now),
                        Model = ENTITY.GET_ENTITY_MODEL(h),
                        Position = CoopScript.ToNet(Peds.Position(h)),
                        Heading = ENTITY.GET_ENTITY_HEADING(h),
                    };
                    if (e.Id == 0 || e.Model == 0) continue;
                    if (ENTITY.GET_IS_ANIMAL(h)) e.Flags |= EntityFlags.Animal;
                    list.Add(e);
                }
                catch (Exception) { }
            }
            if (list.Count == 0) return;
            link.SendWorld(new WorldSnapshot { Seq = ++_seq, Entities = list, Vehicles = new List<VehicleState>(), Trains = new List<TrainState>() });
        }

        public ushort IdForVehicle(int vehicle) => vehicle == 0 ? (ushort)0 : _ids.IdFor(vehicle, _idNow);
        public int VehicleHandle(ushort id) => id == 0 ? 0 : _ids.HandleFor(id);
        public int PedOf(ushort id) => id == 0 ? 0 : _ids.HandleFor(id);
        /// <summary>The id an entity we send goes by, or 0 when we don't send it.</summary>
        public ushort IdOf(int handle) => _ids.TryGet(handle, out var id) ? id : (ushort)0;

        // Guests' copies fight back: a mission's enemies, and in a story mission any of its people who dislike us,
        // count as hostile before the fight reaches them; mission allies never do.
        static bool MissionFoe(int h, int meH, bool fighting)
        {
            var side = MissionRoles.Side(h);
            if (side == MissionRole.Ally) return false;
            if (fighting || side == MissionRole.Enemy) return true;
            return MissionProbe.StoryMission && side == MissionRole.None && PED.IS_PED_HUMAN(h)
                && ENTITY.IS_ENTITY_A_MISSION_ENTITY(h) && PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, meH) >= 4;   // 4 dislike, 5 hate
        }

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

        public bool OwnsGuestLaw(ushort id) => _guestLaw.HandleFor(id) != 0;
        public int GuestLawPed(ushort id) => _guestLaw.HandleFor(id);

        // This game is following someone else's area and the law is on us. Those riders
        // go out on the world stream, under ids the area owner's people never use, so
        // the host (and anyone else here) can fight the same ones. A story hold does
        // not scan. Nothing is spawned here.
        public void SendGuestLaw(ServerLink link, IDictionary<byte, Puppet> others, long now)
        {
            if (link == null) return;
            if (MissionProbe.StoryMission || MissionProbe.EntityHold || MissionProbe.RestartHold
                || MissionProbe.HostQuiet || MissionProbe.InMissionScene || MissionProbe.ReleaseTick
                || MissionProbe.WeaponQuiet || MissionProbe.SceneSettling)
                return;
            if (!LawSync.KeepingRiders)
            {
                if (!_lawSent) return;
                _lawSent = false;
                _guestLaw.KeepOnly(null);
                link.SendWorld(new WorldSnapshot { Seq = ++_lawSeq, Entities = new List<EntityState>(), Vehicles = new List<VehicleState>(), Trains = new List<TrainState>() });
                CoopScript.Log("guest law: the heat is gone, the riders stop");
                return;
            }
            if (now - _lawSendMs < 250) return;
            _lawSendMs = now;
            var me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            int meH = me.Handle;
            var sent = new List<int>();
            var list = new List<EntityState>();
            var horses = new List<int>();
            int riders = 0;
            foreach (int h in EntityScan.Peds(new[] { me.Position }, 180f))
            {
                if (riders >= 16) break;
                if (h == meH || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                if (Skip.Contains(h) || Peds.Ours.Contains(h) || MirrorWorld.IsCopyGroup(h)) continue;
                if (!LawSync.IsLawman(h)) continue;
                bool dead = ENTITY.IS_ENTITY_DEAD(h);
                float dist = Peds.Position(h).DistanceTo(me.Position);
                if (dead ? dist > 40f : dist > 180f) continue;
                ushort id = _guestLaw.IdFor(h);
                if (id == 0) continue;
                int mount = 0;
                try { if (!dead && PED.IS_PED_ON_MOUNT(h)) mount = PED.GET_MOUNT(h); } catch (Exception) { }
                ushort mountId = 0;
                if (mount != 0 && Peds.Exists(mount) && !horses.Contains(mount))
                {
                    mountId = _guestLaw.IdFor(mount);
                    if (mountId != 0) horses.Add(mount);
                }
                bool hostile = !dead;
                byte aim = 0;
                if (!dead)
                {
                    try
                    {
                        if (PED.IS_PED_IN_COMBAT(h, meH)) aim = link.MyId;
                        else if (others != null)
                            foreach (var kv in others)
                                if (kv.Value != null && kv.Value.Exists && PED.IS_PED_IN_COMBAT(h, kv.Value.Handle)) { aim = kv.Key; break; }
                    }
                    catch (Exception) { }
                    if (aim == 0) aim = link.MyId;
                }
                uint weapon = 0;
                if (!dead && PED.IS_PED_HUMAN(h))
                    try { weapon = Peds.CurrentWeapon(h); } catch (Exception) { }
                uint outfit = 0;
                try { outfit = PED._GET_PED_META_OUTFIT_HASH(h); } catch (Exception) { }
                var e = new EntityState
                {
                    Id = id,
                    Model = ENTITY.GET_ENTITY_MODEL(h),
                    Position = CoopScript.ToNet(Peds.Position(h)),
                    Heading = ENTITY.GET_ENTITY_HEADING(h),
                    Velocity = CoopScript.ToNet(ENTITY.GET_ENTITY_VELOCITY(h, 0)),
                    HealthPct = HealthPct(h),
                    Weapon = weapon,
                    Aim = aim,
                    MountId = mountId,
                    Outfit = outfit,
                };
                if (dead) e.Flags |= EntityFlags.Dead;
                if (hostile) e.Flags |= EntityFlags.Hostile;
                try { if (MAP._DOES_ENTITY_HAVE_BLIP(h)) e.Flags |= EntityFlags.Blipped; } catch (Exception) { }
                list.Add(e);
                sent.Add(h);
                riders++;
            }
            foreach (int horse in horses)
            {
                ushort hid = _guestLaw.IdFor(horse);
                if (hid == 0 || !Peds.Exists(horse)) continue;
                list.Add(new EntityState
                {
                    Id = hid,
                    Model = ENTITY.GET_ENTITY_MODEL(horse),
                    Position = CoopScript.ToNet(Peds.Position(horse)),
                    Heading = ENTITY.GET_ENTITY_HEADING(horse),
                    Velocity = CoopScript.ToNet(ENTITY.GET_ENTITY_VELOCITY(horse, 0)),
                    HealthPct = HealthPct(horse),
                    Flags = EntityFlags.Animal,
                });
                sent.Add(horse);
            }
            _guestLaw.KeepOnly(sent);
            _lawSent = true;
            link.SendWorld(new WorldSnapshot { Seq = ++_lawSeq, Entities = list, Vehicles = new List<VehicleState>(), Trains = new List<TrainState>() });
            if (riders > 0 && now - _lawLogMs > 10000)
            {
                _lawLogMs = now;
                CoopScript.Log($"guest law: sending {riders} riders");
            }
        }

        static byte HealthPct(int h)
        {
            int max = Math.Max(1, ENTITY.GET_ENTITY_MAX_HEALTH(h, false));
            return (byte)Math.Max(0, Math.Min(100, ENTITY.GET_ENTITY_HEALTH(h) * 100 / max));
        }

        public void ApplyHit(Hit hit, Puppet shooter)
        {
            // Out on loan (migration): the holder's game decides; the hit goes there under its own id.
            if (_migratedTo.TryGetValue(hit.EntityId, out var loan))
            {
                _link?.SendHit(loan.guest, loan.gid, hit.Damage, hit.Bone, hit.Weapon);
                return;
            }
            int ped = _ids.HandleFor(hit.EntityId);
            if (ped == 0) ped = _guestLaw.HandleFor(hit.EntityId);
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
            // The knife, the punch, or the bullet's own flinch. A ragdoll here was cancelling that scene.
            int scene = Reactions.Play(ped, inflictor, hit.Damage, hit.Bone, hit.Weapon);
            if (fists) AUDIO.PLAY_PAIN(ped, 8, 1f, false, false);
            bool meleeScene = scene >= Reactions.MeleeMs;
            if (fists && !meleeScene)
            {
                bool holding = PED.GET_PED_IS_BEING_GRAPPLED(ped) || (ped == _grapplePed && unchecked(Environment.TickCount - _grappleMs) < 1800);
                if (!holding) PED.SET_PED_TO_RAGDOLL(ped, 500, 500, 0, false, false, null);
            }
            PED.APPLY_DAMAGE_TO_PED(ped, meleeScene ? System.Math.Min(damage, 80) : damage, 0, hit.Bone, inflictor);
            bool head = hit.Bone == Hit.HeadBone;
            bool person = PED.IS_PED_HUMAN(ped);
            if (hit.Damage == Hit.Kill)
            {
                if (meleeScene) Reactions.QueueKill(ped, inflictor);
                else
                {
                    Fall(ped, 2500, 5000);
                    ENTITY.SET_ENTITY_HEALTH(ped, 0, inflictor);
                }
                if (person) { Blood.Spray(ped, head, hit.Weapon, true); Blood.Pool(ped); }
            }
            else if (person)
            {
                if (!meleeScene && damage >= 40) Fall(ped, 800, 800);
                Blood.Spray(ped, head, hit.Weapon, true);
                if (head && damage >= Hit.MaxDamage && Peds.Exists(ped) && !ENTITY.IS_ENTITY_DEAD(ped))
                {
                    Fall(ped, 2000, 4000);
                    ENTITY.SET_ENTITY_HEALTH(ped, 0, inflictor);
                }
            }
            else if (fists && Peds.Exists(ped) && !ENTITY.IS_ENTITY_DEAD(ped) && Peds.Exists(inflictor))
            {
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
                TASK.TASK_COMBAT_PED(ped, inflictor, 0, 16);
            }
        }

        static void Fall(int ped, int ms, int rag)
        {
            if (!Peds.Exists(ped)) return;
            try
            {
                PED.SET_PED_CAN_RAGDOLL(ped, true);
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
                PED.SET_PED_TO_RAGDOLL(ped, ms, rag, 0, false, false, null);
            }
            catch (System.Exception) { }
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
                short dmg = (short)(bone == Hit.HeadBone ? 80 : 24);
                uint weapon = Peds.CurrentWeapon(meH);
                foreach (var kv in followers)
                    link.SendHit(kv.Key, states[i].Id, dmg, bone, weapon);
            }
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
                if (Peds.Exists(who))
                {
                    var at = Peds.Position(caught);
                    bool seated = false;
                    try { seated = PED.IS_PED_ON_MOUNT(who); } catch (System.Exception) { }
                    if (!seated && who != Game.Player.Character.Handle && Peds.Position(who).DistanceTo(at) > 2.4f)
                        ENTITY.SET_ENTITY_COORDS(who, new RDR2.Math.Vector3(at.X + 1.2f, at.Y, at.Z), false, false, false, false);
                    Peds.DrawLasso(who, LassoThrow.Lasso);
                    PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(who, false);
                    PED.SET_PED_KEEP_TASK(who, true);
                    TASK.TASK_LASSO_PED(who, caught);
                }
                CoopScript.Log($"lassoed {ENTITY.GET_ENTITY_MODEL(caught):X8} for a guest");
                return;
            }
            if (a.Kind == ActionKind.Unlasso)
            {
                if (held) return;
                ApplyUnlasso(a, actor);
                return;
            }
            if (a.Kind == ActionKind.Greet || a.Kind == ActionKind.Antagonize || a.Kind == ActionKind.Defuse)
            {
                if (held) return;
                ApplyTalk(a, actor);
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
                if (Peds.Exists(tier) && tier != me)
                {
                    var at = Peds.Position(ped);
                    bool seated = false;
                    try { seated = PED.IS_PED_ON_MOUNT(tier); } catch (System.Exception) { }
                    if (!seated && Peds.Position(tier).DistanceTo(at) > 2.4f)
                        ENTITY.SET_ENTITY_COORDS(tier, new RDR2.Math.Vector3(at.X + 1.2f, at.Y, at.Z), false, false, false, false);
                    Peds.DrawLasso(tier, LassoThrow.Lasso);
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

        void ApplyUnlasso(GuestAction a, Puppet actor)
        {
            if (!Sync.Lasso || actor == null || !actor.Exists) return;
            int ped = _ids.HandleFor(a.EntityId);
            if (!Peds.Exists(ped)) return;
            if (PED._GET_LASSOER_OF_PED(ped) == actor.Handle)
            {
                TASK.CLEAR_PED_TASKS(actor.Handle, false, false);
                CoopScript.Log($"a guest let go of {ENTITY.GET_ENTITY_MODEL(ped):X8}");
            }
        }

        const int TauntFightAfter = 3, TauntWindowMs = 30000;
        readonly System.Collections.Generic.Dictionary<int, (int count, long at)> _taunts = new System.Collections.Generic.Dictionary<int, (int, long)>();

        void ApplyTalk(GuestAction a, Puppet actor)
        {
            if (!Sync.Talk || actor == null || !actor.Exists) return;
            int ped = _ids.HandleFor(a.EntityId);
            if (!Peds.Exists(ped) || ENTITY.IS_ENTITY_DEAD(ped) || !PED.IS_PED_HUMAN(ped)) return;
            if (PED.IS_PED_HOGTIED(ped) || PED.IS_PED_RAGDOLL(ped)) return;
            TASK.TASK_TURN_PED_TO_FACE_ENTITY(ped, actor.Handle, 3000, 0f, 0f, 0f);
            if (a.Kind == ActionKind.Antagonize && !MissionProbe.StoryMission)
            {
                long now = Environment.TickCount;
                int n = _taunts.TryGetValue(ped, out var t) && now - t.at < TauntWindowMs ? t.count + 1 : 1;
                if (_taunts.Count > 64) _taunts.Clear();
                _taunts[ped] = (n, now);
                if (n >= TauntFightAfter && !PED.IS_PED_IN_COMBAT(ped, 0))
                {
                    TASK.TASK_COMBAT_PED(ped, actor.Handle, 0, 16);
                    CoopScript.Log($"talk: {ENTITY.GET_ENTITY_MODEL(ped):X8} had enough of a guest's taunts: it fights them");
                }
            }
            CoopScript.Log($"talk: a guest's {a.Kind.ToString().ToLowerInvariant()} reached {ENTITY.GET_ENTITY_MODEL(ped):X8}");
        }

        // A guest choked out or clubbed their copy (v14): knock out the real
        // one. Same mission-ally guard as the hogtie above.
        void ApplyKnockout(GuestAction a, Puppet actor)
        {
            int ped = _ids.HandleFor(a.EntityId);
            if (!Peds.Exists(ped) || ENTITY.IS_ENTITY_DEAD(ped) || PED.IS_PED_INCAPACITATED(ped)) return;
            if (MissionProbe.StoryMission && !PED.IS_PED_FLEEING(ped)
                && !IsHostile(ped, Game.Player.Character.Handle, actor != null ? new[] { actor } : new Puppet[0]))
            {
                CoopScript.Log($"mission: ignored a guest knockout on non-hostile {ENTITY.GET_ENTITY_MODEL(ped):X8}");
                return;
            }
            TASK.TASK_KNOCKED_OUT(ped, 0f, false);
            CoopScript.Log($"knocked out {ENTITY.GET_ENTITY_MODEL(ped):X8} for a guest");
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
                if (!Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h) || PED.IS_PED_IN_COMBAT(h, 0)) { _seeingSince.Remove(h); continue; }
                int rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me);
                Puppet seen = null;
                foreach (var p in ps)
                {
                    if (Peds.Position(h).DistanceTo(p.Position) > SpotRange) continue;
                    if (PED.IS_TARGET_PED_IN_PERCEPTION_AREA(h, p.Handle, -1f, -1f, -1f, -1f)
                        && ENTITY.HAS_ENTITY_CLEAR_LOS_TO_ENTITY(h, p.Handle, 17)
                        && PED.CAN_PED_SEE_ENTITY(h, p.Handle, true, false) == 1) { seen = p; break; }
                }
                if (seen == null) { _seeingSince.Remove(h); continue; }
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
