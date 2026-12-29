# LargeFighter Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** skrypt `src/LargeFighter` dla okrętu `LargeFighterMK1`: poziomowanie w grawitacji, ucieczka pod nieobecność pilota, światła stanu, gaz i zasilanie, samonaprawa, skaner, wezwanie dronów, prośba o naprawę, dwa bloki programowalne z tym samym kodem.

**Architecture:** jeden `partial class Program` w `src/LargeFighter/Program.cs` plus wspólne moduły napraw z `src/Modules`. Pętla `Update10`: rola (główny albo czuwający), raz na sekundę pomiary i wolne zadania, co przebieg lot, kontakty i radio. Stan czytany z bloków, tak by czuwający blok mógł przejąć bez `Storage`.

**Tech Stack:** C# 6, `Sandbox.ModAPI.Ingame`, .NET Framework 4.7.2 (tylko do sprawdzenia kompilacji), `tools/pbmin.py`, kompilator gry przez `memory/tools/pbcheck.cs`.

**Spec:** `docs/superpowers/specs/2026-12-29-large-fighter-design.md`. Wykonawca czyta spec razem z planem: zasady i progi są tam, plan podaje nazwy, kolejność i sprawdzenia.

## Global Constraints

- **Bez skanowania nowych bloków:** Bloki są poznawane tylko przy starcie (pierwsze uruchomienie po Recompile) i po komendzie `odswiez`. Skrypt nie skanuje okresowo siatki w poszukiwaniu nowych bloków i nie przebudowuje list w locie; po zmianie bloków Paweł sam robi Recompile (decyzja Pawła z 2026-12-29). Utracone bloki odsiewa tani test `Ok(b)` przy użyciu, bez skanowania. `Refresh()` zostaje jako metoda (wołają ją moduły naprawy), ale nic nie woła jej z zegara. Gdzie zadanie niżej mówi o okresowym `Refresh` albo o reakcji na nowy blok, obowiązuje ta reguła.

- Kompilator gry: C# 6. Bez separatorów cyfr, krotek języka, `is X x`, funkcji lokalnych, literału `default`, `throw` jako wyrażenia, `new()`.
- Limit 100 000 znaków po minifikacji. Po każdym zadaniu zapisz liczbę znaków `Program.min.cs`; powyżej 90 000 zatrzymaj się i zgłoś.
- Przełączniki w `CONFIG` to `static readonly bool`, nie `const bool`. Każda stała ma jednostkę i powód w komentarzu.
- Pola skryptu `_camelCase` (pbmin je skraca), stałe `PascalCase`, komentarze po angielsku, teksty dla gracza po polsku bez znaków diakrytycznych.
- Żadnych wartości gry na stałe: ciąg z `MaxEffectiveThrust`, masa z `CalculateShipMass().PhysicalMass`, pojemności z `Capacity`, `MaxVolume`, `MaxStoredPower`, zasięgi z bloków.
- Blok z `Ignore` w nazwie jest pomijany. Własne bloki: `IsSameConstructAs(Me)`. Właściwość bloku zapisuj tylko, gdy się zmienia.
- Moduły wymagają nazw gospodarza: `_time` (sekundy), `_tmp`, `_pit`, `_cons`, `Refresh()`. Nie definiuj `IgnoreTag`, `Locked`, `Ours`, `HelpRange`: ma je `ServiceGuest.cs`. Do zadania 12 skrypt ma własne `IgnoreTag`, `Locked` i `Ours` o tej samej treści; zadanie 12 je usuwa.
- Osie statku bierz z kokpitu (`_pit.WorldMatrix`), nie z siatki: przód kokpitu to oś `Down` siatki.
- `Main` to cienki `try/catch`: po błędzie `FreeGyros()` i `throw;`.
- Nie commituj bez polecenia Pawła. W repo są niezatwierdzone zmiany innych sesji (`src/WelderDrone`, `src/StartShipBase`, `tools/bpmap.py`, `CLAUDE.md`, `.sln`): nie cofaj ich i nie dodawaj do swojego commita plików, których to zadanie nie dotyczy.
- Po każdym zadaniu, które zmieniło pliki, review przez Codexa według `~/.claude/CLAUDE.md`.

## Sprawdzenie (to samo po każdym zadaniu, niżej jako "SPRAWDŹ")

```
cd src/LargeFighter && dotnet build LargeFighter.csproj -v minimal -nologo -p:LangVersion=6
python tools/pbmin.py src/LargeFighter/Program.cs --no-clip
```

1. Build: `Liczba błędów: 0`, bez nowych ostrzeżeń `CS` (4 ostrzeżenia `MSB3270` są nieszkodliwe).
2. pbmin: wypisuje liczbę znaków poniżej 100 000 i zapisuje `src/LargeFighter/Program.min.cs`.
3. Build wersji zminifikowanej: skopiuj projekt do folderu roboczego, podmień kod między znacznikami na treść `Program.min.cs`, zbuduj tą samą komendą. `Liczba błędów: 0`.
4. Kompilator gry: `pbcheck.exe src/LargeFighter/Program.min.cs` wypisuje `OK`. Budowa `pbcheck.exe` (raz): `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -platform:x64 -out:<folder roboczy>\pbcheck.exe <memory>\tools\pbcheck.cs`, obok plik `pbcheck.exe.config` skopiowany z `SpaceEngineers.exe.config` gry.

5. Testy: `dotnet test tests/LargeFighterSim/sim.csproj` zgłasza 0 nieudanych.

## Testy automatyczne (decyzje Pawła z 2026-12-29: "rób testy automatyczne", potem "unit testy")

Projekt testów to xUnit uruchamiany przez `dotnet test`. Dwa rodzaje testów:
- **testy jednostkowe czystej logiki:** każde obliczenie skryptu (limit kąta, droga hamowania, rzut skanera, nazwy bloków, normalizacja komendy) jest metodą `static` w `Program` z prostymi argumentami i ma testy bez świata. Dostęp do prywatnych metod daje plik `Access.cs` w projekcie testów: własny `partial class Program` z publicznymi przelotkami; gra tego pliku nie widzi;
- **testy scenariuszowe:** prawdziwy `Program` na atrapach bloków, opis niżej.

Symulator po zadaniu 1 ma `World` i `Ship` jako instancje (`var w = new World(); var ship = new Ship(w);`), nie klasy statyczne; opis poniżej czytaj z tą poprawką, a dokładne sygnatury są w `.superpowers/sdd/2026-12-29-large-fighter/task-1-report.md` (sekcja API) i w samych plikach `tests/LargeFighterSim`.

Jeden `[Fact]` na nazwę testu z listy zadania (nazwa metody w ASCII, polska nazwa w `DisplayName`). Zamiast `Ok(name, cond)` i linii `BLEDOW` asercje xUnit i podsumowanie `dotnet test`. Testy nie dzielą stanu statycznego.

