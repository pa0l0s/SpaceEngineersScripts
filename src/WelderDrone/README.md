# WelderDrone

Skrypt drona `IonWelderDrone`, który buduje statek z projekcji: ładuje komponenty w bazie, leci do budowy, spawa kolejne bloki i wraca po następne. **Lot, dokowanie, spawanie i naprawa sprawdzone w grze.** Potrzebuje dwóch innych skryptów: StartShip na bazie i `src/WelderDroneBase` na stacji z projektorem. Projekt całości: `docs/superpowers/specs/2026-12-27-welder-drone-design.md`.

## Wgranie do gry

1. `python tools/pbmin.py src/WelderDrone/Program.cs`, wklej ze schowka do PB na dronie, Recompile.
2. Na bazie (PaoloStartShip) potrzebny jest skrypt StartShip z portem dla drona i antena.
3. Daj `dock`. Nie musisz wcześniej dokować ręcznie ani wpisywać nic w nazwy: baza sama daje mu connector, a gdy inny statek go zajmie, wybiera inny wolny. Miejsce przed portem musi być wolne na ok. 40-50 m: **obcych statków, które tam tylko stoją, ani dron, ani baza nie widzą**.

Na starcie i przy każdym Recompile skrypt sam ustawia bloki drona pod serwer PvP:

- **Beacon:** wyłączony (`BeaconRange = 0`).
- **Antena:** nadaje tylko tak daleko, jak trzeba, żeby słyszała go baza i stacja, plus 200 m (`AntennaSpare`), najwyżej 2 km (`AntennaRange`). W porcie nie nadaje. Na pełne 2 km nadaje w stanie AWARIA i wtedy, gdy nie słyszy bazy.
- **Lot i prąd:** gyro 100%, autopilot wyłączony, baterie i reaktor włączone, spawarka wyłączona, connector bez wyrzucania i zbierania.
- **Widoczność:** reflektory wyłączone, bloki ukryte na HUD, antena bez opisu stanu (`HudStatus`). Światła stanu gasi `StatusLights = false`.

## Komendy

| Argument | Co robi |
|---|---|
| `start` | Buduje sam, aż statek będzie gotowy. Działa z portu albo gdy dron czeka obok bazy |
| `wylot` | Z portu: czeka, aż baza przestanie się obracać, odpina się i zawisa ok. 30 m lub dalej przed portem. Bateria co najmniej 50% |
| `dock` | Leci do portu z dowolnego miejsca, omija bazę i dokuje tyłem. Przerywa budowę |
| `stop` | Puszcza stery, dampenery zatrzymują drona. Bez sprawnego Remote Control skrypt hamuje dalej sam. Przerywa budowę |
| `reset` | Stacja zapomina, których bloków dron nie dał rady zespawać, i próbuje jeszcze raz |

## Ekran bloku programowalnego

Skrypt sam włącza obrazki na głównym ekranie PB. Dokładny powód (np. dlaczego dron czeka) jest w panelu PB w terminalu.

| Obrazek | Znaczenie |
|---|---|
| zielony kwadrat z ptaszkiem przy bazie | w porcie |
| niebieska strzałka od bazy / do bazy | odlatuje / wraca lub dokuje |
| żółte dwie kreski | czeka |
| kwadrat wypełniony na zielono / żółto | buduje: leci / spawa. Wypełnienie to gotowa część statku |
| szary kwadrat | stoi, nic nie robi |
| czerwony trójkąt | awaria, trzeba go zabrać |
| czerwony dron z czarnym trójkątem | coś uszkodzone albo brakuje bloku |
| słupki: zielone / żółte / przekreślone | słyszy port / port zajęty albo bez prądu / nie słyszy portu |
| bateria z piorunem | ładuje się |

## Dron z blueprintu, nowa baza

Dron pamięta swoją bazę i porty. Postawiony z blueprintu sam zapomina to, co należało do poprzedniego drona, i zgłasza się do pierwszej bazy, która odpowie. Gdy zmieni się baza albo jej blok programowalny (np. inny świat), uruchom go raz z argumentem `dock`: po ok. 10 s przyjmie nową.

