# TrafficControl

Kontrola lotów dużej siatki, stacji albo statku, w osobnym bloku programowalnym: porty dla dronów spawających i innych statków, ekrany kontroli lotów, wzywanie drona do napraw i łącze laserowe ze scoutem. Kod wyjęty ze StartShip i StartShipBase 2026-12-29, żeby tamte skrypty zajmowały się tylko statkiem.

Stan 2026-12-29: kompiluje się i przechodzi kompilator gry. **W grze w tej postaci jeszcze nie uruchomiony.** Ten sam kod portów i napraw działał wcześniej w StartShip.

## Wgranie

1. Zadokuj wszystkie drony spawające do bazy. Dron poza bazą pamięta stary PB i nie dostanie portu, dopóki nie zadokuje.
2. `python tools/pbmin.py src/TrafficControl/Program.cs` i wklej do **nowego** bloku programowalnego na głównej siatce (tej z kokpitem), Recompile.
3. Jeśli stary PB ma w Custom Data listę bloków do odbudowy (zaczyna się od `WDL1`), przenieś ją do Custom Data PB z TrafficControl i kliknij tam Recompile. Bez niej dron nie odbuduje zniszczonych bloków.
4. Wgraj nową wersję StartShip albo StartShipBase do starego PB (`python tools/pbmin.py src/StartShip/Program.cs`), Recompile. Stara wersja też dawała porty: dwa skrypty naraz kłócą się o te same statki.
5. Jeśli na bazie jest PB z `src/ShipLaser`, usuń go: łącze laserowe trzyma teraz TrafficControl (`LaserBase`).

Przy starcie i co 30 s skrypt sam znajduje connectory, anteny, anteny laserowe i ekrany. Antenie radiowej daje co najmniej 2 km (`DroneRange`), chyba że ma `Ignore` w nazwie. Komenda `refresh` szuka bloków od razu.

## Co robi

- **Porty:** każdy dron i statek, który zapyta, dostaje własny connector. Protokół: `docs/dock-protocol.md`.
- **Naprawy:** znajduje uszkodzone bloki tej siatki i woła drona z `src/WelderDrone`. Protokół: `docs/net-protocol.md`.
- **Laser:** strona "baza" łącza ze scoutem z `src/ShipLaser`; po zgłoszeniu wroga wzywa drony bojowe. Opis: `docs/laser-protocol.md`.
- **Ekrany:** pisze na ekranie własnego PB i na ekranach kontroli lotów. Ekranów innych PB nie rusza.
- **Statek, który się obraca** (StartShip): gdy ktoś dokuje, skrypt mówi to StartShip i ten przestaje obracać statek.
- **Stacja** daje zgodę od razu. **Statek** daje ją tylko ze sprawnym kokpitem na siatce connectora, gdy nikt nie steruje i nie leci blok AI.

## Obciążenie serwera

Serwery z limiterem skryptów wyłączają blok programowalny, który średnio liczy za długo (komunikat "has overheated due to excessive usage"). Skrypt pilnuje tego sam:

- **Limit `CpuMs`** (domyślnie 0.15 ms na cykl): po drogim cyklu następne są pomijane, aż średnia wróci pod limit. Skrypt odpowiada wtedy statkom rzadziej, ale działa dalej. Po jednym bardzo drogim cyklu pomija najwyżej 12 kolejnych (2 s).
- **Czuwanie:** gdy nic się nie dzieje (nikt nie dokuje, nie ma naprawy, łącza laserowego ani zamówienia statku), skrypt pracuje raz na sekundę zamiast 6 razy. Wiadomość radiowa budzi go od razu. W czuwaniu przegląd uszkodzeń dużej bazy trwa dłużej (15 bloków na sekundę).
- **Zmiana limitu:** linia `CpuMs=0.3` w Custom Data tego bloku (czytana co 30 s albo po komendzie `refresh`); `CpuMs=0` wyłącza limit. Progu serwera gra nie podaje skryptowi, zna go admin.
- **Odczyt:** w konsoli bloku jest linia `CPU: srednio ... ms na cykl, limit ..., szczyt ... ms, pominiete ... % cykli`. Jeśli serwer nadal wyłącza blok, zmniejsz `CpuMs`.

## Porty dronów spawających

Nic nie ustawiasz: baza sama daje każdemu dronowi z `src/WelderDrone` jego własny connector i mówi mu, gdzie on jest.

- **Dronów może być kilka, na tym samym kanale.** Baza rozpoznaje każdego po jego PB i connectorze i odpowiada tylko jemu. Potrzeba tylu connectorów, ile dronów i statków ma stać naraz.
- Port drona, który odleciał, czeka na niego. Drugi dron dostaje go dopiero, gdy nie ma innego wolnego.

