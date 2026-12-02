// The two pieces of that RedM playlist that belong in this co-op.
// Sire VLC's scripts are paid RedM resources and do not run here.
// A hotel night is theirs (Sleep & Hotel). A plant you kneel at, and an
// animal you study in eagle eye, is theirs (Herbs, Collector, Legendaries).
// Both games share the same spot. Outfits, lanterns and wagons already travel
// with the look and the wagon snapshot.
using System;
using System.Collections.Generic;
using System.Globalization;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SessionLife
    {
        struct Inn { public string Name; public Vector3 At; }

        static readonly Inn[] Inns =
        {
            new Inn { Name = "Valentine", At = new Vector3(-326f, 765f, 117.5f) },
            new Inn { Name = "Strawberry", At = new Vector3(-1815f, -370f, 163f) },
            new Inn { Name = "Rhodes", At = new Vector3(1336f, -1372f, 80f) },
            new Inn { Name = "Saint Denis", At = new Vector3(2632f, -1224f, 53f) },
            new Inn { Name = "Van Horn", At = new Vector3(2950f, 522f, 45f) },
            new Inn { Name = "Blackwater", At = new Vector3(-815f, -1318f, 43.5f) },
            new Inn { Name = "Tumbleweed", At = new Vector3(-5512f, -2974f, -1.5f) },
        };

        const float Door = 18f;
        struct Mark { public Vector3 At; public int Blip; public long Until; }
        static readonly List<Mark> _marks = new List<Mark>();
        static uint _key, _kneel;
        static bool _keyReady, _wasKneeling, _nearSaid, _restSaid, _markSaid;
        static long _restMs = -60000, _eyeMs;

        public static void Tick(ServerLink link, int ped, Vector3 pos, long now)
        {
            FadeMarks(now);
            if (link == null || ped == 0 || Held()) return;
            Inn here = default;
            bool inn = NearInn(pos, out here);
            if (inn && !_nearSaid)
            {
                _nearSaid = true;
                CoopScript.Say("Co-op: " + here.Name + " hotel. Press the interact key to sleep until morning.");
                CoopScript.Log("hotel: at " + here.Name);
            }
            if (!inn) _nearSaid = false;
            if (!_keyReady) { _key = MISC.GET_HASH_KEY("INPUT_CONTEXT_A"); _kneel = MISC.GET_HASH_KEY("WORLD_PLAYER_DYNAMIC_KNEEL"); _keyReady = true; }
            if (inn && _key != 0 && Pressed(_key) && now - _restMs > 60000)
            {
                _restMs = now;
                Morning(ped);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, "rest");
                if (!_restSaid) { _restSaid = true; CoopScript.Log("hotel: slept until morning"); }
            }
            bool kneeling = _kneel != 0 && PED.IS_PED_USING_SCENARIO_HASH(ped, _kneel);
            if (kneeling && !_wasKneeling)
                link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Field(pos));
            _wasKneeling = kneeling;
            if (now - _eyeMs < 2500) return;
            _eyeMs = now;
            if (!PLAYER._IS_SECONDARY_SPECIAL_ABILITY_ACTIVE(PLAYER.PLAYER_ID())) return;
            int aimed = 0;
            unsafe { PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(PLAYER.PLAYER_ID(), &aimed); }
            if (!Peds.Exists(aimed) || !ENTITY.GET_IS_ANIMAL(aimed)) return;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Atmosphere, Field(Peds.Position(aimed)));
        }

        public static bool Take(string text, long now)
        {
            if (text == "rest")
            {
                int ped = PLAYER.PLAYER_PED_ID();
                if (ped != 0) Morning(ped);
                return true;
            }
            if (text == null || !text.StartsWith("field ")) return false;
            var f = text.Split(' ');
            if (f.Length < 4) return false;
            if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) return false;
            var at = new Vector3(x, y, z);
            foreach (var m in _marks)
                if (m.At.DistanceTo(at) < 4f) return true;
            int blip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_OBJECTIVE"), at);
            Blips.Note(blip);
            if (blip != 0) Blips.Mine.Add(blip);
            _marks.Add(new Mark { At = at, Blip = blip, Until = now + 90000 });
            if (_marks.Count > 12) Drop(0);
            if (!_markSaid) { _markSaid = true; CoopScript.Log("field: a plant or an animal she studied is on your map"); }
            return true;
        }

        public static void Clear()
        {
            while (_marks.Count > 0) Drop(0);
        }

        static void Morning(int ped)
        {
            CLOCK.SET_CLOCK_TIME(6, 30, 0);
            ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, 0, 100);
            ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, 1, 100);
            ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(ped, 2, 100);
            int horse = Game.Player.ActiveHorse?.Handle ?? 0;
            if (Peds.Exists(horse))
            {
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(horse, 0, 100);
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(horse, 1, 100);
            }
            CoopScript.Say("Co-op: slept until morning.");
        }

        static string Field(Vector3 at) =>
            "field " + at.X.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Y.ToString("0.##", CultureInfo.InvariantCulture)
            + " " + at.Z.ToString("0.##", CultureInfo.InvariantCulture);

        static bool NearInn(Vector3 pos, out Inn inn)
        {
            inn = default;
            float best = Door;
            bool found = false;
            foreach (var i in Inns)
            {
                float d = pos.DistanceTo(i.At);
                if (d < best) { best = d; inn = i; found = true; }
            }
            return found;
        }

        static void FadeMarks(long now)
        {
            for (int i = _marks.Count - 1; i >= 0; i--)
                if (now >= _marks[i].Until) Drop(i);
        }

        static void Drop(int i)
        {
            int b = _marks[i].Blip;
            Blips.Remove(ref b);
            _marks.RemoveAt(i);
        }

        static bool Pressed(uint control) =>
            PAD.IS_CONTROL_JUST_PRESSED(0, control) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, control);

        static bool Held() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || Cutscenes.Playing
            || CoopScript.DoorShop();
    }
}