## Kilka baz obok siebie

Wpisz tę samą linię, np. `DockChannel=Zbig`, w Custom Data PB drona i PB kontroli lotów (TrafficControl) jego bazy. Potem kliknij Recompile w dronie, baza zauważy zmianę sama do 30 s.

- Dron dokuje wtedy tylko w bazie z tą samą nazwą. Baza z tą linią nie daje portu dronom bez niej.
- Bez linii dron i baza działają jak dotąd.
- Po zmianie bazy daj dronowi `dock`. Po 10 s ciszy starej bazy zgłosi się do nowej.
- Naprawy i budowa zostają na wspólnym kanale.
- Dron zapisuje używany kanał w dzienniku przy starcie skryptu: `port na PaoloWelder.Zbig`.

## Światła

Dron pokazuje stan wszystkimi swoimi Interior Light. Skrypt sam je znajduje i ustawia kolor. Reflektorów nie rusza. Lampkę z `Ignore` w nazwie pomija.

| Światło | Znaczenie |
|---|---|
| zielone | pracuje: leci albo spawa |
| zielone, wolno miga | statek gotowy |
| niebieskie | w porcie (ładuje, odpoczywa) albo stoi |
| żółte, miga | czeka i ruszy sam: baza nie ma komponentów, port zajęty, brak sygnału, stacja nie daje bloku |
| czerwone, szybko miga | potrzebna pomoc: awaria, uszkodzony silnik, gyro, connector albo spawarka, błąd skryptu |

Żółte zapala się po ok. 5 s czekania. Dokładny powód jest w panelu PB i w dzienniku.

Ruch klawiszem albo myszą podczas sterowania przez Remote Control też przejmuje stery. Rekompilacja w locie kończy się powrotem do portu.

## Zachowanie

- Dokuje tylko wtedy, gdy słyszy port i baza potwierdziła, że się nie obraca. Gdy w trakcie zgubi sygnał albo baza ruszy, cofa się i czeka.
- Pamięta swoją bazę, a connector podaje mu baza. Gdy nie zna żadnej albo jego baza milczy 10 s po komendzie `dock`, bierze pierwszą, która odpowie. Bazę zmienisz też, dokując go ręcznie do nowej.
- Port zajęty przez inny statek albo bez prądu: czeka obok.
- Drugi dron: wklej ten sam skrypt, nic nie zmieniaj, kanał też nie. Baza daje każdemu inny connector, a stacja wpuszcza do budowy jednego naraz. Pozostałe po `start` czekają w portach (`buduje inny dron, czekam na kolej`) i przejmują budowę, gdy tamten milczy minutę, np. bo się ładuje.
- Po 5 nieudanych podejściach zatrzymuje się i woła o pomoc (`AWARIA`). Komenda `dock` próbuje od nowa.
- Poniżej 12% baterii dokuje też bez radia, z pamięci: patrz "Mało prądu i cisza w radiu".
- Bez sygnału portu przez 30 s leci z ostatnią prędkością bazy, potem staje. **Nie widzi bazy bez radia:** gdy dryfująca baza straci łączność i zaraz zmieni prędkość, może w niego wlecieć. Dokuj, gdy baza stoi.
- Sam wraca przy baterii 35% albo uszkodzonym silniku.
- Bez żyroskopu, Remote Control albo ciągu w jedną stronę nie próbuje wracać. Hamuje i pisze na antenie `AWARIA`.
- Przy odlocie wyłącza swój connector na pierwsze 6 m (od connectora do connectora), bo gra po 4 s od odpięcia znów zaczyna przyciągać. Potem sam go włącza.
- W porcie ładuje wszystkie baterie oprócz jednej, która podtrzymuje skrypt.

## Mało prądu i cisza w radiu

Poniżej 12% baterii (`SosCharge`) dron nie czeka już na sygnał portu. Leci tam, gdzie port był ostatnio, i dokuje z pamięci (`malo pradu, dokuje z pamieci`).

