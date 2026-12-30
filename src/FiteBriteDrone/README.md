# FiteBriteDrone

Skrypt dużego jonowego statku bojowego `Fite Brite Drone_7` (large grid). Jeden blok programowalny.

**Stan:** przechodzi build, kompilator gry i 319 testów w symulatorze. **W grze jeszcze nie latał.** Zacznij od listy [Do sprawdzenia w grze](#do-sprawdzenia-w-grze).

Projekt: `docs/superpowers/specs/2026-12-30-fite-brite-drone-design.md`.

## Co robi

- **Dron** (nikogo nie ma): stoi w porcie bazy, sam wylatuje na wroga, walczy blokami AI z około 1,7-1,9 km, sam wraca i dokuje tyłem.
- **Asystent pilota:** Ty latasz i strzelasz. Skrypt daje ekrany, skaner, zasilanie, łącze laserowe i wzywa drona spawacza.

Tryb przełącza się sam. Pilot jest, gdy:

- ktoś siedzi w kokpicie, steruje wieżyczką albo Remote Control (w każdym stanie);
- czujnik widzi Ciebie albo gracza z frakcji, **a statek nic nie robi** (`W PORCIE` albo `STOI`, także gdy dryfuje). W drodze liczy się tylko ktoś za sterami.

Po 60 s bez nikogo (`PilotGoneSec`) statek znów jest dronem.

## Warhead - przeczytaj przed wgraniem

Skrypt uzbraja warhead tylko wtedy, gdy dron w locie przez 3 s nie może wrócić:

- nie ma sprawnego żyroskopu,
- albo skończył się prąd: baterie poniżej 5% (`DoomCharge`) albo ich nie ma, **i** żaden reaktor nie daje mocy, **i** żaden silnik wodorowy nie działa.

Dopóki reaktor daje moc albo działa choć jeden silnik wodorowy (także z `Ignore`), same puste baterie nie uruchomią autodestrukcji. Silnik ma własny zapas paliwa: działa jeszcze po opróżnieniu zbiorników, choć panel pisze już `NIEDOSTEPNY`.

**Brak ciągu w jedną stronę nie uruchamia autodestrukcji**, bez względu na `SelfDestruct`. Statek hamuje (w razie potrzeby obraca się silniejszą stroną), staje, pisze `brak ciagu w jedna strone, zabierz mnie` i wzywa drona spawacza. Gdy ciąg wróci, leci do domu. Jeśli w tym czasie straci też wszystkie żyroskopy, warhead działa jak zwykle.

Odliczanie trwa 5 s (`BoomSec`). **Warhead nie zostanie uzbrojony**, gdy:

- ktoś jest na pokładzie: fotel, kokpit, kriokomora, wieżyczka, Remote Control;
- czujnik widzi obok Ciebie albo gracza z frakcji;
- statek jest w porcie;
- jest bliżej niż 200 m od kadłuba bazy (`SafeM`, plus zapas na to, ile baza i dron mogły przelecieć);
- nie wie na pewno, gdzie jest baza (ostatnia odpowiedź starsza niż 2 s, także poza zasięgiem radia).

Obok bazy dron tylko czeka i pisze `..., zabierz mnie`.

**Uwaga na wylogowaną postać.** Gra pokazuje skryptowi fotel jako zajęty tylko, gdy gracz jest w grze. Czy czujnik widzi postać wylogowanego gracza, nie wiadomo. Jeśli zostawiasz postać na pokładzie, ustaw `SelfDestruct = false`.

Poza autodestrukcją skrypt co sekundę rozbraja warhead. Ręcznie go nie uzbroisz, dopóki skrypt działa.

## Wgranie

1. **Baza najpierw.** `python tools/pbmin.py src/TrafficControl/Program.cs`, wklej do PB bazy, Recompile. Potrzebujesz nowej wersji: ze starą po oddaniu łącza laserowego następny statek czeka do 120 s.
2. Ustaw antenie radiowej bazy **co najmniej 3000 m** (`LeashM`). Baza musi mieć wolny pełnowymiarowy port bez `Ignore` i `[SMALL]` w nazwie, z wolnym miejscem przed nim.
3. Zadokuj statek ręcznie w porcie bazy.
4. **Na pierwsze loty ustaw `SelfDestruct = false`** w CONFIG w `src/FiteBriteDrone/Program.cs`, zanim uruchomisz `pbmin`.
5. `python tools/pbmin.py src/FiteBriteDrone/Program.cs` - skrypt jest w schowku. Ma 94 621 znaków ze 100 000, które przyjmuje blok.
6. Wklej do bloku programowalnego statku i kliknij Recompile.

Potem ustaw ręcznie jedno: w bloku **AI Offensive** zaznacz działo artyleryjskie na liście broni wzorca "Stay at range". Tego skrypt nie umie.

- Oba PB (baza i statek) muszą mieć tego samego właściciela albo frakcję.
- Po dobudowaniu albo wymianie bloku kliknij Recompile albo podaj `odswiez`. Na zegarze skrypt nie szuka bloków.
- **Recompile nowego PB rób w porcie.** W przestrzeni statek zostaje w stanie `STOI` i atakuje widzianego wroga.
- **Recompile w locie:** zaczęta walka trwa dalej; `ODLATUJE`, `WRACA`, `DOKUJE` i `AUTODESTRUKCJA` zmieniają się w lot do domu. Z pilotem na pokładzie skrypt puszcza stery.

### Co ustawia Recompile

- Nazwy: przed każdą nazwą dopisuje wielkie litery i cyfry z nazwy grida (`Fite Brite Drone_7` -> `FBD7.`). Po zmianie nazwy grida podmienia stary przedrostek. Ukrywa bloki na HUD.
- AI Offensive: włączony, bez celów neutralnych, cel najbliższy, "Stay at range" 1700-1900 m, uniki. AI Flight: omijanie przeszkód.
- Czujnik: gracze (właściciel, sojusznicy, wrogowie), pełny zasięg. Kamery: raycast włączony, gdy jest ekran skanera.
- Warhead rozbrojony, żyroskopy 100%, beacon włączony na 1500 m (`BeaconRange`), connector bez wyrzucania i zbierania, autopilot Remote Control wyłączony.
- Gasi reflektory. Antenami radiowymi i światłami steruje dalej przez cały czas.

## Bloki

| Blok | Po co | W `Fite Brite Drone_7` |
|---|---|---|
| silniki jonowe i żyroskopy | lot i dokowanie | 22 i 2 |
| connector (na ogonie) | dokowanie | 1 |
| kokpit, Remote Control | pilot, orientacja statku | 1 i 1 |
| AI Flight, AI Offensive | wykrycie wroga i walka | po 1 |
| broń | walka | 1 działo artyleryjskie, 2 assault, 2 gatlingi, 4 wewnętrzne |
| antena radiowa | baza i dron spawacz | 2 |
| czujnik | czy jesteś obok | 1 |
| warhead | autodestrukcja | 1 |
| anteny laserowe (opcja) | łącze z bazą, cisza radiowa | 2 |
| baterie, reaktory | zasilanie | 4 i 2 |
| silnik wodorowy, generator O2/H2, zbiorniki | ostatnia rezerwa prądu | 1, 1, H2 i O2 |
| silnik rakietowy H2 (opcja) | dla pilota; dron go nie używa | 1 |
| przezroczysty LCD, kamery (opcja) | skaner | 1 i 5 |
| interior lights (opcja) | stan kolorem | 4 |
| projektor (opcja) | odbudowa zniszczonych bloków | 1 |

Bloku AI Defensive i beacona skrypt do niczego nie potrzebuje.

### Znaczniki w nazwach

| Znacznik | Działa na |
|---|---|
| `[Skaner]` | panel, który jest ekranem skanera. Bez niego skrypt dopisuje go do pierwszego przezroczystego LCD (tylko z `NameBlocks = true`) |
| `Ignore` | antena radiowa i laserowa, broń, światło, silnik wodorowy, generator, czujnik, kamera, wieżyczka jako źródło skanera, kokpit (ekrany), panel skanera, projektor, naprawa bloku |

Żyroskop, silnik jonowy, bateria i connector z `Ignore` są używane normalnie (tylko dron spawacz ich nie naprawia). Nazwę z przedrostkiem dostaje każdy blok, także z `Ignore`.

### Linia `Brak: ...` na panelu PB

| Napis | Skutek |
|---|---|
| `Remote Control` | kierunki skrypt bierze z kokpitu; bez obu nie leci poprawnie |
| `connector` | nie zadokuje |
| `AI Offensive` | nie zobaczy wroga i sam nie wyleci |
| `AI Flight` | w walce nie będzie latał |
| `dziala` | nie wyleci do walki |
| `warhead` | nie ma autodestrukcji |
| `antena` | nie słyszy bazy, nie dokuje |
| `sensor` | **nie widzi, że stoisz obok.** Może wylecieć albo uzbroić warhead przy Tobie |

`Wlacz recznie AI Behavior w blokach AI`: gra nie dała przełączyć tego ze skryptu. `blok AI Offensive: ustaw recznie (...)`: nie dała ustawić wzorca.

## Komendy

Argument bloku programowalnego. Wielkość liter i polskie znaki nie mają znaczenia.

| Argument | Co robi |
|---|---|
| `atak` | z portu: wylatuje, gdy jest gotowy, i walczy; bez wroga wraca po 3 min. W locie: oddaje stery blokom AI. Z pilotem za sterami: `Pilot na pokladzie` |
| `wroc` (`dock`) | leci do bazy i dokuje, także z Tobą na pokładzie |
| `stop` | puszcza stery i zatrzymuje; wyłącza samodzielny wylot do `atak` albo `auto` |
| `auto` | włącza samodzielny wylot |
| `laser` | oddaje łącze laserowe i trzyma je oddane; drugie `laser` prosi o nie znowu |
| `skaner` | wyłącza albo włącza skaner |
| `odswiez` | szuka bloków od nowa i ustawia je |

`stop` i `laser` zostają po Recompile. `skaner` po Recompile jest znów włączony. Nieznana komenda: `nie znam: ...`.

## Walka

- **Wylot sam:** AI Offensive widzi wroga przez 3 s, bateria 60%, jest amunicja do dużych dział, napęd cały. W porcie nikt nie siedzi i czujnik nikogo nie widzi.
- **Pod ostrzałem w porcie** (uszkodzenie w ostatnich 60 s) wystarczy bateria 30%.
- **Zgoda bazy:** czeka 10 s, potem wylatuje bez niej.
- Latają i strzelają bloki AI. Wieżyczki są włączone zawsze, działo stałe tylko w walce i u pilota.
- **W przestrzeni** (`STOI`) też atakuje widzianego wroga, przy baterii od 30%.

Wraca, gdy:

- bateria spadnie poniżej 30%;
- zabraknie amunicji dużych dział albo działa są zniszczone;
- ubędzie sprawnych silników albo żyroskopów;
- przez 45 s nie ma wroga (po `atak` bez wroga: 180 s);
- odleci dalej niż 3000 m od bazy (`za daleko od bazy`).

Smycz działa tylko, gdy baza odpowiada. Walkę zaczętą już poza nią toczy tam, a smycz wraca, gdy raz wejdzie do środka.

Amunicji skrypt nie zamawia ani nie przenosi. Bronie dociągają ją z bazy przenośnikami przez connector.

## Powrót i dokowanie

1. Leci do bazy do 100 m/s, dziobem do przodu, omijając ją.
2. Bez odpowiedzi bazy leci w zapamiętane miejsce (`wracam w zasieg bazy`).
3. Około 15 s lotu przed portem obraca się connectorem do portu.
4. Staje na osi portu i czeka na zgodę (`czekam na zgode bazy`).
5. Wsuwa się tyłem, z kontaktem około 0,2 m/s, i zapina.

Gdy w drodze albo w walce straci ciąg w jedną stronę, nie wraca i nie wybucha: staje i czeka na ratunek (panel: `CZEKA NA RATUNEK`).

Po 5 nieudanych podejściach pisze `nie moge zadokowac, zabierz mnie` i czeka obok.

W porcie: silniki jonowe i żyroskopy wyłączone, baterie się ładują. Po ręcznym odpięciu skrypt włącza je sam. Statek nie odlatuje, dopóki nie zobaczy wroga (jako dron, stan `STOI`).

**Ręczne dokowanie do dowolnego connectora** (także cudzego statku) działa tak samo: silniki jonowe i żyroskopy gasną, baterie idą na `Recharge`, łącze laserowe wraca do bazy. Jeśli port nie daje prądu, statek żyje tylko z reaktorów.

Położenie bazy skrypt zapisuje w Custom Data PB jako `Baza=x;y;z;promień`. Możesz tę linię wpisać ręcznie. Protokół portów: [docs/dock-protocol.md](../../docs/dock-protocol.md).

## Tryb pilota

- Skrypt puszcza stery, wyłącza bloki AI, włącza tłumiki i czeka. Sam statkiem nie rusza i nie uzbraja warheada.
- Działo stałe włącza raz, w chwili przejęcia. Potem należy do Ciebie. Dzieje się to też w porcie, gdy tylko podejdziesz.
- **Silnik rakietowy H2 włącz sam.** Dron go wyłącza, a przy przejęciu skrypt go nie włącza.
- W korytarzu portu statek najpierw kończy dokowanie (albo się wycofuje), dopiero potem jest Twój.
- `wroc` z Tobą na pokładzie: autopilot leci do doku, ruch sterami go nie przerywa. Przerywa `stop`. Silniki mają wtedy Override 0,1%, żeby klawisze i tłumiki nie walczyły ze skryptem.

Jeśli wysiądziesz w czasie takiego lotu, statek leci dalej i pusta bateria nie uruchomi wtedy autodestrukcji.

**Zostawiony w przestrzeni** po 60 s jest dronem w `STOI`: sam do bazy nie wraca. Podaj `wroc`.

Czujnik widzi też graczy z frakcji. Ktoś z frakcji obok portu wstrzymuje samodzielny wylot. `atak` wylatuje mimo to.

## Zasilanie

Silnik wodorowy to ostatnia rezerwa.

| Warunek | Silnik wodorowy |
|---|---|
| w porcie | wyłączony |
| baterie powyżej 40% | wyłączony |
| baterie poniżej 20% i reaktory dają maksimum albo żaden nie działa | włączony |
| pomiędzy | zostaje jak był |

| Blok | Kiedy |
|---|---|
| generator O2/H2 | pracuje, gdy zbiornik H2 jest poniżej 90% i jest lód (od 1 kg); w porcie także bez lodu, żeby go dociągnąć |
| baterie | w porcie `Recharge`, poza nim `Auto` |

- `BRAK ZASILANIA: silnik H2 niedostepny`: silnik jest potrzebny, a nie ma sprawnego albo brak wodoru i lodu.
- Skrypt przełącza silnik i generator także po Twojej ręcznej zmianie. `Ignore` w nazwie je zwalnia.
- Tlenu skrypt nie pilnuje: przy pełnym H2 generator stoi, choćby tlenu było mało.

## Naprawy dronem spawaczem

Uszkodzony, stojący statek sam wzywa drona (`src/WelderDrone`). Nie trzeba komendy.

- Dron musi być na dyżurze (komenda `start`), a statek najdalej 10 km od jego bazy i nie tuż przy niej. Radio statku (3500 m) musi sięgać tej bazy.
- Statek milczy: w walce, w locie, z uzbrojonym warheadem i przez 60 s po Recompile.
- W porcie bazy z TrafficControl statek naprawia sama baza, a na wezwanie dron odpowiada odmową.
- Silnik spawany od strony dyszy skrypt na ten czas wyłącza (poza silnikami z `Ignore`: te się palą obok drona).
- Uszkodzonego pancerza gra skryptom nie pokazuje.

Odbudowa zniszczonych bloków (opcja):

1. Zapisz blueprint sprawnego statku i wczytaj go do projektora.
2. `python tools/bplist.py "<nazwa blueprintu>"`.
3. Wklej schowek do Custom Data PB statku i kliknij Recompile.
4. W terminalu PB odczytaj `instr.`: musi być wyraźnie poniżej 50 000 i bez błędu `Script Too Complex`.

Protokół: [docs/net-protocol.md](../../docs/net-protocol.md).

## Łącze laserowe i cisza radiowa

- Statek trzyma **dwa łącza** naraz (po jednym na antenę), ale tylko gdy obie anteny statku i obie anteny bazy są od siebie co najmniej 12 m (`LaserApart`). Bliżej: jedno łącze. Pierwsze umawiają się radiem, więc baza musi go raz usłyszeć.
- Zasięg anten laserowych ustawia skrypt: odległość do bazy z zapasem.
- Przy łączu z odpowiadającą bazą, po 3 s, anteny radiowe schodzą na 200 m (`Radio: cisza (laser)`). Bez łącza mają 3500 m od razu.
- Baza trzyma jeden statek. Po zadokowaniu i na komendę `laser` statek oddaje łącze (`LASER: zwolniony`). **W porcie radio ma więc 3500 m.**
- Wrogów widzianych przez wieżyczki i czujnik statek zgłasza bazie.

Radio wraca też na 3500 m, gdy:

- w locie port nie odpowiada przez 10 s (tak zostaje do postoju);
- dron spawacz nie odpowiada przez 10 s, także gdy po prostu żadnego nie ma w zasięgu;
- zaczyna się autodestrukcja (od razu);
- laser jest połączony, a baza milczy (na 120 s).

Oddanie łącza rozłącza **wszystkie** anteny laserowe statku, także spiętą ręcznie z inną stacją. Antenę z `Ignore` skrypt zostawia. Antena odcięta i przyspawana z powrotem wymaga `odswiez`.

Protokół: [docs/laser-protocol.md](../../docs/laser-protocol.md).

## Skaner

- Na przezroczystym LCD przed kokpitem: dysk widziany z góry i z tyłu, statek w środku.
- Rysuje tylko w trybie pilota, co 0,5 s.
- Kontakty daje wieżyczka albo czujnik. Kamery śledzą je dalej, same nikogo nie znajdą.
- Kolory i jasność jak w [LargeFighter](../LargeFighter/README.md#skaner). Komendy `cel` tu nie ma.

## Ekrany

Trzy ekrany kokpitu, tylko w trybie pilota:

| Ekran (nr) | Co pokazuje |
|---|---|
| środek na górze (0) | tytuł `PILOT: stan` (czerwony, gdy skaner ma wroga); prędkość; droga hamowania albo `NIEMOZLIWE`; najbliższy wróg i liczba kontaktów; amunicja dużych dział |
| lewy górny (1) | `ENERGIA`: baterie z paskiem, reaktory (`wl` dają moc, `czeka` sprawne bez obciążenia, `wyl` żaden nie działa, `-` nie ma), uran, silnik wodorowy `wyl`/`PRACUJE`/`NIEDOSTEPNY` |
| prawy górny (2) | tytuł `ZADOKOWANY`, `PORT: N m` albo `PORT: -`; kafelki: H2, O2, lód, uszkodzone bloki, dron (`-`, `wzywa`, `leci`, `spawa`), laser (`laser`, `brak`, `wolny`) |

- Kolory: zielony dobrze, żółty uważaj, czerwony źle. H2 i O2 czerwone poniżej 25%, uran poniżej 1 kg, amunicja poniżej 5 sztuk (żółte poniżej dwa razy tyle). Bateria czerwona poniżej 30%.
- Z pilotem za sterami co sekundę rysuje się jeden ekran, więc każdy odświeża się co około 3 s. Gdy stoisz obok: co 30 s.
- Gdy pilot odejdzie, każdy ekran rysuje się jeszcze raz z samym napisem `DRON`. W trybie drona nic więcej się nie rysuje.

### Panel bloku programowalnego

Ma wszystko tekstem, odświeżany co sekundę:

- `DRON OBRONNY:` albo `PILOT:` i stan (`STOI`, `W PORCIE`, `ODLATUJE`, `WALCZY`, `WRACA`, `DOKUJE`, `CZEKA NA RATUNEK`, `AUTODESTRUKCJA`);
- powód powrotu i ostatni komunikat;
- bateria, amunicja, silnik H2, wróg, port, laser, radio;
- `Podejscie:` w czasie dokowania, `Brak:`, uszkodzone bloki, naprawa.

Czas przebiegu i `instr.` widać w opisie bloku w terminalu.

## Światła

Wszystkie interior lights pokazują jeden stan, pierwszy od góry, który trwa:

| Stan | Kolor | Miganie |
|---|---|---|
| autodestrukcja; dron, który nie może wrócić, także czekający na ratunek | pomarańczowy | szybkie (co 0,5 s) |
| walka; pilot, a wieżyczki albo czujnik widzą wroga | czerwony | szybkie (co 0,5 s) |
| dron spawacz leci albo spawa | niebieski | stałe |
| uszkodzone bloki | pomarańczowy | wolne (co 1,5 s) |
| ostrzeżenie: w porcie niegotowy, powrót z powodu, komunikat na panelu | żółty | wolne (co 1,5 s) |
| pilot: silnik wodorowy niedostępny, brak amunicji dużych dział albo statek nie może wrócić | żółty | wolne (co 1,5 s) |
| pilot, spokój | biały | stałe (w locie co 3 s) |
| dron, w porządku | zielony | stałe (w locie co 3 s) |

Z pilotem "nie może wrócić" nigdy nie świeci na pomarańczowo.

Światło z `Ignore` w nazwie zostaje w spokoju. `StatusLights = false` zostawia wszystkie.

## Ustawienia

Bloki CONFIG są na początku wklejonego skryptu i kolejno dalej przy modułach. Zmieniasz je w PB i klikasz Recompile. Zmianę w plikach repo trzeba przepuścić przez `pbmin` i wkleić od nowa.

### Walka

| Stała | Domyślnie | Co to |
|---|---|---|
| `AutoLaunch` | `true` | sam wylatuje na wroga |
| `LaunchSec`, `ConsentSec` | 3, 10 s | ile widzieć wroga; ile czekać na zgodę bazy |
| `CalmSec`, `AttackSec` | 45, 180 s | spokój przed powrotem; to samo po `atak` |
| `FightMin`, `FightMax` | 1700, 1900 m | dystans walki (API nie podaje zasięgu artylerii) |
| `LeashM` | 3000 m | najdalej od bazy |
| `ReadyCharge`, `HitSec` | 0,60, 60 s | bateria do wylotu; czas po trafieniu z niższym progiem |
| `RadarNeedsMove` | `false` | `true`, gdy w porcie AI Offensive nic nie widzi bez AI Flight |

### Powrót i dokowanie

| Stała | Domyślnie | Co to |
|---|---|---|
| `HomeCharge`, `DoomCharge` | 0,30, 0,05 | bateria: powrót; nie da się wrócić |
| `Cruise`, `CorridorSpeed`, `TouchSpeed` | 100, 4, 0,2 m/s | prędkość w drodze, przed portem, przy styku |
| `TurnSec` | 15 s | kiedy obrócić się tyłem |
| `Clearance`, `PastFace` | 10, 1,5 m | odstęp od bazy; szukanie magnesu za czołem portu |
| `MaxTries`, `MaxPush` | 5, 0,9 | liczba podejść; używana część ciągu |
| `AttitudeSign` | -1 | zmień, jeśli statek obraca się w złą stronę |

### Pilot, zasilanie, autodestrukcja

| Stała | Domyślnie | Co to |
|---|---|---|
| `PilotGoneSec` | 60 s | po ilu znów dron |
| `SensorSetup` | `true` | skrypt ustawia czujnik |
| `EngOnPct`, `EngOffPct` | 0,20, 0,40 | silnik wodorowy |
| `H2Fill`, `IceMin` | 0,90, 1 kg | generator |
| `SelfDestruct`, `SafeM`, `BoomSec` | `true`, 200 m, 5 s | warhead |

### Radio, laser, naprawy, nazwy

| Stała | Domyślnie | Co to |
|---|---|---|
| `Stealth` | `true` | cisza radiowa przy laserze |
| `RadioRange`, `QuietRange` | 3500, 200 m | radio bez łącza i z łączem |
| `QuietAfter`, `QuietGiveUp` | 3, 10 s | kiedy ściszyć; kiedy zrezygnować |
| `BeaconRange` | 1500 | zasięg beacona w metrach, ustawiany przy Recompile; 0 wyłącza beacon. W tym zasięgu statek widzi każdy, także wróg |
| `LaserTwo`, `LaserMax` | `true`, 0 | drugie łącze; limit zasięgu lasera (0: bez) |
| `LaserLose` | 120 s | po jakim milczeniu inna baza może odpowiedzieć |
| `RepairAsk`, `Rebuild` | `true` | wzywanie drona; odbudowa |
| `NameBlocks`, `NamePrefix` | `true`, `""` | nazwy bloków; pusty przedrostek: z nazwy grida |

`DockRadioRange` i `HelpRange` są w skrypcie, ale tu **nic nie robią**: zasięg anten ustawia `RadioRange` i `QuietRange`.

### Skaner, ekrany, światła

| Stała | Domyślnie | Co to |
|---|---|---|
| `ContactKeep` | 20 s | jak długo trzyma niewidziany kontakt |
| `ScanRanges` | 1, 2, 5, 10 km | skale dysku |
| `ScannerMirror` | `false` | zamienia lewo z prawym |
| `CockpitScreens`, `StatusLights` | `true` | ekrany, światła |
| `ScrFlight`, `ScrEnergy`, `ScrGas` | 0, 1, 2 | numer ekranu kokpitu, -1: nie ruszać |
| `SlowSec` | 30 s | odświeżanie, gdy stoisz obok |
| `LowGas`, `LowUran`, `LowShots` | 0,25, 1 kg, 5 | progi czerwonego |

## Do sprawdzenia w grze

Kolejność: od tego, co sprawdzić najpierw. Na czas pierwszych prób ustaw `SelfDestruct = false`.

### Najpierw

- **`instr.` i czas (ms)** w terminalu PB, z listą bloków w Custom Data: w porcie, w trybie pilota i podczas dokowania. `instr.` musi być wyraźnie poniżej 50 000.
- **Zanim włączysz `SelfDestruct`:** zajęty fotel pasażera i kriokomora liczą się jako obecność (gracz online), a czujnik widzi osobę w każdym miejscu kadłuba.

### W porcie, zaraz po Recompile

1. Nie ma błędu, bloki mają przedrostek `FBD7.`, na panelu nie ma `Brak:` ani `ustaw recznie` / `Wlacz recznie AI Behavior`.
2. Statek po Recompile stoi w `W PORCIE`, baterie się ładują.
3. Ikonki widać i są czytelne; ekrany 0, 1, 2 to środek i dwa górne.
4. Skaner: obraz nie jest odbity (inaczej `ScannerMirror = true`), dysk czytelny z fotela.
5. Czujnik widzi Cię obok i w każdym miejscu kadłuba: panel pisze `PILOT:`. Działo stałe włącza się, ale nie strzela.

### Pierwszy lot i dokowanie (z Tobą w kokpicie)

6. Odepnij ręcznie, odleć, podaj `wroc`. Statek obraca się w dobrą stronę (`AttitudeSign`).
7. **Dysze 6 głównych silników celują w port** przy hamowaniu tyłem. Po pierwszym dokowaniu obejrzyj blok portu.
8. Connector łapie, kontakt jest miękki, 2 żyroskopy nadążają.
9. Droga hamowania z ekranu zgadza się z prawdziwą.
10. Override 0,1%: klawisze i tłumiki nie przeszkadzają autopilotowi.

### Laser i radio

11. Łącze wstaje przy bazie, `lacze 1/2` albo `2/2`; radio schodzi na 200 m i gra przyjmuje tę wartość.
12. Po zadokowaniu akcja `Idle` **naprawdę zrywa łącze** po obu stronach, a baza od razu bierze następny statek.
13. **Dokowanie przez sam laser** (statek poza 200 m od anteny radiowej bazy): port odpowiada i daje zgodę.
14. **Wezwanie drona spawacza przez sam laser** dochodzi. Niesprawdzone są też naprawy w tym układzie.
15. Antena bazy sięga co najmniej na smycz: z 3 km statek dalej ją słyszy.

### Dron i walka

16. AI Offensive widzi wroga w porcie przy wyłączonym AI Flight (inaczej `RadarNeedsMove = true`).
17. Artyleria jest na liście broni i strzela z 1,7-1,9 km; po walce statek sam wraca.
18. Silnik wodorowy rusza pod obciążeniem przy baterii poniżej 20%.
19. Reaktor bez uranu jest dla gry niesprawny (inaczej silnik H2 nie ruszy w porę).
20. Generator dociąga lód z bazy przez connector.

### Na końcu

21. Czujnik widzi postać w fotelu albo kriokomorze po wylogowaniu gracza.
22. Autodestrukcja: tylko z daleka od wszystkiego i dopiero, gdy reszta działa. Potem włącz `SelfDestruct = true`.

## Znane ograniczenia

- Skrypt liczy lot jak w przestrzeni. W grawitacji nie był sprawdzany.
- Jedna baza, jeden statek na laserze. Drugi czeka na swoją kolej.
- Nie ma patrolu, wzywania innych dronów bojowych ani zamawiania amunicji.
- Kto stoi poza zasięgiem czujnika, przy zepsutym czujniku albo jako wylogowana postać, jest dla skryptu nieobecny.
- Każda zmiana stanu i Recompile poza portem włącza wszystkie silniki jonowe, także wyłączony przez Ciebie.
- Droga hamowania na ekranie nie liczy silnika wodorowego: prawdziwa jest krótsza.
- `ODLATUJE` nie ma limitu czasu.
- Po Recompile w czasie wylotu z portu, z pilotem w fotelu, connector może zostać wyłączony. Włącz go ręcznie albo podaj `wroc`.
- Smycz nie działa, gdy baza odpowiada, że nie ma wolnego portu.
- Blok sterowania wieżyczkami (Custom Turret Controller) nie liczy się jako obecność.
- Brak ciągu w jedną stronę znaczy "nie może wrócić": statek czeka na ratunek, bez detonacji. Zostaje tam, gdzie stanął, także obok wroga. Dron spawacz przyleci tylko, gdy jest w zasięgu.
- Gdy pilot dopiero co odszedł, skrypt pyta czujnik w każdym przebiegu, aż minie `PilotGoneSec`.
- Czujnik widzi też sojuszniczą bazę obok: może trafić na skaner i dostawać promienie kamer.
