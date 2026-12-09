// One animal, fish, or horse in a partner's wagon. A person is never made. Nothing is made during a hold.
using System.Collections.Generic;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class WagonLoad
    {
        static readonly Dictionary<byte, int> Copy = new Dictionary<byte, int>();
        static readonly Dictionary<byte, uint> Shown = new Dictionary<byte, uint>();
        static readonly Dictionary<byte, int> Bed = new Dictionary<byte, int>();
        static readonly Dictionary<byte, uint> Refused = new Dictionary<byte, uint>();

        public static void Show(byte who, int vehicle)
        {
            if (who == 0) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet
                || !Peds.Gate.Open)
                return;
            if (MissionProbe.StoryMission)
            {
                Drop(who);
                return;
            }
            uint want = HaulHeard.For(who);
            Copy.TryGetValue(who, out int copy);
            Shown.TryGetValue(who, out uint had);
            Bed.TryGetValue(who, out int bed);
            if (want == 0 || vehicle == 0 || !Peds.Exists(vehicle))
            {
                Drop(who);
                return;
            }
            try { if (!VEHICLE.IS_DRAFT_VEHICLE(vehicle)) { Drop(who); return; } }
            catch { return; }
            if (Refused.TryGetValue(who, out uint no) && no == want) return;
            if (want == had && copy != 0 && Peds.Exists(copy) && bed == vehicle && ENTITY.IS_ENTITY_ATTACHED_TO_ENTITY(copy, vehicle))
                return;
            if (!Ready(want)) return;
            Drop(who);
            Make(who, vehicle, want);
        }

        static bool Ready(uint model)
        {
            if (model == 0 || !new RDR2.Model(model).IsInCdImage) return false;
            if (STREAMING.HAS_MODEL_LOADED(model)) return true;
            STREAMING.REQUEST_MODEL(model, false);
            return false;
        }

        static void Make(byte who, int vehicle, uint model)
        {
            var at = Peds.Position(vehicle);
            int made = 0;
            bool ped = false;
            try { ped = STREAMING.IS_MODEL_A_PED(model); }
            catch { return; }
            if (ped)
            {
                made = Peds.TrySpawn(model, at, 0f);
                if (made == 0) return;
                try
                {
                    if (PED.IS_PED_HUMAN(made))
                    {
                        Peds.Delete(made);
                        Refused[who] = model;
                        return;
                    }
                    ENTITY.SET_ENTITY_HEALTH(made, 0, 0);
                    PED.SET_PED_CAN_RAGDOLL(made, false);
                    PED.SET_PED_CAN_BE_TARGETTED(made, false);
                }
                catch
                {
                    Peds.Delete(made);
                    return;
                }
            }
            else
            {
                try
                {
                    if (STREAMING.IS_MODEL_A_VEHICLE(model) || !ENTITY._IS_CARRIABLE_MODEL(model))
                    {
                        Refused[who] = model;
                        return;
                    }
                    made = OBJECT.CREATE_OBJECT(model, at, false, false, true, false, true);
                }
                catch { return; }
                if (made == 0) return;
                try { TASK._MAKE_OBJECT_CARRIABLE(made); }
                catch { }
            }
            try
            {
                ENTITY.SET_ENTITY_INVINCIBLE(made, true);
                ENTITY.SET_ENTITY_COLLISION(made, false, false);
                ENTITY._SET_ENTITY_FULLY_LOOTED(made, true);
                ENTITY.ATTACH_ENTITY_TO_ENTITY(made, vehicle, 0, 0f, -1.1f, 0.55f, 0f, 90f, 90f, false, false, false, ped, 2, true, false, false);
            }
            catch
            {
                Peds.Delete(made);
                return;
            }
            Carrying.Copies.Add(made);
            Copy[who] = made;
            Shown[who] = model;
            Bed[who] = vehicle;
        }

        static void Drop(byte who)
        {
            if (Copy.TryGetValue(who, out int copy) && copy != 0)
            {
                Carrying.Copies.Remove(copy);
                Peds.Delete(copy);
            }
            Copy.Remove(who);
            Shown.Remove(who);
            Bed.Remove(who);
        }
    }
}