W zadaniach 4, 8 i 9 testy z wzorem w nazwie (droga hamowania, `_tiltMax`, rzut i skala skanera) oraz w zadaniu 3 testy nazw są jednostkowe: wołają metodę `static` wprost. Reszta jest scenariuszowa.

Symulator w repo, `tests/LargeFighterSim/`: prawdziwy `Program.cs` (pełny, nie zminifikowany) uruchamiany na atrapach bloków. Wzór techniki: `memory/tools/startship-sim/sim/Sim.cs` (klasa `P`, podpięcie `Me`, `GridTerminalSystem`, `Runtime`, `Echo`, `Storage`), ale pisany czytelnie, bez generatora.

- `sim.csproj`: exe net472 x64, referencje do `Bin64` gry jak w `memory/tools/startship-sim/sim/sim.csproj`, kompiluje `Mock.cs`, `World.cs`, `Ship.cs`, `Tests*.cs`, `$(Src)` (domyślnie `../../src/LargeFighter/Program.cs`) i moduły, gdy skrypt ich używa.
- `Mock.cs`: `class P : RealProxy` z `Dictionary<string, object> V` (właściwości), `Dictionary<string, Func<object[], object>> F` (metody i gettery liczone), `object O` (przezroczysty obiekt), `int Writes` (liczba zapisów właściwości) i `List<string> Log` (nazwy zapisanych właściwości).
- `World.cs`: `static class World` z: `P Add<T>(string name, params object[] kv)`; `ScriptingClass.Program Boot(P pb, string storage = "")`; `void Tick(string arg = "")` (1/6 s, woła `Main` każdego uruchomionego bloku programowalnego, potem krok fizyki); `void Sec(double s)`; `string Echo(P pb)`; `T Fld<T>(object prog, string field)`; `void Set(object prog, string field, object v)`; szyna IGC między blokami programowalnymi (kanały rozgłoszeniowe i unicast, doręczenie w następnym kroku, lista `Sent` z kanałem i treścią); fizyka: `MatrixD W`, `Vector3D Pos, Vel, Grav, Omega`, masa, ciąg z `ThrustOverridePercentage` i tłumików pominięty, obrót z Override żyroskopów.
- `Ship.cs`: `static class Ship { public static void Build(); }` stawia atrapy bloków `LargeFighterMK1_7` z orientacjami z blueprintu (kokpit: przód = `Down` siatki, góra = `Backward`): 2 kokpity, kriokomora, Remote Control, 2 bloki programowalne, 2 żyroskopy, 79 silników z ciągiem z definicji, zbiorniki, 6 generatorów, 7 baterii, 2 reaktory, silnik wodorowy, 18 wieżyczek, 13 kamer, czujnik, bloki Move i Defensive, 15 świateł, 7 drzwi, 4 spawarki, 2 wabiki, projektor, 2 anteny, beacon, konektor, 2 podwozia, przezroczysty LCD, kontenery. Pola publiczne do tych, których testy dotykają (`Ship.Pit`, `Ship.Cryo`, `Ship.Sensor`, `Ship.Move`, `Ship.Def`, `Ship.Gyros`, ...).
- `Tests*.cs`: `static void Ok(string name, bool cond)` wypisuje `OK   name` albo `BLAD name`; każdy test zaczyna od `World.Reset(); Ship.Build();`. `Main` uruchamia wszystkie, wypisuje `BLEDOW: n` i zwraca `n`.
- `run.sh [ścieżka do Program.cs]`: build i uruchomienie; wypisuje tylko linie `BLAD`, błędy kompilacji i `BLEDOW`.

Kolejność w każdym zadaniu (TDD): najpierw testy z listy "Testy" zadania, uruchom i zobacz `BLAD` (albo błąd kompilacji z powodu brakującego pola), potem kod, potem `BLEDOW: 0`. Testy czytają prywatne pola przez `Fld`, więc nazwy pól z bloków "Interfaces" są wiążące. Zachowanie, którego symulator nie odda (prawdziwe bloki AI, zasięg spawarek, wygląd ekranu), sprawdza Paweł w grze według listy w `README.md`.

## Review Focus

Każdy punkt ma test w zadaniu, które jest właścicielem kodu: 1 w `t1 wyjatek w Run` i `t8`, 2 w `t2`, 3 w `t1 pusta siatka` i testach "brak ..." kolejnych zadań, 4 w `t8 ciag w gore 0`, 5 w `t3 antena ze znacznikiem` i `t3 anteny ... wylaczone`.


1. **Błąd w trakcie Override:** wyjątek w dowolnym miejscu nie może zostawić żyroskopów w Override (zadanie 1: `try/catch` w `Main`; zadanie 8: `FreeGyros`).
2. **Oba bloki uznają się za główne** (znak życia nie dochodzi): dwa skrypty walczą o żyroskopy i światła. Zadanie 2 musi mieć zamiennik z licznikiem w `CustomData` pod przełącznikiem `BeatByData`.
3. **Brak kokpitu, czujnika, projektora, LCD albo bloku AI:** każda funkcja ma działać bez bloku, którego potrzebuje inna. Zadanie 1: `Refresh` z pustymi listami; każde zadanie sprawdza `Count == 0` i `null`.
4. **Ciąg w górę równy zero albo mniejszy od ciężaru** (silniki wyłączone, brak wodoru): `acos` z argumentem powyżej 1 daje `NaN`. Zadanie 8 ogranicza argument i ustawia limit 0.
5. **Blueprint wklejony z cudzym stanem:** antena z zapisanym "poprzednim zasięgiem" w `CustomData`, blok Move zostawiony włączony, spawarki włączone. Zadanie 3 (`Setup`) sprowadza wszystko do stanu wyjściowego przy starcie.

---

## Etap 1: szkielet

### Task 1: Projekt i pętla

**Files:**
- Create: `src/LargeFighter/Program.cs`, `src/LargeFighter/LargeFighter.csproj`, `src/LargeFighter/Properties/AssemblyInfo.cs`, `src/LargeFighter/README.md`
- Modify: `src/SpaceEngineersScripts.sln`, `tools/pbmin.py` (flaga `--no-clip`)

