# SunChaser Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** PB script that keeps a solar atmospheric ship under the sun by moving a Remote Control waypoint, and lands it by itself when the battery runs low.

**Architecture:** One PB script in `src/SunChaser/Program.cs`, same style as `src/BastionCopterHUD` (Update10, CONFIG consts, `static readonly bool` toggles, small jobs). A state machine OFF -> CHASE -> DESCEND -> FLARE -> LANDED drives the RC (cruise) or lift-thruster override (landing). Sun direction comes from a least-squares fit over solar panel outputs and their normals.

**Tech Stack:** C# 6 Space Engineers ingame API (`Sandbox.ModAPI.Ingame`), .NET Framework 4.7.2 class library for the compile check, `tools/pbmin.py` for the paste copy.

**Spec:** `docs/superpowers/specs/2026-12-21-sun-chaser-design.md`

## Global Constraints

- C# 6 only: no tuples, `is X x`, local functions, `default` literal, digit separators (see CLAUDE.md). Build with `-p:LangVersion=6`.
- Config toggles are `static readonly bool`, never `const bool` (PB "Unreachable code detected").
- Minified script (`tools/pbmin.py`) must stay under 100 000 characters.
- Values: `LandBatPct = 0.30`, `WarnBatPct = 0.40`, `SunZenithDeg = 15`, `MaxSpeed = 100`, `WaypointAhead = 5000`, `SpeedStep = 0.5`, `SunDeadbandDeg = 3`, `HeadingDeadbandDeg = 2`, `DescentSpeed = 5`, `FlareAlt = 30`, `FlareSpeed = 1`, `ChuteAlt = 300`, `ChuteSpeed = 20`, min cruise speed 3 m/s, land-energy margin 1.5.
- Lights and Sound Block: only blocks with `[Sun]` in the name. Battery charge mode is never changed.
- Panel rated power: large 0.16 MW, small 0.04 MW, names containing `Corner` half (same table as BastionCopterHUD `SolarRatedMW`). Panel normal = `WorldMatrix.Forward`. Only non-Corner panels feed the direction fit.
- There are no automated tests in this repo: the check for every task is a clean build (0 errors, 0 warnings with `--no-incremental`) plus the in-game check listed in the task.

## Review Focus

1. Sun right overhead (vertical panels ~0): direction must be "uncertain", waypoint unchanged - Task 2 check.
2. `stop` during DESCEND/FLARE: override cleared, RC off, dampeners on, lights restored - Task 5 check.
3. Script recompiled mid-flight: starts in OFF with no override left on (Storage not used for state; recompile = OFF, overrides cleared in constructor) - Task 1 check.
4. Battery already below the land threshold at `start`: goes straight to DESCEND - Task 4 check.
5. No RC / no panels / no gravity: Echo says what is missing, no exception - Task 1 check.

---

### Task 1: Project scaffold, blocks, states, arguments

**Files:**
- Create: `src/SunChaser/Program.cs`, `src/SunChaser/SunChaser.csproj`, `src/SunChaser/Properties/AssemblyInfo.cs` (copy from `src/BastionCopterHUD`, new GUID, names per CLAUDE.md "Adding a new script"; keep the `SEBin` property and VRage / netstandard / ObjectBuilders references)
- Modify: `src/SpaceEngineersScripts.sln` (project entry + 4 config lines)

**Interfaces:**
- Produces: `enum St { Off, Chase, Descend, Flare, Landed }`; fields `St _st`; `IMyShipController _rc` (first `IMyRemoteControl` on the construct), `IMyShipController _pit` (main cockpit or first controlled cockpit), `List<IMySolarPanel> _panels`, `List<IMyThrust> _thr`, `List<IMyBatteryBlock> _bats`, `List<IMyLightingBlock> _lights` (`[Sun]` only), `IMySoundBlock _sound` (`[Sun]` only), `List<IMyParachute> _chutes`, `List<IMySensorBlock> _sensors`; `void Refresh()`; `void SetState(St s)`; `void ReleaseAll()` (override 0 on all `_thr`, RC autopilot off, dampeners on); `void Main(string arg, UpdateType u)` handling `start`, `stop`, `land`, `refresh`.

- [ ] **Step 1:** Create the project files and register in the sln.
- [ ] **Step 2:** Constructor: `Runtime.UpdateFrequency = UpdateFrequency.Update10`, `Refresh()`, `ReleaseAll()` (Review Focus 3).
- [ ] **Step 3:** `Main`: arguments switch; `Echo` the state, the missing-block list (RC, panels, gravity - Review Focus 5) and `Runtime.LastRunTimeMs` + instruction count.
- [ ] **Step 4:** Build: `cd src/SunChaser && dotnet build SunChaser.csproj --no-incremental -v minimal -nologo -p:LangVersion=6` -> "Liczba błędów: 0", "Ostrzeżenia: 0".
- [ ] **Step 5:** In game (any grid with a PB, no RC): Echo lists "brak RC", no exception.
- [ ] **Step 6:** Commit `SunChaser: project scaffold, block discovery, states`.

