// Another player as seen in our world: a ped we spawn and steer, plus a horse
// when they ride. While our game runs the area they are in, it also catches
// hits from our NPCs so their own character can take them.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Puppet
    {
        public uint PedModel { get; private set; }
        public int Handle => _ped;
        public int DragVictim => _dragVictim;
        public bool Lassoing { get; set; }
        public int HorseHandle => _horse;
        public byte Who;
        public bool HasWaitingHorse => !_wasMounted && Peds.Exists(_horse);   // their horse stands where they got off
        public uint HorseModel => _horseModel;
        int _ped;
        int _horse;
        uint _horseModel;
        long _emptyMountSince;
        int _blip;
        long _lastTaskMs;
        bool _standing, _horseStanding;
        // Our player sitting behind this stand-in (ride double): the game threw them off within a second or two when
        // the horse itself was given orders (29 Oct, both ways round). [Testing] RideDoubleSteer picks how the horse
        // is moved then: "rider" orders the stand-in in the saddle (as the game does with a gang member and a passenger),
        // "horse" the old way, "none" not at all. RideDoubleGroup=Yes also puts the stand-in in our group meanwhile.
        public static string CarrySteer = "rider";
        public static bool CarryGroup;
        bool _carrying;
        bool _wasMounted, _horseMiss, _mounting, _dismounting;
        long _mountMs, _dismountMs, _offMs, _wrongMountSince;
        byte _coreHealth, _coreStamina;
        uint _badMount;
        bool _catchHits;
        bool _missionMark;
        long _drunkMs;
        byte _drunkByte;
        readonly PuppetAim _aim = new PuppetAim();   // their aim and shots (AimShots.cs)
        public readonly Carrying Carried = new Carrying();   // what they carry (Carrying.cs)

        public bool Tackling { get; set; }
        public bool Exists => Peds.Exists(_ped);
        public Vector3 Position => Peds.Position(_ped);

        public static Puppet Spawn(uint model, uint fallbackModel, Vector3 at, float heading, string name)
        {
            uint requested = model;   // compared next tick: the fallback must not look like a change
            int ped = Peds.Spawn(model, at, heading);
            if (ped == 0 && model != fallbackModel)
            {
                CoopScript.Log($"model {model:X8} not available, using {fallbackModel:X8}");
                model = fallbackModel;
                ped = Peds.Spawn(model, at, heading);
            }
            if (ped == 0) return null;

            ENTITY.SET_ENTITY_INVINCIBLE(ped, true);
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);   // never: on or off a horse is their game's call (it threw riders off at speed)
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, false);
            PED.SET_PED_CAN_BE_TARGETTED(ped, false);
            // Running into a partner knocked their stand-in down in this game only. A real fall still comes over the wire.
            PED.SET_PED_CAN_RAGDOLL_FROM_PLAYER_IMPACT(ped, false);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, MISC.GET_HASH_KEY("PLAYER"));
            AllowLock(ped);

            int blip = MAP.BLIP_ADD_FOR_ENTITY(MISC.GET_HASH_KEY("BLIP_STYLE_FRIENDLY"), ped);
            if (blip != 0) MAP._SET_BLIP_NAME(blip, NameTag.Blip(name));
            Blips.Note(blip);

            return new Puppet { PedModel = requested, _ped = ped, _blip = blip };
        }

        // The weapon in their hand (0 or unarmed: empty hands). Given with no ammo:
        // it's for show, and the stand-in ignores threats anyway (Peds.Spawn).
        // False while the weapon's model is still loading.
        static bool HeldInHand(uint weapon)
        {
            bool valid = false, kit = false, lantern = false, torch = false, binoculars = false;
            try
            {
                valid = WEAPON.IS_WEAPON_VALID(weapon);
                kit = WEAPON._IS_WEAPON_KIT(weapon);
                lantern = WEAPON._IS_WEAPON_LANTERN(weapon);
                torch = WEAPON._IS_WEAPON_TORCH(weapon);
                binoculars = WEAPON._IS_WEAPON_BINOCULARS(weapon);
            }
            catch (System.Exception) { return valid; }
            return HeldKit.Show(valid, kit, lantern, torch, binoculars);
        }

        public bool ShowWeapon(uint weapon)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            if (weapon == 0 || weapon == unarmed || !HeldInHand(weapon))
            {
                Peds.StowCoil(_ped);
                if (_clearedFor != unarmed) { WEAPON.REMOVE_ALL_PED_WEAPONS(_ped, true, true); _clearedFor = unarmed; }   // empty hands: no default revolver to fall back on (#97)
                WEAPON.SET_CURRENT_PED_WEAPON(_ped, unarmed, true, 0, false, false);
                return true;
            }
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon)) { WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false); return false; }
            // A reload already has this gun out. Giving it again, or filling the clip, stops the animation.
            if (_reloading && Peds.CurrentWeapon(_ped) == weapon) return true;
            if (LassoThrow.IsLasso(weapon))
            {
                if (Peds.DrawLasso(_ped, weapon)) { _equipMisses = 0; return true; }
                _equipMisses++;
                return false;
            }
            Peds.StowCoil(_ped);
            uint latched = Peds.CurrentWeapon(_ped);
            if (LassoThrow.IsLasso(latched))
                WEAPON.REMOVE_WEAPON_FROM_PED(_ped, latched, true, 0);
            // A thrown weapon left in the hand (dynamite, a knife) blocks the hatchet
            // or the pistol they actually hold. Guns and melee stay; the throw is taken off.
            uint held = Peds.CurrentWeapon(_ped);
            if (held != weapon && held != 0 && held != unarmed
                && !WEAPON.IS_WEAPON_A_GUN(held) && !WEAPON.IS_WEAPON_BOW(held) && !WEAPON.IS_WEAPON_MELEE_WEAPON(held))
                WEAPON.REMOVE_WEAPON_FROM_PED(_ped, held, true, 0);
            // Checked, not assumed: the stand-in often stayed empty-handed (a partner's Cattleman, M1899 and lasso, 30 Oct:
            // "can't see his friend's weapons"); given with ammo, and after a few misses taken away and given afresh.
            // #97: the stand-in kept the game's default sidearm and flipped back to it. It drops
            // everything else first. A lasso is forced into the hand, and a miss is not stripped:
            // taking the weapon away left the stand-in empty.
            bool force = _equipMisses > 0 || LassoThrow.IsLasso(weapon);
            if (weapon != _clearedFor || (_equipMisses > 0 && _equipMisses % 3 == 0))
            {
                WEAPON.REMOVE_ALL_PED_WEAPONS(_ped, true, true);
                _clearedFor = weapon;
                if (!_clearLogged) { _clearLogged = true; CoopScript.Log($"stand-in weapons: everything taken away before showing {weapon:X8} (#97)"); }
            }
            // bIgnoreUnlocks: a gun this story hasn't unlocked yet was refused, so the stand-in kept the default revolver.
            if (!WEAPON.HAS_PED_GOT_WEAPON(_ped, weapon, 0, false) || force)
                WEAPON.GIVE_WEAPON_TO_PED(_ped, weapon, 100, force, false, 0, false, 0.5f, 1f, 0, true, 0f, false);
            WEAPON.SET_PED_INFINITE_AMMO(_ped, true, weapon);
            WEAPON.SET_CURRENT_PED_WEAPON(_ped, weapon, force, 0, false, false);
            WEAPON.SET_PED_CURRENT_WEAPON_VISIBLE(_ped, true, false, false, false);
            uint stuck = Peds.CurrentWeapon(_ped);
            if (stuck != weapon && stuck != 0 && stuck != unarmed)
            {
                WEAPON.REMOVE_WEAPON_FROM_PED(_ped, stuck, true, 0);
                WEAPON.SET_CURRENT_PED_WEAPON(_ped, weapon, true, 0, false, false);
                WEAPON.SET_PED_CURRENT_WEAPON_VISIBLE(_ped, true, false, false, false);
            }
            if (Peds.CurrentWeapon(_ped) == weapon)
            {
                if (_equipMisses > 0) CoopScript.Log($"stand-in weapons: {weapon:X8} in hand after {_equipMisses} miss(es)");
                _equipMisses = 0; return true;
            }
            if (++_equipMisses >= 3 && weapon != _missLoggedFor)
            {
                _missLoggedFor = weapon;
                CoopScript.Log($"stand-in weapons: {weapon:X8} not in hand after {_equipMisses} tries (has it {WEAPON.HAS_PED_GOT_WEAPON(_ped, weapon, 0, false)}, holds {Peds.CurrentWeapon(_ped):X8})");
            }
            if (_equipMisses % 3 == 0) WEAPON.REMOVE_WEAPON_FROM_PED(_ped, weapon, true, 0);
            return false;
        }
        int _equipMisses;
        uint _clearedFor, _missLoggedFor;
        uint _offhandShown;

        // The left-hand gun. The same hash as the right hand is still a second revolver.
        public bool ShowOffhand(uint primary, uint offhand)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            if (offhand == 0 || offhand == unarmed || !WEAPON.IS_WEAPON_VALID(offhand) || LassoThrow.IsLasso(offhand) || LassoThrow.IsLasso(primary))
            {
                if (_offhandShown != 0)
                {
                    WEAPON.SET_CURRENT_PED_WEAPON(_ped, unarmed, true, 1, false, false);
                    if (_offhandShown != primary && _offhandShown != unarmed)
                        WEAPON.REMOVE_WEAPON_FROM_PED(_ped, _offhandShown, true, 0);
                    _offhandShown = 0;
                }
                return true;
            }
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(offhand)) { WEAPON._REQUEST_WEAPON_ASSET(offhand, 31, false); return false; }
            if (_reloading && _offhandShown == offhand) return true;
            WEAPON._SET_ALLOW_DUAL_WIELD(_ped, true);
            int left = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(_ped, 1);
            if (_offhandShown != offhand || left == 0)
            {
                WEAPON.GIVE_WEAPON_TO_PED(_ped, offhand, 100, true, false, 3, primary == offhand, 0.5f, 1f, 0, true, 0f, false);
                WEAPON.SET_PED_INFINITE_AMMO(_ped, true, offhand);
                if (primary != 0 && primary != offhand && primary != unarmed)
                    WEAPON.SET_CURRENT_PED_WEAPON(_ped, primary, true, 0, false, false);
                WEAPON.SET_CURRENT_PED_WEAPON(_ped, offhand, true, 1, false, false);
                WEAPON.SET_PED_CURRENT_WEAPON_VISIBLE(_ped, true, false, false, false);
                left = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(_ped, 1);
            }
            if (left == 0) return false;
            _offhandShown = offhand;
            return true;
        }
        static bool _clearLogged;
        bool _sheathed;
        public bool PullWeapon { get; private set; }

        // p0 is 2 in the scripts that hide the gun, and the change is not immediate, so the holster plays.
        public void ShowSheath(bool on, bool aiming)
        {
            if (!on || aiming)
            {
                if (_sheathed) PullWeapon = true;
                _sheathed = false;
                return;
            }
            if (_sheathed) return;
            _sheathed = true;
            try { WEAPON._HIDE_PED_WEAPONS(_ped, 2, false); }
            catch (System.Exception) { }
        }

        public void TookWeapon() => PullWeapon = false;
        uint _slung;

        // A long arm or a bow they are not holding. The hand weapon is left where it is.
        public void ShowSling(uint weapon)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            if (weapon == unarmed) weapon = 0;
            uint hand = Peds.CurrentWeapon(_ped);
            if (weapon != 0 && weapon == hand) return;
            if (weapon == _slung)
            {
                if (weapon == 0) return;
                try { if (WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(_ped, Sling.RiflePoint) != 0 || WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(_ped, Sling.BowPoint) != 0) return; }
                catch { return; }
            }
            if (_slung != 0 && _slung != weapon && _slung != hand)
            {
                try { WEAPON.REMOVE_WEAPON_FROM_PED(_ped, _slung, true, 0); }
                catch { }
            }
            _slung = 0;
            if (weapon == 0 || !WEAPON.IS_WEAPON_VALID(weapon)) return;
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon)) { WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false); return; }
            bool bow = false, longArm = false;
            try
            {
                bow = WEAPON.IS_WEAPON_BOW(weapon);
                longArm = Sling.LongArm(WEAPON.IS_WEAPON_RIFLE(weapon), WEAPON.IS_WEAPON_REPEATER(weapon), WEAPON.IS_WEAPON_SHOTGUN(weapon), WEAPON._IS_WEAPON_SNIPER(weapon));
            }
            catch { return; }
            int point = Sling.Point(bow, longArm);
            if (point == 0) return;
            try
            {
                WEAPON.GIVE_WEAPON_TO_PED(_ped, weapon, 1, false, true, point, false, 0.5f, 1f, 0, true, 0f, false);
                _slung = weapon;
            }
            catch { }
        }

        // Online locks onto a friend and shows their name. The stand-in stays in the
        // player group and cannot be killed; the lock is only the reticle and the tag.
        public void AllowLock() { if (Exists) AllowLock(_ped); }

        static void AllowLock(int ped)
        {
            PED.SET_PED_CAN_BE_TARGETTED(ped, true);
            PED.SET_PED_CAN_BE_TARGETTED_BY_PLAYER(ped, PLAYER.PLAYER_ID(), true);
            // A partner stands in like one of the gang: focus and aim both take.
            PED.SET_PED_CONFIG_FLAG(ped, 273, false);   // NeverEverTargetThisPed
            PED.SET_PED_CONFIG_FLAG(ped, 301, false);   // DisableInteractionLockonOnTargetPed
            PED.SET_PED_CONFIG_FLAG(ped, 550, false);   // DisableAndBreakAimLockOntoThisPed
            PED.SET_PED_CONFIG_FLAG(ped, 297, true);    // ForceInteractionLockonOnTargetPed
            PED.SET_PED_CONFIG_FLAG(ped, 25, true);     // TreatAsPlayerDuringTargeting
        }

        // The guest's own Arthur. Story play turns random lock-on off on the host;
        // his copy of that ped never got the mission's targeting, so it is put back.
        public static void AllowPlayerLock(int ped)
        {
            if (ped == 0) return;
            int pl = PLAYER.PLAYER_ID();
            PLAYER.SET_PLAYER_LOCKON(pl, true);
            PLAYER.SET_LOCKON_TO_FRIENDLY_PLAYERS(pl, true);
            PLAYER.SET_PLAYER_LOCKON_RANGE_OVERRIDE(pl, 40f);
            PED.SET_PED_CONFIG_FLAG(ped, 7, false);    // DisableLockonToRandomPeds
            PED.SET_PED_CONFIG_FLAG(ped, 8, true);     // AllowLockonToFriendlyPlayers
            PED.SET_PED_RESET_FLAG(ped, 1, false);     // DisablePlayerLockon
        }

        // One of her people, copied onto this game. Friendly ones take the same
        // focus as her gang. Hostile ones take the aim lock, not the greet.
        public static void AllowWorldLock(int ped, bool friendly)
        {
            if (ped == 0) return;
            PED.SET_PED_CAN_BE_TARGETTED(ped, true);
            PED.SET_PED_CAN_BE_TARGETTED_BY_PLAYER(ped, PLAYER.PLAYER_ID(), true);
            PED.SET_PED_CONFIG_FLAG(ped, 273, false);
            PED.SET_PED_CONFIG_FLAG(ped, 301, false);
            PED.SET_PED_CONFIG_FLAG(ped, 550, false);
            PED.SET_PED_CONFIG_FLAG(ped, 297, friendly);
            // Treat-as-player turns a punch into a greet and the health trap never moves.
            PED.SET_PED_CONFIG_FLAG(ped, 25, friendly);
        }

        // On while our game runs the area this player is in: our NPCs' hits on
        // the puppet are caught and sent to them. Off: invincible stand-in.
        public void SetCatchHits(bool on)
        {
            if (on == _catchHits || !Exists) return;
            _catchHits = on;
            if (on) Peds.ArmTrap(_ped);
            else
            {
                ENTITY.SET_ENTITY_INVINCIBLE(_ped, true);
                ENTITY.SET_ENTITY_CAN_BE_DAMAGED(_ped, false);
            }
        }

        long _lastRagdollMs, _upperUntil, _horseCallMs, _spookMs;
        readonly Stance _stance = new Stance();   // their crouch, jumps, climbs and falls ([Visuals] Stance)
        readonly Emotes.Act _act = new Emotes.Act();   // the scenario it plays for its player

        // Seated behind a rider (ride double): no orders, only the flash and bang of their shots.
        public void ShowShots(PlayerState s, long now) { if (Exists) _aim.ShowShots(_ped, s, now); }

        // Rear seat aim. A holster puts the gun away. The solo mounted aim is a different path.
        public void RearAim(PlayerState s, long now) { if (Exists) _aim.Rear(_ped, s, now); }

        public void ShowDrag(PlayerState s, long now)
        {
            if (!Exists) return;
            if ((s.Pose & PoseFlags.Dragging) != 0) Drag(s, now);
            else ReleaseDrag();
        }

        // A whistle they already sent. The horse they left standing comes to them.
        // Not on a hold or the release tick.
        public void CallHorse(long now)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            if (!WaitingHorses.IsWaiting(_horse) || !Peds.Exists(_horse)) return;
            if (now - _horseCallMs < 2000) return;
            _horseCallMs = now;
            TASK.TASK_GO_STRAIGHT_TO_COORD(_horse, Peds.Position(_ped), 2f, 4000, ENTITY.GET_ENTITY_HEADING(_horse), 2f, 0);
        }

        // Their emote (EmoteMenu.cs; the animation is loaded), as a secondary upper-body task: following, walking and
        // riding carry on under it, so Follow needn't know. Not while it lies down or sits in a vehicle, and never on an
        // animal stand-in ([Coop] AppearAs= can be any ped model): the gestures are for a human skeleton.
        public void PlayEmote(string dict, string clip, int ms)
        {
            if (!Exists || !PED.IS_PED_HUMAN(_ped) || PED.IS_PED_RAGDOLL(_ped) || PED.IS_PED_IN_ANY_VEHICLE(_ped, false)) return;
            TASK.TASK_PLAY_ANIM(_ped, dict, clip, 8f, -8f, ms, EmoteList.Flags, 0f, false, 0, false, "", false);
        }

        // A smoke or a guitar: the upper body keeps that one task. Follow does not steer under it.
        public void Upper(long now, int ms)
        {
            if (ms < 500) ms = 500;
            long until = now + ms;
            if (until > _upperUntil) _upperUntil = until;
        }

        // A posse mate in a story mission, not a stranger. Not called on the
        // checkpoint-settle tick: that tick is the one that closed the host.
        public void MissionMark(bool on)
        {
            if (_blip == 0 || !MAP.DOES_BLIP_EXIST(_blip) || on == _missionMark) return;
            _missionMark = on;
            if (on) MAP.BLIP_ADD_MODIFIER(_blip, 0xC586CF7A);
            else MAP.BLIP_REMOVE_MODIFIER(_blip, 0xC586CF7A);
        }

        // Hidden while their packets have stopped. Not called on a hold.
        public void SetShown(bool on)
        {
            if (!Exists || MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene) return;
            ENTITY.SET_ENTITY_VISIBLE(_ped, on);
            if (_horse != 0) ENTITY.SET_ENTITY_VISIBLE(_horse, on);
        }

        // Inside the gap the party leaves beside the host, this stand-in does not shove the player or their horse.
        // Not on a hold: that tick takes no new native. Once set, it stays, so a hold does not turn the shove back on.
        void KeepApart(PlayerState s)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return;
            int me = PLAYER.PLAYER_PED_ID();
            if (me == 0) return;
            var mine = CoopScript.ToNet(Peds.Position(me));
            var stand = CoopScript.ToNet(Position);
            bool near = PossePlay.SharesGround(mine, s.Position) || PossePlay.SharesGround(mine, stand);
            if (s.Mounted) near = near || PossePlay.SharesGround(mine, s.MountPosition);
            int mount = PED.GET_MOUNT(me);
            var horseAt = default(Vec3);
            if (mount != 0)
            {
                horseAt = CoopScript.ToNet(Peds.Position(mount));
                near = near || PossePlay.SharesGround(horseAt, s.Position) || PossePlay.SharesGround(horseAt, stand);
                if (s.Mounted) near = near || PossePlay.SharesGround(horseAt, s.MountPosition);
            }
            if (_horse != 0)
            {
                var theirs = CoopScript.ToNet(Peds.Position(_horse));
                near = near || PossePlay.SharesGround(mine, theirs);
                if (mount != 0) near = near || PossePlay.SharesGround(horseAt, theirs);
            }
            if (!near) return;
            ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(_ped, me, false);
            ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(me, _ped, false);
            if (mount != 0)
            {
                ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(_ped, mount, false);
                ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(mount, _ped, false);
                if (_horse != 0)
                {
                    ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(_horse, mount, false);
                    ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(mount, _horse, false);
                }
            }
            if (_horse != 0)
            {
                ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(_horse, me, false);
                ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(me, _horse, false);
            }
        }

        // vehicle: the local vehicle (real or copy) they sit in, 0 = none.
        public void Follow(PlayerState s, long now, int vehicle)
        {
            if (!Exists || Cutscenes.Scripted.Contains(_ped) || (_horse != 0 && Cutscenes.Scripted.Contains(_horse))) return;   // the scene bound this ped, or the gameplay horse; Horse_01 alone does not delete it
            KeepApart(s);
            if (!MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet && !MissionProbe.InMissionScene)
                MissionMark(MissionProbe.StoryMission);
            if (now - _drunkMs > 500 && s.Drunk != _drunkByte)
            {
                _drunkMs = now;
                if (s.Drunk != _drunkByte) CoopScript.Log(s.Drunk >= 16 ? $"drunk: stand-in {s.Drunk}" : "drunk: stand-in sober");
                _drunkByte = s.Drunk;
                bool on = s.Drunk >= 16;
                PED._SET_PED_DRUNKNESS(_ped, on, s.Drunk / 255f);
                AUDIO.SET_PED_IS_DRUNK(_ped, on);
            }
            if (WaitingHorses.TimeUp(_horse)
                && !(Visuals.Horses && (Cutscenes.Playing || MissionProbe.InMissionScene)))
                DeleteHorse();   // ten minutes unridden, but not while their scene is playing and the horse is meant to wait
            if (PartyDown.OnGround(s.Flags))
            {
                if (_wasMounted && !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet && !MissionProbe.InMissionScene)
                    Dismount(false, now);
                // Down or dead in their game: lie where they are.
                if (Position.DistanceTo(CoopScript.ToGame(s.Position)) > 3f)
                    ENTITY.SET_ENTITY_COORDS(_ped, CoopScript.ToGame(s.Position), false, false, false, false);
                if (!PED.IS_PED_RAGDOLL(_ped) && now - _lastRagdollMs > 2500)
                {
                    _lastRagdollMs = now;
                    PED.SET_PED_TO_RAGDOLL(_ped, 8000, 8000, 0, false, false, null);
                }
                return;
            }
            _aim.ShowShots(_ped, s, now);
            MatchAmmo(s.Weapon);
            ShowTwirl();
            ShowGrip();
            ShowBrawl();
            MatchCores();
            MatchEye(now);
            if (vehicle != 0)
            {
                if (ShowKnock()) return;
                if (_wasMounted || _dismounting) Dismount(false, now);
                if (!Peds.SitIn(_ped, vehicle, s.Seat, now)
                    && !Peds.Boarding(_ped)
                    && !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet
                    && !MissionProbe.InMissionScene && !MissionProbe.ReleaseTick
                    && !PED.IS_PED_IN_ANY_VEHICLE(_ped, false))
                {
                    var at = Peds.Position(vehicle);
                    ENTITY.SET_ENTITY_COORDS(_ped, new Vector3(at.X + 2.5f, at.Y, at.Z), false, false, false, false);
                }
                return;
            }
            if (PED.IS_PED_IN_ANY_VEHICLE(_ped, false))
            {
                TASK.CLEAR_PED_TASKS_IMMEDIATELY(_ped, false, true);
                _lastTaskMs = 0;
            }
            if (ShowJack(now)) return;
            if (ShowFatal(s, now)) return;
            if (s.Mounted) { _offMs = 0; FollowMounted(s, now); return; }
            if (_offMs != 0 && now - _offMs < 2800)
            {
                if (_dismounting) Dismount(true, now);
                return;
            }
            bool leftInSaddle = !MissionProbe.EntityHold && !MissionProbe.RestartHold && !MissionProbe.HostQuiet && !MissionProbe.InMissionScene
                && PED.IS_PED_ON_MOUNT(_ped);
            if (_wasMounted || _dismounting || leftInSaddle)
            {
                Dismount(true, now);   // the get-off, on this screen
                if (_dismounting || (_offMs != 0 && now - _offMs < 2800)) return;
            }
            ShowGraze(now);
            ShowRoll(now);
            if (ShowPulled(s, now)) return;
            if (ShowStudy(s)) return;
            if (ShowPat()) return;
            if (ShowPlant()) return;
            if (ShowRise()) return;
            if (ShowYield(true)) return;
            ShowStance(true, now);
            ShowSpook(now);
            ShowCalm(now);
            ShowFeed(now);
            if ((s.Pose & PoseFlags.Skinning) != 0 && ShowSkin(s, now)) return;
            if (ShowShoulder(s, now)) return;
            if (ShowCut(s, now)) return;
            if ((s.Pose & PoseFlags.Dragging) != 0)
            {
                if (Drag(s, now)) return;
            }
            else ReleaseDrag();
            if (KeepReload(s, now)) return;
            if ((s.Pose & PoseFlags.Hogtying) != 0 && ShowHogtie(s, now)) return;
            if ((s.Pose & PoseFlags.Lassoing) != 0 && ShowLasso(s, now)) return;
            if ((s.Pose & PoseFlags.Tackling) != 0 && ShowTackle(s, now)) return;
            // One order at a time on foot: their scenario (they stand still by it), else a move that has
            // started, else their aim, else plain following. Skipping stance and aim meanwhile is safe: both reset after a pause.
            if (now < _upperUntil) return;   // smoke or guitar: that upper-body task stays, and they are not steered
            if (Visuals.Emotes && Emotes.Play(_ped, s, now, _act)) { _lastTaskMs = 0; return; }   // sitting, leaning...: not steered meanwhile
            if (ShowUse()) return;
            if (_stance.Show(_ped, s, now)) { _lastTaskMs = now; _standing = false; }   // a move plays: Steer only snaps it if it falls far behind
            else if (_aim.OnFoot(_ped, s, now, ref _lastTaskMs)) return;   // aiming: its order walks it (a move that started plays out first)
            if (ShowLead(now)) { _lastTaskMs = 0; _standing = false; return; }
            ShareWater(_ped, s, ref _pedWater);
            bool quiet = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!quiet && SwimShare.In(s.Pose))
                _lastTaskMs = Peds.SwimTo(_ped, s.Position, s.Velocity, s.Heading, _lastTaskMs, ref _standing, now);
            else
                _lastTaskMs = Peds.Steer(_ped, s.Position, s.Velocity, s.Heading, false, _lastTaskMs, ref _standing, now);
        }

        // Damage our NPCs did to the puppet since the last call (our own shots
        // don't count), for that player to take.
        public int TakeHits(int myPed, out int bone, ICollection<int> ignoreAlso = null)
        {
            bone = 0;
            return _catchHits && Exists ? Peds.TakeTrapped(_ped, 0, myPed, out bone, ignoreAlso) : 0;
        }

        bool _tackling;
        long _tackleMs;
        static uint _grappleHash;

        // Their lunge, on this screen. Not during a hold: that tick does not take a new native.
        bool ShowTackle(PlayerState s, long now)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return _tackling && now - _tackleMs < 700;
            if (_tackling && now - _tackleMs < 700) return true;
            int victim = 0;
            float best = 2.2f;
            int me = PLAYER.PLAYER_PED_ID();
            var at = Peds.Position(_ped);
            foreach (int h in EntityScan.Peds(new[] { at }, best))
            {
                if (h == _ped || h == me || !Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d >= best) continue;
                best = d;
                victim = h;
            }
            if (victim == 0) return false;
            if (_grappleHash == 0) _grappleHash = MISC.GET_HASH_KEY("AR_GRAPPLE_FRONT_FROM_FRONT");
            PED.SET_PED_CAN_RAGDOLL(victim, true);
            TASK.TASK_PUT_PED_DIRECTLY_INTO_GRAPPLE(_ped, victim, _grappleHash, 0.2f, 0f, false, 0);
            _tackling = true;
            _tackleMs = now;
            return true;
        }

        bool _lassoing, _lassoSaid;
        int _lassoVictim;
        long _lassoMs;

        // Their lasso, on this screen, onto the person it already holds. Not during a hold.
        bool ShowLasso(PlayerState s, long now)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return _lassoing && now - _lassoMs < 1200 && NearPacket(s);
            if (Peds.CurrentWeapon(_ped) != s.Weapon && !Peds.DrawLasso(_ped, s.Weapon)) return false;
            if (_lassoing && now - _lassoMs < 1200) return NearPacket(s);
            int victim = LassoVictim(s, _lassoVictim);
            if (victim == 0) return false;
            // The rope is already on them. Returning false here let the walk
            // clear the task, so the other screen never kept the catch.
            if (PED.IS_PED_LASSOED(victim) || PED.IS_PED_HOGTIED(victim)) return true;
            Peds.DrawLasso(_ped, s.Weapon);
            TASK.TASK_LASSO_PED(_ped, victim);
            _lassoing = true;
            _lassoVictim = victim;
            _lassoMs = now;
            if (!_lassoSaid) { _lassoSaid = true; CoopScript.Log("lasso: the catch is on the stand-in"); }
            return NearPacket(s);
        }

        // The person under the aim, or the one this stand-in already threw at. Not this
        // screen's own rope: that animation is the player's.
        int LassoVictim(PlayerState s, int already)
        {
            int me = PLAYER.PLAYER_PED_ID();
            int mount = PED.IS_PED_ON_MOUNT(_ped) ? PED.GET_MOUNT(_ped) : 0;
            if (already != 0 && Peds.Exists(already) && already != _ped && already != me && already != mount
                && !ENTITY.IS_ENTITY_DEAD(already) && PED._GET_LASSOER_OF_PED(already) != me)
                return already;
            var at = CoopScript.ToGame(s.AimAt);
            int victim = 0;
            float best = 12f;
            foreach (int h in EntityScan.Peds(new[] { at, Peds.Position(_ped) }, best))
            {
                if (h == _ped || h == me || h == mount || !Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h)) continue;
                if (h == _horse) continue;
                if (PED._GET_LASSOER_OF_PED(h) == me) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d >= best) continue;
                best = d;
                victim = h;
            }
            return victim;
        }

        bool NearPacket(PlayerState s)
        {
            var target = CoopScript.ToGame(s.Mounted ? s.MountPosition : s.Position);
            int who = s.Mounted && Peds.Exists(_horse) ? _horse : _ped;
            return Peds.Position(who).DistanceTo(target) < 3f;
        }

        bool _hogtying, _hogtieTimed;
        int _hogtieVictim;
        long _hogtieMs;

        // Their knot, on this screen. Not during a hold: that tick does not take a new native.
        bool ShowHogtie(PlayerState s, long now)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return _hogtying && now - _hogtieMs < 1500;
            if (_hogtying && _hogtieVictim != 0 && Peds.Exists(_hogtieVictim)
                && (PED.IS_PED_BEING_HOGTIED(_hogtieVictim) || PED.IS_PED_HOGTIED(_hogtieVictim)))
            {
                if (!_hogtieTimed && !MissionProbe.StoryMission && PED.IS_PED_HOGTIED(_hogtieVictim))
                {
                    _hogtieTimed = true;
                    uint rope = s.Weapon;
                    try
                    {
                        uint tied = WEAPON._GET_PED_HOGTIE_WEAPON(_hogtieVictim);
                        if (LassoThrow.IsLasso(tied)) rope = tied;
                    }
                    catch (System.Exception) { }
                    try { TASK._SET_HOGTIE_ESCAPE_TIMER(_hogtieVictim, LassoThrow.BreakSeconds(rope)); }
                    catch (System.Exception) { }
                }
                return true;
            }
            if (Peds.CurrentWeapon(_ped) != s.Weapon && !Peds.DrawLasso(_ped, s.Weapon)) return false;
            int victim = 0;
            float best = s.Mounted ? 8f : 3.5f;
            int me = PLAYER.PLAYER_PED_ID();
            var at = CoopScript.ToGame(s.AimAt);
            foreach (int h in EntityScan.Peds(new[] { at }, best))
            {
                if (h == _ped || h == me || !Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d >= best) continue;
                best = d;
                victim = h;
            }
            if (victim == 0) return false;
            TASK.TASK_HOGTIE_TARGET_PED(_ped, victim);
            _hogtying = true;
            if (victim != _hogtieVictim) _hogtieTimed = false;
            _hogtieVictim = victim;
            _hogtieMs = now;
            return true;
        }

        bool _skinning;
        long _skinMs;
        bool _dragging;
        int _dragVictim;
        long _dragMs;
        bool _dragSaid;

        // Skinning an animal, or searching a dead person. The same loot task, on the body
        // they are actually over. People were skipped before, so a corpse search never played.
        bool ShowSkin(PlayerState s, long now)
        {
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick)
                return _skinning && now - _skinMs < 4000;
            if (_skinning && now - _skinMs < 4000) return true;
            int body = 0;
            float best = 4.5f;
            int me = PLAYER.PLAYER_PED_ID();
            var at = CoopScript.ToGame(s.Position);
            var mark = CoopScript.ToGame(s.AimAt);
            bool marked = mark.DistanceTo(at) > 0.4f && mark.DistanceTo(at) < 8f;
            foreach (int h in EntityScan.Peds(new[] { at }, best))
            {
                if (h == _ped || h == me || !Peds.Exists(h) || !ENTITY.IS_ENTITY_DEAD(h)) continue;
                float d = Peds.Position(h).DistanceTo(marked ? mark : at);
                if (d >= best) continue;
                best = d;
                body = h;
            }
            if (body == 0) return false;
            int hide = HideHeard.Clean(Who);
            int rare = RareHeard.Rank(Who);
            if (!MissionProbe.StoryMission)
            {
                try
                {
                    if (!PED.IS_PED_HUMAN(body))
                    {
                        if (hide >= 0) PED._SET_PED_DAMAGE_CLEANLINESS(body, hide);
                        if (rare >= 0) FLOCK._SET_ANIMAL_RARITY(body, rare);
                    }
                }
                catch (System.Exception) { }
            }
            try { ENTITY._SET_ENTITY_FULLY_LOOTED(body, false); } catch { }
            try { PED.SET_LOOTING_FLAG(body, 7, true); } catch { }
            var spot = Peds.Position(body);
            if (Peds.Position(_ped).DistanceTo(spot) > 1.8f)
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(_ped, new RDR2.Math.Vector3(spot.X + 0.7f, spot.Y, spot.Z), s.Heading, false, false, false);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(_ped, false);
            TASK.TASK_LOOT_ENTITY(_ped, body);
            _skinning = true;
            _skinMs = now;
            return true;
        }

        bool _shoulderOn;
        long _shoulderMs;

        // A hogtied person on their shoulder, picked up once. A story mission does not take that person.
        bool ShowShoulder(PlayerState s, long now)
        {
            if (!ShoulderHeard.On(Who) || MissionProbe.StoryMission || DragQuiet())
            {
                _shoulderOn = false;
                return false;
            }
            int victim = ShoulderVictim(s);
            if (victim == 0) return false;
            try
            {
                if (PED._GET_FIRST_ENTITY_PED_IS_CARRYING(_ped) == victim) return true;
            }
            catch (System.Exception) { }
            if (_shoulderOn && now - _shoulderMs < 1500) return true;
            try { TASK.TASK_PICKUP_CARRIABLE_ENTITY(_ped, victim); }
            catch (System.Exception) { return false; }
            _shoulderOn = true;
            _shoulderMs = now;
            return true;
        }

        int ShoulderVictim(PlayerState s)
        {
            int me = PLAYER.PLAYER_PED_ID();
            var at = CoopScript.ToGame(s.Position);
            int victim = 0;
            float best = 3.5f;
            foreach (int h in EntityScan.Peds(new[] { at, Peds.Position(_ped) }, best))
            {
                if (h == _ped || h == me || h == _horse || !Peds.Exists(h) || ENTITY.IS_ENTITY_DEAD(h) || !PED.IS_PED_HUMAN(h)) continue;
                if (!PED.IS_PED_HOGTIED(h) && !PED.IS_PED_BEING_HOGTIED(h)) continue;
                float d = Peds.Position(h).DistanceTo(at);
                if (d >= best) continue;
                best = d;
                victim = h;
            }
            return victim;
        }

        static bool DragQuiet() => MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;

        // The drag, once they are tied. The rope is started while the stand-in is already
        // on the packet, and it is not started again every frame. A far stand-in keeps
        // walking. Nobody is pinned on, and a quiet hold does not start it.
        // True only while that rope should keep the current order.
        bool Drag(PlayerState s, long now)
        {
            if (DragQuiet()) return false;
            if (!NearPacket(s)) return false;
            int victim = LassoVictim(s, _dragVictim);
            if (victim == 0) return false;
            bool tied = PED.IS_PED_HOGTIED(victim) || PED.IS_PED_LASSOED(victim) || PED.IS_PED_BEING_HOGTIED(victim);
            var draggedAt = CoopScript.ToGame(s.AimAt);
            if (tied && Peds.Position(victim).DistanceTo(draggedAt) > RopeFollow.Gap
                && draggedAt.DistanceTo(Peds.Position(_ped)) < 18f)
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(victim, draggedAt, s.Heading, false, false, false);
            if (!tied)
            {
                Peds.DrawLasso(_ped, s.Weapon);
                PED.SET_PED_LASSO_HOGTIE_FLAG(victim, 0, true);
                PED.SET_PED_CAN_RAGDOLL(victim, true);
                PED._SET_PED_CAN_BE_LASSOED(victim, true);
                TASK.TASK_LASSO_PED(_ped, victim);
                _dragVictim = victim;
                _dragging = true;
                _dragMs = now;
                return true;
            }
            try
            {
                if (ShoulderCarry.StowedOnHorse(ENTITY.GET_CARRIABLE_ENTITY_STATE(victim))) return true;
            }
            catch (System.Exception) { }
            _dragVictim = victim;
            if (PED.IS_PED_BEING_DRAGGED(victim) && PED._GET_LASSOER_OF_PED(victim) == _ped)
            {
                _dragging = true;
                return true;
            }
            if (_dragging && now - _dragMs < 1600) return true;
            PED.SET_PED_LASSO_HOGTIE_FLAG(victim, 0, true);
            TASK.TASK_LASSO_PED(_ped, victim);
            _dragging = true;
            _dragMs = now;
            if (!_dragSaid) { _dragSaid = true; CoopScript.Log("drag: the tied person is with the stand-in"); }
            return true;
        }

        void ReleaseDrag()
        {
            if (!_dragging && _dragVictim == 0) return;
            if (DragQuiet()) return;
            int v = _dragVictim;
            _dragging = false;
            _dragVictim = 0;
            _dragSaid = false;
            if (v == 0 || !Peds.Exists(v) || !ENTITY.IS_ENTITY_ATTACHED(v)) return;
            ENTITY.DETACH_ENTITY(v, true, true);
            ENTITY.SET_ENTITY_COLLISION(v, true, true);
        }

        bool _reloading, _reloadRetried;
        long _reloadMs;
        int _reloadHold;

        bool ReloadQuiet() =>
            MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
            || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;

        // True while their reload should own the ped, so a steer or an aim does not cut it off.
        bool KeepReload(PlayerState s, long now)
        {
            if ((s.Pose & PoseFlags.Reloading) != 0 || _reloading) return ShowReload(s, now);
            return false;
        }

        // Their reload, on this screen. The clip shows the rounds they had, then one reload
        // task plays. A walk keeps the body's pace. A new path task would cut the hands off.
        bool ShowReload(PlayerState s, long now)
        {
            if (ReloadQuiet()) return _reloading && now - _reloadMs < _reloadHold;
            uint gun = s.Weapon != 0 ? s.Weapon : Peds.CurrentWeapon(_ped);
            if (_reloading)
            {
                bool told = (s.Pose & PoseFlags.Reloading) != 0;
                bool inWindow = now - _reloadMs < _reloadHold;
                bool stillTheirs = told && now - _reloadMs < _reloadHold + 800;
                if (inWindow || stillTheirs)
                {
                    if (!_reloadRetried && now - _reloadMs > 280 && !PED.IS_PED_RELOADING(_ped))
                    {
                        _reloadRetried = true;
                        Peds.StartReload(_ped, gun, s.Clip);
                        if (s.Offhand != 0 && s.Offhand != gun) Peds.EmptyClip(_ped, s.Offhand);
                    }
                    ShowShell(gun, now);
                    MatchClip(s, gun, now);
                    GlideReload(s);
                    return true;
                }
                FinishReload();
            }
            if ((s.Pose & PoseFlags.Reloading) == 0) return false;
            if (gun == 0 || LassoThrow.IsLasso(gun)) return false;
            try
            {
                if (!WEAPON.IS_WEAPON_A_GUN(gun) || WEAPON.IS_WEAPON_BOW(gun)) return false;
                Peds.StartReload(_ped, gun, s.Clip);
                if (s.Offhand != 0 && s.Offhand != gun) Peds.EmptyClip(_ped, s.Offhand);
            }
            catch (System.Exception) { return false; }
            _reloading = true;
            _reloadRetried = false;
            _shellShown = -1;
            _clipShown = s.Clip;
            _clipMs = now;
            _reloadMs = now;
            _reloadHold = DualWield.ReloadMs(Peds.ReloadKind(gun), s.Offhand != 0);
            GlideReload(s);
            return true;
        }

        bool _pedWater, _horseWater;
        uint _ammoSet, _ammoGun;
        int _coreH = -1, _coreS = -1, _coreD = -1;
        bool _eyed;

        // Their eagle eye paints this stand-in. It does not scan the crowd.
        void MatchEye(long now)
        {
            bool on = EyeShare.Live(Who, now);
            if (on == _eyed) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            _eyed = on;
            try
            {
                if (on)
                {
                    PLAYER._REGISTER_EAGLE_EYE_FOR_ENTITY(PLAYER.PLAYER_ID(), _ped, false);
                    PLAYER.EAGLE_EYE_SET_CUSTOM_ENTITY_TINT(_ped, 255, 200, 40);
                }
                else
                {
                    PLAYER._UNREGISTER_EAGLE_EYE_FOR_ENTITY(PLAYER.PLAYER_ID(), _ped);
                    PLAYER.EAGLE_EYE_SET_CUSTOM_ENTITY_TINT(_ped, 255, 255, 255);
                }
            }
            catch (System.Exception) { }
        }

        // Health, stamina, and dead eye on the stand-in, from the cores they already send.
        void MatchCores()
        {
            if (!CoreHeard.For(Who)) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            if (_coreH == CoreHeard.Health && _coreS == CoreHeard.Stamina && _coreD == CoreHeard.DeadEye) return;
            _coreH = CoreHeard.Health;
            _coreS = CoreHeard.Stamina;
            _coreD = CoreHeard.DeadEye;
            try
            {
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(_ped, 0, _coreH);
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(_ped, 1, _coreS);
                ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(_ped, 2, _coreD);
            }
            catch (System.Exception) { }
        }

        // The same ammo type, on the gun the stand-in is already holding.
        void MatchAmmo(uint weapon)
        {
            if (!AmmoHeard.For(Who) || weapon == 0 || LassoThrow.IsLasso(weapon)) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return;
            if (_ammoSet == AmmoHeard.Hash && _ammoGun == weapon) return;
            _ammoSet = AmmoHeard.Hash;
            _ammoGun = weapon;
            try
            {
                if (!WEAPON._IS_AMMO_TYPE_VALID_FOR_WEAPON(weapon, AmmoHeard.Hash)) return;
                WEAPON._SET_AMMO_TYPE_FOR_PED_WEAPON(_ped, weapon, AmmoHeard.Hash);
            }
            catch (System.Exception) { }
        }
        long _leadMs;

        // Lead the copy horse that is already beside them. The steer waits it out.
        bool ShowLead(long now)
        {
            if (!HorseLead.Live(Who, now) || !Peds.Exists(_horse) || !Peds.Exists(_ped)) return false;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return false;
            if (now - _leadMs >= 2000)
            {
                _leadMs = now;
                try { TASK.TASK_LEAD_HORSE(_ped, _horse); }
                catch (System.Exception) { }
            }
            return true;
        }

        // While they swim or dive, this copy may enter the water and is not on a short drown timer.
        // On land again it prefers to stay out. Not asked during a story hold.
        void ShareWater(int ped, PlayerState s, ref bool was)
        {
            if (ped == 0 || !Peds.Exists(ped)) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            bool swim = SwimShare.In(s.Pose);
            if (swim == was) return;
            was = swim;
            try
            {
                TASK.SET_PED_PATH_MAY_ENTER_WATER(ped, swim);
                TASK._SET_PED_PATH_MAY_ENTER_DEEP_WATER(ped, swim);
                TASK.SET_PED_PATH_PREFER_TO_AVOID_WATER(ped, !swim, 0f);
                if (swim)
                {
                    PED.SET_PED_MAX_TIME_IN_WATER(ped, 90f);
                    PED.SET_PED_MAX_TIME_UNDERWATER(ped, 45f);
                }
            }
            catch (System.Exception) { }
        }

        // Their horse rears on the one already beside the stand-in. The steer waits out the rear.
        long _buckMs;
        bool _knocked;

        bool _wildSet;
        bool _wildKnown;
        int _bond = -1;
        int _paceC = -1, _paceA = -1, _paceS = -1, _paceX = -1;
        int _ringH = -1, _ringS = -1;
        int _mud = -1;

        void ShowMud()
        {
            int level = MudHeard.Level(Who);
            if (level < 0 || level == _mud || !Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet()) return;
            _mud = level;
            try { PED._SET_PED_DIRT_CLEANED(_horse, level / 255f, -1, true, true); }
            catch (System.Exception) { }
        }

        void ShowRings()
        {
            if (!RingsHeard.For(Who, out int health, out int stamina)) return;
            if (health == _ringH && stamina == _ringS) return;
            if (!Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet()) return;
            _ringH = health;
            _ringS = stamina;
            try
            {
                ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorseRings.Health, health);
                ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorseRings.Stamina, stamina);
            }
            catch (System.Exception) { }
        }

        void ShowPace()
        {
            if (!PaceHeard.For(Who, out int courage, out int agility, out int speed, out int accel)) return;
            if (courage == _paceC && agility == _paceA && speed == _paceS && accel == _paceX) return;
            if (!Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet()) return;
            _paceC = courage;
            _paceA = agility;
            _paceS = speed;
            _paceX = accel;
            try
            {
                ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorsePace.Courage, courage);
                ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorsePace.Agility, agility);
                ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorsePace.Speed, speed);
                ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorsePace.Accel, accel);
            }
            catch (System.Exception) { }
        }

        void ShowBond()
        {
            int rank = BondHeard.Rank(Who);
            if (rank < 0 || rank == _bond || !Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet()) return;
            _bond = rank;
            try { ATTRIBUTE.SET_ATTRIBUTE_BASE_RANK(_horse, HorseBond.Index, rank); }
            catch (System.Exception) { }
        }

        // The horse already beside the stand-in. Wild until the owner's horse is not.
        void ShowWild()
        {
            if (!Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet()) return;
            bool on = WildHeard.On(Who);
            if (_wildKnown && on == _wildSet) return;
            _wildKnown = true;
            _wildSet = on;
            try { FLOCK._SET_ANIMAL_IS_WILD(_horse, on); }
            catch (System.Exception) { }
        }

        // A wild horse they are breaking. The rear is the same action a spook already uses.
        bool ShowBuck(long now)
        {
            if (!BuckHeard.On(Who) || !Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet())
                return false;
            if (now - _buckMs >= 3000)
            {
                _buckMs = now;
                try { TASK.TASK_HORSE_ACTION(_horse, HorseSpook.Rear, 0, 0); }
                catch (System.Exception) { }
            }
            return true;
        }

        // Thrown from the wagon. A horse stays on the jack path.
        bool ShowKnock()
        {
            if (!KnockHeard.On(Who) || MissionProbe.InMissionScene || DragQuiet())
            {
                _knocked = false;
                return false;
            }
            if (_knocked) return true;
            _knocked = true;
            try
            {
                if (PED.IS_PED_IN_ANY_VEHICLE(_ped, false))
                    PED.KNOCK_PED_OFF_VEHICLE(_ped);
            }
            catch (System.Exception) { }
            return true;
        }

        bool ShowSpook(long now)
        {
            if (!HorseSpook.Live(Who, now) || !Peds.Exists(_horse)) return false;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return false;
            if (now - _spookMs >= 3000)
            {
                _spookMs = now;
                try { TASK.TASK_HORSE_ACTION(_horse, HorseSpook.Rear, 0, 0); }
                catch (System.Exception) { }
            }
            return true;
        }

        long _hopPlayed;

        // The jump they already started, on the horse beside the stand-in. Not a throw.
        bool ShowHop(long now)
        {
            if (!HorseHop.Live(Who, now) || !Peds.Exists(_horse)) return false;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return false;
            if (_hopPlayed != HorseHop.Until)
            {
                _hopPlayed = HorseHop.Until;
                try { TASK.TASK_JUMP(_horse, false); }
                catch (System.Exception) { }
            }
            return true;
        }

        long _calmMs;

        // A quick stop on the copy's horse. Not a rear, and not a throw.
        bool ShowCalm(long now)
        {
            if (!HorseCalm.Live(Who, now) || HorseSpook.Live(Who, now) || !Peds.Exists(_horse)) return false;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick || MissionProbe.WeaponQuiet) return false;
            if (now - _calmMs >= 3000)
            {
                _calmMs = now;
                try { TASK.TASK_HORSE_ACTION(_horse, HorseCalm.Stop, 0, 0); }
                catch (System.Exception) { }
            }
            return true;
        }

        long _feedMs;

        // Fills the copy horse that is already there. Does not start a steer.
        void ShowFeed(long now)
        {
            if (!HorseFeed.Live(Who, now) || !Peds.Exists(_horse)) return;
            if (MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick) return;
            if (now - _feedMs < 3000) return;
            _feedMs = now;
            try
            {
                int max = PED.GET_PED_MAX_HEALTH(_horse);
                if (max > 0) ENTITY.SET_ENTITY_HEALTH(_horse, max, 0);
            }
            catch (System.Exception) { }
        }

        byte _clipShown = 255;
        long _clipMs;

        // Shells going in, on the same reload. The task is not started again for the count.
        int _shellShown = -1;

        void ShowShell(uint gun, long now)
        {
            int shell = DualWield.ShellIn(Peds.ReloadKind(gun), now - _reloadMs);
            if (shell < 0 || shell == _shellShown) return;
            _shellShown = shell;
            try { Peds.ShowClip(_ped, gun, shell); }
            catch (System.Exception) { }
        }

        void MatchClip(PlayerState s, uint gun, long now)
        {
            if (s.Clip == 255 || s.Clip == _clipShown || now - _reloadMs < 500 || now - _clipMs < 800) return;
            _clipShown = s.Clip;
            _clipMs = now;
            try { Peds.ShowClip(_ped, gun, s.Clip); }
            catch (System.Exception) { }
        }

        // The horse keeps their pace while the reload owns the hands. A new steer task would cut it off.
        void GlideMount(PlayerState s)
        {
            if (!Peds.Exists(_horse) || s.Velocity.Length < 0.5f) return;
            var at = CoopScript.ToGame(s.MountPosition);
            if (Peds.Position(_horse).DistanceTo(at) > 8f) return;
            try
            {
                ENTITY.SET_ENTITY_VELOCITY(_horse, CoopScript.ToGame(s.Velocity));
                ENTITY.SET_ENTITY_HEADING(_horse, s.MountHeading);
            }
            catch (System.Exception) { }
        }

        // The reload stays on the hands. The body keeps their pace, without a new walk task.
        void GlideReload(PlayerState s)
        {
            if (s.Mounted || PED.IS_PED_ON_MOUNT(_ped) || s.Velocity.Length < 0.5f) return;
            var at = CoopScript.ToGame(s.Position);
            float gap = Peds.Position(_ped).DistanceTo(at);
            if (gap > 4f)
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(_ped, at, s.Heading, false, false, false);
            else
            {
                var v = CoopScript.ToGame(s.Velocity);
                ENTITY.SET_ENTITY_VELOCITY(_ped, v);
                ENTITY.SET_ENTITY_HEADING(_ped, s.Heading);
            }
        }

        void FinishReload()
        {
            _reloading = false;
            uint gun = Peds.CurrentWeapon(_ped);
            if (gun == 0) return;
            try { WEAPON.SET_PED_INFINITE_AMMO(_ped, true, gun); }
            catch (System.Exception) { }
            if (_offhandShown != 0 && _offhandShown != gun)
                try { WEAPON.SET_PED_INFINITE_AMMO(_ped, true, _offhandShown); }
                catch (System.Exception) { }
        }

        int _yield;
        long _pullMs;
        uint _grazed;
        bool _grazeSet;
        bool _rolled, _studied, _twirlSet;
        uint _twirl;

        void ShowTwirl()
        {
            if (!TwirlHeard.For(Who, out uint hash) || MissionProbe.StoryMission || DragQuiet()) return;
            if (_twirlSet && hash == _twirl) return;
            _twirlSet = true;
            _twirl = hash;
            try { WEAPON._SET_ACTIVE_GUN_SPINNING_EQUIP_KIT_EMOTE_TWIRL(_ped, hash); }
            catch (System.Exception) { }
        }

        uint _gripped;
        uint _brawl;

        void ShowBrawl()
        {
            uint style = StyleHeard.Style(Who);
            if (style == 0 || style == _brawl || MissionProbe.InMissionScene || DragQuiet()) return;
            _brawl = style;
            try { PED._SET_PED_BRAWLING_STYLE(_ped, style); }
            catch (System.Exception) { }
        }
        long _fatalMs;
        bool _jackOff;

        bool ShowJack(long now)
        {
            if (!JackHeard.On(Who) || MissionProbe.InMissionScene || MissionProbe.EntityHold
                || MissionProbe.HostQuiet || MissionProbe.ReleaseTick || Cutscenes.Playing)
            {
                _jackOff = false;
                return false;
            }
            if (_jackOff) return true;
            _jackOff = true;
            try
            {
                if (_horse != 0 && PED.IS_PED_ON_MOUNT(_ped))
                    PED._REMOVE_PED_FROM_MOUNT(_ped, true, false);
                PED.SET_PED_TO_RAGDOLL(_ped, 8000, 8000, 0, false, false, null);
            }
            catch (System.Exception) { }
            return true;
        }

        bool ShowFatal(PlayerState s, long now)
        {
            if (!FatalHeard.On(Who) || MissionProbe.InMissionScene || Cutscenes.Playing || PartyDown.OnGround(s.Flags))
                return false;
            var them = CoopScript.ToGame(s.Position);
            if (Position.DistanceTo(them) > 3f)
                ENTITY.SET_ENTITY_COORDS(_ped, them, false, false, false, false);
            if (!PED.IS_PED_RAGDOLL(_ped) && now - _fatalMs > 2500)
            {
                _fatalMs = now;
                try { PED.SET_PED_TO_RAGDOLL(_ped, 8000, 8000, 0, false, false, null); }
                catch (System.Exception) { }
            }
            return true;
        }

        void ShowGrip()
        {
            uint style = GripHeard.Style(Who);
            if (style == 0 || style == _gripped || MissionProbe.StoryMission || DragQuiet()) return;
            _gripped = style;
            try { PED._SET_PED_GRAPPLE_STYLE(_ped, style); }
            catch (System.Exception) { }
        }

        bool _patting;
        bool _planting;
        bool _using;

        // Using an item. A drink or a bite already played above. This only stops the walk.
        bool ShowUse()
        {
            if (!UseHeard.On(Who) || MissionProbe.InMissionScene || DragQuiet() || MissionProbe.WeaponQuiet)
            {
                _using = false;
                return false;
            }
            if (_using) return true;
            _using = true;
            try { TASK.CLEAR_PED_TASKS(_ped, false, false); } catch (System.Exception) { }
            return true;
        }
        bool _rising;

        // Getting up after a fall. The walk waits. The get-up is the one the ragdoll already started.
        bool ShowRise()
        {
            if (!RiseHeard.On(Who) || MissionProbe.InMissionScene || DragQuiet())
            {
                _rising = false;
                return false;
            }
            if (_rising) return true;
            _rising = true;
            try
            {
                if (!TASK.IS_PED_GETTING_UP(_ped) && !PED.IS_PED_RAGDOLL(_ped))
                    TASK.CLEAR_PED_TASKS(_ped, false, false);
            }
            catch (System.Exception) { }
            return true;
        }

        bool ShowPlant()
        {
            if (!PlantHeard.On(Who) || MissionProbe.InMissionScene || DragQuiet() || MissionProbe.WeaponQuiet)
            {
                _planting = false;
                return false;
            }
            if (_planting) return true;
            _planting = true;
            try { TASK.CLEAR_PED_TASKS(_ped, false, false); } catch (System.Exception) { }
            return true;
        }

        bool ShowPat()
        {
            if (!PatHeard.On(Who) || MissionProbe.StoryMission || DragQuiet())
            {
                _patting = false;
                return false;
            }
            if (_patting) return true;
            _patting = true;
            try { TASK.CLEAR_PED_TASKS(_ped, false, false); } catch (System.Exception) { }
            return true;
        }
        long _rollMs;
        uint _inspect;

        void ShowRoll(long now)
        {
            if (_horse == 0 || !Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet() || !RollHeard.On(Who))
            {
                _rolled = false;
                return;
            }
            if (_rolled && now - _rollMs < 2500) return;
            _rolled = true;
            _rollMs = now;
            try { PED.SET_PED_TO_RAGDOLL(_horse, 4000, 4000, 0, false, false, null); }
            catch (System.Exception) { }
        }

        bool ShowStudy(PlayerState s)
        {
            if (!StudyHeard.On(Who) || MissionProbe.StoryMission || DragQuiet() || (s.Pose & PoseFlags.Skinning) != 0)
            {
                if (!_studied) return false;
                _studied = false;
                try { TASK.CLEAR_PED_TASKS(_ped, false, false); } catch (System.Exception) { }
                return false;
            }
            if (_studied) return true;
            if (_inspect == 0) _inspect = MISC.GET_HASH_KEY("WORLD_HUMAN_CROUCH_INSPECT");
            try
            {
                float heading = ENTITY.GET_ENTITY_HEADING(_ped);
                TASK.TASK_START_SCENARIO_IN_PLACE_HASH(_ped, _inspect, 0, true, 0, heading, false);
            }
            catch (System.Exception) { return false; }
            _studied = true;
            return true;
        }

        void ShowGraze(long now)
        {
            if (_horse == 0 || !Peds.Exists(_horse) || MissionProbe.StoryMission || DragQuiet()
                || HorseLead.Live(Who, now) || HorseSpook.Live(Who, now) || HorseFeed.Live(Who, now)
                || RollHeard.On(Who))
            {
                if (!_grazeSet) return;
                _grazeSet = false;
                _grazed = 0;
                try { TASK.CLEAR_PED_TASKS(_horse, false, false); } catch (System.Exception) { }
                return;
            }
            uint hash = GrazeHeard.Hash(Who);
            if (_grazeSet && hash == _grazed) return;
            _grazed = hash;
            _grazeSet = true;
            if (hash == 0)
            {
                try { TASK.CLEAR_PED_TASKS(_horse, false, false); } catch (System.Exception) { }
                return;
            }
            try
            {
                float heading = ENTITY.GET_ENTITY_HEADING(_horse);
                TASK.TASK_START_SCENARIO_IN_PLACE_HASH(_horse, hash, 0, true, 0, heading, false);
            }
            catch (System.Exception) { }
        }

        bool ShowPulled(PlayerState s, long now)
        {
            if (!YieldHeard.DragOn(Who) || MissionProbe.StoryMission || DragQuiet()) return false;
            var at = CoopScript.ToGame(s.Position);
            if (Position.DistanceTo(at) > 3f)
                ENTITY.SET_ENTITY_COORDS(_ped, at, false, false, false, false);
            if (!PED.IS_PED_RAGDOLL(_ped) && now - _pullMs > 2500)
            {
                _pullMs = now;
                try { PED.SET_PED_TO_RAGDOLL(_ped, 8000, 8000, 0, false, false, null); }
                catch (System.Exception) { }
            }
            return true;
        }

        bool ShowYield(bool onFoot)
        {
            if (!onFoot || MissionProbe.StoryMission || DragQuiet())
            {
                if (_yield == 0) return false;
                _yield = 0;
                return false;
            }
            int want = YieldHeard.CowerOn(Who) ? 2 : YieldHeard.HandsOn(Who) ? 1 : 0;
            if (want == _yield) return want != 0;
            if (want == 0)
            {
                _yield = 0;
                try { TASK.CLEAR_PED_TASKS(_ped, false, false); } catch (System.Exception) { }
                return false;
            }
            try
            {
                if (want == 2) TASK.TASK_COWER(_ped, -1, 0, null);
                else TASK.TASK_HANDS_UP(_ped, -1, 0, -1, false);
            }
            catch (System.Exception) { return false; }
            _yield = want;
            return true;
        }

        bool _stanceOn;
        bool _cutOn;
        long _cutMs;

        void ShowStance(bool onFoot, long now)
        {
            if (MissionProbe.StoryMission || DragQuiet())
            {
                if (!_stanceOn) return;
                _stanceOn = false;
                try { PED.SET_PED_USING_ACTION_MODE(_ped, false, -1, ""); } catch (System.Exception) { }
                return;
            }
            bool on = onFoot && now >= _upperUntil && StanceHeard.On(Who);
            if (on == _stanceOn) return;
            _stanceOn = on;
            try { PED.SET_PED_USING_ACTION_MODE(_ped, on, -1, on ? "DEFAULT_ACTION" : ""); }
            catch (System.Exception) { }
        }

        bool ShowCut(PlayerState s, long now)
        {
            if (!CutHeard.On(Who) || MissionProbe.StoryMission || DragQuiet())
            {
                _cutOn = false;
                return false;
            }
            int victim = ShoulderVictim(s);
            if (victim == 0) return false;
            if (_cutOn && now - _cutMs < 1500) return true;
            try { TASK._TASK_CUT_FREE_HOGTIED_TARGET_PED(_ped, victim); }
            catch (System.Exception) { return false; }
            _cutOn = true;
            _cutMs = now;
            return true;
        }

        void FollowMounted(PlayerState s, long now)
        {
            ShowYield(false);
            ShowStance(false, now);
            bool hold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet || MissionProbe.InMissionScene;
            if (s.MountModel == 0)
            {
                if (_emptyMountSince == 0) _emptyMountSince = now;
                if (now - _emptyMountSince < 400) return;   // a one-frame empty model keeps the horse we have
                if (!hold && (_wasMounted || _dismounting))
                {
                    Dismount(true, now);
                    if (_dismounting) return;
                }
                return;
            }
            _emptyMountSince = 0;
            if (_badMount == s.MountModel)
            {
                if (!hold && _wasMounted) Dismount(false, now);
                return;
            }
            if (!hold && !STREAMING.IS_MODEL_A_PED(s.MountModel))
            {
                _badMount = s.MountModel;
                CoopScript.Log($"horse {s.MountModel:X8} is not a mount; staying on foot");
                if (_wasMounted) Dismount(false, now);
                return;
            }
            bool onThis = Peds.Exists(_horse) && PED.IS_PED_ON_MOUNT(_ped) && PED.GET_MOUNT(_ped) == _horse;
            // A horse they are already riding stays. Replacing it is the jump.
            if (!onThis && (!Peds.Exists(_horse) || _horseModel != s.MountModel || !WaitingHorses.CanCarry(_horse, s.MountPosition)))
            {
                DeleteHorse();
                _horse = Peds.Spawn(s.MountModel, CoopScript.ToGame(s.MountPosition), s.MountHeading);
                if (_horse == 0)
                {
                    if (!_horseMiss)
                    {
                        _horseMiss = true;
                        CoopScript.Log($"horse {s.MountModel:X8} did not spawn; trying again next tick");
                    }
                    return;
                }
                _horseMiss = false;
                _horseModel = s.MountModel;
                ENTITY.SET_ENTITY_INVINCIBLE(_horse, true);
                ENTITY.SET_ENTITY_CAN_BE_DAMAGED(_horse, false);
                _lastTaskMs = 0;
            }

            bool mountHeld = hold || MissionProbe.ReleaseTick;
            bool wrongHorse = !mountHeld && PED.IS_PED_ON_MOUNT(_ped) && PED.GET_MOUNT(_ped) != _horse;
            if (wrongHorse)
            {
                if (_wrongMountSince == 0) _wrongMountSince = now;
                // One frame on the wrong horse used to start a get-off and stop the steer.
                if (now - _wrongMountSince >= 400)
                {
                    if (!_dismounting)
                    {
                        int leaving = PED.GET_MOUNT(_ped);
                        HorseDup.Arm(leaving != 0 ? leaving : _horse, now);
                        PED.SET_PED_CONFIG_FLAG(_ped, 307, true);
                        TASK.TASK_DISMOUNT_ANIMAL(_ped, 0, 0, 0, 0, 0);
                        _dismounting = true;
                        _dismountMs = now;
                        _offMs = now;
                        return;
                    }
                    if (now - _dismountMs < 2500) return;
                    PED._REMOVE_PED_FROM_MOUNT(_ped, true, false);
                    _dismounting = false;
                }
            }
            else _wrongMountSince = 0;
            if (!_wasMounted || !PED.IS_PED_ON_MOUNT(_ped))
            {
                // The same mount the rider plays. A hold does not start it. If it does not
                // take, they are put in the saddle so the ride is not lost.
                if (!mountHeld && !_mounting)
                {
                    HorseDup.Arm(_horse, now);
                    TASK.TASK_MOUNT_ANIMAL(_ped, _horse, 2500, -1, 1.5f, 1, 0, 0);
                    _mounting = true;
                    _mountMs = now;
                    return;
                }
                if (_mounting && !PED.IS_PED_ON_MOUNT(_ped) && now - _mountMs < 2500)
                    return;
                _mounting = false;
                if (!PED.IS_PED_ON_MOUNT(_ped))
                {
                    if (WaitingHorses.Take(_horse)) _lastTaskMs = 0;   // back on the horse that waited: steer it afresh
                    PED.SET_PED_ONTO_MOUNT(_ped, _horse, -1, true);   // -1 is the rider; 0 is the passenger behind
                }
                _coreHealth = 0;
                _coreStamina = 0;
                _wasMounted = true;
            }
            else _mounting = false;
            int me = PLAYER.PLAYER_PED_ID();
            if (!MissionProbe.ReleaseTick && !MissionProbe.HostQuiet) ApplyHorse(s);
            bool carrying = PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == _horse;
            if (carrying != _carrying)
            {
                _carrying = carrying;
                _lastTaskMs = 0;
                if (CarryGroup)
                {
                    if (carrying) PED.SET_PED_AS_GROUP_MEMBER(_ped, PLAYER.GET_PLAYER_GROUP(PLAYER.PLAYER_ID()));
                    else PED.REMOVE_PED_FROM_GROUP(_ped);
                }
                CoopScript.Log($"ride double: our player {(carrying ? "sits behind" : "left")} a partner's stand-in (steer {CarrySteer}{(CarryGroup ? ", in our group" : "")})");
            }
            ShowWild();
            ShowBond();
            ShowPace();
            ShowRings();
            ShowMud();
            if (ShowBuck(now)) { _lastTaskMs = 0; _horseStanding = false; return; }
            if (ShowSpook(now)) { _lastTaskMs = 0; _horseStanding = false; return; }
            if (ShowHop(now)) { _lastTaskMs = 0; _horseStanding = false; return; }
            if (ShowCalm(now)) { _lastTaskMs = 0; _horseStanding = false; return; }
            ShowFeed(now);
            if (carrying && (CarrySteer == "none" || CarrySteer == "rider"))
            {
                if ((s.Pose & PoseFlags.Dragging) != 0)
                {
                    if (Drag(s, now)) return;
                }
                else ReleaseDrag();
                if (KeepReload(s, now)) return;
                if (_aim.Operator(_ped, s, now))
                {
                    // Aim owns the rider while they stay on the packet. A growing gap
                    // is a steer, so the horse does not sit and then jump.
                    float behind = Peds.Exists(_horse) ? Peds.Position(_horse).DistanceTo(CoopScript.ToGame(s.MountPosition)) : 0f;
                    if (behind < 3f) { _lastTaskMs = 0; _horseStanding = false; return; }
                }
                if (CarrySteer == "none") return;
                _lastTaskMs = Peds.SteerRider(_ped, s.MountPosition, s.Velocity, s.MountHeading, _lastTaskMs, ref _horseStanding, now);
                return;
            }
            ShareWater(_horse, s, ref _horseWater);
            bool pulling = (s.Pose & PoseFlags.Dragging) != 0 && Drag(s, now);
            if ((s.Pose & PoseFlags.Dragging) == 0) ReleaseDrag();
            if (pulling) return;
            if (KeepReload(s, now)) { GlideMount(s); return; }
            bool quietRide = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!quietRide && SwimShare.In(s.Pose))
                _lastTaskMs = Peds.SwimTo(_horse, s.MountPosition, s.Velocity, s.MountHeading, _lastTaskMs, ref _horseStanding, now, true);
            else
                _lastTaskMs = Peds.Steer(_horse, s.MountPosition, s.Velocity, s.MountHeading, true, _lastTaskMs, ref _horseStanding, now);
            if ((s.Pose & PoseFlags.Hogtying) != 0) ShowHogtie(s, now);
            else if ((s.Pose & PoseFlags.Lassoing) != 0) ShowLasso(s, now);
            else if (!carrying) _aim.Mounted(_ped, s, now);
            else _aim.Operator(_ped, s, now);
        }

        // play: the get-off. A quiet hold does not start it. play false takes them off at once
        // (down, a wagon, a horse that is not a horse).
        void Dismount(bool play, long now)
        {
            bool hold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (hold)
            {
                _dismounting = false;
                _wasMounted = false;
                _mounting = false;
                return;
            }
            int horse = _horse;
            bool on = horse != 0 && PED.IS_PED_ON_MOUNT(_ped) && PED.GET_MOUNT(_ped) == horse;
            if (play && on)
            {
                if (!_dismounting)
                {
                    HorseDup.Arm(horse, now);
                    PED.SET_PED_CONFIG_FLAG(_ped, 307, true);
                    TASK.TASK_DISMOUNT_ANIMAL(_ped, 0, 0, 0, 0, 0);
                    _dismounting = true;
                    _dismountMs = now;
                    _offMs = now;
                    return;
                }
                if (now - _dismountMs < 2500) return;
                PED._REMOVE_PED_FROM_MOUNT(_ped, true, false);
            }
            else if (!play && on)
            {
                HorseDup.Arm(horse, now);
                PED._REMOVE_PED_FROM_MOUNT(_ped, true, false);
            }
            _dismounting = false;
            _wasMounted = false;
            _mounting = false;
            bool waits = Visuals.Horses && Peds.Exists(horse);
            if (waits) WaitingHorses.Leave(_ped, horse);
            if (!play) TASK.CLEAR_PED_TASKS_IMMEDIATELY(_ped, false, true);
            if (!waits) DeleteHorse();
            _lastTaskMs = 0;
        }

        // Her horse's health and stamina cores. Not during a hold: that tick does not take a new native.
        void ApplyHorse(PlayerState s)
        {
            if (_horse == 0 || MissionProbe.ReleaseTick) return;
            if (s.HorseHealth == 0 && s.HorseStamina == 0) return;
            if (s.HorseHealth == _coreHealth && s.HorseStamina == _coreStamina) return;
            try
            {
                int health = PossePlay.HorseVitals.Core(s.HorseHealth);
                int stamina = PossePlay.HorseVitals.Core(s.HorseStamina);
                if (health > 0) ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(_horse, 0, health);
                if (stamina > 0) ATTRIBUTE._SET_ATTRIBUTE_CORE_VALUE(_horse, 1, stamina);
                _coreHealth = s.HorseHealth;
                _coreStamina = s.HorseStamina;
            }
            catch (System.Exception) { }
        }

        void DeleteHorse()
        {
            int horse = _horse;
            bool hold = MissionProbe.EntityHold || MissionProbe.RestartHold || MissionProbe.HostQuiet
                || MissionProbe.InMissionScene || MissionProbe.ReleaseTick;
            if (!hold && horse != 0)
            {
                HorseDup.Arm(horse, System.Environment.TickCount);
                if (PED.IS_PED_ON_MOUNT(_ped) && PED.GET_MOUNT(_ped) == horse)
                    PED._REMOVE_PED_FROM_MOUNT(_ped, true, false);
                RideDouble.DropPassengers(horse);   // the seat behind, before the horse goes
            }
            WaitingHorses.Take(horse);
            RideDouble.LetGo(horse);   // never with our player still sitting on it
            Peds.Delete(horse);
            _horse = 0;
            _horseModel = 0;
            _coreHealth = 0;
            _coreStamina = 0;
            _wasMounted = false;
            _dismounting = false;
            _wrongMountSince = 0;
        }

        public unsafe void Delete()
        {
            Carried.Delete();
            if (_blip != 0 && MAP.DOES_BLIP_EXIST(_blip))
            {
                int blip = _blip;
                MAP.REMOVE_BLIP(&blip);
            }
            DeleteHorse();
            Peds.Delete(_ped);
            _ped = 0;
            _blip = 0;
        }
    }

    // The aim prompt says Stranger until a ped is given a name. Players get
    // their co-op name at the lock. These are the gang, by the model she spawned.
    static class GangNames
    {
        static Dictionary<uint, string> _map;

        public static string From(uint model)
        {
            if (model == 0) return null;
            if (_map == null) Build();
            string name;
            return _map.TryGetValue(model, out name) ? name : null;
        }

        static void Build()
        {
            _map = new Dictionary<uint, string>();
            Add("Lenny Summers", "CS_Lenny", "Lenny", "IG_Lenny");
            Add("Dutch van der Linde", "CS_Dutch", "Dutch", "IG_Dutch");
            Add("Hosea Matthews", "CS_HoseaMatthews", "HoseaMatthews", "IG_HoseaMatthews");
            Add("John Marston", "CS_JohnMarston", "JohnMarston", "IG_JohnMarston");
            Add("Abigail Roberts", "CS_AbigailRoberts", "AbigailRoberts", "IG_AbigailRoberts");
            Add("Jack Marston", "CS_JackMarston", "JackMarston", "IG_JackMarston");
            Add("Bill Williamson", "CS_BillWilliamson", "BillWilliamson", "IG_BillWilliamson");
            Add("Charles Smith", "CS_CharlesSmith", "CharlesSmith", "IG_CharlesSmith");
            Add("Javier Escuella", "CS_JavierEscuella", "JavierEscuella", "IG_JavierEscuella");
            Add("Micah Bell", "CS_MicahBell", "MicahBell", "IG_MicahBell");
            Add("Sadie Adler", "CS_MrsAdler", "MrsAdler", "IG_MrsAdler");
            Add("Sean MacGuire", "CS_Sean", "Sean", "IG_Sean");
            Add("Karen Jones", "CS_Karen", "Karen", "IG_Karen");
            Add("Tilly Jackson", "CS_Tilly", "Tilly", "IG_Tilly");
            Add("Mary-Beth Gaskill", "CS_MaryBeth", "MaryBeth", "IG_MaryBeth");
            Add("Molly O'Shea", "CS_MollyOshea", "MollyOshea", "IG_MollyOshea");
            Add("Uncle", "CS_Uncle", "Uncle", "IG_Uncle");
            Add("Pearson", "CS_Pearson", "Pearson", "IG_Pearson");
            Add("Reverend Swanson", "CS_RevSwanson", "RevSwanson", "IG_RevSwanson");
            Add("Leopold Strauss", "CS_LeoStrauss", "LeoStrauss", "IG_LeoStrauss");
            Add("Kieran Duffy", "CS_Kieran", "Kieran", "IG_Kieran");
            Add("Susan Grimshaw", "CS_SusanGrimshaw", "SusanGrimshaw", "IG_SusanGrimshaw");
        }

        static void Add(string name, params string[] models)
        {
            for (int i = 0; i < models.Length; i++) _map[MISC.GET_HASH_KEY(models[i])] = name;
        }
    }
}
