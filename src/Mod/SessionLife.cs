// The two pieces of that RedM playlist that belong in this co-op.
// Sire VLC's scripts are paid RedM resources and do not run here.
// A hotel night is theirs (Sleep & Hotel). A plant you kneel at, and an
// animal you study in eagle eye, is theirs (Herbs, Collector, Legendaries).
// Both games share the same spot. Outfits, lanterns and wagons already travel
// with the look and the wagon snapshot.
using System;
using System.Collections.Generic;
using System.Globalization;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SessionLife
    {
        struct Inn { public string Name; public Vector3 At; }

        static readonly Inn[] Inns =
        {
            new Inn { Name = "Valentine", At = new Vector3(-326f, 765f, 117.5f) },
            new Inn { Name = "Strawberry", At = new Vector3(-1815f, -370f, 163f) },
            new Inn { Name = "Rhodes", At = new Vector3(1336f, -1372f, 80f) },
            new Inn { Name = "Saint Denis", At = new Vector3(2632f, -1224f, 53f) },
            new Inn { Name = "Van Horn", At = new Vector3(2950f, 522f, 45f) },
            new Inn { Name = "Blackwater", At = new Vector3(-815f, -1318f, 43.5f) },
            new Inn { Name = "Tumbleweed", At = new Vector3(-5512f, -2974f, -1.5f) },
        };

        const float Door = 18f;
        struct Mark { public Vector3 At; public int Blip; public long Until; }
        static readonly List<Mark> _marks = new List<Mark>();
        static uint _key, _kneel;
        static bool _keyReady, _wasKneeling, _nearSaid, _restSaid, _markSaid;
        static long _restMs = -60000, _eyeMs;

        public static void Tick(ServerLink link, int ped, Vector3 pos, long now)
        {
            FadeMarks(now);
            if (link == null || ped == 0 || Held()) return;
            GroundDrops.Tick(ped);
            Inn here = default;
            bool inn = NearInn(pos, out here);
            if (inn && !_nearSaid)
            {
                _nearSaid = true;
                CoopScript.Say("Co-op: " + here.Name + " hotel. Press the interact key to sleep until morning.");
                CoopScript.Log("hotel: at " + here.Name);
            }
            if (!inn) _nearSaid = false;
            if (!_keyReady) { _key = MISC.GET_HASH_KEY("INPUT_CONTEXT_A"); _kneel = MISC.GET_HASH_KEY("WORLD_PLAYER_DYNAMIC_KNEEL"); _keyReady = true; }
            if (inn && _key != 0 && Pressed(_key) && now - _restMs > 60000)
            {
                _restMs = now;
                Morning(ped);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rest");
                if (!_restSaid) { _restSaid = true; CoopScript.Log("hotel: slept until morning"); }
            }
            bool kneeling = _kneel != 0 && PED.IS_PED_USING_SCENARIO_HASH(ped, _kneel);
            if (kneeling && !_wasKneeling)
            {
                long cell = SessionBoard.Cell(pos.X, pos.Y, pos.Z);
                if (SessionBoard.Take(_claims, cell))
                {
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Field(pos));
                    RolePlay.Gathered(link);
                }
                else CoopScript.Say("Co-op: that spot is already gathered.");
            }
            _wasKneeling = kneeling;
            DeadEyeMark(link, now);
            ClaimSkin(link, ped);
            Hideout(link, ped, pos, now);
            HourRoad(link, ped, pos, now);
            ShareCores(link, ped, now);
            ClaimFish(link, pos);
            RolePlay.Tick(link, ped, now);
            if (now - _eyeMs < 2500) return;
            _eyeMs = now;
            if (!PLAYER._IS_SECONDARY_SPECIAL_ABILITY_ACTIVE(PLAYER.PLAYER_ID())) return;
            int aimed = 0;
            unsafe { PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(PLAYER.PLAYER_ID(), &aimed); }
            if (!Peds.Exists(aimed) || !ENTITY.GET_IS_ANIMAL(aimed)) return;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Field(Peds.Position(aimed)));
        }

        public static bool Take(string text, long now, byte from = 0)
        {
            if (RolePlay.Take(text, now)) return true;
            if (text == "ready")
            {
                CoopScript.Say("Co-op: your partner is ready.");
                return true;
            }
            if (text == "order stay") { CoopScript.Say("Co-op: they said to hold here."); return true; }
            if (text == "spook") { HorseSpook.Hear(from, now); return true; }
            if (text == "hop") { HorseHop.Hear(from, now); return true; }
            if (TeamLoose.Read(text, out int harness)) { TeamHeard.Hear(from, harness, now); return true; }
            if (ShoulderCarry.Read(text, out bool shoulder)) { ShoulderHeard.Hear(from, shoulder); return true; }
            if (StanceWalk.Read(text, out bool stance)) { StanceHeard.Hear(from, stance); return true; }
            if (CutHeard.Read(text, out bool cutting)) { CutHeard.Hear(from, cutting); return true; }
            if (BodyYield.ReadHands(text, out bool handsUp)) { YieldHeard.Hands(from, handsUp); return true; }
            if (BodyYield.ReadCower(text, out bool cowering)) { YieldHeard.Cower(from, cowering); return true; }
            if (BodyYield.ReadDrag(text, out bool pulled)) { YieldHeard.Drag(from, pulled); return true; }
            if (HorseGraze.Read(text, out uint graze)) { GrazeHeard.Hear(from, graze); return true; }
            if (HorseRoll.Read(text, out bool rolling)) { RollHeard.Hear(from, rolling); return true; }
            if (StudyPose.Read(text, out bool study)) { StudyHeard.Hear(from, study); return true; }
            if (GunTrick.Read(text, out uint twirl)) { TwirlHeard.Hear(from, twirl); return true; }
            if (HorsePat.Read(text, out bool pat)) { PatHeard.Hear(from, pat); return true; }
            if (GrappleHold.Read(text, out uint grip)) { GripHeard.Hear(from, grip); return true; }
            if (FatalFall.Read(text, out bool fatal)) { FatalHeard.Hear(from, fatal); return true; }
            if (HorseJack.Read(text, out bool jacked)) { JackHeard.Hear(from, jacked); return true; }
            if (PeltWear.Read(text, out int hide)) { HideHeard.Hear(from, hide); return true; }
            if (AnimalRank.Read(text, out int rare)) { RareHeard.Hear(from, rare); return true; }
            if (HorseWild.Read(text, out bool wild)) { WildHeard.Hear(from, wild); return true; }
            if (HorseBond.Read(text, out int bond)) { BondHeard.Hear(from, bond); return true; }
            if (HorsePace.Read(text, out int paceC, out int paceA, out int paceS, out int paceX)) { PaceHeard.Hear(from, paceC, paceA, paceS, paceX); return true; }
            if (HorseRings.Read(text, out int ringH, out int ringS)) { RingsHeard.Hear(from, ringH, ringS); return true; }
            if (HorseMud.Read(text, out int mud)) { MudHeard.Hear(from, mud); return true; }
            if (ItemUse.Read(text, out bool use)) { UseHeard.Hear(from, use); return true; }
            if (Holstered.Read(text, out bool sheath)) { SheathHeard.Hear(from, sheath); return true; }
            if (BombPlant.Read(text, out bool plant)) { PlantHeard.Hear(from, plant); return true; }
            if (HorseBreak.Read(text, out bool buck)) { BuckHeard.Hear(from, buck); return true; }
            if (WagonKnock.Read(text, out bool knock)) { KnockHeard.Hear(from, knock); return true; }
            if (BrawlStyle.Read(text, out uint style)) { StyleHeard.Hear(from, style); return true; }
            if (GettingUp.Read(text, out bool rise)) { RiseHeard.Hear(from, rise); return true; }
            if (LawRegions.Place(text, out string placeName)) { RememberPlace(placeName); return true; }
            if (ShopTill.Read(text, out long till)) { Till(till, true); return true; }
            if (DropStay.Read(text, out char fellKind, out Vec3 fellAt)) { GroundDrops.Hear(fellKind, fellAt); return true; }
            if (FishSchool.Read(text, out Vec3 school))
            {
                MarkAt(new Vector3(school.X, school.Y, school.Z), now, 90_000);
                CoopScript.Say("Co-op: a school of fish.");
                return true;
            }
            if (PhotoShot.Read(text, out Vec3 photo))
            {
                MarkAt(new Vector3(photo.X, photo.Y, photo.Z), now, 60_000);
                CoopScript.Say("Co-op: a photograph.");
                return true;
            }
            if (CampPitch.Read(text, out Vec3 camp))
            {
                MarkAt(new Vector3(camp.X, camp.Y, camp.Z), now, 180_000);
                CoopScript.Say("Co-op: a camp is pitched.");
                return true;
            }
            if (BaitSpot.Read(text, out Vec3 bait))
            {
                long baitCell = SessionBoard.Cell(bait.X, bait.Y, bait.Z);
                bool fresh = !Studied(baitCell);
                Study(baitCell, true);
                if (fresh)
                {
                    MarkAt(new Vector3(bait.X, bait.Y, bait.Z), now, 60_000);
                    CoopScript.Say("Co-op: bait is down.");
                }
                return true;
            }
            if (text == "calm") { HorseCalm.Hear(from, now); CoopScript.Say("Co-op: they calmed the horse."); return true; }
            if (text == "feed") { HorseFeed.Hear(from, now); CoopScript.Say("Co-op: they fed the horse."); return true; }
            if (text == "lead") { HorseLead.Hear(from, now); CoopScript.Say("Co-op: they are leading the horse."); return true; }
            if (text == "fuse") { FuseHeard.Hear(from, now); CoopScript.Say("Co-op: the fuse is lit."); return true; }
            if (AmmoShare.Read(text, out uint ammoHash)) { AmmoHeard.Hear(from, ammoHash); return true; }
            if (Sling.Read(text, out uint slingHash)) { SlingHeard.Hear(from, slingHash); return true; }
            if (Haul.Read(text, out uint haulModel)) { HaulHeard.Hear(from, haulModel); return true; }
            if (text == "eye") { EyeShare.Hear(from, now); return true; }
            if (WheelShare.Read(text, out int wheel, out float wx, out float wy, out float wz)) { WheelHeard.Hear(wheel, wx, wy, wz); return true; }
            if (text == "eye off") { EyeShare.Off(from); return true; }
            if (text == "rope") { CoopScript.Say("Co-op: that is a reinforced rope."); return true; }
            if (MercyTake.Read(text, out long mercyCell))
            {
                bool fresh = !_mercy.ContainsKey(mercyCell);
                Mercy(mercyCell, true);
                if (fresh) CoopScript.Say("Co-op: they showed mercy.");
                return true;
            }
            if (text == "order mount") { CoopScript.Say("Co-op: they said to get on the horse."); return true; }
            if (text != null && text.StartsWith("claim "))
            {
                LootHere(text);
                return true;
            }
            if (text != null && text.StartsWith("hide "))
            {
                RememberHide(text, now);
                return true;
            }
            if (text == "rest")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                if (ped != 0) Morning(ped);
                return true;
            }
            if (text != null && text.StartsWith("bleed "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1) CoopScript.Say("Co-op: they bleed out in " + bits[1] + " s.");
                if (bits.Length >= 5
                    && float.TryParse(bits[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float bx)
                    && float.TryParse(bits[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float by)
                    && float.TryParse(bits[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float bz)
                    && Math.Abs(bx) < 20000f && Math.Abs(by) < 20000f)
                    MarkAt(new Vector3(bx, by, bz), now, 30_000);
                return true;
            }
            if (text == "ask") { CoopScript.Say("Co-op: the law is asking around where your partner is."); return true; }
            if (text == "mask") { CoopScript.Say("Co-op: your partner covered their face."); return true; }
            if (text == "face") { CoopScript.Say("Co-op: your partner's face is showing."); return true; }
            if (text == "bribe") { ClearLaw(bounty: true); CoopScript.Say("Co-op: your partner paid off the law."); return true; }
            if (text != null && text.StartsWith("bounty "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dollars) && dollars > 0)
                    CoopScript.Say("Co-op: their bounty is " + Money.Dollars(dollars * 100) + ".");
                return true;
            }
            if (text == "surrender") { ClearLaw(bounty: false); CoopScript.Say("Co-op: your partner surrendered."); return true; }
            if (text == "pay") { ClearLaw(bounty: true); CoopScript.Say("Co-op: your partner paid off their bounty."); return true; }
            if (PingShare.Read(text, out string pingWord, out float px, out float py, out float pz))
            {
                MarkAt(new Vector3(px, py, pz), now, 60_000);
                CoopScript.Say("Co-op: they marked " + pingWord + ".");
                return true;
            }
            if (text != null && text.StartsWith("fish "))
            {
                if (SpotOf(text, out Vector3 water))
                {
                    SessionBoard.Take(_claims, SessionBoard.Cell(water.X, water.Y, water.Z));
                    CoopScript.Say("Co-op: that water is already fished.");
                }
                return true;
            }
            if (text != null && text.StartsWith("event "))
            {
                if (!SpotOf(text, out Vector3 spot)) return false;
                var bits = text.Split(' ');
                int hour = 0;
                if (bits.Length > 4) int.TryParse(bits[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out hour);
                PlaceMark(spot, now, 20 * 60 * 1000);
                CoopScript.Say("Co-op: this hour — " + SessionBoard.EventAt(hour) + ".");
                return true;
            }
            if (text == null || (!text.StartsWith("field ") && !text.StartsWith("mark "))) return false;
            var f = text.Split(' ');
            if (f.Length < 4) return false;
            if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) return false;
            if (text.StartsWith("field ")) SessionBoard.Take(_claims, SessionBoard.Cell(x, y, z));
            var at = new Vector3(x, y, z);
            foreach (var m in _marks)
                if (m.At.DistanceTo(at) < 4f) return true;
            int blip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_OBJECTIVE"), at);
            Blips.Note(blip);
            if (blip != 0) Blips.Mine.Add(blip);
            _marks.Add(new Mark { At = at, Blip = blip, Until = now + 90000 });
            if (_marks.Count > 12) Drop(0);
            if (!_markSaid) { _markSaid = true; CoopScript.Log("field: a plant or an animal she studied is on your map"); }
            return true;
        }

        public static void Clear()
        {
            while (_marks.Count > 0) Drop(0);
        }

        static void Morning(int ped)
        {
            CLOCK.SET_CLOCK_TIME(6, 30, 0);
            ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, 0, 100);
            ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, 1, 100);
            ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, 2, 100);
            int horse = Game.Player.ActiveHorse?.Handle ?? 0;
            if (Peds.Exists(horse))
            {
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(horse, 0, 100);
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(horse, 1, 100);
            }
            CoopScript.Say("Co-op: slept until morning.");
        }

        static string Field(Vector3 at) =>
            "field " + at.X.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Y.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Z.ToString("0.##", CultureInfo.InvariantCulture);

        static bool NearInn(Vector3 pos, out Inn inn)
        {
            inn = default;
            float best = Door;
            bool found = false;
            foreach (var i in Inns)
            {
                float d = pos.DistanceTo(i.At);
                if (d < best) { best = d; inn = i; found = true; }
            }
            return found;
        }

        static void FadeMarks(long now)
        {
            for (int i = _marks.Count - 1; i >= 0; i--)
                if (now >= _marks[i].Until) Drop(i);
        }

        static void Drop(int i)
        {
            int b = _marks[i].Blip;
            Blips.Remove(ref b);
            _marks.RemoveAt(i);
        }

        public static bool Command(ServerLink link, string text, long now)
        {
            if (link == null || string.IsNullOrEmpty(text) || text[0] != '/') return false;
            string w = text.Substring(1).Trim().ToLowerInvariant();
            int q = SessionBoard.Quick(w);
            if (q >= 0)
            {
                string line = PossePlay.SayLine(q);
                if (line != null) link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, line);
                CoopScript.Say("Co-op: " + w);
                return true;
            }
            if (w == "board" || w == "daily" || w == "event")
            {
                var day = DateTime.Now;
                var three = SessionBoard.Three(day.DayOfYear);
                CoopScript.Say("Co-op: today — " + three[0] + ", " + three[1] + ", " + three[2]
                    + ". This hour: " + SessionBoard.EventAt(day.Hour) + ".");
                return true;
            }
            if (w == "parley")
            {
                PlayerTruce.Start();
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "parley");
                CoopScript.Say("Co-op: hold fire for 60 seconds");
                return true;
            }
            if (w == "ff")
            {
                PlayerTruce.FriendlyFire = !PlayerTruce.FriendlyFire;
                CoopScript.Say("Co-op: " + PlayerTruce.FireLabel);
                return true;
            }
            if (w == "ready")
            {
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "ready");
                CoopScript.Say("Co-op: you are ready.");
                return true;
            }
            if (w.StartsWith("payout"))
            {
                CoopScript.Say("Co-op: a $10 take splits to " + (SessionBoard.Share(1000, 2) / 100f).ToString("0.00") + " each.");
                return true;
            }
            if (w == "heat")
            {
                string where = string.IsNullOrEmpty(_place) ? "" : " in " + _place;
                CoopScript.Say(string.IsNullOrEmpty(_heat) ? "Co-op: no heat on you." : "Co-op: last heat was " + _heat + where + ".");
                return true;
            }
            if (w == "mask")
            {
                Masked = !Masked;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Masked ? "mask" : "face");
                CoopScript.Say(Masked ? "Co-op: your face is covered." : "Co-op: your face is showing.");
                return true;
            }
            if (w == "bribe")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission keeps its own law."); return true; }
                int bounty = 0;
                try { bounty = LAW.GET_BOUNTY(PLAYER.PLAYER_ID()); } catch (Exception) { }
                int price = LawDispatch.BribeCents(bounty);
                if (!Money.Take(price)) { CoopScript.Say("Co-op: a bribe costs " + Money.Dollars(price) + "."); return true; }
                try
                {
                    LAW.CLEAR_WANTED_SCORE(PLAYER.PLAYER_ID());
                    LAW.CLEAR_BOUNTY(PLAYER.PLAYER_ID());
                }
                catch (Exception) { }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "bribe");
                CoopScript.Say("Co-op: you paid " + Money.Dollars(price) + " and the heat is off.");
                return true;
            }
            if (w == "surrender" || w == "pay")
            {
                try
                {
                    LAW.CLEAR_WANTED_SCORE(PLAYER.PLAYER_ID());
                    if (w == "pay") LAW.CLEAR_BOUNTY(PLAYER.PLAYER_ID());
                }
                catch (Exception) { }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, w);
                CoopScript.Say(w == "pay" ? "Co-op: bounty cleared on your screen." : "Co-op: you surrendered.");
                return true;
            }
            if (w == "stay" || w == "mount")
            {
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "order " + w);
                CoopScript.Say(w == "stay" ? "Co-op: hold here." : "Co-op: get on the horse.");
                return true;
            }
            if (w == "step")
            {
                string line = MissionAssist.Shown;
                CoopScript.Say(string.IsNullOrEmpty(line) ? "Co-op: there is no objective on the host's card." : "Co-op: " + line);
                return true;
            }
            return RolePlay.Command(link, w, now);
        }

        public static bool NearestMark(Vector3 pos, out float metres)
        {
            metres = float.MaxValue;
            foreach (var m in _marks)
            {
                float d = m.At.DistanceTo(pos);
                if (d < metres) metres = d;
            }
            return metres < 500f;
        }

        public static string Heat => _heat;
        static string _heat;
        static string _place;
        public static bool Masked { get; private set; }

        public static void RememberHeat(string name)
        {
            if (!string.IsNullOrEmpty(name)) _heat = name;
        }

        static readonly Dictionary<long, bool> _tills = new Dictionary<long, bool>();
        static readonly Dictionary<long, bool> _mercy = new Dictionary<long, bool>();
        static readonly Dictionary<long, bool> _study = new Dictionary<long, bool>();

        public static bool Studied(long cell) => _study.ContainsKey(cell);

        public static int Study(long cell, bool fromPartner)
        {
            bool known = _study.TryGetValue(cell, out bool mine);
            int result = ShopTill.Claim(fromPartner, known, mine);
            if (!known) _study[cell] = !fromPartner;
            return result;
        }

        public static int Mercy(long cell, bool fromPartner)
        {
            bool known = _mercy.TryGetValue(cell, out bool mine);
            int result = ShopTill.Claim(fromPartner, known, mine);
            if (!known) _mercy[cell] = !fromPartner;
            return result;
        }

        public static int Till(long cell, bool fromPartner)
        {
            bool known = _tills.TryGetValue(cell, out bool mine);
            int result = ShopTill.Claim(fromPartner, known, mine);
            if (!known) _tills[cell] = !fromPartner;
            return result;
        }

        public static bool RememberPlace(string place)
        {
            if (string.IsNullOrEmpty(place) || place == _place) return false;
            _place = place;
            _regionHere = true;
            return true;
        }

        static bool _regionHere;

        // The host says a region when it changes, and again after the party has ridden out of it.
        public static bool NoteRegion(string place)
        {
            bool send = LawRegions.Say(place, _place, _regionHere);
            _regionHere = !string.IsNullOrEmpty(place);
            if (!send) return false;
            _place = place;
            return true;
        }

        public static void Bleed(ServerLink link, int seconds, long now)
        {
            if (link == null || seconds < 0 || now - _bleedMs < 8000) return;
            _bleedMs = now;
            int ped = PLAYER.PLAYER_PED_ID();
            var pos = ped == 0 ? new Vector3() : Peds.Position(ped);
            string where = ped == 0 ? "" : " " + pos.X.ToString("0.0", CultureInfo.InvariantCulture)
                + " " + pos.Y.ToString("0.0", CultureInfo.InvariantCulture)
                + " " + pos.Z.ToString("0.0", CultureInfo.InvariantCulture);
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "bleed " + seconds.ToString(CultureInfo.InvariantCulture) + where);
        }

        static long _bleedMs = -20000;
        static long _markMs;

        static void DeadEyeMark(ServerLink link, long now)
        {
            if (link == null || MissionProbe.StoryMission || MissionProbe.WeaponQuiet || now - _markMs < 1500) return;
            float eye = 100f;
            try { eye = PLAYER._GET_PLAYER_DEAD_EYE(PLAYER.PLAYER_ID()); } catch (Exception) { return; }
            if (eye <= 0f || eye >= 99f) return;
            int aimed = 0;
            unsafe
            {
                if (!PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(PLAYER.PLAYER_ID(), &aimed) || !Peds.Exists(aimed)) return;
            }
            _markMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("mark", Peds.Position(aimed)));
        }

        static readonly HashSet<long> _claims = new HashSet<long>();
        static readonly Dictionary<long, long> _hides = new Dictionary<long, long>();
        static long _hideScan;

        static void ClaimSkin(ServerLink link, int ped)
        {
            int loot = 0, target = 0;
            try { loot = PED.GET_PED_LOOT_STATUS_MP(ped); } catch (Exception) { return; }
            if (loot < 1 || loot > 3) return;
            try { target = PED.GET_LOOTING_PICKUP_TARGET_ENTITY(ped); } catch (Exception) { return; }
            Vector3 at;
            if (target != 0 && Peds.Exists(target)) at = Peds.Position(target);
            else at = Peds.Position(ped);
            long cell = SessionBoard.Cell(at.X, at.Y, at.Z);
            if (!SessionBoard.Take(_claims, cell)) return;
            int quality = -1;
            if (target != 0 && Peds.Exists(target))
            {
                try { quality = PED._GET_PED_QUALITY(target); } catch (Exception) { quality = -1; }
            }
            if (quality > 0 && target != 0 && !MissionProbe.StoryMission && !MissionProbe.EntityHold
                && !MissionProbe.InMissionScene && !MissionProbe.ReleaseTick)
            {
                try
                {
                    uint cause = PED.GET_PED_CAUSE_OF_DEATH(target);
                    if (_ruinDynamite == 0)
                    {
                        _ruinDynamite = MISC.GET_HASH_KEY("WEAPON_THROWN_DYNAMITE");
                        _ruinMolotov = MISC.GET_HASH_KEY("WEAPON_THROWN_MOLOTOV");
                        _varmint = MISC.GET_HASH_KEY("WEAPON_RIFLE_VARMINT");
                    }
                    bool small = Hunting.Points(ENTITY.GET_ENTITY_MODEL(target)) == 1;
                    bool gun = WEAPON.IS_WEAPON_A_GUN(cause);
                    bool bow = WEAPON.IS_WEAPON_BOW(cause);
                    bool ruined = cause != 0 && (WEAPON.IS_WEAPON_SHOTGUN(cause) || cause == _ruinDynamite || cause == _ruinMolotov
                        || PeltRule.WrongGun(small, gun, bow, cause == _varmint));
                    quality = SessionBoard.Ruin(quality, ruined);
                }
                catch (Exception) { }
            }
            if (quality >= 0) RolePlay.NoteStar(quality);
            string stars = quality >= 0 ? SessionBoard.Star(quality) : null;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("claim", at, stars));
            CoopScript.Log("claim: this carcass is taken" + (stars == null ? "" : " (" + stars + ")"));
        }

        static void Hideout(ServerLink link, int ped, Vector3 pos, long now)
        {
            if (MissionProbe.StoryMission || now - _hideScan < 5000) return;
            _hideScan = now;
            int dead = 0, live = 0, seen = 0;
            foreach (int h in EntityScan.Peds(new[] { pos }, 22f))
            {
                if (++seen > 24) break;
                if (!Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || !PED.IS_PED_HUMAN(h)) continue;
                if (ENTITY.IS_ENTITY_DEAD(h)) dead++;
                else if (PED.IS_PED_IN_COMBAT(h, ped)) live++;
            }
            if (dead < 3 || live > 0) return;
            long cell = SessionBoard.Cell(pos.X, pos.Y, pos.Z);
            if (_hides.TryGetValue(cell, out long at) && SessionBoard.HideoutHot(at, now)) return;
            _hides[cell] = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("hide", pos));
            CoopScript.Say("Co-op: this camp stays clear for 20 minutes.");
        }

        static void LootHere(string text)
        {
            if (!SpotOf(text, out Vector3 at)) return;
            if (Held()) return;
            var bits = (text ?? "").Split(' ');
            int quality = bits.Length >= 5 ? SessionBoard.StarOf(bits[4]) : -1;
            bool named = bits.Length >= 5 && (bits[4] == "poor" || bits[4] == "good" || bits[4] == "perfect");
            foreach (int h in EntityScan.Peds(new[] { at }, 6f))
            {
                if (!Peds.Exists(h) || !ENTITY.IS_ENTITY_DEAD(h)) continue;
                try
                {
                    if (named) PED._SET_PED_QUALITY(h, quality);
                    ENTITY._SET_ENTITY_FULLY_LOOTED(h, true);
                }
                catch (Exception) { }
            }
        }

        static void RememberHide(string text, long now)
        {
            if (!SpotOf(text, out Vector3 at)) return;
            _hides[SessionBoard.Cell(at.X, at.Y, at.Z)] = now;
        }

        static uint _fish, _ruinDynamite, _ruinMolotov, _varmint;

        static void ClaimFish(ServerLink link, Vector3 pos)
        {
            uint model = Carrying.HeldModel;
            if (!Fish.Is(model)) { if (model == 0) _fish = 0; return; }
            if (model == _fish) return;
            _fish = model;
            long cell = SessionBoard.Cell(pos.X, pos.Y, pos.Z);
            if (!SessionBoard.Take(_claims, cell))
            {
                CoopScript.Say("Co-op: that water is already fished.");
                return;
            }
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("fish", pos));
            RolePlay.Caught(link);
            CoopScript.Log("fish: this spot is taken");
        }

        static long _coreMs = -20000;

        static void ShareCores(ServerLink link, int ped, long now)
        {
            if (link == null || now - _coreMs < 8000) return;
            _coreMs = now;
            try
            {
                int h = ATTRIBUTE._GET_ATTRIBUTE_CORE_VALUE(ped, 0);
                int s = ATTRIBUTE._GET_ATTRIBUTE_CORE_VALUE(ped, 1);
                int d = ATTRIBUTE._GET_ATTRIBUTE_CORE_VALUE(ped, 2);
                int clamp(int v) => v < 0 ? 0 : v > 100 ? 100 : v;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere,
                    "core " + clamp(h).ToString(CultureInfo.InvariantCulture)
                    + " " + clamp(s).ToString(CultureInfo.InvariantCulture)
                    + " " + clamp(d).ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception) { }
        }

        static int _hour = -1;

        static unsafe void HourRoad(ServerLink link, int ped, Vector3 pos, long now)
        {
            if (link == null || !link.IAmHost || MissionProbe.StoryMission) return;
            int hour = DateTime.Now.Hour;
            if (hour == _hour) return;
            _hour = hour;
            float heading = 0f;
            try { heading = ENTITY.GET_ENTITY_HEADING(ped); } catch (Exception) { }
            double r = heading * Math.PI / 180.0;
            var ahead = pos + new Vector3((float)Math.Sin(r) * 180f, (float)Math.Cos(r) * 180f, 0f);
            float* node = stackalloc float[6];
            bool road = false;
            try { road = PATHFIND.GET_CLOSEST_VEHICLE_NODE(ahead, (Vector3*)node, 1, 3f, 0f); } catch (Exception) { road = false; }
            var at = road ? new Vector3(node[0], node[2], node[4]) : ahead;
            if (at.X * at.X + at.Y * at.Y < 1f) at = ahead;
            PlaceMark(at, now, 20 * 60 * 1000);
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("event", at, hour.ToString(CultureInfo.InvariantCulture)));
            CoopScript.Say("Co-op: this hour — " + SessionBoard.EventAt(hour) + ".");
            CoopScript.Log("hour: " + SessionBoard.EventAt(hour));
        }

        public static void MarkAt(Vector3 at, long now, int lifeMs) => PlaceMark(at, now, lifeMs);

        // The same ending on this screen. A story mission keeps the host's law.
        static void ClearLaw(bool bounty)
        {
            if (MissionProbe.StoryMission) return;
            try
            {
                int player = PLAYER.PLAYER_ID();
                LAW.CLEAR_WANTED_SCORE(player);
                if (bounty) LAW.CLEAR_BOUNTY(player);
            }
            catch (Exception) { }
        }

        static void PlaceMark(Vector3 at, long now, int lifeMs)
        {
            foreach (var m in _marks)
                if (m.At.DistanceTo(at) < 4f) return;
            int blip = 0;
            try { blip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_OBJECTIVE"), at); } catch (Exception) { blip = 0; }
            Blips.Note(blip);
            if (blip != 0) Blips.Mine.Add(blip);
            _marks.Add(new Mark { At = at, Blip = blip, Until = now + lifeMs });
        }

        static string Spot(string kind, Vector3 at, string extra = null) =>
            kind + " " + at.X.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Y.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Z.ToString("0.##", CultureInfo.InvariantCulture)
            + (string.IsNullOrEmpty(extra) ? "" : " " + extra);

        static bool SpotOf(string text, out Vector3 at)
        {
            at = default;
            var f = (text ?? "").Split(' ');
            if (f.Length < 4) return false;
            if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) return false;
            at = new Vector3(x, y, z);
            return true;
        }

        static bool Pressed(uint control) =>
            PAD.IS_CONTROL_JUST_PRESSED(0, control) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, control);

        static bool Held() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || Cutscenes.Playing
            || CoopScript.DoorShop();
    }
}