- Nie musisz dokować ręcznie, żeby je poznać. Dron pyta, baza odpowiada pozycją portu. Oba PB muszą mieć tego samego właściciela albo frakcję.
- Gdy inny statek zajmie port drona, baza wybiera inny wolny connector i od razu podaje go dronowi. Jeśli dron jest już tuż przed portem, najpierw się wycofuje.
- Baza wybiera tylko sprawne, włączone, pełnowymiarowe connectory na tym samym gridzie co kokpit, z wolnym wylotem (sprawdza swój kadłub i zadokowane statki). Connector z `Ignore` w nazwie pomija. Wylot sprawdza też przed odlotem i w trakcie podejścia: gdy obok zadokuje statek, który go zasłania, dron nie rusza, wycofuje się albo, gdy droga powrotna też jest zasłonięta, staje i czeka. Statków, które tylko obok latają albo stoją, **nie widzi**.
- Zadokowany statek innego gracza, do którego nie masz dostępu, baza widzi tylko częściowo: sam grid z connectorem, bez części na tłokach i rotorach.
- Blok po skosie tuż przy connectorze (np. czujnik) nie przeszkadza, dron ustawia się równo z kratką statku. Gdy blok wystaje z boku albo dalej, baza da ten connector dopiero, gdy raz ręcznie zadokujesz tam drona. Dron pamięta do 10 takich portów.
- Gdy nie ma wolnego portu, linia `Port dla ...:` mówi, co jest nie tak z pozostałymi (`zajety`, `wylaczony`, `uszkodzony`, `ma zasloniety wylot`). Zwolniony port dron dostaje w kilka sekund.
- Nowe connectory, rotory i tłoki skrypt znajduje sam co 30 s; komenda `refresh` robi to od razu.
- Gdy dron prosi o miejsce, baza przestaje obracać statek do słońca. Nie daje zgody, gdy sterujesz statkiem albo leci nim blok AI.
- Każdy dron ma na panelu PB swoją linię `Port dla <nazwa grida>:` z connectorem i powodem, jeśli czeka. Zanim pierwszy raz zadokuje, nazywa się tam po prostu `drona`.
- Antena dostaje co najmniej 2 km zasięgu (`DroneRange`) na starcie i przy Recompile, chyba że ma `Ignore` w nazwie. Kanał (`DroneChannel`) musi być taki sam jak `Channel` w skrypcie drona. `DronePort = false` wyłącza port drona.

## Naprawa statku przez drona

Statek sam znajduje swoje uszkodzone bloki i prosi drona z `src/WelderDrone` o naprawę. Kod jest w `src/Modules/Service.cs`, w grze to dalej jeden skrypt i jeden PB.

- Sprawdza bloki co 10 s, po kawałku. Kolejność: zasilanie, silniki i żyroskopy, connectory, anteny, reszta. Zadrapania poniżej 1% pomija, tak jak bloki z `Ignore` w nazwie.
- Dron przylatuje tylko, gdy statek stoi. Gdy ruszysz albo siądziesz za sterami i zaczniesz lecieć, dron cofa się i wraca do portu.
- Podczas naprawy statek nie obraca się do słońca, a inne statki czekają z dokowaniem. Gdy któryś czeka 3 minuty (`RepairWaitSec`), dron robi przerwę i go wpuszcza.
- Panel PB: `Naprawa: do zespawania 3`, pod spodem blok i co robi dron. `Do naprawy recznie: ...` podaje przy bloku powód: `(zabudowany)` = z żadnej strony nie ma wolnego przelotu, `(zaslania statek w porcie albo czesc ruchoma)`, `(dron nie dal rady)` = próbował i nic nie przybyło; bez powodu = brakuje części. Bez części próbuje znowu co 5 min. Przelot to 2 x 2 kratki (5 x 5 m): przy ścianie dron leci odsunięty od niej o 0,8 m.
- **Uszkodzonego pancerza, który jeszcze stoi, gra nie pokazuje skryptowi.** Ten naprawiasz sam.
- `RepairAsk = false` wyłącza całość.

### Statki zadokowane do bazy

- Baza zgłasza dronowi też uszkodzone bloki dużych statków, które stoją w jej portach. Statek nie potrzebuje do tego skryptu. Najpierw naprawiana jest baza, potem statki. Nazwa na panelu ma w nawiasie statek: `Bateria (Koparka)`.
- Musisz mieć dostęp do bloków statku (Twoje albo udostępnione frakcji). Zniszczonych bloków baza na statku nie odbuduje. Małej siatki, części na tłokach i rotorach oraz dronów spawających nie rusza.
- **Baza i dron muszą mieć nowy skrypt.** Bez tego panel pokazuje `czeka na drona z nowym skryptem`.
- **Nie odlatuj ręcznie, gdy dron spawa Twój statek.** Dron wycofa się sam, ale nie wie, dokąd lecisz. Statek, który prosi o wylot przez radio, dostaje pierwszeństwo od razu.
- Statek, który ma własnego drona, naprawia się sam: baza go pomija.
- `Ignore` w nazwie connectora statku wyłącza go z naprawy. `RepairDocked = false` wyłącza wszystkie zadokowane statki.

