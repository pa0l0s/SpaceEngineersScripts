# JumpFighter Implementation Plan

> Executed natively in the session that wrote it (superpowers:executing-plans).

**Goal:** `src/JumpFighter`, the one-PB helper of a piloted jump fighter.

**Architecture:** `src/FiteBriteDrone/Program.cs` without the drone, with the flee, names and drone calls of `src/LargeFighter`. The same eight modules, none of them changed.

**Spec:** `docs/superpowers/specs/2026-12-30-jump-fighter-design.md`

## Global Constraints

- C# 6; at most 100,000 characters after `tools/pbmin.py`; no changes in `src/Modules`, `src/FiteBriteDrone`, `src/LargeFighter`.
- No commit: other sessions have uncommitted work in this tree.

## Review Focus

- The pilot sits down while Move flees: Move off in the next run.
- A small craft on the bottom connector: the engines stay on.
- Too heavy for the ion thrusters: the hydrogen ones help on the way to the port.
- A jump far from the base: the laser is released, and `dok` refuses.
- Defensive block without the properties of this game version: the script goes on and says it.

## Tasks

- [x] 1. Project, blocks, names, settings. Tests: Defensive set to Always / 0 / 2500 at start; names by side; the rear connector chosen.
- [x] 2. States, autopilot, connectors. Tests: `dok` ends in `Docked`; `stop` lets go; refusals; heavy ship uses hydrogen.
- [x] 3. Flee. Tests: 10 s alone, cryo, sensor lost, seated, docked, command.
- [x] 4. Calls, radio, laser, repairs. Tests: channel and data of a call; silence with the laser; release beyond 20 km.
- [x] 5. Gas, power, supplies, screens. Tests: generators, engine levels, stockpile only in port.
- [x] 6. Minify, compiler of the game, README, solution. Review: sent to Codex.
