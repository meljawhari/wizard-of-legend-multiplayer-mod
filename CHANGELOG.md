# Changelog

All notable changes to Wizard of Legend Online Multiplayer are listed here.
Every player in a session needs the same version of the mod.

## [Unreleased]

## [1.9.4] - 2027-01-02

### Changed
- The mod uses the game's code directly now, where it used to look up most of the game's private parts by name while it ran. A wrong name there now stops the build instead of
  failing in a game. What is still looked up by name stands in coverage/reflected.tsv, each place with its reason.
- Everybody in a session needs this version: it does not play together with 1.9.3.

### Fixed
- "Set Up Steam Invites" no longer stands under Online as if it were still to do once you have copied the line for Steam. It is then called "Steam Invites Help": there you can
  copy the line again if you have not pasted it yet. If you change the profile or move the mod manager's folder, the menu asks you to set it up again.
- When further blows kept an enemy slowed, a guest heard the sound of it only at the first. It is now heard at each blow, as by the host. This came with 1.9.3.
- When a friend was hit as their Water Slam rose and dashed right after it, a guest's screen showed them dash away and slide back. They now stay where they are, as on the host's.
- When the host refused a guest's Fire Arc or Air Twister and a relic added the same shots to the guest's next strike, those shots vanished on the guest's own screen, though they hit. They now fly on there too.
- When a wizard at full run turned and stopped at once, it could slide on the old way on the other players' screens and come to rest up to a unit aside. It now slides the way it does on its own player's screen.

## [1.9.3] - 2027-01-02

### Fixed
- When enemies have more health because you play with three or four, or by the host's options, the pinata now gets up again with all of it, and not hurt.
- Guests now see the orb in the starting room and on the plaza that fills the signature and lets all arcana be cast again. Before, only the host saw it: a guest
  who walked over that place had a full signature at once, without the orb, its sound or its glow, and waited on for its arcana.
- When a blow stopped an enemy in the middle of a leap or a dash, its body could take your wizard along for a step on a guest's screen, before the wizard slid back. It now passes, as it did on the host's.
- When one blow burned, slowed or poisoned an enemy and the next killed it at once, a guest could miss the sound of the first. It is now heard by everybody.
- When two blows hit a wizard at once on a poor connection, it could lie to the wrong side for a moment on a guest's screen. It now lies as on the host's.
- In versus, a phantom knight could strike on a guest's screen in the moment in which a blow threw its target away, though the host's missed and went after it. It now goes after it on every screen.
- As the fight with the lightning boss began, the number and the spark of the first blow on his partner could be missing on a guest's screen. They now come with her.

## [1.9.2] - 2027-01-02

Everyone in a session needs this version; it refuses to connect to 1.9.0 and older.

### Added
- **For players with a mod manager:** "Set Up Steam Invites" under Online copies a line for Steam's launch options, and says where it goes. Steam then
  starts the game with the mod, also when you accept an invite while the game is closed. If you installed by hand, you need none of this and do not see it.
- **Watching in versus** with 3 or 4 players: once you have fallen, **Interact** goes from everyone who is still fighting to one of them,
  to the next, and back to everyone. A line names whom you are watching. Whoever joins in the middle of a round can do the same.
- **Outlines**, a new option for each player's own screen: an outline above all spells and effects, so that you find yourself and the others in a big fight. Choose Off, You,
  Players (at first) or Players and Enemies. You are white, friends light blue, opponents in versus orange, enemies red. What hides stays hidden, and a clone looks like its wizard.
- **A friend's Steam invite** shows on the title screen, with Join and Not Now, so it can be accepted without the Steam Overlay too.
  During a game a line tells you of it, and it waits on the title screen.
- **Group Balance** (host option): the game is made for two wizards, and three or four had everything that it makes for two. Now
  it grows with the group. **By Group** is on for everyone from the start:

  | | 2 wizards | 3 wizards | 4 wizards |
  |---|---|---|---|
  | Health of bosses | as before | x1.5 | x2 |
  | Number of enemies | as before | x1.25 | x1.5 |
  | Health of other enemies | as before | x1.2 | x1.33 |
  | Rooms on a floor | as before | 1 more | 1 more |
  | How long blows hold a boss | as before | x0.9 | x0.83 |
  | Relics and arcana from chests and bosses | as before | x2 | x2 |
  | Gold | as before | x1.5 | x2 |

  The number of floors stays the same. **Original** is the game as it was in 1.9.0; **Harder** and **Easier** go further (Harder has one room
  more again, and floors take a little longer to load), and each of the
  six lines can be set by itself. Nothing changes in versus or when you play without a session.
- It takes the place of **Tougher Enemies**. That option never reached bosses, whose health stayed as it was. By Group does, and other enemies
  get less each than with that option, as there are more of them.
  If you had it off and want the game as it was, choose Original.
- The settings list scrolls, and a small arrow shows where it goes on.

### Changed
- **A new installation guide**, [docs/INSTALL.md](docs/INSTALL.md): it explains every click, links the right BepInEx file itself, and says what to do
  if it does not work, how to update and how to remove the mod.
- A release can have a second file, `for-Thunderstore-only.zip`. It is meant for the site Thunderstore, which mod managers use. If you install by hand, leave it.
- The title screen says **Online** instead of "Online Multiplayer", right below Versus.
- In a very wide window every line of the title screen can be seen, Quit too.

### Fixed
- In the tutorial's museum, whoever joined later saw extra bursts of fire around the practice dummies. Only those of the fire that flies there are seen now.
- When a super coffin's block came down on your stunned wizard, it could shake on a guest's screen until the stun was over. It now stays where it is on the host's.
- When blows drove your wizard over the body of a dead enemy, it could shake on a guest's screen for a moment. It now glides over it as it does on the host's.
- When a blow flung your wizard and an enemy beside it the same way, your wizard could shake on a guest's screen until the stun was over. It now glides along as it does on the host's.
- The second dash of an empowered Earth Drill goes where you aim as it begins. On a guest's own screen the drill and the wizard could turn round right after they had begun, if the aim turned at that moment.
- When a friend opened a menu in the middle of a combo, the last swing could be missing on a screen that was a moment behind.
- When a friend's Earth Rebound struck you, its rocks could burst a moment late and up to two steps away from where they had hit you. They now burst with the blow.
- On a guest's screen the charged arrow of a wind archer could fly past a wizard close to a wall, who was then hurt several times by nothing to be seen. The arrow now stays and whirls there as on the host's.
- A friend's Vacuum Flame or Wind Ball no longer bursts for a moment at an enemy that it then flies past.
- On a guest's screen a shot of Water Bounce could come off a wall a little beside the real one, hit a corner that the real one flew past, vanish and burst far from where it should. It now follows the real one after each wall and bursts where that does.
- On a guest's screen the field of lightning of a Thunder Drop, or the sparks of a Shock Nova's hit, could be seen although a blow had stopped the cast before it counted. They now go with it.
- In the hub, "Are you sure?" after Quit or Title Screen could vanish at once, so that you could not leave: whenever you or a friend stood at the trophies, or just the broom swept by there. It now stays until you answer.
- A friend who stopped in the middle of a combo could stand turned another way on the host's screen than on everybody else's, until the next step.
- The air boss could attack a quarter faster on one player's screen than on the others', from his entrance until he was first stunned. He now goes at the same pace for everybody.
- A clone of the Chaos Clone Dash that met the corner of a rock could stop up to 5 units from where it did on the host's screen, until it dashed again. It now stops in the same place for everybody.
- After a short hitch of a guest's game at the cast, the clones of its Chaos Clone Dash came beside the place where the others saw them, and dashed another way. They now go the same way for everybody.
- When a blow stopped a guest's dash right at its start, the clones of an earlier Chaos Clone Dash had already dashed along on that guest's screen, up to 13 units from where the others saw them. They now stay, and dash when and where the host's do.
- In a crowd the Chaos Weapons around a wizard could hover on the other side of it on a friend's screen, and set off up to 3.6 units from where they did on the host's. They hover on the same side for everybody.
- On a guest's screen a water dragon that only just brushed an enemy could strike it without its cry. The cry is now heard whenever the host's dragon cries.
- A guest's own Vacuum Flame could burst where it hit, fly on and burst a second time a few units further. It bursts once.
- On a guest's screen the ball of your own Water Dash burst too early or too far on if a fall, a pull or ice had ended the dash. It now bursts where everyone else sees it.
- Poison, fire, shock or slowness no longer disappears from a guest's screen when a blow stops the dash or arcana that would have washed it off.
  It went on hurting there without being seen.
- Burning and poison that somebody who joins finds on a wizard or an enemy end when the host's do, no longer one hit early.
- In versus and in the duel after a boss with 3 or 4 players, fallen wizards no longer pull the camera toward them or make it zoom out.
  It glides to those who are still fighting and keeps all of them in the picture.
- **Outlines:** a wizard whose signature is ready keeps its outline, yourself included; the game's own ring is seen inside of it. Enemies and bosses with armor keep theirs too.
- If you cast Dragon Breath while something carried you along, the dragon stood up to 1.2 units from where it really struck, and most of its sparks and sounds
  on your screen were hits that did no damage. It now moves to its true place at once.
- When a spell struck an icicle or a pot in the moment in which a wizard ran into it, friends did not hear or see the hit.
- When an attack such as Dragon Breath took an enemy's shot out of the air, the other players could hear that shot strike, and the clang came from the wrong place.
- When the likeness of ice that Ice Dash leaves behind was broken just before its time was up, it could burst on one screen and not on the other.
- In co-op, when the friend your ghost follows falls, the camera no longer swings back to your own body before it goes on to the next friend.
- After a cast that the host did not let count, an invisible blow of a later spell could stay lying on a guest's screen until the next floor, and show hits there that did no damage.
- When a blow hit a friend just as the drill of Earth Drill ended, the drill burst at the friend instead of in front of them. The same held for Freezing Lunge, Piercing Shock and Shield Charge.
- When a friend cast a signature right after Shield Charge, the burst at the end of the charge was missing on the other screens. The same held for the last
  strike of Tumble Fist, Lightning Fist, Blazing Combo and the Chaos Ball signature, also when a blow came right after it.
- **Versus:** the rounds won stand beside the health bar of whoever won them, on every screen, with an empty place for each round still missing. Before, a guest had
  the host's wins beside its own bar, and the faces of the third and fourth player hung in the middle of the arena.
- **Steam invites come back by themselves** after Steam was away for a moment. Before, a host who was still alone could not
  invite anybody any more until they hosted again. The window says so while Steam is away.
- The stars over a stunned boss no longer go out early on a guest's screen while the boss is still stunned.
- **Invite Friends** works without the Steam Overlay too, for example when the game was not started by Steam: the lobby
  lists your Steam friends who are online, and choosing one invites them. Before, it only told you to turn on the overlay.
- **Leaving a game joined by a Steam invite** also takes you out of its Steam lobby. Before, you stayed in it for five more minutes.
- After a reconnect in the middle of a fight, the smoke of a fireball that had already burst no longer stays at one spot until the next level.
- **Fire Orb and Fire Arc:** where only the host's struck somebody, guests now see its small burst of fire too, not only the damage.
- **Arrows to friends out of sight** point exactly at them, also where the arrow had to make room for a bar, the small map or another arrow. In versus none points at a
  fallen wizard any more.
- **Names** stay by their wizards. Near your own health bar, the score or the list of friends a name could end up four steps beside its wizard.
- A **ping** beyond the edge of the screen points to its place instead of down at the edge.
- Accepting an invite right after the start of the game no longer makes it stutter for nine seconds: the preparation takes less than half the work, the picture goes on meanwhile,
  and the window says how far it is.

## [1.9.0] - 2027-01-01

Everyone in a session needs this version; it refuses to connect to 1.1.0.

### Added
- **Lobby:** who is in, their ping and who is ready. The host starts the adventure or versus
  from it, and everyone can leave from it.
- **Invite Friends** through Steam (tested with a stand-in only, not yet with real Steam).
- **Reconnect:** a guest whose connection drops is brought back automatically and gets the same wizard, with its
  arcana, relics and the group's gold (within 60 seconds by default).
- A message when the host leaves, and notices when a friend drops out or returns.
- **"Waiting for ..."**: when a friend's game stands still, for example because they drag its window, the others read whom they wait for.
  The wizard stops walking, and in co-op nothing can hurt it meanwhile. Nobody is thrown out for less than a minute of it, also over Steam.
- The host's lobby shows the address that friends need, at home and in a virtual LAN tool.
- The host is told when a friend has another version of the game itself.
- **Multiplayer Settings** screen, on the title screen and in the pause menu.
- Optional **password** for hosting. Friends who come through a Steam invite do not need it.
- The **tutorial** can be played together, and its pause menu has "Title Screen" to leave the
  session.
- **Ghosts and souls** work for 2-4 players: fallen wizards follow their friends and collect
  souls to get back up.