**Interfaces (Produces):**
- pola: `double _time`; `long _run`; `IMyShipController _pit` (kokpit albo Remote Control na siatce `Me`, nigdy `IMyCryoChamber`, pierwszeństwo ma `IsMainCockpit`); `List<IMyTerminalBlock> _tmp` (wszystkie bloki konstrukcji); `List<IMyShipConnector> _cons`;
- listy typowane wypełniane w `Refresh()`: `_gyros`, `_thr` (`IMyThrust`), `_tanks` (`IMyGasTank`), `_gens` (`IMyGasGenerator`), `_bats`, `_reacts`, `_engs` (silniki wodorowe: `IMyPowerProducer` o `BlockDefinition.TypeIdString` kończącym się na `HydrogenEngine`), `_turrets` (`IMyLargeTurretBase`), `_cams`, `_sens`, `_seats` (`IMyShipController` bez kriokomór), `_cryos`, `_moves` (`IMyFlightMovementBlock`), `_defs` (`IMyDefensiveCombatBlock`), `_lights` (`IMyLightingBlock`), `_doors` (`IMyDoor`), `_welders`, `_projs`, `_ants`, `_beacons`, `_gears` (`IMyLandingGear`), `_inv` (bloki z ekwipunkiem);
- `void Refresh()`; `bool Ok(IMyTerminalBlock b)` (istnieje, działa, nasz, bez `Ignore`); `void FreeGyros()`; `void Run(string arg)`; `void Command(string arg)` (małe litery, bez polskich znaków, nieznana komenda trafia do `_msg`); w tym zadaniu zna tylko `odswiez`, kolejne zadania dopisują swoje komendy; `string _msg`; `StringBuilder _sb`;
- `bool sec` w `Run`: prawda raz na sekundę (`_run % 6 == 0`).

**Testy** (ten task tworzy też symulator; pliki: `tests/LargeFighterSim/sim.csproj`, `Mock.cs`, `World.cs`, `Ship.cs`, `Tests1.cs`, `run.sh`):
- `t1 pusta siatka: Main nie rzuca, Echo ma "ms"` (sam blok programowalny);
- `t1 pelny statek: listy` (`_cams` 13, `_turrets` 18, `_thr` 79, `_seats` 3, `_cryos` 1, `_doors` 7, `_lights` 15, `_welders` 4, `_gyros` 2);
- `t1 _pit to kokpit, nie kriokomora ani blok z Ignore`;
- `t1 blok z Ignore: Ok() == false`;
- `t1 nieznana komenda trafia do _msg`;
- `t1 wyjatek w Run: Main rzuca dalej, GyroOverride == false na obu zyroskopach` (atrapa z getterem, który rzuca);
- `t1 Refresh co 15 s znajduje nowy blok`.

- [ ] **Step 1:** skopiuj `src/EmptyTemplate` do `src/LargeFighter`, nowy `ProjectGuid`, `RootNamespace` i `AssemblyName` = `LargeFighter`, wpis w `.sln` (para `Project`/`EndProject` i 4 linie konfiguracji), jak w `CLAUDE.md` "Adding a new script". Referencje przez `SEBin` skopiuj z `src/AssaultDrone/AssaultDrone.csproj` (linie 16-21 i `HintPath`).
- [ ] **Step 2:** `tools/pbmin.py`: argument `--no-clip` pomija `clip`; reszta bez zmian.
- [ ] **Step 3:** `Program.cs`: nagłówek, `CONFIG` (`RefreshSec = 15`), `Program()` (`Refresh`, `Update10`), `Main` (`try { Run(argument); } catch { FreeGyros(); throw; }`), `Run` (czas, `sec`, `Refresh` co `RefreshSec`, `Command`, `Echo` z `LastRunTimeMs` i `CurrentInstructionCount`).
- [ ] **Step 4:** `README.md` po polsku: co to jest, jak wkleić (pbmin, schowek, oba bloki programowalne), sekcja "Do sprawdzenia w grze" (pusta lista, uzupełniana w kolejnych zadaniach).
- [ ] **Step 5:** SPRAWDŹ.

### Task 2: Dwa bloki programowalne

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `_time`, `_tmp`, `FreeGyros()`, `Command`.
- Produces: `bool _main`; `void RoleTick()` wołane na początku `Run`; gdy `!_main`, `Run` kończy po `RoleTick` i ekranie "CZUWA"; `void Takeover()` (wołane raz przy zmianie na głównego: `FreeGyros`, `Refresh`, `Setup` z zadania 3, gdy już istnieje).
- `CONFIG`: `TakeOver = 5` (s), `static readonly bool BeatByData = false`.

Zasady:
- Rywal to inny `IMyProgrammableBlock` konstrukcji, który działa (`IsWorking`) i nie ma `Ignore`. Główny = niższy `EntityId` wśród działających, o ile daje znak życia.
- Znak życia: `IGC.SendBroadcastMessage("LF.hb." + Me.CubeGrid.EntityId, Me.EntityId, TransmissionDistance.CurrentConstruct)` raz na sekundę; słuchacz przez `RegisterBroadcastListener`.
- Blok o wyższym identyfikatorze zostaje głównym, gdy przez `TakeOver` nie słyszał znaku życia od bloku o niższym. Wraca do czuwania po pierwszym usłyszanym znaku.
- Po Recompile blok o wyższym identyfikatorze czeka `TakeOver` sekund, zanim cokolwiek zrobi.
- `BeatByData = true`: zamiast IGC główny co sekundę zapisuje licznik w pierwszej linii swojego `CustomData`, a czuwający go czyta.
- Komenda podana czuwającemu: `SendBroadcastMessage("LF.cmd." + grid, arg, CurrentConstruct)`; główny wykonuje ją przez `Command`.

**Testy** (`Tests2.cs`, dwa uruchomione bloki programowalne):
- `t2 nizszy EntityId jest glowny, wyzszy czuwa`;
- `t2 czuwajacy nie zapisuje zadnej wlasciwosci bloku` (`Writes` wszystkich atrap bez zmian przez 30 s, poza własnym ekranem);
- `t2 glowny zatrzymany: drugi przejmuje miedzy 5 a 7 s`;
- `t2 po przejeciu GyroOverride == false`;
- `t2 glowny wraca: drugi czuwa po 2 s`;
- `t2 glowny wylaczony (IsWorking false): przejecie bez czekania na znak zycia dluzej niz 5 s`;
- `t2 komenda podana czuwajacemu wykonuje glowny`;
- `t2 po Boot blok o wyzszym id nic nie robi przez 5 s`;
- `t2 znak zycia: kanal "LF.hb." + id siatki, raz na sekunde`.

- [ ] **Step 1:** `RoleTick`, `Takeover`, ekran czuwającego ("CZUWA", wiek znaku życia).
- [ ] **Step 2:** README: jak wkleić do obu, co pokazuje czuwający; do sprawdzenia w grze: "wyłącz główny blok: drugi przejmuje po 5 s", "włącz z powrotem: wraca do czuwania", "obie anteny wyłączone: nadal działa".
- [ ] **Step 3:** SPRAWDŹ.