### Task 2: Sun direction from panels

**Files:** Modify `src/SunChaser/Program.cs`

**Interfaces:**
- Consumes: `_panels`, `_rc`.
- Produces: `static double PanelRatedMW(string subtype)`; `bool SolveSun(out Vector3D sun)` (world unit vector, false = uncertain); fields `double _solarMW`, `double _solarRatedMW`, `double _zenithDeg`, `Vector3D _sunHoriz` (unit, horizontal), `bool _sunOk`.

- [ ] **Step 1:** `PanelRatedMW` per Global Constraints.
- [ ] **Step 2:** `SolveSun`: for non-Corner working panels r_i = `MaxOutput` / rated, n_i = `WorldMatrix.Forward`. Lit panels (r > 0.02) give equations n_i·s = r_i; solve the 3x3 normal equations (Σ n nᵀ) s = Σ r n (Cramer or Gauss, write it out - no library). Then for each shaded panel with n·s > 0, add it as equation n·s = 0 and solve once more. Normalise. Return false unless at least one panel facing up (n·up > 0.9) and one vertical panel (|n·up| < 0.3) are lit (spec step 5).
- [ ] **Step 3:** From gravity (`_rc.GetNaturalGravity()`): up = -normalize(g); `_zenithDeg` = acos(s·up); `_sunHoriz` = normalize(s - up(s·up)).
- [ ] **Step 4:** Echo: solar MW / rated MW, zenith angle, sun bearing relative to RC forward (deg), `_sunOk`.
- [ ] **Step 5:** Build (as Task 1 Step 4).
- [ ] **Step 6:** In game on the ship, landed in daylight: bearing points at the sun on screen within ~10°; standing exactly under the sun (or at night) shows "niepewne" (Review Focus 1).
- [ ] **Step 7:** Commit `SunChaser: sun direction from panel outputs`.

### Task 3: Power model and land threshold

**Interfaces:**
- Consumes: `_thr`, `_bats`, `_solarMW`, `_rc`.
- Produces: `double _batPct`, `double _hoverMW`, `double _altSurface`, `double _vVert`, `double LandThresholdPct()`; `List<IMyThrust> _lift` (thrusters whose force points up vs gravity, cos > 0.9), `List<IMyThrust> _horiz` (the rest).

- [ ] **Step 1:** `_hoverMW` = mass × |g| / (Σ lift MaxEffectiveThrust / Σ lift MaxPowerConsumption-from-table) - atmo thruster N/MW from game files: large-grid Large Flat 388 kN/MW, large-grid Large Atmo 386, large-grid Small Flat 250, small-grid Large Atmo 240, Large Flat 230, small ones 160. Mass from `_rc.CalculateShipMass().PhysicalMass`.
- [ ] **Step 2:** `_altSurface` via `TryGetPlanetElevation(MyPlanetElevation.Surface, ...)`; `_vVert` = velocity · up.
- [ ] **Step 3:** `LandThresholdPct()` = max(`LandBatPct`, (`_altSurface` / `DescentSpeed` / 3600 × `_hoverMW` × 1.5) / battery MWh max).
- [ ] **Step 4:** Echo: battery %, hover MW vs solar MW, land threshold %, power of `_lift` vs `_horiz` (Σ current thrust / max × power).
- [ ] **Step 5:** Build; in game hovering by hand: hover MW within ~20% of what the battery drain shows with no sun.
- [ ] **Step 6:** Commit `SunChaser: power model, land threshold`.

### Task 4: CHASE - Remote Control waypoint

**Interfaces:**
- Consumes: Task 2 + 3 fields.
- Produces: `void ChaseTick()` (once per second); fields `double _vCmd`, `Vector3D _wpDir`, `double _cruiseR` (distance from planet center at `start`).