- **Pamięć portu** przetrwa Recompile i restart serwera. Zapisuje się przy każdej zmianie stanu drona.
- **Gdy po drodze usłyszy bazę,** dokuje normalnie, także wtedy, gdy baza stoi już gdzie indziej.
- **Gdy baza leciała albo się obracała,** gdy ją ostatnio słyszał, leci w okolice portu i czeka na sygnał. Pamięć mija się wtedy z portem o metry.
- **Z sensorem** widzi z ok. 50 m, jak baza teraz stoi, i liczy z tego miejsce portu, także gdy się obróciła. Gdy dalej się obraca, czeka obok, aż stanie. Działa to dla każdego portu, w którym już stał albo który zobaczył sensorem, gdy baza stała i było ją słychać. Przy innym porcie tej bazy trzyma się z dala i czeka (`nie znam tego portu`). Gdy baza ma porty na ruchomych częściach (rotor, tłok), zadokuj drona raz w każdym używanym porcie i poczekaj, aż odbierze od bazy dane tego portu. Dron pamięta geometrię do 10 portów. Port poznany tylko sensorem może przypisać do niewłaściwej części bazy.
- **Przebudowa bazy pod nieobecność drona:** gdy blok doszedł albo ubył na jej skraju, sensor nie powie dokładnie, gdzie jest port. Jeśli baza stoi tak jak wcześniej, dron dokuje z pamięci. Jeśli się obróciła albo przesunęła, trzyma się z dala od niej i czeka na sygnał (`baza przebudowana`). Nowy kształt zapisuje dopiero postój w porcie, podczas którego dron słyszy bazę. Dwóch rzeczy nie zauważy i może wtedy minąć się z portem o długość bloku: gdy z jednej strony doszło tyle samo, ile ubyło z drugiej (przy bazie obróconej o ok. 45° także z boku obok), oraz gdy baza po dobudowie przesunęła się dokładnie o całe bloki.
- **Bez sensora** tego nie wie. Baza przestaje się obracać tylko na prośbę drona, więc po utracie radia może się obrócić, a dron otrzeć się o nią przy dokowaniu.
- **Gdy baza odpowiada, że nie ma portu,** albo daje mu inny, nie dokuje z pamięci.
- **Gdy baza odleciała później** i milczy, portu tam nie ma: po 5 próbach `AWARIA`.
- **Poniżej 3%** (`LastCharge`) staje i woła o pomoc. Rozpoczęte podejście do portu kończy. Poniżej 12% staje też wtedy, gdy nie zna żadnego portu.
- **Bez radia nie wie, czy port jest wolny.** Statek na osi portu widzi tylko sensorem i czeka przed nim, ale ostatnie 3 m leci bez niego. Bez sensora czeka też wtedy, gdy port był ostatnio zajęty. Dron z sensorem dokuje z pamięci tylko w bazie, w której już stał: inaczej nie odróżni jej od statków obok. Port na ruchomej części bazy (rotor, tłok) może tu dać fałszywą przeszkodę.

Sprawdzone tylko w symulatorze.

**Przerwa serwera:** serwer potrafi zamrozić drona, który jest daleko od graczy. Skrypt wtedy nie działa, a po powrocie bateria płaci naraz za cały ten czas. Dziennik pokazuje to linią `PRZERWA: serwer nie uruchamial skryptu przez ... s`.

## Sensor: omijanie przeszkód

Wystarczy dowolny sensor na dronie. Skrypt sam go znajduje i ustawia (pełny zasięg na wszystkie strony, statki, stacje, ludzie, asteroidy), a w porcie wyłącza. Akcji w sensorze ani komendy PB nie trzeba.

