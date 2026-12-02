// Lines and reactions named in the update_2 scripts (the script name is on each cue).
// The notice is "rdo <index>". The stand-in speaks with the game's own voice.
// The microphone relay is not used.
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class RdoFeel
    {
        // Append only. An index means the same line on every version.
        static readonly string[] Lines =
        {
            "Player_Sick_Drinking_Cough",    // 0 generic_alcohol_item
            "Player_Sick_Smoking_Cough",     // 1 generic_smoking_item
            "Player_Sick_Over_Eating_Cough", // 2 generic_multibite_item
            "MOONSHINE_CHEERS",              // 3 moonshine_drink_item
            "PLAYER_WEAPON_EQUIPPED",        // 4 net_assassination
            "GENERIC_FRIGHTENED_HIGH",       // 5 net_fetch
            "GENERIC_THANKS",                // 6 net_fetch
            "GENERIC_SHOCKED_MED",           // 7 net_fetch
            "GENERIC_ANGRY_SHOUT",           // 8 net_fetch
            "GENERIC_CURSE_HIGH",            // 9 net_fetch
            "GENERIC_SHOCKED_HIGH",          // 10 net_coach_holdup
            "GREET_PLAYER_CAPTURED_BOUNTY",  // 11 net_coach_holdup
            "CHALLENGE_THREATEN",            // 12 net_fetch
            "GENERIC_ANGRY_REACTION",        // 13 net_fetch
            "WHISTLE_HORSE_DEAD",            // 14 player_horse
            "GREET_SHOUTED",                 // 15 net_coach_holdup
            "NICE_HORSE",                    // 16 net_fetch
            "GREET_GENERAL_STRANGER",        // 17 net_fetch
            "GREET_GENERAL_FAMILIAR",        // 18 net_fetch
            "GREET_POS",                     // 19 beat_moonshine_camp
            "GREET_NEG",                     // 20 beat_moonshine_camp
            "GENERIC_INSULT_HIGH_MALE",      // 21 net_fetch
            "GENERIC_INSULT_MED_MALE",       // 22 net_fetch
            "GENERIC_FRIGHTENED_MED",        // 23 net_fetch
            "CHALLENGE_THREATEN_ARMED",      // 24 net_fetch
            "PLAYER_SHOOTS_PED",             // 25 net_fetch
            "PLAYER_SHOOTS_ANIMAL",          // 26 net_fetch
            "PLAYER_SHOOTS_BIRD",            // 27 net_fetch
            "PLAYER_DEAD",                   // 28 generic_mission
            "PLAYER_KO",                     // 29 generic_mission
            "NICE_WAGON",                    // 30 net_fetch
            "GENERIC_GOODBYE",               // 31 beat_moonshine_camp
            "PLAYER_SIT",                    // 32 player_camp
            "PLAYER_HONOR_CHANGE_POS",       // 33 player_horse
            "PLAYER_HONOR_CHANGE_NEG",       // 34 player_horse
            "PLAYER_SHOP_THANKS_MALE",       // 35 shop_camp_butchertable
            "GREET_PLAYER_HOGTIED_BODY",     // 36 camp_horseshoeoverlook
            "GREET_BLOODY",                  // 37 net_fetch
            "MOONSHINE_DRINK",               // 38 moonshine_drink_item
            "GENERIC_CHEER",                 // 39 net_coach_holdup
            "GENERIC_THANKS_SHOUTED",        // 40 net_coach_holdup
            "PLAYER_STARING",                // 41 net_assassination
            "GREET_PLAYER_DEAD_BODY",        // 42 camp_horseshoeoverlook
            "PLAYER_SURRENDER",              // 43 net_fetch
            "GENERIC_INTERRUPT",             // 44 camp_horseshoeoverlook
            "PLAYER_HELPED_TOWN",            // 45 net_fetch
            "PLAYER_DISMISSES",              // 46 shop_camp_butchertable
            "PLAYER_HOLDUP_ROB",             // 47 shop_camp_butchertable
        };

        public static int Index(string line)
        {
            if (string.IsNullOrEmpty(line)) return -1;
            for (int i = 0; i < Lines.Length; i++)
                if (Lines[i] == line) return i;
            return -1;
        }

        const int GapMs = 1200;
        uint _drink, _drunk, _smoke, _cigar, _eat, _unarmed, _whistle, _greet, _antag;
        uint[] _sit, _shops;
        bool _wasDrink, _wasSmoke, _wasEat, _wasArmed, _wasRagdoll, _wasCombat, _wasItem, _wasAim, _wasShot, _wasLasso;
        bool _wasDead, _wasKo, _wasMount, _wasVeh, _wasSit, _wasShop, _honorKnown, _wasSkin, _stared, _wantedKnown;
        int _lastHp, _honor, _wanted;
        long _stareAt;
        long _sayMs;
        int _due = -1;
        byte _who;
        bool _said;

        public void OnNotice(byte from, string text, ServerLink link)
        {
            if (from == link.MyId || text == null || !text.StartsWith("rdo ")) return;
            int i;
            if (!int.TryParse(text.Substring(4), out i) || i < 0 || i >= Lines.Length) return;
            _due = i;
            _who = from;
        }

        public void Play(IDictionary<byte, Puppet> puppets)
        {
            if (_due < 0) return;
            int cue = _due;
            byte who = _who;
            _due = -1;
            Puppet puppet;
            if (puppets == null || !puppets.TryGetValue(who, out puppet) || !puppet.Exists) return;
            if (SpeechTap.AudioLive) return;
            if (Speak(puppet.Handle, Lines[cue]) && !_said)
            {
                _said = true;
                CoopScript.Log("voice: " + Lines[cue] + " plays here");
            }
        }

        public unsafe void Tick(ServerLink link, int ped, IDictionary<byte, Puppet> puppets, long now)
        {
            if (ped == 0 || link == null) return;
            if (_drink == 0)
            {
                _drink = MISC.GET_HASH_KEY("WORLD_HUMAN_DRINKING");
                _drunk = MISC.GET_HASH_KEY("WORLD_HUMAN_DRINKING_DRUNK");       // net_assassination
                _smoke = MISC.GET_HASH_KEY("WORLD_HUMAN_SMOKE");
                _cigar = MISC.GET_HASH_KEY("WORLD_HUMAN_SMOKE_CIGAR");           // net_assassination
                _eat = MISC.GET_HASH_KEY("WORLD_HUMAN_EATING");
                _unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
                _whistle = MISC.GET_HASH_KEY("INPUT_WHISTLE");
                _greet = MISC.GET_HASH_KEY("INPUT_INTERACT_LOCKON_POS");
                _antag = MISC.GET_HASH_KEY("INPUT_INTERACT_LOCKON_NEG");
                _sit = new[]
                {
                    MISC.GET_HASH_KEY("WORLD_HUMAN_SIT_GROUND"),
                    MISC.GET_HASH_KEY("WORLD_PLAYER_CAMP_FIRE_SIT"),
                    MISC.GET_HASH_KEY("WORLD_PLAYER_CAMP_FIRE_SIT_MALE_A"),
                    MISC.GET_HASH_KEY("WORLD_HUMAN_SIT_GROUND_COFFEE"),
                };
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
            bool drink = Using(ped, _drink) || Using(ped, _drunk);
            bool smoke = Using(ped, _smoke) || Using(ped, _cigar);
            bool eat = Using(ped, _eat);
            bool item = false;
            try { item = TASK.IS_PED_RUNNING_TASK_ITEM_INTERACTION(ped); } catch { }
            bool ragdoll = false;
            try { ragdoll = PED.IS_PED_RAGDOLL(ped); } catch { }
            bool combat = false;
            try { combat = PED.IS_PED_IN_COMBAT(ped, 0); } catch { }
            uint weapon = 0;
            try
            {
                uint w;
                if (WEAPON.GET_CURRENT_PED_WEAPON(ped, &w, true, 0, false)) weapon = w;
            }
            catch { }
            bool armed = weapon != 0 && weapon != _unarmed;
            int hp = 0;
            try { hp = ENTITY.GET_ENTITY_HEALTH(ped); } catch { }

            bool shot = false, aim = false, whistle = false, greet = false, antag = false;
            bool dead = false, ko = false, mounted = false, veh = false, sit = false, shop = false;
            int caught = 0, aimed = 0;
            try { shot = PED.IS_PED_SHOOTING(ped); } catch { }
            try { aim = PLAYER.IS_PLAYER_FREE_AIMING(PLAYER.PLAYER_ID()); } catch { }
            try { caught = PED._GET_LASSO_TARGET(ped); } catch { }
            try { dead = ENTITY.IS_ENTITY_DEAD(ped); } catch { }
            try { ko = !dead && PED.IS_PED_FATALLY_INJURED(ped); } catch { }
            try { mounted = PED.IS_PED_ON_MOUNT(ped); } catch { }
            try { veh = PED.IS_PED_IN_ANY_VEHICLE(ped, false); } catch { }
            try { whistle = Pressed(_whistle); greet = Pressed(_greet); antag = Pressed(_antag); } catch { }
            try
            {
                int e;
                if (PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(PLAYER.PLAYER_ID(), &e)) aimed = e;
            }
            catch { }
            bool lasso = caught != 0;
            bool hog = false;
            if (lasso) try { hog = PED.IS_PED_HOGTIED(caught); } catch { }
            if (_sit != null) foreach (uint h in _sit) if (Using(ped, h)) sit = true;
            shop = ShopUp();
            int honor = 0, wanted = 0, loot = 0;
            try { honor = MissionProbe.GInt(HonorTag.Global); } catch { }
            try { wanted = LAW.GET_WANTED_SCORE(PLAYER.PLAYER_ID()); } catch { }
            try { loot = PED.GET_PED_LOOT_STATUS_MP(ped); } catch { }
            bool skin = loot == 3;

            int cue = -1;
            if (dead && !_wasDead) cue = 28;                  // generic_mission PLAYER_DEAD
            else if (ko && !_wasKo) cue = 29;                 // generic_mission PLAYER_KO
            else if (whistle) cue = HorseDead(ped) ? 14 : 16;
            else if (greet) cue = Greet(ped, puppets, honor, hp);
            else if (antag) cue = armed ? 21 : (honor < 0 ? 20 : 22);
            else if (drink && !_wasDrink) cue = Near(ped, puppets) ? 3 : (Using(ped, _drunk) ? 38 : 0);
            else if (smoke && !_wasSmoke) cue = 1;
            else if (eat && !_wasEat) cue = 2;
            else if (item && !_wasItem) cue = combat ? 40 : 6;   // net_coach_holdup when the fight is already on
            else if (lasso && !_wasLasso) cue = hog ? 36 : 11; // camp_horseshoeoverlook or net_coach_holdup
            else if (shot && !_wasShot) cue = Shot(aimed);
            else if (aim && !_wasAim && shop) cue = 47;       // shop_camp_butchertable PLAYER_HOLDUP_ROB
            else if (aim && !_wasAim) cue = armed ? 24 : 12;  // net_fetch
            else if (armed && !_wasArmed) cue = 4;
            else if (ragdoll && !_wasRagdoll) cue = 7;
            else if (combat && !_wasCombat) cue = armed ? 15 : 8;
            else if (_lastHp > 0 && hp > 0 && hp < _lastHp - 80) cue = 10;
            else if (_lastHp > 0 && hp > 0 && hp < _lastHp - 40) cue = 5;
            else if (_lastHp > 0 && hp > 0 && hp < _lastHp - 8 && (sit || drink || smoke)) cue = 44;   // camp_horseshoeoverlook GENERIC_INTERRUPT
            else if (_lastHp > 0 && hp > 0 && hp < _lastHp - 20) cue = 23;   // net_fetch GENERIC_FRIGHTENED_MED
            else if (_lastHp > 0 && hp > 0 && hp < _lastHp - 8) cue = 13;
            else if (_wasMount && !mounted) cue = 31;         // beat_moonshine_camp GENERIC_GOODBYE
            else if (!_wasVeh && veh && !mounted) cue = 30;   // net_fetch NICE_WAGON
            else if (sit && !_wasSit) cue = 32;               // player_camp PLAYER_SIT
            else if (_honorKnown && honor > _honor) cue = 33; // player_horse
            else if (_honorKnown && honor < _honor) cue = 34;
            else if (shop && !_wasShop) cue = 35;             // shop_camp_butchertable
            else if (_wasShop && !shop) cue = 46;             // shop_camp_butchertable PLAYER_DISMISSES
            else if (skin && !_wasSkin) cue = 42;             // camp_horseshoeoverlook GREET_PLAYER_DEAD_BODY
            else if (_wasArmed && !armed && wanted > 0) cue = 43;   // net_fetch PLAYER_SURRENDER
            else if (_wantedKnown && _wanted > 0 && wanted == 0) cue = 45;   // net_fetch PLAYER_HELPED_TOWN
            else if (cue < 0) cue = Stare(ped, aim, shot, aimed, now);

            _wasDrink = drink;
            _wasSmoke = smoke;
            _wasEat = eat;
            _wasItem = item;
            _wasArmed = armed;
            _wasRagdoll = ragdoll;
            _wasCombat = combat;
            _wasAim = aim;
            _wasShot = shot;
            _wasLasso = lasso;
            _wasDead = dead;
            _wasKo = ko;
            _wasMount = mounted;
            _wasVeh = veh;
            _wasSit = sit;
            _wasShop = shop;
            _wasSkin = skin;
            _wanted = wanted;
            _wantedKnown = true;
            _honor = honor;
            _honorKnown = true;
            _lastHp = hp;

            if (cue < 0 || unchecked((int)now - (int)_sayMs) < GapMs) return;
            _sayMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rdo " + cue.ToString());
        }

        static bool Pressed(uint control) =>
            control != 0 && (PAD.IS_CONTROL_JUST_PRESSED(0, control) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, control));

        int Greet(int ped, IDictionary<byte, Puppet> puppets, int honor, int hp)
        {
            int max = 0;
            try { max = PED.GET_PED_MAX_HEALTH(ped); } catch { }
            if (max > 0 && hp > 0 && hp * 2 < max) return 37;   // net_fetch GREET_BLOODY
            if (Near(ped, puppets)) return 18;   // net_fetch GREET_GENERAL_FAMILIAR
            if (honor > 0) return 19;            // beat_moonshine_camp GREET_POS
            return 17;
        }

        int Stare(int ped, bool aim, bool shot, int aimed, long now)
        {
            bool human = false;
            if (aim && !shot && aimed != 0)
            {
                try { human = ENTITY.IS_ENTITY_A_PED(aimed) && PED.IS_PED_HUMAN(aimed); } catch { }
            }
            if (!human) { _stareAt = 0; _stared = false; return -1; }
            if (_stareAt == 0) _stareAt = now;
            if (_stared || now - _stareAt < 1500) return -1;
            _stared = true;
            return 41;   // net_assassination PLAYER_STARING
        }

        static unsafe int Shot(int aimed)
        {
            if (aimed != 0)
            {
                try
                {
                    if (ENTITY.IS_ENTITY_A_PED(aimed))
                    {
                        if (ENTITY._GET_IS_BIRD(aimed)) return 27;
                        if (PED.IS_PED_HUMAN(aimed)) return 25;
                        if (ENTITY.GET_IS_ANIMAL(aimed)) return 26;
                    }
                }
                catch { }
            }
            return 9;   // net_fetch GENERIC_CURSE_HIGH, no body under the sights
        }

        bool ShopUp()
        {
            if (_shops == null) return false;
            try
            {
                foreach (uint h in _shops)
                    if (h != 0 && SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(h) > 0) return true;
            }
            catch { }
            return false;
        }

        static bool HorseDead(int ped)
        {
            try
            {
                int mount = PED.GET_MOUNT(ped);
                if (mount == 0) mount = PED._GET_LAST_MOUNT(ped);   // player_horse, whistled while standing
                return mount != 0 && ENTITY.IS_ENTITY_DEAD(mount);
            }
            catch { return false; }
        }

        static bool Using(int ped, uint hash)
        {
            if (hash == 0) return false;
            try { return PED.IS_PED_USING_SCENARIO_HASH(ped, hash); }
            catch { return false; }
        }

        static bool Near(int ped, IDictionary<byte, Puppet> puppets)
        {
            if (puppets == null) return false;
            var here = Peds.Position(ped);
            foreach (var p in puppets.Values)
            {
                if (p != null && p.Exists && Peds.Position(p.Handle).DistanceTo(here) < 6f) return true;
            }
            return false;
        }

        public static unsafe bool Speak(int ped, string line)
        {
            if (ped == 0 || string.IsNullOrEmpty(line)) return false;
            try
            {
                if (!AUDIO.DOES_CONTEXT_EXIST_FOR_THIS_PED(ped, line, false)) return false;
            }
            catch { return false; }
            System.IntPtr a = Marshal.StringToHGlobalAnsi(line);
            try
            {
                ulong* p = stackalloc ulong[8];
                p[0] = (ulong)a.ToInt64();
                p[1] = 0;
                p[2] = 1;
                p[3] = MISC.GET_HASH_KEY("SPEECH_PARAMS_FORCE");
                p[4] = 0;
                p[5] = 1;
                p[6] = 1;
                p[7] = 1;
                return AUDIO.PLAY_PED_AMBIENT_SPEECH_NATIVE(ped, p);
            }
            finally { Marshal.FreeHGlobal(a); }
        }
    }
}
