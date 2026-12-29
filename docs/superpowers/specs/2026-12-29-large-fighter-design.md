# LargeFighter - projekt

Data: 2026-12-29. Zatwierdzony przez Pawła w rozmowie ("zatwierdzam").

## Po co

`LargeFighterMK1` to duży okręt bojowy na wodór i jony. Paweł pilotuje i walczy sam. Skrypt ma zadbać o statek wtedy, gdy pilot nie patrzy albo ma zajęte ręce: prostować go w atmosferze, uciekać pod nieobecność pilota, pokazywać stan światłami, wzywać drony do naprawy i rysować skaner wrogów przed kabiną.

Statek ma dwa bloki programowalne i dwie anteny celowo: uszkodzenie jednego nie może wyłączyć skryptu.

## Statek (blueprint `LargeFighterMK1_7`, 2026-12-29 16:44)

Każda poprawka blueprintu to nowy folder `LargeFighterMK1_N`; liczy się najnowszy według daty pliku.

- 603 bloki, 1310 t pusty, około 1480 t z ładunkiem z blueprintu, 10 054 PCU.
- Przód kokpitu to oś `Down` siatki, góra kokpitu to oś `Backward` siatki. Skrypt bierze osie z kokpitu, nie z siatki.
- Ciąg (wodór + jon, próżnia): góra 19,0 MN, przód 16,4 MN, hamowanie 9,6 MN, boki 6,8 MN, dół 6,4 MN.
- W 1 g ciężar to 14,6 MN, a ciąg w górę 16,2 MN na wodorze (jony przy ziemi dokładają 0,55 MN). Zapas 11-15%, więc przechył ponad około 25° oznacza opadanie.
- Uzbrojenie: same wieżyczki (3 artyleryjskie, 5 szturmowych, 6 Gatlinga, 4 wewnętrzne). Broni stałej nie ma.
- 13 kamer: 7 do przodu, 2 do tyłu, po 1 w górę, w dół, w lewo i w prawo.
- 1 czujnik wewnątrz kadłuba, 1 konektor na spodzie, 2 podwozia, 2 kokpity, 1 kriokomora, 1 Remote Control.
- Bloki AI: Defensive i Flight (Move). Offensive nie ma i nie będzie.
- 1 przezroczysty LCD (`TransparentLCDLarge`) przed przednim kokpitem.
- Światła: 4 narożne, 1 korytarzowe i 10 wewnętrznych (`SmallLight`).
- 1 projektor (do odbudowy zniszczonych bloków), 7 baterii, 2 reaktory, 1 silnik wodorowy, 6 generatorów O2/H2.
- Drzwi: 4 przesuwne i 3 zwykłe.
- Żaden blok nie ma własnej nazwy (poza jednym kontenerem "Tools"), grup nie ma. Nazwy nada skrypt.

Potwierdzone przez Pawła w grze:
- Blok Defensive namierza wrogów z 2 km. Wtedy wieżyczki artyleryjskie strzelają same na 2 km, a szturmowe na 1,4 km.
- Ucieczka na blokach Defensive + Move (kod ze StartShip) działa.

## Cele

1. **Poziomowanie w grawitacji.** Po puszczeniu myszy statek wraca do poziomu. Gdy pilot steruje, skrypt nie przeszkadza, ale nie pozwala przekroczyć kąta, przy którym ciąg w górę przestaje utrzymywać ciężar.
2. **Ucieczka pod nieobecność.** Gdy pilota nie ma w żadnym kokpicie i czujnik go nie widzi, skrypt włącza blok Move, żeby blok Defensive mógł odlecieć. Pilot w kriokomorze liczy się jako nieobecny.
3. **Światła pokazują stan statku.**
4. **Prośba o naprawę** do dronów spawających, przez istniejące moduły.
5. **Skaner na przezroczystym LCD** na wzór skanera z Frontier: Elite II, z wrogami znalezionymi przez wieżyczki i kamery.
6. **Dwa bloki programowalne z tym samym kodem.** Jeden pracuje, drugi czuwa i przejmuje w ciągu kilku sekund.
7. **Ekran stanu** dla pilota: droga hamowania, wodór, amunicja, uszkodzenia (decyzja wykonawcy, patrz niżej).
8. **Gaz i zasilanie.** Generatory O2/H2 wyłączone, gdy zbiorniki są pełne, ale tlen dla pilota ma być zawsze. Silnik wodorowy to ostateczność: gdy skończy się uran albo reaktory są uszkodzone, i nie kosztem wodoru potrzebnego do lotu, chyba że inaczej zgaśnie zasilanie.
9. **Samonaprawa.** Spawarki statku włączają się w walce. W porcie statek zbiera części do naprawy tego, co spawarki mają w zasięgu, oraz zapas płyt stalowych na blast door.
10. **Wezwanie dronów bojowych** przez antenę po wykryciu wroga.
11. **Nazwy i ustawienia bloków przy każdym starcie i Recompile**, według schematu z AssaultDrone: kamery, anteny, wieżyczki i reszta dostają nazwy i ustawienia bez klikania w terminalu.
12. **Drzwi zamykają się same.**
13. **Projektor** odbudowuje bloki zniszczone całkowicie.