- Guests see the coins, orbs, relics and arcana on the floor.
- **One display for everybody**, in co-op and versus, with 2, 3 and 4 players: your own health, relics, arcana and menus are always on
  the left, whoever hosts. A list at the top right shows every other player's name, health and signature charge, which pulses when it
  is full. After the session the game's own display is back.
- The level summary and the run results list every player. The German and Spanish names of its rows no longer run into the numbers.
  In a very wide window (21:9 and wider) the PvP bonus after a boss no longer lies on the gold spent, also with two players on one screen.
- Guests can use the card shuffler.
- **Player names**, arrows to friends out of sight and their health.
- **Pings and emotes.**
- **On-screen keyboard** for controllers, for the address, the password and your name.
- **Tougher Enemies** host option for 3-4 players (off by default).
- **Problem Recorder** (off by default): with it on in Multiplayer Settings, press F8 to save the last 30 seconds for a bug report.
- Your save files are copied before your online sessions: the copy from before the first one stays, and the
  newest five of the later ones.

### Changed
- The connection display (delay or number of players) sits right in the top right corner instead of a little beside it.
- Whoever has another version of the mod than the host is refused, and reads both versions. Two versions could play together before
  if only the way they talk had stayed the same, with rules that differed.
- A guest who is refused without a reason, as a host with 1.1.0 does it to one with a password entered, is told that the versions may differ. It was told only to ask for a new invite.
- "No answer" when joining names the usual reasons, and "Could not host" names another program on the port. An address may be pasted with `:7890` behind it.
- Everybody enters a new level together. Guests used to arrive several seconds late.
- The mod leaves less memory behind for the game to clean up, which stops the game for a moment each time. It also needs far less memory itself, which makes each stop shorter, and one of them now comes behind the loading screen of each floor.
- Guests see their own hits at once, and their wizard is moved back less often.
- Whether a wizard is hit is decided by the host, the same for every screen.
- Damage numbers are the host's on every screen. A guest used to see numbers of hits that did not count, and critical hits that were
  none. A guest's number now appears a moment after the spark and the sound, by the time a message takes to the host and back.
- The number over a wizard's ward is the same on every screen, and a critical blow at the likeness of an Ice Dash sounds like one on all of them. A guest had its own, also for blows that did not count.
- Hosting needs much less upload speed on floors with many enemies.
- Hosting or joining stops the picture for a much shorter time: the mod gets ready a little each frame at the title screen, over about
  two to five seconds, while the host waits for friends or a guest types the address. A guest connects when it is ready, and can cancel
  meanwhile.
- A run or a versus match is started from the lobby, and a session can be left without quitting
  the game.
- Playing online only writes your own loadout to your save. Signature arcana unlocked by friends, and
  their deaths and falls, no longer count in yours, and your list of best runs shows your own wizard.
- Platinum purchases in the hub are paid from, and unlocked in, the buyer's own save.
- Your pause menu stops only you. In co-op the world stops when everyone has it open.

### Fixed
- A spell that a light blow cut off on your own screen was sometimes still cast for everyone else, and could hurt somebody.
- An enemy that another one calls, such as a clone of the super rogue or a summoner's orb, has the right health on guests from its first moment. It had that of its kind for up to a fifth of a second.
- A friend's Earth Drill and other dashes no longer stop on your screen at an enemy that the host's game has just killed and that only finishes its attack on yours.
- A Hammer Throw that had just left the hand as its wizard was hit or defeated flies on every screen; for a friend it could burst in the hand. The last spin of a charged Chaos Scythe likewise.
- Two wizards who fall into a pit at the same moment come back at the same place on every screen.
- An enemy that struck and then fell into a pit could do so without its strike on a guest's screen, or stand there for a moment longer than on the host's.
- A rolling blob that had bounced off somebody, and an enemy that died together with a boss, stood there for a third of a second on a guest's screen before they died.
- A wind rogue that was hit right after its Blast Dash kept its glowing outline for good. The original game does this too, also alone.
- After a short break in the connection a friend's swings no longer go one way on your screen and hurt the other way on theirs until the next time somebody is knocked down.
- In the fight with the ice boss, ice arrows no longer hang in the air on your screen, more of them with every ring. Some shots of a friend's Frost Fan
  no longer end too early.
- After a short break in the connection no souls stay on the floor that nobody can pick up.
- When a friend's Earth Rebound began a moment late on your screen, one or two of its three rocks did not burst as the wizard landed.
- An arcana that you pressed in the very moment a hit broke your ice could be cast for your friends only, and not on your own screen.
- When your last friend lost the connection, the camera went between you and their waiting wizard, and you could not walk far from it. Now you go on freely.
- When your last friend lost the connection, their waiting wizard stood there without its name, health bar and arrow. They stay now.
- When your last friend leaves while you are in the pause menu, the game now stays paused until you close it, also for a friend who comes back meanwhile.
- Joining a floor or boss room that is already won: the exit and the chest are there at once, without the victory being played again, also while the host has paused.
- With two players left of three or four, the map between floors gave the crown to the host whoever had won it.
- A wizard that comes down on an enemy with Water Slam and is pushed aside no longer stands beside its place for half a second on a friend's screen.
  With Chaos Drop and Heroic Leap too: a guest pushed as it cast Chaos Drop could come into sight again two units off, and then jump to its place.
- A Chaos Basic shot that comes to a stand beside a wall strikes once more on every screen or on none. Before, each screen decided by its own wall.
- The ball of a Water Dash that a blade took away no longer rides on, strikes again and leaves a whirl on other screens.
- The wind of an Air Trap Dash that a blade or shield took away the moment it came out no longer flies on on guests' screens.
- A friend's Tele Strike could strike up to two units beside its place on guests' screens, and the wizard then crept back.
- A hit on a dove just before it flew away showed no spark and made no sound on guests' screens.
- In the slow motion of a signature or a death, one hit could show its spark and make its sound twice on guests' screens.
- When the relic for very strong critical hits goes off, the short stop of the time comes on every screen and not on the host's alone.
- The far shots of a friend's Vacuum Shot and Aero Ripple could begin about half a unit beside where the host saw them.
- When a blow throws your own wizard, it is where the host has it right after, also while your game runs slowly and when you cast your signature out of the blow. It could stand up to two units beside that and cast from there.
- A friend's wizard that still flies back from a pit while you walk into a boss room comes down where the host has it. Now and then it appeared units beside that on your screen and slid over.
- A leap that comes down right at the edge of a pit ends alike on every screen. A guest could see its own leap strike where the wizard had fallen for everybody else, or fall where it had struck.
- The portal of a wizard that comes back from a pit opens where that wizard came down on every screen, also if it is moved elsewhere in the same moment.
- A friend's wizard that a quick blow throws is where the host has it right after. It could stand half a step beside that for a quarter of a second.
- The game no longer uses more and more memory in a long versus match or a long run together. A part of this is a leak of the original
  game: it keeps every wizard that it has made in memory until it is closed, and versus makes all wizards anew for each round.
