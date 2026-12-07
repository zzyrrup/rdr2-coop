// Script performances the game runs as a move network (alloc8or's move_networks list).
// Walking, riding and aiming networks are left out: those already follow the packet.
// A match is the network hash _GET_TASK_MOVE_NETWORK_ID returns. The copy starts that
// same network. Lassoer, while the action is Scripted, is an index into States.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class MoveNets
    {
        static readonly Dictionary<uint, string> _byHash = new Dictionary<uint, string>();

        // One main clip. Not LocoMotion, PedMotion, or the weapon-aim networks.
        static readonly string[] Names =
        {
            "script_BE22_BuildRoof",
            "script_be22_buildroof_part2",
            "Script_BE22_Foundations",
            "script_be22_pulldownhouse",
            "script_BE22_WallPannels",
            "script_BE22_wall_lifting",
            "Script_BEECHERS_FLOOR_BUILDING",
            "Script_BOU1_Cliff_Lift_Arthur",
            "Script_BOU1_Cliff_Lift_Fugitive",
            "Script_BRT1_ServeDrinks_Glass",
            "Script_BRT1_ServeDrinks_Refactored_01",
            "script_FiveFingerFillet",
            "Script_Fusar2_ChairRock",
            "Script_Fussar1_HeavyDoor",
            "Script_Fussar1_HeavyDoor_Gloria",
            "script_gang2_ballooncontrol",
            "script_gang2_ballooncontrol_performance",
            "script_gang2_operatorshot_ballooncontrol",
            "Script_GNG2_RopeClimb",
            "Script_JACK2_SuckDogVenom",
            "Script_MAR5_FixFence",
            "Script_MAR5_MilkCow_Bucket",
            "script_mar5_milkcow_cow",
            "script_mar5_milkcow_john",
            "Script_MAR8_LAST_NAIL",
            "script_mar53_foal_birthing",
            "Script_Mini_Game_Bathing_Deluxe",
            "Script_Mini_Game_Bathing_Regular",
            "Script_Mini_Game_Dominoes",
            "Script_MOB4_HealJules_Arthur_Refactored",
            "Script_MOB4_HealJules_Bandage_Refactored",
            "Script_MOB4_HealJules_Dutch_Refactored",
            "Script_MOB4_HealJules_Jules_Refactored",
            "Script_MPOUT4_Safecrack_Player",
            "Script_MUD1_FixWagonWheel_NoSpin",
            "Script_MUD5_Safecrack_Player",
            "Script_MUD5_Safecrack_Safe",
            "script_nts2_cornered_on_cliff",
            "Script_ODriscolls3_Mini_Game_Swinging",
            "Script_PropCampfire",
            "script_REV1_TrackRescue",
            "Script_SALOON1_Drown",
            "script_surgery_cauterize",
            "script_surgery_gouge",
            "script_surgery_heat",
            "script_Surgery_Pour_with_requests",
            "Script_TRN3_Dynamite_Plunger",
            "Script_TRN3_Lowering_TNT",
            "script_TRN3_Lowering_TNT_Refactored",
            "Script_TRN3_Lowering_TNT_Rope",
            "Script_UTP1_PullLever",
            "Script_WNT4_DynamiteTerminals",
            "Script_WNT4_DynamiteTerminals_Refactored",
            "script_wnt4_train_hang",
            "TaskAmbientClipsIdle",
            "TaskAmbientReact",
            "TaskBeingLootedTake",
            "TaskCutScene",
            "TaskDuel",
            "TaskEmote",
            "TaskGenericApproachAction",
            "TaskGunslingerDuel",
            "TaskHumanInteraction",
            "TaskInspection",
            "TaskInspectionObject",
            "TaskItemInteractionState",
            "TaskLoot",
            "TaskLootable",
            "TaskLootLong",
            "TaskLootVehicle",
            "TaskMotionItemInteraction",
            "TaskMotionItemInteractionState",
            "TaskMotionPlaySingleAnimClip",
            "TaskMotionPlaySingleAnimClipInline",
            "TaskMoveBlackjackDealer",
            "TaskMoveBlackjackPlayer",
            "TaskMovePoker",
            "TaskMovePokerMP",
            "TaskOfferItem",
            "TaskPerformCarrierAction",
            "TaskPickupOnFoot",
            "TaskPlantBomb",
            "TaskPlayCuffedAnim",
            "TaskPointAt",
            "TaskReachArm",
            "TaskScriptedAnimation",
            "TaskShellShocked",
            "TaskWhistle",
            "YawSweepFishing_3Dir3LeanFwdLean",
        };

        // Index 1 is the first name. 0 means the state is not one of these.
        static readonly string[] States =
        {
            "Intro", "Loop", "Outro", "Idle", "Action", "Base", "Play", "Start", "End",
            "Enter", "Exit", "Hold", "Perform", "Main", "Wait", "React", "Success", "Fail",
            "Pull", "Push", "Use", "Open", "Close", "Sit", "Stand", "Kneel", "Drink", "Eat",
            "Work", "Cast", "Reel", "Hook", "Struggle", "Pour", "Lift", "Drop", "Heal",
        };

        static MoveNets()
        {
            foreach (string name in Names)
            {
                uint h = CampPlay.Hash(name);
                if (!_byHash.ContainsKey(h)) _byHash[h] = name;
            }
        }

        public static bool IsPerformance(uint hash) => hash != 0 && _byHash.ContainsKey(hash);

        public static string Name(uint hash)
        {
            string name;
            return _byHash.TryGetValue(hash, out name) ? name : null;
        }

        public static byte StateIndex(string state)
        {
            if (string.IsNullOrEmpty(state)) return 0;
            for (int i = 0; i < States.Length; i++)
                if (string.Equals(States[i], state, System.StringComparison.OrdinalIgnoreCase))
                    return (byte)(i + 1);
            return 0;
        }

        public static string StateName(byte index) =>
            index >= 1 && index <= States.Length ? States[index - 1] : null;
    }
}
