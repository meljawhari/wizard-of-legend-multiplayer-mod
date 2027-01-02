# How to install the mod

<!-- THUNDERSTORE
There are two ways. Take one of them, not both:

- **[With a mod manager](#with-a-mod-manager)** - the easiest. A free program installs everything and keeps it up to date.
- **[By hand](#by-hand)** - you copy the files yourself. After that you start the game from Steam as always.
THUNDERSTORE -->

- [Windows](#windows)
- [If it does not work](#if-it-does-not-work)
- [Updating to a new version](#updating-to-a-new-version)
- [Removing the mod](#removing-the-mod)
- [Linux / Steam Deck](#linux--steam-deck-proton---should-work-not-yet-tested) and [macOS](#macos-untested)

You do this once. **Everybody who wants to play together does it on their own computer, with the same version of the mod.**

<!-- THUNDERSTORE
## With a mod manager

A mod manager is a free program that installs mods for you. Any mod manager that supports **Wizard of Legend** on Thunderstore will do.
The mod's page there is **[Online Multiplayer](https://thunderstore.io/c/wizard-of-legend/p/meljawhari/Online_Multiplayer/)**. If you have no mod manager yet, get one first: the page
**[thunderstore.io](https://thunderstore.io/)** links one.

1. Did you install this mod by hand before? Then [remove it](#removing-the-mod) first, BepInEx too. Two of them get in each other's way.
2. Open the mod manager and choose the game **Wizard of Legend**. If it asks for a profile, take the one that is there.
3. Look for **Online Multiplayer** in its list of mods, and install it. **BepInEx**, the helper program that it needs, comes along by itself.
4. Start the game **from the mod manager**, with the button that starts it with mods. A black window with text opens beside the game.
   That is normal: leave it open, closing it closes the game too. A yellow line in it says that the mod "targets a wrong version of BepInEx". That does no harm.
   You do not want to see it? [Turn it off](#turn-off-the-black-window).
5. On the title screen there is a new line **Online**, below **Versus**. That's it, you can play.

**Always start the game from the mod manager.** If you start it from Steam, it runs without the mod.

### Turn off the black window

The window is the log of BepInEx. You do not need it to play.

1. Quit the game.
2. In the mod manager, open its page for the settings of mods. In Gale it is **Edit mod config**.
3. Choose **BepInEx** there, and look for the part **Logging.Console**.
4. Set **Enabled** to off. From the next start on, the window stays away.

The log is still written into a file, in case something goes wrong.

### Steam invites

If the game is closed and you accept an invite, Steam starts it without the mod, and nothing happens. There are two ways around that.

**The simple way:** start the game from the mod manager *before* you accept an invite.

**Once and for all:** let Steam start the game with the mod. This is new. With real Steam it has been tried once, on 2 January 2027:
Steam started the game with the mod. Accepting an invite while the game is closed has not been tried yet.

1. Start the game from the mod manager. On the title screen choose **Online**, then **Set Up Steam Invites**, then **Copy**. Quit the game.
2. In Steam, open your **Library**, right-click **Wizard of Legend** and choose **Properties...**. Stay on the page **General**.
3. Click into the box **Launch Options** and press **Ctrl+V**. A long line appears. It is saved by itself: close the window.
   Was there something in the box already? Put a blank behind it and paste after that.

From then on, **start the game from Steam** and no longer from the mod manager. You still use the manager for updates.

Once you have chosen Copy, the line under **Online** is called **Steam Invites Help**. The mod cannot see whether you have pasted the line into
Steam, so if you have not done it yet, or Steam still starts the game without the mod, choose it: you can copy the line again there.

Do it again if you use another profile or move the mod manager's folder. Empty the box **Launch Options** first, start the game from the mod
manager, and you find **Set Up Steam Invites** under **Online** once more. **Empty the box again before you remove the mod or the
mod manager**, or the line leads to files that are gone.

## By hand
THUNDERSTORE -->

You need two downloads: **BepInEx**, a free helper program that lets the game load mods, and **the mod** itself.

## Windows

**Step 1 - Open the game's folder**

1. Close the game if it is running.
2. In Steam, open your **Library**.
3. Right-click **Wizard of Legend**, then **Manage**, then **Browse local files**.
4. A window with the game's files opens. One of them is called `WizardOfLegend` or `WizardOfLegend.exe`.
   This is **the game's folder**. Leave the window open.

**Step 2 - Put BepInEx into the game's folder**

1. Download this file: **[BepInEx_win_x64_5.4.23.6.zip](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip)**.
   If the link does not work, take the file from the list **Assets** on
   [BepInEx's own page](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). We tested the mod with exactly this version.
2. Open your **Downloads** folder. Right-click the file, choose **Extract All...**, then **Extract**.
   (A zip file is a parcel. This unpacks it.)
3. A new window shows what was inside: a folder `BepInEx` and a few files, one of them `winhttp` or `winhttp.dll`.
4. Press **Ctrl+A** to select everything, then **Ctrl+C** to copy.
5. Click into the window with the game's folder and press **Ctrl+V** to paste.

`BepInEx` and `winhttp` must now be right beside `WizardOfLegend`, not inside another new folder.

**Step 3 - Start the game once**

1. Start the game from Steam. Wait until you see the title screen, then quit.
2. Look into the game's folder again and open the folder `BepInEx`. There is now a folder `plugins` in it.
   That means BepInEx works. If it is missing, see [If it does not work](#if-it-does-not-work).

**Step 4 - Put the mod into the folder `plugins`**

1. Download `WolMultiplayer-vX.Y.Z.zip` from the [Releases page](../../../releases). X.Y.Z stands for the version.
   It is in the list **Assets**. You do not need the two files called "Source code".
2. Right-click the file, choose **Extract All...**, then **Extract**, as before.
3. In the new window press **Ctrl+A**, then **Ctrl+C**.
4. In the game's folder open `BepInEx`, then `plugins`, and press **Ctrl+V**.

This is how it looks when it is right (Windows may hide the endings `.dll`, `.exe`, `.txt` and `.md`):

```
Wizard of Legend                 the game's folder
  WizardOfLegend.exe
  winhttp.dll
  BepInEx
    core
    plugins
      WolMultiplayer.dll
      LiteNetLib.dll
      System.Runtime.Serialization.dll
      WolHud                     a folder with small pictures
      WolMultiplayer-LICENSE.txt
      WolMultiplayer-THIRD-PARTY-NOTICES.md
```

There are a few more files and folders; they are not shown here. The last two of the mod are licences, only there to be read.

**Step 5 - Check that it worked**

Start the game. On the title screen there is a new line **Online**, below **Versus**. That's it, you can play.

## If it does not work

There is no line **Online** on the title screen? Look at these one after the other, and start the game again after each change.

- **Is everything in the right place?** Compare your folders with the list above. The usual slip is one folder too many:
  `plugins`, then `WolMultiplayer-v...`, and the files only in there. Move the files themselves into `plugins`.
  The same goes for BepInEx: `winhttp` must be right beside `WizardOfLegend`.
- **Is there no folder `plugins`?** Start the game once after step 2 and quit. If it still does not come, BepInEx does not run:
  do step 2 again.
- **Is it the right BepInEx?** The name of the file must have `win_x64` and a number that begins with `5.4` in it.
  BepInEx 6, and files with `x86` or `linux` in the name, do not work here. Took the wrong one? Delete the folder `BepInEx`
  and the file `winhttp` from the game's folder and do steps 2 to 4 again.
- **Did Windows hold the files back?** Right-click each downloaded zip file and choose **Properties**. If there is a box
  **Unblock** at the bottom, tick it, press **OK**, and unpack and copy the files again.
  If `winhttp` or one of the mod's files has disappeared, your virus scanner may have taken it away: look at its messages.
- **Still nothing?** Send the file `LogOutput` or `LogOutput.log` from the folder `BepInEx` to whoever gave you the mod. If there
  is no such file, tell them that: it means that BepInEx did not start.

## Updating to a new version

<!-- THUNDERSTORE
**With a mod manager:** it shows that there is a new version. Update it there, and start the game from the manager again.

**By hand:**
THUNDERSTORE -->

1. Close the game.
2. Do step 4 again with the new zip file. When Windows asks, choose **Replace the files in the destination**.
3. Everybody you play with does the same. You do not need BepInEx again, and your settings stay.

## Removing the mod

<!-- THUNDERSTORE
**With a mod manager:** uninstall it there. If you have put a line into Steam for the invites: in Steam, right-click the game,
**Properties...**, and empty the box **Launch Options**.

**By hand:**
THUNDERSTORE -->

Close the game and open `BepInEx`, then `plugins`, in the game's folder. Delete `WolMultiplayer.dll`, `LiteNetLib.dll`,
`System.Runtime.Serialization.dll`, the folder `WolHud` and the two licence files that begin with `WolMultiplayer-`.
The mod is then gone.

BepInEx can stay. To remove it too, delete the folder `BepInEx` and the files `winhttp.dll`,
`doorstop_config.ini`, `.doorstop_version` and `changelog.txt` from the game's folder. This also removes all other mods
and their settings.

## Linux / Steam Deck (Proton) - should work, not yet tested

1. Download the Windows version of BepInEx from step 2 above (`BepInEx_win_x64_5.4.23.6.zip`): the game runs through Proton.
2. Extract it into the game folder, next to `WizardOfLegend.exe`.
3. In Steam, open the game's Properties > Launch Options and enter:
   `WINEDLLOVERRIDES="winhttp=n,b" %command%`
4. Start the game once and quit.
5. Extract the mod's zip into `BepInEx/plugins`, as in step 4 above. It is the same zip on every platform.

To remove BepInEx, take the launch option out again as well.

## macOS (untested)

1. Download the macOS build of BepInEx 5.4 (`BepInEx_macos_universal_5.4.23.6.zip`) from
   [BepInEx's own page](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6).
2. Extract it into the game folder and follow the
   [BepInEx installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html)
   to set up `run_bepinex.sh` and the Steam launch option.
3. Start the game once and quit. Then extract the mod's zip into `BepInEx/plugins`.
   If it works on your Mac, please let us know!

To remove BepInEx, take the launch option out again as well.

Installed? [How to play](../README.md#how-to-play) says how to host and join.
