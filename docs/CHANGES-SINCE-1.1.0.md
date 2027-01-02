# Everything that changed since 1.1.0

<!-- Made by a script from the list of faults: do not edit it by hand. -->

This page compares today's mod with [the original 1.1.0](https://github.com/SlightlyEpic/wizard-of-legend-multiplayer-mod) by SlightlyEpic. That version
brought online play for up to four players, and this one is built on it. For the changes of each version, see the [changelog](../CHANGELOG.md).

*Brought up to date on 2 January 2027, after version 1.9.4.*

## What is new, in ten lines

1. **A lobby:** see who is in, their ping and who is ready. Start co-op or versus from it, and leave without quitting the game.
2. **Three and four players, in co-op and in versus:** 1.1.0 let four play. Now guests also see each other fight, and hits, kills and wins of the third and fourth count.
3. **You come back after a lost connection** by yourself, with the same wizard, arcana, relics and the group's gold.
4. **Steam invites** beside joining by address, also for players with a mod manager.
5. **Far fewer differences between the screens:** guests see enemies attack, and floors, traps, shops and loot go by the host's. Small differences remain.
6. **Your own hits show at once** as a guest, and everybody enters a new level together.
7. **Ghosts and souls for 2 to 4 players,** the tutorial together, and watching the others in versus once you have fallen.
8. **See each other:** names, health, outlines around wizards and, if you like, enemies, arrows to friends out of sight, pings and emotes.
9. **Balanced for the size of your group:** health, number of enemies, stuns, gold, relics and arcana go by the number of players, and the host can change each of it. There are settings in the game, an optional password and an on-screen keyboard for controllers.
10. **Your save is safer:** friends' loadouts, unlocks, deaths and falls no longer end up in it, and your save files are copied before you play online.

Everybody in a session needs the same version. This one does not play together with 1.1.0.

## Key numbers

| What | 1.1.0 | Now | Result | How we know |
|---|---|---|---|---|
| A guest's press until the host has it | 25.7 ms | 19.8 ms | better | Measured |
| - with 200 ms of delay added | 127 ms | 118 ms | better | Measured |
| - with 5 % of the packets lost: average / worst | 33.6 / 71.9 ms | 19.6 / 21.9 ms | better | Measured |
| Until everybody stands in the next level | 13.6 s | 8.7 s | better | Measured, one load |
| Data from the host to a guest, big fight | 41.9 KB/s | 26.7 KB/s | better | Measured |
| Frames a second in versus, no limit set: host / guest | 370 / 366 | 459 / 458 | better | Measured |
| Frames a second in a quiet room, no limit set: host / guest | 370 / 391 | 324 / 313 | **worse** | Measured |
| Frames a second in a big fight, no limit set: host / guest | 145 / 168 | 138 / 132 | **worse** | Measured |
| Frames a second in a big fight, limit of 120: host / guest | 118 / 121 | 113 / 112 | **worse** | Measured |
| The slowest frames of a big fight (1 in 100 takes longer) | 7.8 to 11.1 ms | 12.2 to 14.6 ms | **worse** | Measured |
| Until everybody stands in a versus arena | 0.8 s | 1.0 s | **worse** | Measured, one load |
| Data from the host to a guest, quiet room at 60 frames a second | 8.0 KB/s | 11.3 KB/s | **worse** | Measured |
| New memory on the host, quiet room at 60 frames a second | 20.7 KB/s | 26.1 KB/s | **worse** | Measured |
| The mod's own work for each frame | 0.03 to 0.16 ms | 0.07 to 0.61 ms | **worse** | Measured |
| How often the host sends where the wizards are | with every frame | 60 times a second | steady | Read in the code |
| What that costs for each guest, 4 wizards: at 60 / 500 frames a second | 45 / 376 kbit/s | about 80 / 80 kbit/s | **worse** below about 100 frames a second, better above | Calculated, without headers |
| What the host sends of enemies, 20 times a second | every living enemy | only what changed | less | Read in the code |

**Read these numbers with care.** "Measured" means one short session of each version on 31 December 2026, with two players, both games on one computer, and the same scripted
play of six seconds for each row (for the loads, one load each). Ours was a test version from the day before 1.9.0, not a released one. It is a first look, not a proof, and three or four players have not been measured.

In an older test, the input code of 1.1.0 fell behind on a slow line at about 500 frames a second: presses reached the host up to 40 seconds late. Ours was not tested under exactly the same conditions, so that is no row of the table.

## Faults of 1.1.0 that are repaired

We found **489 faults** that 1.1.0 has. **477 are repaired** and 12 are left on purpose.

- That 1.1.0 has them was checked by reading its code. We did not play 1.1.0 to show each of them, and many are rare.
- 351 of the repairs were on a path that has passed in a test game, and 76 are covered only by tests without the game. 50 are not yet shown by any test; they have a star (\*) below.
- Some of these faults are the original game's own, and only show more often online.
- The sentences say how it was in 1.1.0. Times in them come from our own test versions that still had the fault. "Guest" is a player who joined, "host" the one who hosts.