- **W drodze** do portu i do pracy dron omija każdy statek, którego nie zna, także lecący. Leci najwyżej tak szybko, żeby wyhamować w zasięgu sensora, więc z ładunkiem wolniej niż dotąd.
- **W korytarzu przed portem i przy bloku** nie ma jak ominąć: czeka, aż droga się zwolni (`czekam: ... przed portem`), a gdy coś leci prosto na niego, odsuwa się wzdłuż korytarza.
- Gdy statek stoi ponad minutę tam, gdzie dron ma spawać, zgłasza stacji, że z tej strony się nie da, i dostaje następne miejsce.
- Gdy statek zastawi mu wyjście znad bloku, po 5 s podsuwa się wolno i wysuwa bokiem spod niego, gdy tylko jest ponad zabudową. Ukończony blok zostaje ukończony. Jeśli przeszkoda stoi tak nisko, że nie ma którędy, czeka i miga na żółto: odsuń ją.
- Baza, stacja i naprawiany statek razem z tym, co stoi tuż przy nich, nie liczą się jako przeszkody: tam dron ma pracę.
- **Asteroidy** sensor tylko zgłasza, bez kierunku i odległości. Dron ich nie omija, w pobliżu zwalnia do 8 m/s (`Skala w poblizu`).
- Panel pokazuje `PRZESZKODA: nazwa`, dziennik `OMIJAM nazwa`. Ustawienia: `UseSensor`, `SensorGap`. `Ignore` w nazwie sensora = skrypt go nie rusza.

## Przelot do dalekiego statku

Dron pomaga statkom do 10 km od swojej bazy (`WorkRange`). Jego antena sięga 2 km, więc dalej leci bez łączności.

- **Wezwanie musi dojść do bazy:** z daleka tylko wtedy, gdy antena statku sięga bazy.
- **Poza zasięgiem** dron nie anuluje zadania. Leci tam, gdzie statek ostatnio był (panel: `lece do statku poza zasiegiem, 5.3 km`).
- **W zasięgu swojej anteny** czeka na głos statku 60 s. Cisza = wraca do portu.
- **Limit czasu:** 1,5 raza tyle, ile powinien trwać lot, i minuta.
- **Bateria:** na lot dalej niż zasięg anteny rusza dopiero od 90% (`FarCharge`), budowa wtedy czeka. W drodze liczy zużycie i zawraca, gdy zostaje tylko na powrót z zapasem. Jeśli nic tam nie zdążył zrobić, odmawia tak dalekim statkom do Recompile (`za daleko na baterie drona`).
- Gdy statek straci główny PB, a z tego samego miejsca zawoła drugi, dron po 10 s ciszy przyjmuje jego wezwanie i leci dalej.
- Statek po 60 s bez drona woła od nowa. Przyjmie go z powrotem, gdy go usłyszy, chyba że w tym czasie wziął innego.

## Budowa

