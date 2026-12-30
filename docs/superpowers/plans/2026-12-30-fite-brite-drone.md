# FiteBriteDrone Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One programmable-block script for the large-grid ship `Fite Brite Drone_7` that fights and docks by itself like `AssaultDrone` when nobody is there, and becomes a pilot's assistant when a pilot sits in the cockpit or stands by the ship.

**Architecture:** New project `src/FiteBriteDrone`, started as a copy of `src/AssaultDrone/Program.cs` (flight, docking, state machine), cut down, then joined with the existing modules `DockRadio`, `Net`, `LaserLink`, `NetHelp`, `Lane`, `Service`, `ServiceGuest`, `Scanner`. New code of its own: pilot presence and the two modes, power fallback, icon screens. Tests run the real `Program.cs` on mock blocks, in a simulator copied from `tests/AssaultDroneSim`.

**Tech Stack:** C# 6 (in-game compiler), .NET Framework 4.7.2 class library built against the game's `Bin64` DLLs (`SEBin`), xUnit simulator (net472), `tools/pbmin.py`.

**Spec:** `docs/superpowers/specs/2026-12-30-fite-brite-drone-design.md`

## Global Constraints

- The minified script (`python tools/pbmin.py src/FiteBriteDrone/Program.cs --no-clip`) must stay **at most 100,000 characters**. Measured start: AssaultDrone as it is plus all eight modules = 97,989. Every task ends with this measurement, written into the task report.
- Size budget per task is given in the task. Over budget: stop and report, do not squeeze by making code unreadable.
- C# 6 only: no tuples, `is X x`, local functions, `default` literal, throw expressions, digit separators, target-typed `new()`. Build: `cd src/FiteBriteDrone && dotnet build FiteBriteDrone.csproj -v minimal -nologo -p:LangVersion=6`. MSBuild output is Polish ("Kompilacja powiodła się", "Liczba błędów"); the `MSB3270` warnings are harmless.
- No hard-coded game values: capacities, thrust, mass, ranges are read from blocks. CONFIG holds the user's choices only.
- Config switches are `static readonly bool`, not `const bool`.
- Anything named `_x` is a script identifier (pbmin renames it), never an API member.
- No timer-driven search for new blocks: blocks are read at Recompile and on the command `odswiez` only.
- Code comments and identifiers in English; README, panel texts and command names in Polish without diacritics on screens (as in AssaultDrone and LargeFighter). Never the long dash, only `-`.
- `Main()` ends with `Echo` of `Runtime.LastRunTimeMs` and `Runtime.CurrentInstructionCount`.
- Do not edit `src/AssaultDrone`, `src/LargeFighter`, `src/StartShip` or `src/TrafficControl`. A module in `src/Modules` may be changed only when a task says so, and then every simulator that uses it is run again.
- No git commits: the working tree holds other sessions' uncommitted work. Paweł commits on request.
- Tests: `dotnet test tests/FiteBriteSim/sim.csproj -nologo -v quiet` (needs the installed game).

## Review Focus

1. Pilot walks into sensor range while the drone is in the docking corridor: it must release the controls only when that leaves the ship stopped and clear of the port, never half way in with thrust cut (test in Task 4).
2. Pilot in the cockpit, an enemy in sight, battery low: the drone must not take the controls and must not arm the warhead (tests in Task 4).
3. No sensor, or sensor destroyed: presence falls back to the cockpit only, and the script still switches modes (test in Task 4).
4. Hydrogen engine needed but the tank is empty and there is no ice: no on/off flapping, one alarm (test in Task 5).
5. A radio message that belongs to `DockRadio` arrives while `Net` listens on the same unicast listener: both still get theirs (test in Task 6).

---

### Task 1: Project and simulator scaffold

