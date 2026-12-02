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
        };

        const int GapMs = 1200;
        uint _drink, _drunk, _smoke, _cigar, _eat, _unarmed;
        bool _wasDrink, _wasSmoke, _wasEat, _wasArmed, _wasRagdoll, _wasCombat, _wasItem;
        int _lastHp;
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

            int cue = -1;
            if (drink && !_wasDrink) cue = Near(ped, puppets) ? 3 : 0;
            else if (smoke && !_wasSmoke) cue = 1;
            else if (eat && !_wasEat) cue = 2;
            else if (item && !_wasItem) cue = 6;
            else if (armed && !_wasArmed) cue = 4;
            else if (ragdoll && !_wasRagdoll) cue = 7;
            else if (combat && !_wasCombat) cue = 8;
            else if (_lastHp > 0 && hp > 0 && hp < _lastHp - 40) cue = 5;

            _wasDrink = drink;
            _wasSmoke = smoke;
            _wasEat = eat;
            _wasItem = item;
            _wasArmed = armed;
            _wasRagdoll = ragdoll;
            _wasCombat = combat;
            _lastHp = hp;

            if (cue < 0 || unchecked((int)now - (int)_sayMs) < GapMs) return;
            _sayMs = now;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rdo " + cue.ToString());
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
