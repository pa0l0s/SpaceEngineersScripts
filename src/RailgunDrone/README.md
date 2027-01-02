# RailgunDrone

Skrypt dużego wodorowego statku z dwoma railgunami (`RailgunDroneP`, large grid, sprawdzony na blokach z `_4`). Jeden blok programowalny. Statek broni bazy sam albo lata z pilotem. Zrobiony z [FiteBriteDrone](../FiteBriteDrone/README.md).

**Stan:** przechodzi build, kompilator gry i testy w symulatorze. **W grze jeszcze nie latał.** Zacznij od [Do sprawdzenia w grze](#do-sprawdzenia-w-grze).

## Wgranie

**Blueprint `_4` nie ma anteny radiowej.** Dołóż ją: bez niej nie ma dokowania przez TrafficControl, drona spawacza ani wspólnego skanera. Zostaje powrót do portu z pamięci.

1. W bazie działa [TrafficControl](../TrafficControl/README.md), a jej antena radiowa ma co najmniej 4500 m (`LeashM`).
2. Zadokuj statek ręcznie w porcie bazy. Skrypt zapisze w Custom Data PB linie `Baza=` i `Dok=`.
3. `python tools/pbmin.py src/RailgunDrone/Program.cs` - skrypt jest w schowku. Wklej do PB statku, Recompile.
4. **Jedyna rzecz ręczna:** otwórz AI Offensive i sprawdź, czy oba railguny są na liście wybranej broni. W `_4` są. Gra nie daje skryptowi dostępu do tej listy, więc po wymianie railguna albo bloku AI dodaj je sam.
5. Na pasek kokpitu daj PB z argumentami `stop`, `auto`, `wroc` oraz railguny. Paska skrypt też nie może ustawić.

Po przebudowie statku: Recompile albo komenda `odswiez`. Dołożone silniki, żyroskopy i zbiorniki skrypt sam nazwie i zacznie używać.

## Tryby i komendy

| Komenda | Co robi |
|---|---|
| `stop` | **pilot:** od razu puszcza stery, wyłącza AI Offensive i AI Flight |
| `auto` | **dron:** oddaje statek skryptowi |
| `atak` | wylatuje i walczy; bez wroga wraca po 3 minutach |
| `wroc` (też `dock`) | leci do bazy i dokuje |
| `odswiez` | szuka bloków od nowa, nazywa je i ustawia |
| `skaner` | obraz skanera: wyłącz / włącz |

**Samo siadanie w fotelu niczego nie przełącza: najpierw `stop`.** 180 s po wyjściu z fotela statek sam wraca do trybu drona.

## Co ustawia start skryptu

| Blok | Ustawienie | Stała w CONFIG |
|---|---|---|
| wszystkie | nazwa `RDP.co strona numer`, np. `RDP.Railgun 1`, `RDP.Thruster H2 Front 2`; ukryte na HUD | `NameBlocks`, `NamePrefix` |
| AI Offensive | krąg 1700 m, dziób według broni, szukanie co 5 s, cel najbliższy, bez neutralnych | `OrbitM`, `SearchSec` |
| AI Flight | 100 m/s, omijanie przeszkód; włącza się w walce, gdy kamera nie widzi celu | `FightSpeed` |
| AI Defensive | zachowanie wyłączone, ucieczka `Never` | |
| beacon | wyłączony | `BeaconRange` |
| antena radiowa | 5000 m, nadaje (bez niej nie ma dokowania) | `RadioRange` |
| reaktory | razem 200 kg uranu, linia `Uran=50` w każdym z czterech | `UranAll` |
| skrzynia na amunicję | `Ammo=1`, 150 pocisków railguna, 200 magazynków gatlinga | `ShellDefault`, `AmmoDefault` |
| LCD | skaner (`Skaner=1`) | |
| żyroskopy, baterie, reaktory, connector, kamera | 100%, włączone, bez wyrzucania, raycast włączony | |

- Nazwę, która zaczyna się od `RDP.`, skrypt zostawia. Możesz więc nazwać blok po swojemu.
- Liczby w Custom Data są Twoje: skrypt dopisuje tylko brakujące linie. Zmiana w CONFIG nie zmieni linii, która już jest.
- `Ignore=1` w Custom Data: skrypt nie używa broni, świateł, anten, zapasów tego bloku. Dron spawacz patrzy tylko na nazwę, więc żeby nie naprawiał, wpisz `Ignore` w nazwie.
- Cel `Weapons` w AI Offensive zostaje tak, jak ustawiłeś: atakowane są tylko statki z działającą bronią.

**Akcje w blokach AI nie są już potrzebne.** Przełącza skrypt: wróg widoczny 3 s = atak, koniec walki = AI Flight wyłączony.

## Walka: orbita na pełnej prędkości

1. AI Offensive wykrywa wroga (do 2500 m), AI Flight leci do niego.
2. Kamera trafia go promieniem. AI Flight gaśnie, a statek prowadzi skrypt: krąg 1700 m, do 100 m/s, dziób stale na celu z poprawką na ruch.
3. Railguny strzelają na zmianę, co najmniej 30 s od siebie. Jeden ładuje się około 59 s. Strzał pada tylko wtedy, gdy promień kamery przed chwilą dosięgnął wroga: nikt nie stoi na linii.
4. Kamera nie widzi celu przez 4 s: wraca AI Flight, aż kamera znowu go złapie. Railguny są wtedy wyłączone, żeby AI nie strzeliło z obu naraz. Po 20 s bez kamery (`BlindSec`) AI dostaje je z powrotem.

- **Dlaczego AI nie celuje, gdy skrypt leci:** przy włączonym AI Flight gra pomija ciąg ustawiony przez skrypt.
- **Skrypt nie widzi asteroid z boku.** Omijanie przeszkód ma tylko AI Flight. Dołóż po jednej kamerze patrzącej w lewo i w prawo: skrypt sprawdzi nimi 12 s lotu naprzód i przechyli krąg.
- Powrót do samego AI: `OwnOrbit = false` w CONFIG.

## Lampy w środku

Czerwone: wróg. Pomarańczowe: coś zepsute. Żółte: ostrzeżenie. Niebieskie: dron spawacz. Białe: leci pilot. Zielone: wszystko w porządku. Wyłącznik: `StatusLights`.

## Port z pamięci

Linia `Dok=` trzyma miejsce i kierunek portu, w którym statek ostatnio stał (Twojego albo frakcji). Gdy nie ma anteny albo baza milczy 30 s, statek wraca według niej: staje na osi portu, sprawdza kamerą, czy port jest i czy jest wolny, obraca się i dokuje. Działa tylko z bazą, która stoi w miejscu.

## Skaner

- Pokazuje każdy wykryty grid: wrogów, neutralnych (żółty) i swoich (zielony). Port to niebieski romb `DOK 850 m`.
- Pamięta 10 celów łącznie, gridów i wrogich postaci (`ScanKept`), bez limitu czasu. Każde wykrycie przenosi cel na początek kolejki, a nowy wypycha ten, o którym najdłużej nie było sygnału. Stary wpis jest ciemny. Przez minutę przesuwa się tak, jak cel ostatnio leciał, potem stoi: to przewidywane miejsce, nie pewne.
- Poza kolejką jest tylko przypuszczalne miejsce celu z AI.
- Źródła: wieżyczki, Custom Turret Controller, czujnik, kamery, AI Flight w walce i radio.
- **Kamery** wysyłają promień na 5 km w stożku 4 stopni przed dziobem (`PeekM`). Skieruj dziób na statek, a trafi na skaner, także neutralny.
- **Radio** (`Share.cs`): statki i bazy frakcji mówią sobie co 2 s, co widzą i gdzie są. Druga strona: [ShipScanner](../ShipScanner/README.md) albo ten skrypt.
- Kokpit nie podaje skryptowi celów. AI Offensive podaje tylko numer celu (często numer bloku), a AI Flight punkt, w który celuje. Z tego punktu skrypt liczy przypuszczalne miejsce wroga i szuka go tam kamerą.
- Gdy AI Flight nie podaje punktu, np. jest zniszczony, skrypt bierze na cel najbliższego wroga ze skanera, jeśli kamera go trafi.

## Kiedy walczy, kiedy wraca

Wylatuje z portu: bateria od 60%, wodór od 50%, co najmniej 2 silniki w każdym kierunku, co najmniej 2 żyroskopy, są pociski do railguna. Po trafieniu w porcie wystarcza po 30%. W przestrzeni (`STOI`) atakuje tak samo.

Wraca, gdy:

- wodór albo bateria spadnie poniżej 30% (`HomeH2`, `HomeCharge`);
- w którymś kierunku zostanie ostatni silnik albo zostanie ostatni żyroskop (`MinThrust`, `MinGyros` w CONFIG; Recompile tego nie zeruje);
- skończą się pociski albo oba railguny są zniszczone;
- przez 45 s nie ma wroga;
- jest dalej niż 4500 m od bazy.

Gdy w locie skończy się wodór, staje i pisze `koniec wodoru, zabierz mnie`.

## W porcie

- Zbiorniki wodoru na Stockpile, baterie na Recharge, najpełniejsza na Auto. Przy odlocie wszystko wraca.
- **Railguny zostają włączone**, bo wyłączony się nie ładuje. W porcie nic nimi nie strzela.
- Statek dobiera z bazy to, czego brakuje do linii w Custom Data.
- **Nadmiar oddaje** (`UnloadRest`): uran ponad linię w reaktorze i wszystko ze skrzyń i connectora, czego żadna linia nie chce. Tylko do skrzyń Twojej własności, jeden stos na sekundę. Kokpitu, zestawu ratunkowego i broni nie rusza.
- Chcesz coś trzymać na statku: `Ignore=1` w Custom Data tej skrzyni.

## Inaczej niż w FiteBriteDrone

- Latają wszystkie silniki, także wodorowe.
- Smycz 4500 m zamiast 3000: krąg za wrogiem wykrytym 2500 m od bazy sięga 4200 m.
- Skrypt mierzy swój czas i powyżej 0,15 ms na tick (`CpuMs`) opuszcza część cykli, poza okolicą portu.
- Znaczniki `[Ammo]` i `[Skaner]` w nazwach nie działają, tylko linie w Custom Data.
- **Wycięte, bo nie ma takich bloków, a brakowało miejsca:** łącze laserowe, warhead, silnik wodorowy.

Reszta (dokowanie przez radio, dron spawacz, ekrany, panel) jest taka sama jak w FiteBriteDrone.

## Uwaga na płomień

Dwa silniki pchające w przód stoją tuż obok connectora i świecą w port. Przy odlocie i hamowaniu przed portem ich ogień może uszkodzić to, co stoi obok portu. Wokół portu zostaw wolne 2-3 kratki.

## Do sprawdzenia w grze

1. Po Recompile: na panelu PB nie ma `Brak:` ani `recznie`, a AI Offensive ma krąg 1700 m i 5 s.
2. Po około 3 minutach w porcie: w reaktorach po 50 kg, zbiorniki się napełniają, railguny naładowane.
3. `wroc` z około 500 m w pustej przestrzeni, z ręką na `stop`. Patrz na port: czy płomień go nie pali.
4. W przestrzeni, nikt nie zagraża: `atak`, potem `stop`. Stery muszą być Twoje od razu.
5. Wróg z bronią bliżej niż 2500 m: panel pokazuje `Orbita PB`, prędkość blisko 100 m/s, a railguny strzelają na zmianę.

## Testy

- `tests/RailgunDroneSim/run.sh`: to, co jest inne, na blokach z blueprintu `_4` (59 testów) (`blocks.txt`).
- `tests/RailgunDroneSim/shared.sh`: testy FiteBriteDrone na tym skrypcie, z jego liczbami z CONFIG i jego armatą, około 5 minut. 299 z 441 przechodzi. 142 sprawdzają to, czego tu nie ma albo co działa celowo inaczej (laser, warhead, silnik wodorowy, ostrzeżenie o czujniku, znaczniki w nazwach, silniki H2 w locie). Są w `Shared/expected.txt`, skrypt wypisuje tylko odchylenia od tej listy.