**Not counted as improvements:** 2,760 more faults came in during our own work and were found there; 2,740 of them are repaired. For another 212 we could not tell whether 1.1.0 has them,
and 147 belong to neither version: faults of the original game or of our tests, and things that had never been measured or tested.

### Controls and your own wizard (24)

- A guest's presses reached the host later and later on a slow connection, up to many seconds.
- A guest's own wizard was pulled back while running.
- A guest saw a friend slide instead of cast.
- A guest's extra swing was missing for the host.
- Every wizard dashed by the mouse and aim settings of the computer that showed it, not by those of its own player.
- A guest with a controller was shown keyboard buttons. \*
- A missing camera during a level change raised errors and repeated another wizard's presses.
- A tap just before a cast ended did nothing on the host.
- When a guest turned in a held combo, the host's strike went the other way.
- The last arrow of a volley that a dash or a signature cut short flew only on the guest's own screen and hit nobody.
- After a short pause of the connection or the game, a guest's own wizard jumped.
- After a fall far from a friend, a guest's wizard flew back to the pit and then jumped.
- A dash or spell that the host had refused went on by itself on its player's own screen.
- After a cast that the host refused because of a stun, the next press of some spells did nothing on the player's own screen.
- A spell let go as soon as it began was missing on a screen that was a little behind.
- A tapped spell was missing on the host when another button was pressed right after.
- The host, or one friend's screen, cast a spell that its player never cast. \*
- The host cast a guest's spell that the guest never saw.
- A dash or the first shot of a volley from a held button could go another way on other screens. \*
- If the signature meter filled just before a press, the host cast the signature and the player's own screen an ordinary spell.
- With two buttons down as a cast ended, the screens cast different spells.
- After a floor had loaded, a guest's resting relics, timed bonuses and effects were apart from the host's.
- A practice dummy could be frozen on one screen only. \*
- An arcana that is held went where the player aimed a moment after letting go.

### Hits (10)

- A hit threw a guest's wizard the wrong way, and then it jumped back.
- Wizards died, rose and died again on a slow connection, and health flickered.
- A wizard that came back after a fall flickered to and fro over a long way.
- For a guest the glow of returning health could go out half way, with a sound that nobody else heard.
- The counter of blows on a stunned boss showed for the host only, or a lower number for friends.
- The heavy sound of a critical blow came with other blows than the host's.
- Friends did not hear the blows that a boss's shield outlasts.
- The tick of poison that killed a wizard was silent on friends' screens.
- An explosive barrel could go off beside where its blast hurt when several broke together.
- The stars over a wizard that was stunned again could go out on one screen only.

### Spells and relics (142)