- **Dokowanie:** ok. 2 m przed portem dron się centruje. Jeśli po 4 s nadal jest kilka cm z boku (do 30 cm), dosuwa się mimo to, powoli (0,1 m/s). Od czoła portu sunie najwyżej 1,5 m w głąb (`PastFace`), aż złapie go magnes. Gdy to nie wyjdzie, odlatuje i próbuje od nowa, do 5 razy. Panel pokazuje wtedy odległość, odchyłkę w bok i kąt (`Podejscie: ...`).
- **Ładunek:** bloki, które są następne w planie, ile się zmieści. Dron liczy to z aktualnych ustawień serwera: pojemność kontenera i konektora razem, a waga do 10 t (`MaxCargoKg`) razy mnożnik ekwipunku bloków, bo gra dzieli przez niego wagę ładunku. Wynik jest na panelu (`Ladunek 45% z 13.3 m3, 30.0 t`) i w dzienniku. Blok, który się nie mieści, robi w kilku kursach. Niepotrzebne rzeczy oddaje do bazy.
- **Czego baza nie ma, na to czeka** i pisze, np. `baza nie ma: Medical 3`. StartShip pilnuje stałego zapasu, a dron zleca to, czego brakuje ponad ten zapas. Oba liczą to, co już jest w kolejkach, więc nic się nie dubluje.
- **Gdy stacja budowy zamilknie** na 20 s, dron przerywa budowę, nawet niedokończoną, i wraca do portu. Tam zostaje na dyżurze (`dyzur, ..., nie slysze stacji budowy`) i naprawia, co zgłoszą baza i inne statki. Gdy znowu ją usłyszy, buduje dalej. Jeśli razem ze stacją ucichła też baza (słyszał ją tylko przez antenę stacji), leci tam, gdzie baza ostatnio była.
- **Stacja musi stać daleko od bazy.** Jeśli jest za blisko, dron poda, ile metrów brakuje, i nie wystartuje.
- Gdy w bazie brakuje komponentów, zleca je montowni bazy: tylko tyle, ile brakuje ponad zapas i to, co już jest w kolejkach. Pomija montownie z `Ignore` w nazwie, z włączonym powtarzaniem, w trybie współpracy albo rozbiórki. Survival kitowi nic nie zleca: on ma tylko przerabiać kamień na sztabki. Powód czekania mówi, czy montownia pracuje, stoi, czy nie umie zrobić części. Wyłączysz to przez `OrderParts = false` w konfiguracji.
- **Złom z napraw** oddaje w porcie do kontenerów bazy. Gdy nie ma tam miejsca, po wylocie odsuwa się ponad 50 m od bazy i stacji i wyrzuca go przez connector. Innych statków w pobliżu nie widzi. `ScrapToBase = false` wyrzuca go zawsze.
- Podlatuje tylko wolną drogą, spawarką do przodu, 0,5 m przed blok. Rusza do pracy przy baterii 60%, wraca przy 35%.
- Pancerz uznaje za gotowy, gdy przez 3-5 s (zależnie od liczby płyt) nie ubył żaden komponent, bo gra nie podaje jego stanu. Bloki z terminalem potwierdza stacja.
- Gdy blok się nie daje, próbuje z innej strony. Gdy nie da się z żadnej, zgłasza go do ręcznego spawania.
- Po Recompile w trakcie pracy najpierw cofa się prosto do tyłu, potem buduje dalej.

## Naprawa bazy

Baza (`src/StartShip`) sama zgłasza dronowi uszkodzone bloki. Dajesz tylko `start`: dron naprawia, buduje, a gdy nie ma nic do roboty, czeka w porcie (`dyzur`).

- Płaskie bloki (płyta magnetyczna, LCD, lampa, przycisk) leżą w głębi kratki. Gdy spawanie nie idzie, dron powoli wsuwa się do jej środka.
- Gdy i to nie pomaga albo blok zatrzymuje drona, dron dociska się o 0,3 m przez 3 s, a potem powoli cofa się na 1,1 m od bloku. Cały czas spawa, a gdy spawanie ruszy przy cofaniu, stoi w tym miejscu, dopóki idzie. Po 5 s bez postępu cofa się dalej, a na końcu zaczyna od nowa. Gdy przez cały ten czas nic nie weszło, zgłasza, że nie dał rady z tej strony. Ustawienia: `PressIn`, `PressSec`, `BackTo`, `BackSpeed`.
- Zniszczone bloki stawia od nowa, gdy statek ma projektor: patrz README bazy.
- Naprawa idzie przed budową. Zaczęty blok budowy dron najpierw kończy.
- Przy kilku dronach naprawia jeden, pierwszy ten, który nie buduje.
- Gdy baza ruszy, zacznie się obracać albo zamilknie na 5 s, dron wycofuje się prosto od bloku i wraca do portu.
- Duże statki zadokowane do bazy naprawia tak samo jak bazę, po jej blokach: patrz README `src/TrafficControl`.
- Złom z naprawy zostawia w bazie.
- `dock` i `stop` kończą dyżur.

## Obciążenie serwera

Serwer może uszkodzić blok programowalny, który liczy za długo ("Your PB ... has overheated due to excessive usage"). Dron pilnuje tego sam.