## Poza zakresem

- Autopilot bojowy, trzymanie dystansu, obracanie się burtą do celu. Paweł walczy sam.
- Sterowanie wieżyczkami i ich ustawieniami. Skrypt je tylko czyta.
- Dokowanie przez `DockRadio`. Konektor jest, więc da się to dołożyć później.
- Sterowanie napędem skokowym, przenoszenie amunicji.
- Zamawianie części w assemblerze bazy. Statek bierze to, co baza ma.
- Wczytanie blueprintu do projektora i jego ustawienie. To robi Paweł raz, ręcznie; skrypt tylko włącza i wyłącza projektor.

## Czego nie wolno

- Skrypt nie może zabrać pilotowi sterów w próżni ani wtedy, gdy pilot rusza myszą w dozwolonym zakresie kąta.
- Ucieczka nie może ruszyć, gdy pilot siedzi w kokpicie albo stoi na pokładzie, ani gdy statek jest zadokowany lub stoi na podwoziu.
- Prośba o naprawę nie może podnosić zasięgu anten w trakcie walki.
- Awaria skryptu nie może zostawić żyroskopów w trybie Override.
- Żadnych wartości gry wpisanych na stałe (ciąg, masa, pojemności, zasięgi): skrypt czyta je z bloków.

## Ograniczenia

- Kompilator gry to C# 6, limit 100 000 znaków po minifikacji (`tools/pbmin.py`). Moduły napraw zajmują około 27 tys. znaków. Szacunek całości: 80-85 tys. To mało zapasu; gdyby zabrakło miejsca, pierwsze do skrócenia są ekran stanu i nazwy bloków.
- Dwa bloki programowalne służą redundancji, więc cały kod musi zmieścić się w jednym. Nie wolno dzielić funkcji między nie.
- Bloki AI wymagają bibliotek gry: `.csproj` z właściwością `SEBin` jak w `src/AssaultDrone`.
- Blok Defensive daje skryptowi tylko identyfikator wroga (`SearchEnemyComponent.FoundEnemyId`), bez pozycji. Pozycję dają wieżyczki (`GetTargetedEntity`), kamery (`Raycast`) i czujnik.
- Kamera nie wykrywa sama. Promień trzeba wysłać w konkretny punkt, a każda kamera ładuje zasięg powoli (`AvailableScanRange`).
- Mnożnik ekwipunku na serwerze to 10x; skrypt liczy masę z `CalculateShipMass().PhysicalMass`.

## Podejścia

1. **Nowy projekt `src/LargeFighter` na szkielecie nowszych skryptów, z gotowymi modułami napraw i kodem ucieczki przeniesionym ze StartShip** - wybrane. Paweł oddał wybór wykonawcy ("pisz spec"). Ucieczka i naprawy są już sprawdzone (ucieczka w grze, naprawy w symulatorze), nowy kod to tylko poziomowanie, skaner, światła i redundancja.
2. Kopia `src/AssaultDrone` z wycięciem lotu - odpada. To skrypt drona, który lata sam; po wycięciu lotu, dokowania i walki zostaje mniej niż połowa, a nazwy pól (`_t` zamiast `_time`) kłócą się z modułami napraw.
3. Dwa różne skrypty, po jednym na blok programowalny (lot i ucieczka w jednym, skaner i naprawy w drugim) - odpada. Daje dużo miejsca, ale utrata jednego bloku wyłącza połowę funkcji, czyli odwrotność tego, po co są dwa bloki.

## Budowa

Pliki:
- `src/LargeFighter/Program.cs` - `public partial class Program`, znaczniki kopiowania, blok `CONFIG`.
- `src/LargeFighter/LargeFighter.csproj` - dołącza `..\Modules\Net.cs`, `NetHelp.cs`, `Lane.cs`, `Service.cs`, `ServiceGuest.cs`.
- `src/LargeFighter/README.md` - po polsku, dla gracza: jak wkleić, komendy, co znaczą światła, co sprawdzić w grze.
- wpis w `src/SpaceEngineersScripts.sln`.

Pętla (`Update10`, wzór: `src/StartShip`, `src/ShipService`):
1. czas (`_time` w sekundach, tego wymagają moduły);
2. rola: główny albo czuwający; czuwający kończy tutaj;
3. raz na sekundę: obecność pilota, stan paliwa, amunicji, uszkodzeń, alarmy;
4. co przebieg: poziomowanie, ucieczka, kontakty skanera, radio (`NetHear`), `GuestTick`;
5. światła i ekrany, na zmianę, nie wszystkie w jednym przebiegu;
6. `Echo` z `Runtime.LastRunTimeMs` i liczbą instrukcji.

`Main` jest cienkim `try/catch`: po błędzie zwalnia Override żyroskopów i rzuca błąd dalej. Bloki wyszukuje od nowa co 15 s, ale nie w trakcie skanu uszkodzeń (`_fxAt >= 0`). Blok z `Ignore` w nazwie jest pomijany. Właściwość bloku jest zapisywana tylko wtedy, gdy się zmienia.

### 1. Poziomowanie

