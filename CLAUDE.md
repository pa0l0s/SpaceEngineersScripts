# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this repo is

Space Engineers Programmable Block (PB) scripts. Each folder in `src/` is one script, set up as a separate .NET Framework 4.7.2 class-library project in `src/SpaceEngineersScripts.sln`. The local build only exists to catch compile errors before a script is pasted into the game. The game compiles the source itself; the DLL from the build is never used.

- Every script is a `Program : MyGridProgram` class in `namespace ScriptingClass`. Most projects use `Program.cs`. Older ones use `Class1.cs`.
- The text between the `/// Copy code from here` and `//Copy to here` markers is what goes into the PB. The `using` lines and the namespace/class wrapper stay outside those markers, because the game provides them.
- `lib/` holds the game DLLs and their XML docs (`Sandbox.Common`, `Sandbox.Game`, `SpaceEngineers.Game`, `VRage.*`). Projects reference them with `..\..\lib\*.dll`. To check whether an ingame API member exists, grep the `lib/*.xml` docs, e.g. `grep -n "IMyShipController.HandBrake" lib/*.xml`.

## Build

Build one project (this is the only check available; there are no tests or linter):

```
cd src/<Project> && dotnet build <Project>.csproj -v minimal -nologo -p:LangVersion=6
```

- MSBuild prints its output in Polish: "Kompilacja powiodła się" means build succeeded, "Liczba błędów" is the error count.
- The 4 `MSB3270` architecture-mismatch warnings are harmless.
- `AutoManagr` already fails with one `CS0012` error about `MyStringHash` (missing VRage reference). Treat that build as clean as long as that is the only error.
- `BastionCopterHUD`, `MicroBarrleCopterHUD` and `SunChaser` reference the game's own `SpaceEngineers\Bin64` DLLs (the `SEBin` property in their `.csproj`) instead of `lib/`, because `lib/` is missing newer blocks such as the AI blocks. Building them needs the game installed.

## Minifying for the game

```
python tools/pbmin.py src/<Project>/Program.cs
```

- It takes the code between the copy markers and removes comments, line breaks and spaces that C# does not need. It also renames every `_field` identifier, the local variables and the script's own methods, types and constants (not those in CONFIG) to short names (`_a`, `_b`, most used first); `--no-rename` turns that off. A method that is `public`, `override` or called as `obj.Name` anywhere keeps its name. Anything named `_x` must therefore be a script identifier, never an API member or something reached as `obj._x`. Comments inside the `// ------- CONFIG -------` block stay, so the settings are still explained in the game.
- It writes `<script>.min.cs` next to the source and copies the result to the Windows clipboard. The README of each newer script tells the user to paste from the clipboard.
- The PB accepts at most 100,000 characters, so large scripts (StartShip is about 140 KB of source) depend on this step. A longer result is saved but not copied, and the tool exits with an error.
- A script that still does not fit gets the fields of one type put together (`double a, b = 1;`) near the end, and as the last step neighbouring locals are joined and long API calls, `true`/`false` and the spaces of CONFIG are shortened too (`short_calls`, `short_words`, `loose_statics`); one that fits is not touched by it.
- **Modules:** a script can be a `partial class Program` in several files. Add the other file to the script's `.csproj` (`<Compile Include="..\Modules\Service.cs" />`) and give it the same copy markers. `pbmin.py` then joins it to the script, with its `CONFIG` block below the main one. The game still gets one script for one PB.
- To check the minified version compiles: copy the project to a scratch folder, replace the code between the markers with the `.min.cs` content, and build it the same way.
- `src/Modules/DockRadio.cs` is the module for ships that dock to PaoloStartShip: the base gives every friendly ship that asks a free connector. How to use it: `docs/dock-protocol.md`.
- Repairs by the welder drone: a ship joins `Net.cs`, `NetHelp.cs`, `Lane.cs`, `Service.cs` and `ServiceGuest.cs` (`src/ShipService` is the ready script with nothing else in it; StartShip has its own hooks instead of `ServiceGuest.cs`). The drone side is `NetWork.cs`. Messages: `docs/net-protocol.md`.
- Server load: `src/Modules/Load.cs` keeps a script below an average of `CpuTick` ms for one game tick (the server damages programmable blocks that take too much). The host calls `LoadMeter` in every run and leaves the run out when `LoadRest` says so. What counts is ms for each second of the game, so running less often helps as much as shorter runs. Never leave out runs that steer near a moving port. `TrafficControl` has its own limit `CpuMs`, in ms for one run.
- `src/LargeFighter` joins the same repair set and uses the quiet mode `_nhQuiet` of `NetHelp.cs`: the ship is silent (no calls for a drone, one at work is sent away) while it fights, flees or flies.