## Drony kilku właścicieli

- Uszkodzony blok naprawia dron tego gracza, do którego blok należy.
- Gdy właściciel nie ma drona na dyżurze (komenda `start`) albo jego dron milczy od minuty, leci pierwszy wolny.
- Dron kolegi się ładuje: jego bloki czekają, a Twój dron robi w tym czasie swoje. Panel: `Nazwa bloku, czeka na drona wlasciciela`.
- Właściciel drona to właściciel jego PB.
- Baza i drony umawiają się na wspólnym kanale frakcji `SWFNet` ([opis](../../docs/net-protocol.md)). **Statek i wszystkie drony wgraj razem:** dron ze starym skryptem nie dostanie naprawy.
- Zniszczony blok odbudowuje dron poprzedniego właściciela, o ile skrypt widział ten blok od ostatniego Recompile. Inaczej dron właściciela PB statku. Nowy blok należy do właściciela drona, który go postawił.
- Pancerz nie ma właściciela, więc leci pierwszy wolny.

## Odbudowa zniszczonych bloków

Dron stawia od nowa bloki, których już nie ma, także pancerz. Potrzebuje projektora na statku.

1. Postaw projektor na głównym gridzie statku (tym z kokpitem). Odepnij zadokowane statki i zapisz blueprint sprawnego statku (Ctrl+B).
2. Wczytaj ten blueprint do projektora. Przesunięcie i obrót skrypt ustawi sam.
3. `python tools/bplist.py "<nazwa blueprintu>"` i wklej schowek do Custom Data **PB z TrafficControl** (nie PB ze StartShip). Recompile.

- Panel PB: `Zniszczone: 4` i powód, jeśli dron nie może budować. Pusto = wszystko stoi.
- Najpierw kończy zaczęte bloki, potem według ważności jak przy naprawie. Pancerz na końcu.
- Blok zdjęty celowo też wróci. Po przebudowie statku zrób nowy blueprint i nową listę albo ustaw `Rebuild = false`.
- Projektora i PB dron nie odbuduje, gdy zginą: bez nich nie ma projekcji ani skryptu. Osobnych gridów na rotorach i tłokach też nie.
- Po Recompile w trakcie spawania pancerza jedna płyta może zostać niedospawana, bo gra nie mówi, czy pancerz jest gotowy.

## Zapas dla statków

W grze jeszcze nie sprawdzone, tylko w symulatorze.

Statek albo dron może przez radio powiedzieć bazie, ile amunicji albo części chce zabrać (wiadomość `ZAPAS`, opis w `docs/net-protocol.md`). Może to zrobić już w drodze powrotnej, więc towar czeka, gdy zadokuje.

- Baza liczy, ile ma w kontenerach, na wyjściach montowni i w kolejkach. Kontener bez przenośnika do portu się nie liczy. Jeden statek dostanie najwyżej `StockMost` (5000) sztuk jednego rodzaju. Zleca montowni tylko to, czego brakuje, i tylko raz.
- Gotowy towar przekłada z montowni do kontenera.
- Montownia z `Ignore` w nazwie, w pętli, w trybie współpracy albo rozbiórki i Survival Kit nie dostaje zleceń.
- Na ekranie PB: `ZAPAS dla statkow: LargeCalibreAmmo 30/100 +70 w kolejce`. `nie zrobie` znaczy, że żadna montownia nie zna receptury. `montownie nie biora zlecen` znaczy, że te, które ją znają, są wyłączone, w pętli albo w trybie współpracy.
- `StockOn = false` w CONFIG wyłącza to.

## Porty dla innych statków

Baza podaje wolny port każdemu statkowi Twojemu albo z Twojej frakcji, którego skrypt pyta na kanale `PaoloDock` (razem z dronami najwyżej 12). Gotowy moduł radia dla takiego statku: `src/Modules/DockRadio.cs`, instrukcja dla agenta albo autora skryptu: [docs/dock-protocol.md](../../docs/dock-protocol.md).