- A cast at the very end of its rest time showed on the host only.
- A friend's cast at that very moment was missing, or there was one too many.
- Later shots of a friend's volley went elsewhere.
- A friend's wizard could fire a shot that it never fired on the host, where it had already fallen.
- Relics that work by chance did different things on each screen.
- Meteors, explosions, bombs, charms and empowered spells differed, and disasters struck around each player's own camera.
- With the charm relic, hearts showed on two screens of three.
- A critical hit on an enemy looked like an ordinary one to guests.
- Relics that grow with platinum showed the wrong strength for other wizards.
- A guest's relic that counts arcana left out those that the host had not unlocked.
- A trade with the banker, with relics that use up platinum, worked on one screen only.
- Homing missiles went for another enemy on a guest's screen.
- A guest's arcana used the moment it was ready sometimes showed a cast that never happened, and had to rest for it.
- Minions and other helpers floated, threw and scattered differently on each screen.
- Shock Lace and the last arrows of the air sentry struck other places on each screen. \*
- The rock of Grasping Earth did not crumble or let go on a guest's screen. \*
- Minions called by a wizard walked, chose targets and struck differently on each screen.
- A Chaos Eraser that only grazed an enemy on one screen removed it there for good.
- A guest who had the tailor upgrade the outfit got no effect from it, and the price was not taken on the host.
- The big chaos minion's lasers aimed at other targets on each screen.
- Phantom knights, lancers, archers and orbs could go for another enemy on a guest's screen.
- With two wizards in the outfit that levels up, the first lost its level, and only the last wearer grew.
- A relic from the doctor that joined a set of relics was not announced to friends.
- The level of the outfit that levels up started again on its player's own screen after coming back or joining late.
- The outfit and the relics that count defeated enemies could count differently on each screen.
- A wizard's shield could differ between the screens.
- Burning, slowing, poison, freezing and other effects could differ between the screens.
- At the edge of a pit a guest's wizard could fall on the host's screen only, and go on casting there for about two seconds.
- A signature that the host refused still counted for the relic that grows with each use, on the guest's screen only.
- A relic that works for everybody stopped for all when one of several carriers put it down.
- A guest's own wizard could use its signature arcana a second time.
- A plant or crate stayed on a guest's screen though it was broken on the host's.
- The swords of a chaos arcana struck at different places on two screens. \*
- A Chaos Ward could throw at different enemies on two screens.
- A friend's wizard was gone for two seconds after a stutter had carried it over a pit on one screen only.
- Some effects that work by chance differed per screen: flak blasts, a phantom rogue's dash, orbs around an enemy and three relics with auras. \*
- Guests never saw the burst of the relic that spreads burning, frost and the like around an enemy. \*
- An enemy flung into somebody's Aqua Prison was caught on the host only; guests saw no bubble.
- A volley cut short by a blow could show one shot too many to a guest.
- Shock and ice boomerangs could turn back at different places when one just missed somebody on one screen.
- A cast at the very end of a teleport showed for guests only, and a friend's wizard could fall for a moment after one.
- The homing missile signature could have a missile more or less on another screen.
- The third arc of a volley could go another way on the other screens.
- A wizard that fell into a pit during a cast kept shots on guests' screens that the host never made.
- A dash could go another way on the other screen.
- For guests, the relics and the outfit that grow with defeated enemies also counted the minions of summoners.
- The relic that finds platinum showed its "!" on a guest's map where nothing had been found.
- The drills of earth spells burst away from the place where the host's did their damage.
- The phantom knights of a chaos spell drifted apart between the screens.
- A Chaos Ball could have three needles more or fewer on another screen.
- The last bolt of a Thunder Fan could be missing for a guest.
- A held spell could begin on one screen only when its button was tapped twice quickly.
- A friend's wizard made one swing too many on another screen after a late release of the button.
- After two quick blows a wizard lay stunned longer on a guest's screen than on the host's.
- A shot that ended at a crate or pot on the host could fly on for a guest.
- A minion that ran out of time shot once more for guests than on the host.
- What about 26 arcana do after they have struck somebody (bolts, strikes, a leap, a bomb, a charm) could be missing for guests, or be shown for nothing, though the host's hurt.
- The Babylon Scales relic gave shorter rest times and speed on one screen and not on another.
- The falcons of the Wind Falcon signature dived from another side on each screen.
- Air Channel's arrow whirled beside the enemy on guests' screens, and so did Wind Ball, Vacuum Flame, Boulder and Water Ball.
- An axe, wave or trap of a cast that a blow had cut short on the host flew on over the guest's screen and struck without effect.
- When the button of a held arcana was let go just before the next shot, the host fired one shot too many.
- The second blow of the earth axe came down short of its place on guests' screens.
- Phantom knights struck at other places on guests' screens, sometimes once or twice too often.
- When the button was let go just before the next one, the host made one Circle Strike too many.
- A swing of a held button struck another way on friends' screens when the wizard turned round during the combo.
- A basic swing that a blow cut off at once was seen and hurt nobody, or hurt unseen.
- A spell cast right after a stun was seen by its own player only and hit nobody.
- The likeness of ice that Ice Dash leaves stood whole on a friend's screen for a second after an enemy had broken it, and burst with nobody hurt.
- A signature water ball, boulder, charged arrow or chaos ball that met somebody at the very end of its flight did not show a guest what follows.
- The relic that saves a wizard from death once still looked unused on a guest's screen after it had been used up.
- A short bonus of a relic (speed, armor and three more) stayed for good on one screen when the relic was given away in time.
- A reflecting shield (relic or earth knight) could look broken on a guest's screen while it still held.
- A shot that another shot had stopped on the host flew on over guests' screens.
- A chaos pillar burned too long on a guest's screen and ended with a strong blow that hurt nobody.
- Wind balls, water balls, whirls, bombs and poison pools stayed or went off on a guest's screen where they had met nobody on the host.
- The pillars of Root Shield stood elsewhere on two screens after a dash, some on one screen only, so one could hurt unseen. \*
- The burst of the parry relic showed beside the host's place.
- One arc of a friend's Fire Arc volley could fly another way than its player aimed, and the wizard looked that way for about a second.
- The confetti and horn of the relic that makes a purchase free appeared for the host only.
- A friend's swings and fire arcs could come from the other hand.
- A tap of a friend was lost on another guest's screen while the swing before it still went on.
- A friend's ready signature could lose its glow on the host's screen for seconds, after a portal or anything else that hides a wizard for a moment.
- The shockwave of Piercing Shock was missing at times on one screen. \*
- With the relic that sometimes keeps a signature charged, friends' screens could show it charged when it was spent, or the other way round.
- With a relic that adds shots to a strike, the shots flew on over the player's own screen although a blow had stopped that strike.
- A friend's earth drill could dash the other way, and an earth jump could land beside its place.
- A friend's earth axe could come down beside where it struck.
- Friends heard earth seekers walk that the host never heard.
- A Chaos Lunge could mark the same enemy twice on a friend's screen.
- Phantom knights struck on after the host's were gone.
- A friend's phantom knight could vanish without striking while the host's struck.
- A phantom archer could shoot on one screen and dash nearer on the other, so its strike landed elsewhere.
- A chaos weapon could fly past an enemy on a friend's screen and burst at another one further on.
- A friend's phantom knight struck to another side now and then; the damage was the host's.
- A relic's familiar charged late, elsewhere or not at all on friends' screens.
- The second dragon of a held Shock Dragon came down elsewhere on friends' screens.
- A chaos minion could shoot another way on friends' screens. \*
- Chaos Lunge could mark an enemy on a guest's screen that the host's lunge had missed.
- The burst and the four swords of Lightning Sword could be missing for a guest.
- A bolt of Thunder Fan could send its lightning back on the host only.
- A guest's Shock Boomerang could strike once more than the host's.
- Electric Aura could strike another way on a friend's screen.
- A volley could have one shot more on friends' screens as a room pulled its wizard in.
- The sound of Piercing Shock's flash was now and then heard on one screen only. \*
- The bombs of Magma Bomb Dash and the dragons of Aqua Dragon and Dragon Grade could go for another enemy on each screen. \*
- The ice wave signature and Vine Pull Dash could take other enemies on each screen.
- After a stutter, rest times, buffs, relics and effects ran late for good on one screen.
- A Chaos Beam went out on a guest's screen while it still burned and hurt on the host.
- A Chaos Circle went out on a guest's screen while it still burned and hurt on the host.
- A blow that shocks and freezes showed only the ice on a guest's screen.
- Vine Jump leapt elsewhere on a guest's screen, or not at all.
- Flame Punch ran on through an enemy on a guest's screen.
- Blazing Combo and the signature of Freezing Lunge ran on past an enemy on one screen; the combo's fists burst elsewhere.
- After its first hit on a boss, every later Flame Punch could end elsewhere on one screen.
- An Ice Lance that broke at a boss flew on to the wall on guests' screens.
- On a slower connection your own wizard stood still after a Vine Jump that had caught somebody, and was drawn there later.
- A friend's Vine Jump leapt to somebody whom the host's vine had missed.
- With two wizards who carry the relic that fills shelves again, two shelves stood in one place, and one press bought from both.
- Beside a wall the great meteor storm had more meteors on one screen, and they fell elsewhere.
- Beside a wall Flame Trap and Throw Boulder came up at another place on one screen. \*
- The signature tornadoes, the second signature Fireball and the rows of Earth Cascade came down away from where the host's hurt.
- A thrown hammer and Chaos Weapons could go another way on other screens. \*
- A signature Water Blast beside a wall could end elsewhere on another screen.
- An Ice Lance of a friend or an enemy broke at a boss on a guest's screen while the host's flew on. \*
- A friend's Shock Dragon was never seen on a guest's screen, with the dash after it shown.
- A friend's Earth Jump that ended in ice at once was neither seen nor heard on a guest's screen.
- A friend who wears the outfit Hope or Patience had other health, speed, damage or protection on the host than that player had earned.
- A wizard in the robe that the last boss gives stood in the robe Hope, without its powers, on the screen of everybody who had not won.
- Two relics that change for some seconds raised errors when they were taken away in that time. The original game does this too.
- For a moment a guest's game gave a wizard other relics than the host's did, and announced the wrong ones. \*
- The dragons of Aqua Dragon and Dragon Grade burst elsewhere on a friend's screen when no enemy was near.
- A Phantom Knight could strike elsewhere on a friend's screen when the body of its dead enemy had just vanished there.
- A mine, ward, trap, sentry or ice likeness that a running wizard set down stood beside the place where it went off.
- The Limited Guard relic went from the bar two seconds early for guests, and a burst of glass was missing.
- Sonic Booms turned more than twice as fast at 144 pictures a second as at 60, so they flew different ways.
- Beside a wall, Chaos Basic struck once more or once less for guests than on the host.
- A wizard struck by a landing Heroic Leap faced the wrong side on the host for one picture. \*
- A guest's own first fist of Blazing Combo could burst short of the host's place, and then once more at it.
- Beside the corner of a wall, a Shock Dragon could turn and strike once more on one screen after the host's was done.
- A friend's Shock Dragon could rise at the corner of a wall that the host's had flown past, and one of its turns was missing.
- Some arcana that take a target's place could strike elsewhere on each screen. \*