### Task 3: Nazwy i ustawienia bloków

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: listy z `Refresh`, `_pit`.
- Produces: `void Setup()` wołane w konstruktorze bloku głównego, w `Takeover` i gdy `Refresh` znajdzie blok bez przedrostka; `string Side(IMyCubeBlock b)` zwraca `Front`, `Back`, `Up`, `Down`, `Left`, `Right` dla kierunku `Forward` bloku względem `_pit`; `string Short(string name)` (wielkie litery i cyfry).
- `CONFIG`: `NameBlocks`, `NamePrefix = ""`, `SetAntennas`, `SetTurrets`, `SetSensor`, `QuietRange = 1000` (m), `BeaconRange = 0` (m, 0 = wyłączony).

Zasady: spec, sekcja 11. Doprecyzowanie:
- Kierunek silnika to kierunek, w który pcha statek (przeciwny do `Forward` bloku). Kierunek wieżyczki to `Up` bloku: `Top`, `Bottom`, `Left`, `Right`, `Front`, `Back`. Rodzaj silnika: `H2` albo `Ion` z `BlockDefinition.SubtypeId` (zawiera `Hydrogen`).
- Rodzaj wieżyczki z `BlockDefinition`: `LargeCalibreTurret` = `Artillery`, `LargeBlockMediumCalibreTurret` = `Assault`, typ `LargeGatlingTurret` = `Gatling`, typ `InteriorTurret` = `Interior`.
- Numer w grupie o tej samej nazwie: sortowanie po `Position` (X, potem Y, potem Z); grupa jednoelementowa bez numeru.
- Spawarki i wabiki: `Wing Left` / `Wing Right`, gdy blok leży dalej niż 3 komórki w bok od `_pit`, inaczej `Tank` z numerem.
- Zasięg i cele wieżyczek jak `Setup` w `src/HydroSpaceMiner/Program.cs:472`; cele według tabeli w specu (wewnętrzna także małe statki). Błąd właściwości terminala nie może zatrzymać skryptu: `try/catch` z komunikatem w `_msg`.
- Antena z zapisanym w `CustomData` znacznikiem `SWFNet zasieg ` albo `LF zasieg ` z poprzedniej pracy: usuń znacznik i ustaw `QuietRange`.
- Stan wyjściowy: spawarki, projektory i bloki Move wyłączone, drzwi zamknięte, Override żyroskopów wyłączony, `EnableRaycast = true` na kamerach.

**Testy** (`Tests3.cs`):
- `t3 kamery: Front 1..7, Back 1, Back 2, Up, Down, Left, Right` (dokładne nazwy z przedrostkiem `LFMK1.`);
- `t3 wiezyczki: Artillery Top 1, Artillery Top 2, Artillery Bottom; Gatling Left 1, Left 2`;
- `t3 silnik: kierunek pchania, nie plomienia` (silnik z `Forward` = tył kokpitu nazywa się `... Front n`);
- `t3 nazwa zaczynajaca sie od LFMK1. zostaje`;
- `t3 blok z Ignore: nazwa i ustawienia bez zmian`;
- `t3 numeracja ta sama po odwroceniu kolejnosci blokow w GridTerminalSystem`;
- `t3 drugi Setup nic nie zapisuje` (`Writes` bez zmian);
- `t3 anteny 1000 m i nadawanie; beacon wylaczony; spawarki, projektor, Move wylaczone; kamery EnableRaycast`;
- `t3 antena ze znacznikiem "SWFNet zasieg 5000": znacznik usuniety, zasieg 1000`;
- `t3 blad wlasciwosci terminala wiezyczki: skrypt dziala, komunikat w _msg`.

- [ ] **Step 1:** `Setup`, `Side`, `Short`.
- [ ] **Step 2:** README: schemat nazw, jak zachować własną nazwę, przełączniki. Do sprawdzenia w grze: "kamery Front/Back/Up/Down/Left/Right zgadzają się z widokiem z kokpitu", "po ręcznej zmianie nazwy i Recompile nazwa zostaje".
- [ ] **Step 3:** SPRAWDŹ.

### Task 4: Pomiary, ekran stanu, drzwi

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Produces (odświeżane w `void Measure()` raz na sekundę, ruch co przebieg):
  - `Vector3D _pos, _vel, _grav`; `double _speed, _g` (m/s²), `_mass` (kg, `PhysicalMass`);
  - `double[] _push = new double[6]` ciąg w N według `Base6Directions.Direction` w osiach kokpitu (0 `Forward` ... 5 `Down`), odświeżany co 0,5 s;
  - `double _h2, _o2` (0..1, -1 = brak zbiorników), `_batPct` (0..1, -1 = brak), `_ice` (kg), `_uran` (kg w reaktorach i ładowni);
  - `bool _docked` (któryś konektor `Connected`), `_geared` (podwozie `IsLocked`), `string Held()` ("" = wolny, inaczej powód po polsku);
  - `double _foeT` (kiedy ostatnio był wróg), `_hitT` (kiedy ostatnio obrażenia), `bool Fight { get; }` = `_time - Math.Max(_foeT, _hitT) < FightKeep`;
  - `List<string> _alarms`; `void Alarm(string text)`;
  - `void Panel()` pisze tekst na ekran bloku programowalnego i pierwszy ekran kokpitu, w którym ktoś siedzi; tylko gdy tekst się zmienił;
  - `void DoorTick()`.
- `CONFIG`: `FightKeep = 60` (s), `ScanPerRun = 20`, `DoorSec = 30`, `LowH2 = 0.25`, `LowAmmoMin = 5` (minut ognia; decyzja wykonawcy: licz ze sztuk i pojemności magazynków, jeśli to za długie, zostaw sztuki i próg w sztukach).

Zasady:
- Obrażenia: suma `MaxIntegrity - BuildIntegrity + CurrentDamage` po blokach terminalowych, liczona po `ScanPerRun` bloków na przebieg; wzrost sumy albo spadek liczby bloków ustawia `_hitT`. Wzór: `Hp` w `src/AssaultDrone/Program.cs:504`.
- Wróg (`_foeT`): blok Defensive ma `SearchEnemyComponent.FoundEnemyId`, albo wieżyczka ma cel o relacji `Enemies`. Kontakty skanera dojdą w zadaniu 9.
- Droga hamowania: `_speed² / (2a)`, gdzie `a` = ciąg przeciwny do prędkości podzielony przez masę, w grawitacji pomniejszony o jej składową. Wzór: `StopTick` w `src/StartShip/Program.cs:1061`.
- Amunicja: sztuki każdego typu z ekwipunków, jak `Slow` w `src/AssaultDrone/Program.cs:754`.
- Ekran: alarmy, prędkość i droga hamowania, wodór, tlen, baterie, lód, amunicja, uszkodzone bloki. Kolejne zadania dopisują swoje linie.
- `DoorTick`: co `DoorSec` zamyka wszystkie otwarte drzwi (`OpenRatio > 0`); `DoorSec = 0` wyłącza.