**Files:**
- Create: `src/FiteBriteDrone/Program.cs` (copy of `src/AssaultDrone/Program.cs`), `src/FiteBriteDrone/FiteBriteDrone.csproj`, `src/FiteBriteDrone/Properties/AssemblyInfo.cs`
- Create: `tests/FiteBriteSim/` (copy of `tests/AssaultDroneSim/`: `Mock.cs`, `World.cs`, `Drone.cs`, `Access.cs`, `Tests0.cs`..`Tests8.cs`, `sim.csproj`, `run.sh`, `.gitattributes`)
- Modify: `src/SpaceEngineersScripts.sln`

**Interfaces:**
- Produces: a building project and a green test run on an unchanged copy; `tests/FiteBriteSim/sim.csproj` whose default `Src` is `..\..\src\FiteBriteDrone\Program.cs`.

- [ ] **Step 1:** Copy the project. New uppercase `ProjectGuid` in the `.csproj`, `RootNamespace` and `AssemblyName` = `FiteBriteDrone`; the same GUID lowercase in `AssemblyInfo.cs` `Guid(...)`, `AssemblyTitle` and `AssemblyProduct` = `FiteBriteDrone`. Keep the `SEBin` property block. Register in the `.sln` (a `Project`/`EndProject` pair and 4 `ProjectConfigurationPlatforms` entries).
- [ ] **Step 2:** Copy the simulator; in `sim.csproj` change the default `Src` and the header comment; in `run.sh` the script path.
- [ ] **Step 3:** Build. Expected: "Kompilacja powiodła się", 0 errors.
- [ ] **Step 4:** `dotnet test tests/FiteBriteSim/sim.csproj -nologo -v quiet`. Expected: the same pass count as `tests/AssaultDroneSim` gives today (run that one first and note the number).
- [ ] **Step 5:** `python tools/pbmin.py src/FiteBriteDrone/Program.cs --no-clip`. Expected: about 53,971 characters. Write the number in the report.

### Task 2: Cut what the spec leaves out

**Files:**
- Modify: `src/FiteBriteDrone/Program.cs`
- Modify/delete: the tests in `tests/FiteBriteSim/Tests*.cs` that cover removed features; `Drone.cs`/`Access.cs` where they reach removed members

**Size budget:** at most 44,000 characters after this task (DockRadio included).

Remove, with their CONFIG constants, state fields, saved state in `Save()`/`Load()` and panel lines:

- patrol: `St.Patrol`, `StartPatrol`, the command `patrol`, `PatrolM`;
- calls to other drones: `Calls`, `CallOthers`, `CallTimes`, `CallAgainM`, `CallM`, `CallRange`, `LoudCall`, and the reaction to a call;
- ammunition from the base: `Refill`, `GunsFull`, `Blueprint`, `OrderAmmo`, `AmmoBlueprints`, and `St.Back` with `Resume` (return to the fight after refilling);
- the lost base: `SeekWait`, `SeekRanges`, `LostBoom`, `Report`, the channel `PaoloDrone.lost`, `ReportRange`;
- the dead man's switch: `Fuse`, `DeadManSec`;
- neutrals after damage: `Neutrals`, `NeutralSec`;
- the discreet antenna: `Antenna`, `Discreet`, `QuietRange` (the antennas keep the range the user set; `DockRadio.Setup(..., antennas: false)` semantics as documented in `src/Modules/DockRadio.cs`);
- spacing from other drones by the sensor: `KeepM` and its code (the sensor gets a new job in Task 4).

Keep: states `Idle, Docked, Leave, Fight, Home, Dock, Doomed`; commands `atak`, `wroc`, `dock`, `stop`, `auto`; the warhead rules (`SafeM`, `BoomSec`, `SelfDestruct`, the 2 s base-answer rule); the base memory in Custom Data; lights; naming.

- [ ] **Step 1:** Delete the tests of the removed features; list in the report which test classes/methods went and why.
- [ ] **Step 2:** Remove the code. Build until clean with 0 warnings about unused fields.
- [ ] **Step 3:** Run the tests. Expected: all remaining pass.
- [ ] **Step 4:** Measure the minified size. Expected: at most 44,000.

