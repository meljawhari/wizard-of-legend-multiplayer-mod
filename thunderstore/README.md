# Online Multiplayer for Wizard of Legend

Play **Wizard of Legend online with up to 4 players**, each on their own computer: co-op runs through the dungeon, or
versus matches. The game itself only knows two players at one screen.

![Short scenes of online play with up to four wizards](https://raw.githubusercontent.com/meljawhari/wizard-of-legend-online-multiplayer/main/docs/gameplay.gif)

**This is a playtest version (<VERSION>).** It is played with friends and tested a lot by programs, and it still has faults.

**Source code, guide and news: [Wizard of Legend Online Multiplayer on GitHub](<REPOSITORY>)**

## Install

1. In your mod manager, choose **Wizard of Legend**, look for **Online Multiplayer** and install it.
   The loader **BepInEx** comes along by itself.
2. Start the game with the manager's button for the game **with mods**. A black window with text opens beside the game.
   That is normal: leave it open, closing it closes the game too. A yellow line in it says that the mod "targets a wrong version of BepInEx". That does no harm.
   To turn it off, set **Enabled** under **Logging.Console** to off in the manager's settings for **BepInEx**.
3. The title screen has a new line **Online**, below **Versus**. That's it.

**Everybody you play with needs their own copy of the game and the same version of this mod.** When there is an update, all of
you update.

## Play together

The easiest way is a **Steam invite**, also if you are not in the same house:

1. **Host:** pick **Online**, then **Host Game**, then **Invite Friends**, and choose your friends.
2. **Friends:** start the game **from your mod manager first** and wait for the title screen. Then accept the invite, in Steam's
   friends window or in the game itself.

Invites are new. Joining a friend by one has worked with real Steam. **If an invite does not work, join by address:**

- **Host:** the lobby shows the address that your friends need.
- **Friends:** pick **Online**, then **Join Game**, and type the host's address.
- **Not in the same house?** Then either all of you use the same virtual LAN tool, or the host forwards UDP port 7890.

How all of it works, with every step: [the guide for players](<REPOSITORY>/blob/v<VERSION>/README.md#how-to-play).

## Invites and a closed game

**Start the game from your mod manager before you accept an invite.** If the game is closed, Steam starts it without the mod,
and nothing happens.

## What works, and what does not

- Co-op from the tutorial to the ending, and versus, for 2 to 4 players. Who loses the connection can come back.
- Your own outfit, arcana and relic come from your own save. The mod copies your save files before you play online.
- **Known faults:** now and then a shot, an effect or a sound looks or sounds different on a friend's screen, and with a slow
  connection hits and pickups come late. The list is on [the page of this version](<REPOSITORY>/releases/tag/v<VERSION>).
- **Not tried:** Linux, Steam Deck and macOS.
- If the host leaves, the session ends.
- Play with people you trust: the host cannot check everything that a guest with a changed game claims.

Something went wrong? Keep the file `BepInEx/LogOutput.log` of every player: in the manager, look for the button that opens the
profile's folder. Then tell whoever you got this from, or us on [GitHub](<REPOSITORY>), what happened. The file can hold IP
addresses, so take those out first.

## Let Steam start the game with the mod

Then an invite also works while the game is closed. You do this once:

1. Start the game from the mod manager. Choose **Online**, **Set Up Steam Invites**, **Copy**, and quit the game.
2. In Steam, right-click the game and choose **Properties...**, page **General**.
3. Click into the box **Launch Options** and press **Ctrl+V**. From then on, start the game from Steam.

After Copy the line in the menu is called **Steam Invites Help**: there you can copy it again. Steam has started the game with the mod this way
once, on 2 January 2027; accepting an invite while the game is closed has not been tried yet. Do it again after you have changed the profile, and empty the box before you remove the mod.

## Remove it

Uninstall it in your mod manager, and empty the box **Launch Options** in Steam if you have pasted the line there. Your save stays as it is.

## Made with AI

Most of this mod's code, tests and texts were written with Claude Code, directed by meljawhari.

It is tested thoroughly: over 2,600 checks without the game, and over 600 tests in which copies of the real game play by themselves, most of them at both 60 and 120 pictures a second, which makes over 1,200 runs in a full round. In over 500 of these tests a program compares what every player sees and hears. [How it is tested](<REPOSITORY>/blob/v<VERSION>/docs/TESTING.md)

---

Unofficial fan project, not made or endorsed by the makers of Wizard of Legend. Open source, MIT license: [source code](<REPOSITORY>).

Originally based on a mod by [SlightlyEpic](https://github.com/SlightlyEpic/wizard-of-legend-multiplayer-mod) (MIT license). Massively expanded and overhauled by meljawhari ([full changelog](<REPOSITORY>/blob/v<VERSION>/docs/CHANGES-SINCE-1.1.0.md)).
