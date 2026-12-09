// A fish model the story game carries. One catch marks that water for both players.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class Fish
    {
        static readonly HashSet<uint> Models = new HashSet<uint>();

        static Fish()
        {
            foreach (string name in Names) Models.Add(LawRules.Joaat(name));
        }

        public static bool Is(uint model) => model != 0 && Models.Contains(model);

        static readonly string[] Names =
        {
            "A_C_FISHBLUEGIL_01_MS", "A_C_FISHBLUEGIL_01_SM",
            "A_C_FISHBULLHEADCAT_01_MS", "A_C_FISHBULLHEADCAT_01_SM",
            "A_C_FISHCHAINPICKEREL_01_MS", "A_C_FISHCHAINPICKEREL_01_SM",
            "A_C_FISHCHANNELCATFISH_01_LG", "A_C_FISHCHANNELCATFISH_01_XL",
            "A_C_FISHLAKESTURGEON_01_LG",
            "A_C_FISHLARGEMOUTHBASS_01_LG", "A_C_FISHLARGEMOUTHBASS_01_MS",
            "A_C_FISHLONGNOSEGAR_01_LG",
            "A_C_FISHMUSKIE_01_LG",
            "A_C_FISHNORTHERNPIKE_01_LG",
            "A_C_FISHPERCH_01_MS", "A_C_FISHPERCH_01_SM",
            "A_C_FISHRAINBOWTROUT_01_LG", "A_C_FISHRAINBOWTROUT_01_MS",
            "A_C_FISHREDFINPICKEREL_01_MS", "A_C_FISHREDFINPICKEREL_01_SM",
            "A_C_FISHROCKBASS_01_MS", "A_C_FISHROCKBASS_01_SM",
            "A_C_FISHSALMONSOCKEYE_01_LG", "A_C_FISHSALMONSOCKEYE_01_ML", "A_C_FISHSALMONSOCKEYE_01_MS",
            "A_C_FISHSMALLMOUTHBASS_01_LG", "A_C_FISHSMALLMOUTHBASS_01_MS",
        };
    }
}
