// A shop or trader's own clerk. The guest's sweep hides script-made people and deletes
// everyone else while the host's world is showing, and the double rule hides a person
// standing on a copy. A clerk is one of those people: the shop script claims them as
// you walk up, and the next sweep takes them. Both games keep their own, and neither
// sends that clerk, so the counter you can actually trade with stays put.
using System.Collections.Generic;
using RDR2.Native;

namespace RDR2Coop.Mod
{
    static class ShopStaff
    {
        static uint[] _scripts, _models;
        static bool _logged;

        // Story shops and the camps the trapper stands in. Not a robbery, not the online barber.
        static readonly string[] ScriptNames =
        {
            "shop_bait", "shop_barber", "shop_butcher", "shop_doctor", "shop_dynamic",
            "shop_fence", "shop_general", "shop_gunsmith", "shop_horse_shop", "shop_horse_shop_sp",
            "shop_hotel", "shop_market", "shop_newspaper_boy", "shop_pearson", "shop_photo_studio",
            "shop_post_office", "shop_tailor", "shop_train_station", "shop_trapper",
            "bigvalleytrapper", "dakotarivertrapper", "roanoketrapper", "talltreestrapper",
            "av_shopkeeper_restock",
        };

        // The clerk models the shop script finds already standing there. A name the game
        // does not have simply never matches.
        static readonly string[] ModelNames =
        {
            "U_M_M_ValGenStoreOwner_01", "U_M_M_StrGenStoreOwner_01", "U_M_M_RhdGenStoreOwner_01",
            "U_M_M_RhdGenStoreOwner_02", "U_M_M_NbxGeneralStoreOwner_01", "U_M_M_ARMGENERALSTOREOWNER_01",
            "U_M_M_WaLGENERALSTOREOWNER_01", "U_M_O_BlWGeneralStoreOwner_01", "U_F_M_TumGeneralStoreOwner_01",
            "U_M_M_ValGunsmith_01", "U_M_M_RhdGunsmith_01", "U_M_M_NbxGunsmith_01",
            "U_M_M_AsbGunsmith_01", "U_M_M_TumGunsmith_01",
            "U_M_M_ValDoctor_01", "U_M_M_RHDDOCTOR_01",
            "U_M_M_ValBarber_01", "S_M_M_Barber_01",
            "U_M_M_VALBUTCHER_01", "U_M_M_TumButcher_01", "S_M_M_UNIBUTCHERS_01",
            "S_M_M_Tailor_01",
            "U_M_M_SDTRAPPER_01",
            "U_M_M_SDEXOTICSSHOPKEEPER_01", "U_M_O_VhTExoticShopkeeper_01",
            "U_M_M_ValHotelOwner_01",
            "U_M_M_SDPHOTOGRAPHER_01", "U_M_O_BLWPHOTOGRAPHER_01",
            "S_M_Y_NewspaperBoy_01",
            "U_M_M_BwmStablehand_01", "U_M_M_NBXLiveryWorker_01", "S_M_M_LiveryWorker_01",
            "S_M_M_TrainStationWorker_01", "U_M_M_ARMTRAINSTATIONWORKER_01", "U_M_M_BlWTrainStationWorker_01",
            "U_M_M_RhdTrainStationWorker_01", "U_M_M_TUMTRAINSTATIONWORKER_01", "U_M_O_RigTrainStationWorker_01",
            "U_M_M_VhtStationClerk_01", "U_M_M_StrFreightStationOwner_01",
        };

        public static bool Is(int ped)
        {
            if (ped == 0) return false;
            Ensure();
            uint model;
            try { model = ENTITY.GET_ENTITY_MODEL(ped); }
            catch (System.Exception) { return false; }
            if (Has(_models, model)) return true;
            // The script native is the same one the sweep already uses on mission people.
            // An ambient clerk is caught by the model list above; a fence or a bait
            // shop is caught once its script claims them, which is as you walk up.
            bool mission;
            try { mission = ENTITY.IS_ENTITY_A_MISSION_ENTITY(ped); }
            catch (System.Exception) { return false; }
            if (!mission) return false;
            try
            {
                unsafe
                {
                    ulong* arg = stackalloc ulong[4];
                    uint owner = ENTITY._GET_ENTITY_SCRIPT(ped, arg);
                    if (Has(_scripts, owner)) return true;
                }
            }
            catch (System.Exception) { }
            return false;
        }

        public static void Note()
        {
            if (_logged) return;
            _logged = true;
            CoopScript.Log("shop: the clerk stays, so both of you can use the counter");
        }

        static void Ensure()
        {
            if (_scripts != null) return;
            _scripts = Hash(ScriptNames);
            _models = Hash(ModelNames);
        }

        static uint[] Hash(string[] names)
        {
            var list = new List<uint>(names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                uint h = MISC.GET_HASH_KEY(names[i]);
                if (h != 0) list.Add(h);
            }
            return list.ToArray();
        }

        static bool Has(uint[] set, uint value)
        {
            if (value == 0 || set == null) return false;
            for (int i = 0; i < set.Length; i++)
                if (set[i] == value) return true;
            return false;
        }
    }
}
