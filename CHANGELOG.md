# RDR2 Co-op - changelog

Servers and players must run the same protocol version; when it changes, update
the server's relay.py together with the mod.

## 0.9.1-beta.28-zzyrrup.3 - protocol 13

- Sodom? Back to the Mud?: the sheep the mission is herding go out before the town, and the other screen fills animals in ahead of bystanders. A scene such as the saloon holdup sends the people already in it (Dutch, John, Strauss, the men with the guns) so that screen can place them. The world scan stays off during the scene.

## 0.9.1-beta.28-zzyrrup.2 - protocol 13

- Sodom? Back to the Mud?: the gun store sends where you actually stand, so the other screen sees you inside with John. The catalogue fade still does not black their screen. While that mission (or any host story) is running and the host is still sending, their game keeps the town even if a script moves them past 300 m.

## 0.9.1-beta.28-zzyrrup.1 - protocol 13

BigCheese 0.9.1-beta.28, with this fork's fixes still in. Protocol stays 13. A stock 0.9.1-beta.28 client does not speak this build.

- Easy uninstall: the installer puts RDR2Coop Uninstall.exe in the game folder. Uninstalling also cleans leftovers from in-game updates, and the messages say what to do when Windows blocks a file.
- The game list, relay, and beta logs try list.rdr2coop.com, and fall back to the old address for that session when it cannot be reached.
- Mission dialogue outside cutscenes plays on the guest, with subtitles in that game's language. F10 > Settings: Mission dialogue, on by default.
- A guest in Chapter 1 or already in a story mission can join. Their own mission ends behind the fade and their saves are backed up first.
- Joins, leaves, and host changes wait for a safe moment. F10 shows what a join is waiting for.
- Guest story achievements stay off. When switched on, the first run only logs which achievements would be awarded.
- The fixes through 0.9.1-beta.23-zzyrrup.4 stay in this build. The notes below are that work.

## 0.9.1-beta.23-zzyrrup.4 - protocol 13

- A lawman or other enemy the game left invisible is given clothes and shown, on the screen that spawned them and on the copy. The yellow X on random people is no longer copied onto the map. A story target still keeps its mark.

## 0.9.1-beta.23-zzyrrup.3 - protocol 13

- A player who is not running the area, and who has the law on them, sends those riders. The host and the other players get the same riders and can shoot them. A story mission still keeps its own law.

## 0.9.1-beta.23-zzyrrup.2 - protocol 13

- Free-roam lawmen the game has marked, or who are already fighting, are sent with the world. The other screen gets those same riders and can shoot them. A story mission still keeps its own law.
- A lassoed or dragged person stays on the rope and moves with the player who has them. The hogtie is no longer the only thing the other screen shows.

## 0.9.1-beta.23-zzyrrup.1 - protocol 13

BigCheese 0.9.1-beta.23, with this fork's fixes still in. Protocol stays 13.

- Session tab: Server browser, Direct join, Host your own game here, and Stop hosting. The game list loads when the Games tab opens. Support the mod is the last Session row.
- The installer asks which game folder to use, and it retries ScriptHookRDR2 from Downloads when the site will not resolve.
- A guest copy that is dead in the host's game is told to die once. If it is still standing after 3 seconds it is removed and not spawned again while it stays dead.
- The fixes through 0.9.1-beta.99 stay in this build. The notes below are that work.

## 0.9.1-beta.28 (beta, 9 Dec 2026) - protocol 14
- Easy uninstall: installing or updating now puts "RDR2Coop Uninstall.exe"
  in the game folder. Double-click it, press Enter, done. Uninstalling also
  cleans up leftovers from in-game updates.
- Simpler installer messages: if Windows blocks a change, it says exactly
  what to do in three short steps.
- Untested on Windows.

## 0.9.1-beta.27 (beta, 9 Dec 2026) - protocol 14
- Installer: uninstalling or updating no longer fails with "needs
  administrator rights" when you already are one. It now clears read-only
  files before removing them, waits for you to close the game if it's
  running, and when Windows still refuses, says why (the game or launcher
  holding the file, Windows "Controlled folder access" or an antivirus)
  and how to remove the mod by hand.
- Uninstalling keeps your save backups (RDR2Coop\backup) instead of
  deleting them.
- This installer can also uninstall 0.9.0 and older versions.
- Untested on Windows.