Działa, gdy naturalna grawitacja przekracza próg (`LevelMinG`, domyślnie 0,05 g), statek nie jest zadokowany ani zaczepiony podwoziem, nie stoi na ziemi, blok Move nie leci, a asysta jest włączona (komenda `poziom` przełącza).

Statek **stoi na ziemi**, gdy prędkość jest poniżej `GroundSpeed` (0,5 m/s) i wysokość nad powierzchnią (`TryGetPlanetElevation(MyPlanetElevation.Surface)`) poniżej `GroundAlt` (25 m; wysokość liczy się od środka statku, a kadłub ma 22,5 m). Bez tej reguły asysta prostowałaby statek stojący na zboczu z odpiętym podwoziem. Reguła dotyczy tylko poziomowania: ucieczka z ziemi jest dozwolona, gdy podwozie nie jest zaczepione.

- Wejście pilota: `RotationIndicator` i `RollIndicator` z kokpitu, w którym ktoś siedzi.
- **Mysz puszczona** dłużej niż `LevelDelay` (0,3 s): Override żyroskopów, statek ustawia górę kokpitu przeciwnie do grawitacji. Koryguje pochylenie i przechylenie; obrót wokół pionu zostaje wolny.
- **Pilot steruje i kąt jest w limicie:** Override wyłączony, steruje gra.
- **Pilot steruje i kąt przekracza limit:** Override włączony, skrypt cofa statek do limitu pomniejszonego o `LevelBack` (2°). Obrót wokół pionu nadal idzie za myszą.
- **Limit kąta** liczony co 0,5 s: `acos(ciężar / ciąg w górę)` razy `LevelSafety` (0,8). Ciąg to suma `MaxEffectiveThrust` działających silników pchających w górę kokpitu; ciężar to masa fizyczna razy grawitacja. Gdy ciąg nie przekracza ciężaru o `LevelMargin` (2%), limit wynosi 0 i ekran pokazuje alarm "ZA CIEZKI".
- Znak Override żyroskopu jest odwrócony względem osi bloku (`AttitudeSign = -1`, potwierdzone w grze w OrbitDrone). Wzór: `Aim` i `Rate` w `src/WelderDrone/Program.cs`. Prędkość obrotu ograniczona do `LevelRate` (1 rad/s).
- W próżni i przy grawitacji poniżej progu asysta nie rusza żyroskopów.
- Gdy nikt nie siedzi w kokpicie, a statek wisi w grawitacji i nie ucieka, asysta trzyma poziom.

### 2. Obecność i ucieczka

Przeniesione ze StartShip: `AwayTick`, `FleeTick`, `Fleeing`, `FleeState` (`src/StartShip/Program.cs:1257`, `1331`, `1717`, `1731`), bez wyłączania bloków i bez szukania słońca.

- **Na pokładzie** jest ten, kto siedzi w kokpicie albo Remote Control (`IsUnderControl`), albo kogo widzi czujnik (postać, nie wróg).
- **Kriokomora:** nie liczy się jako kokpit. Postać, którą czujnik widzi w obrębie bloku kriokomory, też się nie liczy. Dzięki temu nie ma znaczenia, czy czujnik widzi leżącego gracza.
- Brak działającego czujnika: skrypt nie wie, czy ktoś jest na pokładzie, więc nie włącza ucieczki i pokazuje to na ekranie. Czujnik zniszczony w trakcie ucieczki jej nie przerywa.
- Skrypt ustawia czujnikowi wykrywanie graczy, właściciela i sojuszników, jak StartShip w linii 1191.
- Po `AwayDelay` (10 s) bez nikogo i gdy statek jest wolny (nie zadokowany, podwozie nie zaczepione), skrypt włącza blok Move. Blok Defensive sam decyduje, kiedy i dokąd lecieć; jego ustawień skrypt nie zmienia.
- Wyjątek: w grawitacji skrypt włącza blokowi Move `AlignToPGravity`, bo przechylony statek spada.
- W trakcie lotu bloku Move skrypt nie rusza żyroskopów.
- Gdy pilot siada albo wchodzi w zasięg czujnika, skrypt wyłącza blok Move, który sam włączył.
- Stan do pokazania: `gotowa`, `czeka, az nikogo nie bedzie`, `LECI`, albo `nie, ...` z powodem.

### 3. Światła

Skrypt steruje wszystkimi światłami statku bez `Ignore` w nazwie. Pokazuje jeden stan, najwyższy z listy:

| Stan | Kolor | Miganie |
|---|---|---|
| Ucieczka trwa | czerwony | szybkie |
| Statek traci bloki albo wytrzymałość (ostatnie 30 s) | czerwony | wolne |
| Wróg wykryty | pomarańczowy | stałe |
| Mało wodoru albo amunicji, albo "ZA CIEZKI" | żółty | wolne |
| Dron naprawia albo leci | niebieski | stałe |
| Zadokowany | zielony | stałe |
| Spokój | biały | stałe |

Kolory i progi są w `CONFIG`. Wzór: `Lights` w `src/AssaultDrone/Program.cs:717`.

### 4. Naprawa

