![Insta-Kill for Persona 3 Reload](docs/banner.png)

# Persona 3 Reload Insta-Kill

A mod for the PC (Steam) version of Persona 3 Reload. Sprint into a weak Shadow in Tartarus and it dies on the spot, with no battle, much like the insta-kill in Persona 5 Royal.

You still get what the battle would have paid: EXP, yen and item drops, using the game's own rules.

**Also on [Nexus Mods](https://www.nexusmods.com/persona3reload/mods/135).**

## What it does

- **Sprint to kill.** No attack button needed. You must be at least 10 levels above the strongest enemy in the group, and you can change that number.
- **A circle marks the target** as you close in, but only on Shadows you can insta-kill.
- **Full-screen kill effect** in the game's blue style, using your own character's silhouette in whatever he is wearing. There is also a small version, or you can turn it off.
- **Rewards arrive right away.** EXP is split between the active party as usual, with normal level-ups.
- **Rare and strong Shadows** work too, and each has its own switch.
- **Sprint toggle.** Press sprint once to start and again to stop, instead of holding it.

Gatekeepers, other bosses and the Reaper always start a normal battle.

## What you need

- Persona 3 Reload on Steam, running in DirectX 12
- [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II), the mod loader
- The mod **Reloaded II Shared Lib: Reloaded.Hooks** (`reloaded.sharedlib.hooks`), which Reloaded-II can download for you

### Which versions of the game?

| Version | Works? |
| --- | --- |
| Steam, build of 2 April 2026 | Yes, tested |
| Later Steam updates | Should work. The mod looks for the game's functions by their code, and stays off if it can't find them all |
| Deluxe editions and extra costumes | Should work, not tested |
| Episode Aigis | Should work, not tested |
| Xbox and Game Pass | Unknown |

If the mod can't run on your version, it says so in its log and the game plays as normal. If you try an untested version, please report how it went.

### With other mods

- Other mods may change the same functions first. Since 1.7.1 the mod accepts that instead of switching itself off.
- Works with [Party Swap](https://github.com/zoneeater/persona3R_partyswap), tested in the game.
- Checked against the source code of P3RFix, Costume Framework, Unreal Essentials and the FeMC project, and found no conflicts. It has not been played with them installed.

## Install

1. **Back up your save files.**
2. Download [`p3rpc.instakill.zip`](download/p3rpc.instakill.zip) from here, or get it from [Nexus Mods](https://www.nexusmods.com/persona3reload/mods/135?tab=files).
3. Unzip it into the `Mods` folder inside your Reloaded-II folder. You should end up with `Mods/p3rpc.instakill/ModConfig.json`.
4. Open Reloaded-II, add `P3R.exe` if it isn't there yet, and tick **Insta-Kill** in its mod list.
5. Start the game from Reloaded-II.

You don't need to run Reloaded-II as administrator.

To remove the mod, untick it in Reloaded-II or delete its folder.

## Settings

Press **F7** in the game, or click in both controller sticks. Use up and down to pick a line, and left and right to change it.

![The settings menu](docs/menu.png)

| Setting | Default | What it does |
| --- | --- | --- |
| Insta-Kill | On | Turns insta-kills on or off |
| Sprint Into Shadows | On | Sprinting into a weak Shadow kills it |
| Special: Rare Shadows | On | Includes the rare Shadows that run from you |
| Special: Strong Shadows | On | Includes the strong Shadows |
| Hits From Behind Kill | Off | Any attack from behind also kills a weak Shadow |
| Levels Above Shadow | 10 | How far above the strongest enemy you must be |
| EXP, Yen, Items | On | Which rewards you get |
| Sprint Toggle | On | Press to sprint instead of holding |
| Kill Effect | Full | Full, Small or Off |
| Kill Sound | 6 | Volume from 0 (off) to 10 |

One more setting, **Ambush attack kills** (on by default), is in Reloaded-II under *Configure Mod*.

## Good to know

- **Held EXP.** If a kill's EXP would teach a Persona a skill it has no room for, that EXP is held until you win your next normal battle, so the game can ask which skill to forget. Held EXP is not saved, so win a battle before you quit. This part has not been tried in the real game yet.
- **First sprint.** The mod films your character running the first time you sprint steadily, so there may be one short stutter. It happens again if you change outfit.
- **Tested on one PC**, with the base game only.

## If something goes wrong

Look in `Mods/p3rpc.instakill/` for `instakill-log.txt`, which covers the latest run. Runs before that are `instakill-log-1.txt` to `instakill-log-4.txt`. Include the log if you report a problem.

The mod does not go online. It only writes its settings, its logs and two small check files.

## Building it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer. Point the build at the `x64` folder of the hooks mod, which has the Reloaded files it needs. If your Reloaded-II is somewhere other than `C:\Reloaded-II`, change the path:

```
cd src/p3rpc.instakill
dotnet build -c Release -p:ReloadedRefs=C:\Reloaded-II\Mods\reloaded.sharedlib.hooks\x64
```

Without `ReloadedRefs`, the project gets the same files from NuGet instead. That way has not been tested.

The result is in `bin/Release/net8.0`. Copy `p3rpc.instakill.dll`, `p3rpc.instakill.deps.json`, `ModConfig.json` and `Preview.png` into `Mods/p3rpc.instakill`.

The addresses the mod uses in the game are in `GameBuild.cs`. On any other build, `Signatures.cs` finds them again using the code patterns in `signatures.txt`. If a game update breaks the mod, the log names the functions it could not find, and those patterns need updating.

## Changes

- **1.7.1:** No longer switches itself off when another mod has already changed one of three small functions it uses.
- **1.7.0:** First public version.

## Licence and credits

Released under the [GNU General Public License v3.0](LICENSE).

This is an unofficial fan project, not connected to or endorsed by Atlus or Sega. It contains no game files. The artwork and sounds were made for the mod.
