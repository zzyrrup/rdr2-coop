// How the update_2 scripts hand a person to the other machine.
// net_entity_brain: the owner publishes hidden and frozen.
// net_fetch: a mission ally's line is played on the copy, in this game.
// shop_camp_butchertable: the clerk who lives in this game answers the other player.
using System.Collections.Generic;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class RdoBrain
    {
        struct Heard
        {
            public long Ms;
            public int Once;
        }

        static readonly Dictionary<ushort, Heard> _heard = new Dictionary<ushort, Heard>();
        static Vec3 _body;
        static long _lastAlly;
        static bool _haveBody, _allySaid, _clerkSaid;
        static uint[] _shops;
        const int GapMs = 4000;

        public static void Note(EntityState e)
        {
            if (!e.Dead || (e.Flags & EntityFlags.Animal) != 0) return;
            _body = e.Position;
            _haveBody = true;
        }

        // net_fetch lines, on the ally's copy. One line, then a gap.
        public static void Ally(int ped, EntityState e, byte prevHp, EntityAction prev, long now)
        {
            if (ped == 0 || e.Dead) return;
            if (_lastAlly != 0 && unchecked((int)now - (int)_lastAlly) < GapMs) return;
            string line = null;
            int bit = 0;
            if (prev == EntityAction.Hogtied && e.Action != EntityAction.Hogtied && !Spent(e.Id, 1))
            { line = "GANG_INTERACT_FREE_PRISONER"; bit = 1; }                  // net_fetch
            else if (e.Action == EntityAction.Hogtied && e.Velocity.Length > 1f && !Spent(e.Id, 2))
            { line = "GANG_INTERACT_ESCAPE_PLAYER"; bit = 2; }                  // net_fetch
            else if (prev == EntityAction.KnockedOut && e.Action != EntityAction.KnockedOut && !Spent(e.Id, 4))
            { line = "CHAT_RESCUED_GANG"; bit = 4; }                            // net_fetch
            else if (e.HealthPct > 0 && e.HealthPct < 35 && (e.Aim != 0 || (e.Flags & EntityFlags.Shooting) != 0) && !Spent(e.Id, 8))
            { line = "GANG_INTERACT_DONT_LET_THEM_KILL_ME"; bit = 8; }          // net_fetch
            else if (prevHp != 255 && e.HealthPct + 15 < prevHp)
                line = "GANG_INTERACT_WATCH_YOURSELF";                          // net_fetch
            else if ((e.Flags & EntityFlags.Shooting) != 0 && !Spent(e.Id, 16))
            { line = "COMBAT_GANG_UP_ON_EM"; bit = 16; }                        // net_fetch
            else if (e.Action == EntityAction.Cower && prev != EntityAction.Cower && !Spent(e.Id, 32))
            { line = "GANG_INTERACT_HIDING"; bit = 32; }                        // net_fetch
            else if (e.VehicleId != 0 && e.Seat >= 0 && !Spent(e.Id, 64))
            { line = "GANG_INTERACT_MIND_THE_DRIVING"; bit = 64; }              // net_fetch, a passenger
            else if (e.Velocity.Length > 3f && !Spent(e.Id, 128))
            { line = "GANG_INTERACT_LETS_GO_URGENT"; bit = 128; }               // net_fetch
            else if (e.Action == EntityAction.Hogtied && PlayerNear(e, 4f) && !Spent(e.Id, 256))
            { line = "GANG_INTERACT_GET_ME_OUT_OF_HERE"; bit = 256; }           // net_fetch
            else if (_haveBody && Vec3.Distance(_body, e.Position) < 8f && !Spent(e.Id, 512))
            { line = "GANG_SEARCH_DEAD_BODY"; bit = 512; }                      // net_fetch
            else if (e.Action == EntityAction.None && e.Aim == 0 && PlayerNear(e, 5f) && !Spent(e.Id, 2048))
            { line = "GANG_INTERACT_COMPLY"; bit = 2048; }                      // net_fetch
            else if (e.Action == EntityAction.None && PlayerNear(e, 12f) && !Spent(e.Id, 1024))
            { line = "GANG_INTERACT_ALLY_ARRIVAL_TAUNT"; bit = 1024; }          // net_fetch
            if (line == null) return;

            Heard h;
            _heard.TryGetValue(e.Id, out h);
            if (h.Ms != 0 && unchecked((int)now - (int)h.Ms) < GapMs) return;
            try { if (AUDIO.IS_ANY_SPEECH_PLAYING(ped)) return; } catch { return; }
            h.Ms = now;
            _lastAlly = now;
            if (bit != 0) h.Once |= bit;
            _heard[e.Id] = h;
            if (_heard.Count > 80) _heard.Clear();
            if (RdoFeel.Speak(ped, line) && !_allySaid)
            {
                _allySaid = true;
                CoopScript.Log("voice: " + line + " (net_fetch) plays on her ally");
            }
        }

        // The cue arrived. This game plays the answer on its own clerk, or on Arthur.
        public static void OnCue(int puppet, int cue)
        {
            if (cue == 51) PlayerTruce.Start();   // net_camp NET_CAMP_ILO_WHITE_FLAG_RAISE
            if (cue == 52) PlayerTruce.Stop();    // net_camp NET_CAMP_ILO_WHITE_FLAG_LOWER
            if (SpeechTap.AudioLive || puppet == 0) return;
            if (cue == 35 || cue == 58 || cue == 59 || cue == 60)
                Clerk(puppet, "PLAYER_ENTER_SHOP_CATALOG");          // shop_camp_butchertable
            else if (cue == 47)
                Clerk(puppet, "CHALLENGE_THREATEN_ARMED_SHOP");      // shop_camp_butchertable
            else if (cue == 6 || cue == 40)
                Clerk(puppet, "GENERIC_BUY_RESPONSE");               // shop_camp_butchertable
            else if (cue == 17 || cue == 18 || cue == 19)
                Answer("GENERIC_YES");                              // net_fetch
            else if (cue == 20 || cue == 21 || cue == 22)
                Answer("MOONSHINE_ANTAGONIZE");                      // net_moonshine_property
        }

        static void Answer(string line)
        {
            int me = 0;
            try { me = PLAYER.PLAYER_PED_ID(); } catch { return; }
            RdoFeel.Speak(me, line);
        }

        static void Clerk(int near, string line)
        {
            if (ShopRunning()) return;   // this game's shop script is already talking
            int clerk = NearestClerk(near);
            if (clerk == 0) return;
            if (RdoFeel.Speak(clerk, line) && !_clerkSaid)
            {
                _clerkSaid = true;
                CoopScript.Log("voice: " + line + " plays on this game's clerk");
            }
        }

        static bool ShopRunning()
        {
            if (_shops == null)
            {
                _shops = new[]
                {
                    MISC.GET_HASH_KEY("shop_camp_butchertable"),
                    MISC.GET_HASH_KEY("shop_camp_lockbox"),
                    MISC.GET_HASH_KEY("shop_moonshine_shop"),
                    MISC.GET_HASH_KEY("shop_moonshine_still"),
                    MISC.GET_HASH_KEY("shop_net_barber"),
                    MISC.GET_HASH_KEY("shop_general"),
                    MISC.GET_HASH_KEY("shop_gunsmith"),
                    MISC.GET_HASH_KEY("shop_doctor"),
                    MISC.GET_HASH_KEY("shop_butcher"),
                };
            }
            try
            {
                foreach (uint h in _shops)
                    if (h != 0 && SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(h) > 0) return true;
            }
            catch { }
            return false;
        }

        static int NearestClerk(int near)
        {
            var at = Peds.Position(near);
            int best = 0;
            float bestD = 8f;
            List<int> list;
            try { list = EntityScan.Peds(new[] { at }, 10f); }
            catch { return 0; }
            for (int i = 0; i < list.Count; i++)
            {
                int h = list[i];
                if (h == 0 || h == near || !ShopStaff.Is(h)) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d < bestD) { bestD = d; best = h; }
            }
            return best;
        }

        static bool Spent(ushort id, int bit)
        {
            Heard h;
            return _heard.TryGetValue(id, out h) && (h.Once & bit) != 0;
        }

        static bool PlayerNear(EntityState e, float metres)
        {
            int me = 0;
            try { me = PLAYER.PLAYER_PED_ID(); } catch { return false; }
            if (me == 0) return false;
            return Vec3.Distance(CoopScript.ToNet(Peds.Position(me)), e.Position) < metres;
        }
    }
}