- [ ] **Step 1:** `start`: needs RC, gravity, `_sunOk`; stores `_cruiseR`; `_vCmd` = current speed; if `_batPct` < `LandThresholdPct()` -> DESCEND (Review Focus 4), else CHASE.
- [ ] **Step 2:** `ChaseTick`: if !`_sunOk` keep everything. Else: err = `_zenithDeg` - `SunZenithDeg`; if |err| > `SunDeadbandDeg`: `_vCmd` += clamp(`SpeedGain` × err, -`SpeedStep`, +`SpeedStep`); clamp `_vCmd` to 0..`MaxSpeed`.
- [ ] **Step 3:** Below 3 m/s: RC autopilot off, dampeners on (hover). Otherwise: if angle(`_sunHoriz`, `_wpDir`) > `HeadingDeadbandDeg` or distance to waypoint < `WaypointAhead`/2: `_wpDir` = `_sunHoriz`; waypoint = planetCenter + normalize(pos + `_wpDir` × `WaypointAhead` - planetCenter) × `_cruiseR`; `ClearWaypoints`, `AddWaypoint`, `FlightMode = OneWay`, `SetCollisionAvoidance(true)`, autopilot on. `SpeedLimit` = `_vCmd` every tick.
- [ ] **Step 4:** `_batPct` < `LandThresholdPct()` -> DESCEND; < `WarnBatPct` -> alarm flag for Task 6.
- [ ] **Step 5:** Build; in game: `start` under the sun, ship turns west, speed changes ≤ 0.5 m/s per second, horizontal thrusters mostly idle at steady speed (Echo from Task 3).
- [ ] **Step 6:** Commit `SunChaser: chase the sun with RC waypoint`.

### Task 5: DESCEND / FLARE / LANDED and parachutes

**Interfaces:**
- Consumes: `_lift`, `_vVert`, `_altSurface`, `_sensors`, `ReleaseAll()`.
- Produces: `void LandTick()` (every run), `bool GroundClose()`.

- [ ] **Step 1:** Enter DESCEND: RC autopilot off, `_pit`/`_rc` `DampenersOverride = true`.
- [ ] **Step 2:** `LandTick`: target vertical speed -`DescentSpeed` (DESCEND) or -`FlareSpeed` (FLARE); override fraction for every `_lift` = clamp(hoverFraction + k × (target - `_vVert`), 0.01, 1), hoverFraction = mass × |g| / Σ lift MaxEffectiveThrust. (0 would mean "no override" in SE, so the floor is 0.01.)
- [ ] **Step 3:** FLARE when `_altSurface` < `FlareAlt` or `GroundClose()` (any `_sensors` `IsActive`). LANDED when any landing gear `IsLocked` or (`_altSurface` < 3 and |velocity| < 0.3): `ReleaseAll()`.
- [ ] **Step 4:** Parachutes: if `_vVert` < -`ChuteSpeed` and `_altSurface` < `ChuteAlt`: `OpenDoor()` on all `_chutes`.
- [ ] **Step 5:** `stop` from any state calls `ReleaseAll()` + alarm off (Review Focus 2).
- [ ] **Step 6:** Build; in game: `land` from ~200 m - steady 5 m/s, 1 m/s from 30 m, gear locks, no override left (thruster terminal shows override 0); `stop` mid-descent hands control back.
- [ ] **Step 7:** Commit `SunChaser: scripted landing and parachutes`.

### Task 6: Alarm - sound and lights

**Interfaces:**
- Consumes: `_lights`, `_sound`, state + warn flag.
- Produces: `void AlarmOn()`, `void AlarmOff()`; saved light state `Dictionary<long, LightState>` (Color, Enabled, BlinkInterval, BlinkLength).

- [ ] **Step 1:** `AlarmOn`: save state once, set color `AlarmColor` (255,90,0), blink 1 s / 50%, enabled; sound: pick an alarm via `GetSounds` substring like BastionCopterHUD, `LoopPeriod` 30, `Play()`.
- [ ] **Step 2:** `AlarmOff`: restore saved state, `Stop()`.
- [ ] **Step 3:** On in DESCEND/FLARE and on warn flag in CHASE; off in OFF/LANDED.
- [ ] **Step 4:** Build; in game: `land` -> lights orange blinking + sound; LANDED -> original colors back.
- [ ] **Step 5:** Commit `SunChaser: alarm lights and sound`.

### Task 7: Screen, README, paste copy

**Files:** Modify `src/SunChaser/Program.cs`; Create `src/SunChaser/README.md`

- [ ] **Step 1:** Text output to every surface of blocks with `[SunChaser]` in the name (`IMyTextSurfaceProvider`, surface 0): state, solar/hover MW, battery % / land threshold, zenith angle, `_vCmd`, altitude, lift vs horizontal MW, tilt from vertical.
- [ ] **Step 2:** README in Polish: ship requirements (panels flat on roof + 4 vertical sides, nothing overhanging; RC; lift + few fwd/back thrusters; optional `[Sun]` lights, sound, sensor down, parachutes), flight procedure (`start` / `stop` / `land`), CONFIG.
- [ ] **Step 3:** `python tools/pbmin.py src/SunChaser/Program.cs` -> under 100 000 chars; build the minified copy as in BastionCopterHUD (wrap back into the class, build) -> 0 errors.
- [ ] **Step 4:** Commit `SunChaser: LCD status, README`.