### Enemies and bosses (55)

- Each screen fought its own boss, and enemies that belong to a room were not shared.
- Enemies on guests' screens did not attack or move like the host's. \*
- A guest could be hurt or die on its own screen only.
- Summoned minions differed or never appeared for guests.
- Minions could be missing for guests because of a broken message.
- After the first floor, enemies had too little health on guests' screens.
- Enemies ran past their place on an uneven connection.
- Attacks struck where a guest saw nothing.
- Phantoms, shock darts, shock dragons and chaos weapons flew differently on each screen. \*
- Seekers did not burst on guests' screens, and doubles of rogues slid about. \*
- A guest saw no stars over an enemy that was stunned for long. \*
- A guest could start the last boss's ending one form early.
- An orb that a boss draws in could burst at another place on one screen when a wizard was thrown about.
- A very short dash, teleport or glowing skill of an enemy was never seen by guests.
- Each screen showed the last boss's lamps by its own save, so guests might not see what had to be broken for his third form.
- The shield of an enemy never went down on guests' screens; the last boss's never broke.
- The last boss's third form counted as in the air too long on guests' screens, or not at all.
- A pinata that nobody had the token for got up too early on guests' screens, or without its portals.
- The boss could already fight on the host while a guest was still held in the boss's speech, and a guest who had read it first was free too early.
- An enemy that was killed in the middle of a short dash or teleport died elsewhere on a guest's screen without a sign of the move.
- The lightning that follows a thunder lancer's dash hurt wizards, and guests did not see it or saw it elsewhere.
- Fourteen attacks of enemies and bosses went on differently on each screen once they had touched a wizard: a strike or burst that hurt could be missing for guests, or shown for nothing.
- A guest whose boss intro ran late stood still while the boss already struck it.
- Who joined in the middle of a floor saw no ice before a frost knight whose shield blocked the blows, and a wrong shield bar.
- The ice of an enemy that was hit out of it at once did not break on guests' screens.
- A fast enemy darted ahead on guests' screens after a stutter.
- An explosive barrel exploded beside the place where it hurt on guests' screens, or not at all.
- The flash, spark and sound of a hit could be missing for guests when the hit also shocked, burned or poisoned.
- The armor of an enemy that died just as it lost it did not break on guests' screens.
- A thunder archer's lightning or the last boss's dash was missing for guests when it was over very quickly.
- On a shaky connection, enemies stepped back a little again and again while walking.
- A mimic chest shook at another moment on each screen, so only some players were warned.
- The fire and earth boss stood in another pose on each screen between attacks.
- An earth knight's shield broke on friends' screens although it had never been up.
- Now and then an enemy of the air or ice floor walked without its wind sound or chime on friends' screens.
- Now and then an enemy's swing went to the wrong side on friends' screens.
- The warning before an ordinary enemy's attack could be missing for friends if the enemy was hit almost at once.
- The strike of a lancer, rogue or poison plant could go another way on a friend's screen than on the host's.
- The earth boss's circle and crater could lie beside the right place after a stutter.
- Arrows of the air boss that the host's shield had thrown back still flew at the players on guests' screens.
- On a guest's screen a lightning minion could strike without a mark and without lightning; only the hurt was seen.
- On a guest's screen an enemy that was hit in between could give one stab, shuriken or bolt too many.
- A guest could see no stars over a stunned enemy.
- A summoner's lightning, wind, fire and water minions struck another way on a guest's screen.
- The air boss's gesture came without its sound on a guest's screen.
- Guests did not see or hear three attacks when the enemy was hit or killed right as they began: the second dash of lancers and knights, the super lancer's jump and the super archer's fan of arrows.
- Guests saw and heard dust at the end of an orb's rush that the host's game did not show.
- A super rogue that hides somewhere else slid there on guests' screens instead of vanishing.
- The orbs that a super summoner calls slid to their places on a guest's screen.
- The bite of a mimic that was hit at that moment could show on one screen only. \*
- Lancers and knights often leapt to the other side on a guest's screen and slid back.
- A pinata said another taunt on each screen. \*
- A defeated enemy could slide another way on a friend's screen, and phantoms that still went for it aimed elsewhere.
- On a guest's screen the drill of an earth lancer struck crates beside it, half a second before it turned.
- The stars over a stunned boss went out on a guest's screen in the middle of the stun and did not come back, while the host's still turned.

