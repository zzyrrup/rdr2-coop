// Getting on or off a script horse makes the game spawn a second horse of the same breed
// beside it. The one they are on stays. The extra is hidden and removed the frame it is seen.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class HorseDup
    {
        const int WatchMs = HorseWatch.Ms;
        const float Near = 14f;

        struct Watch
        {
            public int Horse;
            public uint Model;
            public long Until;
            public Vector3 At;
            public HashSet<int> Known;
            public bool Said;
            public int Active;
            public Vector3 ActiveAt;
            public float Range;
        }

        static bool _wasOn;
        static int _wasMount;

        static readonly List<Watch> _open = new List<Watch>();

        public static void Arm(int horse, long now)
        {
            if (!Peds.Exists(horse) || !PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(horse))) return;
            var at = Peds.Position(horse);
            var known = new HashSet<int>();
            foreach (int h in EntityScan.Peds(new[] { at }, 18f))
                if (Peds.Exists(h) && PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(h))) known.Add(h);
            known.Add(horse);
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

        // The frame they get on, the extra is often already beside the horse.
        // Only that horse, the one they left, and their saddle horse stay.
        static void WatchPlayer(long now)
        {
            int me = 0;
            try { me = PLAYER.PLAYER_PED_ID(); } catch (System.Exception) { return; }
            if (me == 0) return;
            bool on = false;
            int mount = 0;
            try
            {
                on = PED.IS_PED_ON_MOUNT(me);
                if (on) mount = PED.GET_MOUNT(me);
            }
            catch (System.Exception) { on = false; }
            if (on && mount != 0 && (!_wasOn || mount != _wasMount))
            {
                int left = _wasMount;
                Arm(mount, now);
                if (_open.Count > 0)
                {
                    var w = _open[_open.Count - 1];
                    if (w.Horse == mount)
                    {
                        var keep = new HashSet<int> { mount };
                        if (left != 0) keep.Add(left);
                        if (w.Active != 0) keep.Add(w.Active);
                        w.Known = keep;
                        w.Range = 6f;
                        _open[_open.Count - 1] = w;
                    }
                }
            }
            _wasOn = on;
            _wasMount = mount;
        }

        public static void Tick(long now)
        {
            WatchPlayer(now);
            if (_open.Count == 0) return;
            // A cutscene settle stays quiet. A mission hold does not: the extra
            // horse from a dismount was surviving the whole fight.
            if (MissionProbe.RestartHold || MissionProbe.HostQuiet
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
                float reach = w.Range > 0f ? w.Range : Near;
                int saddleNow = 0, activeNow = 0;
                try
                {
                    saddleNow = PLAYER._GET_SADDLE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                    activeNow = Game.Player.ActiveHorse?.Handle ?? 0;
                }
                catch (System.Exception) { saddleNow = 0; activeNow = 0; }
                foreach (int h in EntityScan.Peds(new[] { origin }, reach))
                {
                    if (w.Known.Contains(h) || h == w.Horse) continue;
                    if (!Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                    if (!PED._IS_THIS_MODEL_A_HORSE(ENTITY.GET_ENTITY_MODEL(h))) continue;
                    if (h == riding) continue;
                    if (HorseKeep.Spare(h == saddleNow, h == activeNow, h == riding))
                    {
                        var nowAt = Peds.Position(h);
                        if (h == w.Active && HorseKeep.PutBack(h == saddleNow, w.ActiveAt.DistanceTo(origin), nowAt.DistanceTo(w.ActiveAt)))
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
                    if (ENTITY.GET_ENTITY_MODEL(h) != w.Model) continue;
                    if (Peds.Ours.Contains(h) || WaitingHorses.IsWaiting(h)) continue;
                    if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                    if (h == saddleNow && h == w.Active) continue;
                    int rider = 0;
                    try { rider = PED._GET_RIDER_OF_MOUNT(h, false); }
                    catch (System.Exception) { rider = 0; }
                    if (rider == me || rider == riding) continue;
                    if (rider != 0 && !Peds.Ours.Contains(rider)) continue;
                    float beside = Peds.Position(h).DistanceTo(origin);
                    if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h) && beside > 6f) continue;
                    if (rider != 0) PED._REMOVE_PED_FROM_MOUNT(rider, true, false);
                    var under = Peds.Position(h);
                    ENTITY.SET_ENTITY_VISIBLE(h, false);
                    ENTITY.SET_ENTITY_ALPHA(h, 0, false);
                    ENTITY.SET_ENTITY_COORDS(h, under.X, under.Y, under.Z - 40f, false, false, false, false);
                    Peds.Delete(h);
                    w.Known.Add(h);
                    if (!w.Said)
                    {
                        w.Said = true;
                        CoopScript.Log("horse: removed the extra one");
                    }
                    _open[i] = w;
                }
            }
        }
    }
}
