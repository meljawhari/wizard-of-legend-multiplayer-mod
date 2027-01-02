<p align="center">
  <img src="docs/icon.png" width="160" height="160" alt="Four wizards joined with each other: the icon of the Wizard of Legend online multiplayer mod">
</p>

<h1 align="center">Wizard of Legend Online Multiplayer</h1>

<p align="center">
  <b>Play Wizard of Legend online with friends: co-op and versus for up to 4 players.</b><br>
  A free, open source multiplayer mod for the PC version, with Steam invites.
</p>

<p align="center">
  <a href="docs/INSTALL.md">How to install</a> &nbsp;|&nbsp;
  <a href="../../releases">Download</a> &nbsp;|&nbsp;
  <a href="#how-to-play">How to play</a> &nbsp;|&nbsp;
  <a href="CHANGELOG.md">What's new</a>
</p>

<p align="center">
  <img src="docs/gameplay.gif" width="640" alt="Short scenes of online play: four wizards on a floor, against a boss and in versus, and a duel of two">
</p>

Wizard of Legend itself only has local co-op for two players on one screen. With this mod, each friend plays on their own
computer, over the internet or your local network: co-op runs through the dungeon, or free-for-all versus matches.

## Install

<!-- THUNDERSTORE
- **[With a mod manager](docs/INSTALL.md#with-a-mod-manager)**, the easiest way: a free program installs the mod and keeps it up to date.
- **[By hand](docs/INSTALL.md#by-hand)**: you copy the files into the game's folder yourself.
THUNDERSTORE -->

**[How to install](docs/INSTALL.md)**: every click explained, no experience needed. The same page says how to update, how to remove the
mod, and what to do if it does not work.

## What it does

- **Co-op for 2-4 players:** tutorial, hub, dungeon floors and bosses together. Gold is shared.
- **Versus for 2-4 players:** free-for-all rounds, last wizard standing wins.
- **Your own wizard and your own save:** your outfit, arcana and relic come from your save, and a
  friend's loadout is never written into it.
- **Join by Steam invite or by address** (invites are new: see [what has been tried](#known-limitations)).
- **A lobby** that shows who is in, their ping and who is ready.
- **Join late or come back:** friends can join a running game, and a friend whose connection
  drops reconnects to the same wizard.
- **The same loot for everyone:** coins, orbs, relics and arcana lie on every screen.
- **Ghosts:** fallen wizards follow their friends and collect souls to get back up.
- **See each other:** names, arrows to friends out of sight, their health, pings and emotes.
- **The same display for everyone,** in co-op and versus: your own health, relics and arcana are on
  the left, and a list at the top right shows the health and signature charge of all the others.
- **In-game settings:** including an optional password and tougher enemies for 3-4 players.

What's new in each version: see the [changelog](CHANGELOG.md). How the mod is tested: see [what is tested, and what is not](docs/TESTING.md).

## Questions and answers

**Can you play Wizard of Legend online?** Not with the game alone: it only has local play for two at one screen. With this mod
you can, with up to four players, each on their own computer.

**How do I play Wizard of Legend online with friends?** Everybody needs the game and the same version of this mod. One of you
picks **Online** on the title screen, then **Host Game**, and invites the others through Steam or gives them an address.

**Can 3 or 4 players play together?** Yes, in co-op and in versus.

**Does it cost anything?** No. The mod is free and open source. Everybody needs their own copy of Wizard of Legend.

**Does my save change?** You keep your own save, outfit and arcana, and the mod copies your save before you play online.

**Is this for Wizard of Legend 2?** No, it is for the first Wizard of Legend, on PC.

## Before you start

- **Every player needs their own copy of Wizard of Legend** and must install this mod.
- **Everyone needs the same version of the mod.** Otherwise the join is refused, and the guest reads which version the
  host has.
- **Your save:** before an online session the mod copies your save files into a `wol-mp-backup-...`
  folder next to your save folder. The copy from before your first online session stays; of the later ones
  (`wol-mp-backup-session-...`, made when the save has changed) the newest five. A copy of your own never hurts either.
  Save locations:
  - Windows: `%USERPROFILE%\AppData\LocalLow\Contingent99\Wizard of Legend`
  - macOS: `~/Library/Application Support/Contingent99/Wizard of Legend`
  - Linux / Steam Deck (Proton): `steamapps/compatdata/445980/pfx/drive_c/users/steamuser/AppData/LocalLow/Contingent99/Wizard of Legend`

## Platform support

| Platform | Status |
|---|---|
| Windows | Supported |
| Linux / Steam Deck (via Proton) | Should work (uses the Windows version of the game) - not yet tested |
| macOS | Untested - may work, see the [macOS notes](docs/INSTALL.md#macos-untested) |

Players on different platforms can play together as long as everyone has the same mod version.

## How to play

### Connecting

**Host**
1. Pick **Online** on the title screen, then **Host Game**. The lobby opens.
2. Bring your friends in: pick **Invite Friends** and choose them. That is the easiest way, above all if you are not in the same house.
   Or give them your address. The lobby shows it: "At home" for friends in the same house, "By VPN" for friends in the same virtual
   LAN tool. The port is 7890.
3. When they are in, pick **Start Adventure** or **Start Versus**.

**Friends**
1. Start the game with the mod and wait for the title screen. Then accept the Steam invite: in Steam's friends window, or in the
   game itself. Without an invite, pick **Online**, then **Join Game**, type the host's address (four numbers, such
   as `192.168.1.20`) and press Enter. The address is remembered. With a controller, a small keyboard opens on the screen.
2. In the lobby, pick **Ready** when you want to start. The host can start without it.
3. If the host is already playing, you are brought into the game.

**Steam invites** are new. Joining a friend by one has worked with real Steam. If one does not work for you, join by address.
- **Invite Friends** is shown to the host when Steam is running. It opens Steam's invite window. Without the Steam
  Overlay, for example when the game was not started by Steam, a list of your Steam friends who are online opens instead:
  choose one to invite them. Joining by address keeps working beside it.
- A friend accepts the invite in Steam, or in the game: the title screen shows who invites, with **Join** and **Not Now**.
  Later the invite is under **Online**. If they are in a run, they join once they are back on the
  title screen.

**Password (optional):** the host and friends enter the same one in **Multiplayer Settings**
before hosting and joining. Friends who come through a Steam invite don't need it. It keeps strangers out. It is not
encrypted, so don't use a password you use anywhere else.
It does not apply to anyone in the host's Steam lobby, and everyone in the lobby can invite their own friends.

**Leaving:** in the lobby, pick **Leave**. During a game, go back to the title screen from the
pause menu. The host picks **Close Lobby** or quits the game; the others then read "The host left
the game." If the host only goes back to the title screen, everyone returns to the lobby.

### Co-op

1. The host picks **Start Adventure** in the lobby.
2. The host's wizard joins as usual. The others appear next to it.
3. Play as normal: visit the hub, enter the dungeon, fight, loot and shop.

Everyone enters a new level together. If another computer is still loading, you read
"Waiting for the others..." for a moment.

If the host has not finished the tutorial, it starts first, and you play it together.

After a run, the host chooses where to go next. The others read "Waiting for the host" on the
summary and can leave with Cancel.

### Versus

1. The host picks **Start Versus** in the lobby.
2. Fight free-for-all rounds. The last wizard standing wins the round.
   With 3 or 4 players, once you have fallen the camera shows those who are still fighting. Press **Interact** to watch
   one of them, the next one, or everyone again.
3. When the match ends, the winner chooses rematch or exit.

### When you fall (co-op)

The game's own rules apply, also with 3 or 4 players:

- While someone is alive, a fallen wizard becomes a ghost. Slain enemies leave souls; when your
  bar is full, confirm to get back up.
- Press **Interact** as a ghost to follow a different player.
- Whoever is still down gets up on the next floor with a little health.
- The run is over when nobody is alive and nobody has an item that brings them back.

### Pings and emotes

- **Middle mouse button, T or a left stick click:** a short press marks a spot. Hold it to choose
  an expression from a small wheel.
- **Keys 1-4:** send an expression directly.
- An input you have bound to a game action stays with the game.

### Good to know

- **Pausing:** your menu stops only you; your friends see "Paused" above your wizard and can keep
  playing. In co-op the world stops when everyone has the menu open. Versus never stops.
- **Finding each other:** names over the other wizards, an arrow at the screen edge for those
  out of sight, and their health. Arrows and health can be turned off.
- **Names:** the others see your Steam name, unless you enter a different one under **Your Name**
  in the settings.
- **Purchases and rewards:** gold is shared by the group. Platinum is your own: what you buy with
  platinum in the hub is paid from, and unlocked in, your own save.
- **Joining late:** friends can join while you are already playing. They are brought to your
  current floor with the group's gold. In versus they play from the next round.
- **A new player joining in the hub** skips the tutorial: their save marks it as done.
- **Losing the connection:** the others keep playing. In co-op the wizard waits, unharmed, for
  the **Rejoin Time** (60 seconds unless the host changes it). The game reconnects by itself and
  shows the time left; **Stop Trying** ends it. You get your wizard back with its arcana and
  relics. Don't close the game, or you lose the wizard. In versus, a player who leaves is out of
  the round. With a Rejoin Time of 0 there are no attempts.

- **"Waiting for ...":** that friend's game stands still, for example because they drag its window. Their wizard stops, and in co-op it
  cannot be hurt. If it is the host's game, everything stands. After a minute the game counts as lost.

## Playing over the internet

The host's address is what the others type into **Join Game**.

- **Same house / local network:** use the host's local address (for example `192.168.1.20`).
- **Over the internet,** either:
  - **Use a virtual LAN tool** (easiest), such as Tailscale, ZeroTier or Radmin VPN. Everyone
    joins the same virtual network and uses the host's address from that tool. No router setup.
  - **Or forward a port:** the host forwards **UDP port 7890** on their router to their computer
    and gives friends their public address. Set a password if you do this.
- Only the host needs an open port.
- Addresses are IPv4 only. If the host's connection has only IPv6, or shares its IPv4 address with others (common with mobile and some
  cable providers), port forwarding cannot work: use a virtual LAN tool or a Steam invite.
- If a firewall prompt appears when hosting, allow the game.

Your own moves and hits show at once, also as a guest. What the host decides (damage, health,
pickups) arrives with your ping, shown in the top-right corner. The game plays best with low ping.

## Settings

Change them in the game under **Multiplayer Settings**: in the **Online** menu on the
title screen or in the lobby, or under **Multiplayer** in the pause menu during a session. They are saved in
`BepInEx/config/dev.wol.multiplayer.cfg`; if you edit that file, do it while the game is closed.

The host's options count for everyone. **Fast Connection** must be the same for all players.
The others see your Steam name unless you set **Your Name**.

| Option | Default | Who sets it | What it does | Takes effect | Config file key |
|---|---|---|---|---|---|
| Max Players | 4 | Host | How many wizards can play together, counting you. | Next time you host or join | `Network/MaxPlayers` |
| Password | None | Host | Host and friends enter the same one here. Steam invites need none. Don't reuse a private password. | Next time you host or join | `Network/Password` |
| Fast Connection | On | Each player | Leave this on. If joining never works, everyone can try turning it off. | Next time you host or join | `Network/UseUDP` |
| Host Address | 127.0.0.1 | Each player | The address Join Game suggests. It remembers the last one you used. | Next time you host or join | `Network/HostIP` |
| Movement Smoothing | 1.5 | Each player | For laggy games you join. Higher: your wizard jumps back less often, but further. | At once | `Fairness/OwnSnapThreshold` |
| Even Out Delay | Off | Host | Experimental: friends' movement updates at a steady, slightly slower pace. | At once | `Fairness/InputDelayEqualization` |
| Problem Recorder | Off | Each player | Remembers the last 30 seconds so you can report something that felt wrong. | At once | `Diagnostics/FeelRecorder` |
| Rejoin Time (seconds) | 60 | Host | How long a friend who drops out can come back to the same wizard. 0 turns this off. | At once | `Session/RejoinGraceSeconds` |
| Save Problem Key | F8 | Each player | Press when something felt wrong (needs Problem Recorder). Pads: bind it in Steam. | At once | `Diagnostics/SaveProblemKey` |
| Your Name | None | Each player | The name your friends see. Leave it empty to use your Steam name. | At once | `Players/Name` |
| Friend Arrows | On | Each player | An arrow at the screen edge points to anyone who is out of sight. | At once | `Players/OffscreenArrows` |
| Friend Health | On | Each player | A small health bar under the name of each of the others. | At once | `Players/FriendHealth` |
| Outlines | Players | Each player | An outline above all spells, so you find yourself and others in a big fight: Off, You, Players, or Players and Enemies. Only on your own screen. | At once | `Players/ClearView` |
| Connection Display | On | Each player | Shows your delay to the host in the top right corner. The host sees the number of players. | At once | `Network/ConnectionDisplay` |
| Pings and Emotes | On | Each player | Middle click, T or left stick click marks a spot; hold it or press 1-4 to emote. | At once | `Social/PingAndEmotes` |
| Group Balance | By Group | Host | Sets the six options below: Original, By Group, Harder or Easier. It says Custom if you change one of them. | In the next level | `Balance/GroupBalance` |
| Enemy Health | By Group | Host | Bosses have 1.5 times the health for three wizards, twice for four; other enemies 1.2 and 1.33 times, as there are more of them. | In the next level | `Balance/EnemyHealth` |
| Number of Enemies | By Group | Host | A quarter more enemies for three wizards, half as many again for four. | In the next level | `Balance/EnemyNumber` |
| Rooms per Floor | By Group | Host | One more room for three or four wizards. More (also in Harder): two, one for two wizards, and floors take a little longer to load. The number of floors stays the same. | In the next level | `Balance/RoomsPerFloor` |
| Boss Stuns | By Group | Host | Three or four wizards can hold a boss in its stun only about as long as two can. | In the next level | `Balance/BossStuns` |
| Relics and Arcana | By Group | Host | Chests and bosses give twice as many for three or four wizards. One Each: one for every wizard. | In the next level | `Balance/Loot` |
| Gold | By Group | Host | All share one purse. 1.5 times the gold for three wizards, twice for four. | In the next level | `Balance/Gold` |

By Group changes nothing for two wizards: they play the game's own co-op. Versus and playing without a session are never changed.

## Known limitations

- The host decides damage, health and pickups, so with high ping guests see them late, and an
  enemy or friend may be a step away from where the host has it.
- Enemy attacks, animations and summoned minions can look or behave a little differently on a
  guest's screen. Most attacks with a random spread land at the same places; some can still differ.
- Steam invites are new. Joining by one has been tried with real Steam. Not tried there yet: accepting one on our own title screen, and
  accepting one while the game is closed.
- If the host leaves, the session ends.
- The host checks what a guest with a changed game can claim: upgrades, relics and purchases have to come from the
  host's game. It cannot check which arcana, outfit, starting relic and platinum somebody really has in their own save,
  nor notice an ordinary arcana or outfit that is swapped during a run or a match. Play with people you trust.
- Maximum 4 players.

## Troubleshooting

**No "Online" line on the title screen**
- See [If it does not work](docs/INSTALL.md#if-it-does-not-work) in the installation guide.
- Linux / Steam Deck: check the launch option from the installation steps.

**Can't connect ("No answer")**
- Check the host's address. It can change when the host's computer changes from cable to Wi-Fi or restarts; the lobby shows the present one.
- Make sure the host chose **Host Game** before you joined.
- No **Invite Friends** line: Steam must be running. Join by address instead.
- Internet play: the host must forward **UDP 7890**, or everyone must be on the same virtual
  LAN (see above). Allow the game through the host's firewall.
- Everyone needs the same mod version and the same **Fast Connection** setting.

**"Could not join: ..." messages**
- *mod version mismatch:* everyone installs the same release.
- *the game is full:* the host's **Max Players** is reached. A player who just dropped out still
  holds a place for the Rejoin Time.
- *password:* enter the host's password in **Multiplayer Settings** and join again. After five wrong ones
  the message says how many seconds to wait.

**"Could not host. Another copy of the game or another program uses port 7890"**
- Close the other copy of the game (look in the Task Manager), or restart the computer.

**"... has another version of the game"**
- You can play, but rooms and enemies may differ. Update the game on both computers (Steam: check the files; other shops may be behind).

**"Online play is off: your save could not be protected"**
- The mod could not protect your save with this version of the game, so it does not connect.
  Please report it.

**Reporting a bug**
- Tell whoever gave you this version, or open an issue on the
  [Issues page](../../issues), and say
  what happened. Attach `BepInEx/LogOutput.log` from every player involved. The logs can contain
  IP addresses, so remove those before you post them.
- For something that "felt wrong": turn on **Problem Recorder** in the settings (all players),
  and press **F8** right after it happens. Everyone with the recorder on saves the last 30 seconds
  into `BepInEx/wol-recordings`. Attach those files too.

## Source code and license

The mod is open source under the [MIT License](LICENSE): you can read the code, audit it,
modify it and share your changes. To build it yourself or contribute, see
[docs/BUILDING.md](docs/BUILDING.md). Third-party components are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

This is an unofficial fan project, not affiliated with or endorsed by the makers of Wizard of
Legend.

## Uninstalling

See [Removing the mod](docs/INSTALL.md#removing-the-mod) in the installation guide.
