// Camp acts that already ride on PlayerState.Scenario. A chair still uses the
// scenario point in the other game. These play on the ground, so a missing
// camp prop does not leave the stand-in standing.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class CampPlay
    {
        static readonly HashSet<uint> _ground = new HashSet<uint>();

        static readonly string[] Names =
        {
            "WORLD_CAMP_FIRE_SIT_GROUND",
            "WORLD_CAMP_FIRE_SIT_GROUND_MALE_A",
            "WORLD_CAMP_FIRE_SIT_GROUND_MALE_B",
            "WORLD_CAMP_FIRE_SIT_GROUND_FEMALE_A",
            "WORLD_CAMP_FIRE_SIT_GROUND_RECLINE",
            "WORLD_HUMAN_FIRE_TEND_KNEEL",
            "WORLD_PLAYER_CAMP_FIRE_KNEEL1",
            "WORLD_PLAYER_CAMP_FIRE_KNEEL2",
            "WORLD_PLAYER_CAMP_FIRE_KNEEL3",
            "WORLD_PLAYER_CAMP_FIRE_KNEEL4",
            "WORLD_PLAYER_CAMP_FIRE_SIT",
            "WORLD_PLAYER_CAMP_FIRE_SIT_MALE_A",      // net_camp
            "WORLD_PLAYER_CAMP_FIRE_SIT_FEMALE_A",   // net_camp
            "WORLD_PLAYER_CAMP_FIRE_SQUAT",
            "WORLD_PLAYER_CAMP_FIRE_SQUAT_MALE_A",   // net_camp
            "WORLD_PLAYER_CAMP_FIRE_SQUAT_FEMALE_A", // net_camp
            "WORLD_PLAYER_DYNAMIC_CAMP_FIRE_KNEEL_ARTHUR",      // net_camp
            "WORLD_PLAYER_DYNAMIC_CAMP_FIRE_KNEEL_MP_FEMALE_A", // net_camp
            "WORLD_HUMAN_DRINKING_DRUNK",            // net_assassination
            "WORLD_HUMAN_SMOKE_CIGAR",              // net_assassination
            "WORLD_HUMAN_SMOKE_INTERACTION",        // net_assassination
            "WORLD_HUMAN_SMOKE_NERVOUS_STRESSED",   // net_assassination
            "WORLD_HUMAN_STAND_FISHING",            // net_assassination
            "WORLD_HUMAN_CROUCH_INSPECT",           // net_assassination
            "WORLD_HUMAN_KNOCK_DOOR",               // net_assassination
            "WORLD_HUMAN_DRUNK_BRACE_WALL",         // net_assassination
            "WORLD_HUMAN_LEAN_BACK_WALL_DRINKING",  // net_assassination
            "WORLD_HUMAN_LEAN_RAILING_SMOKING",     // net_assassination
            "WORLD_HUMAN_WRITE_NOTEBOOK",           // net_assassination
            "WORLD_HUMAN_SIT_FALL_ASLEEP",          // net_assassination
            "WORLD_PLAYER_DYNAMIC_KNEEL_COOKGRILL1",      // player_camp
            "WORLD_PLAYER_DYNAMIC_KNEEL_COOKGRILL2",      // player_camp
            "WORLD_PLAYER_DYNAMIC_KNEEL_FIRE_CRAFT",      // player_camp
            "WORLD_PLAYER_DYNAMIC_KNEEL_KNIFE",           // player_camp
            "WORLD_PLAYER_DYNAMIC_KNEEL_POST_FIRE_CRAFT", // player_camp
            "WORLD_PLAYER_SLEEP_BEDROLL_ARTHUR",          // player_camp
            "WORLD_PLAYER_DYNAMIC_KNEEL_GROUND",      // player_camp, net_camp
            "WORLD_HUMAN_LEAN_BACK_WALL",             // net_assassination
            "WORLD_HUMAN_LEAN_BACK_WALL_NO_PROPS",    // net_assassination
            "WORLD_HUMAN_LEAN_RAILING",               // net_assassination
            "WORLD_HUMAN_LEAN_RAILING_NO_PROPS",      // net_assassination
            "WORLD_HUMAN_SHOP_BROWSE",                // net_assassination
            "WORLD_HUMAN_STAND_WAITING",              // net_assassination
            "WORLD_HUMAN_WAITING_IMPATIENT",          // net_assassination
            "WORLD_HUMAN_SMOKE",                      // net_assassination
            "WORLD_HUMAN_DRINKING",                   // net_assassination
            "WORLD_PLAYER_CAMP_FIRE_LAY_BACK",
            "WORLD_CAMP_FIRE_COOKING",
            "WORLD_HUMAN_CAULDRON",
            "WORLD_HUMAN_SIT_GROUND",
            "WORLD_HUMAN_SIT_GROUND_MALE",
            "WORLD_HUMAN_SIT_GROUND_FEMALE",
            "WORLD_HUMAN_SIT_GROUND_COFFEE",
            "WORLD_HUMAN_SIT_GROUND_READING",
            "WORLD_HUMAN_SIT_GROUND_READING_BOOK",
            "WORLD_HUMAN_SIT_GROUND_WHITTLE",
            "WORLD_HUMAN_COFFEE_DRINK",
            "WORLD_HUMAN_SIT_DRINK",
            "WORLD_HUMAN_BUCKET_DRINK_GROUND",
            "WORLD_HUMAN_SLEEP_GROUND_ARM",
            "WORLD_HUMAN_SLEEP_GROUND_PILLOW",
            "WORLD_PLAYER_SLEEP_GROUND",
            "WORLD_PLAYER_SLEEP_BEDROLL",
            "WORLD_HUMAN_SLEEP_BEDROLL",
            "WORLD_HUMAN_SIT_GUITAR",
            "WORLD_HUMAN_SIT_GUITAR_UPBEAT",
            "WORLD_HUMAN_SIT_GUITAR_DOWNBEAT",
        };

        static CampPlay()
        {
            foreach (string name in Names) _ground.Add(Hash(name));
        }

        public static bool OnGround(uint scenario) => scenario != 0 && _ground.Contains(scenario);

        // A fire on the ground, from the camp scripts, not a chair or a book.
        public static bool IsFire(uint scenario)
        {
            if (!OnGround(scenario)) return false;
            return scenario == Hash("WORLD_CAMP_FIRE_SIT_GROUND")
                || scenario == Hash("WORLD_CAMP_FIRE_SIT_GROUND_MALE_A")
                || scenario == Hash("WORLD_CAMP_FIRE_SIT_GROUND_MALE_B")
                || scenario == Hash("WORLD_CAMP_FIRE_SIT_GROUND_FEMALE_A")
                || scenario == Hash("WORLD_CAMP_FIRE_SIT_GROUND_RECLINE")
                || scenario == Hash("WORLD_HUMAN_FIRE_TEND_KNEEL")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_KNEEL1")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_KNEEL2")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_KNEEL3")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_KNEEL4")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_SIT")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_SIT_MALE_A")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_SIT_FEMALE_A")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_SQUAT")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_SQUAT_MALE_A")
                || scenario == Hash("WORLD_PLAYER_CAMP_FIRE_SQUAT_FEMALE_A")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_CAMP_FIRE_KNEEL_ARTHUR")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_CAMP_FIRE_KNEEL_MP_FEMALE_A")
                || scenario == Hash("WORLD_CAMP_FIRE_COOKING")
                || scenario == Hash("WORLD_HUMAN_CAULDRON")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_KNEEL_COOKGRILL1")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_KNEEL_COOKGRILL2")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_KNEEL_FIRE_CRAFT")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_KNEEL_KNIFE")
                || scenario == Hash("WORLD_PLAYER_DYNAMIC_KNEEL_POST_FIRE_CRAFT");
        }

        public static bool Drunk(uint scenario) => scenario == Hash("WORLD_HUMAN_DRINKING_DRUNK");

        // The same joaat the game's GET_HASH_KEY uses.
        public static uint Hash(string text)
        {
            uint h = 0;
            foreach (char ch in (text ?? "").ToLowerInvariant())
            {
                h += ch;
                h += h << 10;
                h ^= h >> 6;
            }
            h += h << 3;
            h ^= h >> 11;
            h += h << 15;
            return h;
        }
    }
}
