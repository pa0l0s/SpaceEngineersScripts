# StartShip

Skrypt PB dla statku kosmicznego `PaoloStartShip`: ustawia panele do słońca żyroskopem, pokazuje drogę hamowania i zapasy na 5 ekranach kokpitu, steruje generatorem O2/H2 i tlenem w kabinie. Silników nigdy nie rusza. Projekt: `docs/superpowers/specs/2026-12-26-start-ship-design.md`.

## Wgranie do gry

1. `python tools/pbmin.py src/StartShip/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.
3. Zatrzymaj statek z dala od asteroid i uruchom PB z argumentem `slonce`.

## Argumenty

- `slonce` - włącza ustawianie do słońca, drugi raz wyłącza. Statek staje do słońca górą albo dołem, jak ma bliżej.
- `gora` - to samo, ale do słońca zawsze staje góra statku. Drugi raz wyłącza.
- `odwroc` - użyj, gdy w trybie `gora` słońce świeci od spodu. Statek się przewraca i zapamiętuje stronę.
- `stop` - wyłącza i od razu oddaje żyroskop.
- Wielkość liter i polskie znaki nie mają znaczenia (`Góra` = `gora`). Panel PB od razu pokazuje ostatnie polecenie w wierszu `Polecenie`. Nie ma tego wiersza = od ostatniego Recompile żadne polecenie nie dotarło (Recompile czyści ten wiersz).
- `refresh` - szuka bloków od nowa (po dobudowaniu czegoś; Recompile robi to samo).

## Ustawianie do słońca

- Wszystkie panele patrzą w jedną stronę, więc znają tylko kąt do słońca. Skrypt przechyla statek 3 razy o 25°, liczy kierunek i obraca się na niego. Trwa to ok. 30 s. Kierunek pamięta także po Recompile.
- **Tryb `gora`:** panele i farmy są dwustronne, więc skrypt nie zmierzy, czy słońce jest nad statkiem, czy pod nim. Za pierwszym razem przyjmuje stronę bliższą górze. Jeśli trafi źle, daj raz `odwroc`. Potem śledzi słońce i pamięta stronę, także po Recompile. Po ok. 30 min bez śledzenia (tryb wyłączony, długi lot) słońce mogło przejść na drugą stronę, wtedy znowu `odwroc`.
- Mysz, Q/E albo WASD od razu oddają Ci stery. Po 5 s bez ruchu (`SunDelay`) statek wraca do słońca. W długim locie na wprost użyj `stop`, jeśli dziób ma zostać na celu.
- Na słońcu żyroskop jest wolny. Gdy moc spadnie, skrypt szuka od nowa. W cieniu czeka 2 minuty i próbuje znowu, potem coraz rzadziej (do 10 min).
- Nie obraca: w grawitacji, z zablokowaną płytą/podwoziem i po zadokowaniu do stacji albo dużego statku. Mały statek (np. koparka) zadokowany do Twojego nie przeszkadza, chyba że sam jest jeszcze gdzieś zadokowany albo trzyma się podwoziem lub płytą, także Twojego statku (`podwozie malego statku trzyma`).
- **Pierwszy test:** jeśli statek ucieka od celu i po minucie pokazuje "statek sie nie obraca", daj `stop` i zmień `AttitudeSign` na `1`.
- Zanim wyłączysz PB, daj `stop`. PB wyłączony w trakcie obrotu zostawia żyroskop zablokowany (ratunek: w panelu żyroskopu odznacz Override).

## Żyroskop: włączanie i Override

- Wyłączony żyroskop skrypt włącza w ciągu sekundy, gdy statek jest wolny albo ktoś siedzi za sterami. Gdy statek stoi (stacja, duży statek, płyta, podwozie) i nikt nie steruje, wyłączony zostaje wyłączony. Skrypt nigdy go sam nie wyłącza.
- `Override Controls` zaznaczony ręcznie skrypt zdejmuje w ciągu sekundy i zeruje Pitch, Yaw i Roll. Sam używa Override tylko na czas obrotu do słońca.
- Chcesz mieć żyroskop całkiem pod ręczną kontrolą: `Ignore` w nazwie i `refresh`. To jedyny sposób, żeby skrypt nie ruszał go wcale.
- `GyroControl = false` wyłącza tylko samo włączanie i zdejmowanie Override co sekundę. Obrót do słońca dalej przejmuje żyroskop, `stop`, `refresh` i Recompile dalej zdejmują Override, a moc dalej idzie za masą (tę wyłącza `GyroAccel = 0`).
- Uszkodzonego albo bez prądu skrypt nie naprawi. Gdy żaden nie działa, `brak zyroskopu` widać tylko przy włączonym śledzeniu słońca.

## Moc żyroskopu

- Skrypt sam ustawia moc żyroskopu do masy (z ładunkiem i zadokowaną koparką). Statek obraca się tak samo pusty i pełny, także pod myszą. Dla `PaoloStartShip`: ok. 12% przy 181 t, ok. 6% przy 88 t. Moc widać w panelu PB (`Zyroskop: moc`).
- Dalej za ostro albo za wolno: zmień `GyroAccel` (0.6). 0.3 = dwa razy łagodniej, 1.2 = dwa razy ostrzej.
- Suwak mocy przestawiony ręcznie skrypt cofa (różnicy do 5% wartości nie rusza). `GyroAccel = 0` wyłącza sterowanie mocą (ostatnia moc zostaje, ustaw ją suwakiem), a żyroskop z `Ignore` w nazwie skrypt pomija całkiem.

## Ekrany

| Ekran | Co pokazuje |
|---|---|
| środek: LOT | prędkość, droga i czas hamowania, ile H2 zje zatrzymanie, tłumiki. Tytuł zmienia się w czerwony alarm |
| lewy górny: ENERGIA | bateria, moc paneli, pobór, czas do pełnej / pustej |
| prawy górny: SLONCE | moc paneli w %, kąt; słońce w środku koła = panele prosto na słońce, w górę = dziób |
| lewy dolny: farmy (ikonki) | góra, ikona ze słońcem = produkcja teraz: tlen z farmy w %, algi na godzinę. Dół = zapas: algi, jedzenie (sztuki gotowe do zjedzenia) |
| prawy dolny: gaz (ikonki) | H2, O2, lód, generator (lód -> H2), silnik = na ile rozpędów do 100 m/s i zatrzymań starczy H2, domek = tlen w kabinie |

Kafelek wypełnia się jak zbiornik. Tło zapasu alg to postęp następnej algi: rośnie od dołu do góry, a gdy alga jest gotowa, zaczyna od początku. Liczy się najbliższa alga z dowolnej farmy (jedna farma robi 1 algę na 3 min w pełnym słońcu). Bez słońca pasek stoi. Jedzenie: czerwone = mniej niż pół żołądka, żółte = mniej niż półtora. Nie liczy nasion, surowego mięsa, zepsutych dań i napojów. Dokładną sytość pokazuje panel PB (100% = jeden pusty żołądek do pełna).

Skrypt zastępuje wbudowane aplikacje na tych ekranach (horyzont, zegar itd.). Ekran zwolnisz, ustawiając jego `Scr...` na `-1` w CONFIG.

**Wolne ekrany** rysują się raz na 30 s (`SlowSec`), każdy rodzaj w innej sekundzie, żeby nie obciążać serwera. Kokpit przy pustym fotelu też, a gdy siedzisz, co sekundę. Nowy alarm od razu widać na PB i w kokpicie.

**PB (duży ekran):** słońce, generator, ludzie, ucieczka, produkcja, czego brakuje i lista uszkodzonych albo niedokończonych bloków, najgorsze na górze (najwyżej 5). Czerwony = nie działa, żółty = działa, ale jest poniżej 99%. Pancerza i innych bloków bez terminala PB nie widzi. `PbScreen = false` wyłącza.

**Kuchnia (Food Processor):** jedzenie w sztukach, sytość (100% = jeden pusty żołądek), algi z paskiem następnej, lód. W trybie oszczędnym kuchnia jest wyłączona, więc ekran gaśnie. `KitchenScreen = false` wyłącza.

**Survival kit:** na dużym ekranie każdego survival kitu statku skrypt pokazuje `ZAPASY STATKU`: H2, O2, baterie, jedzenie i algi (pomysł i układ kolegi, liczby te same co w kokpicie). `H2 / STOCKPILE` = któryś zbiornik tylko się napełnia. `NIE DZIALA` = któryś zbiornik albo bateria jest wyłączona, uszkodzona lub bez prądu. Ekran kitu z `Ignore` w nazwie zostaje w spokoju, a `KitScreen = false` wyłącza całość.

Hamowanie liczy każdy kierunek osobno, bo w bok, w górę i w dół ciągnie tylko 1 silnik, a w przód i w tył 2.

## Alarmy

`NIE WYHAMUJE` (brak ciągu w potrzebnym kierunku), `HAMOWANIE NIEPEWNE` (silniki działają, ale żaden zbiornik nie może im dać H2, np. wszystkie są w Stockpile), `MALO H2 NA STOP`, `MALO O2` (<15%), `SLABA BATERIA` (<20%), `MALO H2` (<15%).

## Generator O2/H2

- Włącza się, gdy H2 albo O2 spadnie poniżej 30% i jest lód. Wyłącza przy pełnych zbiornikach.
- Bateria poniżej 15%: generator stoi, chyba że O2 jest poniżej 15%.
- Ręczne przełączenie skrypt cofa. Generator z `Ignore` w nazwie zostawia w spokoju, a `GenControl = false` wyłącza sterowanie.

## Nikogo nie ma: oszczędzanie prądu

- Potrzebny sensor. Recompile i `refresh` ustawiają jego zasięg na cały statek i 20 m dookoła (`NearMargin`, sensor sięga najwyżej 50 m w każdą stronę) oraz włączają wykrywanie graczy, właściciela, sojuszników i małych statków. Człowiek liczy się tylko na statku i do 2,5 m od niego (`SensorMargin`). Liczy też to, co stoi na tłokach i rotorach, w położeniu z chwili Recompile. Po rozbudowie statku albo wysunięciu tłoka daj `refresh`. Sensor z `Ignore` w nazwie zostaje w spokoju i skrypt go nie używa.
- Gdy przez 30 s (`AwayDelay`) nikt nie siedzi w fotelu i sensor nikogo nie widzi, skrypt wyłącza światła, wykrywacz rud, panele LCD i kuchnię oraz ustawia górę statku do słońca (jak `gora`).
- Dalej działa wszystko inne: survival kit, farmy, zbiorniki, generator, silniki, beacon, antena.
- Ktoś wraca albo siada: w ciągu sekundy włączają się te bloki, które wyłączył skrypt, i wraca poprzedni tryb słońca. To, co było wyłączone wcześniej, zostaje wyłączone. Skrypt pamięta to także po Recompile i restarcie serwera.
- **Rafinerie i assemblery pracują dalej.** Stają dopiero, gdy bateria spadnie poniżej 20% (`EcoOff`) i żaden reaktor nie ma uranu (przy `ReactorControl = false` liczy się tylko włączony). Ruszają przy 40% (`EcoOn`) albo gdy w reaktorze pojawi się uran. Panel PB pisze wtedy `brak energii na rafinerie`. Bez działającej baterii i bez uranu stoją cały czas. Blok z `Ignore` w nazwie pracuje zawsze.
- Bez sensora, z wyłączonym, zniszczonym albo bez wykrywania graczy nic się nie wyłącza. Gdy sensorowi zabraknie prądu, zostaje tak, jak było (żeby światła i reszta nie dobiły baterii), a siadając w fotelu, włączasz wszystko. Wróg w zasięgu nie liczy się jako osoba. `AwayControl = false` wyłącza całość.
- Panel PB: `Ludzie: sensor 1, fotele 0`.

### Dokowanie koparki: statek stoi

- Gdy sensor widzi mały statek do 20 m od Twojego (`NearMargin`), skrypt przestaje obracać statek do słońca, także gdy nikogo nie ma. Panel PB pisze `Slonce: podlatuje maly statek`.
- Wraca do słońca 5 s po zadokowaniu albo odlocie. Zadokowanej koparki sensor nie zgłasza, więc statek obraca się razem z nią.
- Mały statek, który od 2 minut (`NearSec`) nie przesunął się o 1 m, liczy się jako zaparkowany i nie wstrzymuje obrotu. Gdy ruszy, statek znowu staje. Po Recompile skrypt liczy te 2 minuty od nowa. **Jeśli zawiśniesz koparką na dłużej niż 2 min, poczekaj z dokowaniem, aż statek stanie.**
- Skrypt nie odróżnia koparki od innego małego statku. Kogo sensor w ogóle zgłasza, decydują jego przełączniki `Detect Neutral` i `Detect Enemy`.
- Obrót sterowany ręcznie i ucieczka bloku AI działają jak zawsze. `NearControl = false` wyłącza całość.

### Porty dronów spawających

Nic nie ustawiasz: baza sama daje każdemu dronowi z `src/WelderDrone` jego własny connector i mówi mu, gdzie on jest.

- **Dronów może być kilka, na tym samym kanale.** Baza rozpoznaje każdego po jego PB i connectorze i odpowiada tylko jemu. Potrzeba tylu connectorów, ile dronów i statków ma stać naraz.
- Port drona, który odleciał, czeka na niego. Drugi dron dostaje go dopiero, gdy nie ma innego wolnego.

- Nie musisz dokować ręcznie, żeby je poznać. Dron pyta, baza odpowiada pozycją portu. Oba PB muszą mieć tego samego właściciela albo frakcję.
- Gdy inny statek zajmie port drona, baza wybiera inny wolny connector i od razu podaje go dronowi. Jeśli dron jest już tuż przed portem, najpierw się wycofuje.
- Baza wybiera tylko sprawne, włączone, pełnowymiarowe connectory na tym samym gridzie co kokpit, z wolnym wylotem (sprawdza swój kadłub i zadokowane statki). Connector z `Ignore` w nazwie pomija. Wylot sprawdza też przed odlotem i w trakcie podejścia: gdy obok zadokuje statek, który go zasłania, dron nie rusza, wycofuje się albo, gdy droga powrotna też jest zasłonięta, staje i czeka. Statków, które tylko obok latają albo stoją, **nie widzi**.
- Zadokowany statek innego gracza, do którego nie masz dostępu, baza widzi tylko częściowo: sam grid z connectorem, bez części na tłokach i rotorach.
- Blok po skosie tuż przy connectorze (np. czujnik) nie przeszkadza, dron ustawia się równo z kratką statku. Gdy blok wystaje z boku albo dalej, baza da ten connector dopiero, gdy raz ręcznie zadokujesz tam drona. Dron pamięta do 10 takich portów.
- Gdy nie ma wolnego portu, linia `Port dla ...:` mówi, co jest nie tak z pozostałymi (`zajety`, `wylaczony`, `uszkodzony`, `ma zasloniety wylot`). Zwolniony port dron dostaje w kilka sekund.
- **Po przebudowie statku kliknij Recompile.** Nowych connectorów, rotorów i tłoków skrypt sam nie szuka.
- Gdy dron prosi o miejsce, baza przestaje obracać statek do słońca. Nie daje zgody, gdy sterujesz statkiem albo leci nim blok AI.
- Każdy dron ma na panelu PB swoją linię `Port dla <nazwa grida>:` z connectorem i powodem, jeśli czeka. Zanim pierwszy raz zadokuje, nazywa się tam po prostu `drona`.
- Antena dostaje co najmniej 2 km zasięgu (`DroneRange`) na starcie i przy Recompile, chyba że ma `Ignore` w nazwie. Kanał (`DroneChannel`) musi być taki sam jak `Channel` w skrypcie drona. `DronePort = false` wyłącza port drona.

### Naprawa statku przez drona

Statek sam znajduje swoje uszkodzone bloki i prosi drona z `src/WelderDrone` o naprawę. Kod jest w `src/Modules/Service.cs`, w grze to dalej jeden skrypt i jeden PB.

- Sprawdza bloki co 10 s, po kawałku. Kolejność: zasilanie, silniki i żyroskopy, connectory, anteny, reszta. Zadrapania poniżej 1% pomija, tak jak bloki z `Ignore` w nazwie.
- Dron przylatuje tylko, gdy statek stoi. Gdy ruszysz albo siądziesz za sterami i zaczniesz lecieć, dron cofa się i wraca do portu.
- Podczas naprawy statek nie obraca się do słońca, a inne statki czekają z dokowaniem. Gdy któryś czeka 3 minuty (`RepairWaitSec`), dron robi przerwę i go wpuszcza.
- Panel PB: `Naprawa: do zespawania 3`, pod spodem blok i co robi dron. `Do naprawy recznie: ...` podaje przy bloku powód: `(zabudowany)` = z żadnej strony nie ma wolnego przelotu, `(zaslania statek w porcie albo czesc ruchoma)`, `(dron nie dal rady)` = próbował i nic nie przybyło; bez powodu = brakuje części. Bez części próbuje znowu co 5 min. Przelot to 2 x 2 kratki (5 x 5 m): przy ścianie dron leci odsunięty od niej o 0,8 m.
- **Uszkodzonego pancerza, który jeszcze stoi, gra nie pokazuje skryptowi.** Ten naprawiasz sam.
- `RepairAsk = false` wyłącza całość.

### Drony kilku właścicieli

- Uszkodzony blok naprawia dron tego gracza, do którego blok należy.
- Gdy właściciel nie ma drona na dyżurze (komenda `start`) albo jego dron milczy od minuty, leci pierwszy wolny.
- Dron kolegi się ładuje: jego bloki czekają, a Twój dron robi w tym czasie swoje. Panel: `Nazwa bloku, czeka na drona wlasciciela`.
- Właściciel drona to właściciel jego PB.
- Baza i drony umawiają się na wspólnym kanale frakcji `SWFNet` ([opis](../../docs/net-protocol.md)). **Statek i wszystkie drony wgraj razem:** dron ze starym skryptem nie dostanie naprawy.
- Zniszczony blok odbudowuje dron poprzedniego właściciela, o ile skrypt widział ten blok od ostatniego Recompile. Inaczej dron właściciela PB statku. Nowy blok należy do właściciela drona, który go postawił.
- Pancerz nie ma właściciela, więc leci pierwszy wolny.

### Odbudowa zniszczonych bloków

Dron stawia od nowa bloki, których już nie ma, także pancerz. Potrzebuje projektora na statku.

1. Postaw projektor na głównym gridzie statku (tym z kokpitem). Odepnij zadokowane statki i zapisz blueprint sprawnego statku (Ctrl+B).
2. Wczytaj ten blueprint do projektora. Przesunięcie i obrót skrypt ustawi sam.
3. `python tools/bplist.py "<nazwa blueprintu>"` i wklej schowek do Custom Data **PB statku**. Recompile.

- Panel PB: `Zniszczone: 4` i powód, jeśli dron nie może budować. Pusto = wszystko stoi.
- Najpierw kończy zaczęte bloki, potem według ważności jak przy naprawie. Pancerz na końcu.
- Blok zdjęty celowo też wróci. Po przebudowie statku zrób nowy blueprint i nową listę albo ustaw `Rebuild = false`.
- Projektora i PB dron nie odbuduje, gdy zginą: bez nich nie ma projekcji ani skryptu. Osobnych gridów na rotorach i tłokach też nie.
- Po Recompile w trakcie spawania pancerza jedna płyta może zostać niedospawana, bo gra nie mówi, czy pancerz jest gotowy.

### Porty dla innych statków

Baza podaje wolny port każdemu statkowi Twojemu albo z Twojej frakcji, którego skrypt pyta na kanale `PaoloDock` (razem z dronami najwyżej 12). Gotowy moduł radia dla takiego statku: `src/Modules/DockRadio.cs`, instrukcja dla agenta albo autora skryptu: [docs/dock-protocol.md](../../docs/dock-protocol.md).

- Koparka `Minerek` z [SEAI](https://github.com/Zbig281/SEAI) używa tego samego protokołu: działa z tą bazą bez zmian, `DockChannel` po obu stronach to `PaoloDock`.
- `DockCheckClearance = false`: innym statkom skrypt nie odmawia portu przez zasłonięty wylot, bo zgrubny obrys odrzucał też dobre porty. Prześwit sprawdzasz sam. Drony spawające mają tę kontrolę zawsze.
- **Ekran portów:** panel LCD z `[SEAI] DOK` w nazwie, na tym samym gridzie co PB. Pokazuje, kto stoi w porcie, kto podchodzi, kto czeka i dlaczego. Nowy panel skrypt znajduje w ciągu 10 s. Gaśnie razem z innymi, gdy nikogo nie ma na statku. Autor: Zbig281 ([SEAI](https://github.com/Zbig281/SEAI)), moduł `src/Modules/DockLcd.cs`.
- Zasady wyboru są te same co dla drona, tylko baza sprawdza wylot na szerokość i długość danego statku.
- Mały port (`LargeBlockInsetConnectorSmall`) dostają tylko statki z małym connectorem, np. dron z `src/AssaultDrone`, i tylko takie porty. Statki z pełnym connectorem i drony spawające małego portu nie dostaną.
- Port, który ma dron, nie jest dawany innym, dopóki baza słyszy drona. Dwa drony i koparka to trzy connectory.
- Dokuje albo odlatuje jeden statek naraz, pozostałe czekają. Kto przez 2 min nie wejdzie w korytarz, traci kolej.
- Linia `Port dla <statek>:` na panelu PB mówi, który port dostał i dlaczego czeka. `DockPort = false` wyłącza całość.

### Ucieczka przed wrogiem (bloki AI)

- W trybie oszczędnym skrypt włącza blok AI Move (Flight), żeby blok AI Defensive mógł odlecieć statkiem. Gdy ktoś wraca albo siada, Move się wyłącza, w ciągu sekundy. Move włączony ręcznie wcześniej zostaje włączony.
- O tym, kiedy i dokąd uciekać, decyduje blok Defensive. Skrypt nie zmienia jego ustawień. `Flee trigger`: `Always` = ucieka, gdy wykryje pasujący statek w promieniu 2500 m; `When target locked` = dopiero gdy wróg namierzy statek; `When taking damage` = gdy statek dostaje obrażenia.
- Oba bloki muszą mieć włączone `AI Behavior`, a Defensive musi być włączony. Skrypt tego nie sprawdza dla `AI Behavior`.
- Podczas ucieczki skrypt nie obraca statku (zwalnia Override żyroskopu), dalej tylko dopasowuje moc żyroskopu do masy. Do słońca wraca 5 s po jej końcu. Zniszczony w ucieczce sensor jej nie przerywa.
- Skrypt nie włącza Move, a włączony przez siebie wyłącza, gdy coś trzyma statek: zablokowane podwozie, stacja albo zadokowany mały statek, który sam się czegoś trzyma. Zwykłe zadokowanie koparki nie przeszkadza. Move włączony ręcznie działa dalej także po zadokowaniu, wyłącz go wtedy sam.
- **Uwaga:** gdy wyjdziesz poza zasięg sensora, statek może odlecieć bez Ciebie. Jeśli siedzisz w koparce, zabierze ją ze sobą tylko zadokowaną.
- Panel PB: `Ucieczka: gotowa`, `czeka, az nikogo nie bedzie`, `LECI` albo `nie, ...` z powodem. Blok Move z `Ignore` w nazwie zostaje w spokoju, a `AwayFlee = false` wyłącza całość.

## Butle H2 i O2

- Recompile i `refresh` włączają Auto-Refill we wszystkich zbiornikach statku.
- Co 10 s skrypt przenosi butle z kontenerów statku do działającego zbiornika ich gazu z włączonym Auto-Refill. Tam się napełniają i zostają, więc pełne bierzesz prosto ze zbiornika. Butli z Twojego ekwipunku nie widzi: puste włóż do dowolnego kontenera. Butli z innych bloków (generator, kokpit, assembler) nie rusza.
- Mieści się 6 butli H2 (`LargeHydrogenTankSmall`) i 33 O2. Panel PB pokazuje `Butle: 4 w zbiornikach, 0 poza`. "Poza" to wszystkie butle na statku, które nie są w zbiorniku. Przyczyna to np. brak miejsca, brak połączenia przenośnikami, pusty lub wyłączony zbiornik, wyłączony Auto-Refill, butla w innym bloku niż kontener, `Ignore` w nazwie albo `BottleControl = false`.
- Zbiornik lub kontener z `Ignore` w nazwie zostaje w spokoju, a `BottleControl = false` wyłącza całość.

## Reaktor (zapas mocy)

- Włącza się sam, gdy panele dają mniej, niż statek zużywa, i baterie spadną poniżej 40% (`ReactorOn`). Liczą się tylko te, które mogą zasilać statek: włączone i nie na Recharge. Krótkie braki, np. przy obrocie, pokrywa bateria, żeby nie palić uranu.
- Wyłącza się przy 70% baterii (`ReactorOff`) albo gdy panele wystarczają od minuty. W trakcie pracy zasila statek i ładuje baterie.
- Baterie zostaw na Auto. Bez naładowanej, działającej baterii reaktor jest włączony stale (`brak baterii`), bo nagły cień zgasiłby statek razem z PB. To samo, gdy energii w bateriach jest na mniej niż 15 s (`bateria prawie pusta`). Panele i tak idą pierwsze, więc uran schodzi tylko na to, czego nie dadzą.
- Uran bierze gra przenośnikiem (Use Conveyor w reaktorze). Panel PB pokazuje `Reaktor: wyl, panele starcza, 0 kW, uran 12.0 kg`, a ekran ENERGIA w kokpicie wiersz `reaktor`. `brak uranu` = nie ma go w samym reaktorze.
- Działa też w trybie oszczędnym. Reaktor przełączony ręcznie skrypt cofa, chyba że ma `Ignore` w nazwie albo `ReactorControl = false` (panel PB pisze wtedy `sterowanie reczne`).

## Zapas komponentów (assembler)

- Gdy kolejka assemblera jest pusta, skrypt dokłada do 3 małych partii tego, czego najbardziej brakuje. Sprawdza co 10 s. Twoje zlecenia mają pierwszeństwo: dopóki coś jest w kolejce, skrypt nic nie dokłada.
- **Kilka assemblerów:** ten, który nie ma nic do roboty, bierze połowę każdej pozycji z kolejki innego, także z Twoich zleceń. Wystarczy więc zlecić wszystko jednemu. Dopiero gdy nie ma czego podzielić, robi zapas. Nie bierze więcej, niż pozwalają sztabki, więc bez platyny nie utkną oba na Thrust. Rzeczy spoza listy skryptu (amunicja, narzędzia) dzieli, gdy właśnie są robione. Wyłączonego assemblera nie włącza.
- Tryb współpracy (`Cooperative Mode`) nie jest potrzebny i nie przeszkadza. Sam działa słabo: gra losuje, od kogo wziąć pracę, i trafia też na kuchnię i survival kit.
- **Cel zależy od ładowni:** komponenty mają zająć najwyżej 10% kontenerów (`StockShare`), ale nie więcej niż 5 zestawów (`StockSets`, ok. 22 t). Przy pełnych 5 zestawach to 500 Steel Plate i 100 Metal Grid. Zestaw to m.in. 100 Steel Plate, 60 Construction, 40 Interior Plate, 20 Metal Grid, 15 Motor. Skład zmienisz w `StockList`, 0 = nie robić. Thrust, Medical, Superconductor, Gravity Generator i Explosives są na 0. Reactor Components (cel 100 przy 5 zestawach) potrzebują srebra: 5 kg na sztukę, a srebro robi tylko duża Refinery.
- **Dopasowanie do surowców:** jedna partia bierze najwyżej połowę sztabek danego metalu. Gdy na coś brakuje metalu, skrypt robi resztę i pokazuje w panelu PB `Brakuje: Cobalt (MetalGrid)`. Liczy tylko gotowe sztabki, nie rudę. Sztabki z survival kitu liczy, gdy trafią do kontenera (patrz Opróżnianie).
- Liczy komponenty na całym statku, także w assemblerze. Zadokowanej koparki nie liczy.
- Zapasu nie robi, gdy kontenery są pełne w 90% albo bateria jest poniżej 20%. To, co już jest w kolejkach, dzieli dalej. W trybie oszczędnym działa dalej.
- Poza podziałem między assemblery skrypt nie usuwa niczego z kolejki. Gdy zlecenie nie rusza przez 2 minuty, panel PB pokazuje `assembler stoi na ...`: dowieź sztabki albo skasuj je sam. Do tego czasu ten assembler nie dostaje nowych partii.
- **Opróżnianie:** raz na minutę skrypt przenosi gotowe produkty z assemblerów i rafinerii do kontenerów, a gdy wyjście jest pełne w połowie, w ciągu 10 s. Z survival kitu zabiera same sztabki: assembler może ich stamtąd nie dosięgać, więc zapas liczy je dopiero w kontenerze. Komponenty idą najpierw do kontenera z `Component` w nazwie, sztabki do takiego z `Ingot`, inaczej tam, gdzie jest najwięcej miejsca. Co się nie zmieści, idzie do następnego kontenera. Panel PB pokazuje `Zapchane: ...`, gdy coś mimo to zostaje w bloku, bo nie ma miejsca albo przenośnika. `UnloadControl = false` wyłącza.
- Nic nie zleca survival kitowi i kuchni ani nie dotyka assemblera z `Ignore` w nazwie. Assemblerowi w trybie rozbierania albo powtarzania nic nie zleca i nic nie zabiera. `StockControl = false` wyłącza zlecanie produkcji i podział. Opróżnianiem steruje osobno `UnloadControl`.

## Kabina

- Siadasz w fotelu: drzwi się zamykają, za każdym razem. Do tego czasu wentylator jest wyłączony, tlen rusza dopiero, gdy wszystkie drzwi są naprawdę zamknięte. Zablokowane drzwi = brak tlenu, a skrypt dalej próbuje je zamknąć.
- Wstajesz: po 2 s (`CabinDelay`) wentylator odsysa tlen do zbiornika. Drzwi zostają zamknięte, otwierasz je sam. **Zamknij hełm, zanim wstaniesz.**
- Skrypt działa tylko w chwili siadania i wstawania, pomiędzy możesz przełączać drzwi i wentylator ręcznie. Recompile przy pustym fotelu niczego nie rusza.
- Domek na ekranie gazu: tlen w %, `drzwi` (nie są zamknięte), `dziura`, `pelny zb.`, `brak zb.`, `brak` (nie ma działającego wentylatora). Pełny opis jest w panelu PB, wiersz `Kabina`: `zamyka drzwi`, `drzwi otwarte`, `nieszczelna` (dziura w kadłubie), `tlen 100%`, `odsysa 40%`, `bez tlenu`, `zbiornik pelny` (pełny zbiornik O2 nie przyjmie tlenu, kabina się nie opróżni), `brak zbiornika` (żaden zbiornik O2 nie działa).
- Dotyczy wszystkich drzwi i wentylatorów statku. Te z `Ignore` w nazwie zostają w spokoju, a `CabinControl = false` wyłącza całość.

## Sprawdzone

W symulatorze (prawdziwy skrypt, atrapa statku): szukanie słońca, cień, oddawanie sterów, hamowanie, generator, kabina, moc żyroskopu, włączanie żyroskopu i zdejmowanie ręcznego Override, jedzenie, butle, tryb oszczędny, ekran survival kitu, ucieczka (bloki AI jako atrapy), zapas komponentów, opróżnianie, reaktor, wolne ekrany, podlatujący mały statek, praca rafinerii bez ludzi, brak bloków.

W grze: skrypt się kompiluje i działa, kabina (drzwi, tlen), obrót do słońca w trybie `gora`, `odwroc`, obrót z zadokowaną koparką, moc żyroskopu, włączanie żyroskopu i zdejmowanie ręcznego Override, podział kolejki między assemblery, ekrany z ikonkami, tankowanie butli, pasek postępu alg, tryb oszczędny z sensorem, ekran survival kitu i włączanie bloku AI Move w trybie oszczędnym też. Do sprawdzenia w grze: odczyt produkcji alg na godzinę, prawdziwa ucieczka przed wrogiem, ekrany PB i kuchni, opróżnianie rafinerii, assemblera i survival kitu, uzupełnianie zapasu komponentów, reaktor, postój przy dokowaniu koparki, praca rafinerii i assemblera bez ludzi.