- `src/TrafficControl` is the radio script of a base, station or ship, in a programmable block of its own: ports (the base side of `docs/dock-protocol.md`), flight control screens (`DockLcd.cs`), calling the welder drone (`Service.cs`) and the base end of the laser link. StartShip and StartShipBase have no radio code; TrafficControl tells StartShip on `PaoloShip.hold` (same construct only) when it must not turn.
- Laser link between one ship and the base (enemy reports, remote control from the base): `src/Modules/LaserLink.cs` with `Net.cs`; `src/ShipLaser` is the ready script for both sides. How it works: `docs/laser-protocol.md`.
- `src/Modules/LaserShip.cs` is a smaller module for a script that is only ever the ship end (`src/FiteBriteDrone`): the same messages and names, up to two links, no base side; it can release the link (`LaserFree`, message `koniec=1`). Join one of the two, never both.
- `src/JumpFighter` is the one-PB helper of a piloted jump ship (blueprint `JumpFighterS`): `src/FiteBriteDrone` without the drone, with the flee, block names and drone calls of `src/LargeFighter`. A fix in code that these share belongs in each of them.
- `src/HydroFighter` is `src/JumpFighter` for the hydrogen ship `HydroFighterS`: ice and uranium stay aboard (containers with `Lod=1`), the scanner takes any LCD (without a working one a cockpit screen), AI Offensive is kept off, no hydrogen flame into the port, and it joins `Load.cs`. The scanner keeps the last 10 grids, each for 10 min unseen and shows the port from the line `Dok=`. It also reads custom turret controllers as eyes of the scanner, turns their camera to the nearest contact that no gun tracks, and the command `salwa` fires the artillery turrets at it, led. Its clipboard is full (3 characters left: cut before adding). Shared fixes belong in both.
- `src/RailgunDrone` is `src/FiteBriteDrone` for the hydrogen ship `RailgunDroneP` with two fixed railguns: all thrusters fly (hydrogen too), hydrogen levels send it home, the script names and sets every block at the start, marks are lines in Custom Data, and what is over them goes to the base. In a fight AI Offensive only finds the enemy; the script flies the circle, aims and fires by turns (`Battle`). It docks by radio or from the line `Dok=`. Left out: laser link, warhead, hydrogen engine. It joins `Load.cs`. Its clipboard is full (about 1,300 characters left, and only because pbmin puts the fields of one type together at the end). Shared fixes belong in both. Tests: `tests/RailgunDroneSim` (`run.sh` its own, `shared.sh` those of FiteBriteDrone).
- `src/LaserScout` is the patrol drone for the small ion ship `LaserScoutDroneS`: it patrols round the GPS lines of Custom Data until called back or low on power (without them: random places, once each) up to 100 km from the base with the radio at 50 m and a laser link (`LaserShip.cs`; it rolls so that one of its two antennas sees the base), runs from enemies with the AI blocks, and docks by radio. Flying and docking are copies of `src/AssaultDrone`: shared fixes belong in both. Tests: `tests/LaserScoutSim`.
- Scanners of the faction tell each other what they see over the radio: `src/Modules/Share.cs` (message `WIDZE`), in `src/RailgunDrone`, `src/HydroFighter` and `src/ShipScanner`.
- `src/ShipReport` is a read-only script for a ship under construction: acceleration, lift, power, uranium and hydrogen times, cargo, jump range, firepower and sustained railgun fire, on the screen of the PB and in Echo. Weapon, jump drive and capacitor numbers are a table in the script (the API does not give them); what a thruster takes is read from `DetailedInfo`. For a jump cargo counts whole, for flight divided by the inventory multiplier. Tests: `tests/ShipReportSim`.
- `src/TurretTest` is a small read-only test: what every Custom Turret Controller aims at, on an LCD with `TurretTest=1` in its Custom Data.
- Contact scanner (who is around the ship, drawn on a panel): `src/Modules/Scanner.cs`; `src/LargeFighter` joins it, `src/ShipScanner` is the ready script with nothing else in it, for any ship with turrets or a sensor. What the host must have: the comment at the top of the module.

## Blueprint maps

```
python tools/bpmap.py "<blueprint name>" -o docs/<Name>-map.html --mark "<block>"
```

- It draws a deck-by-deck HTML map of a blueprint from the local blueprints folder (`%APPDATA%\SpaceEngineers\Blueprints\local`); a path to a `bp.sbc` file works too. Only the first grid is drawn.
- `--mark` highlights the first block whose name, type or subtype contains the text.
- Block sizes come from the game's `Content\Data` (`--content` points to another copy). Without it the tool prints a warning and draws every block as a single cell.

## Server configuration

We play on the public server [EU] Alehouse PVP Vanilla. Its settings are in `docs/server-configuration-ale.md`: the block inventory multiplier (10x) and the block limits (75,000 PCU in total, 9 welders, 9 drills, 6 pistons, 10 hydrogen tanks and so on) and the server rules (programmable blocks get 0.3 ms on average, restart every 4 hours, grids without power and under 20 blocks are deleted). Check a ship, drone or base design against that file before proposing it.

## PB compiler constraints

