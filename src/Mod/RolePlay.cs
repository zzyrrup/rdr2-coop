// Trader goods, a wagon load, a mash, a collector week, and camp games.
// Notices stay atmosphere text. No new packet, and no ped is created for the law.
using System;
using System.Collections.Generic;
using System.Globalization;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class RolePlay
    {
        static int _goods, _wagon, _prisoners, _bottles, _collects, _caught, _stars, _insured, _stabled;
        static int _bank, _jobs, _rank, _poster, _animals, _sprayed, _ridden, _saddleMs;
        static long _rideMs, _fedMs;
        static Vector3 _rideAt;
        static bool _rideHad;
        static string _pamphlet = "";
        static readonly HashSet<string> _legends = new HashSet<string>();
        static bool _sprayHook;
        public static int Goods => _goods;
        static long _mashAt, _soldMs, _wrestleUntil, _feudAt, _defenseAt, _kingsUntil;
        static bool _feudPrev, _feudNoted, _defensePrev, _defenseNoted, _kingsOut;
        static int _myKings = -1, _theirKings = -1, _myHonor, _theirHonor;
        static string _posse = "", _horseName = "";
        static int _wrestlePress, _myWrestle = -1, _theirWrestle = -1;
        static float _myShoes = -1f, _theirShoes = -1f;
        static uint _interact;

        public static void NoteStar(int quality)
        {
            if (quality < 0) quality = 0;
            if (quality > 2) quality = 2;
            _stars = quality;
        }

        public static void Caught(ServerLink link)
        {
            if (link == null) return;
            _caught++;
            SendCount(link, "caught", _caught);
        }

        public static void Gathered(ServerLink link)
        {
            int next = SessionRoles.Collect(_collects);
            if (next == _collects) return;
            _collects = next;
            var day = DateTime.Now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "set " + SessionRoles.Week(day.DayOfYear) + " " + _collects.ToString(CultureInfo.InvariantCulture));
        }

        public static void Tick(ServerLink link, int ped, long now)
        {
            if (link != null && _feudAt != 0 && !SessionRoles.FeudOn(_feudAt, now))
            {
                _feudAt = 0;
                PlayerTruce.FriendlyFire = _feudPrev;
                if (!_feudNoted) { _feudNoted = true; CoopScript.Say("Co-op: the feud is over."); }
            }
            if (link != null && _defenseAt != 0 && !CampLife.DefenseOn(_defenseAt, now))
            {
                _defenseAt = 0;
                if (_feudAt == 0) PlayerTruce.FriendlyFire = _defensePrev;
                if (!_defenseNoted) { _defenseNoted = true; CoopScript.Say("Co-op: defensive is off."); }
            }
            HookSpray();
            WatchSpray(link);
            WatchRide(ped, now);
            WatchHorse(link);
            WatchSpook(link, ped, now);
            WatchHop(link, ped, now);
            WatchTeam(link, ped, now);
            WatchShoulder(link, ped, now);
            WatchStance(link, ped, now);
            WatchCut(link, ped, now);
            WatchYield(link, ped, now);
            WatchGraze(link, ped, now);
            WatchStudy(link, ped, now);
            WatchTwirl(link, ped, now);
            WatchPat(link, ped, now);
            WatchGrip(link, ped, now);
            WatchFatal(link, ped, now);
            WatchJack(link, ped, now);
            WatchHide(link, ped, now);
            WatchWild(link, ped, now);
            WatchBond(link, ped, now);
            WatchPace(link, ped, now);
            WatchRings(link, ped, now);
            WatchMud(link, ped, now);
            WatchUse(link, ped, now);
            WatchSheath(link, ped, now);
            WatchPlant(link, ped, now);
            WatchBuck(link, ped, now);
            WatchKnock(link, ped, now);
            WatchStyle(link, ped, now);
            WatchRise(link, ped, now);
            WatchChest(link, ped, now);
            WatchKings(link, ped, now);
            if (link == null || _wrestleUntil == 0 || MissionProbe.StoryMission) return;
            if (_interact == 0) _interact = MISC.GET_HASH_KEY("INPUT_CONTEXT_A");
            if (now < _wrestleUntil)
            {
                if (_interact != 0 && (PAD.IS_CONTROL_JUST_PRESSED(0, _interact) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, _interact)))
                    _wrestlePress++;
                return;
            }
            _myWrestle = _wrestlePress;
            _wrestleUntil = 0;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "wrestle " + _myWrestle.ToString(CultureInfo.InvariantCulture));
            CoopScript.Say("Co-op: you put in " + _myWrestle.ToString(CultureInfo.InvariantCulture) + " presses.");
            JudgeWrestle();
        }

        public static bool Command(ServerLink link, string w, long now)
        {
            if (link == null || string.IsNullOrEmpty(w)) return false;
            if (w == "donate")
            {
                int next = SessionRoles.Donate(_goods, _stars);
                if (next == _goods) { CoopScript.Say("Co-op: the goods bar is full."); return true; }
                _goods = next;
                SendCount(link, "goods", _goods);
                NoteJob(link);
                CoopScript.Say("Co-op: goods " + _goods.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "wagon")
            {
                if (NearDraft(PLAYER.PLAYER_PED_ID()) == 0) { CoopScript.Say("Co-op: stand by a wagon."); return true; }
                int cargo = SessionRoles.Stow(_wagon, _goods);
                if (cargo == _wagon) { CoopScript.Say(_goods <= 0 ? "Co-op: donate a carcass first." : "Co-op: the wagon is full."); return true; }
                _wagon = cargo;
                _goods = SessionRoles.AfterStow(_goods);
                SendCount(link, "wagon", _wagon);
                SendCount(link, "goods", _goods);
                CoopScript.Say("Co-op: the wagon holds " + _wagon.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "lock")
            {
                int wagon = NearDraft(PLAYER.PLAYER_PED_ID());
                if (wagon == 0) { CoopScript.Say("Co-op: stand by a wagon."); return true; }
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission keeps its own prisoners."); return true; }
                if (_prisoners >= SessionRoles.PrisonersMax) { CoopScript.Say("Co-op: the wagon already holds two."); return true; }
                int body = HogtiedNear(PLAYER.PLAYER_PED_ID());
                if (body == 0) { CoopScript.Say("Co-op: a hogtied person has to be beside the wagon."); return true; }
                try { PED.SET_PED_INTO_VEHICLE(body, wagon, 1); } catch (Exception) { }
                _prisoners = SessionRoles.Prisoner(_prisoners);
                SendCount(link, "prisoners", _prisoners);
                CoopScript.Say("Co-op: the wagon holds " + _prisoners.ToString(CultureInfo.InvariantCulture) + " prisoner" + (_prisoners == 1 ? "" : "s") + ".");
                return true;
            }
            if (w == "sell")
            {
                int cents = SessionRoles.SaleCents(_goods);
                if (cents <= 0) { CoopScript.Say("Co-op: nothing to sell."); return true; }
                int mine = SessionBoard.Share(cents, 2);
                int theirs = cents - mine;
                if (!Money.Give(mine)) { CoopScript.Say("Co-op: the sale did not pay."); return true; }
                _goods = 0;
                _soldMs = now;
                SendCount(link, "goods", 0);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "sold " + theirs.ToString(CultureInfo.InvariantCulture));
                NoteJob(link);
                CoopScript.Say("Co-op: you took " + Money.Dollars(mine) + ".");
                return true;
            }
            if (w == "tonic")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission keeps its own cores."); return true; }
                if (!Money.Take(SessionRoles.TonicCost)) { CoopScript.Say("Co-op: a tonic costs " + Money.Dollars(SessionRoles.TonicCost) + "."); return true; }
                Boost(10);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "tonic");
                CoopScript.Say("Co-op: you drank a tonic.");
                return true;
            }
            if (w == "bitter")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission keeps its own cores."); return true; }
                if (!Money.Take(SessionRoles.TonicCost)) { CoopScript.Say("Co-op: a bitter costs " + Money.Dollars(SessionRoles.TonicCost) + "."); return true; }
                Core(2, 15);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "bitter");
                CoopScript.Say("Co-op: you drank a bitter.");
                return true;
            }
            if (w == "hearty")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission keeps its own cores."); return true; }
                if (!Money.Take(SessionRoles.TonicCost)) { CoopScript.Say("Co-op: seasoned big game costs " + Money.Dollars(SessionRoles.TonicCost) + "."); return true; }
                Core(0, 20);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "hearty");
                CoopScript.Say("Co-op: you ate seasoned big game.");
                return true;
            }
            if (w == "card")
            {
                string card = SessionRoles.Card(DateTime.Now.DayOfYear);
                if (!MissionProbe.StoryMission)
                {
                    if (card == "Focus") Core(2, 10);
                    else if (card == "Iron Lung") Core(1, 10);
                    else Core(0, 10);
                }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "card " + card);
                CoopScript.Say("Co-op: today's card is " + card + ".");
                return true;
            }
            if (w == "feud")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission is not a feud."); return true; }
                _feudPrev = PlayerTruce.FriendlyFire;
                _feudAt = now;
                _feudNoted = false;
                PlayerTruce.FriendlyFire = true;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "feud");
                CoopScript.Say("Co-op: the feud runs three minutes.");
                return true;
            }
            if (w == "mash")
            {
                if (_mashAt != 0 && !SessionRoles.MashReady(_mashAt, now)) { CoopScript.Say("Co-op: the mash is still working."); return true; }
                if (!Money.Take(SessionRoles.MashCost)) { CoopScript.Say("Co-op: a mash costs " + Money.Dollars(SessionRoles.MashCost) + "."); return true; }
                _mashAt = now;
                CoopScript.Say("Co-op: the mash needs a minute.");
                return true;
            }
            if (w == "bottle")
            {
                int next = SessionRoles.Bottle(_bottles, SessionRoles.MashReady(_mashAt, now));
                if (next == _bottles) { CoopScript.Say(_bottles >= SessionRoles.BottlesMax ? "Co-op: you are carrying all the bottles you can." : "Co-op: the mash is not ready."); return true; }
                _bottles = next;
                _mashAt = 0;
                SendCount(link, "bottles", _bottles);
                CoopScript.Say("Co-op: bottled. You are holding " + _bottles.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "drink")
            {
                int next = SessionRoles.Drink(_bottles);
                if (next == _bottles) { CoopScript.Say("Co-op: you have nothing bottled."); return true; }
                _bottles = next;
                SendCount(link, "bottles", _bottles);
                if (!MissionProbe.StoryMission) Core(0, 15);
                CoopScript.Say("Co-op: you drank. " + _bottles.ToString(CultureInfo.InvariantCulture) + " left.");
                return true;
            }
            if (w.StartsWith("wire "))
            {
                string msg = w.Substring(5).Trim();
                if (msg.Length == 0) { CoopScript.Say("Co-op: /wire your message."); return true; }
                if (msg.Length > 80) msg = msg.Substring(0, 80);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "wire " + msg);
                CoopScript.Say("Co-op: the wire is sent.");
                return true;
            }
            if (w == "ledger")
            {
                CoopScript.Say("Co-op: goods " + _goods.ToString(CultureInfo.InvariantCulture)
                    + ", wagon " + _wagon.ToString(CultureInfo.InvariantCulture)
                    + ", prisoners " + _prisoners.ToString(CultureInfo.InvariantCulture)
                    + ", bottles " + _bottles.ToString(CultureInfo.InvariantCulture)
                    + ", fish " + _caught.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "set")
            {
                var day = DateTime.Now;
                CoopScript.Say("Co-op: this week is " + SessionRoles.Week(day.DayOfYear) + ", " + _collects.ToString(CultureInfo.InvariantCulture) + " gathered.");
                return true;
            }
            if (w.StartsWith("stab"))
            {
                var parts = w.Split(' ');
                if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int finger) || finger < 1 || finger > 5)
                {
                    CoopScript.Say("Co-op: /stab 1 through 5.");
                    return true;
                }
                int seed = DateTime.Now.DayOfYear * 24 + DateTime.Now.Hour;
                bool hit = CampGames.HitKnife(seed, finger);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "stab " + finger.ToString(CultureInfo.InvariantCulture));
                CoopScript.Say(hit ? "Co-op: the knife got your finger." : "Co-op: you kept the finger.");
                return true;
            }
            if (w == "wrestle")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story mission is not an arm wrestle."); return true; }
                _wrestlePress = 0;
                _myWrestle = -1;
                _wrestleUntil = now + 8000;
                CoopScript.Say("Co-op: mash the interact key for 8 seconds.");
                return true;
            }
            if (w == "shoes")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                if (ped == 0 || !SessionLife.NearestMark(Peds.Position(ped), out float metres))
                {
                    CoopScript.Say("Co-op: throw toward the hour mark.");
                    return true;
                }
                _myShoes = metres;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "shoes " + metres.ToString("0.00", CultureInfo.InvariantCulture));
                CoopScript.Say("Co-op: your shoe landed " + metres.ToString("0.0", CultureInfo.InvariantCulture) + " m from the mark.");
                JudgeShoes();
                return true;
            }
            if (w == "line" || w == "pair" || w == "wedge")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                if (ped == 0) return true;
                var pos = Peds.Position(ped);
                float heading = 0f;
                try { heading = ENTITY.GET_ENTITY_HEADING(ped); } catch (Exception) { heading = 0f; }
                RideFormation.Slot(w, 1, out float right, out float back);
                var slot = RideFormation.Place(new Vec3(pos.X, pos.Y, pos.Z), heading, right, back);
                var at = new Vector3(slot.X, slot.Y, slot.Z);
                SessionLife.MarkAt(at, now, 90_000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("form " + w, at));
                CoopScript.Say("Co-op: " + w + " formation. The mark is your partner's place.");
                return true;
            }
            if (w == "insure")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story horse is not on this policy."); return true; }
                int horse = 0;
                try { horse = Game.Player.ActiveHorse?.Handle ?? 0; } catch (Exception) { horse = 0; }
                if (horse == 0) { CoopScript.Say("Co-op: whistle your horse first."); return true; }
                if (_insured == horse) { CoopScript.Say("Co-op: that horse is already covered."); return true; }
                if (!Money.Take(HorseYard.PremiumCents)) { CoopScript.Say("Co-op: insurance is " + Money.Dollars(HorseYard.PremiumCents) + "."); return true; }
                _insured = horse;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "insure");
                CoopScript.Say("Co-op: covered. A death pays " + Money.Dollars(HorseYard.CoverCents) + ".");
                return true;
            }
            if (w == "stable")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                var pos = ped == 0 ? new Vector3() : Peds.Position(ped);
                if (!HorseYard.AtYard(pos.X, pos.Y, pos.Z)) { CoopScript.Say("Co-op: ride to a stable."); return true; }
                int next = HorseYard.Keep(_stabled);
                if (next == _stabled) { CoopScript.Say("Co-op: the stable book is full."); return true; }
                _stabled = next;
                SendCount(link, "stable", _stabled);
                CoopScript.Say("Co-op: the book holds " + _stabled.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "yard")
            {
                CoopScript.Say("Co-op: the stable book holds " + _stabled.ToString(CultureInfo.InvariantCulture) + " of " + HorseYard.Slots.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "stew")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: Pearson has the pot."); return true; }
                if (!Money.Take(CampLife.StewCost)) { CoopScript.Say("Co-op: stew is " + Money.Dollars(CampLife.StewCost) + "."); return true; }
                Boost(20);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "stew");
                CoopScript.Say("Co-op: the stew is on.");
                return true;
            }
            if (w == "defense")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story fight is not defensive."); return true; }
                if (_feudAt != 0) { CoopScript.Say("Co-op: the feud is still on."); return true; }
                _defensePrev = PlayerTruce.FriendlyFire;
                _defenseAt = now;
                _defenseNoted = false;
                PlayerTruce.FriendlyFire = false;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "defense");
                CoopScript.Say("Co-op: defensive for two minutes.");
                return true;
            }
            if (w.StartsWith("posse "))
            {
                string name = CampLife.Clip(w.Substring(6), 24);
                if (name.Length == 0) { CoopScript.Say("Co-op: /posse a name."); return true; }
                _posse = name;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "posse " + name);
                CoopScript.Say("Co-op: the posse is " + name + ".");
                return true;
            }
            if (w.StartsWith("name "))
            {
                string name = CampLife.Clip(w.Substring(5), 16);
                if (name.Length == 0) { CoopScript.Say("Co-op: /name the horse."); return true; }
                _horseName = name;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "mount " + name);
                CoopScript.Say("Co-op: the horse is " + name + ".");
                return true;
            }
            if (w == "honor up" || w == "honor down")
            {
                _myHonor = w.EndsWith("up") ? 1 : -1;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "honor " + _myHonor.ToString(CultureInfo.InvariantCulture));
                CoopScript.Say(_myHonor > 0 ? "Co-op: you vote honor up." : "Co-op: you vote honor down.");
                JudgeHonor();
                return true;
            }
            if (w == "butcher")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                var pos = ped == 0 ? new Vector3() : Peds.Position(ped);
                if (!HorseYard.AtButcher(pos.X, pos.Y, pos.Z)) { CoopScript.Say("Co-op: ride to a butcher."); return true; }
                int pay = CampLife.ButcherPay(_goods);
                if (pay <= 0) { CoopScript.Say("Co-op: donate a carcass first."); return true; }
                int half = SessionBoard.Share(pay, 2);
                _goods = 0;
                SendCount(link, "goods", 0);
                if (Money.Give(half)) CoopScript.Say("Co-op: the butcher paid " + Money.Dollars(half) + ".");
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "sold " + half.ToString(CultureInfo.InvariantCulture));
                NoteJob(link);
                return true;
            }
            if (w == "eagle")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: eagle eye waits until the mission is over."); return true; }
                var at = AimMark();
                if (at == null) { CoopScript.Say("Co-op: aim at something first."); return true; }
                SessionLife.MarkAt(at.Value, now, 20000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Spot("form eagle", at.Value));
                CoopScript.Say("Co-op: eagle eye is on the map.");
                return true;
            }
            if (w == "kings")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story ride is not Sport of Kings."); return true; }
                int ped = PLAYER.PLAYER_PED_ID();
                bool up = false;
                try { up = ped != 0 && PED.IS_PED_ON_MOUNT(ped); } catch (Exception) { up = false; }
                if (!up) { CoopScript.Say("Co-op: get in the saddle."); return true; }
                _kingsUntil = now + CampLife.KingsMs;
                _kingsOut = false;
                _myKings = -1;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "kings go");
                CoopScript.Say("Co-op: stay mounted for a minute.");
                return true;
            }
            if (w == "nazar")
            {
                var day = DateTime.Now;
                string town = SessionWeek.NazarTown(day.DayOfYear);
                var at = SessionWeek.NazarAt(day.DayOfYear);
                SessionLife.MarkAt(new Vector3(at.X, at.Y, at.Z), now, 120_000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "nazar " + town);
                CoopScript.Say("Co-op: Madam Nazar is in " + town + ".");
                return true;
            }
            if (w == "coffee")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: the mission keeps its own cores."); return true; }
                if (!Money.Take(SessionWeek.CoffeeCents)) { CoopScript.Say("Co-op: coffee is " + Money.Dollars(SessionWeek.CoffeeCents) + "."); return true; }
                Boost(8);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "coffee");
                CoopScript.Say("Co-op: coffee is on.");
                return true;
            }
            if (w == "white")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story fight has no white flag."); return true; }
                if (_feudAt != 0) { CoopScript.Say("Co-op: the feud is still on."); return true; }
                PlayerTruce.StartFor(SessionWeek.WhiteMs);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "white");
                CoopScript.Say("Co-op: the white flag is up.");
                return true;
            }
            if (w == "bank")
            {
                CoopScript.Say("Co-op: the posse bank holds " + Money.Dollars(_bank) + ".");
                return true;
            }
            if (w.StartsWith("bank "))
            {
                if (!int.TryParse(w.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dollars) || dollars < 1 || dollars > 100)
                { CoopScript.Say("Co-op: /bank 1 to 100."); return true; }
                int cents = dollars * 100;
                if (!Money.Take(cents)) { CoopScript.Say("Co-op: you are short."); return true; }
                _bank = SessionWeek.Apply(_bank, cents);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "bank " + cents.ToString(CultureInfo.InvariantCulture));
                CoopScript.Say("Co-op: the bank holds " + Money.Dollars(_bank) + ".");
                return true;
            }
            if (w.StartsWith("draw "))
            {
                if (!int.TryParse(w.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dollars) || dollars < 1 || dollars > 100)
                { CoopScript.Say("Co-op: /draw 1 to 100."); return true; }
                int cents = dollars * 100;
                if (!SessionWeek.CanDraw(_bank, cents)) { CoopScript.Say("Co-op: the bank is short."); return true; }
                _bank = SessionWeek.Apply(_bank, -cents);
                Money.Give(cents);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "bank -" + cents.ToString(CultureInfo.InvariantCulture));
                CoopScript.Say("Co-op: the bank holds " + Money.Dollars(_bank) + ".");
                return true;
            }
            if (w == "rank")
            {
                CoopScript.Say("Co-op: role rank " + _rank.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (w == "pamphlet")
            {
                CoopScript.Say(_pamphlet.Length == 0 ? "Co-op: no pamphlet yet." : "Co-op: the posse knows " + _pamphlet + ".");
                return true;
            }
            if (w.StartsWith("pamphlet "))
            {
                string name = SessionWeek.Pamphlet(w.Substring(9));
                if (name == null) { CoopScript.Say("Co-op: express, split, incendiary, or small."); return true; }
                if (_pamphlet == name) { CoopScript.Say("Co-op: the posse already knows " + name + "."); return true; }
                _pamphlet = name;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "pamphlet " + name);
                CoopScript.Say("Co-op: the posse learned " + name + ".");
                return true;
            }
            if (w == "ping" || w.StartsWith("ping "))
            {
                string word = w == "ping" ? "here" : PingShare.Word(w.Substring(5).Trim());
                var aim = AimMark();
                int ped = PLAYER.PLAYER_PED_ID();
                if (aim == null && ped == 0) { CoopScript.Say("Co-op: nothing to mark."); return true; }
                var pos = aim ?? Peds.Position(ped);
                SessionLife.MarkAt(pos, now, 60_000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, PingShare.Line(word, pos.X, pos.Y, pos.Z));
                CoopScript.Say("Co-op: marked " + word + ".");
                return true;
            }
            if (w == "photo")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                var aim = AimMark();
                if (aim == null && ped == 0) { CoopScript.Say("Co-op: nowhere to stand."); return true; }
                var pos = aim ?? Peds.Position(ped);
                SessionLife.MarkAt(pos, now, 60_000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, PhotoShot.Line(pos.X, pos.Y, pos.Z));
                CoopScript.Say(aim != null ? "Co-op: the animal is in the photograph." : "Co-op: hold for the photograph.");
                return true;
            }
            if (w == "camp")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: the story camp is already there."); return true; }
                int ped = PLAYER.PLAYER_PED_ID();
                var pos = ped == 0 ? new Vector3() : Peds.Position(ped);
                SessionLife.MarkAt(pos, now, 180_000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, CampPitch.Line(pos.X, pos.Y, pos.Z));
                CoopScript.Say("Co-op: the camp is pitched.");
                return true;
            }
            if (w == "mercy")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story fight keeps its own end."); return true; }
                var at = AimMark();
                if (at == null) { CoopScript.Say("Co-op: aim at the animal."); return true; }
                long cell = SessionBoard.Cell(at.Value.X, at.Value.Y, at.Value.Z);
                int took = SessionLife.Mercy(cell, false);
                if (took == 1)
                {
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, MercyTake.Line(cell));
                    CoopScript.Say("Co-op: the mercy is yours.");
                }
                else if (took == 0) CoopScript.Say("Co-op: you already showed mercy there.");
                else CoopScript.Say("Co-op: that mercy is already taken.");
                return true;
            }
            if (w == "stats")
            {
                int animals = Stats.Get("kills.animal");
                int revives = Stats.Get("revives");
                int minutes = _saddleMs / 60000;
                CoopScript.Say("Co-op: " + animals.ToString(CultureInfo.InvariantCulture) + " animals, "
                    + revives.ToString(CultureInfo.InvariantCulture) + " revives, "
                    + _ridden.ToString(CultureInfo.InvariantCulture) + " m in the saddle ("
                    + minutes.ToString(CultureInfo.InvariantCulture) + " min).");
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rode " + _ridden.ToString(CultureInfo.InvariantCulture)
                    + " " + minutes.ToString(CultureInfo.InvariantCulture));
                return true;
            }
            if (w == "poster")
            {
                CoopScript.Say(_poster <= 0 ? "Co-op: no player bounty." : "Co-op: the poster is " + Money.Dollars(_poster) + ".");
                return true;
            }
            if (w.StartsWith("poster "))
            {
                if (!int.TryParse(w.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dollars) || dollars < 1 || dollars > 100)
                { CoopScript.Say("Co-op: /poster 1 to 100."); return true; }
                _poster = dollars * 100;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "poster " + _poster.ToString(CultureInfo.InvariantCulture));
                CoopScript.Say("Co-op: the poster is " + Money.Dollars(_poster) + ".");
                return true;
            }
            if (w == "lead")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story horse keeps its own lead."); return true; }
                int ped = PLAYER.PLAYER_PED_ID();
                int horse = 0;
                try
                {
                    if (ped != 0 && PED.IS_PED_ON_MOUNT(ped)) horse = PED.GET_MOUNT(ped);
                    if (horse == 0) horse = PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                }
                catch (Exception) { horse = 0; }
                if (ped == 0 || horse == 0 || !Peds.Exists(horse)) { CoopScript.Say("Co-op: your horse is not here."); return true; }
                try { TASK.TASK_LEAD_HORSE(ped, horse); }
                catch (Exception) { CoopScript.Say("Co-op: the horse did not follow."); return true; }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "lead");
                CoopScript.Say("Co-op: you are leading the horse.");
                return true;
            }
            if (w == "feed")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story horse keeps its own feed."); return true; }
                if (!HorseFeed.Ready(_fedMs, now)) { CoopScript.Say("Co-op: the horse is still chewing."); return true; }
                int horse = 0;
                try
                {
                    int ped = PLAYER.PLAYER_PED_ID();
                    if (ped != 0 && PED.IS_PED_ON_MOUNT(ped)) horse = PED.GET_MOUNT(ped);
                    if (horse == 0) horse = PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                }
                catch (Exception) { horse = 0; }
                if (horse == 0 || !Peds.Exists(horse)) { CoopScript.Say("Co-op: your horse is not here."); return true; }
                if (!Money.Take(HorseFeed.Cents)) { CoopScript.Say("Co-op: a feed is " + Money.Dollars(HorseFeed.Cents) + "."); return true; }
                try
                {
                    int max = PED.GET_PED_MAX_HEALTH(horse);
                    if (max > 0) ENTITY.SET_ENTITY_HEALTH(horse, max, 0);
                }
                catch (Exception) { }
                _fedMs = now;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "feed");
                CoopScript.Say("Co-op: the horse is fed.");
                return true;
            }
            if (w == "calm")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story horse keeps its own head."); return true; }
                int horse = 0;
                try
                {
                    int ped = PLAYER.PLAYER_PED_ID();
                    if (ped != 0 && PED.IS_PED_ON_MOUNT(ped)) horse = PED.GET_MOUNT(ped);
                    if (horse == 0) horse = PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                }
                catch (Exception) { horse = 0; }
                if (horse == 0 || !Peds.Exists(horse)) { CoopScript.Say("Co-op: your horse is not here."); return true; }
                try { TASK.TASK_HORSE_ACTION(horse, HorseCalm.Stop, 0, 0); }
                catch (Exception) { CoopScript.Say("Co-op: the horse did not settle."); return true; }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "calm");
                CoopScript.Say("Co-op: the horse is calm.");
                return true;
            }
            if (w.StartsWith("legend "))
            {
                string name = LegendBook.Clean(w.Substring(7));
                if (name == null) { CoopScript.Say("Co-op: /legend a name, letters only."); return true; }
                if (!LegendBook.Take(_legends, name)) { CoopScript.Say("Co-op: that legendary is already taken."); return true; }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "legend " + name);
                CoopScript.Say("Co-op: one " + name + " for the posse.");
                return true;
            }
            if (w == "bait")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story hunt keeps its own bait."); return true; }
                int ped = PLAYER.PLAYER_PED_ID();
                var pos = ped == 0 ? new Vector3() : Peds.Position(ped);
                long cell = SessionBoard.Cell(pos.X, pos.Y, pos.Z);
                int took = SessionLife.Study(cell, false);
                if (took != 1) { CoopScript.Say(took == 0 ? "Co-op: your bait is already there." : "Co-op: that bait is already down."); return true; }
                SessionLife.MarkAt(pos, now, 60_000);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, BaitSpot.Line(pos.X, pos.Y, pos.Z));
                CoopScript.Say("Co-op: the bait is down.");
                return true;
            }
            if (w == "sedate" || w == "sample")
            {
                if (MissionProbe.StoryMission) { CoopScript.Say("Co-op: a story animal is not a sample."); return true; }
                var at = AimMark();
                if (at == null) { CoopScript.Say("Co-op: aim at the animal."); return true; }
                long cell = SessionBoard.Cell(at.Value.X, at.Value.Y, at.Value.Z);
                int took = SessionLife.Study(cell, false);
                if (took != 1)
                {
                    CoopScript.Say(took == 0 ? "Co-op: you already did that." : "Co-op: that animal is already taken.");
                    return true;
                }
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, w + " " + cell.ToString(CultureInfo.InvariantCulture));
                CoopScript.Say(w == "sedate" ? "Co-op: you sedated it." : "Co-op: the sample is yours.");
                return true;
            }
            return false;
        }

        static void WatchKings(ServerLink link, int ped, long now)
        {
            if (link == null || _kingsUntil == 0 || _kingsOut) return;
            bool up = false;
            try { up = ped != 0 && PED.IS_PED_ON_MOUNT(ped); } catch (Exception) { up = false; }
            if (now < _kingsUntil && up) return;
            _kingsOut = true;
            _myKings = up ? 1 : 0;
            _kingsUntil = 0;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "kings " + _myKings.ToString(CultureInfo.InvariantCulture));
            CoopScript.Say(up ? "Co-op: you kept the saddle." : "Co-op: you left the saddle.");
            JudgeKings();
        }

        static void JudgeKings()
        {
            if (_myKings < 0 || _theirKings < 0) return;
            int r = CampLife.Kings(_myKings, _theirKings);
            CoopScript.Say(r > 0 ? "Co-op: you kept the saddle longer." : r < 0 ? "Co-op: they stayed on longer." : "Co-op: the saddle was a draw.");
            _myKings = _theirKings = -1;
        }

        static void JudgeHonor()
        {
            int v = CampLife.Honor(_myHonor, _theirHonor);
            if (v == 0) return;
            CoopScript.Say(v > 0 ? "Co-op: the posse votes honor up." : "Co-op: the posse votes honor down.");
            _myHonor = _theirHonor = 0;
        }

        static unsafe Vector3? AimMark()
        {
            int aimed = 0;
            try
            {
                if (PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(PLAYER.PLAYER_ID(), &aimed) && Peds.Exists(aimed))
                    return Peds.Position(aimed);
            }
            catch (Exception) { }
            return null;
        }

        static uint[] _chests;
        static long _chestMs, _chestSaid;

        static void WatchChest(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _chestMs < 700) return;
            if (MissionProbe.WeaponQuiet || MissionProbe.EntityHold || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            int loot = 0;
            try { loot = PED.GET_PED_LOOT_STATUS_MP(ped); }
            catch (Exception) { return; }
            if (loot < 1 || loot > 3) return;
            _chestMs = now;
            if (_chests == null)
            {
                _chests = new[]
                {
                    MISC.GET_HASH_KEY("p_chest01x"),
                    MISC.GET_HASH_KEY("p_chest02x"),
                    MISC.GET_HASH_KEY("p_trunk02x"),
                    MISC.GET_HASH_KEY("p_strongbox01x"),
                };
            }
            Vector3 at = Peds.Position(ped);
            int obj = 0;
            try
            {
                foreach (uint m in _chests)
                {
                    int found = OBJECT.GET_CLOSEST_OBJECT_OF_TYPE(at, ChestSpot.Reach, m, false, false, false);
                    if (found != 0 && ENTITY.DOES_ENTITY_EXIST(found)) { obj = found; break; }
                }
            }
            catch (Exception) { return; }
            if (obj == 0) return;
            Vector3 pos = Peds.Position(obj);
            if (!ChestSpot.Near(at.DistanceTo(pos))) return;
            long cell = SessionBoard.Cell(pos.X, pos.Y, pos.Z);
            int claim = SessionLife.Till(cell, false);
            if (claim == 1)
            {
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, ShopTill.Line(cell));
                CoopScript.Say("Co-op: the chest is yours.");
            }
            else if (claim < 0 && _chestSaid != cell)
            {
                _chestSaid = cell;
                CoopScript.Say("Co-op: that chest is already taken.");
            }
        }

        static long _spookMs;

        static void WatchSpook(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _spookMs < 4000) return;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            int horse = 0;
            bool rag = false, writhe = false, flee = false, shot = false;
            float gap = 99f;
            try
            {
                if (!PED.IS_PED_ON_MOUNT(ped))
                {
                    shot = PED.IS_PED_SHOOTING(ped);
                    if (!shot) return;
                    horse = PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                    if (horse == 0) horse = PED._GET_LAST_MOUNT(ped);
                    if (horse == 0 || !ENTITY.DOES_ENTITY_EXIST(horse) || ENTITY.IS_ENTITY_DEAD(horse)) return;
                    gap = Peds.Position(ped).DistanceTo(Peds.Position(horse));
                }
                else
                {
                    horse = PED.GET_MOUNT(ped);
                    if (horse == 0) return;
                    rag = PED.IS_PED_RAGDOLL(horse);
                    writhe = TASK.IS_PED_IN_WRITHE(horse);
                    flee = PED.IS_PED_FLEEING(horse);
                }
            }
            catch (Exception) { return; }
            if (shot)
            {
                if (!HorseSpook.NearShot(false, true, gap)) return;
            }
            else if (HorseSpook.Action(rag, writhe, flee) == 0) return;
            _spookMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "spook");
        }

        static long _hopMs;

        static void WatchHop(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _hopMs < 1200) return;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool mounted = false, jumping = false;
            try
            {
                mounted = PED.IS_PED_ON_MOUNT(ped);
                if (!mounted) return;
                int horse = PED.GET_MOUNT(ped);
                if (horse == 0 || ENTITY.IS_ENTITY_DEAD(horse)) return;
                jumping = PED.IS_PED_JUMPING(horse);
            }
            catch (Exception) { return; }
            if (!HorseHop.Takeoff(mounted, jumping)) return;
            _hopMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "hop");
        }

        static long _teamMs;
        static bool _teamShort;

        static void WatchTeam(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _teamMs < 2000) return;
            _teamMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            int expected = 0, actual = 0;
            bool counted = false;
            try
            {
                if (!PED.IS_PED_IN_ANY_VEHICLE(ped, false)) { _teamShort = false; return; }
                int veh = PED.GET_VEHICLE_PED_IS_IN(ped, false);
                if (veh == 0 || !VEHICLE.IS_DRAFT_VEHICLE(veh)) { _teamShort = false; return; }
                unsafe { counted = VEHICLE.GET_DRAFT_ANIMAL_COUNT(veh, &expected, &actual); }
            }
            catch (Exception) { return; }
            if (!counted) return;
            int index = TeamLoose.LooseIndex(expected, actual);
            if (index < 0) { _teamShort = false; return; }
            if (_teamShort) return;
            _teamShort = true;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, TeamLoose.Line(index));
        }

        static long _shoulderMs;
        static bool _shoulderOn;

        static void WatchShoulder(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _shoulderMs < 2000) return;
            _shoulderMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                if (PED.IS_PED_CARRYING_SOMETHING(ped))
                {
                    int carried = PED._GET_FIRST_ENTITY_PED_IS_CARRYING(ped);
                    if (carried != 0 && carried != ped && ENTITY.IS_ENTITY_A_PED(carried) && PED.IS_PED_HUMAN(carried))
                        on = ShoulderCarry.OnShoulder(ENTITY.GET_CARRIABLE_ENTITY_STATE(carried));
                }
            }
            catch (Exception) { return; }
            if (on == _shoulderOn) return;
            _shoulderOn = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, ShoulderCarry.Line(on));
        }

        static long _stanceMs;
        static bool _stanceOn;
        static uint _unarmed;

        static void WatchStance(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _stanceMs < 1000) return;
            _stanceMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                if (_unarmed == 0) _unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
                uint weapon = Peds.CurrentWeapon(ped);
                bool armed = weapon != 0 && weapon != _unarmed;
                bool action = PED.IS_PED_USING_ACTION_MODE(ped);
                bool first = CAM._IS_IN_FULL_FIRST_PERSON_MODE();
                on = StanceWalk.Ready(action, first, armed);
            }
            catch (Exception) { return; }
            if (on == _stanceOn) return;
            _stanceOn = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, StanceWalk.Line(on));
        }

        static long _cutMs;
        static bool _cutting;

        static void WatchCut(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _cutMs < 1000) return;
            _cutMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool cutting = false;
            try
            {
                int seen = 0;
                foreach (int h in EntityScan.Peds(new[] { Peds.Position(ped) }, 2.5f))
                {
                    if (++seen > 8) break;
                    if (h == ped || !Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) continue;
                    if (ShoulderCarry.Cutting(ENTITY.GET_CARRIABLE_ENTITY_STATE(h))) { cutting = true; break; }
                }
            }
            catch (Exception) { return; }
            if (cutting == _cutting) return;
            _cutting = cutting;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, CutHeard.Line(cutting));
        }

        static long _yieldMs;
        static bool _handsOn, _cowerOn, _pulledOn;

        static void WatchYield(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _yieldMs < 500) return;
            _yieldMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool hands = false, cower = false, pulled = false;
            try
            {
                hands = BodyYield.Hands(TASK.GET_IS_TASK_ACTIVE(ped, BodyYield.HandsTask));
                cower = BodyYield.Cowering(PED._IS_PED_COWERING(ped));
                pulled = BodyYield.Dragged(PED.IS_PED_BEING_DRAGGED(ped));
            }
            catch (Exception) { return; }
            if (hands != _handsOn)
            {
                _handsOn = hands;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, BodyYield.HandsLine(hands));
            }
            if (cower != _cowerOn)
            {
                _cowerOn = cower;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, BodyYield.CowerLine(cower));
            }
            if (pulled != _pulledOn)
            {
                _pulledOn = pulled;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, BodyYield.DragLine(pulled));
            }
        }

        static long _grazeMs;
        static uint _grazeHash;
        static bool _grazeSent;

        static void WatchGraze(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _grazeMs < 1000) return;
            _grazeMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            uint hash = 0;
            bool rolling = false;
            try
            {
                bool leading = TASK._IS_PED_LEADING_HORSE(ped);
                bool mounted = PED.IS_PED_ON_MOUNT(ped);
                int horse = 0;
                if (!leading && !mounted)
                {
                    horse = PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                    if (horse == 0) horse = PED._GET_LAST_MOUNT(ped);
                }
                if (horse != 0 && Peds.Exists(horse) && !ENTITY.IS_ENTITY_DEAD(horse))
                {
                    bool dead = false;
                    try { dead = ENTITY.IS_ENTITY_DEAD(horse); } catch (Exception) { dead = true; }
                    if (!dead && HorseRoll.Rolling(PED.IS_PED_RAGDOLL(horse), false))
                        rolling = true;
                    else
                    {
                        var action = OwnedWorld.ActionOf(horse, out uint scenario);
                        hash = HorseGraze.Resting(action == EntityAction.Scenario, scenario, ENTITY.GET_ENTITY_SPEED(horse)) ? scenario : 0;
                    }
                }
            }
            catch (Exception) { return; }
            if (!_grazeSent || hash != _grazeHash)
            {
                _grazeSent = true;
                _grazeHash = hash;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseGraze.Line(hash));
            }
            if (rolling != _rolling)
            {
                _rolling = rolling;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseRoll.Line(rolling));
            }
        }

        static bool _rolling;

        static long _studyMs;
        static bool _studying;

        static void WatchStudy(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _studyMs < 500) return;
            _studyMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                OwnedWorld.ActionOf(ped, out uint scenario);
                on = StudyPose.Inspecting(TASK.IS_PED_RUNNING_INSPECTION_TASK(ped), scenario);
            }
            catch (Exception) { return; }
            if (on == _studying) return;
            _studying = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, StudyPose.Line(on));
        }

        static long _twirlMs;
        static uint _twirl;
        static bool _twirlSent;

        static void WatchTwirl(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _twirlMs < 2000) return;
            _twirlMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            uint hash = 0;
            try { hash = WEAPON._GET_PED_GUN_SPINNING_EQUIPPED_KIT_EMOTE_TWIRL(ped); }
            catch (Exception) { return; }
            if (_twirlSent && hash == _twirl) return;
            _twirlSent = true;
            _twirl = hash;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, GunTrick.Line(hash));
        }

        static long _patMs;
        static bool _patting;

        static void WatchPat(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _patMs < 500) return;
            _patMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try { on = HorsePat.Patting(PED._IS_ANIMAL_INTERACTION_RUNNING(ped)); }
            catch (Exception) { return; }
            if (on == _patting) return;
            _patting = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorsePat.Line(on));
        }

        static long _gripMs;
        static uint _grip;
        static uint _gsFace, _gsBack, _gsWall, _gsDrag, _gsMounted;

        static void WatchGrip(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _gripMs < 400) return;
            _gripMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            if (_gsFace == 0)
            {
                _gsFace = MISC.GET_HASH_KEY("GS_FACE_TO_FACE");
                _gsBack = MISC.GET_HASH_KEY("GS_FACE_TO_BACK");
                _gsWall = MISC.GET_HASH_KEY("GS_FACE_TO_FACE_WALL");
                _gsDrag = MISC.GET_HASH_KEY("GS_DRAGGING");
                _gsMounted = MISC.GET_HASH_KEY("GS_MOUNTED");
            }
            uint style = 0;
            try
            {
                if (PED.GET_PED_IS_GRAPPLING(ped))
                {
                    uint got = PED._GET_PED_GRAPPLE_STYLE(ped);
                    if (GrappleHold.Known(got, _gsFace, _gsBack, _gsWall, _gsDrag, _gsMounted)) style = got;
                }
            }
            catch (Exception) { return; }
            if (style == _grip) return;
            _grip = style;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, GrappleHold.Line(style));
        }

        static long _fatalMs;
        static bool _fatal;

        static void WatchFatal(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _fatalMs < 400) return;
            _fatalMs = now;
            if (MissionProbe.InMissionScene || Cutscenes.Playing) return;
            bool on = false;
            try { on = FatalFall.Falling(PED.IS_PED_FATALLY_INJURED(ped), ENTITY.IS_ENTITY_DEAD(ped)); }
            catch (Exception) { return; }
            if (on == _fatal) return;
            _fatal = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, FatalFall.Line(on));
        }

        static long _jackMs;
        static bool _jacked;

        static void WatchJack(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _jackMs < 300) return;
            _jackMs = now;
            if (MissionProbe.InMissionScene || Cutscenes.Playing || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try { on = HorseJack.Off(PED.IS_PED_BEING_JACKED(ped), PED.IS_PED_ON_MOUNT(ped)); }
            catch (Exception) { return; }
            if (on == _jacked) return;
            _jacked = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseJack.Line(on));
        }

        static long _hideMs;
        static int _hide = -1;

        static void WatchHide(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _hideMs < 1000) return;
            _hideMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            int clean = -1, rank = -1;
            try
            {
                int loot = PED.GET_PED_LOOT_STATUS_MP(ped);
                if (loot >= 1 && loot <= 3)
                {
                    int target = PED.GET_LOOTING_PICKUP_TARGET_ENTITY(ped);
                    if (target != 0 && ENTITY.IS_ENTITY_A_PED(target) && !PED.IS_PED_HUMAN(target))
                    {
                        int got = PED._GET_PED_DAMAGE_CLEANLINESS(target);
                        if (PeltWear.Known(got)) clean = got;
                        int rarity = FLOCK._GET_ANIMAL_RARITY(target);
                        if (AnimalRank.Known(rarity)) rank = rarity;
                    }
                }
            }
            catch (Exception) { return; }
            if (rank >= 0 && rank != _rare)
            {
                _rare = rank;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, AnimalRank.Line(rank));
            }
            if (clean < 0 || clean == _hide) return;
            _hide = clean;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, PeltWear.Line(clean));
        }

        static int _rare = -1;

        static long _wildMs;
        static bool _wild;

        static void WatchWild(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _wildMs < 1000) return;
            _wildMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                int horse = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
                on = HorseWild.Untamed(horse != 0 && FLOCK._GET_ANIMAL_IS_WILD(horse), horse != 0);
            }
            catch (Exception) { return; }
            if (on == _wild) return;
            _wild = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseWild.Line(on));
        }

        static long _bondMs;
        static int _bond = -1;

        static void WatchBond(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _bondMs < 2000) return;
            _bondMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            int rank = -1;
            try
            {
                int horse = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
                if (horse != 0)
                {
                    int got = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorseBond.Index);
                    if (HorseBond.Known(got)) rank = got;
                }
            }
            catch (Exception) { return; }
            if (rank < 0 || rank == _bond) return;
            _bond = rank;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseBond.Line(rank));
        }

        static long _paceMs;
        static int _paceC = -1, _paceA = -1, _paceS = -1, _paceX = -1;

        static void WatchPace(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _paceMs < 2000) return;
            _paceMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            int courage = -1, agility = -1, speed = -1, accel = -1;
            try
            {
                int horse = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
                if (horse != 0)
                {
                    courage = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorsePace.Courage);
                    agility = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorsePace.Agility);
                    speed = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorsePace.Speed);
                    accel = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorsePace.Accel);
                }
            }
            catch (Exception) { return; }
            if (!HorsePace.Pair(courage, agility, speed, accel)) return;
            if (courage == _paceC && agility == _paceA && speed == _paceS && accel == _paceX) return;
            _paceC = courage;
            _paceA = agility;
            _paceS = speed;
            _paceX = accel;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorsePace.Line(courage, agility, speed, accel));
        }

        static long _ringMs;
        static int _ringH = -1, _ringS = -1;

        static void WatchRings(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _ringMs < 2000) return;
            _ringMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            int health = -1, stamina = -1;
            try
            {
                int horse = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
                if (horse != 0)
                {
                    health = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorseRings.Health);
                    stamina = ATTRIBUTE.GET_ATTRIBUTE_RANK(horse, HorseRings.Stamina);
                }
            }
            catch (Exception) { return; }
            if (!HorseRings.Pair(health, stamina)) return;
            if (health == _ringH && stamina == _ringS) return;
            _ringH = health;
            _ringS = stamina;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseRings.Line(health, stamina));
        }

        // _GET_PED_DIRT_LEVEL. The same read the rider's clothes already use. 0..1.
        const ulong GetPedDirtLevel = 0x0105FEE8F9091255;
        static long _mudMs;
        static byte _mud;

        static void WatchMud(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _mudMs < 2000) return;
            _mudMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            byte level = 0;
            bool mounted = false;
            try
            {
                int horse = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
                mounted = horse != 0;
                if (mounted) level = WearLevels.ToByte(Function.Call<float>(GetPedDirtLevel, horse, true));
            }
            catch (Exception) { return; }
            if (!mounted || !WearLevels.DirtChanged(level, ref _mud)) return;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseMud.Line(_mud));
        }

        static long _useMs;
        static bool _using;

        static void WatchUse(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _useMs < 300) return;
            _useMs = now;
            if (MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.HostQuiet
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            bool on = false;
            try
            {
                on = ItemUse.Using(TASK.IS_PED_RUNNING_TASK_ITEM_INTERACTION(ped), ENTITY.IS_ENTITY_DEAD(ped), PED.IS_PED_ON_MOUNT(ped));
            }
            catch (Exception) { return; }
            if (on == _using) return;
            _using = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, ItemUse.Line(on));
        }

        static long _sheathMs;
        static bool _sheathed;

        static void WatchSheath(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _sheathMs < 300) return;
            _sheathMs = now;
            if (MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.HostQuiet
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            bool on = false;
            try
            {
                bool aiming = PLAYER.IS_PLAYER_FREE_AIMING(PLAYER.PLAYER_ID()) || PED.IS_PED_AIMING_FROM_COVER(ped);
                on = Holstered.Away(WEAPON._IS_PED_CURRENT_WEAPON_HOLSTERED(ped), aiming);
            }
            catch (Exception) { return; }
            if (on == _sheathed) return;
            _sheathed = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Holstered.Line(on));
        }

        static long _plantMs;
        static bool _planting;

        static void WatchPlant(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _plantMs < 400) return;
            _plantMs = now;
            if (MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.HostQuiet
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            bool on = false;
            try { on = BombPlant.Planting(PED.IS_PED_PLANTING_BOMB(ped)); }
            catch (Exception) { return; }
            if (on == _planting) return;
            _planting = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, BombPlant.Line(on));
        }

        static long _buckMs;
        static bool _bucking;

        static void WatchBuck(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _buckMs < 500) return;
            _buckMs = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                int horse = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0;
                int state = horse != 0 ? PED._GET_HORSE_TAMING_STATE(horse) : 0;
                on = HorseBreak.Breaking(state, horse != 0);
            }
            catch (Exception) { return; }
            if (on == _bucking) return;
            _bucking = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, HorseBreak.Line(on));
        }

        static long _knockMs;
        static bool _knocked;

        static void WatchKnock(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _knockMs < 300) return;
            _knockMs = now;
            if (MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.HostQuiet
                || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                if (!PED.IS_PED_ON_MOUNT(ped))
                    on = WagonKnock.Thrown(PED.IS_PED_IN_ANY_VEHICLE(ped, false), PED.IS_PED_RAGDOLL(ped), ENTITY.IS_ENTITY_DEAD(ped));
            }
            catch (Exception) { return; }
            if (on == _knocked) return;
            _knocked = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, WagonKnock.Line(on));
        }

        static long _styleMs;
        static uint _style;

        static void WatchStyle(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _styleMs < 2000) return;
            _styleMs = now;
            if (MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.HostQuiet
                || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            uint style = 0;
            try
            {
                uint got = PED._GET_PED_BRAWLING_STYLE(ped);
                if (BrawlStyle.HumanStyle(got)) style = got;
            }
            catch (Exception) { return; }
            if (style == 0 || style == _style) return;
            _style = style;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, BrawlStyle.Line(style));
        }

        static long _riseMs;
        static bool _rising;

        static void WatchRise(ServerLink link, int ped, long now)
        {
            if (link == null || ped == 0 || now - _riseMs < 300) return;
            _riseMs = now;
            if (MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.HostQuiet
                || MissionProbe.ReleaseTick) return;
            bool on = false;
            try
            {
                on = GettingUp.Rising(TASK.IS_PED_GETTING_UP(ped), ENTITY.IS_ENTITY_DEAD(ped), PED.IS_PED_ON_MOUNT(ped));
            }
            catch (Exception) { return; }
            if (on == _rising) return;
            _rising = on;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, GettingUp.Line(on));
        }

        static void WatchHorse(ServerLink link)
        {
            if (link == null || _insured == 0 || MissionProbe.StoryMission) return;
            try
            {
                if (!ENTITY.DOES_ENTITY_EXIST(_insured) || !ENTITY.IS_ENTITY_DEAD(_insured)) return;
                if (!HorseYard.Covers(true, true)) return;
                _insured = 0;
                if (!Money.Give(HorseYard.CoverCents)) return;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "cover");
                CoopScript.Say("Co-op: the policy paid " + Money.Dollars(HorseYard.CoverCents) + ".");
            }
            catch (Exception) { _insured = 0; }
        }

        static string Spot(string kind, Vector3 at) =>
            kind + " " + at.X.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Y.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Z.ToString("0.##", CultureInfo.InvariantCulture);

        public static bool Take(string text, long now)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.StartsWith("sold "))
            {
                if (now - _soldMs < 3000) return true;
                var bits = text.Split(' ');
                if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cents) && cents > 0 && Money.Give(cents))
                    CoopScript.Say("Co-op: your share is " + Money.Dollars(cents) + ".");
                return true;
            }
            if (TakeCount(text, "goods ", ref _goods)) return true;
            if (TakeCount(text, "wagon ", ref _wagon)) return true;
            if (TakeCount(text, "prisoners ", ref _prisoners)) return true;
            if (TakeCount(text, "bottles ", ref _bottles)) return true;
            if (TakeCount(text, "caught ", ref _caught)) return true;
            if (text.StartsWith("set "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 2 && int.TryParse(bits[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0)
                    _collects = n;
                return true;
            }
            if (text.StartsWith("stab "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int finger))
                {
                    int seed = DateTime.Now.DayOfYear * 24 + DateTime.Now.Hour;
                    CoopScript.Say(CampGames.HitKnife(seed, finger) ? "Co-op: the knife got their finger." : "Co-op: they kept the finger.");
                }
                return true;
            }
            if (text.StartsWith("wrestle "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                {
                    _theirWrestle = n;
                    JudgeWrestle();
                }
                return true;
            }
            if (text == "tonic") { CoopScript.Say("Co-op: your partner drank a tonic."); return true; }
            if (text == "bitter")
            {
                if (!MissionProbe.StoryMission) Core(2, 15);
                CoopScript.Say("Co-op: they drank a bitter.");
                return true;
            }
            if (text == "hearty")
            {
                if (!MissionProbe.StoryMission) Core(0, 20);
                CoopScript.Say("Co-op: they ate seasoned big game.");
                return true;
            }
            if (text != null && text.StartsWith("card ")) { CoopScript.Say("Co-op: their card is " + text.Substring(5).Trim() + "."); return true; }
            if (text == "feud")
            {
                if (!MissionProbe.StoryMission)
                {
                    _feudPrev = PlayerTruce.FriendlyFire;
                    _feudAt = now;
                    _feudNoted = false;
                    PlayerTruce.FriendlyFire = true;
                }
                CoopScript.Say("Co-op: your partner called a feud.");
                return true;
            }
            if (text.StartsWith("wire "))
            {
                CoopScript.Say("Co-op: a wire — " + text.Substring(5).Trim());
                return true;
            }
            if (text == "stew")
            {
                if (!MissionProbe.StoryMission) Boost(20);
                CoopScript.Say("Co-op: they put the stew on.");
                return true;
            }
            if (text == "defense")
            {
                if (!MissionProbe.StoryMission && _feudAt == 0)
                {
                    _defensePrev = PlayerTruce.FriendlyFire;
                    _defenseAt = now;
                    _defenseNoted = false;
                    PlayerTruce.FriendlyFire = false;
                }
                CoopScript.Say("Co-op: they went defensive.");
                return true;
            }
            if (text.StartsWith("posse "))
            {
                _posse = text.Substring(6).Trim();
                CoopScript.Say("Co-op: the posse is " + _posse + ".");
                return true;
            }
            if (text.StartsWith("mount "))
            {
                _horseName = text.Substring(6).Trim();
                CoopScript.Say("Co-op: their horse is " + _horseName + ".");
                return true;
            }
            if (text.StartsWith("honor "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                {
                    _theirHonor = v;
                    JudgeHonor();
                }
                CoopScript.Say("Co-op: they cast an honor vote.");
                return true;
            }
            if (text == "kings go") { CoopScript.Say("Co-op: Sport of Kings. Stay in the saddle."); return true; }
            if (text.StartsWith("kings "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                {
                    _theirKings = n;
                    JudgeKings();
                }
                return true;
            }
            if (text == "insure") { CoopScript.Say("Co-op: they covered a horse."); return true; }
            if (text == "cover") { CoopScript.Say("Co-op: their policy paid out."); return true; }
            if (TakeCount(text, "stable ", ref _stabled)) return true;
            if (text.StartsWith("form "))
            {
                var bits = text.Split(' ');
                if (bits.Length >= 5
                    && float.TryParse(bits[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    && float.TryParse(bits[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                    && float.TryParse(bits[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                {
                    SessionLife.MarkAt(new Vector3(x, y, z), now, 90_000);
                    CoopScript.Say("Co-op: " + bits[1] + " formation. Ride to the mark.");
                }
                return true;
            }
            if (text.StartsWith("nazar "))
            {
                string town = text.Substring(6).Trim();
                if (SessionWeek.KnownTown(town, out Vec3 at))
                    SessionLife.MarkAt(new Vector3(at.X, at.Y, at.Z), now, 120_000);
                CoopScript.Say("Co-op: Madam Nazar is in " + town + ".");
                return true;
            }
            if (text == "coffee")
            {
                if (!MissionProbe.StoryMission) Boost(8);
                CoopScript.Say("Co-op: they put the coffee on.");
                return true;
            }
            if (text == "white")
            {
                if (!MissionProbe.StoryMission && _feudAt == 0) PlayerTruce.StartFor(SessionWeek.WhiteMs);
                CoopScript.Say("Co-op: the white flag is up.");
                return true;
            }
            if (text == "spray") { CoopScript.Say("Co-op: Harriet sprayed the posse."); return true; }
            if (text.StartsWith("bank "))
            {
                if (int.TryParse(text.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int delta))
                    _bank = SessionWeek.Apply(_bank, delta);
                CoopScript.Say("Co-op: the bank holds " + Money.Dollars(_bank) + ".");
                return true;
            }
            if (text.StartsWith("rank "))
            {
                if (int.TryParse(text.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > _rank)
                    _rank = n;
                CoopScript.Say("Co-op: role rank " + _rank.ToString(CultureInfo.InvariantCulture) + ".");
                return true;
            }
            if (text.StartsWith("pamphlet "))
            {
                string name = SessionWeek.Pamphlet(text.Substring(9));
                if (name != null) _pamphlet = name;
                CoopScript.Say("Co-op: the posse knows " + (name ?? "that") + ".");
                return true;
            }
            if (text.StartsWith("legend "))
            {
                string name = LegendBook.Clean(text.Substring(7));
                if (name != null && LegendBook.Take(_legends, name))
                    CoopScript.Say("Co-op: one " + name + " for the posse.");
                else CoopScript.Say("Co-op: that legendary is already taken.");
                return true;
            }
            if (text.StartsWith("sedate ") || text.StartsWith("sample "))
            {
                bool sedate = text.StartsWith("sedate ");
                string rest = text.Substring(sedate ? 7 : 7);
                if (long.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out long cell))
                {
                    bool fresh = !SessionLife.Studied(cell);
                    SessionLife.Study(cell, true);
                    if (fresh) CoopScript.Say(sedate ? "Co-op: they sedated it." : "Co-op: they took the sample.");
                }
                return true;
            }
            if (text.StartsWith("rode "))
            {
                var bits = text.Split(' ');
                int metres = 0, minutes = 0;
                if (bits.Length > 1) int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out metres);
                if (bits.Length > 2) int.TryParse(bits[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes);
                if (metres >= 0)
                    CoopScript.Say("Co-op: they have ridden " + metres.ToString(CultureInfo.InvariantCulture) + " m ("
                        + minutes.ToString(CultureInfo.InvariantCulture) + " min).");
                return true;
            }
            if (text.StartsWith("poster "))
            {
                if (int.TryParse(text.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cents) && cents > 0)
                    _poster = cents;
                CoopScript.Say("Co-op: the poster is " + Money.Dollars(_poster) + ".");
                return true;
            }
            if (text.StartsWith("shoes "))
            {
                var bits = text.Split(' ');
                if (bits.Length > 1 && float.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float m))
                {
                    _theirShoes = m;
                    JudgeShoes();
                }
                return true;
            }
            return false;
        }

        static void JudgeWrestle()
        {
            if (_myWrestle < 0 || _theirWrestle < 0) return;
            int r = CampGames.Wrestle(_myWrestle, _theirWrestle);
            CoopScript.Say(r > 0 ? "Co-op: you won the arm wrestle." : r < 0 ? "Co-op: they won the arm wrestle." : "Co-op: the arm wrestle held.");
            _myWrestle = _theirWrestle = -1;
        }

        static void JudgeShoes()
        {
            if (_myShoes < 0f || _theirShoes < 0f) return;
            int r = CampGames.Shoes(_myShoes, _theirShoes);
            CoopScript.Say(r > 0 ? "Co-op: your shoe is closer." : r < 0 ? "Co-op: their shoe is closer." : "Co-op: the shoes landed together.");
            _myShoes = _theirShoes = -1f;
        }

        static void WatchRide(int ped, long now)
        {
            if (now - _rideMs < 250) return;
            _rideMs = now;
            if (ped == 0 || MissionProbe.StoryMission) { _rideHad = false; return; }
            bool up = false;
            try { up = PED.IS_PED_ON_MOUNT(ped); } catch (Exception) { up = false; }
            if (!up) { _rideHad = false; return; }
            var pos = Peds.Position(ped);
            if (_rideHad)
            {
                float dx = pos.X - _rideAt.X, dy = pos.Y - _rideAt.Y;
                _ridden += FishSchool.Step((float)Math.Sqrt(dx * dx + dy * dy));
                _saddleMs += 250;
            }
            _rideAt = pos;
            _rideHad = true;
        }

        static void NoteJob(ServerLink link)
        {
            if (link == null) return;
            _jobs++;
            int rank = SessionWeek.Rank(_jobs);
            if (rank <= _rank) return;
            _rank = rank;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rank " + _rank.ToString(CultureInfo.InvariantCulture));
            CoopScript.Say("Co-op: role rank " + _rank.ToString(CultureInfo.InvariantCulture) + ".");
        }

        static void HookSpray()
        {
            if (_sprayHook) return;
            _sprayHook = true;
            Kills.Killed += (player, human, model) =>
            {
                if (human || MissionProbe.StoryMission) return;
                _animals++;
            };
        }

        static void WatchSpray(ServerLink link)
        {
            if (link == null || _animals == _sprayed || !SessionWeek.Spray(_animals)) return;
            _sprayed = _animals;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "spray");
            CoopScript.Say("Co-op: Harriet sprayed the posse.");
        }

        static void Boost(int add)
        {
            Core(0, add);
            Core(1, add);
            Core(2, add);
        }

        static void Core(int index, int add)
        {
            int ped = PLAYER.PLAYER_PED_ID();
            if (ped == 0) return;
            try
            {
                int h = ATTRIBUTE._GET_ATTRIBUTE_CORE_VALUE(ped, index);
                int next = h + add;
                if (next > 100) next = 100;
                if (next < 0) next = 0;
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, index, next);
            }
            catch (Exception) { }
        }

        static int NearDraft(int ped)
        {
            if (ped == 0) return 0;
            try
            {
                int inside = PED.GET_VEHICLE_PED_IS_IN(ped, false);
                if (inside != 0 && VEHICLE.IS_DRAFT_VEHICLE(inside)) return inside;
            }
            catch (Exception) { }
            var pos = Peds.Position(ped);
            foreach (int v in EntityScan.Vehicles(new[] { pos }, 8f))
            {
                if (!Peds.Exists(v)) continue;
                try
                {
                    if (!VEHICLE.IS_DRAFT_VEHICLE(v)) continue;
                }
                catch (Exception) { continue; }
                if (Peds.Position(v).DistanceTo(pos) <= 8f) return v;
            }
            return 0;
        }

        static int HogtiedNear(int ped)
        {
            var pos = Peds.Position(ped);
            foreach (int h in EntityScan.Peds(new[] { pos }, 6f))
            {
                if (h == ped || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || !PED.IS_PED_HUMAN(h)) continue;
                try
                {
                    if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h) || !PED.IS_PED_HOGTIED(h)) continue;
                }
                catch (Exception) { continue; }
                if (Peds.Position(h).DistanceTo(pos) <= 6f) return h;
            }
            return 0;
        }

        static void SendCount(ServerLink link, string kind, int n) =>
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, kind + " " + n.ToString(CultureInfo.InvariantCulture));

        static bool TakeCount(string text, string prefix, ref int slot)
        {
            if (!text.StartsWith(prefix)) return false;
            var bits = text.Split(' ');
            if (bits.Length > 1 && int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0)
                slot = n;
            return true;
        }
    }
}