Zestaw `Net` + `NetHelp` + `Lane` + `Service` + `ServiceGuest`, użyty jak w `src/ShipService/Program.cs`: `GuestTick(powód)` raz na przebieg, `FixText()` na ekran, wiadomości unicast do `NetHear`. Skrypt daje modułom `_time`, `_tmp`, `_pit`, `_cons` i `Refresh()`, i nie definiuje `IgnoreTag`, `Locked`, `Ours` ani `HelpRange`, bo ma je `ServiceGuest`.

`_pit` to kokpit albo Remote Control, nigdy kriokomora (ona też jest `IMyShipController`).

Dron może przylecieć tylko wtedy, gdy przez `RepairQuiet` (60 s) nie było wroga ani obrażeń, statek stoi i nie ucieka. W innym wypadku obowiązuje **cisza**: statek nie woła drona, nie nadaje `NAPRAWA` i nie podnosi zasięgu anten.

Dzisiejsze moduły tego nie potrafią. Powód podany do `GuestTick` trafia tylko do tekstu dla drona; wołanie zależy wyłącznie od uszkodzonego bloku (`src/Modules/Service.cs:113`), a `GuestRadio` podnosi anteny do 2000 m, gdy tylko statek chce drona (`src/Modules/ServiceGuest.cs:44`). Trzeba więc dodać do modułów tryb ciszy:

- przełącznik ustawiany przez skrypt-gospodarza, domyślnie wyłączony, żeby `ShipService`, `HydroSpaceMiner`, `StartShip` i `StartShipBase` działały jak dotąd;
- w ciszy: `HelpTick` nie chce drona, `GuestRadio` przywraca antenom poprzedni zasięg;
- gdy cisza zaczyna się, a dron już leci albo spawa, statek odsyła go od razu (`HelpEnd` z powodem "walka") i dopiero wtedy opuszcza zasięg anten;
- zmiana ma być jak najmniejsza w `Service.cs`, bo zminifikowany StartShip ma 99 911 znaków ze 100 000. Po zmianie trzeba zminifikować i zbudować wszystkie cztery skrypty używające modułów i sprawdzić limit znaków;
- nowe zachowanie opisać w `docs/net-protocol.md`.

### 5. Skaner

Rysowany sprite'ami na przezroczystym LCD. Czarne tło jest na takim ekranie przezroczyste, więc widać tylko linie.

Wygląd (jak w Frontier: Elite II): płaski dysk widziany ukośnie od tyłu, z siatką, statek w środku, przód statku w głąb ekranu.

```
            . - ~ ~ ~ - .
        . '       |       ' .          o  wrog nad plaszczyzna
      /      .----+----.      \        |  (slupek w dol do dysku)
     |      /     |     \      |       |
     |-----+------A------+-----|   ----+----
     |      \     |     /      |
      \      '----+----'      /     |
        ' .       |       . '       |  wrog pod plaszczyzna
            ' - . _ . - '           o  (slupek w gore do dysku)
   2 km                    3 wrogow
```

- Kontakt to punkt połączony słupkiem z dyskiem. Stopa słupka pokazuje kierunek i odległość w płaszczyźnie statku, długość słupka pokazuje wysokość nad albo pod nią.
- Kolory: wróg czerwony, neutralny żółty, sojusznik zielony. Kontakt niepotwierdzony dłużej niż 3 s blednie, po `ContactKeep` (20 s) znika.
- Skala sama dobiera się do najdalszego kontaktu: 1, 2, 5 albo 10 km. W rogu skala i liczba wrogów.
- Rysowanie co 0,5 s, z pustym sprite'em co drugą klatkę (obejście błędu odświeżania w grze wieloosobowej, jak `NewFrame` w StartShip).
- Obraz dopasowany do widocznej części ekranu: `(TextureSize - SurfaceSize) / 2` i `SurfaceSize`.
- `ScannerMirror` odbija obraz w poziomie, na wypadek gdyby pilot patrzył na ekran od tyłu.
- Ekran skrypt znajduje sam: pierwszy przezroczysty LCD statku albo panel z `[Skaner]` w nazwie.

Skąd kontakty:
- **Wieżyczki:** każda z `HasTarget` daje `GetTargetedEntity()`, czyli pozycję, prędkość, typ i relację.
- **Kamery:** co przebieg jedna kamera wysyła promień w przewidywaną pozycję znanego kontaktu (ostatnia pozycja plus prędkość razy czas), żeby utrzymać go poza zasięgiem wieżyczek. Wybierana jest kamera, w której stożku leży cel i która ma naładowany zasięg (`CanScan`). Najpierw kontakt najdawniej potwierdzony.
- **Czujnik:** to, co widzi w swoim zasięgu.
- Wzór listy kontaktów: `ScanEnemies` i `Upsert` w `src/BastionCopterHUD/Program.cs:956`; promienie: `src/MissileGuidance/Program.cs:1218`.

Skaner nie pokaże wroga, którego namierza tylko blok Defensive, dopóki nie wyceluje w niego żadna wieżyczka.

### 6. Dwa bloki programowalne