### Floors, loot and shops (41)

- A chest was a mimic or an elemental chest on one screen only, and held other things.
- Shop shelves held different things on each screen.
- A crate, pot or barrel broke on one screen only.
- Cut grass differed between the screens.
- Barrels, mine tracks, lava on walls and spikes were different objects on each screen.
- Plants stood elsewhere, and a doorway was barricaded on one screen only.
- Statues, rubble, cracks and paths differed between the screens.
- Floor traps fired out of step on guests' screens.
- Traps turned on by a switch or a fight stayed wrong on guests' screens, and who joined later had none.
- Guests saw no coins, orbs, relics or arcana on the floor, and got worthless coins from props.
- The exit portal, the gathering at it and the pause there happened on the host only.
- The level summary showed on the host only, while guests played on.
- Grabs and pulls moved wizards differently on each screen.
- Evades and pushes moved wizards differently on each screen.
- A wizard in a talk or a room's menu looked idle to others, and its familiar went on doing damage on the host.
- The card shuffler and the cursed relic in the hub gave a guest something else than the host's game.
- Buying a potion or card removed a nearby relic from a guest's shop.
- The shared gold stayed different after a relic had turned health into gold.
- A guest who pushed training dummies ran at half speed, and the dummies lay elsewhere on each screen.
- The arrival effect was missing in the tutorial and in versus, and a wizard could stand in the wrong place after a new round began.
- The card of an arcana was missing on guests' screens, and the shopkeeper's reaction, the sound of buying and a water explosion were cut off or came on the host only.
- Some hits showed no spark on guests' screens.
- The broom in the hub swept somewhere else on each screen.
- The rock, bubble or lance of a grab was not where the host had it.
- A healing orb or heal could be doubled on one screen only.
- A barrel that was struck exploded at another place on another screen.
- A trap that goes off at a step could do so on one screen only; its poison then hurt a friend whose screen showed no gas.
- A friend's blow could break a shield on a wall for guests only.
- The spell book, the wardrobe and the relic chest moved differently on each screen; the chest could be open on one and closed on another.
- Friends saw a shut wardrobe while somebody used it, and heard nothing; the same with the loadout stand, the spell book and the relic chest.
- Friends saw an empty mirror, a still jukebox and bosses without a pose at the ending while somebody used them; people turned their back on a friend who spoke to them.
- A relic chest could open with its sound some seconds earlier on friends' screens.
- A wall of fire, Churning Earth or a wave of ice could end on one screen only.
- A guest saw a few flames or rocks too many after a blow had ended a Fire Dash or an Earth Dash.
- In versus, the portal of an arcana on the arena floor stood beside the host's place on a guest's screen, and the card appeared without its hop.
- In versus, guests saw a portal open under an arcana that a player had put down for somebody else. The original game has none there.
- The practice dummies of the hub lay elsewhere, froze, burned and went home at other moments on each screen. \*
- The sign that a stun is over could appear well beside the body.
- Guests did not see the portal in which the second wizard arrives.
- Loot that waited to be told survived a lost session.
- One error while buying switched the sharing of shop purchases off for good.