- **Limit:** `CpuTick`, domyślnie 0,05 ms na tick gry (średnia z ok. 3 s, 60 ticków to sekunda). Powyżej skrypt pracuje rzadziej.
- **Zmiana:** linia `CpuTick=0.03` w Custom Data tego PB nad dziennikiem, potem Recompile. `CpuTick=0` wyłącza limit.
- **Odczyt:** ostatnia linia panelu PB, np. `CPU 0.021 ms na tick, limit 0.05, najdluzszy cykl 1.2 ms`.
- **Co widzi serwer:** wpisz na czacie `!pblimiter status`. Komenda działa, jeśli serwer używa wtyczki HaE PBLimiter (jej komunikat jest identyczny). Jej fabryczny próg to 0,5 ms na tick, dla każdego bloku albo dla wszystkich bloków gracza razem. Progu tego serwera nie znamy.
- **W locie** dron powyżej limitu steruje 3 razy na sekundę zamiast 6. Przed portem, który się porusza, bezpieczeństwo ma pierwszeństwo przed limitem: reaguje na każdą wiadomość bazy.
- Przy bazie, która stoi, dokuje z 6 uruchomieniami na sekundę. Wcześniej było ich 60.

## Dziennik w Custom Data

Dron zapisuje w Custom Data swojego bloku programowalnego ostatnie 80 zdarzeń: komendy, zmiany stanu, powody powrotu i błędy skryptu. Zapis przetrwa Recompile. Twoje ustawienia i notatki w tym polu zostają, także dopisane w trakcie pracy: skrypt czyta pole przed każdym zapisem i zmienia tylko dziennik. Tekst wpisany pod linią `=== DZIENNIK DRONA ===` przenosi nad nią. Gdy edytujesz pole, kliknij OK dopiero po skończeniu: gra zapisuje wtedy całe okno.

Gdy dron w locie stoi dłużej niż 10 s, dochodzi linia `STOI od ...`. Jak ją czytać:

- `do celu` i `w bok` prawie się nie zmieniają, `chce` jest większe od `v`, a `ciag` większy od zera: dron o coś się oparł.
- `w bok` ponad 0,05 m tuż przy bloku: nie może się wycelować.
- `kat` lub `obrot` ponad 3,6: nie może się obrócić.
- `sygnal stacji` rośnie: nie słyszy stacji.
- `bateria` i `do portu`: stan baterii i odległość od miejsca portu, także zapamiętanego.

## Test w grze: spawanie

1. Wgraj nowe wersje obu skryptów: drona i stacji. Lista w Custom Data stacji zostaje ta sama.
2. Dron w porcie, `start`. Panel: `laduje komponenty`, potem odlot.
3. Pilnuj pierwszego bloku z ręką na `stop`. Dron ma stanąć pół metra przed blokiem i zacząć spawać.

## Test w grze: lot i port

1. Zadokuj drona ręcznie, Recompile. Panel PB: `W PORCIE`, bez `BRAK SYGNALU PORTU` i bez `BRAKUJE`.
2. `wylot`: dron odlatuje prosto od portu i zatrzymuje się.
3. `dock`: wraca i dokuje. Powtórz 5 razy.
4. To samo z ok. 10 t komponentów w kontenerze.
5. Odleć ręcznie na drugą stronę bazy, 100 m od niej, i daj `dock`.

Sprawdzone tylko w symulatorze (6DoF, prawdziwe DLL gry): pusty i 16 t, baza dryfująca 8 m/s, baza obracająca się, kopnięcie przy porcie, cisza radiowa, zajęty port, brak zapięcia, awarie silników, żyroskopu i Remote Control.

## Lista bloków do budowy

`python tools/bplist.py "Space Hydro Minner" "Large BP Station"` czyta blueprint i kopiuje do schowka listę bloków z planem budowy. Wklejasz ją do Custom Data PB przy projektorze, skrypt i opis są w `src/WelderDroneBase`.

- Po każdej zmianie blueprintu zrób listę od nowa i wczytaj ten sam blueprint do projektora.
- Bloków z modów program nie zna i wtedy przerywa z komunikatem.