- Oba mają ten sam kod. Głównym jest działający blok o niższym `EntityId`.
- Główny co sekundę nadaje przez IGC znak życia na kanale z identyfikatorem siatki w nazwie, z zasięgiem ograniczonym do własnej konstrukcji.
- Czuwający słucha i nie dotyka żadnego bloku. Gdy przez `TakeOver` (5 s) nie ma znaku życia albo główny nie istnieje, jest wyłączony lub zniszczony, czuwający przejmuje: zwalnia Override żyroskopów i zaczyna pracę od odczytu stanu z bloków.
- Gdy główny wróci, znów nadaje, a drugi blok po usłyszeniu znaku życia wraca do czuwania.
- Skrypt nie trzyma w `Storage` niczego, bez czego czuwający nie mógłby zacząć: cały stan da się odczytać z bloków. Wyjątek to lista bloków Move włączonych przez skrypt; czuwający po przejęciu uznaje działający blok Move za włączony przez skrypt tylko wtedy, gdy nikogo nie ma na pokładzie.
- Ekran czuwającego bloku pokazuje "CZUWA" i wiek ostatniego znaku życia.
- Anteny: moduły napraw używają tej, która działa; skrypt niczego tu nie konfiguruje.

### 7. Ekran stanu

Tekst na ekranie bloku programowalnego i na pierwszym ekranie kokpitu, w którym siedzi pilot:

- droga i czas hamowania przy obecnej prędkości, osobno na silnikach hamujących i (w grawitacji) z jej uwzględnieniem; wzór: `StopTick` w `src/StartShip/Program.cs:1061`;
- wodór w procentach i w minutach zawisu albo pełnego ciągu;
- amunicja każdego rodzaju w sztukach;
- stan ucieczki, limit kąta, stan naprawy (`FixText()`);
- alarmy na górze.

### 8. Gaz i zasilanie

Wzór: `GenTick`, `IceFeed` i `EngineTick` w `src/HydroSpaceMiner/Program.cs:705`, `ReactorTick` w `src/StartShip/Program.cs:1118`. Poziomy czytane ze zbiorników (`FilledRatio`, `Capacity`), baterii i reaktorów. Blok z `Ignore` w nazwie zostaje w spokoju.

**Generatory O2/H2** (wszystkie naraz, z histerezą):
- włączone, gdy wodór spadnie poniżej `GenOnPct` (90%) albo tlen poniżej `OxyOnPct` (50%), i jest lód;
- wyłączone, gdy wodór osiągnie `GenOffPct` (99%) i tlen `OxyOffPct` (90%);
- generator robi oba gazy naraz, więc przy pełnym wodorze i niskim tlenie pracuje dalej, a nadmiar wodoru przepada. Tlen ma pierwszeństwo;
- zadokowany statek bierze gaz z bazy; własny lód idzie w ruch dopiero, gdy baza nic nie daje;
- alarm na ekranie i żółte światło, gdy tlenu jest mało, a lodu brak.

**Silnik wodorowy** (ostateczność):
- włączony, gdy żaden reaktor nie pracuje (zniszczony, wyłączony albo bez uranu) i baterie spadły poniżej `EngOnPct` (20%);
- wyłączony, gdy reaktor wróci albo baterie osiągną `EngOffPct` (50%), oraz zawsze w porcie;
- **rezerwa lotu:** gdy wodoru jest mniej niż `FlightH2Pct` (30%), silnik pracuje tylko wtedy, gdy baterie są poniżej `CriticalPct` (5%), czyli gdy bez niego statek straci zasilanie.

### 9. Samonaprawa

Statek ma 4 spawarki: 2 na skrzydłach przy wabikach (w zasięgu także wieżyczka artyleryjska i szturmowa każdego skrzydła) i 2 przy głównym zbiorniku wodoru i głównym silniku wodorowym.

- Spawarki są włączone w walce: od wykrycia wroga albo obrażeń do `WelderKeep` (120 s) po ostatnim z nich. Poza walką wyłączone.
- **Zapas części.** Gdy konektor jest połączony z własną bazą, statek dobiera z jej ładowni części do stanu z listy w `CONFIG` (wzór: `Stock` w `src/HydroSpaceMiner/Program.cs:1024`, `Refill` w `src/AssaultDrone/Program.cs:790`). Ekran pokazuje, czego brakuje.
- Lista domyślna to części na jeden komplet: 2 wabiki, 1 duży silnik wodorowy, 1 duży zbiornik wodoru, 1 wieżyczka szturmowa, 1 artyleryjska, plus płyty stalowe na 20 bloków blast door (140 płyt każdy):

| Część | Sztuk |
|---|---|
| Steel Plate | 1240 + 2800 = 4040 |
| Construction Comp. | 920 |
| Metal Grid | 330 |
| Large Steel Tube | 194 |
| Small Steel Tube | 60 |
| Motor | 50 |
| Computer | 68 |
| Radio-comm Comp. | 2 |

  Liczby pochodzą z plików gry (receptury bloków). API nie podaje receptur, więc lista jest w `CONFIG` i tak ma być opisana w komentarzu.

### 10. Wezwanie dronów bojowych

Protokół istniejący w `src/AssaultDrone`: kanał `PaoloDrone.foe`, treść `MyTuple<Vector3D, double>` (miejsce wroga, przez ile sekund neutralni są celami). Dron w porcie albo na patrolu wylatuje, jeśli jest bliżej niż 10 km.

