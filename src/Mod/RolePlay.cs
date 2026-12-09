// Trader goods, a wagon load, a mash, a collector week, and camp games.
// Notices stay atmosphere text. No new packet, and no ped is created for the law.
using System;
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
        public static int Goods => _goods;
        static long _mashAt, _soldMs, _wrestleUntil, _feudAt;
        static bool _feudPrev, _feudNoted;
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
            WatchHorse(link);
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
            return false;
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
