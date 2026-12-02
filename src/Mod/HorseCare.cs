// Brushing, feeding and patting the horse. The owner's game plays it as an
// animal interaction, which is not a scenario, so the stand-in never saw it.
// The same hash is what an NPC copy plays when the owner is doing it.
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class HorseCare
    {
        static uint _brush, _feed, _pat, _oint;
        static bool _ready;

        static void Ready()
        {
            if (_ready) return;
            _brush = MISC.GET_HASH_KEY("Interaction_Brush");
            _feed = MISC.GET_HASH_KEY("Interaction_Food");
            _pat = MISC.GET_HASH_KEY("Interaction_Pat");
            _oint = MISC.GET_HASH_KEY("Interaction_Ointment");
            _ready = true;
        }

        public static bool Is(uint hash)
        {
            Ready();
            return hash != 0 && (hash == _brush || hash == _feed || hash == _pat || hash == _oint);
        }

        // 0 when they are not tending a horse.
        public static uint Read(int ped)
        {
            Ready();
            if (ped == 0) return 0;
            try
            {
                if (TASK.IS_PED_RUNNING_TASK_ITEM_INTERACTION(ped))
                {
                    uint state = TASK.GET_ITEM_INTERACTION_STATE(ped);
                    if (Is(state)) return state;
                    uint item = TASK.GET_ITEM_INTERACTION_ITEM_ID(ped);
                    if (item == MISC.GET_HASH_KEY("KIT_HORSE_BRUSH") || item == MISC.GET_HASH_KEY("CONSUMABLE_HORSE_BRUSH"))
                        return _brush;
                    if (item == MISC.GET_HASH_KEY("CONSUMABLE_HORSE_MEAL") || item == MISC.GET_HASH_KEY("CONSUMABLE_HORSE_STIMULANT"))
                        return _feed;
                    if (item == MISC.GET_HASH_KEY("CONSUMABLE_HORSE_MEDICINE") || item == MISC.GET_HASH_KEY("CONSUMABLE_HORSE_OINTMENT"))
                        return _oint;
                }
                if (PED._IS_ANIMAL_INTERACTION_RUNNING(ped)) return _brush;
            }
            catch (System.Exception) { }
            return 0;
        }

        public static void Fill(ref PlayerState s, int ped)
        {
            if (s.Scenario != 0 || s.Mounted) return;
            uint kind = Read(ped);
            if (kind != 0) s.Scenario = kind;
        }

        public static void Play(int ped, int horse, uint kind)
        {
            if (!Peds.Exists(ped) || !Peds.Exists(horse) || !Is(kind)) return;
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, false);
            PED.SET_PED_KEEP_TASK(ped, true);
            TASK.TASK_ANIMAL_INTERACTION(ped, horse, kind, 0, false);
        }

        // The horse they are stood at. Not the player, and not a horse someone is riding
        // unless it is the one we were given.
        public static int Beside(int ped, int prefer)
        {
            if (Peds.Exists(prefer) && Peds.Position(prefer).DistanceTo(Peds.Position(ped)) < 4f) return prefer;
            var at = Peds.Position(ped);
            int best = 0;
            float bestD = 4f;
            foreach (int h in EntityScan.Peds(new[] { at }, bestD))
            {
                if (h == ped || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                if (!PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(h))) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d >= bestD) continue;
                bestD = d;
                best = h;
            }
            return best;
        }
    }
}