- Statek nadaje, gdy ma wroga z pozycją (z wieżyczki, kamery albo czujnika). Gdy zna tylko identyfikator z bloku Defensive, podaje własną pozycję.
- Powtarza co `CallEvery` (10 s), dopóki wróg jest widoczny, z aktualnym miejscem. Drugi człon to 0: statek nie każe dronom strzelać do neutralnych.
- Antena: na czas wołania skrypt włącza nadawanie i podnosi zasięg do `CallRange` (5000 m), a po `CallKeep` (30 s) bez wroga przywraca poprzednie ustawienie. `CallRange = 0` znaczy: nie ruszaj anteny, nadawaj tak, jak jest ustawiona.
- Wezwanie wyłącza komenda `drony`.

### 11. Nazwy i ustawienia bloków

Wzór: `Setup` w `src/AssaultDrone/Program.cs:303`. Uruchamiane w konstruktorze, czyli przy każdym starcie i Recompile, oraz po znalezieniu nowego bloku. Robi to tylko blok główny.

**Nazwy** (`NameBlocks = true`):
- przedrostek `NamePrefix`; pusty oznacza wielkie litery i cyfry z nazwy siatki (dla `LargeFighterMK1` to `LFMK1`);
- blok, którego nazwa już zaczyna się od przedrostka z kropką, zostaje nietknięty. Dzięki temu Paweł może zmienić nazwę ręcznie i skrypt jej nie nadpisze;
- bloki kierunkowe dostają kierunek względem kokpitu i numer: kamery (`LFMK1.Camera Front 1` ... `Front 7`, `Back 1`, `Back 2`, `Up`, `Down`, `Left`, `Right`), silniki (`LFMK1.Thruster H2 Up 3`, `LFMK1.Thruster Ion Back 1`), wieżyczki (`LFMK1.Artillery Top 1`, `LFMK1.Assault Bottom 2`, `LFMK1.Gatling Left 1`), konektor (`LFMK1.Connector Down`);
- spawarki i wabiki według miejsca: `Wing Left`, `Wing Right`, `Tank 1`, `Tank 2`;
- bloki programowalne: `LFMK1.PB 1` (niższy identyfikator) i `LFMK1.PB 2`;
- pozostałe: przedrostek i dotychczasowa nazwa, z numerem, gdy jest ich kilka;
- numeracja jest stała: w kolejności pozycji w siatce, nie w kolejności znalezienia;
- słowo `Ignore` dopisane przez Pawła zostaje i dalej wyłącza blok spod skryptu.

**Ustawienia** (każda grupa ma przełącznik w `CONFIG`; skrypt zapisuje tylko to, co się różni):
- wszystkie bloki: `ShowOnHUD = false`;
- anteny: obie włączone, nadawanie włączone, zasięg `QuietRange` (1000 m);
- beacon: wyłączony, gdy `BeaconRange = 0` (domyślnie), inaczej włączony z tym zasięgiem;
- kamery: `EnableRaycast = true`;
- czujnik: zasięg na cały kadłub, wykrywa graczy, właściciela i sojuszników;
- żyroskopy: moc 100%, Override wyłączony;
- blok Move: unikanie kolizji włączone, `AlignToPGravity` włączone; blok Defensive bez zmian;
- wieżyczki: zasięg maksymalny i cele według typu (wzór: `Setup` w `src/HydroSpaceMiner/Program.cs:472`):

| Wieżyczka | Cele |
|---|---|
| artyleryjska | duże statki, stacje |
| szturmowa | duże i małe statki, stacje |
| Gatlinga | małe statki, rakiety, postacie, meteory |
| wewnętrzna | postacie, rakiety, małe statki |

  Neutralni nie są celem żadnej wieżyczki.
- spawarki wyłączone, drzwi zamknięte, projektor wyłączony (potem sterują nimi sekcje 9, 12 i 13).

### 12. Drzwi

Co `DoorSec` (30 s) skrypt zamyka wszystkie otwarte drzwi statku bez `Ignore` w nazwie. Nie pamięta, kiedy które otwarto: drzwi otwarte chwilę przed przeglądem zamkną się od razu, i to jest w porządku (decyzja Pawła: najprostszy kod, najmniejszy narzut). `DoorSec = 0` wyłącza.

### 13. Projektor

- Paweł wczytuje do projektora blueprint statku i ustawia go tak, żeby projekcja pokrywała kadłub. Skrypt tego nie zrobi.
- Projektor jest włączony, gdy statkowi brakuje bloków (`RemainingBlocks > 0`) i trwa walka albo naprawa; po odbudowie i poza nimi wyłączony, żeby projekcja nie świeciła na zewnątrz.
- Skrypt sprawdza braki, włączając projektor na chwilę po każdej utracie bloku (lista bloków z poprzedniego przeglądu jest krótsza).
- Spawarki statku odbudowują to, co mają w zasięgu. Resztę odbuduje dron: moduł `Service.cs` ma już odbudowę z projektora, ale wymaga listy bloków z `python tools/bplist.py` w Custom Data bloku programowalnego. Lista musi być w obu blokach programowalnych.
- Ekran pokazuje liczbę brakujących bloków.

## Komendy