### Three and four players (15)

- With three or four players, guests never saw each other attack, and did not see changed outfits or trades with the banker.
- A win by the third or fourth player was announced as "Player 2".
- A versus round could crash with a third wizard.
- The game froze at exits, and boss duels and intros got stuck.
- Guests could be left in an endless versus warm-up.
- A match won by the third player with a gap before it never ended.
- The third and fourth player had no wizards while the second was away, and a host alone could not open exits in the hub.
- Closing a menu could leave the game paused, and wizards without their display.
- In versus, one wizard stood alone and the others close together, and the third and fourth had no portal.
- Two players who joined at once appeared on one spot.
- The map on the loading screen showed two wizards of one colour, both with a crown.
- The level summary and the results listed only two players.
- The third and fourth player had no display of their own arcana and rest times.
- Hits and kills of the third and fourth player counted for nobody: no signature charge, no effect of relics that act on a hit, no damage in the statistics.
- In the versus zone that charges the signature, the third and fourth player got no chime and glow.

### Joining and coming back (18)

- A guest stayed on the title screen when the host started while the guest's game was still loading.
- One wizard that was only half there could stop every later level from loading.
- Wizards made too early raised errors and left a level stuck.
- Someone joining in the tutorial, an arena or a boss level stayed in the menu.
- A guest who came back could get the first stage's rooms on the second stage.
- Who joined saw dead enemies standing, missed new ones and found doors locked.
- Coming back in the middle of a floor waited forever.
- The wizard of a player who had left stayed standing, ran on, or copied the host's keyboard.
- A second wizard without a player stood there after the second player had left.
- Somebody joining in the middle of a run emptied the group's gold.
- Who joined saw the wrong gates in a survival room.
- Who joined during a boss fight had no boss, no wall and no arena.
- Who joined late could get an old floor's enemies and events on the new one.
- Who joined late could find an opened chest closed.
- Nobody was told why a friend or the whole world stood still when a game froze; the frozen wizard walked on and could be killed.
- After coming back into a run every arcana looked ready; the first cast was refused by the host and then had to rest in full.
- Who joined at the end saw no winner, bare stands and no time in the museum.
- A guest with another version of the mod was let in if the two versions could still talk, and nobody was told; the two then played by different rules.

### Runs and versus (60)

