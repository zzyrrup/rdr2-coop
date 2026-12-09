// Ride double ([Convenience] RideDouble): sit behind a partner on their horse. Next to their horse
// (3 m, them in the saddle) the game's mount key (F) or [Keys] RideDouble puts us in the seat behind
// the rider. In our game their horse is their stand-in's (Puppet), so we send RidingWith = them
// (Riding.AsPassenger) and their game sits our stand-in behind them on their real horse (Carry).
// The game's dismount key or RideDouble again gets us off, and so does their getting off or leaving.
// Seats as Rockstar's own scripts use them: -1 is the rider, 0 the seat behind (SET_PED_ONTO_MOUNT);
// a ped comes off with _REMOVE_PED_FROM_MOUNT (TASK_DISMOUNT_ANIMAL differs in later ScriptHookRDR2DotNet builds).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class RideDouble
    {
        const int Seat = 0;                      // behind the rider
        const float Reach = 3f;
        const uint MountKey = 0xCEFD9220;        // INPUT_ENTER: mount (F)
        const uint DismountKey = 0xCBDB82A8;     // INPUT_HORSE_EXIT

        public Keys Key = Keys.None;             // [Keys] RideDouble
        public static byte With { get; private set; }   // whose horse we sit on, 0 = nobody's
        int _horse;                              // their stand-in's horse, in our game
        string _withName = "";
        byte _near;                              // a partner whose horse we could get on now (looked for every 200 ms)
        int _nearHorse;
        bool _takeMountKey, _keyPressed, _seated, _keyHeld, _mapOpen;
        long _lastLook, _onSince, _offAt, _unseatedSince, _leftAt;
        // Partners whose stand-in we sat behind a rider here (on our horse, or another stand-in's), and when.
        readonly Dictionary<byte, (int horse, long at)> _carried = new Dictionary<byte, (int horse, long at)>();
        readonly Dictionary<byte, long> _boarding = new Dictionary<byte, long>();
        readonly Dictionary<byte, long> _leaving = new Dictionary<byte, long>();
        readonly Dictionary<byte, long> _holdOff = new Dictionary<byte, long>();
        // Horse handle to the stand-in sitting behind its rider, so deleting that horse takes them off first.
        static readonly Dictionary<int, int> _passenger = new Dictionary<int, int>();
        static uint _rearGun;
        static int _lassoSince;

        public bool OnKey(Keys k)
        {
            if (!Extras.RideDouble || Key == Keys.None || k != Key) return false;
            _keyPressed = true;   // acted on in the tick
            return true;
        }

        // Our own seat, every tick. puppets: the other players' stand-ins here; stateOf: their latest states.
        public void Tick(int me, bool down, IDictionary<byte, Puppet> puppets, Func<byte, PlayerState> stateOf, ServerLink link, long now)
        {
            if (!Extras.RideDouble) return;
            if (_leftAt != 0)
            {
                if (!Quiet())
                {
                    if (PED.IS_PED_ON_MOUNT(me) && now - _leftAt < 2500) return;
                    if (PED.IS_PED_ON_MOUNT(me)) PED._REMOVE_PED_FROM_MOUNT(me, true, false);
                }
                else return;
                _leftAt = 0;
                PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 0);
                if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, false);
            }
            // "Mount your horse" is her own horse. F next to the host was sitting
            // the guest behind her and then throwing them off.
            if (MissionAssist.OwnHorse)
            {
                if (With != 0)
                {
                    CoopScript.Log("ride double: getting off " + _withName + "'s horse: mount your own");
                    Off(me, now); With = 0; _horse = 0; _unseatedSince = 0;
                }
                _near = 0;
                _takeMountKey = false;
                _keyPressed = false;
                return;
            }
            if (With != 0) { WhileRiding(me, down, puppets, stateOf, now); return; }
            if (now - _lastLook >= 200 || _keyPressed) { _lastLook = now; Look(me, down, puppets, stateOf); }
            bool go = _keyPressed;
            _keyPressed = false;
            if (_near == 0)
            {
                if (go) CoopScript.Say("Co-op: stand next to a partner on their horse to ride with them");
                return;
            }
            if (_takeMountKey && !MissionProbe.StoryMission)
            {
                PAD.DISABLE_CONTROL_ACTION(0, MountKey, false);   // F by their horse sits us behind them, never pulls them off
                go |= PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, MountKey);
            }
            if (!go || !Peds.Exists(_nearHorse) || Quiet()) return;   // (gone since the last look: the next one finds out)
            HorseDup.Arm(_nearHorse, now);
            try
            {
                int saddle = PLAYER._GET_SADDLE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
                if (saddle != 0 && saddle != _nearHorse) HorseDup.Arm(saddle, now);
            }
            catch (Exception) { }
            HorseDup.Tick(now);
            TASK.TASK_MOUNT_ANIMAL(me, _nearHorse, 3000, Seat, 1.5f, 1, 0, 0);
            With = _near; _horse = _nearHorse; _near = 0; _withName = Clean(link.NameOf(With));
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 1);   // never: at a canter the game threw the passenger off its partner's stand-in's horse (tested 30 Oct)
            _onSince = _lastLook = now; _seated = false; _offAt = 0; _unseatedSince = 0; _keyHeld = true;
            CoopScript.Say($"Co-op: riding with {_withName} (dismount to get off)");
            CoopScript.Log($"ride double: behind {_withName}");
        }

        // The nearest partner's horse we could get on: them in the saddle, the seat behind free, us on foot
        // with empty arms (carrying something, F stows it on their horse as usual).
        void Look(int me, bool down, IDictionary<byte, Puppet> puppets, Func<byte, PlayerState> stateOf)
        {
            _near = 0;
            if (down || MissionProbe.InMissionScene || MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || PED.IS_PED_ON_MOUNT(me) || PED.IS_PED_IN_ANY_VEHICLE(me, false)
                || ENTITY.IS_ENTITY_DEAD(me) || PED.IS_PED_CARRYING_SOMETHING(me)) return;
            var at = Peds.Position(me);
            float best = Reach;
            foreach (var kv in puppets)
            {
                int horse = kv.Value.HorseHandle;
                if (horse == 0 || !Riding.CanCarry(stateOf(kv.Key)) || PED.GET_MOUNT(kv.Value.Handle) != horse || !PED._IS_MOUNT_SEAT_FREE(horse, Seat)) continue;
                float d = Peds.Position(horse).DistanceTo(at);
                if (d > best) continue;
                best = d; _near = kv.Key; _nearHorse = horse;
            }
            if (_near == 0) return;
            // Our own horse nearer still: F mounts it as usual (RideDouble's key still works).
            int mine = PLAYER._GET_SADDLE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
            _takeMountKey = !(Peds.Exists(mine) && Peds.Position(mine).DistanceTo(at) < best);
        }

        // Behind someone. RideDouble's key gets us off at once; the game's dismount key after a moment, if the
        // game hasn't let us down itself by then; their getting off, going down or leaving at once.
        void WhileRiding(int me, bool down, IDictionary<byte, Puppet> puppets, Func<byte, PlayerState> stateOf, long now)
        {
            // The pause map hides the rider for a moment and reports them off the horse.
            // That was ending the seat and vanishing them on the other screen.
            if (HUD.IS_PAUSE_MENU_ACTIVE())
            {
                _mapOpen = true;
                if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, true);
                return;
            }
            if (_mapOpen)
            {
                _mapOpen = false;
                if (Peds.Exists(_horse) && PED.GET_MOUNT(me) != _horse && PED._IS_MOUNT_SEAT_FREE(_horse, Seat))
                {
                    PED.SET_PED_ONTO_MOUNT(me, _horse, Seat, true);
                    CoopScript.Log("ride double: back in the seat after the map");
                }
            }
            if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, true);
            // The mount key that sat us behind them is still down for a few frames: on a horse the same key is the
            // game's dismount, and it took us straight off again (a tester's ride ended within a second every time,
            // 30 Oct; our own tests used RideDouble's key). Held off until the key is let go.
            if (_keyHeld)
            {
                PAD.DISABLE_CONTROL_ACTION(0, MountKey, false);
                PAD.DISABLE_CONTROL_ACTION(0, DismountKey, false);
                _keyHeld = PAD.IS_DISABLED_CONTROL_PRESSED(0, MountKey) || PAD.IS_DISABLED_CONTROL_PRESSED(0, DismountKey);
            }
            else if (_keyPressed) { _keyPressed = false; Off(me, now); With = 0; _horse = 0; return; }
            else if (_offAt == 0 && (PAD.IS_CONTROL_JUST_PRESSED(0, DismountKey) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, DismountKey))) _offAt = now + 1500;
            else if (_offAt != 0 && now >= _offAt) { _offAt = 0; Off(me, now); With = 0; _horse = 0; return; }
            // The rear seat greys the lasso and the drag. The reset is every frame.
            // A quiet hold does not touch it. Aim with nothing in hand takes the lasso.
            if (!Quiet() && _horse != 0 && PED.GET_MOUNT(me) == _horse) AllowRearLasso(me);
            if (now - _lastLook < 200) return;
            _lastLook = now;
            if (PED.GET_MOUNT(me) != _horse)
            {
                if (now - _onSince < 3500) return;   // the rear get-on is still playing
                if (!Quiet() && Peds.Exists(_horse) && PED._IS_MOUNT_SEAT_FREE(_horse, Seat))
                {
                    PED.SET_PED_ONTO_MOUNT(me, _horse, Seat, true);
                    if (PED.GET_MOUNT(me) == _horse) return;
                }
                if (!_seated) CoopScript.Say($"Co-op: couldn't get on {_withName}'s horse");
                int on = PED.GET_MOUNT(me);
                CoopScript.Log($"ride double: off {_withName}'s horse" + (_seated ? "" : " (never got on)") + $" (now on {on}, theirs {_horse} exists {Peds.Exists(_horse)}, their stand-in on it {(puppets.TryGetValue(With, out var sp) && PED.GET_MOUNT(sp.Handle) == _horse)})");
                With = 0; _horse = 0; _offAt = 0; _unseatedSince = 0;
                PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 0);   // the game's own again
                if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, false);
                return;
            }
            _seated = true;
            // The horse goes down (knocked over, tripped, shot) or its rider is thrown in their game: we come off too,
            // tumbling as a rider would (never-knocked-off only holds while the ride is a ride). Not for a fall alone:
            // a horse in the air over a fence or a drop counts as falling.
            var rs = stateOf(With);
            bool riderDown = (rs.Flags & (StateFlags.Downed | StateFlags.Dead)) != 0;
            string thrown = ENTITY.IS_ENTITY_DEAD(_horse) ? "their horse died" : PED.IS_PED_RAGDOLL(_horse) ? "their horse went down"
                          : (rs.Pose & PoseFlags.Ragdoll) != 0 ? "they were thrown" : null;
            if (thrown != null)
            {
                CoopScript.Log($"ride double: thrown off {_withName}'s horse: {thrown}");
                PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 0);
                PED.SET_PED_TO_RAGDOLL(me, 1500, 3000, 0, false, false, null);   // the next look ends the ride
                return;
            }
            string why = down ? "we're down or busy" : MissionProbe.InMissionScene ? "a mission scene" : !puppets.TryGetValue(With, out var p) ? "their stand-in went"
                       : p.HorseHandle != _horse ? $"their horse changed ({_horse} -> {p.HorseHandle})" : !Riding.CanCarry(rs) ? $"their game says they can't carry (mounted {rs.Mounted}, flags {rs.Flags})" : null;
            bool carry = why != null && why.StartsWith("their game says") && !riderDown;
            if (carry && now - _onSince < 1000) why = null;
            // One state after a checkpoint said she was off while she was still
            // in the saddle, and that threw the guest. Two and a half seconds of
            // the same answer, then get off. A scene still ends the seat at once.
            if (carry && why != null && !MissionProbe.InMissionScene)
            {
                if (_unseatedSince == 0) _unseatedSince = now;
                int grace = (rs.Pose & PoseFlags.Aiming) != 0 ? 6000 : 4500;
                if (now - _unseatedSince < grace) why = null;
            }
            else _unseatedSince = 0;
            if (why != null) { CoopScript.Log($"ride double: getting off {_withName}'s horse: {why}"); if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, false); Off(me, now); With = 0; _horse = 0; return; }
        }

        // A partner's game says they sit behind st.RidingWith: put their stand-in in the seat behind that rider
        // here (on our own horse when it's us), or take it down once they've got off. True while it sits
        // there: nothing else may steer it then.
        public bool Carry(byte id, Puppet p, PlayerState st, byte myId, Puppet riderPuppet, long now)
        {
            if (!Extras.RideDouble) return false;
            _carried.TryGetValue(id, out var c);
            if (st.RidingWith == 0 && c.horse == 0 && !_leaving.ContainsKey(id) && !_boarding.ContainsKey(id)) return false;
            if (!p.Exists) return false;
            if (Quiet())
            {
                if (_leaving.ContainsKey(id) || _boarding.ContainsKey(id)) return true;
                return st.RidingWith != 0 && c.horse != 0;
            }
            int horse = st.RidingWith == 0 ? 0 : st.RidingWith == myId ? MyMount() : riderPuppet?.HorseHandle ?? 0;
            if (WaitingHorses.All.Contains(horse)) horse = 0;
            int on = PED.GET_MOUNT(p.Handle);
            if (st.RidingWith == 0)
            {
                _boarding.Remove(id);
                if (c.horse != 0 && on == c.horse)
                {
                    bool fighting = (st.Pose & (PoseFlags.Aiming | PoseFlags.Reloading)) != 0;
                    int grace = Riding.DismountGrace(fighting);
                    if (grace > 0)
                    {
                        if (!_holdOff.TryGetValue(id, out long since)) { _holdOff[id] = now; return true; }
                        if (now - since < grace) return true;
                    }
                    _holdOff.Remove(id);
                    if (!_leaving.TryGetValue(id, out long started))
                    {
                        PED.SET_PED_CONFIG_FLAG(p.Handle, 307, true);
                        HorseDup.Arm(c.horse, now);
                        TASK.TASK_DISMOUNT_ANIMAL(p.Handle, 0, 0, 0, 0, 0);
                        _leaving[id] = now;
                        return true;
                    }
                    if (now - started < 2500) return true;
                    PED._REMOVE_PED_FROM_MOUNT(p.Handle, true, false);
                }
                _leaving.Remove(id);
                _carried.Remove(id);
                Forget(p.Handle);
                return false;
            }
            _leaving.Remove(id);
            _holdOff.Remove(id);
            if (horse != 0 && on == horse)
            {
                Remember(horse, p.Handle);
                _carried[id] = (horse, now);
                _boarding.Remove(id);
                return true;
            }
            bool waited = false;
            if (_boarding.TryGetValue(id, out long began))
            {
                if (now - began < 3000) return true;
                _boarding.Remove(id);
                waited = true;
            }
            if (horse == 0 || Peds.Position(horse).DistanceTo(CoopScript.ToGame(st.Position)) > 10f) return false;
            if (!waited)
            {
                if (!PED._IS_MOUNT_SEAT_FREE(horse, Seat)) return false;
                TASK.TASK_MOUNT_ANIMAL(p.Handle, horse, 3000, Seat, 1.5f, 1, 0, 0);
                _boarding[id] = now;
                return true;
            }
            PED.SET_PED_ONTO_MOUNT(p.Handle, horse, Seat, true);
            Remember(horse, p.Handle);
            _carried[id] = (horse, now);
            return true;
        }

        // The horse is about to go. The passenger comes off it first, in the same seat they were put in.
        public static void DropPassengers(int horse)
        {
            if (horse == 0 || !_passenger.TryGetValue(horse, out int ped)) return;
            _passenger.Remove(horse);
            if (ped != 0 && PED.IS_PED_ON_MOUNT(ped) && PED.GET_MOUNT(ped) == horse)
                PED._REMOVE_PED_FROM_MOUNT(ped, true, false);
        }

        static void Remember(int horse, int ped)
        {
            if (horse != 0 && ped != 0) _passenger[horse] = ped;
        }

        static void Forget(int ped)
        {
            if (ped == 0) return;
            int found = 0;
            foreach (var kv in _passenger)
                if (kv.Value == ped) { found = kv.Key; break; }
            if (found != 0) _passenger.Remove(found);
        }

        // A stand-in's horse is about to be deleted (they got off, left or changed horse): get us off it first.
        public static void LetGo(int horse)
        {
            if (!Extras.RideDouble || horse == 0) return;
            int me = PLAYER.PLAYER_PED_ID();
            if (PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == horse) PED._REMOVE_PED_FROM_MOUNT(me, true, false);
        }

        // What moves when co-op takes us somewhere (F9, the party fetching us, the host joining a guest): our
        // horse with us on it, else us. Behind a partner we get off first: that horse is their stand-in's, which
        // goes straight back to them, and would take us with it.
        public static int Mover(RDR2.Ped me)
        {
            if (!me.IsOnMount || me.CurrentMount == null) return me.Handle;
            if (With == 0) return me.CurrentMount.Handle;
            PED._REMOVE_PED_FROM_MOUNT(me.Handle, true, false);   // at once, as Rockstar's scripts do right before moving a rider
            return me.Handle;
        }

        // What we send while behind someone: on foot, RidingWith set.
        public void Fill(ref PlayerState s) { if (With != 0) s = Riding.AsPassenger(s, With); }

        // Session over: the stand-ins and their horses are gone (LetGo got us off ours first).
        public void Clear()
        {
            if (With != 0)
            {
                int me = PLAYER.PLAYER_PED_ID();
                PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, 0);
                if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, false);
            }
            With = 0; _horse = 0; _near = 0; _offAt = 0; _unseatedSince = 0; _leftAt = 0; _mapOpen = false;
            _rearGun = 0; _lassoSince = 0;
            _carried.Clear(); _boarding.Clear(); _leaving.Clear(); _passenger.Clear();
        }

        static int MyMount() { int me = PLAYER.PLAYER_PED_ID(); return PED.IS_PED_ON_MOUNT(me) ? PED.GET_MOUNT(me) : 0; }

        static bool Quiet() => MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;

        static void AllowRearLasso(int me)
        {
            PED.SET_PED_RESET_FLAG(me, 27, false);
            PED.SET_PED_RESET_FLAG(me, 131, false);
            PED.SET_PED_RESET_FLAG(me, 295, false);
            PED.SET_PED_CONFIG_FLAG(me, 157, false);
            PED.SET_PED_CONFIG_FLAG(me, 249, false);
            int inv = INVENTORY._INVENTORY_GET_INVENTORY_ID_FROM_PED(me);
            INVENTORY._INVENTORY_ENABLE_WEAPONS(inv);
            INVENTORY._INVENTORY_ENABLE_ITEM(inv, LassoThrow.Lasso);
            INVENTORY._INVENTORY_ENABLE_ITEM(inv, LassoThrow.Reinforced);
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            uint held = Peds.CurrentWeapon(me);
            bool gun = held != 0 && held != unarmed && !LassoThrow.IsLasso(held);
            if (gun) { _rearGun = held; _lassoSince = 0; }
            bool aim = PAD.IS_CONTROL_PRESSED(0, LassoThrow.HorseAimControl)
                || PAD.IS_DISABLED_CONTROL_PRESSED(0, LassoThrow.HorseAimControl);
            bool shoot = false;
            try { shoot = PED.IS_PED_SHOOTING(me); } catch (Exception) { }
            // A lasso held for a moment is the one they picked from the wheel.
            // Aim or a shot with a gun already out puts that gun back.
            if (LassoThrow.IsLasso(held))
            {
                if (_lassoSince == 0) _lassoSince = Environment.TickCount;
                if ((aim || shoot) && _rearGun != 0 && unchecked(Environment.TickCount - _lassoSince) < 400
                    && WEAPON.HAS_PED_GOT_WEAPON(me, _rearGun, 0, false))
                {
                    Peds.StowCoil(me);
                    WEAPON.REMOVE_WEAPON_FROM_PED(me, held, true, 0);
                    WEAPON.SET_CURRENT_PED_WEAPON(me, _rearGun, true, 0, false, false);
                    _lassoSince = 0;
                }
                return;
            }
            if ((held == 0 || held == unarmed) && (aim || shoot) && _rearGun != 0
                && WEAPON.HAS_PED_GOT_WEAPON(me, _rearGun, 0, false))
            {
                Peds.StowCoil(me);
                WEAPON.SET_CURRENT_PED_WEAPON(me, _rearGun, true, 0, false, false);
            }
        }

        void Off(int me, long now)
        {
            if (me != 0) PED.SET_PED_CONFIG_FLAG(me, 307, true);
            if (Quiet() || _leftAt != 0) return;
            _leftAt = now;
            if (PED.IS_PED_ON_MOUNT(me))
            {
                HorseDup.Arm(PED.GET_MOUNT(me), now);
                TASK.TASK_DISMOUNT_ANIMAL(me, 0, 0, 0, 0, 0);
            }
        }

        // Names come from strangers: no game markup in what we draw.
        static string Clean(string name) => new string(name.Where(ch => ch != '~' && ch != '<' && ch != '>').ToArray());
    }
}