- **The in-game compiler is C# 6.** A normal `dotnet build` uses a newer language version and accepts syntax the game rejects, which is why the build command above pins `-p:LangVersion=6`.
- Not allowed: digit separators, tuples, `is X x` patterns, local functions, `default` literal, throw expressions, target-typed `new()`.
- Allowed: `$""` interpolation, `?.`, `??`, `nameof`, expression-bodied members.
- Only `Sandbox.ModAPI.Ingame` and `VRage.Game.ModAPI.Ingame` APIs exist in the game (block groups are read-only; `MyIni` is available in `VRage.Game.ModAPI.Ingame.Utilities`).
- `IMyInventory.CurrentVolume` and `MaxVolume` are in m³, not liters.
- Config switches are written as `static readonly bool`, not `const bool`. With `const`, the branches the switch turns off become unreachable code and produce compiler warnings.

## Adding a new script

1. Copy `src/EmptyTemplate/` to `src/<Name>/`.
2. In the `.csproj`, give the project a new `ProjectGuid` (uppercase) and change `RootNamespace` and `AssemblyName` to the new name.
3. In `Properties/AssemblyInfo.cs`, set the same GUID in lowercase in `Guid(...)`, and update `AssemblyTitle` and `AssemblyProduct`.
4. Register the project in `src/SpaceEngineersScripts.sln`: add a `Project(...)` / `EndProject` pair and 4 entries under `ProjectConfigurationPlatforms` (Debug/Release × ActiveCfg/Build.0).

## Architecture patterns used across scripts

- **One small task per run, to keep multiplayer servers from lagging** (from `src/AutoManagr/Program.cs`):
  - The code is built around `IManager.GetTasks()` and `IManagerTask.DoTask()/GetPriority()`.
  - Each `Main()` run executes at most one task. When the task queue is empty, it pulls the next manager's tasks, sorted by priority. When every manager has had a turn, the next round starts.
  - `GetTasks()` must stay cheap; the block API calls happen inside the tasks.
  - Large scans are split into fixed-size chunks, controlled by a const at the top of the file.
  - Every script ends `Main()` by printing `Runtime.LastRunTimeMs` and the instruction count with `Echo`.
  - `src/RoverHUD` is a newer, smaller example of the same pattern, using lambda `ActionTask`s.
- **Scripts that write status to LCDs** (`CargoDisplay`, `GridRadar`, `RoverHUD`):
  - The script reads a refresh / scan / render cycle of data from blocks and writes it to text surfaces.
  - It finds those surfaces through `IMyTextSurfaceProvider`, which covers both LCD panels and cockpit screens.
  - A `[Tag]` in a block's CustomName chooses which view that LCD shows.
  - The output is monospace text with `█`/`░` bars.
  - CargoDisplay splits long output into pages and never separates a section title from its items.
- **Sprite HUDs on cockpit screens** (`BastionCopterHUD`, `MicroBarrleCopterHUD`, `SunChaser`):
  - These draw with `IMyTextSurface.DrawFrame()` and `MySprite`, not with text, using built-in textures such as `SquareSimple`, `Triangle`, `Circle`, `CircleHollow`, `IconEnergy`, `IconOxygen` and `IconHydrogen`. Item icons such as `MyObjectBuilder_Ore/Ice` also work as textures. The full list of built-in textures is in the game's `Content/Data/LCDTextures.sbc`.
  - Sprite rotation is in radians, clockwise.
  - Before drawing, the script fits the layout to the visible part of the screen: `(TextureSize - SurfaceSize) / 2` and `SurfaceSize`.
  - SunChaser shows 3 screens when the cockpit has enough of them, and otherwise falls back to a single combined screen (`HudOne`).
  - SunChaser looks up its blocks again every 90 runs (every 12 while a key block is missing), so a ship rebuilt in the game is picked up without recompiling.
- **No hard-coded game values:** servers change the settings (inventory size, welding speed and so on), and they can change again later. Never write in a number that the game can tell.
  - Read it from the blocks at start (Recompile) and refresh it now and then: `MaxVolume`, `MaxEffectiveThrust`, `MaxStoredPower`, `MaxOutput`, `Capacity`, item mass and volume from `GetItemInfo()`.
  - The inventory multiplier for blocks: `(TotalMass - BaseMass) / (PhysicalMass - BaseMass)` from `CalculateShipMass()`, with some cargo on board.
  - Constants in CONFIG are for the user's choices (margins, limits, names). If the API does not give a value, say so in the comment next to the constant.
  - Example: `Room`, `MaxKg` and `Times()` in `src/WelderDrone/Program.cs`.
- **Configuration:** each script has a `// ------- CONFIG -------` block of consts at the top of the class. Newer scripts can also be configured through INI in the PB's CustomData. Blocks with `Ignore` in their name are skipped by automatic managers.

## Repo quirks

- Some projects have `bin/` and `obj/` committed even though `.gitignore` excludes them. Don't commit rebuilt binaries unless asked.