**Testy** (`Tests4.cs`):
- `t4 droga hamowania przy 100 m/s w prozni = v*v/(2*ciag_hamujacy/masa)` z dokładnością 5%;
- `t4 w grawitacji 1 g lot w dol: droga dluzsza niz w prozni`;
- `t4 _push[Up] = suma MaxEffectiveThrust silnikow pchajacych w gore kokpitu`;
- `t4 _h2, _o2, _batPct z atrap; brak zbiornikow: -1`;
- `t4 uszkodzony blok ustawia _hitT; Fight przez 60 s, potem nie`;
- `t4 zniknal blok: _hitT`;
- `t4 wiezyczka z celem Enemies ustawia _foeT; z celem Neutral nie`;
- `t4 Held(): "" w locie, powod przy konektorze Connected i przy podwoziu IsLocked`;
- `t4 drzwi otwarte: zamkniete najpozniej po 30 s; drzwi z Ignore zostaja otwarte`;
- `t4 ekran: WriteText tylko gdy tekst sie zmienil`;
- `t4 malo wodoru (20%): alarm; 50%: brak`.

- [ ] **Step 1:** `Measure`, `Held`, obrażenia w kawałkach.
- [ ] **Step 2:** `Panel`, `Alarm`, `DoorTick`.
- [ ] **Step 3:** README: co pokazuje ekran. Do sprawdzenia w grze: "droga hamowania zgadza się z prawdziwą przy 50 i 100 m/s", "drzwi zamykają się co 30 s".
- [ ] **Step 4:** SPRAWDŹ. Koniec etapu 1: wersja do wklejenia.

## Etap 2: nieobecność, światła, gaz

### Task 5: Obecność i ucieczka

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `_seats`, `_cryos`, `_sens`, `_moves`, `_defs`, `Held()`, `_g`.
- Produces: `bool _away`; `void AwayTick()`; `void FleeTick()`; `bool Fleeing()`; `string FleeState()`; `bool _fleeOn` (komenda `ucieczka`).
- `CONFIG`: `AwayDelay = 10` (s), `static readonly bool AwayFlee = true`.

Zasady: spec, sekcja 2. Przenieś `AwayTick`, `FleeTick`, `Fleeing`, `FleeState` z `src/StartShip/Program.cs` (linie 1257, 1331, 1717, 1731) bez `Sleep`, `Wake`, `EcoTick` i gości. Różnice:
- kriokomora nie jest w `_seats`; postać wykryta przez czujnik w obrębie `WorldAABB` kriokomory nie liczy się;
- lista bloków Move włączonych przez skrypt nie jest zapisywana: po `Takeover` działający blok Move uznaj za włączony przez skrypt, gdy `_away`;
- przed włączeniem bloku Move ustaw `AlignToPGravity = _g > 0.5`;
- linia `Ucieczka: ...` na ekranie.

**Testy** (`Tests5.cs`):
- `t5 pilot w kokpicie: Move wylaczony po 60 s`;
- `t5 nikt: Move wlaczony miedzy 10 a 12 s`;
- `t5 gracz tylko w kriokomorze: jak nikt`;
- `t5 czujnik widzi postac w obrebie kriokomory: jak nikt`;
- `t5 czujnik widzi postac na pokladzie: obecny, Move wylaczony`;
- `t5 czujnik widzi wroga-postac: nie liczy sie jako obecny`;
- `t5 zadokowany albo podwozie: Move wylaczony, FleeState zaczyna sie od "nie"`;
- `t5 brak dzialajacego czujnika: Move wylaczony, FleeState "nie, brak dzialajacego sensora"`;
- `t5 pilot siada w trakcie: Move wylaczony w 2 s`;
- `t5 czujnik zniszczony, gdy IsFleeing: Move zostaje`;
- `t5 grawitacja 1 g: AlignToPGravity == true przed wlaczeniem`;
- `t5 Move z Ignore: nietkniety`;
- `t5 komenda ucieczka wylacza i wlacza`;
- `t5 drugi blok przejmuje w trakcie nieobecnosci: Move zostaje wlaczony; z pilotem: wylaczony`.

- [ ] **Step 1:** kod. **Step 2:** README: jak ustawić blok Defensive (Flee trigger), stany; do sprawdzenia w grze: "wyjście ze statku: po 10 s blok Move włączony", "kriokomora: jak wyżej", "powrót do kokpitu w trakcie ucieczki: blok Move wyłączony", "zadokowany: nie rusza". **Step 3:** SPRAWDŹ.

### Task 6: Światła

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `Fleeing()`, `_hitT`, `_foeT`, `_alarms`, `_docked`, `_time`; z zadania 12 `_fxWho` (do tego czasu stan "naprawa" jest nieosiągalny i pod przełącznikiem `false`).
- Produces: `void LightTick()` raz na sekundę; `int _lightWas`.
- `CONFIG`: kolory i miganie jak w tabeli specu (sekcja 3), `static readonly bool LightControl = true`.

Zapis `Color`, `BlinkIntervalSeconds`, `BlinkLength` tylko przy zmianie stanu albo po `Refresh` z nowym światłem. Wzór: `Lights` w `src/AssaultDrone/Program.cs:717`.

**Testy** (`Tests6.cs`): po jednym na stan z tabeli specu, w kolejności pierwszeństwa (`t6 ucieczka: czerwone szybkie`, `t6 obrazenia: czerwone wolne`, `t6 wrog: pomaranczowe`, `t6 malo wodoru: zolte`, `t6 zadokowany: zielone`, `t6 spokoj: biale`), oraz `t6 ucieczka wygrywa z zadokowaniem`, `t6 bez zmiany stanu zero zapisow`, `t6 swiatlo z Ignore nietkniete`, `t6 nowe swiatlo po Refresh dostaje biezacy stan`.

- [ ] **Step 1:** kod. **Step 2:** README: tabela świateł. **Step 3:** SPRAWDŹ.

### Task 7: Gaz i zasilanie

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `_h2`, `_o2`, `_batPct`, `_ice`, `_uran`, `_docked`, `_gens`, `_engs`, `_reacts`, `_inv`.
- Produces: `void GenTick()`, `void IceFeed()`, `void EngineTick()`, wszystkie raz na sekundę; `bool _genOn, _engOn`.
- `CONFIG`: `GenOnPct = 0.90`, `GenOffPct = 0.99`, `OxyOnPct = 0.50`, `OxyOffPct = 0.90`, `EngOnPct = 0.20`, `EngOffPct = 0.50`, `FlightH2Pct = 0.30`, `CriticalPct = 0.05`, przełączniki `GenControl`, `EngineControl`.