- Guests lacked the co-op rings and played by the rules for a single player.
- When a guest confirmed "join", the host's wizard did the same.
- Clearing one survival room opened all of them on guests.
- Guests arrived 3 to 5 s after the host on every floor.
- Wizards stood in the wrong place at the start of a versus round.
- Fallen wizards jumped to the next match's start.
- A wizard jumped for a moment when a boss room closed.
- A later rematch question answered itself at once.
- After a won run a guest left the session in the credits.
- A guest could not close the talk in the epilogue.
- After a draw each screen showed another winner.
- With three or more players in versus, the screens disagreed on who had won a round and the match.
- Everybody stayed paused in the ending if a player in between had left.
- A guest stayed frozen if the host left at the last duel summary.
- The game got slower with every hit while a pause menu was open online.
- Boss rush, hard mode, random build, choice of area and gold for gems, chosen in the hub, stayed on the screen of whoever had talked.
- After a win, a guest who asked for another round loaded the level alone or was refused.
- A guest who asked the mirror for the museum went there alone, or nothing happened.
- An outfit altered by the outfit merchant was altered only on the screen of the player who paid.
- In the ending the talk could start two or three times over itself, and one wizard could stay unable to move.
- A hit on the third or fourth player lit the second player's half of the red border, and the versus camera looked only at the first two players. \*
- A friend's wizard could cast an arcana that its player and the host had refused, or miss the rest time of a cast that a blow had ended.
- A healing potion always gave guests' wizards the same health, whatever the game had worked out.
- Run times, floor times and the enemy counter differed between screens; whoever joined late counted from zero.
- The map was empty after joining late or returning, and shops already found had no mark and no shortcut portal.
- The hub's cursed relic, already sold, was still offered to a guest who joined afterwards.
- The merchants' pictures in the epilogue differed from screen to screen.
- After a fall in versus each screen brought the wizard back at another place of the arena.
- The sparkle or emote of a purchase in the hub was seen only by the one who talked; a guest who bought saw none.
- A friend's wizard that dropped into a pit in the middle of a dash or spell might not be seen dropping by the other guests.
- A shortcut opened once for each wizard who came near, on the same spot.
- A wizard stuck in a wall was put on the nearest floor by each screen itself, at different places.
- A standing wizard that an enemy walked into stayed behind on its own screen and then jumped.
- The host's wizard moved on friends' screens but not on its own when the host had changed between keyboard and controller.
- The debt of the loan relic differed between the screens.
- The reaction above the doctor's and the banker's head was seen only by the player who talked.
- A wizard that had just got fast slid on after a stop on one screen and not on the other.
- A wizard thrown over a pit fell earlier on the guest's screen than on the host's.
- Picking up or buying something with a controller made the wizard strike on the other screens. \*
- Gold that anybody picked up while a friend traded with the banker was lost.
- A guest with a controller struck a blow on its own screen when it took a portal.
- A refused guest could read "The host closed the connection" instead of the real reason on a bad connection.
- Who joined while a boss spoke could walk about and was pulled back.
- A guest whose game stood still over the host's new start kept its old wizard, and the spells of that run could replace the saved ones.
- A treasure chest that opens after the right elements could open on one guest's screen alone, without loot, or ask for an element that was solved already; candles likewise.
- In the hub, a guest who had unlocked the boss rush was stopped by nothing visible where the host's game had three crates.
- A wizard that had been hit could look another way on a friend's screen than on the host's until its player walked again.
- The host's wizard took small steps back on a friend's screen while it walked.
- After a fall in co-op, a guest's own wizard came back a little beside the host's place and then glided there.
- A guest who came near a shop could find it alone: a map mark, a compass arrow and a shortcut portal that friends did not have.
- A wizard that cast or dashed exactly diagonally could face another way on each screen.
- A guest's own wizard ran on past an enemy and then jumped back.
- Statues could show another figure on each screen, and railings, candles and some decorations another picture or colour.
- The list of best runs and the summary of a boss rush could show slightly different times to friends. \*
- In versus, friends did not hear an arcana being dropped. \*
- Who joined in the middle of a versus round saw a full countdown and "Round 1", and could not hurt anybody for a while.
- Nox, the jeweler's place and the offer of another round were there for one player and not for another.
- Behind your own pause menu your wizard stopped in the middle of what it did, on your screen only. \*
- Notes about enemies and survival rooms outlived a disconnect or a new level.
- After an online session, co-op on one screen had no camera limit, and the limits of versus stayed in co-op.

### Screens, menus and sound (24)

- Who joined during a versus round or a fight kept the wrong music.
- No pause menu came when a guest unplugged the controller in use.
- Online, presses under the pause menu reached a talk behind it: Confirm moved it on, Cancel ended it.
- The lines of the Online Multiplayer menu left their place when the resolution changed.
- With three or four players your own bars could be on the right, and only one other player's health was shown.
- The host's online menu stayed open after a guest joined.
- "Connected!" showed although the guest had never been let in, and then it was stuck.
- The host's display said "HOSTING..." forever.
- A mistyped address was accepted and saved.
- Other players' prompts and shop descriptions showed on every screen.
- There was no prompt and no Interact at an exit or guardian circle where a friend stood first.
- A guest with the equipment menu open called the guardian on its own screen only.
- The museum's "Title Screen" button did nothing for a guest.
- The host saw a second "Press to join" in versus that did nothing.
- A guest could neither store nor equip a loadout.
- The results card for two players was cut off at 4:3.
- With your own pause menu open you heard nothing of the fight that went on, and cut sounds played late on closing it.
- A friend's heal, coin, potion or emote was as loud from the far end of the floor as your own.
- A guest without enough gold got no answer at a shelf, and guests never heard the shopkeeper.
- The host was told to give friends the address but never saw it, and a blocked or used port gave no helpful message.
- The sounds of a free purchase were at full volume wherever the buyer was.
- Sounds that go on, such as a spinning wizard's or a fire's, were missing at times in a busy fight.
- In very wide windows the screen after a boss printed the gold spent and the versus bonus on top of each other.
- With a controller you could not type an address, password or name.

### Your save (10)

- Players' outfits and arcana were written into each other's saves.
- Friends' unlocks, deaths, falls and best-run builds counted in your own save.
- A platinum purchase in the hub did not go by the buyer's own save when a guest bought.
- Another player's cursed relics gave you the Steam achievement.
- A guest's saved loadouts used the second player's set.
- Loading the settings again after an error could repeat without end.
- Arcana in the fifth and sixth place were missing for others.
- A loadout that could not be put on was tried again every second.
- Who joined late saw the others in the default loadout.
- After a game with the mod the save file had room for four wizards instead of two, and kept it when the mod was removed. \*