- A friend's charged spells (Vacuum Flame, Wind Ball, Water Ball, Exploding Boulder, Ball Lightning) are as strong on your screen as on theirs. Also when the last charge comes just as the button is let go.
- A Blazing Combo that was struck out of the caster's hand no longer bursts with full force on the other players' screens.
- A wind rogue's shuriken that comes back has its gust of wind on every screen, also at high frame rates.
- Guests hear an enemy draw its bow or swing also when its attack ends right after that by itself, as when the last wizard falls.
- Guests hear a super archer draw its bow for a fan of arrows also when it is hit in that very moment.
- An archer that was drawing its bow when the last wizard fell no longer stands there on a guest's screen without shooting.
- A friend's shot at your wizard just as it comes back out of a pit goes off at the same place on your screen as on the others.
- Meteors of the great Meteor Strike no longer burst in the wrong place or fail to come down when many are in the air.
- Cast beside a wall, a Shatter Stone and its blow stand in the same place on every screen, also on a slow connection.
- When a blow cut a Bubble Dash short, one of the bubbles it left could burst somewhere else on a guest's screen.
- After a guest's or the host's game stood still for a moment, an enemy's slowing, fire or other status could end over a second too early or too late on a guest's screen.
- Your game no longer stands still for a moment when a friend puts on a relic that is worn on the head, such as a mask or a cap.
- Nor when a friend puts on one of the two relics that change the pits or the barrels of a floor.
- The host's game no longer stands still for up to a sixth of a second as a friend joins or comes back in the middle of a run.
- A short stutter of the host's game no longer costs a guest a cast: an arcana pressed the moment it was ready again could be taken back.
- After a stutter your game no longer stutters a second time while the mod sets its clocks right.
- The first arcana that a guest uses after coming back from a lost connection no longer comes a third of a second late on the other screens.
- A friend's Shock Volley and Shock Spear end where they do on the host's screen, and so do the strikes of a Tele Strike signature.
- Your own Shock Volley and Shock Spear fly on from somebody they hit at the very end of their flight, as the host sees it.
- What is thrown and stops at a wall or a pillar (Thunder Anchor and that of the lightning archers, the bombs of Toxic Trap, an Exploding Boulder's caltrops, a flame lancer's fireball, a flame archer's throw, the lightning boss's orbs, the traps of Frost Block, a shark's bait, the vortex of Water Slam) comes down in the same place for everyone, and a boulder that bursts at a wall leaves the same caltrops for all.
- The walls that the earth boss flings fly the same way on every screen after they bounce off each other or off a wizard.
- An enemy that a hit turns around no longer shows its attack the wrong way round for a moment on a guest's screen, and a wizard that falls
  or turns no longer its old picture.
- A flame knight whose shield was knocked out of its hands no longer walks slowly without it on a guest's screen.
- A friend's dash from a button held through another spell begins where it should, also if your game stutters just then.
- A Lightning Dash in a moment when the game stutters no longer leaves a wider and stronger line than it should.
- A boomerang that a shield sends back goes straight home on every screen. A guest saw it turn, spin and strike as usual, or saw a second Shock Boomerang.
- The last blow of Bolt Rail bursts at the same enemy or wizard for everyone.
- On a guest's screen the second boomerang of a friend's Shock Boomerang, and the lightning between the two, no longer vanishes when the own shot meets it.
- A Chaos Sword Storm that a blow stops before its first sword no longer rains on the other players' screens.
- An arcana that is cut short by the next one in the very moment in which it strikes no longer strikes on the host's screen alone.
- A sword swing, or a spell you held and let go, that your next cast cuts off just before it strikes now strikes on your screen as it does on the host's.
- A shot that your blade or shield caught on your screen, but not on the host's, is no longer gone there while it can still hurt: it comes back within a moment.
- Your Chaos Lunge, Earth Hammer and the other shots that nothing weaker can stop go on striking after they have met an arrow, also as a guest.
- A friend's Chaos Lunge or Chaos Eraser no longer vanishes on your screen alone when it meets such a shot of yours.
- A friend who lets go in the middle of a combo no longer strikes once or twice more on the other screens, with damage. It happened by chance, in about one press of eighty.
- After a parry in the middle of a combo your wizard no longer strikes once more on another screen, with damage, although you had let go.
- The stars and the sound of a stun no longer flash up on guests over an enemy that has none on the host.
- What a relic had collected (health for each blow taken, armour, damage for each defeated enemy, guards that are left) could differ on a guest's screen for the rest of the run, and so could the relics carried. Both are put right within seconds now.
- Who joins while a fallen friend's ghost dances sees it dance.
- With a relic that heals on critical hits, your health no longer jumps up for a moment on your own screen when the host's hit was not critical.
- A friend's ice lance that breaks at once at a boss no longer leaves snow behind on your screen only.
- An enemy that freezes and is struck out of the ice at once is seen in ice for that moment on every screen. Friends only saw ice break around an enemy that had stood in none.
- A guest's wizard no longer stays up over a pit and goes on casting when a button was pressed just as it should have fallen with the host's.
- A guest's wizard that only stands there no longer drops into a pit on its own screen when several wizards are put at one place and push each other apart. It fell, stood up again at once and could fall once more.
- The relic that takes two seconds off the arcana before now does so on every screen or on none.
- Who joins while a friend charges an arcana, or swings the basic one on and on in a Berserk or with the relic for faster swings, sees that friend do it. The friend stood still until the next press.
- A fallen guest's ghost follows a friend from its first moment on. For a twentieth of a second it could lose that friend again.
- When a guest's purse alone lost or gained gold, it stayed wrong until the host's next gold, and so did relics that count by it. It is put right within seconds now.
- What the host says of an arcana's cooldown counts on a guest's screen also if the wizard has just appeared there.
- The Air Boss's second Tornado Dash is seen by guests too when its tornado meets a wizard as it comes out. It struck without being there. Nor does his tornado go out early on their screens when it touches a wizard at the end of a dash.
- The Air Boss no longer slides along in his wind-up pose after his tornado has caught somebody.
- When the air boss runs up only a few steps before his fan of arrows, every screen shows the puff of air with which he sets off. A guest now and then missed it.
- A thunder rogue that has struck somebody strikes again as often on every screen. One that a guest dashed away from could hurt them without lightning.
- The last boss and the Fire Boss no longer look the wrong way for a third of a second as they slide out of their line of fire on a guest's screen.
- The Fire Boss no longer dashes with his back to the front on a guest's screen that is a moment behind.
- A guest who dashes just as a root lets go of the wizard dashes on the own screen too. It stood still there and was pulled after the dash that the others saw.
- The same for an arcana that waits for something of its own: a claymore, vortex, vine, seekers, axe or orbitals that are still about, a buff that still lasts, or charges.
- A dash near the end of its cooldown is the same on every screen, plain or with its full effect, and its cooldown runs alike.
- The doves of the magician's relics no longer stay behind on a guest's screen, without moving, after an arcana that a blow stopped as it began.
- The shards of a friend's Frost Wing Dash no longer stop in the air for a moment at an enemy.
- A guest whose dash comes a moment later than on the host, for example out of a root, no longer dashes up to two units too far and slides back.
- A signature arcana that the host refused no longer rests for seconds on the guests' screens, and a refused Air Sentry goes at once instead of throwing its arrows.
- The swords of Chaos Sword Summon stick to the same target on every screen also when it stands right in front of the caster.
- In versus the arrows of an Air Sentry and the waves of the Ice Wave signature go for the same boulder of a Boulder Shield on every screen.
- When the host cannot make a guest's cast because its arcana still cools down there, has no charge or cannot be used, the guest no longer sees a cast that hits nobody: it is taken back, and the arcana is ready again when the host's is.
- A relic that shortens cooldowns also does so for a guest when it brings back a charge of a dash or an arcana: what is left over counts for the next charge, which came up to a round trip late.
- A friend who is hit in the middle of a leap no longer jumps ahead for a moment when the stun ends.
- When a friend is hit or frozen during Flame Punch, you still see the last punch if it came before that.
- A friend's fire minion flares up before the same attacks on your screen as on theirs.
- In slow motion a guest sees a friend's water or lightning minion shoot from where it stood, not from where its shot had thrown it back to.
- A friend's water minion that goes while its own shot throws it back bursts in the same place on every screen; so does a fire, earth or wind minion that goes while something carries it along.
- The same for the dashes of rogues and knights and for moves of the last, fire and air bosses: what they leave or shoot as they set off begins where the host's does, also in slow motion or after a hitch.
- The burst and the flares of the fire boss at the end of his dashes begin where the host's do, also in slow motion or after a hitch.
- The fire boss no longer jumps back for a moment when his dash hits somebody, on a guest's screen.
- A boss that is stunned or dies in the middle of a dash stops where he does on the host's screen. On guests' screens the stars, the breaking armor and he himself were up to a body's width short of it.
- When the last boss escapes from a stun through a portal, the portal opens where he was on every screen. On guests' screens he slid to the middle of the room first, and both portals opened there.
- After a short standstill of its game, a guest's Void Shift no longer rests up to a second longer on its own screen than on the host's.
- A fire ball, a lance or a boulder no longer flies on and bursts on a guest's screen when a blow made the wizard drop it on the host.
- When a blow stops a cast on the host, a guest no longer sees the rest of it: the ice swords of Ice Charge, the strikes of a Shock Nova, a hammer that bursts in the hand, a fist of Blazing Combo, an air spinner. A ball of water that is knocked out of the hand splashes for everybody.
- A Hammer Throw that a blow, ice, a fall or a death stops in the middle of the swing bursts at the same place on every screen. On guests' screens it burst up to 4 units away, on another side of the wizard, or not at all.
- An arcana that makes several shots one after another (Aqua Blitz, Sonic Boom, Fire Bombard, the great Ice Lance and some twenty more) and is stopped in the middle by a blow, ice, a fall or a dash now shows as many shots on every screen.
- On a slow connection, all shots of a long signature (Sonic Boom, Aero Ripple) that the host's wizard was stopped from firing go away again on the guest's screen, not only the last 24.
- The great Water Blast of a friend shows all the waves that struck, and a Fire Beam no beam too many, when the cast is stopped in the middle.
- A dash that cuts the great Frost Swing short between two swings does so after the same swing on every screen, also if the button was only tapped.
- A dash out of the great Freezing Lunge, or just before the last spin of a charged Chaos Scythe or the burst of a Shield Charge, is seen by your friends too. On their screens the wizard sometimes went on with that part.
- A plain Water Blast that struck is seen on every screen, also where the friend's wizard was still setting it up.
- Dragon Grade sends every dragon that it has taken in on every screen. A friend's sent only the first one, and a guest's struck only with that one.
- An arcana that a friend gives up and later takes up again is no stronger on other screens because of a relic that he no longer has.
- The ghost of a fallen friend dances for as long as its player sees it dance, and also if the button was only tapped.
- With three or four players, a ghost that has all the souls it needs leaves them to another that does not.
- A friend's spell that just misses a crate, an icicle or a tree on the host no longer knocks on it on your screen, and one that hits it there is heard on every screen.
- The heavy sound of a critical hit on a crate or an icicle that you break comes from where you hit it.
- Two hits that break a crate or an icicle in the same moment are both heard on every screen, not only the last one.
- A Churning Earth, a wall of fire or a Vortex no longer lacks a piece on one screen because a crate in its way broke a moment earlier or later there.
- A friend who gets up with a resurrection ring no longer loses his arcana on other screens, if he also has the relic that pays for a new life with them.
- A Chaos Ward that still stands when a new versus round begins goes on throwing on every screen, not on the host's alone.
- Mines, wards, traps, cacti and other things that a running wizard sets down stand at the same place on every screen. They could be up to a step beside where they went off.
- Vortex Orbitals that have flown off come to rest at the same place on every screen. One could strike a friend or an enemy again and again on one screen only.
- A dragon, a ward, phantoms and other arcana no longer appear on a guest's screen when a blow stopped the cast on the host before they were there.
- The number over the lightning boss's partner is the same on every screen; a guest had another one, or none.
- A guest's wizard no longer stands for a moment on the wrong side of the last boss's barrier.
- The last boss's dashes, five in a row, no longer reach guests later and later.
- The last boss's dashes begin at the same place on every screen, with their portal and burst, and after a fall he no longer slides across the room on guests' screens before he gets up.
- A Ball Lightning whose touch defeats an enemy no longer flies on past it on guests' screens and strikes somewhere else.
- A guest now sees and hears every blow on the lightning boss's partner, and one on the last boss right after it lost its shield.
- The save file no longer gets room for four loadouts. It keeps the original game's shape, also after online games, so the mod can be removed at any time.
- Steam achievements for what one wizard does come only to the player who did it: a boss beaten unhurt, 50 blows in a row on a stunned boss. A friend's scratch
  no longer takes the first one from you. What the group does together still counts for everybody. Paintings are not counted twice after you come back.
- Settings from 1.1.0 are kept: the name of a computer as the host's address works again, and a Movement Smoothing beyond the limits is set to the nearest one.
- On a computer that is very busy, what the other players do no longer arrives late because the network waits behind other work.
- A guest no longer sees a crack or spike that the host's enemy never made because it was hit.
- An air spinner or air dart of a wizard that had died on the host before it was made no longer stays on a guest's screen.
- What a cast leaves behind only if nothing cuts it short no longer flies on for a guest alone when a blow or a death did cut it: the ball of a Water Dash, the closing burst of an upgraded Fire Dash, the arrows of a Multi Shot.
- Guests now also see a mimic bite, and a shield flash as it throws a shot back, when a blow or another shot comes in the same moment.
- Metal orbs that go out together with the lightning boss no longer burst on guests' screens only, and guests see a familiar's charge at an enemy that falls just then.
- A familiar's charge is as long on guests' screens as on the host's.
- In versus, a familiar or minion that goes for a decoy or a boulder no longer stands idle on guests' screens while it strikes on the host's.
- On guests' screens a super blob that has landed on a crate no longer lies flat until its next attack, and a blob is gone when its parts jump out of it.
- Guests now also hear a blob roll and a super archer draw, and see an earth knight's shield, when the enemy is hit right after.
- With three or four players, guests now see each other attack, dash and cast, and see changed outfits and bank trades. The host used to keep all of that
  to itself.
- **Guests now see enemies attack.** In 1.1.0 an enemy on a guest's screen posed and swung, but most of its shots, waves, rocks and blasts never
  appeared there, although they hurt. Guests see them now, and an enemy can no longer hurt or kill a guest's wizard on that screen only.
- The bombs of Magma Bomb Dash, the dragons of Aqua Dragon and Dragon Grade, the ice wave signature and Vine Pull Dash go for the same enemies
  on every screen.
- The bomb of Magma Bomb Dash shows and sounds its orb on a guest's screen also when the host's bursts at once.
- The bomb of Magma Bomb Dash bursts where the host's does. On a guest's screen it could fly on after a target that its blow had already flung away.
- A Shock Touch that two blows in one moment cut short stands as long on every screen. On the others it was gone at once.
- When two wizards dash side by side and one of the dashes is refused, the wind of the other one stays.
- An arcana that you press in the moment in which you are frozen is cast on your screen too if your wizard cast it for everybody else.
- A blow that throws you as you begin your signature moves you at once, not with a jump after the slow motion.
- A guest's game no longer stops for a moment when friends get many relics at once.
- After a hitch of the connection the late missiles of the Homing Missiles signature circle where the host's do.
- A signature that the host refuses, as your wizard was hit in that moment, no longer sounds as if it had run out before it comes back.
- In the hub, Nox, the jeweler and the offer of another round are there for everybody or for nobody, as in the host's save.
- A Ball Lightning signature that lands on a pot or an icicle shows its strikes on every screen.
- A Ball Lightning that breaks a crate or an icicle stays there for the same time on every screen. On the others it was gone at once.
- While the host's game stands still for a moment, a friend's arrows no longer fly through the enemy that they hit on your screen, and an Air Sentry waits with its arrows and does not let go of all of them at once.
- A spell or dash that the host did not allow, because a blow reached the wizard first, ran on anyway on the guest's
  screen, with what it made. It is now taken back, and the next one works as usual.
- Guests no longer hear rolling steps of a seeker that the host does not.
- A seeker rolls as fast on a guest's screen as on the host's. It could be four times too slow or too fast there for some seconds.
- A guest's Wind Falcons turn where the host's do, also if the guest's game stutters as they are called.
- Earth Rebound no longer leaps back on a guest's screen when its last rock hit nobody on the host's: the wizard was pulled back over four units, and its player could do nothing meanwhile.
- A wizard who was hit during the leap of Earth Rebound, Flame Punch or Vine Jump was drawn in front of walls and friends until its next leap. This also happens in the original game.
- A friend who ran at the earth boss as it rose ran into its ring of pillars on a guest's screen and jumped back, again and again.
- Wizards who run between two of the pillars around the earth boss no longer shake there on a guest's screen.
- On a bad connection the later aims of a boss's attack (the earth boss's rows of pillars, the last boss's balls, beams and coils, the lightning boss's drum and orbs) go where they go on the host, and his partner strikes where the orbs land.
- After a guest came back from a lost connection, its wizard could strike with the other hand on the host's screen, and its Fire Arc flew another way.
- A friend who ran at a boss as it landed on them ran on through it on a guest's screen and jumped back, again and again.
- When the host's game ran slowly, a guest's running wizard was pulled back again and again. In a session wizards now run as fast in slow moments as in quick ones.
- The fire arcs of a flame mage burst once at a wizard on a guest's screen, as on the host's. Some burst there a second time without a blow, and others not at all at a thing that they broke.
- A friend's Bolt Claymore cast right at somebody goes off at once on your screen too. It could hum beside its target for up to 0.2 seconds.
- On a slow computer a guest's own wizard could jump two units ahead out of a dash and back at once, or back at its end and forward again, just after a blow had stopped one of its casts. The same when the host's computer was slow for a moment.
- The second post of a Chained Dash, and what other dashes leave at their end, stands at the same place for everybody when a blow ends the dash.
- A dash or cast pressed in the middle of another one goes the same way for everybody when a blow hits the wizard right after it.
- A Bubble Dash that a blow ends leaves as many bubbles on every screen.
- The icicles of a Frost Wing Dash fly off from the same place for everybody when a blow, a fall or a pull ends the dash. The same for the ice of a Freezing Lunge, the drill, the surfboard and others that a wizard holds in front of it.
- What a Freezing Lunge, a drill or a charge holds breaks up where it does for the host when a blow ends it, also if the picture stood still for a moment just then.
- A Freezing Lunge goes its whole way also when the game stands still for a moment right before it. Its icicles used to set out behind the wizard then.
- The wings of a Frost Wing Dash, the field of Mag Sphere and the blast of Thunder Drop no longer stay on a guest's screen when the host did not allow the cast.
- The lightning that the bolts of an enhanced Thunder Fan send back to their wizard comes on every screen or on none.
- A Lightning Sword that strikes two at once calls its swords around the same one on every screen.
- The burst and the further swords of a Lightning Sword, and the last lightning back from the bolts of Thunder Fan's ball, are on every screen or on none.
- An arcana held down through the end of another one, with a tap of a further button right after, could come out as that other button on the host's screen.
- Opening or closing the pause menu during a slow motion ended it on that player's screen alone, and cooldowns differed afterwards.
- The signature of Homing Missiles could show a guest missiles that the host's screen never had.
- Homing missiles burst where and when the host's do. A friend's could set off on your screen alone and burst at a wall seconds before it did on the others. Your own could fly on too far if its enemy was moved just as it struck.
- On guests' screens homing missiles that have struck fly on as the host's do. They often hung in the enemy until their time was up and all burst there. Now and then a whole volley also chased its enemy without ever hitting it.
- A friend who lunges into the edge of an enemy no longer slides around it on a guest's screen while it stays in front of it on the host's.
- Shock Dragon and other arcana that go on while their button is held go the same way on every screen, also when the player turns meanwhile.
- The same for a signature that begins from its held button in the moment in which another button is pressed.
- An arcana that a friend casts right after another one is no longer stopped on a guest's screen when the friend pressed the first one's button again.
- A dash, or the first shot of a volley, that is pressed in the middle of another arcana and held goes the way its player saw it go.
- An arcana pressed in the last moments of another one is cast on every screen or on none. It could come out on the host alone, with all its damage, or on one friend's screen only.
- An arcana that a player let go as soon as it began, or followed at once by another, is no longer missing on a friend's screen that is a little behind. The same for one tapped right after a dash,
  and for a second dash with the button held all the while.