Zasady: spec, sekcja 8. Wzór: `src/HydroSpaceMiner/Program.cs:705-750`. "Reaktor pracuje" = `IsWorking` i `CurrentOutput > 0` albo ma uran w ekwipunku. Alarmy: `MALO TLENU, BRAK LODU`, `SILNIK H2 PRACUJE`, `BRAK URANU`.

**Testy** (`Tests7.cs`):
- `t7 wodor 100%, tlen 100%: generatory wylaczone`;
- `t7 wodor 89%: wlaczone; rosnie do 95%: nadal wlaczone; 99%: wylaczone`;
- `t7 wodor 100%, tlen 49%: wlaczone do tlenu 90%`;
- `t7 brak lodu: wylaczone, alarm MALO TLENU przy tlenie 40%`;
- `t7 zadokowany i wodor rosnie: generatory wylaczone`;
- `t7 reaktor pracuje, baterie 10%: silnik wodorowy wylaczony`;
- `t7 reaktory bez uranu, baterie 19%: wlaczony; baterie 50%: wylaczony`;
- `t7 reaktory bez uranu, wodor 25%, baterie 10%: wylaczony; baterie 4%: wlaczony`;
- `t7 w porcie: silnik wylaczony`;
- `t7 generator i silnik z Ignore: nietkniete`.

- [ ] **Step 1:** kod. **Step 2:** README; do sprawdzenia w grze: "pełne zbiorniki: generatory wyłączone", "reaktory wyłączone ręcznie i baterie poniżej 20%: silnik wodorowy rusza". **Step 3:** SPRAWDŹ. Koniec etapu 2.

## Etap 3: poziomowanie

### Task 8: Poziomowanie

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `_pit`, `_seats`, `_gyros`, `_grav`, `_g`, `_mass`, `_push`, `_speed`, `Held()`, `Fleeing()`, `FreeGyros()`.
- Produces: `void LevelTick()` co przebieg; `double _tiltMax` (rad), `_tilt` (rad); `bool OnGround()`; `bool _levelOn` (komenda `poziom`); `void Turn(Vector3D rateShip)` ustawia Override wszystkich żyroskopów z prędkości kątowej w osiach statku.
- `CONFIG`: `LevelMinG = 0.05` (g), `LevelDelay = 0.3` (s), `LevelBack = 2` (stopnie), `LevelSafety = 0.8`, `LevelMargin = 0.02`, `LevelRate = 1` (rad/s), `LevelGain = 2` (1/s), `GroundSpeed = 0.5` (m/s), `GroundAlt = 25` (m), `const double AttitudeSign = -1`.

Zasady: spec, sekcja 1. Doprecyzowanie:
- `x = (_mass * _g) / _push[Up]`; gdy `_push[Up] <= 0` albo `x >= 1 - LevelMargin`: `_tiltMax = 0` i alarm `ZA CIEZKI`; inaczej `_tiltMax = Math.Acos(x) * LevelSafety`.
- `_tilt` = kąt między górą kokpitu a `-_grav`.
- Wejście pilota: `RotationIndicator` i `RollIndicator` z tego z `_seats`, w którym ktoś siedzi; brak wejścia przez `LevelDelay` = mysz puszczona.
- Korekta: oś obrotu = `Vector3D.Cross(up, -gravNorm)`, prędkość = `LevelGain * kąt`, ograniczona do `LevelRate`, bez składowej wokół pionu. Przy przekroczonym limicie dodaj obrót wokół pionu z `RotationIndicator.Y` pilota.
- Zamiana prędkości w osiach statku na `Pitch`/`Yaw`/`Roll` każdego żyroskopu według jego orientacji, ze znakiem `AttitudeSign`: wzór `Aim` w `src/WelderDrone/Program.cs:926`.
- `OnGround`: `_speed < GroundSpeed` i `TryGetPlanetElevation(MyPlanetElevation.Surface, out alt)` z `alt < GroundAlt`.
- Gdy asysta nie działa (próżnia, port, ziemia, ucieczka, wyłączona, pilot steruje w limicie): `FreeGyros()` raz, przy przejściu.
- Linia na ekranie: `Poziom: 12 / 25 st.` albo powód wyłączenia.

**Testy** (`Tests8.cs`, fizyka symulatora):
- `t8 proznia: GyroOverride false przez 30 s`;
- `t8 1 g, przechyl 20 st., mysz puszczona: kat < 2 st. w 30 s i bez obrotu wokol pionu`;
- `t8 pilot rusza mysza, kat 10 st. przy limicie 25: Override false`;
- `t8 pilot pcha ponad limit: kat nie przekracza limitu o wiecej niz 3 st.`;
- `t8 _tiltMax == acos(masa*g/ciag)*0.8` z dokładnością 0,5 st.;
- `t8 ciag w gore 0 albo mniejszy od ciezaru: _tiltMax == 0, alarm ZA CIEZKI, zadna predkosc zyroskopu nie jest NaN`;
- `t8 predkosc 0,2 m/s i wysokosc 10 m: Override false`;
- `t8 zadokowany, podwozie, Fleeing: Override false`;
- `t8 komenda poziom wylacza: Override false`;
- `t8 nikt w kokpicie, wisi w 1 g: trzyma poziom`;
- `t8 przejscie z dzialania do bezczynnosci zwalnia zyroskop raz` (`Writes`);
- `t8 zyroskop obrocony inaczej niz kokpit: statek nadal sie prostuje`.

- [ ] **Step 1:** `_tiltMax`, `_tilt`, `OnGround`. **Step 2:** `Turn`, `LevelTick`. **Step 3:** README; do sprawdzenia w grze: "w próżni mysz działa jak zwykle", "nad planetą po puszczeniu myszy statek wraca do poziomu", "nie da się przechylić ponad limit", "na ziemi z odpiętym podwoziem żyroskop wolny", "Recompile w trakcie prostowania: żyroskop wolny". **Step 4:** SPRAWDŹ. Koniec etapu 3.

## Etap 4: skaner i drony

### Task 9: Kontakty i skaner

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `_turrets`, `_cams`, `_sens`, `_pit`, `_pos`, `_time`.
- Produces: `class Contact { public long Id; public Vector3D Pos, Vel; public double SeenT; public MyRelationsBetweenPlayerAndBlock Rel; public MyDetectedEntityType Type; }`; `List<Contact> _contacts`; `void ContactTick()` (wieżyczki i czujnik, raz na sekundę; ustawia `_foeT` dla wrogów); `void RayTick()` (jedna kamera na przebieg); `Contact Nearest()` (najbliższy wróg albo `null`); `void ScanDraw()` co 0,5 s; `IMyTextSurface _scan`; `bool _scanOn` (komenda `skaner`).
- `CONFIG`: `ContactKeep = 20` (s), `ContactFade = 3` (s), `ScanTag = "[Skaner]"`, `static readonly bool ScannerMirror = false`, kolory.

