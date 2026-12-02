// Getting off a script horse (the stand-in's, or a partner's while riding double) makes the
// game spawn a second horse of the same breed beside it. The one they were on stays.
// Anything of that breed that was not already there is the extra, and it goes.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;

namespace RDR2Coop.Mod
{
    static class HorseDup
    {
        const int WatchMs = 8000;
        const float Near = 14f;

        struct Watch
        {
            public int Horse;
            public uint Model;
            public long Until;
            public Vector3 At;
            public HashSet<int> Known;
            public bool Said;
            public int Active;       // the player's saddle horse when they got off
            public Vector3 ActiveAt;
        }

        static readonly List<Watch> _open = new List<Watch>();

        public static void Arm(int horse, long now)
        {
            if (!Peds.Exists(horse) || !PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(horse))) return;
            var at = Peds.Position(horse);
            var known = new HashSet<int>();
            foreach (int h in EntityScan.Peds(new[] { at }, 30f))
                if (Peds.Exists(h) && PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(h))) known.Add(h);
            known.Add(horse);
            try { known.Add(PED._GET_LAST_MOUNT(PLAYER.PLAYER_PED_ID())); }
            catch (System.Exception) { }
            int active = 0;
            Vector3 activeAt = at;
            try
            {
                active = Game.Player.ActiveHorse?.Handle ?? 0;
                if (Peds.Exists(active)) activeAt = Peds.Position(active);
            }
            catch (System.Exception) { active = 0; }
            _open.Add(new Watch
            {
                Horse = horse,
                Model = ENTITY.GET_ENTITY_MODEL(horse),
                Until = now + WatchMs,
                At = at,
                Known = known,
                Active = active,
                ActiveAt = activeAt,
            });
        }

        public static void Tick(long now)
        {
            if (_open.Count == 0) return;
            // The checkpoint frame stays quiet. A mission hold does not: the extra
            // horse from a dismount was surviving the whole fight, because the hold
            // never let this look run.
            if (MissionProbe.ScanHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            int me = PLAYER.PLAYER_PED_ID();
            int riding = 0;
            try { if (me != 0 && PED.IS_PED_ON_MOUNT(me)) riding = PED.GET_MOUNT(me); }
            catch (System.Exception) { riding = 0; }
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                var w = _open[i];
                if (now > w.Until || w.Model == 0) { _open.RemoveAt(i); continue; }
                var origin = Peds.Exists(w.Horse) ? Peds.Position(w.Horse) : w.At;
                foreach (int h in EntityScan.Peds(new[] { origin }, Near))
                {
                    if (w.Known.Contains(h) || h == w.Horse) continue;
                    if (!Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                    if (!PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(h))) continue;
                    // Their own saddle horse warps in beside the one they just left.
                    // It goes back to where it was standing. A new horse of the same
                    // breed is the extra the game spawned, and that one goes.
                    // Getting off put her on a horse that was not there. That one is the extra.
                    if (h == riding)
                    {
                        if (w.Known.Contains(h) || h == w.Active) continue;
                        try { PED._REMOVE_PED_FROM_MOUNT(me, true, false); }
                        catch (System.Exception) { continue; }
                    }
                    if (h == w.Active)
                    {
                        var nowAt = Peds.Position(h);
                        if (w.ActiveAt.DistanceTo(origin) > 12f && nowAt.DistanceTo(w.ActiveAt) > 12f)
                        {
                            ENTITY.SET_ENTITY_COORDS(h, w.ActiveAt, false, false, false, false);
                            if (!w.Said)
                            {
                                w.Said = true;
                                CoopScript.Log("horse: put the saddle horse back after the dismount");
                            }
                            _open[i] = w;
                        }
                        continue;
                    }
                    if (h != riding && ENTITY.GET_ENTITY_MODEL(h) != w.Model) continue;
                    if (Peds.Ours.Contains(h) || WaitingHorses.IsWaiting(h)) continue;
                    if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h)) continue;   // her story horse: deleting it closed the host
                    if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                    int rider = 0;
                    try { rider = PED._GET_RIDER_OF_MOUNT(h, false); }
                    catch (System.Exception) { rider = 0; }
                    if (rider != 0 && rider != me && !Peds.Ours.Contains(rider)) continue;
                    if (rider != 0) PED._REMOVE_PED_FROM_MOUNT(rider, true, false);
                    Peds.Delete(h);
                    w.Known.Add(h);
                    if (!w.Said)
                    {
                        w.Said = true;
                        CoopScript.Log("horse: removed the extra one from getting off");
                    }
                    _open[i] = w;
                }
            }
        }
    }
}