- After a game has stood still for more than a third of a second, its cooldowns, buffs and the waits of its relics no longer run behind those of the others. As host it refused casts that a friend saw ready.
- Aqua Beam and other arcana with a sound that goes on were sometimes silent, when their sound source had been given to another sound.
- A guest sees a friend's Electric Aura strike the same way as on the host, and a Shock Boomerang strike as often on its way back.
- Tele Strike, the Ice Wave signature, Vine Pull Dash and Grasping Earth go for the same enemies on every screen, also for one that stands at the very edge of their reach. Before, a strike, spikes, a vine or a rock
- An arrow of a signature that breaks on your screen because nobody seemed to be in reach flies on if the host's found somebody, and a Tele Strike that seemed to be over still shows the strikes that follow.
  could come for somebody on one screen only. The homing arrows of the arrow signature fly on to a second enemy where the host's do.
- Strikes of a Tele Strike that your screen shows late, because its own had missed, slash from the same sides as on the host's screen.
- An arcana that a guest taps in the last moment of another one could go off on the host's screen only, with all that it hit. Now the guest's own wizard casts it too, as soon as the arcana before it can be cut short.
- A second Hammer Throw in a row landed a few units from where its player saw it land, and a moment later.
- Sword Throw's signature and Fire Bombard kept throwing to another side on a guest's screen after a blow had stopped them on the host at another moment.
- Shock Dragon and the dragons of Dragon Grade come down at the same place on every screen.
- The dragons of Aqua Dragon and Dragon Grade circle and burst at the same place on every screen, also when there is no enemy, or when their
  target moves just before they burst.
- The second dash of an empowered Earth Drill and the leaps of Earth Jump go the same way and as far on every screen.
- The number of blows in a row on a stunned boss ("... hits") is the same on every screen and comes at the same time. Guests mostly did not see it.
- The fire boss and the earth boss strike the same pose on every screen between their attacks.
- After a game has stood still, the button presses of that time no longer come all at once.
- When the host's game leaves out a press, for example after it stood still, the spell ends at once on its player's screen too. An Earth Jump landed and struck there, and nobody else saw it.
- After your game or connection has hung for a moment, the spells that friends cast right then are no longer missing on your screen.
- A player whose game stands still just as he lets go of the button no longer goes on striking on the other screens.
- About one in 64 swings and held arcana went on a friend's screen where its player aimed a moment later, not where it went on his own.
- A friend whose game stutters for a moment while striking no longer strikes the wrong way on your screen, or hurts someone there.
- A friend's swings and Fire Arcs come from the same side as on that friend's own screen. After one shot more or fewer they came from the other
  side until it happened again, and a Fire Arc then also bent the other way and could hit somebody else.
- **Your own pause menu no longer silences the game** while the world goes on: you hear what comes at you.
- Behind your own pause menu your wizard finishes what it was doing. On your screen a dash glided on, and a blow left it in its pain, until you closed the menu.
- As a ghost behind your own pause menu, you no longer move or show an emote with the menu's buttons.
- Heals, coins, potions, emotes and the like of a friend are quieter the further away they are. They used to sound like your own from anywhere.
- A guest who cannot pay for something in a shop hears and sees the shopkeeper's no; before, nothing happened. Guests also hear what the
  shopkeeper says to a purchase, and see and hear it when a relic makes one free.
- The pop and the horn when a relic makes a friend's purchase free are quieter the further away the friend is.
- Shields and swords on walls no longer break on a guest's screen before they do on the host's.
- Who joins in the middle of a versus round or a fight hears the same music as the others after a few seconds.
- An earth knight that is stopped while it raises its shield no longer leaves the shield, or a breaking shield, on a guest's screen.
- Shields that throw shots back break when the host's do. A guest could see a friend's or an earth knight's shield break while it still held.
- Waves of rocks, ice and fire end at the same place on every screen when they hit somebody, a shield or a stronger wave, or when a blow ends the
  dash that makes them.
- A shot that reaches a wall at the very end of its flight, as a thrown boulder can, shows its spark and makes its sound on every screen.
- A wizard's shot that hits an enemy ends there on every screen. On a guest's it could fly on to the wall.
- An arrow of the air boss that a shield throws back flies back on every screen. Guests could still see it come at them. If their own blade had met it too, it vanished for them.
- Shots that end each other, or are thrown back by a shield, a blade or a wall of water, do so at the same place on every screen. Before, one could fly on
  on a guest's screen and hurt nobody, or be gone while the real one still flew.
- In versus, a shot that a guest's wizard was hit out of just before throwing it goes out on every screen, also when it was thrown into someone's Magnetic Sphere. Guests could see it fly on and burst.
- When one of the air boss's balls of wind touches a wizard, it flies on and bursts into its arrows at the same place on every screen. On a guest's screen it stopped at the wizard.
- The slash of a rogue or a lancer goes the same way on every screen, also while the wizard it is meant for runs past.
- Lancers and knights that leap to one side and then the other begin with the same side on every screen. On a guest's screen they often leapt the other way and then slid back.
- When a stun that was prolonged by more blows ends, the sign for it appears over the enemy or wizard, not where the stars had gone out.
- A pinata says the same taunt on every screen.
- A Chaos Lunge leaves its marks on the same enemies and wizards on every screen.
- A relic's familiar that goes away as it winds up no longer shows guests the line of a charge that never comes.
- Guests hear an enemy that is struck in the very moment in which it begins its attack: an orb that winds up, a lancer or a rogue that swings, a statue that roars.
- The same for the floating zone enemies, whose drill, wind or fire is heard as they begin, and for a wizard's wind and chaos minions.
- A super rogue that vanishes and hides elsewhere, and the orbs that a super summoner calls to itself, are there at once on a guest's screen, too, and no longer slide there.
  The warning lines of those orbs begin in the right place, and a rush that the summoner cuts off no longer sounds as if it had ended.
- The puff of a minion that goes back to its summoner or wizard at once is in the same place on every screen.
- A chaos ball of the last boss no longer vanishes for guests while it still flies on the host's screen.
- A ball of the basic chaos arcana no longer goes off for guests when another shot has ended it while it was shrinking.
- A charged spell whose button was let go and pressed again during a slow motion is charged as long on every screen as on its player's own. It could fly too soon on the others' screens.
- The sounds of a dragon, a storm or the like end with it when the host refused the spell that made it.
- A mage's shards and fireballs fly the same way on every screen, also when a hit throws its target past it at that moment. They could be some degrees off on a guest's screen.
- When a mage throws several fireballs from close by, none of them is missing on a guest's screen any more. One could fly on unseen and still hit.
- A friend's Wind Falcon no longer flies off to a wall while the host's still dives at its target.
- A ward, a Frost Wing Dash or an Air Trap Dash that the host refused leaves no burst and no wings behind.
- When two shards of your Frost Wing Dash reach another player together, the one that flies on is the same on every screen.
- An arcana that you hold through another one goes where you aimed on every screen, also while somebody's signature slows the game down, and
  also Flame Swirl, Tele Strike, Blazing Blitz, Mortal Coil and the arcana that jump.
- An earth mage whose rock breaks at once is seen and heard throwing it.
- A friend no longer stays in the picture of a Frost Wing Dash for the rest of the run after its shards hit somebody at once.
- A friend's dash or spell that cut another one short and was itself ended by a blow at once is seen, with its shots.
- When a blow on the host stops a spell or signature that a guest has just begun, its sound now stops too. It went on to its end, as if the spell had gone off.
- **A spell cast at the very end of a stun** could be seen by its player only: on the host the stun lasted a moment longer, and the spell was lost. It now
  comes out for everyone.
- A wizard that was hit could look another way on another screen, and kept looking that way until its player walked. The same when it attacked or
  dashed diagonally with two keys: one screen showed it from the side, another from behind.
- The burst of the relics for parries is seen around the wizard's place on the host. A guest who had just begun to dash saw it beside that.
- **Friends no longer jitter while they walk and dash.** On a guest's screen the other wizards were set back a little again and again, also on a good
  connection, and more on a restless one. They now move as evenly as on their own player's screen.
- A friend's wizard that casts where an enemy comes to stand is no longer pushed off to the other side on a guest's screen, up to three units from where
  it is.
- An enemy's or, in versus, a friend's shot that hit a wizard and ended there on the host no longer flies on past the wizards on a guest's screen.
- Friends see every wizard arrive with its small flash when a versus round begins, not only the first one.
- A cyclops that is defeated just before its beam comes no longer fires it on the friends' screens.
- The lightning of a thunder archer's bolt goes from wizard to wizard just as it did on the host. A guest could see it strike a friend who was not hit, or miss one who was.
- The shot of a wind archer's trap flies the same way on every screen.
- The earth boss's stone cubes rise as high and as fast on every screen.
- The attacks of a boss who stands right beside a wizard go the same way on every screen, for example the last boss's rows of stones. The arms of Creeping Tendril do so too, and what they hold is held on every screen or on none.
- What only warns of an attack, like the sound of a blob that is about to roll, is there also when the enemy is hit at once.
- On a guest's screen a friend could jump aside for a moment when something solid appeared at that place.
- A guest's wizard is no longer thrown out of the ring of pillars around the earth boss, back into it and out again.
- When a signature follows at once on the normal cast of the same arcana, the phantoms and chaos swords of both go for the same enemies
  on every screen.
- Two chests that drop side by side both appear for everybody, each with what is in it.
- With the cursed relic that replaces your other relics, a guest no longer sees and hears one new relic announced and then gets another. The same for the relic that gives a cursed one on every floor.
- Platinum that the others find while you are joining or coming back is no longer missing from your save.
- Platinum and gold that the clones of a Chaos Clone Dash pick up count for everybody. Guests never got the platinum; version 1.1.0 loses it in the same way.
- When the ghosts of two fallen wizards take one soul together, a guest no longer sees a second soul that was never there.
- In versus, somebody who takes the place of a player who left begins with no wins.
- With random builds, a friend who loses the connection before getting one gets it after coming back.
- Coming back after a lost connection no longer pushes older backups of the save out.
- With random builds, a friend whose starting relic did not reach the host sees later relics right again.
- A chest that was opened the moment it appeared shows the same on every screen.
- A chest that opens to the right elements shows the same solved elements on every screen. A hit that only one player's screen saw made it ask
  for different elements there, or open there alone and without anything in it. Candles are out or lit on every screen alike.
- A mimic that waits as a chest shakes at the same moments on every screen. Now also right after it has bitten.
- Explosive barrels lie and explode at the same place on every screen, also when several push each other. After a blow a guest could see the explosion several units beside where it hurt, or none.
- Both blows of the axe arcana come down at the same place for everybody, also when a tree in its way was just broken or when it is thrown past the corner of a wall.
- A Whirling Axe thrown with a wall right behind the wizard could stick there on one screen and fly on another. It is now in the same place for everybody.
- A wizard that a big lancer lands on is thrown out from under it at once on its own screen, instead of jumping after it.
- With the button of a basic arcana held, a player who turned round during the combo could see a swing, or the lightning at its end, go one
  way while it hurt on the other side. Every swing now goes the way its own player saw it.
