// Crimes count for the player who did them (0.8.0, switch [Gameplay] Law).
// A partner's shot at one of our NPCs is applied by our game (OwnedWorld.ApplyHit)
// with their stand-in as the culprit. The game books crimes against players only, so
// on its own it charges nobody, or wrongly us: for a moment after such a hit we keep
// those crimes off our own player, unless we fired or punched ourselves. A witnessed
// murder or attack on a lawman is sent to the partner (NoticeKind.Law) and their own
// game charges them with it (LAW::_REPORT_CRIME, as Rockstar's scripts report the
// player's crimes), so the wanted level and bounty are theirs, in that region; the
// lawmen here who saw it go after their stand-in, so their copies shoot at them.
// Story missions run their own law: nothing happens in them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class LawSync
    {
        sealed class Victim
        {
            public byte By;              // the partner whose hit landed last
            public bool Human, Lawman, Provoked, Settled;
            public long LastHitMs;
        }

        const int HeldMs = 1500;         // a hit's crime registers within a frame or two (the murder as the NPC dies)
        const int SettleMs = 2500;       // still alive this long after the last hit: wounded (an attack, if a lawman)
        const int KeepMs = 30000;        // dying of their wounds this long after still counts as theirs
        const float WitnessRange = 40f;
        const float NoticeRange = 300f;  // a crime said to be somewhere we aren't is a bad notice

        readonly Dictionary<int, Victim> _victims = new Dictionary<int, Victim>();
        readonly LawGate _gate = new LawGate();
        IDictionary<byte, Puppet> _followers = new Dictionary<byte, Puppet>();
        long _lastGuestHitMs = -60000, _lastOwnMs = -60000, _lastCheckMs, _lastRefusedMs = -60000, _lastHeldLogMs = -60000, _pursuitMs, _pursuitLogMs = -60000, _ownHeatUntil, _askMs = -20000, _rideMs, _watchMs, _bountyMs = -20000;
        int _bountyTold;
        bool _asking;
        readonly Dictionary<byte, List<int>> _after = new Dictionary<byte, List<int>>();
        bool _holding;
        int _heldSeen;

        // Owner side, just before a partner's hit is applied: who it was and whether the NPC already fought us.
        public void BeforeGuestHit(byte by, int ped, long now)
        {
            if (!Sync.Law || MissionProbe.StoryMission || !Peds.Exists(ped) || ENTITY.IS_ENTITY_DEAD(ped)) return;
            _lastGuestHitMs = now;
            if (_victims.TryGetValue(ped, out var v)) { v.By = by; v.LastHitMs = now; return; }
            if (_victims.Count >= 32) return;   // a massacre: the first 32 are plenty
            _victims[ped] = new Victim
            {
                By = by, LastHitMs = now, Human = PED.IS_PED_HUMAN(ped), Lawman = IsLawman(ped),
                Provoked = !OwnedWorld.IsHostile(ped, PLAYER.PLAYER_PED_ID(), _followers.Values),
            };
        }

        // Owner side, every frame while our game runs the area.
        public void OwnerTick(ServerLink link, IDictionary<byte, Puppet> followers, long now)
        {
            _followers = followers;
            if (!Sync.Law || followers.Count == 0) return;
            int me = PLAYER.PLAYER_PED_ID();
            if (PED.IS_PED_SHOOTING(me) || PED.IS_PED_IN_MELEE_COMBAT(me)) _lastOwnMs = now;
            // Our own shot or punch in the same moment: whatever it did is ours to answer for.
            bool hold = now - _lastGuestHitMs < HeldMs && now - _lastOwnMs > HeldMs;
            if (hold)
                foreach (uint crime in LawRules.FromHits) LAW.SUPPRESS_CRIME_THIS_FRAME(PLAYER.PLAYER_ID(), crime, 0, 0, -1);   // each frame, as the game wants it
            else if (_holding) LogHeld(now);
            _holding = hold;

            if (now - _askMs > 8000 && !MissionProbe.StoryMission && !MissionProbe.WeaponQuiet && !MissionProbe.EntityHold)
            {
                _askMs = now;
                bool asking = false;
                try { asking = LAW.ARE_WITNESSES_ACTIVE(PLAYER.PLAYER_ID()) || LAW._ARE_WITNESSES_PENDING(PLAYER.PLAYER_ID()); }
                catch (Exception) { asking = false; }
                if (asking && !_asking)
                {
                    _asking = true;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "ask");
                    SessionLife.RememberHeat("investigation");
                    CoopScript.Say("Co-op: the law is asking around.");
                }
                else if (!asking) _asking = false;
            }

            if (now - _lastCheckMs < 200 || _victims.Count == 0) return;
            _lastCheckMs = now;
            foreach (var kv in _victims.ToList())
            {
                int ped = kv.Key;
                var v = kv.Value;
                long since = now - v.LastHitMs;
                bool gone = !Peds.Exists(ped), dead = !gone && ENTITY.IS_ENTITY_DEAD(ped);
                if (gone || dead || since > KeepMs) _victims.Remove(ped);
                if (gone || since > KeepMs) continue;
                if (dead) Resolve(link, ped, v, true, followers);
                else if (!v.Settled && since >= SettleMs) { v.Settled = true; Resolve(link, ped, v, false, followers); }
            }
        }

        void Resolve(ServerLink link, int ped, Victim v, bool dead, IDictionary<byte, Puppet> followers)
        {
            uint crime = LawRules.For(v.Human, v.Lawman, dead, v.Provoked, MissionProbe.StoryMission);
            if (crime == 0 || !followers.TryGetValue(v.By, out var culprit) || !culprit.Exists) return;   // no crime even if seen, or they've left
            string who = Plain(link.NameOf(v.By));
            uint model = ENTITY.GET_ENTITY_MODEL(ped);
            int source = dead ? PED.GET_PED_SOURCE_OF_DEATH(ped) : 0;
            if (source != culprit.Handle && source != 0)
            {
                CoopScript.Log($"law: {model:X8} died by {source}, not {who}'s stand-in {culprit.Handle}: not theirs");
                return;
            }
            var lawmen = new List<int>();
            if (v.Lawman && !dead && Peds.Exists(ped)) lawmen.Add(ped);   // he saw it himself
            bool seen = v.Lawman || Witnesses(ped, culprit, followers.Values, lawmen);
            if (!seen && lawmen.Count == 0)
            {
                if (dead && (crime == LawRules.Murder || crime == LawRules.MurderLaw))
                {
                    link.SendNotice(v.By, NoticeKind.Law, LawNotice.Format(crime, CoopScript.ToNet(Peds.Position(ped))));
                    SessionLife.RememberHeat(LawRules.Name(crime));
                    CoopScript.Log($"law: {who} killed {model:X8} with nobody near: still told their game");
                    Say($"Co-op: {who} was seen {LawRules.Name(crime)}");
                    return;
                }
                CoopScript.Log($"law: {who} {(dead ? "killed" : "wounded")} {model:X8} and nobody saw it: no crime");
                return;
            }
            int sent = 0;
            foreach (int cop in lawmen)
                if (!PED.IS_PED_IN_COMBAT(cop, culprit.Handle)) { TASK.TASK_COMBAT_PED(cop, culprit.Handle, 0, 16); sent++; }
            link.SendNotice(v.By, NoticeKind.Law, LawNotice.Format(crime, CoopScript.ToNet(Peds.Position(ped))));
            SessionLife.RememberHeat(LawRules.Name(crime));
            CoopScript.Log($"law: {who} was seen {LawRules.Name(crime)} ({model:X8}): told their game; {lawmen.Count} lawmen saw it, {sent} newly after them");
            Say($"Co-op: {who} was seen {LawRules.Name(crime)}" + (lawmen.Count > 0 ? ": the law is after them" : ""));
        }

        // Anyone near the culprit or the victim (not us, a stand-in or an outlaw).
        // Lawmen among them go in `lawmen`. A sight check on these peds closed a shootout.
        static bool Witnesses(int victim, Puppet culprit, IEnumerable<Puppet> standIns, List<int> lawmen)
        {
            int me = PLAYER.PLAYER_PED_ID();
            var points = new[] { culprit.Position, Peds.Position(victim) };
            var skip = new HashSet<int> { victim, me };
            foreach (var p in standIns) { skip.Add(p.Handle); skip.Add(p.HorseHandle); }
            bool any = false;
            int looks = 0;
            foreach (int h in EntityScan.Peds(points, WitnessRange))
            {
                if (skip.Contains(h) || !Peds.Exists(h)) continue;
                var at = Peds.Position(h);
                if (at.DistanceTo(points[0]) > WitnessRange && at.DistanceTo(points[1]) > WitnessRange) continue;
                if (ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) continue;
                bool lawman = IsLawman(h);
                if (!lawman && PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me) == 5) continue;   // outlaws who hate us (5) don't report crimes
                if (++looks > 24) break;
                any = true;
                if (lawman) lawmen.Add(h);
            }
            return any;
        }

        // The game counts the crimes it held back: the log then shows whether a partner's
        // hits would have been charged to us.
        void LogHeld(long now)
        {
            if (now - _lastHeldLogMs < 10000) return;   // a long gun fight: one line per 10 s at most
            int player = PLAYER.PLAYER_ID(), held = 0;
            foreach (uint crime in LawRules.FromHits) held += LAW.NUM_CRIMES_SUPPRESSED(player, crime);
            if (held > _heldSeen)
            {
                _lastHeldLogMs = now;
                CoopScript.Log($"law: the game held back {held - _heldSeen} crime(s) a partner's hit would have charged to you");
            }
            _heldSeen = held;
        }

        // Guest side: the game that runs our area saw us commit a crime there.
        public void OnNotice(byte from, string text, ServerLink link, byte owner, long now)
        {
            if (!Sync.Law) return;
            var me = Game.Player.Character;
            bool known = LawNotice.TryParse(text, out uint crime, out var at);
            string why = from != owner || owner == link.MyId ? "not from the game running our area"
                : !known ? "not a crime we know"
                : me == null || !me.Exists() || me.IsDead ? "we're dead"
                : MissionProbe.StoryMission ? "our own story mission runs its law"
                : me.Position.DistanceTo(CoopScript.ToGame(at)) > NoticeRange ? "it's somewhere we aren't"
                : !_gate.Allow(now) ? "too many this minute" : null;
            string who = Plain(link.NameOf(from));
            if (why != null)
            {
                if (now - _lastRefusedMs > 10000) { _lastRefusedMs = now; CoopScript.Log($"law: ignored a crime from {who} ({why})"); }
                return;
            }
            int bounty = LAW.GET_BOUNTY(PLAYER.PLAYER_ID());
            int player = PLAYER.PLAYER_ID();
            if (LawRules.FaceCovered(SessionLife.Masked, WearingMask(me.Handle)))
            {
                try { LAW._REPORT_CRIME(player, crime, 0, 0, false); } catch (Exception) { }
                SessionLife.RememberHeat(LawRules.Name(crime));
                CoopScript.Log($"law: {who}'s world saw us {LawRules.Name(crime)} with the mask up: no face on the report");
                Say("Co-op: the mask was up. The law has no face for it.");
                return;
            }
            LAW._REPORT_CRIME(player, crime, 0, 0, true);   // as Rockstar's scripts do: the game's own bounty, where we are
            int score = 0;
            try { score = LAW.GET_WANTED_SCORE(player); } catch (Exception) { }
            if (score <= 0)
            {
                int floor = crime == LawRules.MurderLaw || crime == LawRules.AssaultLaw ? 80 : 50;
                try { LAW.SET_WANTED_SCORE(player, floor); } catch (Exception) { }
                CoopScript.Log($"law: wanted score was clear after the report, set to {floor}");
            }
            _ownHeatUntil = now + 180000;
            SessionLife.RememberHeat(LawRules.Name(crime));
            CoopScript.Log($"law: {who}'s world saw us {LawRules.Name(crime)}: reported to our game (bounty before {bounty})");
            Say($"Co-op: you were seen {LawRules.Name(crime)} in {who}'s world: the bounty is yours");
            if (me != null && me.Exists()) AskRiders(crime, me.Position, now);
        }

        // The MASKS category is the game's own name for a bandana that is up.
        static bool WearingMask(int ped)
        {
            if (ped == 0 || !Peds.Exists(ped)) return false;
            try
            {
                uint masks = MISC.GET_HASH_KEY("MASKS");
                int n = PED._GET_NUM_COMPONENT_CATEGORIES_IN_PED(ped);
                if (n < 0) n = 0;
                if (n > 24) n = 24;
                for (int i = 0; i < n; i++)
                    if (PED._GET_PED_COMPONENT_CATEGORY_BY_INDEX(ped, i) == masks) return true;
            }
            catch (Exception) { return false; }
            return false;
        }

        // While this game is wanted in free roam, the law's own riders stay. The guest clear
        // otherwise deletes them as soon as they spawn, which is why a wanted guest saw nobody.
        public static bool KeepingRiders { get; private set; }

        public void WatchLocal(ServerLink link, long now)
        {
            if (!Sync.Law) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick
                || MissionProbe.SceneSettling || MissionProbe.WeaponQuiet)
                return;
            if (MissionProbe.StoryMission) { KeepingRiders = false; return; }
            if (now - _watchMs < 2000) return;
            _watchMs = now;
            var who = Game.Player.Character;
            if (who != null && who.Exists() && !who.IsDead) DressGhosts(who.Position);
            int score = 0;
            try { score = LAW.GET_WANTED_SCORE(PLAYER.PLAYER_ID()); } catch (Exception) { return; }
            if (score <= 0 && !OwnHeat(now))
            {
                if (KeepingRiders) ReleaseDistances();
                KeepingRiders = false;
                return;
            }
            KeepingRiders = true;
            var me = Game.Player.Character;
            if (me == null || !me.Exists() || me.IsDead) return;
            try
            {
                string place = LawRegions.Name(LAW._0x148E7AC8141C9E64(PLAYER.PLAYER_ID()));
                if (link != null && link.IAmHost && SessionLife.NoteRegion(place))
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "place " + place);
            }
            catch (Exception) { }
            if (link != null)
            {
                int bounty = 0;
                try { bounty = LAW.GET_BOUNTY(PLAYER.PLAYER_ID()); } catch (Exception) { bounty = 0; }
                if (bounty > 0 && bounty != _bountyTold && now - _bountyMs > 15000)
                {
                    _bountyTold = bounty;
                    _bountyMs = now;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "bounty " + bounty.ToString(CultureInfo.InvariantCulture));
                }
            }
            AskRiders(score >= 80 ? LawRules.MurderLaw : LawRules.Murder, me.Position, now);
        }

        // Law the game spawned with no body, and other enemies left invisible.
        // Clothes go on only when they have none. A story mission never reaches this.
        void DressGhosts(Vector3 at)
        {
            int me = PLAYER.PLAYER_PED_ID();
            int looked = 0;
            foreach (int h in EntityScan.Peds(new[] { at }, 120f))
            {
                if (++looked > 40) break;
                if (h == me || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) continue;
                if (Peds.Ours.Contains(h) || MirrorWorld.IsCopyGroup(h)) continue;
                bool law = IsLawman(h);
                int rel = 0;
                try { rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me); } catch (Exception) { }
                if (!law && rel < 4) continue;
                Looks.ShowDressed(h);
            }
        }

        void AskRiders(uint crime, Vector3 at, long now)
        {
            if (MissionProbe.StoryMission || MissionProbe.WeaponQuiet || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            uint response = LawDispatch.Response(crime);
            if (response == 0) return;
            KeepingRiders = true;
            bool incident = false;
            try { incident = LAW.IS_LAW_INCIDENT_ACTIVE(PLAYER.PLAYER_ID()); } catch (Exception) { }
            if (!LawDispatch.Due(now, _rideMs, incident)) return;
            _rideMs = now;
            try
            {
                int player = PLAYER.PLAYER_ID();
                LAW._ENABLE_DISPATCH_LAW(true);
                LAW._ENABLE_DISPATCH_LAW_2(true);
                LAW._SET_ALLOW_DISABLED_LAW_RESPONSES(true);
                MISC.SET_DISPATCH_IDEAL_SPAWN_DISTANCE(LawDispatch.Ideal);
                MISC._SET_DISPATCH_MIN_SPAWN_DISTANCE(LawDispatch.Near);
                MISC._SET_DISPATCH_MAX_SPAWN_DISTANCE(LawDispatch.Far);
                LAW._REPORT_PLAYER_LAW_DISPATCH_RESPONSE_OVERRIDE(player, response);
                ulong id = LAW._CREATE_LAW_DISPATCH_RESPONSE_FOR_COORDS(at.X, at.Y, at.Z, response);
                PLAYER.REPORT_POLICE_SPOTTED_PLAYER(player);
                PLAYER.UPDATE_WANTED_POSITION_THIS_FRAME(player);
                CoopScript.Log($"law: asked the game for riders at {at.X:0} {at.Y:0} ({id:X})");
                Say("Co-op: the law is riding out.");
            }
            catch (Exception ex)
            {
                CoopScript.Log("law: riders were not called: " + ex.Message);
            }
        }

        static void ReleaseDistances()
        {
            try
            {
                MISC.RESET_DISPATCH_IDEAL_SPAWN_DISTANCE();
                MISC._RESET_DISPATCH_MIN_SPAWN_DISTANCE();
                MISC._RESET_DISPATCH_MAX_SPAWN_DISTANCE();
            }
            catch (Exception) { }
        }

        // Their wanted byte is already on the state packet. Lawmen here go after
        // their stand-in, and witnesses move off. A clear lets those peds go.
        // Not on a hold or the release tick: that tick takes no new native.
        public void ShowPursuit(IDictionary<byte, Puppet> puppets, Func<byte, PlayerState?> stateOf, long now)
        {
            if (!Sync.Law || puppets == null || stateOf == null) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick
                || MissionProbe.SceneSettling || MissionProbe.WeaponQuiet)
                return;
            if (now - _pursuitMs < 2000) return;
            _pursuitMs = now;
            int me = PLAYER.PLAYER_PED_ID();
            var skip = new HashSet<int> { me };
            foreach (var p in puppets.Values)
            {
                if (p == null) continue;
                skip.Add(p.Handle);
                skip.Add(p.HorseHandle);
            }
            int cops = 0, witnesses = 0;
            foreach (var kv in puppets)
            {
                var who = kv.Value;
                if (who == null || !who.Exists) { _after.Remove(kv.Key); continue; }
                PlayerState? st = stateOf(kv.Key);
                bool story = MissionProbe.StoryMission || (st.HasValue && (st.Value.Flags & StateFlags.InMission) != 0);
                bool chase = st.HasValue && WantedShare.Chase(st.Value.WantedKnown, st.Value.Wanted, story);
                if (!chase)
                {
                    if (_after.TryGetValue(kv.Key, out var sent))
                    {
                        foreach (int h in sent)
                            if (Peds.Exists(h) && (PED.IS_PED_IN_COMBAT(h, who.Handle) || PED.IS_PED_FLEEING(h)))
                                TASK.CLEAR_PED_TASKS(h, false, false);
                        _after.Remove(kv.Key);
                    }
                    continue;
                }
                var tasked = _after.TryGetValue(kv.Key, out var had) ? had : (_after[kv.Key] = new List<int>());
                tasked.RemoveAll(h => !Peds.Exists(h));
                var at = who.Position;
                int looks = 0;
                foreach (int h in EntityScan.Peds(new[] { at }, WantedShare.PursuitMetres))
                {
                    if (skip.Contains(h) || !Peds.Exists(h)) continue;
                    if (Peds.Position(h).DistanceTo(at) > WantedShare.PursuitMetres) continue;
                    if (ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h) || PED.IS_PED_A_PLAYER(h)) continue;
                    bool lawman = IsLawman(h);
                    if (!lawman)
                    {
                        int rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me);
                        if (rel <= 1 || rel == 5) continue;
                    }
                    if (++looks > 24) break;
                    if (lawman)
                    {
                        if (PED.IS_PED_IN_COMBAT(h, who.Handle)) continue;
                        if (me != 0 && PED.IS_PED_IN_COMBAT(h, me)) continue;
                        TASK.TASK_COMBAT_PED(h, who.Handle, 0, 16);
                        cops++;
                    }
                    else
                    {
                        if (PED.IS_PED_FLEEING(h)) continue;
                        TASK.TASK_SMART_FLEE_PED(h, who.Handle, WantedShare.PursuitMetres, 4000, 0, 1f, 0);
                        witnesses++;
                    }
                    if (!tasked.Contains(h)) tasked.Add(h);
                    if (tasked.Count > 16) break;
                }
            }
            if ((cops > 0 || witnesses > 0) && now - _pursuitLogMs > 10000)
            {
                _pursuitLogMs = now;
                CoopScript.Log($"wanted: {cops} lawmen and {witnesses} witnesses on the score already sent");
            }
        }

        // A crime this game just booked. The area owner's clear waits these three minutes out.
        public bool OwnHeat(long now) => now < _ownHeatUntil;

        public void Clear()
        {
            _victims.Clear();
            _after.Clear();
            _followers = new Dictionary<byte, Puppet>();
            _ownHeatUntil = 0;
            _asking = false;
            _askMs = -20000;
            _rideMs = 0;
            _watchMs = 0;
            if (KeepingRiders) ReleaseDistances();
            KeepingRiders = false;
        }

        internal static bool IsLawman(int ped)
        {
            uint group = PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(ped);
            return group == LawRules.RelCop || group == LawRules.RelGuamaLaw;
        }

        static string Plain(string s) => new string((s ?? "").Where(c => c != '~' && c != '<' && c != '>').ToArray());   // names come from strangers

        static void Say(string text) { CoopScript.Say(text); }   // off a letterbox; waits at a card table
    }
}