Argument bloku programowalnego, małe litery, polskie słowa bez znaków diakrytycznych, nieznana komenda jest zgłaszana:

- `poziom` - włącza i wyłącza poziomowanie;
- `ucieczka` - włącza i wyłącza ucieczkę pod nieobecność;
- `skaner` - włącza i wyłącza skaner (i promienie kamer);
- `drony` - włącza i wyłącza wzywanie dronów bojowych;
- `odswiez` - szuka bloków od nowa.

Komendę wykonuje blok główny. Czuwający przekazuje ją głównemu przez IGC, żeby przycisk podpięty do dowolnego z nich działał.

## Decyzje wykonawcy (nie Pawła)

- Ekran stanu (cel 7): Paweł nie wymienił go w ostatniej liście, ale wcześniej wybrał wersję "asystent pilota". Tani, bo dane i tak są liczone dla świateł.
- Tabela świateł: kolejność i kolory.
- Dron naprawczy tylko po 60 s spokoju i gdy statek stoi.
- Gdy walka zaczyna się w trakcie naprawy, dron jest odsyłany od razu, a anteny wracają do poprzedniego zasięgu. Dron spawający w walce i tak by zginął.
- Tryb ciszy jako zmiana we wspólnych modułach z domyślnie starym zachowaniem, zamiast osobnej kopii `ServiceGuest.cs` dla tego statku.
- "Stoi na ziemi" rozpoznawane po prędkości i wysokości nad powierzchnią; progi w `CONFIG`.
- Wybór głównego bloku po niższym `EntityId`, znak życia przez IGC, przejęcie po 5 s.
- Kamery tylko podtrzymują znane kontakty; nie przeszukują nieba na ślepo, bo 13 kamer to za mało promieni na kulę o promieniu 2 km.
- Skala skanera 1/2/5/10 km, zanikanie po 20 s.
- Nazwa projektu `LargeFighter`.
- Wartości domyślne w `CONFIG` (opóźnienia, marginesy, progi).
- "L hydrogen engine" z listy Pawła odczytany jako duży silnik wodorowy (napęd), bo to on i główny zbiornik stoją przy spawarkach. Generator prądu na wodór stoi poza zasięgiem spawarek.
- Zapas płyt stalowych na 20 bloków blast door.
- Wezwanie dronów podnosi zasięg anteny do 5 km na czas walki. To odstępstwo od zasady cichej anteny: wróg i tak już statek widzi, a bez zasięgu wezwanie nie dojdzie.
- Progi generatorów, silnika wodorowego i rezerwy lotu (90/99%, 50/90%, 20/50%, 30%, 5%).
- Spawarki pracują jeszcze 120 s po ostatnim zagrożeniu.
- Nazwy: które bloki dostają kierunek, a które tylko numer, i wzór nazw po angielsku jak nazwy bloków w grze.
- Ustawienia anten (1000 m), beaconu (wyłączony) i tabela celów wieżyczek.
- Okres zamykania drzwi: 30 s.
- Projektor włączany tylko na czas walki i naprawy.

## Co zostaje wykonawcy

- Dokładny układ sprite'ów skanera (grubości linii, liczba pierścieni, rozmiar punktów) i ekranu stanu.
- Wzmocnienia regulatora poziomowania.
- Podział pracy między przebiegi, tak by `LastRunTimeMs` był niski.
- Kolejność etapów poniżej można zmienić, jeśli coś od siebie zależy inaczej, niż widać.

## Etapy

Każdy etap kończy się wersją, którą Paweł może wkleić i sprawdzić.

1. Szkielet, wyszukiwanie bloków, nazwy i ustawienia, dwa bloki programowalne, ekran stanu, komendy, drzwi.
2. Obecność i ucieczka, światła, gaz i zasilanie.
3. Poziomowanie.
4. Skaner, wezwanie dronów bojowych.
5. Spawarki, projektor i zapas części.
6. Naprawa przez drony, razem z trybem ciszy w modułach.

## Sprawdzenie

Po każdym etapie:
- build `dotnet build LargeFighter.csproj -v minimal -nologo -p:LangVersion=6`;
- `python tools/pbmin.py src/LargeFighter/Program.cs`, liczba znaków poniżej 100 000;
- build wersji zminifikowanej w folderze roboczym;
- kompilator gry z listą dozwolonych typów (zwykły build nie wykrywa zabronionych typów).

Do sprawdzenia w grze przez Pawła, bo nie da się tego ustalić z plików:
- czy znak życia przez IGC dochodzi między blokami tej samej siatki przy wyłączonych antenach; jeśli nie, zamiennik to licznik w `CustomData` głównego bloku;
- czy przezroczysty LCD pokazuje obraz pilotowi wprost, czy odbity (`ScannerMirror`);
- czy czujnik widzi gracza siedzącego w kokpicie i leżącego w kriokomorze;
- czy blok Move w grawitacji z `AlignToPGravity` utrzymuje statek w limicie kąta podczas ucieczki;
- czy 2 żyroskopy wystarczą, żeby wyprostować statek, zanim zacznie opadać;
- czy `GetTargetedEntity` wieżyczki strzelającej na 2 km (cel od bloku Defensive) zwraca ten cel;
- czy spawarki sięgają wabików, wieżyczek na skrzydłach, zbiornika i silnika, i czy dostają części przenośnikiem;
- czy drony bojowe w porcie bazy słyszą wezwanie przy zasięgu 5 km;
- czy spawarki statku budują bloki z projekcji własnego projektora w swoim zasięgu;
- czy nazwy kierunków kamer zgadzają się z tym, co widać z kokpitu.