- A swing of a basic arcana that a hit stopped at the last moment is now seen by everybody or by nobody. Some were seen and hurt nobody,
  and some hurt without being seen.
- A guest whose game or connection paused while the host went from a run to the title screen and straight into versus or a
  new run could keep its old wizard, with the arcana of the last run.
- An arcana with charges that you pressed in the very moment a charge came back was sometimes cast without you seeing it.
- The lightning boss no longer strikes once more on guests' screens before he dashes to his drum or his chains, and his thunder comes from the same side as on the host's.
- The last boss no longer seems to dash on guests' screens when he does not.
- The small balls around the last boss's chaos balls fly off the same way on every screen.
- A wizard that falls raises its dust as its knees and its body reach the floor, not at once, on guests' screens too.
- Guests no longer see a small blast beside a flame archer that was stopped before it drew its bow.
- The fire boss's trail of fire begins in the same place on every screen.
- A guest's Aqua Prison no longer fails to happen on the host when a relic upgrades it, or stops doing so, just before the cast.
- A friend's wizard no longer drops into a pit for a moment on a guest's screen when an enemy appears beside it.
- A wizard that heals itself with a full meter while it is stunned (with the relic that heals instead of a signature) is now heard and seen doing so by its friends too.
- During slow motion a stunned wizard could stay stunned for half a second longer on a guest's screen than on the host's.
- After several blows in quick succession a wizard was stunned for longer or shorter on a guest's screen than on the host's, and each stun
  lasted a frame longer.
- A guest saw "!" over a wizard with the relic that finds platinum on the map at other moments than the host, mostly where nothing
  lay. Now it appears on every screen when platinum was found.
- A guest who came back after losing the connection could be served by the doctor of that floor again, and lost an arcana for nothing.
  The doctor and the banker now remember whom they have served.
- A guest's wizard is no longer drawn back when its player stops running just as it gets fast.
- The familiar of a relic charges at an enemy on every screen when it does on the host's. On a guest's it could do so late or not at all, and splash somebody on its way back.
  It also charges the same way everywhere: it could strike to the opposite side on a guest's screen.
- An enemy that is hit in the very moment in which it strikes has struck on every screen or on none: a summoner's orb, an archer's bow, a frost lancer's beam
  and a blob that bounces off a wizard could differ on a guest's screen.
- The same for thrusts, charges, lunges and volleys of lancers, knights and rogues: a guest could be hurt by one that its screen never showed.
- The arrow to a friend out of sight no longer lies on your own relics under the health bar.
- An expression above a wizard no longer lies on a friend's name for a moment when the name jumps to another place.
- Very long player names are drawn smaller in the lobby, beside the health bars, in notices and in the line about the winner. Before, they could lie over other words or go off the screen.
- A wind knight that turns a blow aside in the middle of its slash no longer slashes on guests' screens after that.
- The traps of a wind archer go off on every screen when they do on the host's, also two at once.
- The air boss's twisters, and the arrows he shoots after running up to a wizard, start at the same place on every screen. On a guest's screen they could start some steps away from where they hurt.
- The air boss's line of fire points the same way on a guest's screen from the start.
- Phantom Knights strike from the same side and as often on every screen. After the first strike they drifted apart, and a friend
  could see one strike the air after its enemy was gone. That holds too when their enemy dies before they are done.
- A Phantom Knight also vanishes at the same place on every screen. After its last strike it could run off another way for a friend.
- A Water Minion that is pushed as it strikes shoots from the same place on every screen.
- The shots of a Water Minion and a Fire Minion fly the same way on every screen, on a bad connection too. They could go a few degrees beside.
- A shot that meets somebody's minion, turret or seeker ends there on every screen or on none. It could vanish at a minion for you and
  fly on for the others.
- A defeated enemy slides the same way on every screen.
- The pillars of Chaos Cluster go on striking on every screen when they do so on one. One that touched somebody on a guest's screen only no longer burns on there with a strong last blow.
- Flame Trap, Air Trap Dash, Sword Storm and Bolt Claymore go off or break on every screen when they do on the host's. Ion Spike, Wind Falcon,
  Creeping Tendril, Dragon Stomp and Earth Wheel go for, or stop at, the same ones everywhere.
- When the signature Sword Storm of chaos is cast again while the first still falls, the swords come down on the same places for everybody, also when somebody's game stutters.
- The swords of a Chaos Sword Storm fall at the same time for everybody, also when a game stutters or stands still for a moment. Before, blows could come almost a second after the sword.
- Close to a wall, the signatures of Chaos Beam, Vacuum Shot and Chaos Drop and the chess pieces no longer have one more or one fewer on one screen than on another.
- A sword of the enhanced Sword Storm no longer shatters on a guest's screen in the middle of its last flight.
- A guest's own phantom orb that finds nobody any more bursts where the host's does, not a little beside it.
- Guests see it too when a friend's ghost notices a soul that an enemy has dropped.
- Guests see the emotes and the dance of every friend's ghost. Until now only the host and the ghost's own player did.
- An emote that a ghost shows just after its wizard fell, or just before it gets up, is seen by everybody or by nobody. It used to show on some screens only.
- A friend's shot that only a guest's screen saw touch an enemy, or meet a boss's arrow, no longer bursts there while it flies on for the others.
- Your own shot no longer vanishes on a guest's screen at a boss's arrow or an enemy's shield that it only met there. It flies on and ends where the host's does.
- Your own shot that met another shot no longer flies on through the next opponent or enemy it reaches, to burst behind while that one is hurt all the same. It ends there, as on the host's screen.
- When a touch kills an enemy, what comes with it is there on a guest's screen too: a boomerang's spark and turn, a sword that sticks, a fire bomb or burst of a relic, a shot thrown back,
  the rock of Grasping Earth. A minion whose summoner dies in that moment is no longer unseen.
- A Wind Ball, Vacuum Flame, Water Ball, Current Burst or boulder that touched somebody on a guest's screen only no longer goes off there by itself: it flies on, as
  on the host. The bomb of Explosive Charge, the whirl of Tornado Kick and the poison pool of the signature Poison Bolas go out in that case, and Earth Drill
  no longer holds the guest's wizard.
- The same goes for a Wind Ball or Vacuum Flame that touched a pot or an icicle on a guest's screen only.
- An Ice Wave, Vine Wave or wall of fire that a wizard casts on the move goes the same way on every screen, so it no longer stops at a wall on one screen that it passes on another.
- The pillar at the end of a friend's or your own Void Shift strikes as often on a guest's screen as on the host's when the enemy it met has just died.
- Your Frost Surf ends for everybody when your board hits somebody on your own screen. Before, you could go on riding on the host's screen for up to two seconds, and your next arcana missed.
- Where two enemies stand side by side, the lightning of a Current Burst and a Poison Bolas go for the same one on every screen.
- A friend's Poison Bolas no longer winds itself round somebody on your screen whom it missed on the host's.
- A friend's Phantom Rogue, Piercing Shock, Chaos Ball, Bolt Claymore, Earth Wheel and the arrows of Air Channel Dash no longer stop, burst or strike once more on your screen at somebody whom they missed on the host's.
- A Blazing Blitz that runs into the body of an enemy that has just died no longer ends on a guest's screen while it strikes another enemy on the host's. The small balls of a Chaos Ball turn to that other one too. Nor does it strike a last blow there at one that somebody else has just killed.
- When a corner holds you on the host's screen during a Whirlwind, Whirlpool or Frost Surf, you no longer go on beside that place for up to a second on your own.
- The needles of a Chaos Ball that is held until it is full fly the same way on every screen. Sometimes each volley went where the next one did on a friend's screen.
- Chaos Ball has as many needles on every screen, however close to one of its pulses you let go and also after a hitch as you cast it, and the ultimate of Thunder Fan as many
  bolts.
- A charging arcana that you tap and press again while somebody's signature slows the game down is held as long on every screen.
- Enemies that another enemy had summoned counted as defeats on a guest's screen, but not on the host's: there the relic that
  raises damage with every defeat, the outfit that grows and the vampire set ran ahead.
- Effects that a relic shows around its wizard are hidden and shown again together with every wizard. Those of the third and fourth were not.
- Water Bounce, Circle Strike and other arcana that repeat while held keep their pace on the other screens when a player's game runs at 15 to 25 frames a second.
- The relics that want seven arcana of one element (or seven of chaos) count right on every screen, the host's too, when a friend swaps an arcana
  with the spare one. Their aura and bonus could come on with only six, or stay off with all seven.
- Guests see the spark and the short stop of a parry.
- In versus the gust of the wind aura relic no longer flies off on a guest's screen when it stays at its wizard on the host's.
- The relic that parries a blow by chance does so on every screen when it does on the host's, with its burst of stones and its sound.
- Strong enemies and bosses drop their armor and put it on again on a guest's screen when they do on the host's. A super mage often kept it,
  and others stood there without it for seconds.
- Killing many blobs at once no longer stops the game for everybody for seconds.
- A guest's wizard that a blow throws across a pit no longer falls into it when the host's flies over, and flies back from a fall without
  jumping back and forth.
- What an arcana does after it has struck somebody (the bolts of Piercing Shock, the strikes of Tele Strike, the bombs of
  Explosive Charge and some twenty others) shows on every screen, also when it struck only on the host's.
- A Blazing Blitz or Tele Strike that met nobody slides on for everybody. A guest whose screen had seen it meet somebody saw it strike on at nobody meanwhile.
- When a friend's Flame Wolf hits somebody and ice or a blow stops the friend in the same moment, you still see its burst.
- A Vine Jump leaps to the same enemy on every screen, and a Flame Punch, a Blazing Combo and the signature of Freezing Lunge stop at the same one.
- The leap back of a Flame Punch is equally long on every screen.
- A signature used in the very moment of a blow no longer breaks off and begins a second time on guests' screens.
- After a hitch, a guest whose dash or lunge the host did not take goes straight back to its place, not in two steps.
- A guest who is hit in the moment of pressing Heroic Leap no longer stands up to three units from where the others see them after the stun.
- An Ice Lance that breaks at a boss breaks there on every screen.
- The speed and the shorter cooldowns that Babylon Scales gives are the same for every player's screen.
- The spell book, the wardrobe and the relic chest blink and snap at the same moments on every screen, and the chest is open or closed for everybody, also right after the room appears.
  They also open, close and greet on every screen for whoever uses them, with their sounds; before, only on that player's own.
- The mirror, the jukebox and the bosses at the ending also move on every screen for whoever speaks to them. Which album plays stays your own choice.
- Merchants and other people turn to whoever walks up to them on every screen; before, a friend seemed to speak to their backs.
- Brooms in the hub no longer stand still at first for a guest who has just joined.
- An enemy that dies in the middle of a dash or a leap lies where it does on the host's screen.
- A lancer no longer jumps, and a ghoul or knight is no longer heard swinging, in the moment in which it falls on a guest's screen, if the host's never did.
- After a short stutter of a player's game, that player's phantom knights and archers strike and shoot as on the host's screen, and its
  volleys, tornadoes and hammers fly the way they were aimed.
- Fast enemies no longer jump ahead on a guest's screen after a short stutter of the game or the connection.
- The burst of air when a wizard gets fast after running for a while shows on every screen or on none.
- Something the host had sent just before you left a game could still take effect at the title screen or in the next game.
- The host can use controller, keyboard and mouse in turn, and a controller that was unplugged works again. Before, only the device
  the host had joined with moved the own wizard, while friends saw it move by the others too.
- The button that closes a menu no longer makes the wizard dash or cast, and choosing Resume over the run
  results no longer confirms them.
- A guest's pause menu opens when the controller in use is unplugged, as in the game alone.
- Presses in the pause menu no longer go on with, or end, a talk behind it.
- The lines of Online Multiplayer stay in place after a change of the resolution.
- In the Online Multiplayer menu a mouse that only lies there no longer takes the selection.
- A guest with a modified game can no longer freeze the host's game by not reading, or fill the host's memory.
- Strangers can no longer keep friends out by holding the places of those who are joining.
- If a game does not let you in, for example because the versions differ, you are told why on a bad connection too.
- Guests could miss an attack that the host's wizard made just before it was hit (an axe that was in the air on the host, unseen by the others).
- Phantom orbs burst, and the phantom mages of a dash stand and shoot, in the same places on every screen. The orbs could end several units apart, or burst two seconds early for a guest when the host's game was slow for a moment.
- Enemies that go for a wizard's minion, decoy or wall go for the same one on every screen.
- Guests see the portals through which the last boss evades.
- Guests see the last boss's armor break each time that it does, also when he makes two great attacks right after each other.
- When the host's game stutters, a friend's phantom knights no longer strike sooner than the host's, and so at another place.
- After a stutter of your game a phantom knight catches up with the host's. It struck as much later than for everybody else until it was gone.
- Phantom knights, lancers, archers and orbs and homing missiles go for the same enemy on every screen. A knight is no longer lost behind a
  wall on a guest's screen when its enemy jumps to another place.