- Koparka `Minerek` z [SEAI](https://github.com/Zbig281/SEAI) używa tego samego protokołu: działa z tą bazą bez zmian, `DockChannel` po obu stronach to `PaoloDock`.
- `DockCheckClearance = false`: innym statkom skrypt nie odmawia portu przez zasłonięty wylot, bo zgrubny obrys odrzucał też dobre porty. Prześwit sprawdzasz sam. Drony spawające mają tę kontrolę zawsze.
- **Ostrzeżenia dronów obronnych:** dron z `src/AssaultDrone` nadaje nazwę, pozycję i powód, gdy zaczyna odliczanie do autodestrukcji (kanał `PaoloDrone.lost`). To ostrzeżenie, nie potwierdzenie straty: dron może odliczanie przerwać, gdy odzyska kontakt albo awaria ustąpi. Ekran PB i panel terminala pokazują 4 ostatnie przez godzinę: `Dron <nazwa>: <powód>, <odległość> m, <ile temu>`. Baza nic dronowi nie odsyła.
- **Ekran portów:** panel LCD z `[SEAI] DOK` w nazwie, na tym samym gridzie co PB. Pokazuje, kto stoi w porcie, kto podchodzi, kto czeka i dlaczego. Na jednej stronie mieści się 9 statków, każdy w dwóch krótkich liniach: nazwa i wiek ostatniego zgłoszenia, pod nimi stan i port albo powód odmowy. Ikony: złącze = zadokowany, strzałka = podchodzi, zegar = czeka, słupki = brak sygnału, kropka = tylko łączność (statek o nic nie prosi). Strony zmieniają się co 8 s dopiero powyżej 9 statków. Nowy panel skrypt znajduje w ciągu 10 s. Gaśnie razem z innymi, gdy nikogo nie ma na statku. Autor: Zbig281 ([SEAI](https://github.com/Zbig281/SEAI)), moduł `src/Modules/DockLcd.cs`.
- Zasady wyboru są te same co dla drona, tylko baza sprawdza wylot na szerokość i długość danego statku.
- Mały port (`LargeBlockInsetConnectorSmall`) dostają tylko statki z małym connectorem, np. dron z `src/AssaultDrone`, i tylko takie porty. Statki z pełnym connectorem i drony spawające małego portu nie dostaną.
- **Kilka baz obok siebie:** wpisz w Custom Data tego PB linię `DockChannel=TwojaNazwa` i tę samą linię w Custom Data PB każdego swojego statku. Baza odpowiada wtedy tylko swoim statkom, a statek słucha tylko swojej bazy. Bez linii działa kanał z CONFIG. Linia przetrwa wklejenie nowej wersji skryptu. Baza czyta ją co 30 s, statek przy Recompile. Dron spawający też potrzebuje tej linii, żeby dostać port. Wezwania do naprawy idą dalej wspólnym kanałem.
- **Kolejność portów:** statek dostaje najciaśniejszy wolny port, w którym się mieści, więc porty z dużą przestrzenią zostają dla dużych statków. Small grid dostaje najpierw porty z `[SMALL]`, dopiero potem pozostałe. Baza sama mierzy wolne miejsce przed każdym connectorem: do 20 m na boki (`RoomWide`) i 40 m w przód (`RoomDeep`), tylko na gridzie connectora (bez części na rotorach i tłokach, bez zadokowanych statków). Statek podaje swoją szerokość i długość w pytaniu o port. Pomiar jest zgrubny i ustala tylko kolejność: port, w którym statek według pomiaru się nie mieści, jest proponowany na końcu, ale nie jest odmawiany. Po Recompile pomiar jednego portu trwa do około minuty, do tego czasu porty idą w kolejności z terminala; pomiar jest powtarzany co 10 minut (`RoomSec`). Wynik jest w konsoli bloku, w linii "Miejsce przed portami", np. `Port wneka 2.5x40+, Port A 42.5x40+` (szerokość x głębokość w metrach, od najciaśniejszego). Statek, który ma już przydzielony port, zachowuje go.
- **Port tylko dla small grid:** dopisz `[SMALL]` do nazwy connectora (np. duży connector we wnęce, do której large grid się nie zmieści). Baza daje go tylko statkom small grid, large grid i drony spawające go pomijają i dostają pozostałe porty. Ekran pokazuje wtedy przy braku portu "tylko dla small grid". Statek mówi bazie, czym jest, dopiero z aktualnym `DockRadio.cs`: małe statki trzeba raz przekleić, ze starym skryptem takiego portu nie dostaną. Statek, który pilot sam zadokował w takim porcie, jest obsługiwany jak w każdym innym.
- Port, który ma dron, nie jest dawany innym, dopóki baza słyszy drona. Dwa drony i koparka to trzy connectory.
- Dokuje albo odlatuje jeden statek naraz, pozostałe czekają. Kto przez 2 min nie wejdzie w korytarz, traci kolej.
- Linia `Port dla <statek>:` na panelu PB mówi, który port dostał i dlaczego czeka. `DockPort = false` wyłącza całość.