## Zmiany po zatwierdzeniu

- **2026-12-29, bez skanowania nowych bloków.** Bloki są poznawane tylko przy starcie (pierwsze uruchomienie po Recompile) i po komendzie `odswiez`. Skrypt nie skanuje okresowo siatki w poszukiwaniu nowych bloków i nie przebudowuje list w locie; po zmianie bloków Paweł sam robi Recompile (decyzja Pawła z 2026-12-29). Utracone bloki odsiewa tani test `Ok(b)` przy użyciu, bez skanowania. `Refresh()` zostaje jako metoda (wołają ją moduły naprawy), ale nic nie woła jej z zegara. Zastępuje to wcześniejsze zapisy o okresowym odświeżaniu list i o ustawianiu nowo dospawanych bloków.
- **2026-12-29, testy.** Testy automatyczne są testami jednostkowymi xUnit (`dotnet test tests/LargeFighterSim/sim.csproj`).
- **2026-12-29, ustalenia z budowy (decyzje wykonawcy, do potwierdzenia przez Pawła).** Kod różni się od tekstu wyżej w tych miejscach:
  - poziomowanie zaczyna się 0,5 s po puszczeniu myszy (nie 0,3 s);
  - szybkie pochylenie jest hamowane wcześniej, jeszcze wewnątrz limitu kąta, bo te same żyroskopy rozpędzają i hamują statek;
  - gdy ucieczka nie jest dozwolona (pilot na pokładzie, port, podwozie), skrypt wyłącza blok Move, który sam włączył, a gdy blok Defensive ucieka, każdy lecący blok Move bez `Ignore`;
  - światła pokazują ucieczkę tylko wtedy, gdy blok Move naprawdę leci;
  - projektor jest włączony przez całe okno zagrożenia (120 s po wrogu lub trafieniu), a z listą bloków w Custom Data także wtedy, gdy może przylecieć dron;
  - zapas części jest pobierany tylko z kontenerów bazy tego samego właściciela;
  - dron naprawczy nie jest wzywany przez 60 s po każdym starcie, Recompile i przejęciu przez drugi blok;
  - silniki wyłączone do spawania wracają 3 s po rozpoczęciu walki lub ucieczki (`FlameGrace`), nie po 20 s;
  - promień kamery nie rozpoczyna ani nie przedłuża wezwania dronów bojowych (inaczej anteny zostałyby na 5 km, dopóki kamera coś widzi);
  - kontakty są odświeżane raz na sekundę, promienie kamer idą w każdym przebiegu;
  - skala skanera jest dobierana najpierw według wrogów;
  - ekran stanu pokazuje tylko jedną drogę hamowania, przy obecnej grawitacji, i nie pokazuje minut wodoru;
  - z ustawień bloków wprowadzanych przy starcie przełącznik w CONFIG mają tylko nazwy, anteny, wieżyczki i czujnik; pozostałe grupy wyłącza `Ignore` w nazwie bloku;
  - znak życia i komendy między blokami programowalnymi są przyjmowane tylko od bloków tej samej konstrukcji (oraz ostatnia wiadomość znanego bloku, który właśnie został zniszczony).
- **2026-12-29, ekrany z ikonkami (prośba Pawła po pierwszej próbie w grze).** Kokpity pokazują stan statku ikonkami jak w StartShip: LOT (górny środkowy), ENERGIA (górny lewy), WALKA (górny prawy), NAPRAWA (dolny lewy, kafelki), GAZ (dolny prawy, kafelki); klawiatura zostaje wolna. Survival kit pokazuje `ZAPASY STATKU` (H2, O2, baterie, lód). Tekstowy ekran stanu zostaje tylko na bloku programowalnym. Każdy ekran ma indeks `Scr...` w CONFIG (-1 = nie ruszaj). Rysowanie: z pilotem w fotelu raz na sekundę, najwyżej dwa ekrany na przebieg; pusty fotel i kit raz na 30 s; nowy alarm od razu. Układ ekranów wybrał wykonawca.
- **2026-12-30, skaner (prośby Pawła po teście w grze).** Kolor kontaktu mówi o rodzaju: wrogi large grid czerwony, small grid pomarańczowy, wroga postać różowa. Jasność mówi, kto go śledzi: pełna = wieżyczka albo czujnik w ostatnich 2 s (`TurretFresh`), ciemniejsza = tylko promień kamery w ostatnich 5 s (`ContactStale`), najciemniejsza = nikt; po `ContactKeep` kontakt znika. Zastępuje to wcześniejszy fiolet i blaknięcie. Własna załoga oraz postacie neutralne i sojusznicze nie są rysowane.
- **2026-12-30, wieżyczki.** Artyleria celuje także w small grid (potrzebne do wykrywania); zastępuje to wiersz artylerii w tabeli celów w sekcji 11.