- A guest no longer gets stuck behind the loading screen for a whole floor, which could happen when a run started over.
- Boss rush, harder runs, random builds, the choice of the first area, the jeweler's gold and starting the run over count for
  everybody, whoever pays for them. Before, they happened only on the screen of the one who paid. The host's game decides whether
  they are available, and who says yes too late keeps their gems.
- With random builds every wizard gets one build, out of its own player's save. Each screen used to show another one.
- A guest can go to the tutorial through the mirror, and takes everybody along.
- An outfit that the merchant in the hub has altered is altered on every screen, also for somebody who joins later.
- When somebody buys from the people in the hub or from the tailor, everybody sees the sparkle or the emote. Guests who bought
  in the hub did not see it themselves.
- The cursed merchant in the hub sells one relic per party, as it should.
- Guests get the win over the last boss, and the arcana for it, also in later loops and in a boss rush, where he does not speak
  between his forms.
- Guests see enemies burn and see them slowed, shocked, poisoned or rooted, also when they join in the middle of it. Only their health went down before.
- Guests see the bursts of the relic that spreads burning, freezing, poison, slowing and shock, and the frost, lightning, poison and wind auras strike
  whom they strike on the host's screen.
- A guest who falls off the arena in versus comes back at the right place at once, instead of being moved there afterwards or dragged back for a moment.
- Water shots that bounce off an icicle or another thing that breaks fly on the same way for guests.
- Several arcana aim, bounce and last the same on every screen, and the people in the hub wear the same clothes on all.
- The lamps that call the last boss's third form look the same on every screen, and every player can break them.
- A friend who joins or comes back sees what stands around the others and on the floor: swords, rings, wards, traps and clones, and their own relics rest or work for as long as they should.
- A friend who joins on a floor or after the ending is seen arriving.
- Traps that are striking as a friend joins do so on that friend's screen too. They looked quiet for up to two seconds and hurt all the same.
- Other players' wizards no longer cast a spell now and then that never happened, for example right after a hit.
- A boss no longer attacks guests who are still reading its speech: the speech ends for everybody when the host is through. A guest who
  has read it first waits.
- Once a boss fights for the host, a guest's entrance scene is cut short: the guest can move at once and no longer
  stands still while the boss hits it.
- In the ending, the bosses no longer talk several times at once, which could leave a wizard unable to move.
- The relic that makes all arcana ready when health is low no longer goes off on a guest's screen alone while the wizard still has enough health.
- The glow of the outfit that gives lost health back no longer goes out on a guest's screen before the health is back.
- Its sounds no longer stop early there either, and the glow is seen on every screen when a wizard gets up and its health comes back at once.
- A healing potion heals every wizard by the same amount on all screens. For guests' wizards it was always 50.
- The clock, the times on the summaries and in the list of best runs, and the counter of defeated enemies are the same for everybody.
  The results show guests the time of each floor too.
- The map is shared: a friend who joins late or comes back sees what the group has already explored, with the shops found and
  their shortcut portals, which lead to the same places for everybody. Relics that count the explored part have the same strength on every screen.
- A shop that only a guest's screen had come near was marked on that guest's map alone, with a shortcut portal that nobody else had.
- The pillars of the Root Shield relic rise at the same places on every screen.
- The epilogue shows the same merchants on every screen: all that somebody of the group has dealt with, also for a friend who joined during the credits.
- The museum of the epilogue shows the same run on every screen, also to a friend who joined during or after the credits: the winner's
  outfit, arcana and relics, the other wizard and the time.
- The cursed relic in the hub is gone for a friend who joins after it was sold.
- In the hub, guests are no longer stopped by crates they cannot see, when they have unlocked the boss rush and the host has not.
- With three or four players, the hits and kills of the third and fourth player count as theirs: they charge the signature, set off
  relics that act on a hit or a kill, and show in the statistics after a floor.
- Who defeated an enemy is the same on every screen, also when it burned to death: the outfit that grows with every defeat and the
  relics that act on one used to go by the last hit each screen had seen.
- The zone in the water arena that charges the signature arcana works for the third and fourth player without an error, and a guest's
  signature no longer shows ready there too early.
- Practice dummies are the same on every screen: where they lie, their ice and flames, the numbers, and when they go back to their place.
- Relics that charge or drain the signature when you evade, parry, are healed or are hit no longer count twice on a guest's screen, where the
  signature could glow ready for a moment without being so.
- Relics that work for the whole group no longer stop when one of three or more carriers drops theirs while two still have it.
- With three or four players, the red border appears only when your own wizard is hit, and in versus the camera zooms out for everybody.
- An enemy that dies on the host in the moment it appears no longer causes an error on guests' screens.
- Where two unlike plants stand on the same spot and one is broken, it is the same one on every screen. A friend could see the wide one gone and the tall one left, or the other way round.
- Where two plants stand on the same spot, a guest no longer keeps one of them, in the way, after both were broken, and the other way round.
- A guest's signature that was ready again on their own screen only could be used there a second time, without any effect for the others.
  Such a meter now goes out after half a second.
- The relic that heals for a full signature meter also heals a friend's wizard when they only tap the button in the middle of an arcana. Before, the heal was taken back.
- A friend who taps the basic arcana quickly no longer swings once more on the other screens than on their own.
- A swing right after the last one of a combo no longer goes missing on the other screens; on the host it did no damage then.
- After the host's or a guest's game stood still for a moment, what wizards and enemies set up (a Whirling Axe, a Void Shift, walls of fire, water and vines,
  wards, traps, fields, decoys) lasts as long on every screen, and cooldowns that begin only then begin at the same time.
- After the host's or a guest's game stood still for a moment, the closing boxes of the lightning boss strike at the same moment on every screen. The box could look harmless for up to a second after it had struck.
- A friend's fire arcs burst at every crate they break, also when the crate broke by the other game's word first.
- A friend who strikes at an enemy right in front of them no longer steps through it and slides back.
- A boss who is hit just as he rushes off leaves his burst of fire or wind on every screen, not on the host's alone.
- A friend's wizard that you freeze or strike looks to the side that it looks to on the host's screen, and no longer turns twice.
- When you break an icicle or a crate in the moment in which it catches fire, you hear the flame as the host does.
- And if another one stands close beside it, that one no longer burns in its place on your screen.
- A friend's wizard that is frozen again and again no longer breaks out of the ice for a moment on guests' screens.
- Guests see and hear the ice break around an enemy that is hit again right after it was frozen.
- Whether a healing orb or a potion heals double is the same on every screen.
- The number and the sound when a relic heals a wizard are the host's on every screen. A guest could see heals that never happened.
- When a super rogue or a super summoner heals itself, guests see and hear every heal. One was missing each time.
- A super rogue that is hit while it hides comes out of hiding on every screen. Guests saw its outline stay and its aura missing for up to two seconds.
- Guests hear a blob roll off also when it is hit just as it starts.
- The ice boss's lances, the last boss's beam and the fire boss's barrage begin at the same place on every screen, also if he is pushed just as he makes them.
- When an orb of the ice boss's great barrage hits a guest, all shards of it fly on. On the guest's screen one of them broke at the wizard at once, without hurting.
- The last boss looks the right way on every screen when he is stunned right after he has turned.
- Enemies that find nowhere to go show the same picture on every screen, as a laser orb that is stuck in a wall.
- The air boss shoots an arrow at each of its balls of wind on every screen. Now and then a guest's ball burst too soon and one arrow was missing.
- The relic that sometimes leaves the signature charged decides the same on every screen. A guest could lose the charge for a moment, or have one for a
  moment that was gone on the host.
- The relic that grows with each boss beaten unhurt is worth the same on every screen, also after a friend came back into the fight.
- The relic that makes the signature stronger with each use no longer counts a use on a guest's screen that never happened.
- A friend's signature that is used the moment it is ready is the signature on a guest's screen too, also when that screen runs slowly. It could show as the ordinary arcana.
- An arcana that you swap for your spare one and use at once is the new one on every screen. For a quarter of a second it could still be the old one for everybody else, and for a guest that was the one that counted.
- A Thunder Anchor that lands in the moment you get up again strikes on your own screen too, as it did for everybody else.
- An arcana that you swap in while the last one is still being cast, with the button held, goes off on every screen. It could go off on your own screen only.
- A leap that has landed strikes on every screen, also when its player casts the next arcana right after it. On a screen that was a moment behind, the next arcana cut the leap before its blow.
- An arcana that you cast and swap in the same moment is the one you cast on every screen. The others could see the new one instead, and for a guest that was the one that counted.
- The water of an Aqua Cooling that a hit stops before it works no longer lingers on guests' screens, and an upgraded one no longer makes the other arcana look ready 1.75 s too soon there.
- **Everything reaches the other players up to 15 ms sooner**, in both directions: messages used to wait in the network library.
- **Enemies no longer jitter on guests' screens** when the connection is restless, and dashes of enemies run more evenly.
  After a hitch of the guest's own game they no longer run a little ahead for two seconds and slip back when they are hit.
- A guest's wizard that dashed or lunged although the host's could not is back at once when it is over. It could slide on for a quarter of a second first.
- After a fall a guest's own wizard comes back at the host's place at once. It came back up to a step beside it and glided there.
- A wizard whose signature is ready keeps its glow after a portal inside a floor or a Chaos Dash. The glow went out although the signature was still
  ready, sometimes on one screen only.
- On an unsteady line a friend's wizard no longer stands up for a moment between two blows that follow each other at once.
- Guests no longer miss the portal in which a wizard comes back from a fall when a blow meets it at that very moment.
- Guests see the portal in which the second wizard arrives, also in the museum of the tutorial.
- When the crown that saves a wizard from death once in a level has done so, guests see it as used up. It looked as if it could still save them.
- A relic that is given away while its short bonus runs (speed, armor, critical hits, damage, dashes) takes the bonus with it on every screen.
  The bonus could stay for good on one screen only, and a wizard then moved faster for the host than for its own player. The critical chance of the relic that empowers the basic arcana goes too; it always stayed.
- The great tornadoes, the second ball of the great Fireball, the rows of the great Earth Cascade, a thrown hammer and Chaos Weapons go the way their player's
  screen showed. When the player turned meanwhile, they came down up to 12 units away for the others.
- When a blow stops a guest's cast, the Chaos Weapon that the cast had let go comes back to its wizard, as the shot of that cast went out already. It flew off on the guest's own screen only,
  and the guest saw too few around itself from then on.
- Chaos Weapons whose time is up fly the same way for everybody, also when their wizard has fallen or turns round in that moment. They could strike up to 28 units apart.
- A Chaos Weapon that is let go beside a wall no longer bursts right there on one screen while it flies on for the others.
- Chaos Weapons that a cast lets go fly along the same line for everybody. They set off up to 0.7 units apart, so that one could burst at a barrel or the edge of a wall that it flew past
  on the other screens, up to 12 units further.
- A Shock Whip that missed on the host's screen no longer slams down on a guest's.
- Beside a wall, the great meteor storm, Flame Trap and Throw Boulder come down in the same places on every screen.
  This now holds for each meteor of a storm whose middle the host corrects, and for a Shatter Stone.
- Beside a wall, the empowered or signature fire wall stands where the host's does, and the next flames of a fire wall or a fire cross go on from the right place.
- A blow in the very moment in which a guest casts a signature no longer sounds as if the new shield had taken it, though it had hurt.
- A wizard whom enemies push along moves evenly on the friends' screens, no longer in jerks.
- When a dash or the signature cuts a volley short, the other screens no longer show one shot more than its player fired.
- A friend who joins or comes back sees which enemies are charmed and fight for you, which arcana a Chaos Nullifier has locked, and the buff that a wizard has at that moment.
  A charmed enemy could look like a foe there for up to five minutes. What ends early ends there, too.
- A friend who comes back in the middle of a versus match sees the rounds won so far.
- Hosting over TCP can no longer freeze when a friend joins just as another one's input arrives.
- Who joins in the middle of a versus round sees that round as it is and is told that they play from the next one. They saw a countdown to "Round 1" of their own.
- In the duel after a boss everybody is free with the host's bell. A friend could be free up to a quarter of a second before the host.
- The bell of a versus round rings at the same moment for everybody. On a friend's screen it could ring up to about a second before the host's, above all in the first round.
- The arcana in the results of a run are no longer cut off for two players on a 4:3 screen.
- Shots that a wizard fired on another screen after it had fallen on the host's go out, instead of flying through their target.
- An explosive barrel that was knocked away explodes in the same place on every screen.
- An arcana cast right after coming back from a pit no longer shows on guests' screens without having happened.
- Each shot of a guest's volley flies the way it did on that guest's own screen, also when the player turns between two shots.
- The spark and sound of a hit on an enemy that has just teleported or leapt are at the enemy on guests' screens too, not where it came from.
- The blow that kills an enemy shows its spark on guests' screens too when their own copy of the attack did not land it.
- A blow that also shocks, burns or poisons an enemy shows its flash, spark and sound on guests' screens too when their own copy of the attack did not land it.
- A volley that ends because its wizard falls into a pit has as many shots on every screen.
- A wizard that a closing room pulls in no longer falls into a pit on another screen on the way.
- A wizard that fell into a pit on a guest's screen only stands up again at once, instead of being gone for two seconds.
- Relics that count your unlocked arcana work for guests with arcana the host has not unlocked.
- Guests can store and equip loadouts. They could not get to "Yes" in that question.
- Relics that grow with platinum show the right strength for every wizard on every screen.
- When a friend talks with the doctor or trades with the banker, everybody sees how they react.
- With a controller, picking something up or buying it no longer shows a blow of your wizard on the screens of guests. Nor does taking a
  portal to the next floor on the guest's own screen.