### Task 3: From a small drone to this ship

**Files:**
- Modify: `src/FiteBriteDrone/Program.cs`, `tests/FiteBriteSim/Drone.cs`, `tests/FiteBriteSim/World.cs`
- Test: `tests/FiteBriteSim/TestsShip.cs` (new)

**Size budget:** +2,000.

The mock ship in `Drone.cs` becomes this ship: large grid (2.5 m cells), mass 272,000 kg dry, 22 ion thrusters laid out as in the spec (6 push forward, 4 back, 4 + 4 up/down pairs, 2 + 2 sideways; take the true split from `Fite Brite Drone_7.blocks.txt` produced by `python tools/bplist.py "Fite Brite Drone_7"`), 1 hydrogen thruster, 2 gyros, the connector on the tail facing backward, the cockpit as `_pit` beside the Remote Control, 1 fixed artillery gun, 2 assault turrets, 2 gatling turrets, 4 interior turrets.

Changes in the script:

- `FightMin = 1700`, `FightMax = 1900` (m), `LeashM = 3000`, `TurnM` and the stand-off distance before the port derived from the ship's box (`DockRadio` already sends the box) and its braking distance, not from constants tuned for a 10 t drone.
- Ammunition: `_ammo` counts every kind the ship's guns accept (all `IMyUserControllableGun` without `Ignore`); "no ammunition" for the return = the **fixed artillery gun and the assault turrets** are all empty. Gatling and interior turrets do not decide.
- The connector is a large one: do not send flag 32 (small connector) of `docs/dock-protocol.md`.
- The axes of the ship come from the Remote Control or cockpit (`_pit`), never from the grid: the cockpit's forward is the grid's Down.
- The hydrogen thruster (`IMyThrust` whose `BlockDefinition.SubtypeId` contains `Hydrogen`) is kept apart in `_h2Thr`; it is not counted in the thrust the flight code plans with. `H2Thrusters(bool on)` sets `Enabled`.

- [ ] **Step 1: failing tests** in `TestsShip.cs`:
  - `DocksTailFirst_FromTwoKm`: ship 2,000 m from a resting base, command `wroc`; within 600 s of simulated time the connector is `Connected`; the closing speed at the moment of `Connectable` is at most 0.3 m/s; the ship never overlaps the base's box.
  - `BrakingFitsTheMass`: at 100 m/s towards the port the ship is slower than 5 m/s when it reaches the stand-off point.
  - `ReturnsWhenBigGunsAreEmpty`: fighting, artillery and both assault turrets at 0 rounds, gatlings full: state becomes `Home` with a reason that names ammunition.
  - `StaysWhenOnlyGatlingsAreEmpty`: gatlings at 0, big guns full: state stays `Fight`.
  - `HydrogenThrusterNotPlanned`: with the hydrogen thruster removed from the mock the measured thrust per side is unchanged.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3:** Implement. Adjust the old tests whose numbers assumed the small drone (list each in the report).
- [ ] **Step 4:** Run all tests. Expected: PASS.
- [ ] **Step 5:** Build with `-p:LangVersion=6`, measure the size.

### Task 4: Pilot presence and the two modes

**Files:**
- Modify: `src/FiteBriteDrone/Program.cs`, `tests/FiteBriteSim/World.cs` (mock sensor and seated pilot)
- Test: `tests/FiteBriteSim/TestsPilot.cs` (new)

**Size budget:** +2,500.

**Interfaces:**
- Produces: `bool _pilot` (true = pilot mode), `bool Seated()` (somebody controls a cockpit of the ship; a cryo chamber does not count), `bool Near()` (the sensor reports a character who is owner or faction), `void Presence()` called once a second.

CONFIG: `const double PilotGoneSec = 60;` `static readonly bool SensorSetup = true;`

Rules (spec, "Tryby"):