Zasady: spec, sekcja 5. Doprecyzowanie:
- `Upsert` po `EntityId`; własna konstrukcja i `Relationship == Owner` pomijane. Wzór: `src/BastionCopterHUD/Program.cs:956-1040`.
- `RayTick`: kontakt o najstarszym `SeenT` (starszym niż 1 s); cel = `Pos + Vel * (_time - SeenT)`; pierwsza kamera, dla której `CanScan(cel)`; trafienie w ten sam `EntityId` odświeża kontakt, trafienie w coś innego dodaje nowy. Wzór: `src/MissileGuidance/Program.cs:1218`.
- Rzut: wektor do kontaktu w osiach kokpitu `(x w prawo, y w górę, z do przodu)`. Stopa słupka na ekranie: `cx + x / zasięg * rx`, `cy - z / zasięg * ry`, gdzie `ry = rx * 0.4`. Punkt: stopa przesunięta w górę o `y / zasięg * rx * 0.5`. Kontakt dalej niż zasięg rysowany na brzegu elipsy.
- Zasięg: najmniejszy z 1000, 2000, 5000, 10000 m, który mieści najdalszy kontakt.
- Elipsy: 2 pierścienie (`CircleHollow` rozciągnięty) i 2 linie osi z `SquareSimple`; statek w środku jako `Triangle`.
- Ekran: panel z `ScanTag` w nazwie, inaczej pierwszy `IMyTextPanel` o `BlockDefinition.SubtypeId` zawierającym `Transparent`. Tło czarne. Układ w `(TextureSize - SurfaceSize) / 2` i `SurfaceSize`. Pusty sprite co drugą klatkę: `NewFrame` w `src/StartShip/Program.cs`.
- `ScannerMirror` odwraca znak `x`.