## 0.9.1-beta.26 (beta, 9 Dec 2026) - protocol 14
**Untested community pull requests.** This beta brings in four pull requests
by grosterr (#110 to #113) so more players can try them. None of them has had
a two-player test in game yet: expect rough edges, and send logs.
- Mission dialogue for guests (#113): in a mission party, story, stranger,
  side and camp conversations outside cutscenes (such as riding talk) play
  in the guest's game too, with subtitles in their own game language.
  F10 > Settings: "Mission dialogue" (on by default).
- Join from Chapter 1 or a running mission (#112): a guest whose own save
  is in Chapter 1 or in a story mission can now join. Their own mission is
  ended behind the fade and their saves are backed up first.
  F10 > Settings: "Join from chapter 1 or a mission" (on by default).
- Smoother joins, leaves and host changes (#111): they wait for a safe
  moment (not during a cutscene, loading or death), F10 shows what a join is
  waiting for, and stray positions outside the map are kept in bounds.
- Guest story achievements (#110): off by default. When switched on it
  starts in a dry run that only logs which achievements would be awarded.
- Older versions can still play with this one.

## 0.9.1-beta.25 (beta, 9 Dec 2026) - protocol 14
- First step towards guests hearing mission dialogue: during story missions,
  stranger missions and encounters, the game now writes to the log which of
  the mission's conversations is playing and its line. Nothing changes in
  play yet: the logs tell us whether this works in every mission before
  guests get subtitles, then voices.
- Untested in game.

## 0.9.1-beta.24 (beta, 9 Dec 2026) - protocol 14
- The mod's online services (game list, joining without port forwarding,
  the relay, beta logs) now use the mod's own address, list.rdr2coop.com.
  Some internet providers block the old workers.dev address: their players
  saw "Online list unavailable: The operation has timed out" and got stuck
  on "Calling" when joining. If the new address can't be reached either,
  the mod switches back to the old one for that session by itself.
- Players on older versions still use the old address and meet the same
  game list, so everyone can keep playing together while updating.
- Untested in game.

## 0.9.1-beta.23 (beta, 9 Dec 2026) - protocol 14
- The co-op menu's Session tab is a proper start page: Server browser (the
  Games tab), Direct join (type the host's address, then the password),
  Host your own game here / Stop hosting (closes your game to partners until
  you host or join again; the next game start hosts as usual), then your
  partner actions.
- The game list is only looked up when you open the Games tab (or press R),
  not every time F10 opens: opening the menu sends nothing over the network.
- "Support the mod" moved from the More tab to the end of the Session tab.
  The installer's last screen mentions the Ko-fi page too. Tips stay optional
  and buy nothing.

## 0.9.1-beta.22 (beta, 9 Dec 2026) - protocol 14
- Installer: when it can't download ScriptHookRDR2 (some PCs can't reach
  dev-c.com: "The remote name could not be resolved"), it no longer stops
  with "Something went wrong". It uses the zip if you've already saved it in
  Downloads or next to the installer; otherwise it tells you where to get
  it in your browser and waits for you to press Enter to try again.

## 0.9.1-beta.21 (beta, 9 Dec 2026) - protocol 14
- Installer: always asks which game folder to install to. It used to pick the
  only copy it found without asking, so a leftover copy (or an old launcher
  entry) on C: won even when the game is on another drive. Type or drag in
  any folder with RDR2.exe (or RDR2.exe itself); a wrong folder asks again
  instead of closing the installer.

## 0.9.1-beta.20 (beta, 9 Dec 2026) - protocol 14
- Guests' games could crash in a firefight when an enemy died in the host's
  game: the guest's copy of that enemy was told to die and, in the same
  moment, given its health back, every frame, so it never fell and the game
  finally crashed. Copies now die once; one that still won't fall after 3 s
  is removed (it doesn't come back while it stays dead). Thanks grosterr for
  the report (#116). Not tested in game.
- Crash logs ("crash trace:") now name which copied person the mod was
  spawning, dressing, arming or killing when the game crashed.

## 0.9.1-beta.99 - protocol 13

- Mud on the horse uses the same dirt read the rider's clothes already use. The copy horse gets that level. A small change is left alone. A story mission leaves the horse alone.

## 0.9.1-beta.98 - protocol 13

- A horse's health and stamina rings, each 0 through 10, are the same ranks on the copy horse. The fill inside those rings is still the byte already sent. A story mission leaves the horse alone.

## 0.9.1-beta.97 - protocol 13

- Using an item on foot holds the stand-in so the walk does not cut it. A drink or a bite still plays its clip. The item task stays out. A dead partner, a rider, and a scene are left alone.

## 0.9.1-beta.96 - protocol 13

- A horse's courage, agility, speed, and acceleration are the same ranks on the copy horse. Each rank stays 0 through 10. The copy is the horse already there. A story mission leaves it alone.

## 0.9.1-beta.95 - protocol 13

- A horse's bonding rank, 0 through 4, is the same rank on the copy horse. The copy is the horse already there. A story mission leaves it alone.

## 0.9.1-beta.94 - protocol 13

- An animal being skinned keeps common, rare, or legendary on the copy. A person and a story mission are left alone.
- A wild horse stays wild on the copy horse, and a broken horse is not. The copy is the horse already there. A story mission leaves it alone.

## 0.9.1-beta.93 - protocol 13

- A combat roll is the dive the stand-in already uses when someone dives out of the way. Stealth movement is the crouch it already uses. The stealth setter stays out.

## 0.9.1-beta.92 - protocol 13

- A stumble, or the ragdoll task, is the same limp the stand-in already uses for a ragdoll. A short drop still waits. A scene is unchanged.

## 0.9.1-beta.91 - protocol 13

- A gun pointed at the sky, or a shot from a wagon seat, is an aim. The aim pose already raises the weapon. The sky-aim clear stays out, because that call takes an unknown parameter.

## 0.9.1-beta.90 - protocol 13

- Getting up after a fall holds the stand-in so the walk does not cut the get-up. A dead partner and a rider stay on their own paths. A scene leaves them to the scene.

## 0.9.1-beta.89 - protocol 13

- A bow drawn to shoot is an aim, the same as a lock, a free aim, or a gun raised from cover. The aim pose already raises the weapon.

## 0.9.1-beta.88 - protocol 13

- A fistfight uses the human brawling style the game already named. An animal style is not put on the stand-in. A scene leaves the style alone.

## 0.9.1-beta.87 - protocol 13

- Breaking a horse rears the copy horse with the same rear a spook already uses. The rider stays on. Throw-rider actions stay off. A story mission leaves the horse alone.
- A ragdoll inside a wagon knocks the stand-in off that wagon. A dead rider and a horse jack stay on their own paths.

## 0.9.1-beta.86 - protocol 13

- Setting a charge holds the stand-in in place. The plant task stays out, because it can leave a second bomb. A scene and the weapon-quiet window leave them alone.

## 0.9.1-beta.85 - protocol 13

- A holstered gun is put away on the stand-in. Aiming brings it back to the hand. The put-away uses the script pair that plays the holster.

## 0.9.1-beta.84 - protocol 13

- The hide on an animal being skinned is poor, good, or perfect on the copy, using the cleanliness the game already names. A person and a story mission are left alone.

## 0.9.1-beta.83 - protocol 13

- Swimming under the surface is the swim pose, so the stand-in enters the water instead of running over it.
- Being pulled off a horse takes the stand-in off the copy horse and drops them. A scene and a hold leave the mount alone. Throw-rider actions stay off.

## 0.9.1-beta.82 - protocol 13

- A gun raised from cover is an aim, the same as a lock or a free aim. The stand-in already raises the gun for that pose.

## 0.9.1-beta.81 - protocol 13

- Fatally hurt, before the downed flag, puts the stand-in on the ground with the same ragdoll a downed partner already uses. A scene leaves them to the scene.

## 0.9.1-beta.80 - protocol 13

- A grapple uses the style the game already named: face to face, from behind, against a wall, a drag, or from the saddle. An unnamed style stays on the owner's screen. A story mission leaves it alone.

## 0.9.1-beta.79 - protocol 13

- The gun-spin kit they already have equipped is the same kit on the stand-in. Taking it off sends 0. The spin is not played from a guess.
- Brushing or patting a horse holds the stand-in there. The brush task stays out: its type hash is not in this tree. A story mission leaves both alone.

## 0.9.1-beta.78 - protocol 13

- Studying, when that is a task and not already a scenario, plays the crouch inspect on the stand-in.
- A living horse on the ground rolls on the copy horse. A dead horse is left as it is. A story mission does not start either.

## 0.9.1-beta.77 - protocol 13

- A horse standing in a scenario plays that same scenario on the copy horse. A walk, a lead, or a spook leaves it. A story mission does not start it.

## 0.9.1-beta.76 - protocol 13

- Hands up, a cower, or being dragged shows on the stand-in. A story mission leaves that pose alone.

## 0.9.1-beta.75 - protocol 13

- A kit, a lantern, a torch, or binoculars stays in the stand-in's hand when the gun check would have put it away.

## 0.9.1-beta.74 - protocol 13

- A combat-ready walk, or a gun while the camera is first person, puts the stand-in in that same ready stance. Their camera stays where it is.
- Cutting a hogtied person free plays on the copy. A story mission does not take that person.

## 0.9.1-beta.73 - protocol 13

- A hogtie uses the rope that tied them when that rope is still a lasso. A person already on the horse is not pulled back into a ground drag.

## 0.9.1-beta.72 - protocol 13

- A hogtied person carried on the shoulder is picked up on the copy. Putting that person on the horse stays the owner's screen. A story mission does not take them.

## 0.9.1-beta.71 - protocol 13

- A hogtie holds for four seconds on an ordinary rope and eight on a reinforced one. The break times stay 4000 and 8000.
- A draft team that is short a horse lets that harness animal off the copy wagon. A story mission leaves the team as it is.

## 0.9.1-beta.70 - protocol 13

- A canoe that reports no passenger seats still seats the second person. A wagon uses the seat count it reports.
- A bandana in the MASKS category leaves the face off a crime report, the same way the mask chat does.
- A jump the horse they are riding has started plays on the copy horse. A shot from the saddle still does not rear it.

## 0.9.1-beta.69 - protocol 13

- The watch for the extra horse stays open for twelve seconds, so one the game creates a few seconds after the mount is still removed.

## 0.9.1-beta.68 - protocol 13

- Riding out of a law region and back says that region's heat again. Staying in the region stays quiet.

## 0.9.1-beta.67 - protocol 13

- A shotgun reload puts the first shell in at 2.1 seconds and the second at 4.2. The reload times stay 4200 and 5800.
- A lit fuse puts the dynamite in that partner's hand for four seconds, before the weapon packet catches up. A story hold does not.
- A swimming horse keeps a horse pace. The person on foot still uses the walk or the run.

## 0.9.1-beta.66 - protocol 13

- The saddle horse, the active horse, and the one being ridden stay themselves when a handle changes during a mount. A horse that is no longer the saddle horse is not moved back to the old spot.
- A one-frame drop of the host's story share does not bring the guest's own mission people back. They stay held for a second and a half.
- A reload that starts while the stand-in is already in cover asks them to stay there, then reloads. Reload times are unchanged.

## 0.9.1-beta.65 - protocol 13

- A lasso that shows for under 400 ms from the rear seat, while still aiming, does not replace the gun on the stand-in. A lasso that stays is the rope.

## 0.9.1-beta.64 - protocol 13

- An animal, a fish, or a horse in the wagon shows in that wagon on the other screen. A person is not put in the bed. A story mission clears it. Nothing is made during a hold.

## 0.9.1-beta.63 - protocol 13

- Ride double stays seated through a short flicker of "not mounted" while they are aiming or reloading. A real get-off still starts at once.

## 0.9.1-beta.62 - protocol 13

- A shot on foot, with your horse already within twelve metres, rears that horse on the other screen. A shot from the saddle does not. Throw-rider actions stay off.

## 0.9.1-beta.61 - protocol 13

- A rifle, repeater, shotgun, sniper, or bow the partner is not holding sits on the stand-in's shoulder or bow point. The gun in their hand stays in the hand. A story hold does not move it.

## 0.9.1-beta.60 - protocol 13

- A kill this screen sent stays a body until the owner has that person walking. Two alive packets of someone standing still do not stand the copy up. A death only this screen invented still clears after two alive readings.

## 0.9.1-beta.59 - protocol 13

- A partner who is swimming or diving, on foot or on the horse, is moved with a task that can enter the water. A hold still uses the ordinary steer.

## 0.9.1-beta.58 - protocol 13

- While a partner is fishing, the stand-in holds the fishing rod for the cast and the wait. A fish in their hands is still the catch, and the stand-in stays on the bank with them.

## 0.9.1-beta.57 - protocol 13

- A carcass or a fish the game says you are carrying while mounted is the saddle load, on both screens. On foot it stays in the hands. A drink or a bite on the stand-in keeps the hands for that clip, the same way a guitar does.

## 0.9.1-beta.56 - protocol 13

- A guitar or a smoke on the stand-in keeps the hands for that clip. The steer waits it out. A wave still walks.

## 0.9.1-beta.55 - protocol 13

- /photo marks where you stand, or the animal you are aiming at, for a minute on both screens. Nothing is spawned.

## 0.9.1-beta.54 - protocol 13

- Van Horn's trading post and the four trapper camps are one take, said once. The stand-in is not parked at the door.

## 0.9.1-beta.53 - protocol 13

- A rabbit, a bird, or another small animal shot with an ordinary gun is a poor pelt on both screens. A bow or a varmint rifle keeps the stars. A deer is not small game. A story hold does not ask.

## 0.9.1-beta.52 - protocol 13

- The guest's route to the host's waypoint follows the road when the ride is long. A short hop is still the destination. A story mission keeps the mission line.

## 0.9.1-beta.51 - protocol 13

- With a gun or a bow out, starting to aim, starting a fight, or getting on or off the horse does not play a line over the shot. A greeting still does.
- A reload on horseback keeps the hands. The horse keeps their pace without a new steer task. Bolas leave the hand as a throw, the same way a tomahawk does.

## 0.9.1-beta.50 - protocol 13

- A catalogue counter is one take, said once. The stand-in is not parked at the door.

## 0.9.1-beta.49 - protocol 13

- /hearty is $3 and fills the health core on both screens, outside a story mission.

## 0.9.1-beta.48 - protocol 13

- /bitter is $3 and fills Dead Eye on both screens, outside a story mission. A tonic still fills all three cores.

## 0.9.1-beta.47 - protocol 13

- A wheel that comes off the wagon you are in comes off the copy. It is said once per wheel. A story hold does not break it.

## 0.9.1-beta.46 - protocol 13

- A market stall and a bait shop are one take, said once. The stand-in is not parked at the door.

## 0.9.1-beta.45 - protocol 13

- Eagle eye paints the partner's stand-in for eight seconds, then clears. A story hold does not paint them. The crowd is not scanned.

## 0.9.1-beta.44 - protocol 13

- The health, stamina, and dead eye cores already on the party list are set on the stand-in. A story hold does not change them. A core past 100 is ignored.

## 0.9.1-beta.43 - protocol 13

- /ping marks a spot for both, for a minute. The words are here, enemy, down, horse, and wagon. Aiming marks that body. Otherwise it marks where you stand.
- When one of you pays the bounty or a bribe, the other screen clears the same heat, outside a story mission. A surrender clears the wanted score on both screens and leaves the bounty.

## 0.9.1-beta.42 - protocol 13

- The ammo in the gun you are holding is the ammo in the stand-in's gun, when that gun can take it. A story hold does not change it. /pamphlet small is a small-game pamphlet, with express, split, and incendiary.
- A throwing knife or a tomahawk leaves the hand as a shot, the same way a bullet does. The windup stays the aim.

## 0.9.1-beta.41 - protocol 13

- /lead walks the horse you already have, and the copy leads the horse already beside the stand-in. Nothing is spawned. A story ride keeps its own lead.

## 0.9.1-beta.40 - protocol 13

- While a partner is swimming or diving, their stand-in and their horse may enter the water, and they are not on a short drown timer. On land again they prefer to stay out. A story hold does not change that.
- A wagon's dented body is the health the other screen keeps. A body the game did not report is not treated as a wreck. The copy stays invincible until the owner actually wrecks it.

## 0.9.1-beta.39 - protocol 13

- /calm stops the horse you already have, and the copy's horse does the same quick stop. It does not throw a rider, and it does not spawn a horse. /feed is a quarter and fills that same horse on both screens, once each twenty seconds. A hotel desk is one take.

## 0.9.1-beta.38 - protocol 13

- A good or perfect pelt taken with a shotgun, dynamite, or a fire bottle is poor on both screens. A story hold does not ask how the animal died.
- /legend claims one animal name for the session. /bait marks a spot and does not spawn anything. /sedate and /sample are one take on the animal you are aiming at.
- Pulling dynamite says the fuse is lit on both screens before the throw. A reinforced lasso catch says so. That rope's break is eight seconds against four. The victim's own struggle is still the game's.
- A bleed-out notice also marks where they went down, so the other can ride to them.

## 0.9.1-beta.37 - protocol 13

- A train station and a newsboy are one take, the same as the other counters. /stats also says the minutes in the saddle.

## 0.9.1-beta.36 - protocol 13

- /camp marks a wilderness camp for both screens for three minutes. Nothing is spawned. /mercy on an animal you are aiming at is one take for the posse. A photo studio is one sitting, the same as the other counters.

## 0.9.1-beta.35 - protocol 13

- Starting to fish marks that school for both screens for a minute and a half. A story mission does not.
- /stats reads animals, revives, and metres in the saddle. A teleport is not counted as a ride. The partner hears the distance when you ask.

## 0.9.1-beta.34 - protocol 13

- While a partner is skinning, their mark reads Skin, so you can ride to the same animal. It stays off during a story hold.
- /nazar marks Madam Nazar's town for the week. Eight credited animal kills and Harriet sprays both screens. /coffee is half a dollar and fills both cores. /white holds fire for three minutes. /bank and /draw keep one posse wallet. /rank moves after jobs. /pamphlet express, split, or incendiary is learned once for both. /poster sets a player bounty both can read. A post office is one take, the same as the other counters.

## 0.9.1-beta.33 - protocol 13

- While the host's screen is faded in a story mission, the guest holds, including after a cutscene has already released. A host who is down is not a fade. The mission still advances only on the host.
- A hat that comes off, or a gun that leaves the hand in a fall, stays on the other screen at that spot until someone stands on it. The hat is the prop when the game has it. A holster is not a drop.
- Opening a chest, a trunk, or a strongbox is one take. So is a camp lockbox, a general store, a doctor, a butcher, a fence, the trapper, or Pearson. Those are not the barber, the tailor, the gunsmith, or the stable.

## 0.9.1-beta.32 - protocol 13

- Walking into a barber, tailor, gunsmith, or stable claims that register once. The partner hears it is taken. Coming back to your own register stays quiet.

## 0.9.1-beta.31 - protocol 13

- A horse that rears, goes down, or bolts plays that rear on the copy's horse. No second horse is spawned, and the actions that throw a rider stay off.
- A hat that comes off is fewer pieces of the look. The copy loses it sooner than a whole outfit change. Clothes are still not rebuilt on a loop or while the rebuild would freeze the pose.
- The copy's gun shows the same rounds left in the clip while the one reload task runs. The shotgun and dual-wield times are unchanged.
- A chair, hitch, or lean the player is already using is not taken by the stand-in. A herd that has only turned runs on the owner's heading. While the host is wanted, a change of law region is the name both screens keep for /heat.

## 0.9.1-beta.30 - protocol 13

- The person you are aiming at travels with the aim point. The copy aims at that body while it is on their screen. An older packet with no id still aims at the point.
- While the law is on your partner in free roam, their mark on your map is the enemy colour. No extra lawmen are spawned. /stay and /mount are heard on both screens and do not order the host's gang. A wagon seat you already have is not given to their stand-in.

## 0.9.1-beta.29 - protocol 13

- A body that drops out of a few world snapshots stays on the other screen. A living person still leaves after the short gap, so a walker who is gone does not linger.

## 0.9.1-beta.28 - protocol 13

- /stew is a dollar and fills both players' cores. /defense holds friendly fire off for two minutes. /posse names the pair, and /name names the horse on both screens. /honor up or /honor down counts only when you both vote the same way. /butcher at a town counter sells the goods bar and splits the cash. /eagle marks whatever you are aiming at for twenty seconds. /kings is a minute in the saddle: the one who stays mounted wins.

## 0.9.1-beta.27 - protocol 13

- The contest list has a showdown. The host picks Name Your Weapon, Make It Count, Most Wanted, Plunder, Public Enemy, Overrun, Up in Smoke, or Hostile Territory. Ninety seconds, the higher score wins, and a tie is a draw.
- /line, /pair, and /wedge mark the partner's place behind or beside you for a minute and a half. /insure is $5 on the horse you are whistling; if that horse dies in free roam the policy pays $20. /stable at a town stable writes the horse into a shared book of four, and /yard reads it. /step repeats the objective on the host's card.

## 0.9.1-beta.26 - protocol 13

- A headshot drops the person on the owner's screen, and a solid hit stumbles the copy. A kill you sent stays down for eight seconds before a later "alive" can stand it up.
- The head-gore round waits out a mission ped, a ragdoll, and the quiet after a story script. A shot no longer talks over the gun. Your own wanted score stays for three minutes when the area owner's score is clear. The supplies line stays quiet while you are aiming or shooting. Ride-double waits longer before a flicker in the saddle throws you off.
- Chat: /yes /no /help /wait /follow /enemy, /ready, /parley, /ff, /board, /daily, /event, /payout, /surrender, /pay (clears the wanted score, and /pay also clears the bounty), /heat. When witnesses are asking around, both screens hear it. A head-gore round is not fired into you. While you are wanted in free roam, the game is asked for its own riders and those lawmen and their horses are left in the world. /mask keeps your face off the report. /bribe pays a quarter of the poster, at least $5 and at most $100, and clears the score. /heat names the region when the game has one. A bounty on you is said on the other screen. Once an hour the host marks the road ahead with that hour's free-roam event, and the party sees the same spot. The party list shows health, stamina, and Dead Eye cores. Picking up a fish marks that water taken for both players. /donate fills a shared goods bar by pelt stars, /wagon loads a nearby wagon, /lock puts a hogtied person in it, and /sell splits the cash. /mash, /bottle, and /drink run a still. /set names the collector week. /stab, /wrestle, and /shoes are camp games. /ledger reads the bar, the wagon, the bottles, and the fish count. /wire sends a short telegram. /tonic costs $3 and fills the cores. /card names the day's ability. /feud turns friendly fire on for three minutes. Skinning or gathering marks that spot taken on the other screen. Three dead with nobody still fighting marks that camp clear for 20 minutes. /board names today's three chores and the event on the hour. A kill with nobody nearby is still told to the player who did it. While you are down, your partner hears the bleed-out seconds. A Dead Eye tag in free roam shows on their map. A shotgun reload is two shells long. A skinned carcass keeps its poor, good, or perfect stars on the other screen, and a gathered plant stays taken there too.

## 0.9.1-beta.25 - protocol 13

- Aiming or shooting from the seat behind a partner keeps the gun in your hand. The lasso stays on the wheel for when you pick it, and a lasso or a hogtie from the saddle still lands on the other screen without pulling the stand-in off the horse.
- The extra horse from getting on or off is hidden and removed the frame it appears.
- A shot plays as a shot. The antagonize line was riding the aim button from the saddle, and a shot with nobody under the sights was saying the same curse.
- A witnessed crime uses who is standing nearby. The sight check in that path ran through the shootout that closed the guest. A lawman who was the victim counts, and a report that left the wanted score clear sets one so the lawmen have a score to answer.
- A hit that drops someone puts the body on the ground on both screens, and a solid shot stumbles them.

## 0.9.1-beta.24 - protocol 13

- Joining the host's story is one spawn. The screen stays black while the game's own spawn walks through its points, and you are set down beside the host once, then the screen comes back. The earlier hops, one at the moment of connecting and another after the spawn had dropped you hundreds of metres away, stay off.

## 0.9.1-beta.23 - protocol 13

- The herbalist at his camp is not a mission. His script stays running so he can stand there, and the gold card was coming up in free roam with his script name on it. Free roam stays free roam until a mission actually puts a sentence on the screen, or a cutscene starts. A chapter mission is unchanged.
- A partner's clothes and their horse's tack are put back on when they change, and about once a minute on foot. They are not rebuilt every few seconds, and not while someone is in the saddle. That rebuild was the T-pose, and it was dropping the co-op ride.

## 0.9.1-beta.22 - protocol 13

- BigCheese's 0.9.1-beta.19 (8 Dec 2026) is in this build. Shopkeepers, barbers and the people you talk to stay visible for a guest. Photo mode pauses everyone. Slow motion is everyone's or no one's, and the host's choice is the one that applies. A partner's gun shows even when this story has not unlocked it. A copy climbs into a wagon that is standing still. Running into a partner does not knock their stand-in down. An update into Program Files asks Windows for administrator rights. Appear as is his list: partners see the character you picked, and you see it too outside story missions. The game is not told that you are Arthur or John.
- Erekle's 0.9.0-beta.27 is still that fork's latest, and it is already here: mission dialogue and objectives, nothing created during a story swap or a loading screen, hit marks, campfires, a stow onto a partner's horse, posse jobs, shared loot and team support. A fade is still not a shared pause.

## 0.9.1-beta.21 - protocol 13

- The host no longer asks a mission ped if it can see the guest in the twenty seconds after a story script starts. That check, one second after the herbalist camp began, closed her game at 9:28 PM.
- Once a guest is in her story, that mission is hers. Its people stay, and a second copy is not stacked on the same person. The "your own save" line does not play for her mission.

## 0.9.1-beta.20 - protocol 13

- A guest whose own save is mid-mission no longer has to reload a clean one. The herbalist camp, Mary's mission, and any other strand that is already running is asked to end, and the host's story is the one both players play. Chapter 1 in the snow is the one that stays, until Colter is over. The "load a save outside a mission" line is gone.

## 0.9.1-beta.19 - protocol 13

- A mission train is on the guest's screen too. Pouring Forth Oil moved the checkpoint as the train was boarded, and that hold stopped the world scan, so only the host saw the train. The train keeps streaming through the hold, and the people on it follow once the first twenty seconds have passed. A consist the mod cannot name, such as the flatcars, is still sent as the closest train, and anyone in a carriage is on that car.

## 0.9.1-beta.18 - protocol 13

- Pouring Forth Oil no longer asks a mission ped if it can see the guest in the twenty seconds after MUD3B_INT. That sight check, the line after Sean, closed the host at 8:53 PM. The oil wagon, its seats, and the ride still stream. Forcing a standing rider down into the seat waits out the same window, so the mission can sit them itself.

## 0.9.1-beta.17 - protocol 13

- The host no longer gives a stand-in a new weapon in the twenty seconds after a story cutscene. That give, a knife just after MUD3B_INT, closed her game at 8:35 PM. The aim read on the owned-area tick waits out the same window.

## 0.9.1-beta.16 - protocol 13

- The person in your sights is shared, out along the aim, including a partner who is aiming. A story ally stands with every player and still fights the mission's enemies. A partner who is down stays on the ground instead of being stood up and dropped again.

## 0.9.1-beta.15 - protocol 13

- A reload plays all the way through on the other screen. The pose stays up for the whole clip, a revolver, a rifle, a repeater, and a shotgun each keep their own length, and a second gun plays after the first. Filling the clip again does not cut the hands off. Walking or riding keeps the body's pace while the reload finishes. A person in the world reloads the same way.

## 0.9.1-beta.14 - protocol 13

- A guest cutscene keeps a steady voice. The playback no longer slows down or runs at triple speed to chase the host, and stopping the guest's extra scene no longer ducks the scene they are watching. A scene joined a few seconds in still plays. The host's next list is taken when it is loaded, and a placeholder list does not cut the audio.
- A player's horse keeps sending its cores through a mission, and the other screen keeps writing them. Saddle and tack keep updating on a mission ride. A horse that is inside the cutscene, and a quiet restart, still wait.
- Picking a plant plays the crouch on the other screen. Searching a body still plays the loot on that body.
- A stand-in that kept the default Cattleman drops it and shows the gun that player is holding.
- An ambush or a random encounter still has a slot beside a story mission, so its people are not dropped to make room.

## 0.9.1-beta.13 - protocol 13

- A mission ped's scenario is the same scenario on the other screen, at the same spot. Fishing, a chair, a chore, a piano: the hash the owner is playing is the one the copy plays. A stopped mission ped is put on the owner's mark instead of being given a new walk. A ped the seat list says is in a wagon is sitting on the owner's screen as well as the guest's.
- A script performance uses the same move network on the other screen: the mission networks (a drown, a milk, a cliff lift, a safecrack, a fish cast) and a single scripted clip. The copy is moved into the same state when that state is one the network names. A ped the script froze is held on the owner's mark. RDO declared that freeze and never sent it.
- Cover, a climb, a ladder, a swim, a jump, a dive, a crouch and a reload are the same action on the copy. A crouch still walks. Writhe and prone stay down, the way RDO keeps them. A wagon rider is put in the seat and kept there over bumps. A ped in a fight stands in the combat-ready stance.
- Looting a dead person plays on the other screen, for the host and for each player. The search starts when they bend down, not only when an animal is skinned. The stand-in searches the body they are over.

## 0.9.1-beta.12 - protocol 13

- Every mission outside the main chapter table is a shared story while its script runs. That is the companion requests, the stranger strands, the bounties, and the collectible lines: 138 scripts, including A Fisher of Men, Money Lending, The Course of True Love, the gunslingers, the epilogue chores at Beecher's, and the rare fish. The objective, the dialogue, the score, and the mission's own people stay with the host. A fishing rod, a cow, the stalls, or a card table during one of those missions no longer splits the two games into separate worlds. Camp ambushes and random events stay free roam.
- The "mission waits for them" ready-up is gone. A mission plays as soon as the host is in it.
- A guest cutscene plays once. Their own mission was starting the same scene beside the host's copy, and the two tracks echoed. That second scene is stopped, and the guest steps out of the volume that would start it again.

## 0.9.1-beta.11 - protocol 13

- Remote people move the way RAGE does. The walk they already have keeps playing, and the gait is corrected on that same task instead of starting a new one every packet. On foot they follow the navmesh. A close gap matches the packet's velocity. A stuck walk still gets moved through a door that exists only on this screen.
- The lines the RDO scripts name play on the other screen: a cheer, a fright, a thanks, a shop thanks, a camp flag. An ally's copy says the net_fetch line for a rope, a rescue, a wound, or a wagon. A hotel night and a studied plant are shared. Each game keeps its own shop clerk. A knife plays as a knife, and a killing head shot pops.
- A lasso shows as a coil on attach point 5, the point RDO uses. If that object never appears, one coil is attached to the hand and left there. Giving it again every tick was restarting the draw and leaving a pile on the ground.

## 0.9.1-beta.10 - protocol 13

- A Fisher of Men (the Jack Marston mission, script rcm_abigail11) is a story mission. The objective, the dialogue, and the score stay with the host, and the fishing rod no longer splits the two games into separate worlds.

## 0.9.1-beta.9 - protocol 13

- Dual wield shows on both screens: the left-hand gun travels with the player, and a second copy of the same revolver stays in the left hand. Shots alternate between the two guns. A reload empties the clip and plays through, on foot and on a horse. An older packet with no left-hand gun still reads.

## 0.9.1-beta.8 - protocol 13

- The old SpeechHear capture is off. Mission dialogue is the voice.
- Another player's shots show as the game's own bullet, with the muzzle flash, including in a mission gunfight.
- Getting on or off a shared horse no longer leaves a second horse. Opening the map keeps Arthur in the seat and on the other screen.
- The guest hears the host's mission music, including the fight piece while someone is shooting.
- A story NPC who belongs on a wagon is put in the seat instead of walking on the bench. The guest's mission card clears when the host's mission ends.
- The guest no longer sees the host's name and distance. Teleport goes to a partner however far they are.

## 0.9.1-beta.7 (this fork) - protocol 13

- Merged Big Cheese's 0.9.1-beta.7 (cover, a bigger guest crowd, shared slow motion, anyone's pause, joining without port forwarding, the in-game settings tab, and the crash trace). Protocol stays 13. Upstream protocol 14 cannot join this build.
- Lasso wind-up and throw, movement catch-up, and the crash quiet-holds stay. Cover facing is one extra byte after the wanted score, so an older protocol 13 state still reads.
- Notice and action numbers that this fork already used keep their values. Upstream's slow motion is notice 30 and a pause is notice 31. A grapple stays action 3 and a lasso stays action 4. Migration uses Grant 11 and Taken 12.
- From Erekle 0.9.0-beta.27, still on protocol 13: nothing is created while a story swaps or a loading screen is up, or for two seconds after. Scans reuse one volume and one item set. A town's copies arrive a few a frame. A fade or a load is not a shared pause. A host's join address shows at the top of the screen (C copies it). Guests see a hit mark. A player's campfire and a stow onto a partner's horse are shared (notices 32 and 33). A tackle is already this fork's grapple.
- Free-roam posse jobs, the posse HUD, shared loot, posse combat, a ready check for rest or travel, and team support (a timed revive, a tonic, ammunition) compile and run. Notices 35 through 38. They do not call the game on a quiet hold.
- A story mission's scripted conversation is one event on both screens (notice 34): the same conversation name, line, speaker, pause, and antagonize or defuse choice. While the choice is offered the guest stays in the scene, the chosen line plays there, and both screens stop when the host's conversation ends. Subtitle captions stay as they were.

## Fork notes carried from 0.9.0-beta.8.8

- The version reads 0.9.0-beta.8.8 and the protocol stays 13. A short cutscene read stays inside the buffer. An NPC that leaves and comes back within two minutes keeps its id. Companion play stays off unless CompanionPlay=Yes. Real bullets, adoption, and the brawl defence are in the tree (Gunfire, Melee, Adoption, Companion) and are not on the tick yet.
- A lasso wind-up plays through on the other screen, and the catch plays once on that same person. The rope is not restarted every frame, and the person is not pinned to the stand-in. A stand-in that has fallen behind still walks to the packet, and on foot a long gap is a catch-up. The rear rider's lasso stays in the weapon list. A quiet hold does not start it.
- A lasso spin and the throw that follows it show on the other screen, on foot and on horseback. Either rider on a shared horse can throw, and that throw shows on the other screen. A quiet hold does not start it.
- The teleport countdown stays off while "press Y" is asking both players to ready a mission, and while the host's world is still loading. Y answers the mission. The countdown asks after that.
- The owned-area line does not read a name, and that tick does not run law, doors, or the hit read. That was the host crash at 9:13:01 PM. A quiet hold still skips the scan.
- A stand-in keeps the last packet's pace for a short gap, and a few metres behind is a run. A coordinate move waits until they are far off screen.
- A partner's saddle and tack are put back on that same horse every few seconds, the way their clothes are.
- A horse the rider is already on is not replaced. One frame on the wrong horse still does not start a get-off, and a partner's horse is still not claimed as this player's.
- A shot from either player puts the blood and the HeadBleed round on that body on both screens. The copy shows it even when the copy cannot be damaged.

- Taking a downed player's controls again waits 2 seconds, and a quiet hold does not take them. That was the host crash at 8:22:20 PM. The down and revive stay.
- Getting on a shared horse plays a get-on for the rider and for the passenger, on both screens. Getting off plays a get-off for whoever dismounts, on both screens.
- The rear rider of a shared horse aims with the gun in hand. A holster puts that gun away. The solo mounted aim is unchanged.
- The rider in the saddle of a shared horse aims with the same gun and point. The other screen shows it. The passenger stays seated. The solo mounted aim is unchanged.
- A partner's horse is no longer claimed as this player's horse. One frame on the wrong horse does not start a get-off, so the rider and the horse keep the same steer.
- Skinning a dead animal, holding the hide, and stowing it show on both screens. The stowed hide stays on that horse. The other player's horse is one this player can mount.
- A hogtied person being dragged stays with the player who is dragging them, on foot, on a horse, or in a shared ride. Both screens see the hogtie, then the tied person.
- Getting into a wagon plays the get-in. A passenger is put in the seat if that get-in does not finish. A quiet hold still skips the new work.

- The owned-area log no longer walks the vehicle pool, and that tick does not read an NPC's clothes. That was the host crash at 7:47:30 PM. A quiet hold still skips the scan. The hit sync stays.
- A mounted aim uses the gun in the stand-in's hand, so the horseback aim matches.
- Drawing a weapon plays the draw on the other screen.
- Getting on a horse plays the mount. If it does not take, they still end up in the saddle.
- A hit's blood and HeadBleed wound show on the real body and on the copy of that same body.
- A lasso or a hogtie from either player stays on that NPC until the player who started it finishes.

- A wagon steer no longer calls natives on a hold. That was the host crash in the shootout after the steer line at 7:14:58 PM. The hit sync stays.
- A mounted aim uses the host's gun and point, and it is not started again during a hold.
- Clothes and facial hair are sent again every few seconds. A one-frame change in the mustache is not sent. The look is not read on a hold.

- A wagon the owner has already wrecked is wrecked once on the other screen. It is not blown up again, and a hold does not do it.

- A player horse that dies on the host stays dead on the guest. When the body is already gone, that horse is not spawned again. A hold does not start the check.

- A mission coach is the host's. The guest does not keep a second one beside it, and does not drive the one the host is driving. A free-roam wagon the guest drives stays theirs. None of this runs on a hold or the release tick.

- A host fast travel brings the guest once, after the fade ends and the host has arrived. It waits if the guest is down, and it does not run on a hold or the release tick. A guest's own travel does not move the host.
- The guest shows the host's mission complete card when that card has not already been shared. The same card is left as it is.

- A whistle they already send brings the horse they left standing. It is not called during a hold or on the release tick.
- Lawmen and witnesses follow the wanted score already on the player state, so both screens show the same pursuit. Lawmen already after the local player stay on them. A clear, an older packet, and a story mission do not start one.
- A horse's saddle stays the look already on the horse packet. Its outfit is applied only when that same horse's world row already carries one.

- A corpse stays down through one later alive packet. It gets up when the owner has said alive twice. The release tick does not stand it up.

- Two players inside the gap the party already leaves beside the host do not shove each other. A mission does not start, and does not fetch the other player, until both have readied on the party packet.

- A partner who is down or dead does not keep firing.

- A choice does not appear for a line that was not shown.

- A partner who is dead lies where they are, the same as one who is down.

- A rider does not start a new aim during a hold. The horse keeps the steer it already has.

- A speech frame that already played is not played again.

- A missing speech frame does not move the mouth. A late copy of a line that was already shown does not play it again. A wave, a greet, and an antagonize go out on the emote packet. A whistle does not.

- One player down, with someone still up, does not fail her mission. A guest who drops and comes back stays on the world already shared. That rejoin does not take her world again and does not write a save.

- A reload of the gun in the hand is a pose bit. The other screen shows that player reloading it. Empty hands and a lasso do not play a reload.

- A hogtie that is going on is a pose bit. The other screen shows that player tying the person the lasso already holds. A loose rope does not play the knot.

- A lasso that already has someone is a pose bit. The other screen shows that player throwing it, on foot or from the saddle. An empty throw and any other weapon stay as they were.

- A train missing from a few world packets stays on the track. It leaves once those packets have all gone by without it.

- A wagon or a boat missing from a few world packets stays where it was. It leaves once those packets have all gone by without it.

- An NPC missing from a few world packets stays where they were. They leave once those packets have all gone by without them. At the barber, the tailor, the gunsmith, or the stable, the position that goes out is the door, and the other screen is not faded in.

- The weapon on the state packet is the one in the hand, not the one in the holster. The aim pose on that same packet still raises the gun. A tackle is a pose bit, and the other screen shows that player taking the hold.

- A camp fire, a coffee, a sleep, a cook, and a guitar already on the state packet play on the ground when that camp prop is not in this game. The area owner's wanted score rides on the end of the same packet. An older packet leaves it clear. A story mission keeps its own law.

- A partner mounts the rider's seat of the horse already on the wire, gets off that horse before it is parked or deleted, and a passenger stays in the seat behind. A wagon seat that is not there leaves them beside the wagon. A train carriage is sent as that train, and they sit in it once the carriage exists.

- A conversation line can carry the choice sentences that belong to that line, looked up by the line's own labels. Her horse's health and stamina ride on the end of the state packet. An older packet leaves both at zero.

- A spoken line is a conversation event: mission epoch, checkpoint generation, sequence, root, line index, and the tick it started. The subtitle is one field of that event. A guest who already has the line does not play it again. During a story mission, standing still does not drag anyone or restart the mission. A hit that arrived on the wire is not fired again as a second round.

- A shop fade does not move the clock or a door. A cutscene that is already past 3 seconds is not started again. A line this game can speak plays once; otherwise her voice is the frames, not both.

- A partner whose train carriage is missing stands beside the train. A dive is one task and does not end as a ragdoll in the water. A tonic plays once and cores are not copied. Fishing tasks stay out of a story mission, and a story fire does not get a second prop.

- A shop's preview is not sent; the worn clothes go out when the shop closes. A saddle change waits until the scene is over. A horse that flashes an empty model keeps the last one. A train passenger is seated only after that carriage exists.

- An update is not offered inside the host's story, and stable and beta do not switch during a mission. A stand-in with no packet for 2 seconds is hidden, and the next packet puts them at the new point. AppearAs still sends the clothes that are worn.

- F10 waits out a fade and says so, and Insert during a story mission is refused. The first tick after a hold still does not scan. Smart App Control blocking the API dll is one log line.



- A missing save folder is said once. A revived player is not left under the death fade, and a pause under three minutes does not hand the area to the guest. A sitter with no seat stands on the ground.



- A speed mod is only noted, after the real pace stays over a gallop, and the other horse steps up a gait. A 60 second parley is a menu row. A guest already in their own mission is not taken into the host's story, and a spot that will not load leaves them where they are.


- A room of 4 is full. A paused host reads as paused. enRage is marked
  optional. A second F10 during a call cancels it.
- A tackle plays the grapple hold instead of a ragdoll that lands first.
  The Games tab says when a friend is not listed. A second join during a
  call does not open another socket.
- The speech tap stays up until the mission-complete card is sent. A name
  under that card is skipped. Saloon blanks clear once the mission is over.
- A mount of 0, or a model that is not a ped, does not spawn a horse.
  The ride-double grace timer clears when the passenger gets off. The rear
  seat is not checked during a hold.
- A passenger behind a stand-in is not given the rider's aim. A horse that
  fails to spawn is logged once and tried again. After a scene, an unmounted
  state gets off the saddle.
- After a cutscene, a gang member's name can come back. A stranger stays
  blank until the mission ends. A waiting horse is not deleted during the scene.
- The host does not set a prompt name during the checkpoint hold. A name
  that is only spaces is not drawn. Partner blip names drop markup.
- A guest hit on an id this world no longer has is dropped and logged once.
  Name tags stay off while the screen fades in. Plates are not drawn on a
  horse or on mission cast.
- One missing world packet keeps the ped. The next packet that also lacks
  it removes the copy. A fight snap uses the snapshot point. Hostiles are
  sent before townsfolk. An animal that is not a horse is not given a weapon.
- A struck ragdoll does not play over a grapple. Letting go of aim on
  horseback clears that aim task. One blood pack is applied per ped per tick.
- An ignore relationship does not block a tackle on a stranger. A horse
  cannot be tackled. The host logs one grapple line per ped. A weapon that
  is still loading is named again after five seconds and is not removed.
- A mission-complete card waits out a cutscene instead of expiring under it.
  The downed-state fight check stays off the settle. A copy with a gun is not
  given a fistfight task.
- A downed or dead rider still ends a ride-double at once. Aiming at your
  own horse sends a point along the camera. A guest does not mark their own
  saloon script as the shared mission.
- A cutscene origin of 0,0,0 keeps the scene's own place. Bottles, coins
  and chairs are not given a player ped, and a horse part is not the saddle
  horse unless the notice names that id.
- Subtitles stay off a playing cutscene. A scene that fails to load is
  logged once, and it is not created again until the host is back at the start.
- A one-to-four frame silence clears the speech-live flag. Mouths do
  not touch a face while that flag is down. A caption that is only NULL
  is not drawn. Greets and whistles stay off a cutscene.
- Mission money is not shared during a cutscene. A guest's route pins
  come off when her mission ends. A copy that stands back up loses the
  corpse blood. Speech keeps sending through the settle, so CatchUp does
  not skip a hole that was already sent.
- The five seconds after a cutscene skip the prompt read, the mission
  map, and the owned-area scan. A stuck objective line is logged once.
- An empty yellow read is kept for at most eight tries unless the line
  names Lenny. The mission-complete line is sent again once, five seconds
  later. Finish clears the fail card. Subtitles drop ~ < > before they draw.
- Find Lenny does not keep the Valentine door pin. A fail card says
  WAIT FOR THE HOST, a checkpoint says RELOADING TOGETHER, and the
  complete card is cleared while that fail card is up. Both skip a letterbox.
- A synced head hit plays on both games: the wound pack, and a 0-damage
  round into the head so HeadBleed V2's gore runs on the host and on
  players. Allies, quiet ticks, and melee stay off that round.
- A ped already fighting is sent before extra townsfolk, still inside the
  96-ped cap. A partner who is aiming on foot is brought up to their spot
  before the aim, so the gun raise is not skipped for being behind.
- A join that gets no answer in 15 seconds says so, with the address it
  called. Chapter 1 does not pull a second player into the snow. An empty
  objective read keeps the last pins and says once that her game has no
  marker yet. A guest death is logged as theirs. The cutscene card names
  her and says you join when it ends.
- The same cutscene gate covers chat, spectate, duels, hunts, races,
  downed lines, activities, and enRage notices.
- Co-op subtitles from law, contests, tables, pings, gifts, emotes,
  poker, the mission party, and the mission assist go through the same
  cutscene gate as the other toasts.
- A story script that stays stopped, with the player alive and the fail
  camera off, shares the mission-complete card. The stop frame only
  starts a four-second wait. If the script comes back, it is still a
  checkpoint. The fail card stays off a letterbox.
- A stand-in's gun is no longer taken away when the hand read lags, so
  the M1899 stays in the hand, with ammo, and is forced visible. A
  mounted partner aims from the saddle while the horse keeps steering.
  A tackle grapples before any ragdoll, holds the copy still for the
  animation, and the other screen puts the owner's stand-in into the
  same hold. An unarmed fight sets empty hands before the combat task.
  A hit that already landed sprays blood, and a kill leaves a pool.
  Neither runs during the checkpoint settle.
- The party list, scoreboard, and chat panel stay off a letterboxed
  cutscene. The guest's own mission probe is not in that scene, so the
  host-scene check alone left them up.
- The time scale is put back to normal at the end of the tick, after the
  mission has slowed the brawl. A thrown weapon left in a stand-in's hand
  is taken off before the hatchet or pistol they actually hold, and the
  in-hand weapon is read the same way we send ours. Drunk level is logged
  once when it changes.
- A cutscene that starts during the checkpoint settle is announced from
  the label global, at the start, with no part query. Speech keeps
  sending through that settle, and a hole longer than four frames is
  skipped instead of counted as silence. enRage name plates stay off
  during a story mission, and a ride-double seat waits two and a half
  seconds before trusting one "not mounted" state.
- The guest mission chip names the host. The mission-complete card waits
  out a letterbox. A far partner pin keeps the mission modifier and does
  not move during a cutscene or a checkpoint settle. A ride-double seat
  is not dropped in its first second because the carry flag flickered,
  and those toasts use the same cutscene gate as the other co-op lines.
- Guest subtitles stay down while her speakers are in a hole, and a bare
  hash is not drawn as a line. Co-op toasts and the yellow-route rebuild
  stay off a letterboxed cutscene. A partner's blip takes the mission
  modifier once the settle hold is over.
- The tick that ended the post-checkpoint quiet was the one that closed
  the host, on Find Lenny becoming Go to Lenny. Entity calls now stay off
  for two minutes after a checkpoint, and for another minute and a half
  when that sentence changes. The card still updates. Find Lenny is not
  shown before Go to Lenny, and a later line does not walk the card
  backwards. Lenny's pin goes out with a search radius and a yellow route.
- A cutscene keeps the mission card and the ambient name tags off the
  letterbox. Arthur and Lenny's parts are named as themselves. Mouths move
  only while a speech frame is actually playing. During "Mount your horse"
  the guest's mount key is their own horse.
- A story cutscene notice that went quiet for the checkpoint hold was
  arriving again with the clock already minutes in, and the guest built
  the scene a second time (SAL1_INT three times, MCS1 and MCS3 twice).
  An existing scene waits through that hold, and a label already started
  is not built again unless the host is back at the beginning. The hold
  still resends the last player state, so the guest does not become the
  area owner while the host's tick is quiet.
- Arthur's drunk level goes out with the player state. The guest's own
  ped, and the host's stand-in, get the same drunkness. Older packets
  stay sober.
- "Find Lenny in the saloon" keeps the last yellow zone when a read comes
  back empty. It is not the ride to the Valentine door. The objective
  sentence is read again once the 20 s quiet ends, so the line can move
  on while entity questions are still held.
- After a checkpoint moves, entity questions, the mission map, the yellow
  blip scan, the owned-area scan, and the host-world read stay off for a
  minute. The first full tick after MCS4's checkpoint burst (prompts,
  then the mission map) was the one that closed the host.
- Arriving at a story objective (the saloon door) advances the checkpoint
  while the script keeps running. The 4 s hold ended and her last line was
  the mission prompts scan: that closed her. The tick now stays quiet for
  twenty seconds, prompts are not scanned in that window, and the recorder
  does not ask about script people. Her speakers stay open for a longer
  hangover, fill more missing frames with silence, and treat a conversation
  turn as a live line so the subtitle and the voice go out together.
- A line she is speaking is sent once, with who is talking, the line's id,
  and the checkpoint it belongs to. The other screen draws it with the game's
  HUD text and the subtitle speaker colour, centred at the bottom, and takes
  it down when the line ends or the checkpoint moves on. An older or repeated
  packet is dropped. This is not the audio engine's own subtitle widget: that
  widget is not a script call in this build. It is not the co-op menu box.
- Arriving at the saloon advances the checkpoint while the mission script
  keeps running. That tick now waits four seconds before it asks about the
  script's people again. The same question on that frame closed her.
- Her speakers go out only while Arthur or Lenny (or Dutch or Molly) is
  actually speaking. Between lines the room stays on her machine. The guest
  moves those two mouths for the same stretch. A guest's tackle of a stranger
  is sent again while it lasts, and her ped goes down into the hold. A liked
  stranger is no longer treated as one of the gang.
- A late tick used to keep only the newest slice of her voice and play it
  against the previous word. The listener now keeps eight slices, and a
  missing one is silence of that length. This is still her speakers, not a
  dialogue-only tap. The copies in the games were left as they are.
- Leaving the horse and retrying the checkpoint no longer asks about the
  mission script's people on the frame they come back. That question closed
  both games. Her speakers are found in the game's RDR2Coop folder, and a
  spoken line's hash is read as the subtitle once that mission's text is loaded.
- A punch, a grapple, a knockout and a kill show on both screens. A fist
  counts even when the copy's health does not move, the other player's
  ped flinches and fights back, and a ped the owner is already fighting
  swings on the guest's screen too. Mission allies stay out of it.
- Live mission lines play from her speakers on the other screen for the
  whole mission, and the subtitle is the spoken sentence. A dialogue key
  is turned into that sentence before it is drawn. She still sees the
  game's own subtitle when that option is on.
- Retrying a checkpoint no longer runs the rest of the tick on the frame
  the mission script comes back. That frame closed both games. The fail
  screen stays up for the guest, telling him to wait, and he is moved to
  her checkpoint only after that script has settled. Sitting on the fail
  screen is not counted as finishing the mission.
- Her speakers never started. The wait before a retry overflowed on the
  first try, so nothing was sent. The subtitle is taken from the speech
  value when that value is the text itself.
- enRage name cards cover every person it has named, on both games. The
  host draws them itself. The guest gets the same cards, a street at a time.
- The aim prompt names a partner by their co-op name and a gang member by
  who they are, instead of Stranger. Her speakers start from the mission
  tick that was already running, and a speaking companion's line is read
  from that one ped.
- Lenny's line is no longer asked of his ped. That question closed her as
  he spoke, and it is why the guest heard nothing. Her speakers are sent
  for the whole mission, and the subtitle is read off Arthur only.
- The first twenty seconds after her mission card arms no longer ask about
  speech, combat or lock-on. That was the tick that closed her, three rides
  in a row, on the line after the card.
- The guest can lock onto her gang and the other people copied onto his
  game, the same focus she gets, and aim lock on anyone hostile. The host
  mission card is no longer drawn on her screen: that draw ran on the first
  tick after a scene and closed her game. His card stays.
- Ride to the Valentine saloon sends that door as soon as the objective
  says so, including while the scene is settling, and does not make probe
  pins for that ride. The subtitle lookup waits until a line is actually
  playing and no longer asks the character-name natives; those ran the
  moment the scene wait ended and her game closed.
- While someone is talking in the host's mission, the other players hear her
  speakers for that stretch, so Arthur and Lenny come through. The capture
  runs in SpeechHear.exe beside the game, so a fault in it cannot close her.
  The subtitle on her screen is sent with that line and drawn on the guest.
  Their copies move their mouths and look at each other for as long as the
  line plays. Speech=No in the ini turns the sound off. Player names stay up
  for the ride.
- The probe pins used to read her yellow line are no longer mission-destination
  markers, and they are taken down if a scene starts. Ride to the Valentine
  saloon still shares that door when the live pin is not in the read. The
  mission card uses the story name, and hers says HOST - IN THE MISSION.
- The yellow road line follows the host's live objective, including when that
  pin is on a person or a horse rather than a point on the ground. While her
  mission is running the other story pins stay off the guest's map. The line
  is yellow, and it is redrawn when the point moves or a cutscene ends.
- The host's yellow mission line is read from where the game actually put
  the probe pins. Her build was storing that position in a form the old
  read rejected, so the line was never sent and the guest had no waypoint
  once the mission started.
- The guest's pause map follows hers. The fog stays off while he is in her
  session, her mission pins are the same gold circles with no line through
  them, and once a mission starts those other missions come off and only her
  yellow line stays.
- A mission fail on the host leaves the guest on a fail card until she
  retries or restarts, then puts him at that checkpoint. After a shared
  cutscene the guest has to be in her mission and beside her; if he is not,
  he is brought there and the card stays on until he is. The card's pill
  follows her mission, not this game's own story flag.
- The guest's mission card is the Online one: gold rule, the objective in the
  title face, and a pill that says whether this game is in her mission.
  Camp poses play where she left them, including on a tent floor. Partners,
  the camp and other NPCs can be locked onto. Her yellow line is measured a tick after the probe pins exist,
  which is when the game writes their position.
- The host no longer asks about mission-script entities in the few seconds
  after a story cutscene. That call, right as SAL1_INT ended, closed her.
  Her yellow line is still sent, and a camp marker is not kept in its place.
- The guest follows the host's yellow line, and only that line, for the whole
  mission. A yellow dot on someone at camp (Dutch) is not drawn and does not
  ask the guest to do a step. The line updates when hers moves.
- A checkpoint change during a story cutscene is not treated as the scene
  ending. That was starting the full tick about 11 seconds into SAL1_INT and
  closing the host. The yellow objective line is read again two seconds after
  the scene handle or its label is actually cleared.
- The host no longer asks the anim scene if it is still running. That call
  closed her a few seconds into SAL1_INT. The scene end is read from the
  mission globals, and two seconds later her yellow objective line is read
  again.
- A guest gets the host's yellow objective line on the road. The pin uses the
  same GPS marker her mission uses, in the objective yellow, and it is put
  back after a cutscene. A pin left at camp no longer hides the far one
  ("Ride to the Valentine saloon"). The sentence stays up if one read comes
  back empty while the mission is still on.
- The guest is not left on the "in a cutscene" screen after his copy of the
  scene has finished. SAL1_INT ended here at 111 s while her last update still
  said she was in it, and that screen never cleared.
- The guest's "in a cutscene" screen clears when her scene stops running.
  Quiet mode was waiting for the scene handle to be dropped, and the game
  leaves that handle set, so his last update still said she was in the cutscene.
- After the host has sent a story cutscene, her game makes no more native calls
  until that scene's handle is gone. The next native after the SAL1_INT notice
  was the access violation, including on the 12:22 build. The guest still gets
  the scene, her pins, and her objective line. Map reads, F5, and the rest
  resume when the scene ends.
- A story cutscene no longer reads the host's map, her waypoint, or her
  objective line in the tick the scene starts. That native was closing her
  again, the same moment as SAL1_INT. Guests keep the pins, the sentence, and
  the waypoint they already have, and the reads start again when the scene ends.
- A guest at the host's mission step can press F5. Her Arthur is brought to
  that spot and the mission prompt is pressed as her, so a ride, a talk, or a
  pickup can be done together. It waits out a cutscene. The scene still plays
  on her. Both players need this build. Keys: MissionStep, default F5.
- A guest sees the host's current mission line (the "ride to the saloon"
  sentence) and a route to that pin. The pin stays up for the whole mission.
- Story objectives and the host's waypoint keep being shared through a story
  cutscene. An empty read at the end of the scene was clearing them.
- A story cutscene no longer makes the host scan the people in it, ask the
  scene for every name in the mission, or call natives after the scene has
  been shared. Both of her closes were an access violation in that tick, the
  second SAL1_INT started.
- The host sends up to 96 nearby people, still story people first. A population
  mod such as Frontier Alive can run on the host: its riders, camp folk and
  wildlife that are close enough share the extra room. Wagons still use the
  same 16 vehicle slots. The guest's own copy of that
  population stays hidden, so the two worlds are not stacked. Both players
  need this build to see past the old 48.
- During a mission, guests see the host's yellow objective markers. The
  host reads them from the two markers it makes for a moment and then from
  the game's own marker array. GET_FIRST_BLIP_INFO_ID is not called: this
  Script Hook does not have it, and calling it closed the game. Between
  missions, where a mission starts is still shared the same way.
- A guest who drops out and comes back while a mission party is on is put
  back in it. If a story mission is still running, they're told so.
- The mod waits until an intro or story cutscene is over before it connects
  by itself, or switches a guest into the host's story. The wait uses the
  anim-scene camera. ScriptHookRDR2 from Feb 2023 has no IS_CUTSCENE_PLAYING,
  and calling that native closed the game.
- Story-mission enemies a guest can lock onto: the host sends mission people
  ahead of townsfolk, and a mapped enemy (or anyone already fighting) is in
  the hostile group, so a guest can aim, shoot and brawl them. Allies stay
  protected. A guest's hit on a mapped enemy, or a blow that kills the copy,
  is applied to the host's ped and credited to the host, so the mission's
  kill counter moves. A quiet unmapped guard is still the guest's hit.
- A tackle, choke or knockout a guest lands on a copy is done to the host's
  ped as well, and every screen keeps that person down.
- A guest's shot flinches the copy at once (a punch puts them down briefly).
  The host's ped still takes the real damage, so the kill isn't waiting on
  the next slow snapshot to start.
- LAN defaults are SendHz=40, WorldHz=30, SmoothingMs=50. An ini that already
  sets the old numbers keeps them; copy the [Net] block from the package if
  you want the new ones.
- A body, hogtied person or carcass a partner picks up, carries, drops, throws
  or stows uses the game's own carry task, and stays on the shoulder bone or
  the horse's saddle slot instead of being re-pinned to a floating offset.
  Small pelts still go on the horse as pelts, not a second prop. A carcass
  stowed on a partner's horse uses the mount pose and lies across the rump;
  the shoulder pose was leaving it stuck through the horse's side.
- The line under a guest's name card joins the two parts with a comma. The
  middle dot was a box in the game's title font, and the card sat left of the
  person. Partner name cards use the same place.
- enRage name tags on a guest show the background title and grudge under the
  name (Ex Navy, and why they remember you). The co-op patch 0.5.0 still sends
  the name and rank; the title and grudge are read from those same records.
  A name on its own still shows as before. Story gang are included before
  you've met them, out to the same distance as a partner's name, so a camp
  does not drop half of them.
- A partner's name uses that same name card, with honorable or dishonorable
  under it from their own Arthur (honor rank -8 to 8). An older packet draws
  the name alone. Guest name cards and partner names use the game's $title
  face, the one enRage draws with. GameFont=No keeps the plain face.
- A story cutscene on a guest includes the people from the mission that is
  actually running, including a side mission such as reclaiming a debt, and
  binds them as soon as their copies exist. People the scene itself is
  animating are not hidden. A hidden local person is no longer frozen, so a
  spoken line can finish instead of the voice cutting out under the subtitle.

Upstream's own notes for 0.9.1-beta.7 through 0.9.0-beta.8.6 follow. Those releases shipped as protocol 14. This fork took the behavior and stayed on protocol 13.

## 0.9.1-beta.7 (beta, 5 Dec 2026) - protocol 14
Not tested in game yet.
- Missing mod files: when a file of the mod's own .NET runtime is gone from the
  RDR2Coop folder (an antivirus, or a copy that didn't finish), joining a host's
  world failed with the same error every few seconds. The game now says which
  file is missing and to run RDR2CoopSetup.exe again (or copy the whole RDR2Coop
  folder from the zip); the log says "install: ... is missing".
- Crashes: when the game crashes the mod inside one of its own calls ("External
  component has thrown an exception" in scripts\RDR2Coop.Core.log), the log
  now says which steps the mod went through just before ("crash trace:"), so
  these crashes can be tracked down.
- A malformed shared-world packet can no longer use up memory.

## 0.9.1-beta.6 (beta, 4 Dec 2026) - protocol 14
- Fewer crashes in story cutscenes (#101): the beta's mission recorder (it read
  each mission's memory for the logs) is now off unless you ask for it
  ([Testing] RecordMissions=Yes). With it on, about 1 in 12 story cutscenes
  ended in a crash (154 of 1,832 in three days of logs); with it off about 1 in
  75. Utopia 2, Mudtown and others.
- Partners' guns (#97): their stand-in kept the game's default revolver and
  flipped back to it, so you saw the wrong gun (or none) and no aiming. It now
  holds only the gun they hold. The log says "stand-in weapons:" when it acts.
  Not tested in game yet.

## 0.9.1-beta.5 (beta, 4 Dec 2026) - protocol 14
Two fixes by IceMunkz (community fork, github.com/IceMunkz/rdr2-coop), thank you!
Not tested in game yet.
- Doors (#45): a door that's open in the host's game now swings open on guests'
  screens too, instead of only being unlocked and staying shut; a door locked in
  a guest's game that no script holds in the host's (a mission or robbery let go
  of it) is unlocked there too. The log says which doors it changed.
- Cover (#44): partners' stand-ins now take cover where they do, facing the same
  way, and leave it when they do. Players on older versions just don't see it.

## 0.9.1-beta.4 (beta, 4 Dec 2026) - protocol 14
- Saves in another folder: joining a host's story needs your own saves (they're
  backed up while you're away). The mod only looked in Documents\Rockstar
  Games\Red Dead Redemption 2\Profiles; now it also looks in the other usual
  places (OneDrive, a moved Documents folder, Saved Games, AppData, the game
  folder) and says in the log where it found them. Still not found: set
  [Gameplay] SaveFolder= in scripts\RDR2Coop.ini to the folder with your saves.
- Partners (and NPCs) no longer walk on the spot against a door or anything else
  that's only in your game until they're far behind: after 1.5 s stuck they're
  moved to where they really are (#98).
- Crash fix (#99): the beta's mission recorder crashed the game at the start of
  the MUD3B_MCS1 cutscene ("Mudtown" mission) every time; that mission is no
  longer recorded. Stable 0.9.0 never had this.

## 0.9.1-beta.3 (beta, 4 Dec 2026) - protocol 14
Two fixes on top of beta.2. Not tested in game yet: please keep sending logs.
- Two PCs on the same home network both hosting on the same port (27460) kept
  taking the "join without port forwarding" line from each other every few
  seconds, so friends often couldn't get in, or reached the other game. Now
  the first one leaves it to the other and says so on screen: to host both,
  give one a different Port in scripts\RDR2Coop.ini (e.g. 27461).
- Windows installer: if the two room passwords don't match (or come out
  empty, as some keyboards type nothing into the hidden prompt), it asks
  once more with the password shown as you type, instead of repeating.

## 0.9.1-beta.2 (beta, 3 Dec 2026) - protocol 14
- Same as beta.1, with more detail in the log when an NPC dies on a guest's
  screen but not the host's (seen mostly in random encounters: robberies,
  ambushes, prison wagons): what killed it, which game script owns it, fire,
  vehicle, distance. A body the host's game stands back up is now logged as
  that, not as a death. Nothing else changes; please keep sending logs.

## 0.9.1-beta.1 (beta, 3 Dec 2026) - protocol 14
Bigger gunfights for guests, and anyone's pause pauses everyone. Not tested in
game yet: please send logs (and #bug-reports) if anything is off.
- Guests now get up to 192 of the host's NPCs (was 48), from up to 424 m away
  (was 120 m): in a big shootout or a busy town the guest sees every enemy, not
  only the nearest 48. Uses more upload for the host (about 4x in a big fight).
  Ideas from a community fork.
- Mission enemies fight guests too: a story mission's enemies (and its people
  who dislike you) attack the guest on the guest's screen before the fight
  reaches them, so guests can take part in mission gunfights. Mission allies
  never turn on guests. NPCs in a fight are sent first.
- A body that's dead in the host's game no longer jumps back up on the guest's
  screen when the host's game reports it alive for a single moment; it needs
  two readings in a row.
- Pause: ANY player's pause menu now pauses every game ("<name> paused the
  game"), not only the host's. Players on 0.9.0 still only follow the host's.
  [Gameplay] HostPauseForAll=No (or F10 > Settings) turns it off for you.

## 0.9.0 (stable, 3 Dec 2026) - protocol 14
The betas 0.9.0-beta.8.6 to 8.14 as the new stable version. New for stable players:
- Join without port forwarding: friends can join a host whose router has no UPnP or whose
  provider shares one internet address (CGNAT); the mod opens a path through both routers, or
  goes through a relay when it can't. No settings to change.
- F10 > Settings: change the everyday settings in game (shared slow motion, host pause, name
  tags, chat, waypoints, your name...), saved to scripts\RDR2Coop.ini.
- The host's pause menu pauses everyone ("The host paused the game"). [Gameplay]
  HostPauseForAll=No turns it off.
- One download: RDR2-Coop-<version>.zip holds everything (Windows RDR2CoopSetup.exe, Linux
  setup.py, the server, the enRage co-op patch).
- Fixes: a typo in Port/HostPort/Server no longer stops the mod at start; F10 never shows an
  empty or 0.0.0.0 join address; clearer "online list unavailable" messages (and a retry);
  settings writes stay in their own section.

## 0.9.0-beta.8.14 (beta, 3 Dec 2026) - protocol 14
- A typo in scripts\RDR2Coop.ini no longer stops the mod from starting: a Port
  or HostPort that isn't a real port (like 220044) or a Server of 0 / 0.0.0.0
  used to end in "start failed" in the log with no co-op at all. The mod now
  says which setting was wrong ("settings:" line in the log) and uses the usual
  value instead (port 27460, Server 127.0.0.1).
- Hosting: when the router opens the port but doesn't say your internet address
  (often a second router in front of it), F10 no longer shows "friends join
  :27460" or "0.0.0.0:27460". It says the address is unknown and what to do;
  with joining without port forwarding (beta 8.10+) friends still get in.
- Not tested in game.

## 0.9.0-beta.8.13 (beta, 2 Dec 2026) - protocol 14
- F10 > Settings: a new tab for the everyday settings. Enter flips an on/off setting
  (shared slow motion, host pause, name tags, chat, waypoints...) and it works at
  once; your name and your game's name are typed in, and they and the hosting
  options (list online, router port, prefer to host) apply when you next join or
  host. Everything is saved to scripts\RDR2Coop.ini as before.
- One download: RDR2-Coop-<version>.zip now holds everything (Windows
  RDR2CoopSetup.exe, Linux setup.py, the server, the enRage patch). The separate
  Windows/Full/Server/Linux-Installer/enRage-Patch/ScriptHookDotNet zips are gone.
- Settings file writes stay inside their own section: turning off Chat or Ping no
  longer risks changing the Chat or Ping key under [Keys].

## 0.9.0-beta.8.12 (beta, 2 Dec 2026) - protocol 14
- F10 menu: "Support the mod" now just points to the Ko-fi page.

## 0.9.0-beta.8.11 (beta, 2 Dec 2026) - protocol 14
- The host's pause menu pauses everyone: while the host has the pause menu
  open, every player's game pauses too and says "The host paused the game", so
  nobody's world runs on without the others (a player's idea). Players run on
  again when the host closes the menu (or after 3 s without word from the
  host). [Gameplay] HostPauseForAll=No turns it off. Not tested in game.

## 0.9.0-beta.8.10 (beta, 2 Dec 2026) - protocol 14
- Joining without port forwarding: friends can join your game even when your
  router has no UPnP or your provider shares your internet address (CGNAT).
  The mod connects you through your routers by itself, or through a relay
  when the routers can't be connected. Rooms behind CGNAT are now listed in
  the Games tab too. The host and the friends joining all need this beta.
  Your log says which way each join went ("join:" and "rendezvous:" lines).
  Not tested in game; tested on a real network through the relay.
- When the online list or a log upload fails, the message now says the real
  reason instead of "see inner exception", and the list tries once more.

## 0.9.0-beta.8.9 (beta, 2 Dec 2026) - protocol 14
- Shared slow motion: when one player's game slows down (Dead Eye, the weapon
  wheel...), every player's game slows with it, so nobody's world runs ahead.
  It replaces beta.8.5's "no slow motion", which couldn't stop Dead Eye.
  [Gameplay] SharedSlowMotion=No turns it off (the old NoSlowMotion line does
  nothing now). Players on older versions don't share it. Not tested in game:
  your logs tell us how it goes ("slow motion:" lines).

## 0.9.0-beta.8.8 (beta, 1 Dec 2026) - protocol 14
- Story missions sync better: Companion play (a guest playing one of the mission's
  companions on the host's screen, new in beta.8.6) is now OFF unless you switch it
  on ([Gameplay] CompanionPlay=Yes). If your RDR2Coop.ini already says
  CompanionPlay=Yes from an earlier beta, set it to No.
- Fixed an error in the host's cutscene read ("IndexOutOfRange" in the log) that
  skipped the rest of that tick during some story cutscenes.

## 0.9.0-beta.8.7 (beta, 29 Nov 2026) - protocol 14
- Real bullets for the people you share: a partner's stand-in and a copied NPC
  now fire actual (harmless-to-you) bullets — tracer, crack and impacts where
  they land — instead of a muzzle flash and a borrowed carbine sound. What they
  hit is still decided only by the shooter's own game.
- NPCs fight in every game ([Gameplay] Brawling): an NPC brawling with a
  player — fists, knives, and animal attacks too — now has its copies fight
  that player (or their stand-in) everywhere, instead of the copy politely
  standing there. While you watch someone else's area your own melee defence
  is lowered, so a copy's swings don't hurt you twice (only the owner's game
  decides the hurt). Animal combat aims are shared as well.
- NPC health is shared: a hurt NPC's copies limp and weaken like the real one
  (before, a copy always looked and fought at full health).
- Lasso works across games ([Gameplay] Lasso): a lassoed NPC shows on the rope
  in every game, and your lasso on a copy catches the real NPC in the owner's
  game; letting go frees it there too.
- Greet, antagonize and defuse reach the real NPC ([Gameplay] Talk): doing one
  at a copy is passed to the owner's game, where the real NPC reacts (three
  insults and it may start a fight), and the copy turns to face you. Please
  test: how well the game tells us you greeted a copy is still being checked —
  if a greeting never lands, that's the known gap.
- NPC explosions reach everyone: dynamite an NPC throws in the owner's game
  now shows (and sounds) in the followers' games — before, it only hurt them
  out of thin air.
- Copied NPCs on horseback keep their weapons: a mounted copy now holds and
  fires its gun instead of riding unarmed.

## 0.9.0-beta.8.6 (beta, 29 Nov 2026) - protocol 14
- NPCs a guest knocks out stay down for everyone: a choke-out or clubbing of a
  copy is relayed to the owner's game, which knocks out the real NPC (before,
  the owner's NPC just stood there). Mission allies are still protected.
- Returning NPCs keep their identity (entity ids are held for two minutes after
  an NPC leaves the stream), so a rider going round the block no longer makes
  guests tear down and rebuild its copy: less pop-in, and copied NPCs keep
  their look instead of a fresh outfit roll.
- Fewer pops in towns: when a guest's game already has the very person the
  owner's stream sends (same model, same spot), it binds its own as the copy
  instead of deleting it and spawning a new one.
- Companion play (new, please test): in the host's story missions, each guest
  in the mission party plays one of the mission's companions (Dutch, Bill...)
  on the host's screen — the companion rides, walks, aims and fires with the
  guest, and the mission still sees its own cast. [Gameplay] CompanionPlay=No
  switches it off.
- Entity migration (testing, off by default): with [Gameplay] Bubbles=Yes and
  EntityMigration=Yes on every game, an ambient person you brawl with is
  simulated by your own game while you're close, so fists, grabs and knockouts
  land without a network round trip. Mission NPCs never migrate.

## 0.9.0-beta.8.5 (beta, 21 Nov 2026) - protocol 13
- No slow motion (new, please test): the weapon wheel, the satchel, Dead Eye
  and other slow motion run at normal speed, so the game stays in step with
  your partners. Story cutscenes keep their own timing. [Gameplay]
  NoSlowMotion=No gives the game's own slow motion back. Not tried in a game
  before release: if something still slows down, the log says "slow motion
  still seen" with how much; send it with the log.

## 0.8.0 (15 Nov 2026) - protocol 13
- The 0.9.0 betas are now the stable version. Everything since 0.7.70 is in
  (see the 0.9.0-beta entries below for the details), mainly:
  - Guests play in the host's story (camp, missions, progress) with their
    own character, money, clothes and horse; their own saves are backed up and
    guarded, and their own story comes back when they leave. Switch it off
    with [Gameplay] HostWorld=No. Back up your saves before trying it
    (Documents\Rockstar Games\Red Dead Redemption 2\Profiles).
  - Story cutscenes and mission parties for guests, spectating a partner while
    you're down, bubbles (off by default), the party list, chat, waypoints.
  - The co-op loader for everyone, with ScriptHookRDRDotNet switched off when
    it sits next to it (restart once when asked).
  - Fixes: no more staying dead, the game's yes/no answers read correctly with
    third-party ScriptHook builds, no hidden enemies shooting guests, wagon
    and train copies, riding double.
- The log lists your other installed mods and your ScriptHookRDR2 version.

## 0.9.0-beta.8.4.9 (beta, 1 Nov 2026) - protocol 13
- Fixed in some players' games: the mod misread the game's yes/no answers, so
  every check came back "yes". You counted as dead while riding around,
  partners saw you as dead, and partners' copies could stand frozen in a
  T-pose.
- ScriptHookRDRDotNet is switched off when the mod finds it next to its own
  loader (renamed .off, then a restart). It ran scripts\ mods like enRage
  outside the co-op loader, without the co-op patch. Your scripts\ mods run
  through the co-op loader instead.
- The log lists other installed mods and the ScriptHookRDR2 version, so bug
  reports show them without asking.

## 0.9.0-beta.8.4.8 (beta, 31 Oct 2026) - protocol 13
- No more staying dead: when the game killed you and the mod couldn't bring
  you back down within 5 s, it let the game's own respawn go ahead but then
  held it back again straight away, every frame, so you stayed dead until you
  restarted the game (it often happened right after joining). The respawn now
  goes ahead.
- While you lay dead, people near you no longer die "by your hand": a dead
  player's game counted every NPC near them as killed by them, and the host's
  NPCs died too.
- Invisible enemies for guests: your own game's fights (a gang hideout, a
  random encounter, enRage's grudges) no longer go on hidden next to you in the
  host's world. enRage is switched off while you're a guest (it runs on the
  host) and comes back 30 s after you host or leave. People from your own game
  who fight you or are hostile to you are removed; the rest stay hidden.

## 0.9.0-beta.8.4.7 (beta, 31 Oct 2026) - protocol 13
- The switch to the mod's own loader finishes in one start for players who
  still had an older RDR2Coop.asi in the game folder: the game had that file
  open, so it couldn't be replaced and the switch needed a second start. The
  old file is now renamed (RDR2Coop.asi.old-...) and the new one put in place.

## 0.9.0-beta.8.4.6 (beta, 31 Oct 2026) - protocol 13
- Everyone runs the mod's own loader now: the old ScriptHookRDR2DotNet version
  switches itself over the first time it starts, then asks you to restart the
  game. Your settings stay, and enRage 0.9.6 keeps working with co-op.
- How the switch works: it downloads this version's loader (signed by the
  mod), puts RDR2Coop.asi and the RDR2Coop folder in the game folder, moves the
  old scripts\RDR2Coop.dll into RDR2Coop\backup and switches
  ScriptHookRDR2DotNet off (ScriptHookRDRDotNet.asi.off). The installers do the
  same for everyone, enRage hosts included, and no longer delete your save
  backups in RDR2Coop\backup when they update.
- A partner's wagon stays with them: its copy in your game is held within
  about a metre, one stuck behind something jumps back into place after a
  second (one fell 50 m behind on screen before), and a new copy appears on the
  ground, not in the air.
- A copied wagon keeps its horses (a guest saw the host's wagon drive along
  with no team).
- Guests in the host's story: when the game asks whether to bring back your
  money, horse and items from the last session, joining waits for your answer.
  Answering after you had joined brought back nothing. Your own story is also
  saved before you go back into the host's.
- The co-op menu no longer stops with "index out of range" when the server
  list refreshes while it's open.
- Closing the mod or pressing Insert no longer shows "Co-op error: The script
  was aborted".

## 0.9.0-beta.8.4.5 (beta, 30 Oct 2026) - protocol 13
- Riding double works with your mount key: you were thrown off a partner's
  horse within a second, because the key that sat you behind them is also the
  game's dismount on a horse.
- Guests in the host's camp no longer see every camp member twice (your own
  camp's people came back each time they started a new chore).
- No more duplicate trains: the host sends a train once all its carriages have
  loaded, and a guest's game removes an old copy's carriages with it.
- Seated people and partners at a piano no longer float in mid-air: where your
  game has no seat at that spot, they stand on the ground.
- After the game kills you outright and the mod brings you back, Esc and the
  map stay usable (needs testing).

## 0.9.0-beta.8.4.4 (beta, 30 Oct 2026) - protocol 13
- What a guest buys in the host's story comes home: every 2 minutes the mod
  keeps the guest's own money, horse and items, and autosaves the guest's own
  story on the way back. If the game crashed in the host's story, the next
  start asks (Y/N) whether to bring back what you had there.
- Party down: if nobody revives you in 3 minutes, you bleed out and the game's
  own death goes ahead (respawn, mission fail, bounty as usual). Before,
  lawmen who kept shooting at a downed player meant you stayed down for good.
  The "you're down" message counts down.
- Party down: after the game kills you outright and the mod brings you back,
  Esc, the map and the minimap no longer stay dead (needs testing).
- The co-op menu's text can use the plain font: set GameFont=False under
  [Visuals] in RDR2Coop.ini if the menu shows no text (a translation mod that
  replaces the game's fonts).
- A partner's boat floats on your water, not metres in the air, and a boat a
  guest drives follows the host's own water level in the host's game.
- F10 twice: every version offers the other ones (stable, the fixes beta, the
  beta), each with a line on what it is.

## 0.9.0-beta.8.4.3 (beta, 30 Oct 2026) - protocol 13
- enRage saves its world again: with the mod's own loader every enRage save
  failed ("Could not load file or assembly 'System.Security.Permissions'" in
  enRage's log), so its nemeses, grudges and history started over each time
  the game started. The loader now carries that library. Install the zip
  (the RDR2Coop folder): the in-game update only swaps the mod file.
- enRage 0.9.6 works with co-op (co-op patch 0.5.0, built in: put the official
  enRage 0.9.6 files in scripts\ as its own instructions say). enRage 0.9.5.2
  now runs without the co-op link: update enRage to 0.9.6.
- Party down: a host brought back from a death no longer sits behind the
  game's black respawn screen after being revived, and a guest is no longer
  told "the host is in a cutscene" and blocked from reviving them.

## 0.9.0-beta.8.4.2 (beta, 30 Oct 2026) - protocol 13
- Riding double holds at speed: the game threw the passenger off at a canter
  or in a turn; now you stay on until your partner gets off, and you still
  come off, tumbling, if their horse goes down or they're thrown.
- Partners' weapons show: their stand-in often stayed empty-handed with some
  weapons (the Cattleman, the M1899, the lasso); the mod now checks the weapon
  is really in its hand and tries again until it is.
- Guests in the host's story: if your connection drops, you stay in the
  host's story for 30 s (your saves stay protected) and catch up when it's
  back, instead of going to your own story and straight back in.
- Guests in the host's story: if the game or the mod restarted while you were
  being taken back to your own story, it now always finishes the job. Before,
  a guest could be left in the host's story with saving unprotected.
- When the host's story can't start because your save folder wasn't found,
  the log now says why.

## 0.9.0-beta.8.4.1 (beta, 29 Oct 2026) - protocol 13
- Switch between stable and the beta from the co-op menu: F10 twice > More >
  "Switch to stable 0.7.64" (on a beta) or "Try the beta" (on stable 0.7.64
  and later). It downloads that version's mod file, checks it's signed by the
  mod, and puts it in place; press Insert to load it. Your settings stay. Not
  offered while you're a guest in the host's story. Some beta features also
  need the beta's own download (the zip) the first time.
- Riding double: sitting behind a partner on their horse no longer throws you
  off after a second or two. Your game used to give their horse orders
  directly while you sat on it; it now steers their stand-in in the saddle, as
  the game does with a gang member and a passenger.
- Guests in the host's story: the camp's horses near a guest are hidden (the
  host's show instead) rather than removed, which the camp put straight back
  every second.

## 0.9.0-beta.8.4 (beta, 29 Oct 2026) - protocol 13
- Guests play in the host's story: about 8 seconds after a guest joins, the
  guest's game switches to the host's story (camp, missions, progress) with
  no Load Game, and keeps the guest's own character, money, clothes and
  horse. The host's changes follow live while you play. Your own saves are
  backed up first (RDR2Coop\backup) and guarded: anything the game saves
  while you're in the host's story is moved aside and your own save put back,
  and your own story comes back when you leave. New, so back up your saves
  (Documents\Rockstar Games\Red Dead Redemption 2\Profiles) before trying
  it. [Gameplay] HostWorld=No turns it off.
- Bubbles (new, off by default, please test): each game keeps running the
  world round its own player, and players near each other see each other's
  people, horses, wagons and trains alongside their own; nothing a guest is
  doing is wiped when the host rides up. Where two players' worlds overlap
  there's one crowd, one set of trains and one of each gang member (the
  host's). In the host's story missions guests near the host see the host's
  world only, as before. Every player needs [Gameplay] Bubbles=Yes, or the
  old shared area is used.
- Guests and horses: a horse from the host's world that a guest gets on is
  now the guest's to ride (it used to snap back to where it stood in the
  host's game), and a guest's own horse is no longer cleared away.
- Story missions know who's who: the mod reads each mission's own cast (story
  missions, stranger missions and random encounters) for its allies and
  enemies instead of guessing, and sends the mission's key people first.
- A simpler RDR2Coop.ini: it now says up front that you only need to set your
  Name and that the co-op menu (F10 twice, Games tab) joins and hosts games
  and fills in the connection settings for you. The rest is grouped
  (connection, hosting, extras) and the old [Games] section is gone. Existing
  ini files keep working as they are.
- A game's name typed into Server= (instead of the host's address) no longer
  switches co-op off: the mod looks for a game with that name and joins it with
  your Password, or tells you on screen to pick one in the Games tab.
- Story cutscenes for guests: in a mission party, when the host's game plays a
  story cutscene, each guest close by now watches the same cutscene in their
  own game instead of a black screen. The host's character is played by the
  host's stand-in and the people, horses and wagons by the copies a guest
  already sees; anyone the scene needs that the host's game doesn't share, the
  scene brings itself. It keeps time with the host's (it plays a little faster
  or slower to catch up). If a cutscene won't play in a guest's game, the
  black screen is back for that one. [Gameplay] Cutscenes=No turns it off.
- The co-op menu (F10 twice) in the game's own pause-menu style: the game's
  fonts and ink-brush panel, tabs at the top right switched with Q and E
  (Session, Games, More), the list on the left and what the chosen row does
  on the right, and the keys along the bottom. On an ultrawide screen it
  keeps to the middle instead of stretching across it. The party list hides
  while the menu is open.
- The mod's own card and dice tables, contests and scoreboard are gone from
  the menu: playing together is moving to the game's own mini-games, starting
  with its poker ("Take a seat at the host's poker table"). The partner
  actions (emote, ping, give money, watch a partner) are under Session.
- Mission recordings, to make story missions sync properly: with beta logs
  on, while a story mission runs in your game, the mod records how the
  mission's own script memory changes (which values are people, vehicles or
  map markers, who dies and who killed them, cutscenes and checkpoints) to
  scripts\RDR2Coop.missions.log, which goes up with your other beta logs.
  Game state only: nothing about you or your PC. It only reads, never writes,
  and needs the mod's own loader (the main download, not the
  ScriptHookRDR2DotNet build). [Testing] RecordMissions=No switches it off.
  Needs the new RDR2Coop.asi from the zip (the one-press update keeps the old
  loader, which can't do it: the log says so).
- NPCs a partner kills die in the host's game too, again. A partner who
  killed someone outright (fists, a finishing move, a big hit) told the host's
  game, but the host threw that message away since beta.8 (it looked like too
  much damage to be real), so the person lived on there, and on the partner's
  screen dropped, vanished and came back (the log scan: 47 times in one of Big
  Kitty's fights; "my friend kills them and they fall off the map"). Hits over
  1000 damage now count as 1000 instead of being dropped.
- In a story mission, the host's allies can't be hurt on partners' screens.
  The host's game ignores partners' hits on its allies (hurting one fails the
  mission), so on a partner's screen they only died and came back. The host
  now marks them, and partners' copies of them can't be hurt (as the host's
  own horse already was); they can be again if they turn on the players.
- A copy that dies on a partner's screen but lives in the host's game gets
  back up where it fell instead of vanishing and coming back somewhere else.
  The host's game decides who dies.
- First version (being tested): a partner plays at the game's OWN poker. The
  host sits at one of the story's poker tables the usual way (hold E). A
  partner within 10 m picks "Take a seat at <host>'s poker table" in the
  co-op menu and plays one of the card players' seats: the host's game gives
  them that seat's cards, and their moves replace the card player's (the
  game deals and plays everything else as usual). The partner sees their two
  cards, the stacks, the board and their moves; they play the seat's table
  chips, not their own money; 40 s without a move, or getting up on their
  turn, folds. Both players need this version. For testing:
  [Testing] PokerTrace=Yes records the game's poker to
  scripts\RDR2Coop.poker.log, and [Keys] PokerForceFold= makes the next card
  player to act fold.
- Loading a save no longer switches co-op off until the game restarts: the
  game restarts its scripts on a load, and the loader tried to start .NET a
  second time ("hostfxr_initialize_for_runtime_config failed: 0x1", "loader
  idle"), so F10, Insert and every co-op key stopped. It now starts .NET once
  and only starts the mod again. (In every 0.9.0 beta so far.)
- Insert no longer makes enRage warn "two copies of enRage" (pointing at
  System.Private.CoreLib.dll): the loader kept the old scripts in memory after
  unloading them, so enRage saw its own last copy. Insert now waits until
  they're gone before loading the scripts again (the loader log says whether
  they went).
- Poker at the game's own poker tables, together (first version, being
  tested): stand at one of the story's poker tables, open the co-op menu (F10
  twice) > Play cards or dice here > "Poker at this table". Partners within
  10 m join from their co-op menu as for any mod table. Everyone sits in the
  table's real chairs (the table's own card player moves out of a chair one of
  you takes), the cards on the table are the game's card models (the town's
  own deck), with face-down cards in front of everyone still in and the
  cards turned up at a showdown, and your own two cards show at the bottom of
  the screen with the game's card faces. The hand itself is the mod's poker,
  dealt by whoever opened the table (as on the mod's other tables): the
  game's own poker isn't started. The table's card players play too: the
  ones still in their chairs are your opponents (Card player 1, 2... in the
  panel; the host's game plays them), so you can play alone or with partners.
  A card player in a chair one of you takes stands up and walks off, and the
  game's own cards and chips on that table are hidden while yours are dealt.
  Money won from or lost to them is real, as at the game's own tables. Up to
  6 at a table (4 players at most).
- A new look for the co-op menu (F10 twice): a header with the version and
  who's in the session, the rows grouped under Session, Play together, More
  and Games, a bar on the chosen row, servers in columns (players, where, or
  why one can't be joined), and the keys along the bottom. Same keys and rows
  as before; the password and search screens match.
- Partners' dives show: diving into water, the sprinting dive and diving out
  of the way of a horse, wagon or train. The diver's game sends the dive and
  their stand-in makes it (a leap into the water or forward; dives away from
  the nearest wagon or horse), and a dive into water no longer makes the
  stand-in go limp mid-fall. Both players need this version. For testing, each
  log says once what the game called your first dive of each kind, and
  whether a partner's stand-in really made it.
- An enRage version the co-op patch doesn't fit is now said on screen once,
  20 s after the game starts ("enRage 0.9.5.3 isn't supported by the co-op
  patch yet (it needs enRage 0.9.5.2)"), not only in the log.

## 0.9.0-beta.8.1 (beta, 26 Oct 2026) - protocol 13
- Partners wear their own clothes again. Since 0.7.3 a partner always showed
  in the default outfit: a timer that limits how often clothes are rebuilt
  started at a value that never counted as "long enough ago", so their look
  was received but never put on (Buck's question; no "look applied" line in
  any player's log since 0.7.3).
- enRage with the co-op patch needs no installer any more: the patch comes
  with the mod (RDR2Coop\enrage-coop-patch) and the mod's loader applies it in
  memory when it starts the official enRage 0.9.5.2 from scripts\, leaving
  your enRage file as it is (and sets enRage's PauseWorld=False, as the
  installers did). A copy the installer already patched runs as it is;
  another enRage version runs without the co-op link and the log says why.
  enRage itself now runs in the mod's loader (tried in game, loads cleanly);
  its co-op link with partners isn't tested yet. Keep ScriptHookRDR2DotNet
  (ScriptHookRDRDotNet.asi) out of the game folder, or it runs enRage instead. This
  part comes with the zip, not the one-press update (a new loader and the
  RDR2Coop\enrage-coop-patch folder).
- The bundled .NET runtime no longer carries createdump.exe (it only writes
  crash dumps on request; Nexus quarantined uploads with it).
- People who stayed invisible for guests in busy towns (Valentine's
  townsfolk in players' logs) appear again: when the game refuses to make a
  copy, its model is tried again 5 s later instead of being given up for the
  session (a model slow to load gets another try a minute later). The log says
  how many people the game holds when it refuses.
- The hiding of a guest's own camp and side-quest people (beta.8) skips
  everything the mod made itself: copied wagons' drivers, carried bodies and
  pelts, partners' waiting horses and far ambushes no longer go invisible.
- Party down: everyone in a session can go down now, the host too, instead of
  dying. If the game kills a player anyway (a one-shot kill, a fall, fire) while
  a partner could still revive them, its respawn and death camera are held back
  and they're brought back where they fell, down. Only when every player is
  down does the game's own death happen (a story mission fails, the game
  respawns you). A death screen no longer counts as a cutscene, so partners
  don't get the black "in a cutscene" screen for it. If bringing a player back
  doesn't work within 5 s, the game's respawn goes ahead (nobody gets stuck).
  New in this beta and not yet tried with partners.

## 0.9.0-beta.8-r2 (Nexus repack of 0.9.0-beta.8) - protocol 13
- The same mod as 0.9.0-beta.8. The bundled .NET runtime no longer carries
  createdump.exe, a Microsoft helper that only writes crash dumps when asked
  to; the mod never uses it.

## 0.9.0-beta.8 (beta, 26 Oct 2026) - protocol 13
- A downed player no longer gets up by themselves when the host's cutscene
  ends (#10): the 10 s "fight's over" timer is paused while the host is in a
  cutscene or loading, and a downed player whose controls get handed back
  (the mission party after a cutscene) stays down. The log says when the
  timer pauses and resumes.
- An NPC a guest kills outright (a punch, a finishing move) dies in the host's
  game too, instead of getting back up (#9). The body stays down for up to 3 s
  while the host's game catches up. Knockouts aren't passed on yet; the log
  notes each one, for testing.
- Guests' shots count on mission enemies in the host's story missions (#8):
  only hits on allies (friendly NPCs and the host's own group) are dropped
  now, instead of everything not already fighting. The host's log says, once
  per NPC, whether a guest's hit was applied or ignored and why.
- While the host is in a cutscene, mission-party members see a black screen
  that says so ("<host> is in a cutscene - you'll join them when it ends"),
  drawn by the mod: the game's own fade hid the old subtitle (#23).
- Double NPCs at camp (#4, Hypnos and Shatter): a guest's game kept the people
  its own scripts made (the camp's gang, side quests' strangers) while also
  showing the host's copies of them, so everyone appeared twice from the moment
  a guest joined at camp. They're now hidden while the guest shows the host's
  world and come back when it stops ([Gameplay] OwnMissionsAsGuest=Yes keeps
  them); the log says how many.
- Beta logs that never arrived: a player who switched them on by typing
  SendLogs=Yes into RDR2Coop.ini had no install id, and the log store refused
  every upload (the store now accepts those too). The mod now makes the id
  whenever logs are on, and F10 shows whether they go out ("beta logs: on, last
  sent 3 min ago" or "on, but sending failed: ...").
- Double NPCs for guests (#4), two causes found in players' beta logs: a guest
  whose own save is already in a story mission (chapter 1 runs as one long
  mission) now gets a warning every 30 s to load a save outside a mission and
  rejoin; and every switch of a guest's game to its own world now says why in
  the log (host too far, host silent, an activity), for the short switches
  seen in Lothos's log.
- A ListServer= setting that isn't a web address (an IP address, "Yes") no
  longer breaks the online list with "Invalid URI": the mod uses its own list
  and says why in the log. ListServer is the room list, not your server.
- enRage runs on the mod's own loader (no ScriptHookRDR2DotNet needed): when
  ScriptHookRDRDotNet.asi isn't installed, the loader runs ScriptHookRDR2DotNet
  scripts from scripts\ itself, through two stand-in DLLs in RDR2Coop\ that
  point their types at the mod's API, plus Microsoft's event log library. The
  co-op link to enRage works again, since both now share one runtime. Checked
  offline: every method of enRage 0.9.5.2, official and with the co-op patch,
  compiles against it; not yet tried in game. Comes with the zip, not the
  one-press update (new files in RDR2Coop\).

## 0.9.0-beta.7 (beta, 25 Oct 2026) - protocol 13
- The server's join line names each player's mod version and build ("mod
  0.9.0-beta.7 net48"), so a session's logs show who ran what (older mods show
  as "older than 0.9.0-beta.7"). A guest whose game build doesn't match the
  script globals is told in its log that its own missions can't be blocked
  (bug #4: two sets of mission NPCs).
- A room that can't be listed online says why in plain words instead of the
  list server's raw reply, and a host whose provider shares their internet
  address (CGNAT) isn't announced at all: nobody could join it. Both point to
  the free dedicated servers in the Discord's #find-a-partner.

## 0.9.0-beta.6 (beta, 25 Oct 2026) - protocol 13
- Betas can send your co-op logs to the developer automatically, so bugs get
  looked at without a report: asked once in game (Y/N, 90 s), kept in
  [Testing] SendLogs= in RDR2Coop.ini, nothing is sent on No or without an
  answer. On Yes the end of scripts\RDR2Coop.log (and the loader's and host's
  logs) goes up a minute after the start, every 10 minutes, after an error and
  when the mod stops; addresses, server names and user folders are blanked
  first, player names stay. RDR2Coop.log says what was sent and when. The
  co-op menu has the same switch ("Beta logs: ...").
- Partners' aiming shows with whatever gun their stand-in is holding: after a
  weapon change the game can keep the previous gun in hand for a while, and
  the aim pose was refused until the two matched (xCappO's log).

## 0.9.0-beta.5 (beta, 25 Oct 2026) - protocol 13
- Partners' aiming shows again when they aim from the saddle or a wagon seat:
  the game reported their own horse or wagon as the thing aimed at, so the aim
  point sat on themselves and the other games refused it. The camera's line of
  sight is used then.
- A host in a cutscene or a loading fade keeps running the shared area for up
  to 3 minutes instead of 20 s: before, their guests' games switched to their
  own world during every mission cutscene and back after, which doubled the
  NPCs and made animals vanish and reappear (Kaz and xCappO's report).

## 0.9.0-beta.4 (beta, 25 Oct 2026) - protocol 13
- More diagnostics: when a partner's aim pose isn't shown, the log says why,
  once per weapon.

## 0.9.0-beta.3 (beta, 25 Oct 2026) - protocol 13
- Diagnostics in scripts\RDR2Coop.log for a report that a partner's aiming or
  hits don't show: what weapon each partner sends and when they aim, whether
  their stand-in got the weapon, hits sent and received, and copies that died
  in your game but not in the owner's.

## 0.9.0-beta.2 (beta, 25 Oct 2026) - protocol 13
- Everything from 0.8.0-beta.2.8 and 2.9 (joining online servers from the list
  fixed, no more T-posing partners) is in this build too.
- No .NET to install any more: the mod now loads itself (RDR2Coop.asi + an RDR2Coop
  folder with its own .NET 9) and needs only ScriptHookRDR2. On Linux/Proton the .NET
  Framework 4.8 step is gone. Unpack, run the installer (or copy the two items into
  the game folder) and play. Had the mod before? Delete scripts\RDR2Coop.dll: the
  installers do it; settings in scripts\RDR2Coop.ini are kept.
- enRage hosts keep the ScriptHookRDR2DotNet version (new optional download
  RDR2-Coop-ScriptHookDotNet-<version>.zip): the enRage link only works there for
  now. Only one version may be installed; with both, only the ScriptHookRDR2DotNet
  one runs and scripts\RDR2Coop.Core.log says so.
- The in-game update keeps working on both versions (press Insert to load it, as
  before); a change to the loader or the bundled .NET will say to download the zip
  again. The mod's logs are scripts\RDR2Coop.Host.log, RDR2Coop.Core.log and
  RDR2Coop.log.

## 0.8.0-beta.2.9 (beta, 25 Oct 2026) - protocol 13
- Partners' stand-ins no longer freeze in a T-pose (the 0.7.3 fix): with some
  outfits the game lists the clothes in a changing order, so the look was
  re-sent and the stand-in's clothes rebuilt every 2 s, which resets its pose.

## 0.8.0-beta.2.8 (beta, 25 Oct 2026) - protocol 13
- Joining a server from the online list works again: since beta.2.5, Enter on
  a listed server (dedicated ones included) opened the scoreboard instead of
  asking for the password. Servers found on your own network were fine.

## 0.8.0-beta.2.7 (beta, 25 Oct 2026) - protocol 13
- A guest's own story missions no longer start: standing at a mission marker as
  a guest (which the mission party does to you) used to start your own copy of
  the host's mission on top of theirs, so you saw two of every mission NPC.
  Only the host's story is the shared one; [Gameplay] OwnMissionsAsGuest=Yes
  brings a guest's own missions back.
- The mission party is now really on by default: the host's game starts it as
  soon as a second player is on the server, so nobody has to start one for a
  mission or a legendary animal (beta.2.6 still needed the host to start it, or
  a cutscene). The co-op menu row is now a switch: "Mission party: on (switch
  off)" / "off (switch on)". Money the host makes is shared with members only
  during a story mission (free-roam cash stays the host's).

## 0.8.0-beta.2.6 (beta, 25 Oct 2026) - protocol 13
- Mission party by default: when the host starts a mission (or a party from the
  co-op menu) everyone is in, no Y to press. Members close to the host follow
  as before (faded out for the host's cutscenes, put next to the host after).
  A member far from the host is asked before being moved: "going to <host> in
  30 s", N stays put for 5 minutes, Y goes at once, no answer goes after 30 s.
- You share the host's world (their people and animals) from 200 m instead of
  150 m, and keep it until 300 m instead of 250 m. Note the game itself only
  loads the world a few hundred metres around each player, so sharing can't
  reach much further than this: stay together for shared encounters.

## 0.8.0-beta.2.5 (beta, 25 Oct 2026) - protocol 13
- Groundwork for playing together: the co-op menu takes rows from features, a pick-list and a
  number prompt for them, the mod's cash helper, session stats, and switches in [Games].
- The co-op menu has a "Support the mod" row: every tip goes to the Wildlife Conservation Society.
- Scoreboard (co-op menu > Scoreboard, or a key: [Keys] Scoreboard=): everyone's kills (people/animals),
  times down, revives, money won and lost at the mod's tables and contest wins, top right under
  the party list. The game that runs an area counts the kills in it, so what you shoot in a
  partner's world counts for you. [Convenience] Scoreboard=No turns it off.
- Horse races (co-op menu > Start a contest > Race): the player who starts one sets a map waypoint as the
  finish and picks whether it's on horseback only; everyone within 60 m of them is in, a 10-second countdown,
  GO, and the first to the finish (within 15 m of it) wins. The finish is on your map and marked in the world;
  the standings top right show who's in with their times and how far the rest have to go. The race ends when
  everyone's in, a minute after the first finisher, or after 10 minutes; the winner is named for 15 seconds,
  and wins count on the scoreboard. Anyone can quit a race from the co-op menu: they come off everyone's
  standings and the race goes on without them (the starter calls it off for everyone). The starter's game
  only lets in partners it sees nearby, and a contest that goes wrong is called off for everyone rather
  than getting in the way of co-op. Partners need 0.8.0-beta.2.5 too; [Games] Race=No turns it off.
- Hunting contests (co-op menu > Start a contest > Hunting): the starter picks 3, 5 or 10 minutes, everyone
  within 60 m of them is in, and after the countdown whoever gets the most points for the animals they kill wins.
  The bigger the animal, the more: 1 for small game and birds, 2 for foxes, coyotes, turkeys and birds of prey, 3
  for deer and wolves, 5 for elk, cougars, panthers, black bears and alligators, 8 for grizzlies, bison and moose,
  15 for the legendary boar, bison and bull gator and the lion. Horses, dogs, cats, farm animals and people never
  count. Each kill pops up with its points; the standings top right show the time left and everyone's points, and
  at the end the winner and the biggest animal of the hunt are named for 15 seconds. What you shoot in a partner's
  world counts for you as on the scoreboard. Partners need 0.8.0-beta.2.5 too; [Games] Hunting=No turns it off.
- Watch a partner while you're down or dead: press F9 (or F10 twice > Watch <name>) and the camera
  follows them from behind, F9 again for the next partner, Esc to stop; you're back in your own view
  when you get up or respawn. Only partners close enough to see (their character is in your world) can
  be watched; not during story cutscenes or missions. Partners don't need 0.8.0-beta.2.5 for this;
  [Convenience] Spectate=No turns it off (F9 then teleports as before).
- Pings (co-op menu > Ping where I'm looking, or a key: [Keys] Ping=): marks the spot you look at, up to
  200 m away, for everyone: a marker on their map and a tall blue beam on the spot for 12 seconds, with
  "Arthur: look here (120 m)" and a short sound. You see your own in gold. One ping every 2 seconds, none
  during a story mission or at a card table. Partners need 0.8.0-beta.2.5 too; [Convenience] Ping=No turns it off.
- Give money (co-op menu > Give money to a partner): pick who, type how many dollars ($10,000 at most, and never
  more than you have), and it goes from your cash to theirs. If their game doesn't take it within 10 seconds
  (they left, are in a story mission or at a table, or are on an older version) it comes back to you; your game
  sends it again every 2 seconds meanwhile, so a lost packet doesn't send it back. Money a partner gives the host
  of a mission party isn't shared out as mission money, and gifts don't count as winnings on the scoreboard.
  [Convenience] GiveMoney=No turns it off.
- Emotes (co-op menu > Emote, or a key: [Keys] EmoteMenu=): wave, tip your hat, point, come here, clap,
  laugh, nod yes or wave it off, and your partners see your character do it. They're the game's own
  gestures, on the upper body, so you can keep walking or riding while you do one. Not in a cutscene or
  story mission, at a card table, while down or in a wagon. Partners need 0.8.0-beta.2.5 too; [Convenience]
  EmoteMenu=No turns it off.
- Card and dice tables to play against each other: co-op menu > "Play cards or dice here", pick the game and the
  stakes ($0.50 to $25), and the table opens where you stand. Partners within 10 m get "Join <name>'s <game> table"
  in their co-op menu; up to four sit down on the ground and the hands deal themselves. To each hand you bring up to
  50 times the stakes from your own cash (short of the stakes, you sit that hand out); when it's your move a list
  of moves opens by itself (Esc hides it, the co-op menu's "Your move at the table" brings it back, and after 45
  seconds the table moves for you). What you win or lose is paid in cash when each hand ends and counts on the
  scoreboard. "Leave the table" gets you up; so does walking more than 15 m off, going down or starting a
  mission, or sitting down at one of the game's own tables. Getting up mid-hand forfeits it (you still pay what
  you'd put in, however long the rest of the hand takes); if the player who opened the table gets up, it closes
  and they forfeit too: a hand that's then decided (one player left, or the house's hand at blackjack) is paid,
  any other hand being played is off. While you sit, co-op leaves you be as at the game's own tables (no mission
  party fades, F9 waits). Everyone at the table needs 0.8.0-beta.2.5; each game has its switch in [Games], and
  HighCard=Yes there adds a sample game to try it with.
- Liar's dice, the game from the first Red Dead, at the mod's tables (co-op menu > Play cards or dice here >
  Liar's dice): 2 to 4 players, five dice each that only you can see; the panel shows how many everyone has left.
  In turn you bid how many dice on the whole table show a face ("4 fives"), each bid higher than the last (more
  dice, or the same number of a higher face); ones are wild and count for any face, except when ones are bid.
  Instead of raising you can call "Liar!" (if the bid was too high the bidder loses a die, if not you do) or
  "Spot on" (if it's exactly right everyone else loses a die, if not you do). Then everyone's dice are shown,
  fresh ones are rolled and the loser starts the next round (the caller, after a right Spot on). Everyone puts
  the stakes in at the start and the last player with dice takes the pot; getting up mid-game loses you your dice
  and your stake. Your move's list offers the sensible bids (never ones: with nothing to make up for it, a bid on
  ones is the worst at its count), Liar! and Spot on; after 45 seconds the table makes the smallest raise for
  you. Everyone at the table needs 0.8.0-beta.2.5; [Games] Dice=No turns it off.
- Shooting contests (co-op menu > Start a contest > Shooting): pick 10 or 20 bottles and 30 or 60 seconds, and
  at GO a row of bottles stands on the ground 12 to 18 m ahead of where the starter stood, in the same places for
  everyone within 60 m of them. Everyone shoots their own bottles: each game stands its own, so you only see
  yours, and your partners' characters seem to shoot at nothing (they're breaking the bottles in their game).
  The standings top right show how many each of you has broken and the time left; the most bottles wins, a tie
  goes to whoever got there first, it ends at the time or once everyone has broken all of theirs, and wins
  count on the scoreboard. A story mission or cutscene takes your bottles away (what you broke still counts).
  Partners need 0.8.0-beta.2.5 too; [Games] Shooting=No turns it off.
- Dominoes at the mod's tables (co-op menu > Play cards or dice here > Dominoes): All Fives for 2 to 4 players
  with a double-six set, 7 tiles each for two and 5 each for three or four. Match an open end; the first double
  laid is the spinner, and once both its sides have tiles its top and bottom take them too. Whenever the open
  ends add up to a multiple of 5 you score that many; with nothing to play you draw from the boneyard, and pass
  once it's empty. Playing your last tile scores the others' pips (rounded to the nearest 5); when nobody can
  play, the fewest pips scores the difference. The first to 100 wins the stakes from each of the others. Only you
  see your tiles, each move in the list says what it scores, and after 45 seconds the table plays for you.
  Getting up mid-game forfeits it (with two players the other wins at once). [Games] Dominoes=No turns it off.
- Quick-draw duels (co-op menu > Start a contest > Duel): pick a partner standing within 20 m of you. After the
  countdown you both get "Holster and face <name>" and, three to five seconds later (a different wait each time),
  "DRAW!" with a short sound; until then neither of you can aim or fire. The first to put a shot into the
  other wins: each game times its own shot from its own DRAW, so a slow connection favours nobody. Fire too soon
  and you lose; nobody hits within 30 seconds and it's a draw. "DUEL vs <name>" top right says how it's going and
  who won (and how fast), the loser is knocked off their feet, and wins count on the scoreboard. Anyone else
  nearby just watches. Both of you need 0.8.0-beta.2.5; [Games] Duel=No turns it off.
- Blackjack at the mod's tables (co-op menu > Play cards or dice here > Blackjack): the player who opens the
  table deals and is the house (a round waits while they're short of the stakes). Each round everyone else bets
  1, 2 or 5 times the stakes or sits it out, then in turn hits, stands or doubles down (twice the bet, one more
  card); the dealer draws to 17 and stands on every 17, soft ones too, and a dealer's blackjack ends the round at
  once. Blackjack pays 3 to 2, a win pays even money and a tie gives your bet back. The house wins your losses
  and pays your wins from its own cash, but it never loses more than 10 times the stakes per player in a round
  (nor more than the cash it brought): past that every win is cut by the same share, and the table's panel says
  so. No splitting or insurance in this version. Get up mid-round and your hand stands: a losing hand still pays,
  a winning one gives your bet back. If the house gets up, everyone's hand stands and the dealer's plays out,
  paid as usual. Everyone at the table needs 0.8.0-beta.2.5; [Games] Blackjack=No turns it off.
- Poker at the mod's tables: Texas hold 'em against each other, 2 to 4 players. Pick Poker under "Play cards or
  dice here": the stakes are the big blind and the small blind is half of it; the dealer button moves round the
  table each hand. Each hand you bring up to 50 big blinds of your cash, and you can't lose more than that. On your
  move: check or call, raise (the smallest raise, twice that, the pot, or all in) or fold; after 45 seconds the
  table checks for you, or folds if there's a bet to call. All-ins get side pots, so you only win what you could
  cover, and at the showdown everyone still in shows their cards and the best five of seven wins; the panel names
  the winning hand. Only you see your own cards. Cards are written as two letters, rank then suit (As is the ace of
  spades, Td the ten of diamonds). Getting up mid-hand folds your hand (what you put
  in stays in the pot). Everyone at the table needs 0.8.0-beta.2.5; [Games] Poker=No turns it off.

## 0.8.0-beta.2 (beta, 25 Oct 2026) - protocol 13
- Betas now update in-game to the next beta (F10 twice > Update), and to the
  full 0.8.0 when it's out. 0.8.0-beta.1 can't see betas, so this one is a
  one-time manual install.
- Pausing no longer breaks the session. While the pause menu (or alt-tab, or a
  loading screen) was open the game couldn't tell the server it was still
  there, so after 10 s the server dropped you: the host lost the host role for
  good and their game then showed the partner's people on top of their own ("two
  of each NPC"), with the story, clock and weather now the partner's. Now the
  mod keeps your seat for as long as your game is running, frozen or not (a
  game that has hung keeps it too, until you close it): nobody is dropped or
  demoted, your partners just see you (and your NPCs, if your game runs the
  area) stand still, and if you stay paused for more than 20 s their games run
  their own surroundings until you're back. Shots and hogties they land on
  your NPCs meanwhile count when you're back; their explosions from that time
  don't go off in your game on resume, and NPC shots at your stand-in don't
  hurt you. If the server really did lose you (a dead connection for more than
  10 s) the mod says so and rejoins cleanly, and the player set up as the host
  (PreferHost=Yes) gets the host role back when they rejoin within two minutes,
  unless the player who stood in prefers hosting too (dedicated servers need
  this version's relay.py for that). NPC copies the mod lost track of are
  removed within a second. A partner still on 0.7.x is still dropped by the
  server when they pause.
- When the player whose game runs the area gets off their horse (their own or
  any other they rode), you no longer see that horse twice (their stand-in's
  horse waiting where they got off, and a copy of the real one): the waiting
  horse stands for it (new in 0.8.0-beta.1).

## 0.8.0-beta.1 (beta, 24 Oct 2026) - protocol 13
- "No UPnP router" should be rarer: the mod now asks for the router on every
  network adapter (a VPN or virtual adapter could swallow the question before),
  asks the router directly too, and asks twice. RDR2Coop.log says what answered.
- You see what your partners carry: a body or a hogtied person over their
  shoulder, a carcass or a pelt on their shoulder, and what's on their horse,
  ridden or waiting for them (the biggest thing, when it carries several). It's
  only a copy, for show (nothing to loot or skin), and a hogtied person shows as
  a limp body. Both of you need 0.8.0; [Visuals] Carrying=No in RDR2Coop.ini
  turns it off.
- Groundwork: players' poses, shots, aim, actions, what they carry and how wet
  or dirty they are travel with their position (older versions skip it), and
  RDR2Coop.ini has a [Visuals], [Gameplay] and [Convenience] switch for each
  new part.
- Your partners' clothes get wet when they've been in the water and muddy as
  they get dirty (clean again after a bath), and their character sits on
  benches and chairs, leans on rails, sits or kneels at the campfire and lies
  on a bedroll when they do, getting up when they do. Wear= and Emotes= in
  [Visuals] turn these off, both ways.
- The host's story missions are on the guests' maps: between missions, a
  yellow marker named "<host>'s mission" shows where each story mission the
  host can start begins ([Gameplay] Markers; guests on 0.7.x don't see them).
  In a mission party, a guest who gets to one first can call the host over:
  the host sees a prompt and only moves if he presses Y ([Gameplay]
  MissionSteps). The markers inside a
  mission the host is playing can't be shared (each mission keeps them to
  itself), and guests can't talk, open or pick things up for the host. The old
  marker scan ([Testing] ObjectiveScan), which crashed the game, is gone.
- The update check offers a release to players on its beta.
- A party list at the top right of the screen: everyone in the session with
  their health, DOWN when they need reviving, how far away they are and which
  way (N, NE...), and whether they're in a cutscene or far away. It shows for
  a few seconds when you press F10 and when someone joins, leaves or goes down;
  PartyList= under [Keys] in RDR2Coop.ini sets a key that keeps it on. It
  hides during cutscenes, in the pause menu and on the map. Partners on 0.7.x
  show without their health. [Convenience] PartyList=No turns it off.
- A partner's horse waits where they leave it: when they get off, it stays
  standing there (nobody else can ride it, and it doesn't kick), and when they
  come back they get on that same horse. It goes when they ride another horse,
  after 10 minutes unridden, or when they leave or ride out of range.
  Horses=No under [Visuals] in RDR2Coop.ini turns it off.
- Partners' names show over their heads when they're on screen within 40 m,
  smaller the further away they are; not during cutscenes or while the screen
  is black. Names=No under [Visuals] turns them off.
- Your partners' characters crouch when they crouch, jump when they jump,
  climb and vault after them (or are put up beside them if they can't
  follow), swim after them instead of drowning, and go limp when they're
  knocked over or fall a long way. Partners on older versions don't send
  how they move, so theirs don't crouch or jump. [Visuals] Stance=No in
  RDR2Coop.ini turns it off.
- Shared waypoints: set a waypoint on your map and your partners see it on
  theirs as "<your name>'s waypoint" (it goes when you clear it). The host's
  waypoint is also your GPS route whenever you haven't set one of your own;
  yours always wins. Waypoint=No under [Convenience] in RDR2Coop.ini turns it off.
- Your partners aim and fire in your game: their character raises its gun to
  where they aim (locked on or free aim, standing or walking), and each shot
  they fire shows a muzzle flash with a gunshot. Their shooting hits exactly
  as before; their character in your game only shows it and fires no bullets
  of its own. Partners need 0.8.0 too; [Visuals] Aiming=No turns it off.
- Your dynamite, fire bottles and fire or dynamite arrows go off in your
  partners' games too, not only in yours (explosive rounds should as well: not
  tried yet). Where your partner's game runs the area, the blast is real there:
  its people are hurt or thrown, and they know it was you. Everywhere else it
  is seen and heard. Your partners' explosions never hurt you, your horse or
  another player (the fire a fire bottle leaves still burns, like any fire), and
  in a story mission they don't hurt your allies either. Explosions=No in
  RDR2Coop.ini [Gameplay] turns it off.
- Crimes count for whoever did them ([Gameplay] Law): shoot someone in a
  partner's world and their game doesn't take the blame. If a witness saw you
  kill someone, or shoot or kill a lawman, your own game gives you the wanted
  level and bounty for it, in that region, and the lawmen there who saw it
  come after you. Wounding townsfolk, animals and horses don't count yet, and
  story missions keep their own law.
- Trains: every kind of train in the game now shows up for your partners. The
  mod knew 12 of the game's 85, so handcarts, the Saint Denis trolleys, mine
  carts and the story's own trains (Leviticus Cornwall's, for one) were left
  out; a train that matches none (cars uncoupled) shows as the nearest kind.
  A partner riding in an engine or a handcart sits in it in your game instead
  of running alongside, and if you take the driving seat of a train in a
  partner's world, their train keeps your speed, so everyone sees you drive it
  (not during their story mission; they need 0.8.0 too, or your train and
  theirs part ways). [Gameplay] Trains=No turns this off.
- Text chat: press T, type a message (up to 200 letters) and press Enter, and
  everyone in the session sees it with your name, on the left of the screen,
  for 10 seconds (partners need 0.8.0 too: 0.7.x doesn't show it). One message
  a second; it doesn't open during cutscenes. T is free in story mode
  ([Keys] Chat= picks another key, [Convenience] Chat=No
  turns chat off). Chat is written to RDR2Coop.log too, so it is in the logs
  you send with a bug report.
- Ride double: next to a partner on their horse, press F (the mount button) to sit
  behind them, and dismount to get off; you're also put down when they get off or
  leave. They see you sitting behind them (partners on older versions see you on
  foot beside their horse). RideDouble=No under [Convenience] turns it off;
  RideDouble= under [Keys] gives it a key of its own.
- Doors match where you share a partner's world: when their game locks a door,
  unlocks it or holds it open (a shop shut for the night, a mission door), yours
  does the same, and goes back to how your own game had it once you leave (it
  never locks one as you go). Open a door there, or kick one in, and it opens in
  their game too, except a locked door in their story mission: that one is theirs
  to open. A door never locks you inside a building: it locks once you're out.
  Crates, fences, tables and other things smashed there break in the other
  players' games too. [Gameplay] Doors=No in RDR2Coop.ini turns it off.
- Poker, blackjack, dominoes and five finger fillet work in co-op, in town and
  in camp: while you play, co-op leaves you be. The mission party doesn't fade
  you or bring you over to the host, you don't go down, F9 and the Y/N questions
  wait, the host's enRage sends nobody after you, the table's players stay put,
  and co-op's messages wait until you get up (keys you press still answer). The
  games' own fades no longer fade your partners, and the host's card winnings
  aren't shared as mission money. Partners see you sitting at the table, and F10
  shows "(playing poker)" by your name. MiniGames= in [Gameplay] turns it off.
- Mini-games and activities ([Gameplay] MiniGames): while you fish, play five
  finger fillet (or poker, blackjack, dominoes), do the epilogue chores (milking,
  mucking out, building), take a hotel bath, sit in the barber's chair or watch a
  show, co-op leaves your game alone: it runs the world around you itself (your
  fish and your opponents stay, nobody is cleared away), the mission party
  doesn't fade you out or bring you back to the host, and the host's clock waits
  until you're done (mini-games slow the clock down). Your partners get a line
  saying what you're doing ("Arthur is fishing"). A partner holding a fishing
  rod shows it, but readying a cast doesn't count as aiming and a cast isn't a
  shot. Arm wrestling and horseshoes aren't in story mode.
- The co-op menu's server list has a search: press F, type part of a name and
  Enter, and only matching games show (empty shows them all again).

## 0.7.2 (24 Oct 2026) - protocol 13
- The update check works: it couldn't reach GitHub ("Could not create SSL/TLS
  secure channel" in RDR2Coop.log), because the game's .NET only offers old
  TLS versions (seen under Proton, and possible on Windows); the mod now
  turns on TLS 1.2. 0.7.0 and 0.7.1 can't fetch this update themselves:
  install it the usual way once.
- The update puts the new mod where the old one is (it looked for a scripts
  folder inside the scripts folder: "Could not find a part of the path").

## 0.7.1 (24 Oct 2026) - protocol 13
- Your partners now see the weapon in your hand: draw a revolver, rifle, bow
  or lasso and it shows on your character in their game. Your shooting works
  exactly as before. Players on 0.7.0 or older don't send it, so they still
  look empty-handed.

## 0.7.0 (24 Oct 2026) - protocol 13
- Plays with 0.6.3 to 0.6.6 (same protocol); the time, weather, horse and
  map-marker parts need both players on 0.7.0.
- The mod tells you when a newer version is out, and F10 twice > "Update to x"
  installs it: it downloads that release's mod file, checks it is signed with
  the mod's release key (anything else is refused), and puts it in place;
  Insert or a restart loads it, your settings stay. UpdateCheck=No in
  RDR2Coop.ini turns it off. This version itself is installed the usual way.
- The map shows every partner wherever they are: a marker with their name
  follows them across the map (it was only there within 400 m, where their
  character is in your game).
- Time of day follows the host's game, and so does the weather while you're in
  the host's area (off on your own you keep your region's weather).
- Partners see your own horse as it is: breed, coat, saddle and tack.
- TraceJoins also logs around story cutscenes starting and ending.
- Tested 24 Oct with a fake partner through the prologue and Chapter 2: mission
  party with a member through a cutscene, host switching both ways mid-mission,
  horse look, clock and weather. The mission-marker scan stays off: it crashed
  again when a mission started (markers from the story data are next).

## 0.6.6 (24 Oct 2026) - protocol 13
- Fixed "System.OverflowException: Arithmetic operation resulted in an overflow
  at RDR2.Game.get_IsCutsceneActive()" every tick on Windows (it could work
  once, then fail on the next launch). That ScriptHookRDR2DotNet 2.2.0 check is
  broken (it reads the address of the game's cutscene slot as if it were the
  cutscene); the mod now only uses its own reading of it, which was already
  there. The build refuses the broken check from now on.

## 0.6.5 (24 Oct 2026) - protocol 13
- Works with ScriptHookRDR2DotNet builds made after its 2.2.0 release (they
  still call themselves 2.2.0, but dropped Global.GetInt): the mod was aborted
  on its first tick with "Method not found: 'Int32 RDR2.Global.GetInt()'".
  Every release is now checked against that later version too
  (tools/check-shdn-newer.sh).

## 0.6.4 (24 Oct 2026) - protocol 13
- An error inside the mod no longer gets it stopped by ScriptHookRDR2DotNet
  (which left F10 doing nothing): it is written to scripts/RDR2Coop.log, shown
  on screen, and the mod carries on. If the mod can't start at all, F10 says
  why. The log's first line names the ScriptHookRDR2DotNet version and Windows
  version, so a report says what the player runs.
- README: "If F10 does nothing" (laptop Fn key, the right ScriptHookRDR2DotNet,
  "Aborted script" after Insert or quitting is normal, which logs to send).

## 0.6.3 (23 Oct 2026) - protocol 13
- F10 twice is now the co-op menu: start or end a mission party (host), "Host
  your own game here" after joining someone else's room, and the server
  browser. The mission party is no longer on F8, which is ScriptHookRDR2DotNet's
  console key (MissionParty= in the ini sets a shortcut if you want one).
- Your own game no longer shows in your online list (joining it switched your
  own server off).
- Joining someone else's room keeps your own room's password (HostPassword=):
  "Host your own game here" then only needs Enter (or type a new password).
- The co-op menu, the enRage nemesis panel and name tags no longer flicker
  (the text is kept in memory until the game has drawn it).
- Game names from the online list can't use the game's text formatting codes.
- The browser always searches your network on the standard port (27460).
- relay.py --public works (Cloudflare refused Python's default user agent).

## 0.6.2 (23 Oct 2026) - protocol 13
- The server browser's password box says what it's for: "Room password for
  '<game>'", with Enter to join and Esc to go back (the game's keyboard can't
  show a title of its own).

## 0.6.1 (23 Oct 2026) - protocol 13
- The online room list is live: the server browser (F10 twice) now also shows
  games whose host set Public=Yes, and the installers ask hosts whether to list
  theirs. ListServer=off keeps the browser to your home network.
- relay.py --public lists a standalone server there too.
- The Windows and Linux installer downloads on GitHub include the enRage co-op
  patch (offered only to a host who has enRage).

## 0.6.0 (23 Oct 2026) - protocol 13
- Server browser: F10 twice in game lists co-op games on your home network (and,
  once the online room list is live, games whose host chose Public=Yes). Pick one, Enter, type its password (the
  game's own keyboard) and you're in; the choice is saved for next time.
  Joining from the browser leaves your current game and stops your own server.
- Hosts: RoomName= names your game in the browser. Public=Yes will list it
  online once the online room list is live (ListServer=).
- relay.py: --name for the browser, --public --list-server URL to list it online.
- Still plays with 0.4.x/0.5.0 and their servers (the browser just won't find
  servers older than 0.6.0 on your network).
- Fixed: the host's game could stop all script mods (a ScriptHook "exception
  occurred" box) when a guest dropped out and joined again. The cause was the
  mission-marker scan, which checked map-marker handles the game never gave out;
  it's now off (ObjectiveScan=Yes under [Testing] turns it back on), so guests
  don't see the host's mission markers for now.
- Log lines from the built-in server no longer get lost now and then.
- TraceJoins=Yes under [Testing] logs each step of the mod for 20 s after anyone
  joins or leaves (for finding crashes like that one).

## 0.5.0 (23 Oct 2026) - protocol 13
- No separate server needed: RunServer=Yes in the host's RDR2Coop.ini runs the
  co-op server inside their game. It asks the router to open the port (UPnP,
  UPnP=No to skip) and shows the address to give friends (F10 too), or says
  what to do when the router doesn't answer or the internet address is shared
  (CGNAT). If the host's game closes, the session ends until it's back.
- The installers ask whether to run the server in your game; the Windows one
  also lets RDR2 through Windows Firewall on the co-op port.
- Upgrading an older RDR2Coop.ini puts new settings in its [Coop] section.
- The separate server (relay.py) still works the same, for always-on servers;
  0.5.0 plays with 0.4.x and its server.

## 0.4.2 (23 Oct 2026) - protocol 13
- The server is its own small download ("Server"), separate from the Linux
  installer, with steps for Windows, macOS and Linux.
- The readme covers installing by hand on Linux too (protontricks for .NET 4.8),
  so the installer download is optional everywhere.
- No changes to how the mod plays; 0.4.x versions play together.

## 0.4.1 (23 Oct 2026) - protocol 13
- Downloads split: the main file is now just the mod (RDR2Coop.dll, settings,
  readme). The Linux installer and the server kit are a separate optional
  download, and ScriptHookRDR2DotNet is no longer bundled (get it from its
  official release; the Linux installer still fetches it for you).
- No changes to how the mod plays; 0.4.0 and 0.4.1 play together.

## 0.4.0 (23 Oct 2026) - protocol 13
- NPCs and horses look exactly as in the area owner's game: full clothes,
  hats, faces, and a horse's saddle and tack (sent once per NPC, again only
  when it changes).
- Hits carry the shooter's weapon, so the host's enRage counts a partner's
  non-fatal shots, punches and knife wounds as grudges, not only kills.
- Name tags over the host's enRage nemeses (with rank) and people met by
  name, within 30 m, on partners' screens.
- Server: update relay.py (protocol 13).

## 0.3.0 (23 Oct 2026) - protocol 12
- enRage co-op patch support: when the host's enRage sends a nemesis after you
  while you're far from the host, he and his crew ride up behind you in your
  own game, and how it ends (killed, slipped away, got the better of you)
  goes back to the host's enRage. Experimental.

## 0.2.0 (23 Oct 2026) - protocol 12
- enRage co-op patch support: the host's enRage news (deaths, world events)
  reaches every partner, and a grudge notice reaches the partner who caused it.
- Guests: F11 lists the nemeses in the host's enRage world who hold a grudge
  against you (needs the enRage co-op patch 0.2.0 on the host).
- Shares each partner's name with the enRage co-op patch (per-player grudges).
- Server: routes the new Notice message. Update relay.py (protocol 12).
- The Windows installer exe is no longer in the download (Nexus quarantines
  executables): Windows players install by hand (README-PLAYERS.txt).

## 0.1.0 (23 Oct 2026) - protocol 11
First release.
- Story-mode co-op for up to 4 players; the host's world, missions and save are shared.
- Shared NPCs, animals, wagons, coaches and trains; partners' shots count in the host's world.
- Mission party (F8) with cutscene follow, mission map markers, shared mission money.
- Downed instead of killed in a partner's area; revive (F7).
- Outfits and looks shared.
- Installers for Windows (RDR2CoopSetup.exe) and Linux (setup.py); self-hosted server.