- `_pilot` becomes true at once when `Seated() || Near()`. It becomes false after `PilotGoneSec` seconds without either.
- At Recompile, when `SensorSetup`: the sensor detects players and enemies, not asteroids/floating objects, all six extents at the block's maximum (read `MaxRange`), without `Ignore` in its name.
- Entering pilot mode in `Fight`, `Home`, `Leave`, `Idle`: release gyro override and thrust override, AI Offensive and AI Flight off, dampeners on, state `Idle`, automatic launch held. In `Dock` inside the corridor (`Corridor(...)` true): finish the creep-in or back out to the stand-off point first, then release.
- In pilot mode: no automatic launch, no automatic return, warhead disarmed every second and `Doomed` never entered; `wroc` works and flies with the pilot aboard until `stop`; `atak` answers `Pilot na pokladzie`.
- Leaving pilot mode: undocked = state `Idle` with the automatic attack as in AssaultDrone; docked = `Docked`. `H2Thrusters(false)` in drone mode; in pilot mode the script does not touch them.

- [ ] **Step 1: failing tests** in `TestsPilot.cs`:
  - `SeatedPilot_StopsAutoLaunch`: docked, enemy seen longer than `LaunchSec`, pilot seated: still `Docked` after 30 s.
  - `PilotByTheShip_StopsAutoLaunch`: same, pilot not seated, sensor reports him.
  - `PilotGone_60s_ThenDroneMode`: pilot leaves at t; `_pilot` true at t+59, false at t+61.
  - `PilotArrives_InFight_ReleasesControls`: state `Fight`, pilot seated: gyro override false, AI Offensive and Flight disabled, dampeners on, state `Idle`.
  - `PilotArrives_InCorridor_NoThrustCutHalfWay`: state `Dock` inside the corridor: the ship ends either connected or stopped (speed below 0.1 m/s) outside the base's box, never drifting inside it.
  - `Pilot_LowBattery_NoTakeoverNoWarhead`: pilot seated, enemy seen, charge below `DoomCharge`: state not `Home` and not `Doomed`, warhead `IsArmed` false, countdown stopped.
  - `Wroc_WithPilot_Docks`: pilot seated, `wroc`: ends `Connected`; `stop` on the way releases the controls.
  - `NoSensor_CockpitOnly`: no sensor on the ship: seated pilot switches modes, `Near()` is false, no exception.
  - `SensorDestroyed_CockpitOnly`: sensor not functional: same.
  - `H2Thruster_OffInDroneMode_UntouchedWithPilot`.
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run all tests. Expected: PASS.
- [ ] **Step 5:** Build, measure.

### Task 5: Power fallback

**Files:**
- Modify: `src/FiteBriteDrone/Program.cs`, `tests/FiteBriteSim/World.cs` (mock reactor, hydrogen engine, tank, generator, ice)
- Test: `tests/FiteBriteSim/TestsPower.cs` (new)

**Size budget:** +2,000.

**Interfaces:**
- Produces: `void Power()` once a second; `double _h2` (0..1 or -1 = no tank), `double _o2`, `double _ice` (kg), `double _uran` (kg), `bool _engOn` (the script wants the engine), `bool _engDead` (wanted, none can run), `bool _reacOn` (a reactor gives power). Read by Task 8.

CONFIG: `const double EngOnPct = 0.20, EngOffPct = 0.40, H2Fill = 0.90;`

