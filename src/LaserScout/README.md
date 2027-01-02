# LaserScout

Skrypt małego drona zwiadowczego `LaserScoutDroneS` (small grid, sprawdzony na blokach z `_1`). Jeden blok programowalny. Dron sam patroluje do 100 km od bazy, milczy w radiu i trzyma z bazą łącze laserowe.

**Stan:** przechodzi build, kompilator gry i testy w symulatorze (`tests/LaserScoutSim`, 54 testów). **W grze jeszcze nie latał.** Zacznij od [Do sprawdzenia w grze](#do-sprawdzenia-w-grze).

## Wgranie

1. Baza: działa [TrafficControl](../TrafficControl/README.md), jest antena laserowa i antena radiowa na co najmniej 3500 m. PB bazy i drona mają tego samego właściciela albo frakcję.
2. Zadokuj drona ręcznie. Skrypt zapamięta port i anteny laserowe bazy.
3. `python tools/pbmin.py src/LaserScout/Program.cs` - skrypt jest w schowku. Wklej do PB drona, Recompile.
4. Wpisz trasę w Custom Data PB (niżej) i daj PB argument `patrol`.

Przed `patrol` dron nigdzie sam nie leci.

## Trasa

Custom Data bloku programowalnego:

```
GPS:Punkt 1:12000:-3000:45000:#FF75C9F1:
GPS:Punkt 2:30000:8000:-20000:#FF75C9F1:
Okolica=15
Promien=100
Punkty=3
```

- **Jeden GPS:** leci tam i patroluje okolicę, aż dasz `wroc` albo skończy się prąd, uran lub amunicja. Krąży po 8 odcinkach w promieniu `Okolica` km, każde okrążenie w innej płaszczyźnie, co drugie o połowę ciaśniejsze.
- **Kilka GPS:** jedno okrążenie przy każdym, potem od pierwszego.
- **`Okolica=0`:** bez krążenia. Przy jednym GPS stoi na miejscu i pilnuje, przy kilku lata od punktu do punktu.
- Linie wklejasz wprost z gry. Zmiana działa także w locie.
- **Nie ma GPS:** losuje `Punkty` miejsc w promieniu `Promien` km od bazy, przy każdym patrolu inne. Przelatuje je raz i wraca.
- Linię `Baza=` skrypt pisze sam zaraz po dokowaniu, a w porcie poprawia ją co minutę. Dzięki niej nowa wersja skryptu wie, gdzie jest baza. Zostaw ją.

## Komendy

| Komenda | Co robi |
|---|---|
| `patrol` | włącza patrole. Gdy wróci po prąd lub amunicję, uzupełnia zapasy i po minucie leci znowu |
| `wroc` (też `dok`) | kończy patrole, wraca do bazy i dokuje |
| `stop` | zatrzymuje drona i puszcza stery. Nic nie robi sam, także nie ucieka |
| `odswiez` | szuka bloków od nowa, nazywa je i ustawia. Podaj po przebudowie |

Po restarcie serwera dron kontynuuje przerwany patrol.

## Łącze laserowe

- Dron trzyma łącze cały czas, gdy nie jest zadokowany. W porcie je oddaje.
- **Dwie anteny, góra i dół:** w locie dron obraca się wokół dziobu tak, żeby jedna zawsze widziała bazę. Daleki cel leżący prosto od bazy osiąga łukiem, 25° od linii do niej (`LinkBow`, droga do 10% dłuższa), żeby laser nie szedł po jego własnym kadłubie. Gdy coś go obróci, od razu celuje ta z właściwej strony.
- **Anteny laserowe muszą mieć czyste pole widzenia.** Gdy celują i nie łączą, najpierw sprawdź, czy nie zasłaniają ich bloki. Lekkie zasłonięcie wystarczyło, żeby łącze nie działało (w grze, 2027-01-01).
- **Bez łącza nie leci na patrol:** tuż przy kadłubie baza zasłania własną antenę, więc dron odlatuje na 500 m, 1500 m, 1500 m z drugiej strony i 2500 m (`LinkPlaces`). W każdym miejscu staje bokiem do bazy i celuje 45 s. Gdy nigdzie się nie uda, dokuje i próbuje ponownie po 5 minutach.
- **Łącze zerwane:** przez 45 s (`LinkStop`) leci dalej po trasie, a antena celuje. Potem przez minutę leci w bok, żeby wyjść zza przeszkody, i łączy się ponownie (następnym razem w drugą stronę). Potem leci w stronę bazy, a gdy łącze wróci po drodze, kontynuuje patrol. Za drugim razem przechodzi do następnego punktu, a przy jednym zaczyna nowe okrążenie.
- **Liczy się połączona antena skierowana na bazę,** nawet gdy skrypt bazy milczy. Panel pokazuje `LASER: polaczony`, a pod spodem `Skrypt bazy milczy od ... s`: wtedy sprawdź TrafficControl w bazie, bo zgłoszenia wrogów mogą nie dochodzić. Bez łącza jest `LASER: rozlaczony` i co robi każda antena.
- **Baza trzyma jeden statek naraz.** Gdy ten dron patroluje, inne statki słyszą "zajęte".
- **Kamera i stery z bazy:** dopóki jest łącze, w terminalu bazy widzisz bloki drona. Ruszysz sterami przez Remote Control, a skrypt je puszcza. Wraca do pracy 3 minuty po tym, jak przestaniesz sterować. Zapis celów działa dalej, a kamery skanują do 4 km tam, gdzie patrzy dziób. Ucieczki i omijania przeszkód wtedy nie ma.

## Co wie baza

| Kto wykrył | Zasięg | Co dostaje baza |
|---|---|---|
| wieżyczki, Turret Controller z kamerą | do 600 m | nazwa, miejsce, prędkość |
| czujnik | do 50 m | to samo |
| kamera na dziobie | do 4 km, tylko wzdłuż kursu | to samo |
| AI Defensive | dalej niż wieżyczki, tylko wrogowie | miejsce **drona**, nie wroga: gra nie podaje pozycji |

- Wrogowie idą jako zgłoszenie `WROG`. **Baza wzywa wtedy drony bojowe**, jak przy innych statkach.
- Wrogowie i neutralni idą też do skanerów frakcji ([ShipScanner](../ShipScanner/README.md)).
- Wróg widziany bez łącza jest zgłaszany po jego powrocie, do 10 minut wstecz.

## Zapasy

Po każdym dokowaniu dron bierze z bazy i co 10 s sprawdza, czy czegoś nie brakuje. Kolejność: wieżyczki, skrzynie przy działkach, zapas.

| Gdzie | Ile | Linia w Custom Data |
|---|---|---|
| wieżyczki | do pełna | brak |
| małe skrzynie (wszystkie poza największą) | do pełna, amunicja działek | `Amunicja=pelno` |
| największa skrzynia | 30 sztuk zapasu | `Amunicja=30` |
| każdy reaktor | 5 kg uranu | `Uran=5` |

- Zamiast `pelno` możesz wpisać liczbę. `Amunicja=0`: skrypt nic tam nie dokłada.
- **Niczego nie wyjmuje z drona.** Wypełnia tylko wolne miejsce, więc Twoje rzeczy w skrzyniach zostają.
- Reaktory nie są ładowane pod korek: mieszczą setki kilogramów, co ogołociłoby bazę i dociążyło drona.
- Brakującą amunicję zamawia w assemblerze bazy. `Nie dochodzi z bazy` na panelu znaczy, że baza ją ma, ale nie prowadzi tam przenośnik albo jest za mały.

## Zapis łącza laserowego

Custom Data **pierwszej anteny laserowej** drona. Linia przy każdej zmianie, co 500 m i co 30 s, najwyżej 200 (`LinkLogMax`, 0 = wyłączone). W porcie nic nie zapisuje.

- **`LACZE` / `BRAK`:** co uznał skrypt. Dalej stan każdej anteny według gry (`Connected` = połączona).
- **`gra tak/nie`:** czy gra pozwala wysłać wiadomość do skryptu bazy.
- **`baza mowi/milczy`:** czy jej ostatnie słowo jest świeższe niż 9 s; `slowo` to jego wiek. `widzi` to jej połączone anteny, zapisane bitami.

## Zapis celów i asteroid

Custom Data bloku **Remote Control** (nie PB: tam linie `GPS:` to trasa). Gotowe linie GPS do skopiowania, na przykład:

```
GPS:W 0077 Zly 02.01 00.15:20000:8500:-50:#FFFF3030:
GPS:A 7000 asteroida 02.01 00.16:21000:9000:0:#FFB08040:
```

- **Pierwsza litera:** `W` wróg, `N` neutralny, `?` wróg blisko drona bez znanej pozycji (zapisane jest miejsce drona), `A` asteroida (jej środek), `P` planeta. Dalej końcówka numeru obiektu, nazwa, data i godzina serwera.
- **Jedna linia na obiekt,** z ostatnim miejscem. Nowy obiekt zapisuje się w ciągu 5 s, ruch znanego co 30 s.
- **Do 100 celów i 100 asteroid** (`LogMax`), najstarsze znikają. Twoje własne linie zostają.
- Asteroidy te, które trafi promień kamer na dziobie, i te bliżej niż 50 m od drona (czujnik). Swoich statków nie zapisuje.

## Omijanie przeszkód

- Dziób i kamery patrzą tam, gdzie dron leci, także przy omijaniu i hamowaniu. Dopóki nie patrzą, leci najwyżej 20 m/s (`BlindSpeed`).
- Skanują na zmianę wszystkie kamery z dziobu. Połowa kolejek to promienie wzdłuż kursu: prosto i tuż dookoła. Asteroidę, statek i planetę dron omija.
- Druga połowa przeczesuje cały stożek z przodu, do 44° w bok i 4 km, za każdym razem w innym miejscu. Te promienie lecą tylko z nadwyżki zasięgu kamer, więc pilnowanie kursu na nie nie czeka. Przy jednej lub dwóch kamerach prawie ich nie ma.
- W locie 100 m/s z 6 kamerami to ok. 1,3 promienia w bok na sekundę: duże asteroidy wpadają, małą z boku łatwo przeoczyć. Kto chce obejrzeć okolicę dokładnie, zwalnia albo staje.
- Czujnik (50 m dookoła) pilnuje boków i tyłu, gdzie kamery nie patrzą. Przy asteroidzie albo dużym statku obok dron zwalnia do 15 m/s (`TightSpeed`) i obchodzi przeszkodę. Przy 100 m/s 50 m nie wystarczy na hamowanie, tam chronią kamery. Bliżej niż 300 m od bazy omijanie czujnikiem jest wyłączone, żeby nie blokować portu. Zapis działa zawsze poza portem.
- Nie gwarantuje to wykrycia małych skał i wraków: promień jest cienki. W ucieczce na blokach AI przeszkody omija gra.

## Cisza radiowa

Wyjątek: [uszkodzony dron](#kiedy-wraca-wcześniej), który woła o pomoc.

Antena i beacon mają 50 m (`QuietRange`). Antena sięga bazy tylko bliżej niż 3 km od niej: przy wylocie, powrocie, dokowaniu i gdy laser się zerwie. W porcie nie nadaje. Gdy bazy nie ma tam, gdzie była, dron co 30 s pyta przez 3 s na 5, 15 i 50 km.

## Wróg

- **Ucieczka:** włącza AI Flight, a AI Defensive ucieka na 2500 m. Wieżyczki strzelają same. Gdy bloki AI nie lecą przez 4 s, skrypt ucieka sam.
- **Po 30 s bez wroga** wraca na trasę i przez 10 minut omija to miejsce na 4 km. Gdy cały rejon jest przez to zamknięty, stoi i czeka.
- **Bliżej niż 3 km od bazy** wracający dron nie ucieka, tylko dokuje.
- **Obrażenia, a wroga nie widać:** po drugim trafieniu w ciągu 20 s wieżyczki strzelają do **wszystkich** neutralnych w zasięgu, aż minie 60 s od ostatniego trafienia. Jedno uderzenie się nie liczy, bo to może być zderzenie. Dron leci dalej. Wyłącznik: `NeutralOnHit`.

## Kiedy wraca wcześniej

Bateria poniżej 30%, uran poniżej 1 kg łącznie, brak amunicji, mniej niż 2 silniki w którymś kierunku, brak sprawnej anteny laserowej. Gdy nie może lecieć albo zadokować, staje, pisze `zabierz mnie` i **co 30 s przez 3 s nadaje beaconem na 50 km** (`SosRange`, 0 = milczy). Na HUD widać wtedy nazwę drona i powód. Widzą to wszyscy, także wrogowie. Nie nadaje, dopóki sam widzi wroga.

## Co ustawia start skryptu

- **Nazwy:** `LSDS.co strona numer`, np. `LSDS.Laser Up`, `LSDS.Thruster Front 2`. Nazwa, która zaczyna się od `LSDS.`, zostaje.
- **AI Defensive:** ucieczka zawsze, od celu, 2500 m, uniki, bez neutralnych. **AI Flight:** omijanie przeszkód, 100 m/s, wyłączony poza ucieczką.
- **Antena i beacon:** 50 m. **Lasery:** włączone, bez Permanent.
- **Wieżyczki:** pełny zasięg, wrogie statki, stacje i ludzie. **Turret Controller:** także neutralni, dopóki nie ma na nim broni.
- **Reszta:** kamery z raycastem, czujnik na 50 m, żyroskopy 100%, connector bez wyrzucania, bloki ukryte na HUD.
- **Linie zapasów w Custom Data:** patrz [Zapasy](#zapasy).
- `Ignore=1` w Custom Data bloku: skrypt go nie rusza.

## Do sprawdzenia w grze

1. Po Recompile na panelu PB nie ma `Brak:` ani `recznie`.
2. Jeden punkt GPS 5 km od bazy, `patrol`. Na panelu ma być `LASER: lacze`, a na trasie antena 50 m.
3. W bazie: kamera drona w terminalu, gdy jest daleko.
4. Na miejscu panel pokazuje `okolica punktu 1/1, odcinek ...`. Potem `wroc` i dokowanie, z ręką na `stop`.
5. Dopiero potem 100 km.

Niepewne, bo widziałem to tylko w symulatorze:
- czy antena laserowa widzi bazę nad kadłubem, gdy dron leci prosto od niej albo do niej;
- czy AI Defensive zaczyna ucieczkę od razu po włączeniu AI Flight;
- czy kamery na dziobie trafiają małe asteroidy.

## Testy

`tests/LaserScoutSim/run.sh`, 4 części naraz. Lot i dokowanie pochodzą z `src/AssaultDrone`: poprawka w jednym należy się obu.