**Testy** (`Tests9.cs`):
- `t9 wiezyczka z celem: kontakt o tym Id, pozycji i relacji`;
- `t9 dwie wiezyczki, ten sam cel: jeden kontakt`;
- `t9 wlasna konstrukcja i relacja Owner: brak kontaktu`;
- `t9 kontakt bez potwierdzenia znika miedzy 20 a 22 s`;
- `t9 RayTick: Raycast wolany w Pos + Vel*dt z dokladnoscia 1 m, tylko na kamerze z CanScan == true`;
- `t9 najwyzej jeden Raycast na przebieg`;
- `t9 zadna kamera nie siega: brak Raycast, brak wyjatku`;
- `t9 trafienie w cel odswieza SeenT`;
- `t9 wrog ustawia _foeT, neutralny nie`;
- `t9 rzut: wrog 1 km z przodu ma stope nad srodkiem ekranu; z prawej na prawo; nad statkiem punkt nad stopa; ScannerMirror odwraca lewo-prawo` (z listy sprite'ów ostatniej klatki);
- `t9 skala: najdalszy 1500 m daje 2000; 6000 m daje 10000; 15000 m rysowany na brzegu`;
- `t9 brak LCD: nic nie rzuca; komenda skaner wylacza rysowanie i Raycast`.

- [ ] **Step 1:** `Contact`, `ContactTick`, `RayTick`. **Step 2:** `ScanDraw`. **Step 3:** README z rysunkiem skanera ze specu; do sprawdzenia w grze: "obraz wprost czy odbity", "wróg z przodu jest u góry elipsy", "wróg nad statkiem ma słupek w dół", "cel znika 20 s po utracie". **Step 4:** SPRAWDŹ.

### Task 10: Wezwanie dronów bojowych

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `Nearest()`, `_foeT`, `_pos`, `_ants`, `_time`.
- Produces: `void CallTick()` raz na sekundę; `bool _callOn` (komenda `drony`); `double _callT`.
- `CONFIG`: `const string CallChannel = "PaoloDrone.foe"`, `CallEvery = 10` (s), `CallRange = 5000` (m, 0 = nie ruszaj anteny), `CallKeep = 30` (s).

Zasady: spec, sekcja 10. Treść: `new MyTuple<Vector3D, double>(miejsce, 0)`, jak `src/AssaultDrone/Program.cs:644`. Poprzedni zasięg anteny zapisz w jej `CustomData` znacznikiem `LF zasieg ` (wzór: `GuestRadio` w `src/Modules/ServiceGuest.cs:48`), żeby przetrwał Recompile i przejęcie przez drugi blok.

**Testy** (`Tests10.cs`):
- `t10 wrog z pozycja: broadcast na "PaoloDrone.foe" z MyTuple<Vector3D,double>(pozycja wroga, 0)`;
- `t10 tylko FoundEnemyId: pozycja wlasna`;
- `t10 powtorka co 10 s, nie czesciej`;
- `t10 antena 5000 m i nadawanie w trakcie; 30 s po wrogu 1000 m`;
- `t10 antena z wylaczonym nadawaniem wraca do wylaczonego`;
- `t10 nowy Program w trakcie wolania (Recompile): po walce zasieg i tak wraca do zapisanego`;
- `t10 komenda drony: zero broadcastow, antena nietknieta`;
- `t10 brak anten: brak wyjatku`.

- [ ] **Step 1:** kod. **Step 2:** README; do sprawdzenia w grze: "drony w porcie bazy wylatują po wykryciu wroga", "30 s po walce antena wraca do 1000 m". **Step 3:** SPRAWDŹ. Koniec etapu 4.

## Etap 5: samonaprawa

### Task 11: Spawarki, projektor, zapas części

**Files:** Modify: `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Consumes: `Fight`, `_welders`, `_projs`, `_cons`, `_docked`, `_inv`, `_tmp`.
- Produces: `void WeldTick()`, `void ProjTick()`, `void StockTick()` raz na sekundę; `int _missing` (bloki brakujące według projektora, -1 = nieznane); `string _stockLack`.
- `CONFIG`: `WelderKeep = 120` (s), `const string Stock = "SteelPlate:4040,Construction:920,MetalGrid:330,LargeTube:194,SmallTube:60,Motor:50,Computer:68,RadioCommunication:2"` z komentarzem, że to receptury z plików gry (2 wabiki, duży silnik wodorowy, duży zbiornik, wieżyczka szturmowa i artyleryjska, 20 bloków blast door) i że API ich nie podaje; przełączniki `WelderControl`, `ProjControl`, `StockControl`.

Zasady: spec, sekcje 9 i 13.
- Spawarki włączone, gdy `_time - Math.Max(_foeT, _hitT) < WelderKeep`.
- Projektor: włączony w tym samym oknie albo gdy trwa naprawa przez drona; `_missing = RemainingBlocks`, gdy projektor działa i ma projekcję (`IsProjecting`). Po oknie i przy `_missing == 0` wyłączony. Po spadku liczby bloków w `_tmp` włącz go na 5 s, żeby odczytać `_missing`.
- Zapas: tylko gdy konektor jest `Connected` z siatką o tym samym właścicielu; jeden typ części na sekundę, `TransferItemTo` z ekwipunków drugiej strony do pierwszego własnego kontenera z miejscem. Wzór: `Stock` w `src/HydroSpaceMiner/Program.cs:1024`. `_stockLack` na ekran.

**Testy** (`Tests11.cs`):
- `t11 spokoj: spawarki wylaczone; wrog: wlaczone; 119 s po: wlaczone; 121 s po: wylaczone`;
- `t11 projektor wlaczony w walce, wylaczony po oknie przy RemainingBlocks == 0`;
- `t11 zniknal blok w spokoju: projektor wlaczony na 5 s, _missing == RemainingBlocks`;
- `t11 brak projektora: _missing == -1, brak wyjatku`;
- `t11 zadokowany do wlasnej bazy: po 10 s stan SteelPlate rosnie, najwyzej jeden typ na sekunde`;
- `t11 zapas pelny: zero TransferItemTo`;
- `t11 konektor polaczony z cudza siatka: zero TransferItemTo`;
- `t11 baza nie ma Motor: _stockLack zawiera "Motor"`;
- `t11 spawarka z Ignore nietknieta`.

- [ ] **Step 1:** kod. **Step 2:** README: jak przygotować projektor, lista części i jak ją zmienić; do sprawdzenia w grze: "spawarki sięgają wabików, wieżyczek na skrzydłach, zbiornika i silnika", "spawarka odbudowuje zestrzelony wabik z projekcji", "w porcie części dochodzą do stanu z listy". **Step 3:** SPRAWDŹ. Koniec etapu 5.

## Etap 6: naprawa przez drony

### Task 12: Tryb ciszy w module i dołączenie napraw

**Files:**
- Modify: `src/Modules/NetHelp.cs` (pole i 1 linia w `HelpTick`), `docs/net-protocol.md`, `src/LargeFighter/LargeFighter.csproj`, `src/LargeFighter/Program.cs`, `README.md`

**Interfaces:**
- Produces w `NetHelp.cs`: `bool _nhQuiet` (dopisane do deklaracji `bool _nhWant, _nhComes`); na początku `HelpTick`: `if (_nhQuiet) { HelpEnd("walka"); want = false; }`. Domyślnie `false`, więc inne skrypty działają jak dotąd. `Service.cs` i `ServiceGuest.cs` bez zmian: przy `_nhWant == false` i `_nhWho == 0` `GuestRadio` sam przywraca zasięg anten.
- Consumes w `Program.cs`: `GuestTick(string no)`, `FixText()`, `NetHear(MyIGCMessage)`, `_fxAt`, `_fxWho`, `_nhQuiet`.
- Produces w `Program.cs`: `string RepairNo()` ("" = dron może przylecieć); `CONFIG`: `RepairQuiet = 60` (s).

Zasady: spec, sekcja 4.
- `.csproj`: `<Compile Include="..\Modules\Net.cs" />` i tak samo `NetHelp.cs`, `Lane.cs`, `Service.cs`, `ServiceGuest.cs`.
- Usuń własne `IgnoreTag`, `Locked`, `Ours` (daje je `ServiceGuest.cs`).
- `RepairNo()`: `"walka"` gdy `_time - Math.Max(_foeT, _hitT) < RepairQuiet`; `"ucieczka"` gdy `Fleeing()`; `"statek leci"` gdy `_speed > 0.5`; inaczej `""`.
- Co przebieg: `_nhQuiet = RepairNo().Length > 0; while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage()); GuestTick(RepairNo());`. `Refresh()` nie w trakcie skanu: tylko gdy `_fxAt < 0`.
- Stan "dron naprawia" dla świateł i projektora: `_fxWho != 0`.
- `docs/net-protocol.md`: opis ciszy (statek kończy rozmowę `KONIEC` z `powod=walka`, nie nadaje `NAPRAWA`).

**Testy** (`Tests12.cs`, symulator dołącza moduły):
- `t12 uszkodzony blok, wrog w ostatnich 60 s: zero wiadomosci NAPRAWA na SWFNet, zasieg anten bez zmian`;
- `t12 uszkodzony blok, spokoj 61 s, statek stoi: NAPRAWA nadane`;
- `t12 dron umowiony, pojawia sie wrog: KONIEC z powod=walka, w 5 s zasieg anten jak przed wolaniem`;
- `t12 statek leci 5 m/s: brak NAPRAWA`;
- `t12 _nhQuiet domyslnie false`;
- dotychczasowe testy `Tests1`-`Tests11` nadal `BLEDOW: 0` po usunięciu własnych `IgnoreTag`, `Locked`, `Ours`.

- [ ] **Step 1:** zmiana w `NetHelp.cs`.
- [ ] **Step 2:** minifikacja i build czterech skryptów z modułami, każdy z `--no-clip`: `src/StartShip`, `src/StartShipBase`, `src/ShipService`, `src/HydroSpaceMiner`. Każdy poniżej 100 000 znaków (StartShip miał 99 911: jeśli przekroczy, zatrzymaj się i zgłoś Pawłowi, nie skracaj StartShip na własną rękę) i `Liczba błędów: 0`; `pbcheck` na każdym `.min.cs`.
- [ ] **Step 3:** symulator StartShip: `bash <memory>/tools/startship-sim/check.sh`, wynik `BLEDOW: 0`.
- [ ] **Step 4:** dołączenie modułów do LargeFighter, `RepairNo`, linia `FixText()` na ekranie, stan "naprawa" w światłach.
- [ ] **Step 5:** README: jak wezwać drona, kiedy statek milczy, lista z `tools/bplist.py` w Custom Data obu bloków programowalnych; do sprawdzenia w grze: "uszkodzony blok w spokoju: dron przylatuje", "wróg w trakcie naprawy: dron odlatuje, antena wraca do 1000 m".
- [ ] **Step 6:** SPRAWDŹ. Koniec etapu 6.

### Task 13: Domknięcie

**Files:** Modify: `src/LargeFighter/README.md`, `CLAUDE.md` (jedna linia w sekcji o modułach: LargeFighter używa zestawu napraw i trybu ciszy)

- [ ] **Step 1:** przejdź spec sekcja po sekcji i odhacz, co jest zrobione; braki zgłoś.
- [ ] **Step 2:** README: pełna lista "Do sprawdzenia w grze" w kolejności etapów, komendy, tabela świateł, znane ograniczenia (blok Defensive nie daje pozycji, spawarka potrzebuje projektora do odbudowy).
- [ ] **Step 3:** SPRAWDŹ; zapisz końcową liczbę znaków w README.