- Gold that a friend picks up in the moment you trade with the banker is no longer lost.
- If a friend spends the shared gold in the moment you trade with the banker, you are paid for what was left. A guest used to keep
  platinum that nobody had given gold for.
- When a guest loses the connection in the moment of a purchase, nothing is paid for that they did not get, and nothing comes for free: with the cursed
  relic, an altered outfit, the tailor, and everything somebody buys for the whole run.
- While the host has not answered a guest's purchase for the whole run, the dialogue stays. If the answer is no, it sounds and looks like in the shops.
- A guest with a changed game can no longer trade with the same banker again and again and empty the group's gold.
- The lightning of a thunder summoner's minion, and its mark on the floor, are always shown on a guest's screen, and go the way they do on the host's. At times only the hurt was there.
- The lightning of a thunder rogue that drops onto a wizard strikes where the host's does. On a guest's screen it could strike one wizard while the other was hurt.
- The beams of Chaos Beam and circles of chaos go on burning on every screen when they do so on one.
- When a beam of the last boss touches a wizard, that same beam ends at the same time on every screen.
- The spin of a Wind Minion is seen and heard on a guest's screen also if a new cast replaces the minion at that moment.
- On a guest's screen a fire, water or lightning minion whose time is up no longer attacks once more.
  Such a shot could still fly on when that last attack had just begun, and leave its smoke behind.
- The likeness of ice that Ice Dash leaves behind breaks on every screen when a blow breaks it on the host's. It could stand on for a guest while the enemy
  beside it was already frozen.
- A Water Ball that grazes a crate or a pot ends at the same place for everybody. It could burst 4 units further on its own player's screen.
- The signature Water Ball, Charged Arrow and Chaos Ball show what they do after a hit also if a guest's own had just flown past its target.
- A trade with the banker reaches everybody, also with a relic that turns platinum into gold or damage.
- With the relic that fills a shop's shelf again, the slower of two buyers, or a guest who pressed twice, could pay for the new goods
  without having seen them. Such a press buys nothing now.
- When two wizards carry a relic that fills shelves again, one new thing comes for one that was sold, not two at the same place.
- On a very bad connection two players could each get the one cursed relic of a run.
- When a shop or somebody in the hub says no to a player, everybody sees the sign and hears it, and everybody sees the shopkeeper's face when
  somebody buys with gems. The shopkeeper is pleased on every screen also when the shelf is filled again at once.
- A healing potion that a relic puts up again sparkles on every screen, not only on the host's.
- The body of a defeated enemy comes to lie at the same place for everybody. Phantom knights that hunted it ran on to another place on guests.
- Statues, rubble, cracks and paths on a floor are the same on every screen.
- Guests' button presses no longer reach the host later and later (seconds to minutes) on
  connections with higher ping.
- A packet lost on the way no longer delays button presses, hits and purchases by up to half a second or more.
- A guest's last hit of a held attack no longer goes missing on the host when the button is let go just as that hit begins.
- Guests see the stars over an enemy that is stunned for long. They no longer see them over one that is not.
  A second, weaker blow in the same moment no longer hides them.
- Skills of archers go the same way on every screen, also when the archer was drawing its bow just before.
- Guests see an enemy that attacks as soon as it has come out of its card. The orbs of a super summoner no longer come out too early for them.
- The attacks of earth spirits, the lightning boss and others go the same way on every screen, also when one player has turned the shaking of the screen off.
- A portal or shop at whose edge a wizard stands reacts on every screen, or on none.
- A wizard that a room pulls in looks the same way on every screen.
- A guest's wizard that is turned by only a short touch of the stick, standing or while it steers its Sonic Booms, stays turned. Often it turned back by itself a moment later. And a friend's wizard no longer looks another way for a moment after such a touch. After a hitch, a friend's swing of a Sonic Boom no longer points to the wrong side.
- An enemy that is hit in the middle of a flurry of stabs, slices or shots has made as many of them on every screen.
- Guests see and hear the frost lancer's beam also when the lancer is hit in the moment in which it fires.
- The minions of an enemy summoner shoot and dash the same way on every screen. A lightning minion's bolt could go 30 degrees another way for guests.
- A mage that began its spell right before the last wizard fell casts it on every screen.
- A mage, an archer or a lancer that has just been killed no longer makes one more fireball, shoots or jumps on a guest's screen, also when that guest's game has just stood still for a moment.
- A laser orb that is killed as it begins to charge no longer shows its lasers on a guest's screen.
- When a player's game stutters while the attack button is held, friends no longer see one swing more than that player made.
- Guests see and hear the start of three more attacks also when the enemy is hit or killed right then: the second dash of lancers and knights, the super lancer's
  jump and the super archer's fan of arrows, which hurts.
- An orb of a summoner that is hit just before the end of its rush no longer raises dust, with a sound, on guests' screens.
- The boomerang of a flame archer that has died bursts at the same place on every screen.
- A super rogue's clone that comes back to lunge does so from the right place on guests' screens, with its smoke. Sometimes it lunged from where it had been before.
- The super rogue vanishes in smoke where he stood. On guests' screens the smoke was where he came out again.
- Guests see the swirl of a wind knight that dashes off in the next moment. Its wave no longer hangs in the air after it is hit.
- A blow that freezes and shocks a wizard at once shows both on guests' screens. The shock was missing.
- The last fire arc of a volley that a blow cut short bends to the same side on every screen.
- The gust of an Air Spin no longer vanishes on a guest's screen at an enemy shot that it did not meet on the host's.
- A guest sees how much is left of an enemy's shield. The last boss's shield stayed full on guests' screens and never broke.
- A guest's own wizard falls into a pit when the host's does, also when it stood a little short of the edge.
- The same when it falls twice within a moment: it stayed up the second time and cast spells that never happened. It also falls sooner after the host's.
- Letting go of a held basic arcana, or of one that casts again while held such as Water Bounce, no longer shows, or on the host strikes, one
  swing or shot more than its player saw.
- A wizard's shield is the same on every screen. A guest could keep a point of shield that the host did not have, or lose one.
- Guests no longer miss the glow, smoke and puff of air of enemies' dashes and teleports: very short ones, ones that a blow or death ends
  at once, and those during a stutter of the host's game.
- The outfits Hope and Patience have the powers that their player's own save has earned, on every screen. Each game went by its own save, for everybody.
- A boss that falls a moment before the last wizard is beaten on every screen or on none. Guests could miss the victory that the host saw.
- An enemy that attacks a chess piece, decoy or wall just as it breaks strikes on every screen. On a guest's it only went through the motion, without turning or striking.
- The tailor: a guest's better outfit had no effect, because the host did not know of it, and nobody saw a friend's. It now
  counts on every screen, also after a reconnect, and costs the group's gold and the wizard's health.
- Two wizards in the outfit that grows with every defeated enemy no longer take each other's level. Each has its own, and
  a player who comes back or joins later sees how far it has grown.
- The doctor's relic for a guest that joined a group of relics at once was missing on everybody else's screen, the host's included.
- A merchant's token that a guest drops lies on the floor for others. It used to vanish.
- A guest with a changed game can no longer give itself upgraded or extra signature arcana, a better outfit without paying
  the tailor, or any relic it likes.
- Another player who turns while firing several shots in a row now shoots in the same direction on every screen, except when the connection is late.
- A guest's quick tap just before the cast before it ended on the host was lost there: the guest saw a cast that never happened.
- An arcana pressed near the end of another one, whose cooldown was just over, or as a blow landed, could be missing on another player's screen for good when the
  connection dropped a few messages in that moment. It is cast there too now.
- A signature pressed in the very moment its meter filled, or a spell pressed around a hit, could be another spell on one screen than on
  the others, or be missing there.
- A guest that casts its signature right after a hit cut its Chaos Dash short comes back to its place at once. It could stand two units beside it for half a second, on its own screen and its friends'.
- The last arrow of a volley that a guest cut short with a dash or a signature arcana could fly on the guest's screen only and hit nobody.
- The storm of a guest's Mortal Coil signature no longer rages on that guest's own screen when a blow stopped the wizard just before it, and the late blast of an upgraded Thunder Drop goes the same way.
- When a blow stuns a wizard in the middle of a cast, shots that it no longer fired do not go on flying on a guest's screen.
- When a wizard is hit right after a leap or another late strike landed, guests see that strike too. It could hurt somebody without being seen.
- A guest that is hit out of a dash and casts its signature at once is no longer shown up to two units beside its place for nearly a second.
- When the host refuses a signature arcana because its wizard was hit, the arcana keeps the cooldown that still ran. A guest saw it ready too early, and the next press did nothing.
- The homing missiles of the ultimate arcana are as many on every screen. One could hit that a guest never saw.
  The host now fires as many as the guest saw.
- An enemy that appeared just as the party left a level could stand in the next one on the screen of a guest who loaded faster.
- A spell that a guest had just fired is no longer lost when the signature or a dash follows at once, and an arcana pressed in the very
  moment in which the wizard freezes, dies or falls no longer costs a guest its cooldown.
- An arcana used at the very moment its cooldown ends no longer happens on one screen only, or costs a guest the cooldown
  without being cast.
- Whatever fights for a wizard by itself (minions, seekers and the familiars of relics) moves, chooses its target
  and strikes the same way on every screen. The lasers of the big chaos minion, the clusters of Chaos Ward and
  the arrows of Air Sentry go for the same enemies.
- The swords of Chaos Sword Summon stick to the same enemies and walls on every screen.
- Aqua Prison and Ball Lightning catch the same targets on every screen. An Aqua Prison could close around an enemy on the
  host's screen only.
- Boomerang arcana (Shock, Ice and Earth Boomerang, thrown swords, returning flames) turn at the same place on every screen, and
  shots that go on from one target to the next (such as Shock Spear, Volt Splinter and Water Bounce) go for the same ones.
- A Volt Splinter that finds no next target goes back to its wizard on every screen. A guest could see it fly straight out of the room.
- On a computer that shows few pictures a second, shots stop, turn and end where they do on a fast one: the thrown swords of a signature stood up to 3 units off.
- The drills of Drill Fan, Vine Dash and Earth Drill's signature stay in the same enemies and burst at the same place on every
  screen. A guest could see the burst 6 units away from where it did its damage.
- A wizard's earth seekers burst on every screen when they land. A guest could miss the burst.
- Seekers burst at the same place on every screen, and the wave of an upgraded ice seeker goes the same way. A flame seeker's burst
  could stand a unit beside where it did its damage.
- The falcons that Wind Falcon calls as a signature dive from the same sides on every screen.
- Chaos Eraser catches the same enemies on every screen. A friend could see an enemy vanish for good that was still
  there, or the eraser fly through one that it had caught.
- The shared gold can no longer stay different between players after a relic that turns health into gold.
- Gold that pays off the debt of the loan relic now does so on every screen. Guests' debts stayed as they were and grew faster than
  the host's.
- When the host agrees to start the run over, everybody stops at once and sees it. Guests could walk on until the host had read
  the last words.
- A guest's wizard is thrown by a hit to the same place as on the host. It could slide several units the wrong
  way and jump back.
- A standing wizard that an enemy walks into is taken along smoothly on its player's own screen. It stayed behind and
  then jumped.
- A guest's screen no longer puts a wizard beside a wall or a pit by itself while the host's falls or stands elsewhere.
- Guests now see the same colored co-op rings under the wizards as the host, and use the
  game's co-op rules instead of its single-player ones.
- Pressing Confirm on the "join" panel while waiting for the host no longer makes the host's
  wizard copy the guest's aim and attacks on the guest's screen.
- Attacks that strike at random places or in random directions now do so at the same places on every
  screen, for most attacks. Before, a guest could be hurt where nothing was to be seen.
- Shock Lace strikes the same places on every screen.
- The rock of Grasping Earth crumbles on a guest's screen with each blow too.
- Blobs that split: guests see every small blob, and each begins where it does on the host.
- A summoner's seekers go off on guests' screens too.
- A pinata that gets up again does so at the same moment on every screen, with its portal. Guests could see it too early or not at all.
- Relics that do something by chance (meteors and lightning, explosions, bombs, charms, empowered arcana, free dashes and
  others) do the same for everybody, in most cases.