- Engine wanted when `_charge < EngOnPct` and (no reactor is working or the reactors' `CurrentOutput` is at `MaxOutput`); no longer wanted when `_charge > EngOffPct`. Otherwise every hydrogen engine without `Ignore` is off.
- `_engDead` when wanted and no engine is functional, or the tank is empty and there is no ice. One alarm, no toggling of `Enabled` in that state more often than once in 10 s.
- The generator is on while `_h2 < H2Fill` and `_ice > 0`, else off. When docked the batteries recharge as AssaultDrone does it; the engine is never started while docked.

- [ ] **Step 1: failing tests**: `EngineStarts_Below20_ReactorsEmpty`, `EngineStaysOff_ReactorsCover`, `EngineStops_Above40`, `Hysteresis_NoFlapBetween20And40`, `EngineDead_EmptyTankNoIce_OneAlarmNoFlap` (over 60 s `Enabled` changes at most 6 times and `_engDead` is true), `Generator_RunsBelow90WithIce_StopsWithout`, `Docked_EngineNeverStarts`, `NoEngineOnShip_NoException`.
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run all tests. Expected: PASS.
- [ ] **Step 5:** Build, measure.

### Task 6: Radio modules - repairs and the laser link

**Files:**
- Create: `src/Modules/LaserShip.cs` (the ship end of the laser link only, see below)
- Modify: `src/FiteBriteDrone/FiteBriteDrone.csproj` (add `..\Modules\Net.cs`, `LaserShip.cs`, `NetHelp.cs`, `Lane.cs`, `Service.cs`, `ServiceGuest.cs`; **not** `LaserLink.cs`), `src/FiteBriteDrone/Program.cs`
- Modify: `docs/laser-protocol.md` (a short section "LaserShip": what it is and what it leaves out), `CLAUDE.md` (one line beside the LaserLink line)
- Test: `tests/FiteBriteSim/TestsRadio.cs` (new); reuse the base and welder-drone mocks of `tests/TrafficSim/World.cs` and `tests/LaserSim/World.cs` by copying what is needed. The base in the laser tests runs the real `LaserLink.cs` with `_llBase = true` (as `tests/LaserSim` does), so the two modules are proven to talk to each other.

**Size budget:** +30,000 (the modules) and at most +1,500 of glue. `LaserShip.cs` alone: at most half of what `LaserLink.cs` minifies to (measure both, report both).

**`LaserShip.cs` (Paweł, 2026-12-30: the laser is too complicated, make it simpler).** `LaserLink.cs` stays as it is: the base (`src/TrafficControl`) and `src/ShipLaser` use it and it is tested in the game. `LaserShip.cs` speaks the same messages (`docs/laser-protocol.md`: `LASER` with `n`, `p0`..`p3`, `v`, `on`; `zajety=1`; `WROG` with `id`, `poz`, `v`, `nazwa`) and gives the host the same names, so a host swaps one file for the other: `LaserSetup(List<IMyTerminalBlock>)`, `LaserTick(Vector3D)`, `LaserHear(NetMsg)`, `LaserFoe(long, Vector3D, Vector3D, string)`, `LaserText()`, `bool _llUp`. A script must never join both.

Kept: the radio handshake, one link, aiming at where the base is now (last place + velocity x age), a new try every `LaserTry` s with the next antenna in turn, the range that follows the distance (`LaserSpare`, `LaserPad`, `LaserDrift`, `LaserMax`), `IsPermanent` switched off, `zajety=1` handled, an enemy told at most once in `LaserFoeSec`.

Left out: the base side (`_llBase`, receiving `WROG`, `_llOnFoe`, `LaserFoeChannel`); the second link (`LaserTwo`, `LaserApart`, `LaserNear`, the `on` bits of the base - it still sends its own `on`); the choice of the antenna by the side it faces (`LaserFace`, `Score`): the antennas simply take turns; the queue of enemies seen without a link (`_llWait`, `LaserFoeOld`, `wiek`): an enemy seen without a way to tell is dropped; `LaserText()` is one line (`LASER: lacze` / `LASER: celuje` / `LASER: szukam bazy` / `LASER: brak anten`).

Read first: the header comment of each module (the contract with the host), `src/ShipService/Program.cs` and `src/ShipLaser/Program.cs` (the two reference hosts), `docs/net-protocol.md`, `docs/laser-protocol.md`.

- Host members the modules need: `_time`, `_tmp`, `_pit`, `_cons`, `_mech`, `Refresh`. AssaultDrone names its clock `_t` and its block search `Scan`: rename in this script to what the modules expect rather than keeping two.
- One unicast listener: every pending message goes to `NetHear(msg)` first; when it returns false the message goes to the `DockRadio` path that exists today.
- In the constructor: `_netOn += LaserHear; _netOn += HelpHear;`. Each run: `NetTick(dt)`, `LaserTick(velocity)`, `GuestTick(why)`. After every block search: `LaserSetup(_tmp)`.
- `GuestTick(why)`: `why` is `"walka"` in `Fight`, `"leci"` in `Leave`/`Home`/`Dock` or when the speed is above 1 m/s, `"pilot leci"` when a seated pilot moves the ship, `"start"` in the first 60 s; `""` otherwise. `_nhQuiet` follows the same condition (see how `src/LargeFighter/Program.cs` sets it).
- `LaserFoe(id, position, velocity, name)` for every enemy the AI Offensive block or a turret reports (Task 7 adds the scanner's contacts).
- `_llBase` stays false.

**Radio silence while the laser link is up (Paweł, 2026-12-30: "with a laser link to the base it does not use the radio, only the laser, so as not to be detected; antenna short").** IGC messages travel over a laser link as over radio (`docs/laser-protocol.md`), so docking, repair calls and enemy reports keep working through the base.

- CONFIG: `static readonly bool Stealth = true;` `const float RadioRange = 2000;` (m, the antennas without a laser link) `const float QuietRange = 200;` (m, the antennas while a laser link is up; the API gives no lowest value, so it is the user's choice) `const double QuietAfter = 3;` (s of unbroken link before the radio goes short).
- The script owns the range of its radio antennas (without `Ignore`): `DockRadioStart(con, false)`. `void Radio()` once a second: link up for `QuietAfter` s = every antenna at `QuietRange`; link down = at once back to `RadioRange` with `Enabled` and `EnableBroadcasting` on. A property is written only when it differs. `Stealth = false`: always `RadioRange`.
- `ServiceGuest.cs` raises the range to `HelpRange` while a welder drone is wanted. Allowed module change, the only one in this task besides the new file: a host switch `bool _gsQuiet;` in `ServiceGuest.cs`, default false, and `GuestRadio(...)` is not called while it is true (nothing else changes for the other hosts). This script sets `_gsQuiet = Stealth` in its constructor: the range is its own business in both states. After the change build `src/ShipService` and `src/LargeFighter` (0 errors) and run `tests/TrafficSim` only if it joins `ServiceGuest.cs`; do not run or edit `tests/LargeFighterSim` (another session works there).
- Panel line: `Radio: cisza (laser)` / `Radio: 2000 m`.

- [ ] **Step 1: failing tests**:
  - `DockAnswer_StillReachesDockRadio`: with `Net` joined, the base's port answer arrives and `wroc` still docks.
  - `NetMessage_NotEatenByDockRadio`: a `Net` message to this ship reaches `HelpHear`.
  - `Damaged_Standing_AsksForWelder`: a damaged block, ship at rest, drone mode: a help call goes out (kind as in `docs/net-protocol.md`).
  - `Damaged_Fighting_IsSilent` and `Damaged_Flying_IsSilent`.
  - `Laser_AimsAtBase_AfterRadioHandshake`: near the base both sides exchange antenna positions; a laser antenna of the ship gets `SetTargetCoords` with the base's antenna position.
  - `Laser_ReportsFoe`: an enemy seen by a turret produces a foe message on the link.
  - `Laser_BrokenLink_AimsAgainWhereTheBaseIsNow`: the base moves at 20 m/s, the link drops for 30 s: the next `SetTargetCoords` is within 10 m of the base antenna's true place.
  - `Laser_NextAntennaTakesItsTurn`: the first antenna gets no link in `LaserTry` s: the second one is aimed.
  - `Laser_RangeFollowsDistance`: at 5,000 m the antenna's `Range` is 6,500 m within 5 %.
  - `Laser_BaseBusy_AsksOn`: the base answers `zajety=1`: the ship has no peer and keeps calling by radio.
  - `Laser_NoAntennas_NoException_TextSaysSo`.
  - `Stealth_LinkUp3s_AntennasShort`: link up for 2 s: `Radius` still 2000; after 4 s: 200 on every radio antenna without `Ignore`.
  - `Stealth_LinkLost_RadioBackAtOnce`: link drops: within 1.2 s `Radius` is 2000 and `EnableBroadcasting` true.
  - `Stealth_DamagedWithLink_AsksOverLaser_RangeStaysShort`: link up, a damaged block, ship at rest: the help call is sent and `Radius` never exceeds 200 during 30 s.
  - `Stealth_DockingOverLaser`: link up, antennas short, base 3,000 m away: `wroc` gets the port answer and docks.
  - `Stealth_Off_AlwaysRadioRange`.
  - `Stealth_IgnoredAntenna_Untouched`.
  - `Stealth_NoWritesWhenNothingChanges`: over 30 s of a steady link the mock antenna counts no more than one write of `Radius`.
- [ ] **Step 2:** Run. Expected: FAIL (compile errors count).
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run all tests. Expected: PASS.
- [ ] **Step 5:** Build, measure. **Gate:** at most 84,000 here (measured: the seven modules beyond DockRadio add about 44,000 together with the full `LaserLink.cs`, the scanner about 9,500 of that; `LaserShip.cs` should save about 4,000). Above it, stop and report with the per-module numbers.

### Task 7: Scanner

**Files:**
- Modify: `src/FiteBriteDrone/FiteBriteDrone.csproj` (add `..\Modules\Scanner.cs`), `src/FiteBriteDrone/Program.cs`
- Test: `tests/FiteBriteSim/TestsScan.cs` (new; `tests/ShipScannerSim/Tests1.cs` shows how the module is tested)

**Size budget:** +9,500 (module) and at most +800 of glue.

Read first: the header comment of `src/Modules/Scanner.cs`, the host `src/ShipScanner/Program.cs`.

- Host members: `_run`, `_pos`, instance `Ok(IMyTerminalBlock)` with the meaning the module states (there, whole, of this ship, no `Ignore`). AssaultDrone's `Ok` is static and weaker: make one `Ok` that satisfies the module and keeps the old callers correct.
- In the block search: `ScanClear()`, `ScanTake(b)` for every block, `_scan` = the first text panel with `ScanTag` in its name. When naming blocks and no panel has the tag, the transparent LCD (`BlockDefinition.SubtypeId` contains `TransparentLCD`) gets `ScanTag` appended.
- `EnableRaycast = true` on the cameras only when `_scan` is there.
- Schedule by `_run` (6 runs a second): `ScanLook()` on `_run % 6 == 0`, `ScanDraw()` on `_run % 3 == 2`, `RayTick()` otherwise. The flight code runs in every run as before.
- In drone mode with nobody near, the picture is not drawn (`ScanDraw` skipped) but `ScanLook` still feeds `LaserFoe` for every enemy contact.
- Command `skaner` = `ScanSwitch()`.

- [ ] **Step 1: failing tests**: `TransparentLcd_GetsTheTag_OnNaming`, `Contact_FromTurret_IsDrawn_WithPilot` (the panel receives sprites), `NoPilot_NoDrawing_ButFoeGoesToLaser`, `Skaner_Command_Toggles`, `NoPanel_NoRaycast` (no camera has `EnableRaycast` set).
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run all tests. Expected: PASS.
- [ ] **Step 5:** Build, measure. **Gate:** at most 94,000. Report what is left for Task 8.

### Task 8: Icon screens, panel text, lights

**Files:**
- Modify: `src/FiteBriteDrone/Program.cs`
- Test: `tests/FiteBriteSim/TestsScreens.cs` (new)

**Size budget:** what is left to 99,500. By the numbers above that is about 5,500, more if Task 2 cuts deeper than 44,000. Paweł's ruling (2026-12-30): when the room is short, **the icons give way**, nothing else. Order: three icon screens; if they do not fit, one icon screen (`LOT/WALKA`, with battery and H2 as two bars on it) and the rest as text on the PB's panel; if that does not fit, text only. Lights and block naming stay. Report which of the three it became and the numbers.

Read first: the icon screens of `src/LargeFighter/Program.cs` (section "the status screen, the icon screens and the doors") for the tile drawing and the fit to the visible part of the surface (`(TextureSize - SurfaceSize) / 2`, `SurfaceSize`). Write the smallest tile helper that serves three screens; do not copy LargeFighter's.

CONFIG: `const int ScrFlight = 0, ScrEnergy = 1, ScrGas = 2;` (`-1` frees a screen), `const double SlowSec = 30;` `static readonly bool CockpitScreens = true;`

- `LOT/WALKA`: mode (`DRON`/`PILOT`), state, speed, braking distance, nearest enemy and contact count (`Nearest()`, `Far()` of the scanner), rounds of the big guns.
- `ENERGIA`: batteries with a bar, reactors, uranium, hydrogen engine (`PRACUJE`/`wyl`/`NIEDOSTEPNY`).
- `GAZ/NAPRAWA`: H2, O2, ice, damaged blocks, welder drone state (`FixText()`), laser link (`_llUp`), port.
- Colours: green good, yellow watch, red bad; thresholds in CONFIG next to the screens.
- With a pilot one screen a second in turn; without one each screen once in `SlowSec`. At most one screen in a run, never in a run that draws the scanner (`_run % 3 == 2`).
- The PB's text panel keeps AssaultDrone's `Tell()` and gains the lines: mode, engine, laser (`LaserText()`), repair (`FixText()`).
- Lights (`Lights()` exists): add white steady = pilot mode and calm; blue steady = welder drone on its way or working (`_nhWho != 0`). Pilot mode never shows the "cannot return" orange.

- [ ] **Step 1: failing tests**: `ThreeScreens_GetSprites_WithPilot`, `EmptyCockpit_RedrawsOnlyEverySlowSec`, `NeverTwoScreensInOneRun`, `NeverWithScannerFrame`, `ScreenMinusOne_IsLeftAlone` (its `ContentType` is not changed), `Lights_WhiteInPilotCalm_BlueWithWelder`, `PanelText_ShowsModeEngineLaserRepair`.
- [ ] **Step 2:** Run. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run all tests. Expected: PASS.
- [ ] **Step 5:** Build, measure. Expected: at most 99,500.

### Task 9: Game compiler check, README, repo notes

**Files:**
- Create: `src/FiteBriteDrone/README.md` (Polish, in the manner of `src/AssaultDrone/README.md`)
- Modify: `CLAUDE.md` (one line under "Minifying for the game" naming `src/FiteBriteDrone` and what it joins)

- [ ] **Step 1:** Minify. Expected: at most 100,000, the tool exits without error.
- [ ] **Step 2:** Run the game's own compiler offline on `src/FiteBriteDrone/Program.min.cs` as `C:\Users\pawel\.claude\projects\D--Source-Repos-SpaceEngineersScripts\memory\reference_pb_whitelist_check.md` describes. Expected: no errors, no prohibited types.
- [ ] **Step 3:** README: what it does; "Wgranie" (pbmin, paste, Recompile; the base needs `src/TrafficControl`); what Recompile sets; the two modes with the table of the spec; commands; power; screens; lights; "Ustaw recznie" (the guns on the weapon list of the AI Offensive block; `Flee trigger` is not used); "Czego nie robi" (the spec's out-of-scope list); "Do sprawdzenia w grze", at least: AI Offensive sees an enemy while docked with AI Flight off, the main thrusters and the port during the tail-first approach, the sensor seeing the owner, the turn rate with 2 gyros, the hydrogen engine start under load, the laser handshake near the base.
- [ ] **Step 4:** State plainly at the top of the README: passes build, simulator and the game compiler; never flown in the game.
- [ ] **Step 5:** Full test run and final size in the report.
