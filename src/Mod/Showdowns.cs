// The showdown's game side. Kills the scoreboard already credits feed the
// formats that score bodies. Wanted, goods, and staying alive are read here.
using System;
using System.Collections.Generic;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class Showdowns
    {
        static Showdown _live;
        static long _now;
        static bool _hooked;
        static uint _named;
        static readonly HashSet<uint> Smoke = new HashSet<uint>();

        public static void Setup(Action<string> done)
        {
            var rows = new List<(string, Action)>();
            for (int i = 0; i < Showdown.Formats.Length; i++)
            {
                int format = i;
                rows.Add((Showdown.Formats[i], () => done(Showdown.Params(format))));
            }
            PickList.Open("Showdown", rows, () => done(null), "Ninety seconds. The higher score wins.");
        }

        public static void View(Contest contest, long now)
        {
            if (!_hooked) { Kills.Killed += OnKill; _hooked = true; SmokeWeapons(); }
            var show = contest as Showdown;
            if (show == null) { _live = null; _named = 0; return; }
            _live = show;
            _now = now;
            if (MissionProbe.StoryMission || MissionProbe.InMissionScene) return;
            try
            {
                int ped = PLAYER.PLAYER_PED_ID();
                if (ped == 0) return;
                if (show.Format == 0 && _named == 0) _named = Weapon(ped);
                if (!Showdown.LiveScore(show.Format)) return;
                if (show.Format == 2) show.Note(LAW.GET_WANTED_SCORE(PLAYER.PLAYER_ID()));
                else if (show.Format == 3) show.Note(RolePlay.Goods);
                else show.Note(ENTITY.IS_ENTITY_DEAD(ped) ? 0 : (int)Math.Min(_now - show.StartedAt, Showdown.LengthMs));
            }
            catch (Exception) { }
        }

        static void OnKill(byte player, bool human, uint model)
        {
            try
            {
                var show = _live;
                if (show == null || player != show.Me || Showdown.LiveScore(show.Format)) return;
                if (MissionProbe.StoryMission || MissionProbe.InMissionScene) return;
                int ped = PLAYER.PLAYER_PED_ID();
                uint weapon = Weapon(ped);
                bool named = _named != 0 && weapon == _named;
                bool smoke = Smoke.Contains(weapon);
                bool inside = true;
                if (show.Format == 7)
                {
                    var at = Peds.Position(ped);
                    var start = show.PosOf?.Invoke(show.Me);
                    inside = start == null || (at.X - start.Value.X) * (at.X - start.Value.X) + (at.Y - start.Value.Y) * (at.Y - start.Value.Y) < 40f * 40f;
                }
                int points = Showdown.Point(show.Format, human, named, smoke, inside);
                show.Add(points);
            }
            catch (Exception e) { CoopScript.Log("showdown: " + e.Message); }
        }

        static void SmokeWeapons()
        {
            foreach (var name in new[] { "weapon_thrown_dynamite", "weapon_thrown_molotov" })
                Smoke.Add(LawRules.Joaat(name));
        }

        static unsafe uint Weapon(int ped)
        {
            uint w = 0;
            try { if (!WEAPON.GET_CURRENT_PED_WEAPON(ped, &w, true, 0, false)) return 0; }
            catch (Exception) { return 0; }
            return w;
        }
    }
}