- Chests and shop shelves now hold the same things on every screen.
- A crate, pot or barrel that breaks on one screen now breaks on every screen.
- The drill of an earth lancer no longer strikes crates and pots beside it on a guest's screen before it turns.
- A shot that ended on a crate, pot or tree for the host could fly on through the place on a guest's screen, if the thing was already broken there.
- The other way round too: a guest's shot that ended at a crate, pot, icicle or tree could fly on for everybody else and strike what stood behind.
- Barrels, mine tracks, wall lava and moving spikes are the same objects on every screen.
- Plants stand at the same spot on every screen, and a doorway is barricaded for everybody or
  for nobody.
- With 3 or 4 players: the duel after a boss, the level summary and boss intros no longer get
  stuck or misbehave.
- On a slow connection, wizards no longer jump aside for a moment when a versus round starts.
- Joining or rejoining in the middle of a floor no longer leaves the player waiting.
- Someone joining in the middle of a run no longer empties the group's gold.
- Guests see the level summary and exit portals as the host does.
- Grabs, pulls and pushes move a wizard the same way for everybody.
- The rock of Grasping Earth is around the same enemy or wizard on every screen. An upgraded one also strikes as fast and holds as long there.
- A wizard that is struck at the very edge of a pit falls on the same side on every screen. On a guest's it could lie the other way for a tenth of a second.
- A blow that breaks an icicle, a crate or the like looks and sounds the same for everybody: splash, lightning, spark and sound.
- Chaos swords stuck in somebody go off at the same place for everybody.
- Hits that a guest's game did not see by itself look and sound right: element, critical and blocked hits.
- Sounds that go on, such as that of Air Spin, a tornado or a fire, no longer stay silent when many others play. The original game has this too.
- The heavy sound of a critical hit comes with the same blows on every screen as the critical number, and with the same broken crates.
- In versus the portal through which the arena gives an arcana opens at the same place on every screen, the card hops out of it for guests too, and no portal opens for one that a player put down for another.
- A mage that teleports, and a super rogue that hides, come out at the right place for guests. About one time in ten the portal or smoke and the sound were where they had gone in.
- When a friend runs into a crate, a pot or a plant, spark and sound come from where they touched it, not from its foot. The sound of a blow that a shield throws back comes from the shield.
- The waves of an earth zone lie the same way on every screen.
- Guests hear what the host hears where it was silent for them: an arcana dropped in versus, blows on the shield of a boss, some shots that burst, and the heal at the start of a boss duel.
- After a short pause of the connection, as on Wi-Fi, a guest's own wizard glides to its right place instead of jumping there.
- When the host's game stands still for a moment while a guest runs, the guest's own wizard is back at its right place in about half a second. It ran up to four units beside it for a second or more.
- A Heroic Leap or a Flame Punch that hit somebody on a guest's screen only, because they evaded on the host's, lands where the host's does. It flew up to five units beside it and jumped as it landed.
- A Heroic Leap no longer carries somebody through the air on a guest's screen whom the host's left standing, because it missed them or their shield was up.
- A Wind Slam, Earth Jump or other leap that began just after a blow or a stutter lands where the host's does. It flew up to three units beside it and struck there.
- When a blow stops a wizard just before it calls its seekers or minions, they go at once on the guests' screens too. They stood there for two seconds.
- A guest's wizard that fell into a pit far from its friend comes back beside the friend at once. Before, it could first appear at the pit again.
- When an enemy blocks a guest's wizard, or pushes it along, only on the host's screen, the wizard now glides the short
  way back. It ran on and then jumped back.
- A boss that dashes into a guest's wizard takes it along at once, instead of the wizard jumping after it.
- A boss that dashes into the host's wizard in the middle of a cast takes it along on guests' screens too. Its Fire Bombard or Lightning Sword could strike two units behind there.
- A strike of Lightning X-Strike that meets a stronger shot flies on to its corner and bursts there for everybody. On guests' screens it stood still and burst beside that place.
- A guest who lands on an enemy is no longer pushed to the other side than on the host and carried off by it.
- A guest whom the host's game moves elsewhere just as the wizard comes back out of a pit no longer lands at the old place first.
- An enemy that a blow throws no longer takes a wizard along that it did not touch on the host. In a slow moment a guest slid up to three units aside and back.
- A dash no longer goes the wrong way on the other screens when its player turns around right after it.
- Whirlwind, Whirlpool, Frost Surf and dashes without a direction pressed go the same way on every screen, also when a blow turns the wizard at that moment.
- Water dragons burst at the same place on every screen also after the host's game stood still for a moment, the great waves of Ice Wave go the same way, and an Air Sentry's arrows leave from the same place.
- The waves of rock and ice that enemies send after a wizard go the same way on every screen, and a Frost Surf goes on where its player saw it go when the stick is let go.
- Thunder Drop, Chaos Drop, Earth Jump and Lightning Sword cast without an aim (controller, stick at rest, no enemy near) stay on the spot on every screen, as in the original game. The others saw them go up to 5.5 units, and a guest was pulled there. Cast from a button that is held down, they go by the aim they began with, also when you let go of the stick right after.
- With the mouse, those four also stay on the spot on every screen when the pointer was close to the wizard at the press, and leap when it was not, however fast the pointer moves on.
- After a lost connection, arcana that you or a friend had just cast still recharge when you come back. They looked ready, and casting one then did nothing.
- Someone who comes back during the last boss's lunge sees its marks on the wizards it hurts.
- Survival rooms no longer open on a guest's screen when another room is cleared.
- When a switch or a fight turns on timed traps, such as walls of fire, they burn at the same times on every screen.
- Guests see a rogue teleport, with its smoke and portal, and a thunder rogue strike, also when a blow lands right after.
- Traps that go off when somebody steps on them, such as gas and spikes, go off on every screen or on none.
- Floor traps follow the host's timing, and traps that a switch or a fight turns on are on for everybody, also for
  someone who joins later.
- Someone who joins during the fight in a survival room sees its closed gates, and no gates once it is won.
- Someone who joins on a slow computer sees the minions that fight for a friend at that moment. They see an upgraded one, or that of a signature, as such.
- An enemy's swing looks the same way on every screen, and so do the dashes and blows of the bosses. For guests they sometimes went downwards while the host saw them go to the side.
- Someone who joins during a boss fight sees the boss as it is now, without its intro. This includes the last boss, in whatever form, with the barrier of his shield.
- Someone who joins in the middle of a floor sees the ice before a frost knight that has called up its shield, and how much of it is left.
- A guest's dashes and leaps now use that guest's own mouse and aim options.
- A guest playing with a controller is shown controller buttons.
- Closing the game window no longer leaves the game hanging now and then, or standing still for seconds before it goes.
- With three or four players, two wizards no longer sometimes start on the same spot.
- Button prompts and item descriptions of other players no longer appear on your screen.
- Your own button prompt no longer vanishes while a friend stands at a shop shelf, a drop or a portal.
- You can use an exit or call the floor's guardian while a friend already stands there.
- A guest who pressed Interact in the guardian's circle with the equipment menu open no longer calls the guardian on their
  own screen only.
- The host no longer sees a second "Press to join" panel that nobody could use.
- With 3 or 4 players the map on the loading screen shows everybody, each in their own color.
- In versus with 3 or 4 players everybody starts equally far from the others and comes out of a portal.
- After a won run, guests stay in the session through the credits and the epilogue.
- Everybody reads the talks in the ending and the epilogue at their own pace. Guests could not close the one in the epilogue.
- Versus shows the same winner and score on every screen, and names players 3 and 4 correctly. The winner after a run
  is the same for everybody too.
- Wind Slam comes down at the same place on every screen, the ordinary one and the signature. It could be two to five units off on a guest's.
- A guest's wizard no longer pushes a friend's along on its own screen only, while that one is being brought back to its right place.
- In the duel after a boss, a player whose game stuttered as it began no longer stands still for longer than the others.
- After a stutter of a guest's game, a friend's leap such as Thunder Drop begins where it really began, and its lightning field lies where it strikes.
- Leaps, Tele Strike, Thunder Drop, Chaos Drop and the chaos dash go their whole way on a guest's screen: no correction interrupts them any more.
- When the air boss's vortex or another pull ends, a wizard glides the same way on every screen. Before, it could drift two steps aside on one screen only.
- The last boss's fire arcs burst at the wizard whom they hit, not some way behind.
- Guests see the burst of a Thunder Orb that reached the end of its flight, also where their own had met an enemy before.
- A friend's Thunder Orb bursts where it does for the host, no longer also at somebody close to the wizard who threw it.
- Nor does it burst twice in the same place when its flight ends just as it reaches somebody.
- A friend's darts of Shock Volley and Shock Spear fly on when they reach something at the very end of their flight, as they do for the host.
- A guest's own darts no longer burst a second time shortly after their end.
- Whether somebody evades your blow is now the same on your screen and the host's. Your shots no longer end at a wizard who evaded them, or fly through one whom they hit.
- A guest's hits on somebody who may evade show at once. They showed about 0.17 s late.
- The same for Fire Bounce, Water Arc, Flak Field, Blazing Combo, Hammer Throw and the shadows of Chaos Drop. A Fire Bounce that hit somebody on the host no longer flies on across a guest's screen.
- The first fist of a Blazing Combo that carries an enemy along no longer bursts too early on a guest's screen, and then a second time where it really ended.
- A guest who presses the same arcana again just as its cast ends no longer casts it on the host's screen alone.
- The arcana of your signature is ready on every screen when the meter is full, also if you cast it at the very moment the meter filled.
- An arcana pressed during another one no longer goes another way on a friend's screen when that screen casts it a moment later.
- Two buttons pressed at the same moment no longer make a friend's wizard use both on the other screens, one after the other, when it used only one on its player's own.
- A dash and the signature pressed right after each other just as a stun ends now follow each other on the player's own screen too; before, it saw the signature alone, and in another place.
- Two buttons pressed at the same moment and a blow right after: the arcana that was used no longer loses its shots and gets its cooldown back on the guests' screens.
- A dash or cast that a blow, a fall or a death stopped in its first moment is also seen on a friend's screen that had not begun it yet, with what follows it, such as the lightning of Thunder Dash.
- An enemy that is hit out of its ice and frozen again at once no longer stands there without ice on a guest's screen.
- Another player's wizard no longer slips through a gap between an enemy and a wall that it did not get through, and runs on there for half a second.
- Ghosts of friends fly closer to where they are: they were about three steps behind on a guest's screen.
- A friend's lightning dragon no longer strikes half a second late on your screen when it missed a wall that it met on the host's.
- The flame rogue's dash always ends with its explosion on every screen, and leaves its whole trail of fire. On a guest's screen the explosion and the last fires were sometimes missing, and they can hurt.
- An aura or a ring's speed ends on every screen when a blow stopped its cast on the host's. Before, a guest could keep it for its whole time.
- An enemy that burns on no longer flares up again on a guest's screen when the next fire comes.
- The lightning of Electric Aura strikes on a guest's screen exactly when it does on the host's. It could strike at an enemy that was already out of reach, or be missing.
- After a hang of your game, a friend who was hit, cast at once and was hit again casts that spell on your screen too, and is then stunned as on the host's.

## [1.1.0] - 2026-10-11

First public release.

### Added
- **Online co-op for 2-4 players**: hub, loadout NPCs, dungeon runs and floor transitions,
  with enemies, gold, health orbs, relics and shop purchases kept in sync for everyone.
- **Online versus for 2-4 players**: free-for-all rounds (last wizard standing wins), win
  counters for every player, and a rematch/exit choice at the end of a match.
- **Online Multiplayer menu** on the title screen: Host Game, or Join Game by typing the host's
  IP address (remembered for next time).
- **Your own wizard**: every player keeps their own outfit and arcana from their own save.
- **Join mid-game**: players can join, or rejoin after a disconnect, while a session is running.
- **Connection display**: your ping and signal strength in the top-right corner.
- **Version check**: players with a different mod version are told to update instead of
  joining a broken session.
- **Settings** in `BepInEx/config/dev.wol.multiplayer.cfg`: maximum players, network mode, and
  two fairness options (`OwnSnapThreshold`, experimental `InputDelayEqualization`).

### Known issues
- Guests play with their connection's delay; the host does not. Best with low ping.
- In co-op, a few enemy animations and effects may look slightly different on guests' screens,
  and summoned minions can behave a little differently between screens.
- The end-of-match winner text may show "P1"/"P2"-style names for players 3 and 4.
- Tested on Windows. Linux / Steam Deck (Proton) and macOS are untested.

[1.1.0]: https://github.com/SlightlyEpic/wizard-of-legend-multiplayer-mod/releases/tag/v1.1.0
