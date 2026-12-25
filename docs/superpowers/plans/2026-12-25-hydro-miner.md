# HydroMiner Implementation Plan (etap 1: ekrany, asysta, kopanie)

> **For agentic workers:** wykonanie w tej samej sesji (superpowers:executing-plans), na końcu jedno niezależne review.

**Goal:** skrypt PB dla `HydroMinerS_2`: ikonki na 6 ekranach, asysta, wiercenie szybu z kontrolą masy i H2, opcja wyrzucania kamienia.

**Architecture:** jeden `Program.cs`. Automat stanów `St` steruje dwoma regulatorami: `Fly(Vector3D vDes)` (prędkość przez override wszystkich silników) i `Spin(double yaw)` (pion + obrót przez żyroskopy). Punktem odniesienia jest środek wierteł na osi szybu.

**Tech Stack:** C# 6, .NET 4.7.2, DLL gry (`SEBin`), `tools/pbmin.py`, symulator net472 z RealProxy (scratchpad).

**Spec:** docs/superpowers/specs/2026-12-25-hydro-miner-design.md

## Global Constraints

- C# 6 (`-p:LangVersion=6`), najwyżej 100 000 znaków po pbmin, `static readonly bool` zamiast `const bool`.
- Wiercenie: 0,3 m/s, obrót 0,6 rad/s, najwyżej 0,5 m na radian. Koniec: ciąg/ciężar 1,25, ładownie 95%, rezerwa H2 (x1,3 + 15%, min 25%), 100 m, 3 utknięcia.
- `stop`, błąd i zniknięcie bloku: wiertła wyłączone, override zdjęte, dampenery włączone.
- Nie ruszać plików innych sesji: SunChaser, MoonRover, CLAUDE.md, pbmin.py. Bez commita, dopóki Paweł go nie zleci.

## Review Focus

- Klawisz ruchu w trakcie wiercenia: natychmiastowe oddanie sterów.
- Zniszczone wiertło, żyroskop lub silnik w szybie: bezpieczny koniec, nie wyjątek.
- Przeładowanie świata w trakcie wiercenia: stop, bez override.
- Brak odczytu kamery w dół: zejście od razu z prędkością wiercenia.
- Ruda w konektorze przy wyrzucaniu kamienia: nie może wylecieć.

### Task 1: Projekt i pomiary
**Files:** Create `src/HydroMiner/{Program.cs,HydroMiner.csproj,Properties/AssemblyInfo.cs}`; Modify `src/SpaceEngineersScripts.sln`
**Produces:** `Refresh()`, `Configure()`, `Measure(bool full)`, `CountCargo()`
- [ ] Szkielet, wyszukiwanie bloków, konfiguracja startowa ze specu
- [ ] Build: 0 błędów

### Task 2: Lot i kopanie
**Produces:** `Fly(Vector3D)`, `Spin(double)`, `DigTick()`, `StopReason()`, `ReserveFrac()`, `Halt(string)`
- [ ] Symulacja: fizyka 6DoF, skała, kontenery, H2
- [ ] Testy: koniec na masie, na H2, na głębokości, utknięcie x3, `stop`, klawisz ruchu, utrata bloku, wyjazd +15 m, lądowanie 15 m obok
- [ ] Testy przechodzą

### Task 3: Kamień
**Produces:** `DumpTick()`
- [ ] Testy: domyślnie bez wyrzucania; po `kamien` ubywa tylko kamień, ruda zostaje, powrót na oś i dalsze kopanie
- [ ] Testy przechodzą

### Task 4: Asysta i ekrany
**Produces:** `AssistTick()`, `Hud*()`
- [ ] Test: przechył 20 stopni wraca do pionu po puszczeniu sterów; zrzuty 6 ekranów w każdym stanie obejrzane
- [ ] README, pbmin, build wersji skróconej, review

Etap 2 (rozładunek) dostanie osobny plan po commicie zmian SunChaser.