### Connection (14)

- The connection could get stuck for good: some news never arrived any more.
- A lost packet held up presses, hits and purchases for half a second or more.
- On a lossy connection some news came up to 1.6 seconds late.
- An enemy that appeared just before a new level could reach a guest who loads faster.
- The ping was wrong or flickered with three or more players.
- Two players who joined at once could get one place.
- "Connection lost" came after both computers had stood still while loading.
- There was a rare error for a moment when the connection dropped.
- Over the fallback connection (TCP), the first message could be lost.
- Joining a dead address over the fallback connection (TCP) hung for about 20 seconds.
- Players who had left could still be listed when the host hosted again.
- A guest who was refused, or left with a half loaded level, stayed in the level.
- Every message waited up to 15 milliseconds before it left the computer.
- On a busy computer, news from the host came up to 0.2 seconds late and in bunches.

### Speed and memory (8)

- The game stood still for a moment, sometimes for seconds, when the first connection began.
- The state of all wizards was sent for every picture, so a fast computer sent hundreds of messages a second.
- Every enemy was sent 20 times a second, also if nothing had changed, and news that came late was still used.
- A text of every loadout was built for every picture.
- Parts of each enemy were looked up anew for every picture. \*
- Hidden fields of the game were looked up anew at every use. \*
- In co-op a lot of memory was still held after each level. The original game does this too.
- Every wizard of every versus round stayed in memory until the game was closed. A part of this is the original game's. \*

### Protection (22)

22 repairs close ways in which a guest or a stranger could disturb a host or the other players. More of what other computers send is checked now. We do not
describe these repairs here, because some people still play 1.1.0. If you do, please update, and host only for people you trust.

### For developers (34)

Players notice nothing of these: the code, its tools and its tests.

- One failing step stopped the rest of the frame's network work.
- Over the fallback connection (TCP), a message handled as a session ended could be stored after everything was cleared.
- The mod version of a guest was garbled in the host's log.
- A test build could write the real save.
- Test windows took mouse and focus.
- A setup script deleted whatever stood at the place of its link.
- The script for a second copy took whichever game it found first.
- A comment about leaving stood at another message. \*
- Fields of a join were written and never read. \*
- A line was written twice. \*
- A message for tests only was in the list of the release.
- Two functions for writing input were identical. \*
- Two parts of the transport interface were unused. \*
- A comment block stood twice. \*
- An option's description promised something that the code did not do. \*
- Old history notes stood in the network manager. \*
- A flag was never set, and its comment was wrong. \*
- An old part for guests' shops was left over, and it filled the log. \*
- A list was copied for every summoned enemy. \*
- Some lines were logged only once in each start of the program. \*
- The build gave warnings and used an outdated call. \*
- No tests of the message formats without the game.
- No test of the rules for messages.
- No tests of the connection code.
- No checks with three players, or of unexpected messages.
- No test of joining while the guest's game starts.
- No test of coming back in the tutorial or a versus arena.
- No test of coming back in the middle of a floor and on the second stage.
- No test with three players.
- No test of the third player winning and of the winner's text.
- No test of the pause menu's fault.
- No test that a failing step leaves the others running.
- A spark of a thrown hammer that is a matter of chance, in the original game too, was taken for a fault by the comparison of the screens.
- The host's value for the last ping was that of the last guest. \*

1.1.0 came with tests that play the game by themselves, but with none that run without it. Now there are more than 2,700 of those.

## Left on purpose

12 faults of 1.1.0 are still there, because the cure would be worse for players, because the host has to decide, or because online should play like the original game.

- Floor spikes that move by themselves stay out after their first turn. The original game does this too.
- Mag Sphere can bend a shot differently on one screen for about a second.
- A shot that met somebody on a guest's screen only is over a little early there.
- At the edge of its reach your own wizard can leap to, or stop at, somebody whom the host's missed, and is then drawn back.
- Your own Ice Lance breaks at a boss that the host's just missed, and the rest of its flight is not seen.
- Piercing Shock, Shock Whip, Flame Wolf, Shield Charge, Frost Surf and Heroic Leap can show a touch that only the guest's screen saw.
- A friend's fireball or other plain shot that grazes somebody on one screen only ends there early.
- The slow motion of a death starts when the death shows on that screen, so a little later for guests.
- Attacks and animations of enemies can still differ a little, and attacks with a random spread may land slightly elsewhere.
- With high ping, damage, health and pickups show late.
- 2 more are about protection, and not described here for the reason given above.

## What is still open

- Steam invites have worked with real Steam in a first session of friends; accepting one inside the mod's own window has not been tried there yet. Linux, Steam Deck and macOS are untested.
- The host decides damage, health and pickups, so guests with a high ping see them late.
- If the host leaves, the session ends.
- In our one measurement big fights ran slower than with 1.1.0, most of all for the guest (see the table).

The full list of known faults belongs to each release: the page of the newest one on the [Releases page](../../../releases) has those we are working on, and the file `KNOWN-FAULTS.md`
beside the download has the small ones. See also [Known limitations](../README.md#known-limitations).
