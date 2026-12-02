// Wear and Emotes (0.8.0, [Visuals] in RDR2Coop.ini). How wet and how dirty our clothes are, and
// the scenario we play (a bench, a chair, a rail, the campfire, the bedroll...), go out with our
// position; a partner's stand-in gets their wet or muddy clothes and plays their scenario where
// they are, the way NPC copies do in MirrorWorld. A lost hat needs nothing here: the hat is a
// piece of the outfit Looks.Capture sends (again within 2 s of a change), and the stand-in is
// dressed again from scratch.
using System;
using System.Collections.Generic;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class Wear
    {
        // _GET_PED_DIRT_LEVEL(ped, composite layer): 0..1, blood included as far as the game counts it.
        // ScriptHookRDR2DotNet 2.2.0 only has it unnamed.
        const ulong GetPedDirtLevel = 0x0105FEE8F9091255;
        static float _wet;
        static byte _dirt;
        static long _readMs = -1;

        // Ours, read twice a second. Nothing reads how wet the game has made us: being in water up
        // to the waist wets us to the waist, swimming all over, then it dries (WearLevels.Wet). Rain
        // isn't counted: it falls on the stand-in too.
        public static void Ours(int ped, long now, ref PlayerState s)
        {
            if (_readMs < 0 || now - _readMs >= 500)
            {
                float water = PED.IS_PED_SWIMMING(ped) ? 1f : ENTITY.GET_ENTITY_SUBMERGED_LEVEL(ped);
                _wet = WearLevels.Wet(_wet, water, _readMs < 0 ? 0 : now - _readMs);
                _dirt = WearLevels.ToByte(Function.Call<float>(GetPedDirtLevel, ped, true));
                _readMs = now;
            }
            s.Wet = WearLevels.ToByte(_wet);
            s.Dirt = _dirt;
        }

        sealed class Shown { public int Ped; public uint Look; public byte Wet, Dirt; public long Ms; }
        static readonly Dictionary<byte, Shown> _shown = new Dictionary<byte, Shown>();

        // Theirs on their stand-in (id: the player), at most once a second and only on a real change.
        // look: the look last put on it; a new stand-in or new clothes start clean and dry, so they
        // get it all again a second later, once dressed. 0 from players before 0.8.0: nothing changes.
        public static void Show(byte id, int ped, uint look, PlayerState s, long now)
        {
            if (!_shown.TryGetValue(id, out var w) || w.Ped != ped || w.Look != look)
                _shown[id] = w = new Shown { Ped = ped, Look = look, Ms = now };
            if (now - w.Ms < 1000) return;
            w.Ms = now;
            if (WearLevels.Wetter(s.Wet, ref w.Wet))
            {
                // shortcut: the scale is a guess (height in metres up from the feet, amount 0..1); check it in game.
                PED.SET_PED_WETNESS_HEIGHT(ped, s.Wet / 255f * 2f);
                PED._0xF9CFF5BB70E8A2CB(ped, s.Wet / 255f);   // _SET_PED_WETNESS_AMOUNT, used with the height in R*'s scripts
                CoopScript.Log($"player {id}'s stand-in: wet {s.Wet * 100 / 255}%");
            }
            if (WearLevels.DirtChanged(s.Dirt, ref w.Dirt))
            {
                PED._SET_PED_DIRT_CLEANED(ped, s.Dirt / 255f, -1, true, true);   // sets the dirt level; R*'s baths pass 0
                if (s.Dirt < WearLevels.Step && !Blood.JustSprayed(ped)) { PED.CLEAR_PED_ENV_DIRT(ped); PED.CLEAR_PED_BLOOD_DAMAGE(ped); }   // they bathed: mud and blood off too
                CoopScript.Log($"player {id}'s stand-in: dirt {s.Dirt * 100 / 255}%");
            }
        }
    }

    // A hit that was already applied, not a new scan of the street. Quiet ticks
    // skip it: those are the ones that closed the host.
    static class Blood
    {
        const int KeepMs = 1000;
        static int _ped;
        static long _ms = -10000;

        public static void Spray(int ped, bool head, uint weapon = 0, bool round = true)
        {
            if (ped == 0 || Quiet() || !PED.IS_PED_HUMAN(ped)) return;
            int tick = Environment.TickCount;
            for (int i = 0; i < _once.Length; i++)
                if (_once[i].Ped == ped && _once[i].Tick == tick) return;
            _once[_onceAt] = (ped, tick);
            _onceAt = (_onceAt + 1) % _once.Length;
            // The packs RDO applies on the ped that got hit, so the other screen
            // shows the same gore. PD_Blood_Spray_FRONT_V1 is beat_chain_gang,
            // beat_corpse_cart and beat_torch_procession. The face packs are
            // beat_corpse_cart / beat_torch_procession. PD_Ped_Throat_slash,
            // PD_Face_Splatter, PD_Fall_death and PD_BulletFatalShotgun_Enemy
            // are the same family.
            PED.APPLY_PED_DAMAGE_PACK(ped, "PD_Blood_Spray", 0f, head ? 1.6f : 1f);
            PED.APPLY_PED_DAMAGE_PACK(ped, "PD_Blood_Spray_FRONT_V1", 0f, 1f);
            if (head)
            {
                PED.APPLY_PED_DAMAGE_PACK(ped, "PD_Face_Splatter", 0f, 1f);
                PED.APPLY_PED_DAMAGE_PACK(ped, (ped & 1) == 0 ? "PD_Blood_face_right" : "PD_Blood_face_left", 0f, 1f);
            }
            if (weapon != 0 && WEAPON.IS_WEAPON_MELEE_WEAPON(weapon))
                PED.APPLY_PED_DAMAGE_PACK(ped, "PD_Ped_Throat_slash", 0f, 1f);
            if (ENTITY.IS_ENTITY_DEAD(ped))
            {
                if (!head) PED.APPLY_PED_DAMAGE_PACK(ped, "PD_Fall_death", 0f, 1f);
                if (weapon != 0 && WEAPON.IS_WEAPON_SHOTGUN(weapon))
                    PED.APPLY_PED_DAMAGE_PACK(ped, "PD_BulletFatalShotgun_Enemy", 0f, 1f);
            }
            Splat(ped, head ? Hit.HeadBone : 0);
            _ped = ped;
            _ms = Environment.TickCount;
            // A hit that already arrived on the wire is the hit. A second round
            // is only for a wound this game has not already fired.
            if (head && round) Cue(ped, weapon, false);
        }

        // The pop itself, for a head shot that already killed them on the other
        // screen. A live ped gets the projectile first, so HeadBleed builds the
        // gore from a shot it can see, then the head goes.
        public static void Pop(int ped, uint weapon)
        {
            if (ped == 0 || Quiet() || !PED.IS_PED_HUMAN(ped)) return;
            Cue(ped, weapon, true);
        }

        static void Splat(int ped, int bone)
        {
            Vector3 at = bone != 0 ? PED.GET_PED_BONE_COORDS(ped, bone, 0f, 0f, 0f) : Peds.Position(ped);
            if (at.X * at.X + at.Y * at.Y + at.Z * at.Z < 1f) at = Peds.Position(ped);
            GRAPHICS._ADD_BLOOD_TRAIL_SPLAT(at);
            GRAPHICS._ADD_BLOOD_POOL(at, false);
        }

        // HeadBleed V2 only builds its gore when this game sees a projectile hit.
        // A synced head wound is a script hit, so this fires a visible round into
        // the head. No owner, so it is not a second kill. A killing shot then pops
        // the head. Quiet ticks do not reach this.
        static void Cue(int ped, uint weapon, bool lethal)
        {
            if (weapon != 0 && (WEAPON.IS_WEAPON_MELEE_WEAPON(weapon) || (!WEAPON.IS_WEAPON_A_GUN(weapon) && !WEAPON.IS_WEAPON_BOW(weapon))))
                return;
            if (weapon == 0) weapon = 0x169F59F7;
            long now = Environment.TickCount;
            for (int i = 0; i < _cue.Length; i++)
                if (_cue[i].Ped == ped && unchecked(now - _cue[i].Ms) < 800) return;
            Vector3 at = PED.GET_PED_BONE_COORDS(ped, Hit.HeadBone, 0f, 0f, 0f);
            if (at.X * at.X + at.Y * at.Y + at.Z * at.Z < 1f) return;
            if (!ENTITY.IS_ENTITY_DEAD(ped))
            {
                Vector3 from = at + ENTITY.GET_ENTITY_FORWARD_VECTOR(ped) * 0.45f;
                MISC.SHOOT_SINGLE_BULLET_BETWEEN_COORDS(from, at, lethal ? 1 : 1, true, weapon, 0, false, false, 800f, false);
            }
            if (lethal) PED.EXPLODE_PED_HEAD(ped, weapon);
            int slot = 0;
            long oldest = long.MaxValue;
            for (int i = 0; i < _cue.Length; i++)
                if (_cue[i].Ms < oldest) { oldest = _cue[i].Ms; slot = i; }
            _cue[slot] = (ped, now);
            if (!_said) { _said = true; CoopScript.Log(lethal ? "gore: the head pop is on this screen" : "gore: head hit played on this game so HeadBleed sees it too"); }
        }

        public static void Pool(int ped)
        {
            if (ped == 0 || Quiet()) return;
            GRAPHICS._ADD_BLOOD_POOLS_FOR_PED(ped);
        }

        public static bool JustSprayed(int ped) => ped != 0 && ped == _ped && unchecked(Environment.TickCount - (int)_ms) < KeepMs;

        static readonly (int Ped, int Tick)[] _once = new (int, int)[8];
        static int _onceAt;
        static readonly (int Ped, long Ms)[] _cue = new (int, long)[8];
        static bool _said;

        static bool Quiet() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
    }

    static class Emotes
    {
        static uint _ours;
        static long _readMs = -1;

        // The scenario we play, 0 = none, read four times a second the way OwnedWorld reads NPCs'.
        public static uint Ours(int ped, long now)
        {
            if (_readMs >= 0 && now - _readMs < 250) return _ours;
            _readMs = now;
            return _ours = OwnedWorld.ActionOf(ped, out uint scenario) == EntityAction.Scenario ? scenario : 0;
        }

        // One per stand-in: the scenario it plays and when that last changed.
        public sealed class Act { public uint Scenario; public long Ms = -1000; }

        // Their scenario on the stand-in, in place where they are, as MirrorWorld.ActOut does. True
        // while it plays, so it isn't steered; it stands up when they stop, or walk off.
        public static bool Play(int ped, PlayerState s, long now, Act act)
        {
            if (HorseCare.Is(s.Scenario)) return false;   // a brush or a pat, played on the horse, not as a chair
            if (s.Scenario == 0 && act.Scenario == 0) return false;   // the usual case, and players before 0.8.0
            if (now - act.Ms < 500) return act.Scenario != 0;         // two changes a second at most, however their game flickers
            var at = CoopScript.ToGame(s.Position);
            uint want = EmoteRules.Want(s.Scenario, s.Velocity.Length, Peds.Position(ped).DistanceTo(at));
            if (want == act.Scenario) return want != 0;
            if (act.Scenario != 0) TASK.CLEAR_PED_TASKS(ped, false, false);   // stand up
            act.Scenario = want;
            act.Ms = now;
            if (want == 0) return false;
            bool held = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!held && CampPlay.OnGround(want) && !TASK.DOES_SCENARIO_EXIST_IN_AREA(at, 1.5f, true, 0, false))
            {
                TASK.TASK_START_SCENARIO_IN_PLACE_HASH(ped, want, 0, true, 0, s.Heading, false);
                if (CampPlay.Drunk(want)) AUDIO.SET_PED_IS_DRUNK(ped, true);   // net_assassination WORLD_HUMAN_DRINKING_DRUNK
                CoopScript.Log($"camp: stand-in plays {want:X8}");
                return true;
            }
            MirrorWorld.PlayScenario(ped, want, at, s.Heading);
            CoopScript.Log($"a stand-in plays scenario {want:X8}");
            return true;
        }
    }
}
