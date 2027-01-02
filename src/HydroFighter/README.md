# HydroFighter

Skrypt pomocnika pilota dla wodorowego statku bojowego `HydroFighterS` (large grid, sprawdzony na wersjach `_2`, `_5` i `_7`). Jeden blok programowalny. Ty latasz i strzelasz, skrypt robi resztę. Zrobiony z [JumpFighter](../JumpFighter/README.md).

**Stan:** przechodzi build, kompilator gry i testy w symulatorze. **W grze jeszcze nie latał.** Zacznij od [Do sprawdzenia w grze](#do-sprawdzenia-w-grze).

## Wgranie

1. `python tools/pbmin.py src/HydroFighter/Program.cs` - skrypt jest w schowku.
2. Zadokuj statek ręcznie w porcie bazy (skrypt zapamięta, gdzie ona jest).
3. Wklej do bloku programowalnego, Recompile. Bloki nazwą i ustawią się same.
4. Dodaj na pasek fotela PB z argumentami `dok` i `stop`.

Baza potrzebuje `TrafficControl` w swoim PB, tego samego właściciela albo frakcji i anteny radiowej na co najmniej 3500 m.

## Komendy

| Komenda | Co robi |
|---|---|
| `dok` (też `wroc`) | leci do wolnego portu bazy i dokuje tylnym connectorem |
| `stop` | oddaje stery od razu |
| `drony` | 3 razy wzywa drony bojowe |
| `ucieczka` | włącza / wyłącza ucieczkę pod nieobecność |
| `laser` | zwalnia łącze laserowe / pozwala na nie znowu |
| `skaner` | włącza / wyłącza obraz skanera |
| `filtr` | skaner pokazuje: wszyscy -> wrogowie -> neutralni -> wszyscy |
| `namierz` | przednia kamera szuka statku prosto przed dziobem, do 4 km, także neutralnego, i robi z niego wybrany cel; gdy nic nie ma, zwalnia poprzedni |
| `salwa` | 4 wieżyczki artylerii strzelają razem w wybrany cel (biały pierścień), z wyprzedzeniem |
| `odswiez` | szuka bloków od nowa, nazywa je i ustawia. Podaj po przebudowie |

## Inaczej niż w JumpFighter

**Lód to paliwo.** Dwie skrzynie dostają w Custom Data `Lod=1` i `Lod kg=150000`. Najpierw te, w których lodu jest najwięcej.
- W porcie skrypt dopełnia je z bazy. W locie generatory O2/H2 biorą z nich lód same.
- Dwie pełne skrzynie dają około 6 mln L wodoru, trzecią część pojemności zbiorników.
- Lodu i sztabek uranu skrypt **nigdy** nie oddaje bazie jako łupu, z żadnej skrzyni. Chcesz się pozbyć nadmiaru uranu: przenieś go ręcznie.

**Skaner na LCD.** Skrypt sam bierze LCD na skaner: najpierw przezroczysty, potem zwykły, i wpisuje mu `Skaner=1`. Panel na coś innego: wpisz mu `Skaner=0`. Gdy LCD nie ma albo nie działa (wyłączony, bez prądu, zniszczony), skaner jest na górnym środkowym ekranie fotela, dopóki LCD nie wróci. Lot jest na dolnym lewym, energia na lewym górnym, gaz na prawym górnym (`ScrScan`, `ScrFlight`, `ScrEnergy`, `ScrGas`). LCD dostawiony później: podaj `odswiez`. Wybór jest trwały: żeby przenieść skaner na inny panel, zmień na starym `Skaner=1` na `Skaner=0` i podaj `odswiez`.

**Pamięć skanera.** Skaner pamięta 10 statków i stacji (`ScanKept`). Cel bez żadnego sygnału przez 10 minut znika (`ForgetMin`). Każde wykrycie przenosi cel na początek kolejki, nowy wypycha ten, o którym najdłużej nie było sygnału.
- **Źródła:** wieżyczki, Custom Turret Controller (od `_7`), czujnik, kamery, radio (`WIDZE` od innych skanerów frakcji) i wezwania dronów (`PaoloDrone.foe`). AI Defensive podaje tylko numer celu, więc przesuwa w kolejce cel już znany.
- **Kolory:** czerwony = duży wróg, pomarańczowy = mały, różowy = osoba, biały = neutralny, zielony = swój. Im ciemniejszy, tym dawniej widziany. Wrogie osoby stoją w tej samej kolejce.
- **Wezwanie** to czerwony punkt w podanym miejscu. Znika, gdy ktoś zobaczy prawdziwy cel do 500 m od niego.
- **Statek sam też nadaje** co 10 s (`TellSec`) swoje położenie i to, co widzi (nie to, co usłyszał). Usłyszany wróg nie uruchamia ucieczki.
- **Kamery:** cel zgubiony albo tylko usłyszany dostaje promień raz na 10 s, a nie co sekundę, żeby pełna kolejka nie obciążała serwera.

**Skala skanera.** Ustawia ją cel wybrany przez `namierz`. Bez niego najbliższy wróg, a gdy wrogów nie ma, najbliższy statek. Skala schodzi do 250 m, dalsze cele stoją na brzegu tarczy. Wybrany cel zwalnia `namierz` w pustą przestrzeń, zakończona salwa albo 20 s bez widoczności.

**Custom Turret Controller jako radar.** Wystarczy rotor albo zawias z kamerą, bez działka. Włącz w nim AI, zasięg 800 m i rodzaje celów, także neutralne i przyjazne. Podaje skanerowi jeden cel: najbliższy. Gdy nie ma celu, kieruje kamerę na kontakt ze skanera: wybrany przez `namierz`, inaczej najbliższy, którego nie śledzą działka (swoje statki na końcu). Promienie tej kamery pomagają go śledzić. Cel kontrolera ma na skanerze biały pierścień. AI kontrolera jest włączone prawie cały czas, żeby sam szukał nowych celów. Skrypt wyłącza je tylko na czas obrotu kamery, gdy odjedzie od celu o ponad 25 stopni. W porcie AI jest włączone. Układ jak w `_7`: rotor na kadłubie, na nim zawias, na zawiasie kamera. Cele poniżej rotora śledzą stałe kamery. `Ignore=1` w Custom Data wyłącza go jako źródło. Kontroler dostawiony później: podaj `odswiez`.

**Salwa.** `salwa` strzela samą artylerią w cel z białym pierścieniem. Dolicza prędkość celu, prędkość statku i 500 m/s pocisku (`ShellSpeed`, z plików gry). Czeka, aż wszystkie wieżyczki artylerii wycelują, najwyżej 4 s, potem strzela 1,5 s (po 2 pociski z każdej) i oddaje wieżyczki grze.
- Nie strzela do swoich, powyżej 2 km (`ShellFar`), do celu niewidzianego od 3 s, z portu ani do tyłu, nad własnym kadłubem. Panel mówi dlaczego.
- W neutralny cel strzela: to Twoja decyzja.
- Nie przewiduje skrętów ani hamowania celu. Na 1500 m pocisk leci 3 s.
- Przeładowanie trwa 12 s i skrypt go nie widzi.

**Namiar z fotela.** Skrypt nie może odczytać celu namierzonego w fotelu. Obejście: daj na pasek fotela grupę wieżyczek z akcją `Focus Locked Target`. Po namierzeniu naciśnij ją: wieżyczki biorą ten cel, a skaner widzi go przez nie. Sprawdzone w kodzie gry, nie w locie.

**Miejsce doku.** W porcie skrypt zapisuje w Custom Data PB linię `Dok=x;y;z`. W locie skaner pokazuje je niebieskim rombem `DOK ... m`, ekran gazu też podaje odległość. Bez tej linii skaner pokazuje środek bazy z linii `Baza=`. To ostatnie znane miejsce: gdy baza odleci, punkt zostaje.

**AI Offensive.** Skrypt wyłącza w nim AI Behavior przy starcie, na `odswiez` i przed każdą ucieczką. Inaczej blok ciągnąłby statek na wroga tym samym AI Move, którym statek ma uciekać. Z pilotem na pokładzie możesz włączyć go ręcznie. `Ignore=1` w jego Custom Data: skrypt go nie rusza.

**Dokowanie.** Leci na wodorze i jonach razem, bo w górę i w dół są same silniki wodorowe. Na ostatnim odcinku silniki, których płomień patrzy w port, to tylko 2 jonowe, wodorowe są tam wyłączone. Gdy jonowe stracisz, skrypt włącza wodorowe z powrotem. Poniżej 5% wodoru odmawia: `za malo wodoru`.

**Obciążenie serwera.** Skrypt mierzy swój czas i przy średniej powyżej 0,15 ms na tick (`CpuMs`) opuszcza część cykli. Serwer pozwala na 0,3 ms. W korytarzu portu nie opuszcza żadnego, a odpięcie i zajęcie fotela widzi od razu. Zmiana bez wklejania skryptu: linia `CpuTick=0.2` w Custom Data PB i Recompile.

Stare znaczniki w nazwach (`[Ammo]`, `[Skaner]`...) tu nie działają, tylko linie w Custom Data.

## Tak samo jak w JumpFighter

Szczegóły są w jego [README](../JumpFighter/README.md):

- **Ucieczka:** 10 s bez nikogo na pokładzie i widać wroga = AI Defensive ucieka na 2500 m. Siadasz i stery są Twoje.
- **Neutralni, którzy strzelają:** po serii trafień bez widocznego wroga wieżyczki biorą neutralnych, do 60 s po ostatnim trafieniu.
- **Drony:** drony bojowe wzywane co 5 s, dopóki widać wroga. Dron spawacz po 60 s spokoju.
- **Port:** uran do 100 kg na reaktor, lód, amunicja do działek i skrzyń, części do naprawy (3 skrzynie), łup do bazy. Ilości zmieniasz liniami w Custom Data bloków.
- **Reszta:** radio i laser, log wrogów w Custom Data fotela, silnik wodorowy poniżej 20% baterii, drzwi zamykane co 10 s, światła statusu, `Ignore=1`.

## Uwaga przy odlocie

Connector patrzy w tył, między dysze. Po odpięciu nie dawaj od razu pełnego ciągu do przodu, bo płomień sięgnie portu. Odsuń się powoli na około 10 m.

## Do sprawdzenia w grze

1. Po Recompile: w panelu PB nie ma linii "ustaw recznie" ani "Brak:". W AI Offensive przełącznik AI Behavior jest wyłączony.
2. Usiądź: na dolnym lewym ekranie widać prędkość. Tarcza skanera jest na LCD, a górny środkowy ekran fotela jest pusty (`_5`). Na statku bez LCD (`_2`) tarcza jest na górnym środkowym.
3. W porcie przez około 3 minuty: lód i uran zostają na statku, w działkach są magazynki.
4. Po odlocie z portu: na skanerze niebieski romb `DOK` z odległością, w Custom Data PB linia `Dok=`.
5. `dok` z około 500 m w pustej przestrzeni, z ręką na `stop`.
6. Wysiądź obok statku, poczekaj 15 s (panel: `Ucieczka: gotowa`), wsiądź. AI Move musi zgasnąć.
7. W terminalu PB na dole linia `CPU ... ms na tick`: przy locie i w walce poniżej 0,3.

## Testy

- `tests/HydroFighterSim/run.sh`: to, co jest inne, na blokach z blueprintów `_2` (`blocks.txt`, bez LCD) i `_5` (`blocks5.txt`, z LCD).
- `tests/JumpFighterSim/run.sh src/HydroFighter/Program.cs`: to, co wspólne. 11 testów musi tam nie przejść: sprawdzają stare znaczniki w nazwach i stare wersje ustawień (8), pełny zapas lodu w bazie, która ma go za mało (2), i lot na środkowym ekranie (1).
