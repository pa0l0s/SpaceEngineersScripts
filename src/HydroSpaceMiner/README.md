# HydroSpaceMiner

Skrypt PB dla kosmicznej koparki `Hydro Space Miner`. Latasz i wiercisz sam, a skrypt pilnuje reszty: ustawia bloki, steruje generatorami O2/H2 i silnikami H2, wyłącza wiertła przy pełnej ładowni, wyrzuca kamień, a w stacji wyładowuje, tankuje, ładuje baterie i uzupełnia amunicję.

Nie potrzebuje żadnych dodatkowych bloków: ekrany są na fotelu, kamień wychodzi przez konektor.

## Wgranie do gry

1. `python tools/pbmin.py src/HydroSpaceMiner/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.
3. Przypisz do paska: PB -> Run z argumentem `kamien`, `rozladuj`, `stop`.

## Argumenty

| Argument | Co robi |
|---|---|
| `kamien` | Przełącza: zabieram kamień (domyślnie) / wyrzucam. Wybór jest zapamiętany |
| `rozladuj` | Przełącza automatyczny wyładunek w porcie (domyślnie włączony). Wybór jest zapamiętany |
| `stop` | Wyłącza wiertła (te włączone przez On/Off) i wyrzut kamienia; wyrzut wraca po 60 s. Przerywa też lot autopilota |
| `setup` | Ustawia bloki od nowa (patrz niżej), wyłącza wiertła |
| `refresh` | Szuka bloków od nowa. Samo dzieje się też co minutę |
| `gps` | Zapisuje wszystkie zakładki złóż jako linie GPS w Custom Data tego PB i fotela |
| `zloza` | Następna strona listy złóż na ekranie (po cztery, od najbliższych); po ostatniej wraca do pierwszej |
| `usun 3` | Usuwa zakładkę numer 3; następne przesuwają się o jeden numer |
| `lec 3` | Leci autopilotem do zakładki numer 3 i staje 1000 m przed nią albo 1000 m przed skałą, którą po drodze zobaczy kamera. `lec baza`: do miejsca, gdzie ostatnio było słychać bazę (staje 500 m przed). Samo `lec` przerywa lot |
| `dok` | Prosi bazę (PB ze skryptem `TrafficControl`) o wolny port, a w porcie o zgodę na odlot. Drugi raz: odwołuje prośbę |

## Lot do złoża autopilotem

Potrzebny jeden blok Remote Control na siatce z PB. Leci autopilot gry, skrypt podaje mu cel i pilnuje końca.

1. Numer złoża odczytaj z ekranu ładunku (`zloza` przewija listę) albo z Custom Data fotela.
2. Uruchom PB z argumentem `lec 3`. Stan zmienia się na `AUTOPILOT`, panel PB pokazuje, ile metrów zostało.
3. Statek staje 1000 m przed zakładką (`FlyStopM`), bo zakładka leży w środku asteroidy. Ostatni odcinek lecisz sam.
   - Z kamerą patrzącą w przód skrypt w locie mierzy raycastem odległość do skały na linii do zakładki (na 1000 m plus drogę hamowania z zapasem, co najmniej 2500 m, `FlyLookM`; gdy przez 4 s kamery nie sięgają tak daleko - limit serwera albo kamera zajęta przez inny skrypt - skrypt zmniejsza prędkość lotu do tego, co widzi, i wraca do pełnej, gdy dalszy zasięg wróci (limit prędkości w bloku Remote Control ustawia w locie skrypt); gdy widzi nie dalej niż 1000 m, kamera zahamuje statek dopiero na granicy swojego zasięgu i skrypt o tym pisze). Gdy skała jest bliżej, niż wynikało z zakładki, przesuwa punkt postoju na 1000 m przed skałę; gdy statek jest już bliżej niż 1000 m, wyłącza autopilota i statek hamuje.
   - Komunikaty lotu (zmiana punktu postoju, hamowanie, krótki zasięg) stoją na panelu PB przez minutę w osobnym wierszu. Kamera: dowolna bez `Ignore` w nazwie; przy kilku skrypt bierze tę, która ma zakładkę w stożku i sięga najdalej. Ma być skierowana w przód statku (promień działa w stożku 45 stopni od osi kamery). Raycast włącza i po locie wyłącza skrypt. Bez kamery zostaje samo 1000 m przed zakładką, a stan po `lec` kończy się na `brak kamery`.
   - `lec baza` używa kamery tak samo, z odstępem 500 m (`FlyBaseStopM`): oprócz skały liczy się kadłub bazy albo inny statek na linii lotu. Promień, który kończy się na własnej części koparki (także na rotorze albo tłoku), nie liczy się i skrypt próbuje wtedy innej kamery. Wyjątek: lot do bazy rozpoczęty wersją sprzed kamer leci po aktualizacji dalej bez skanu (panel o tym pisze), ponowne `lec baza` włącza kamerę. Przy każdym locie, także do bazy: gdy statek leci szybciej niż 5 m/s i nie ma ciągu przeciw prędkości (silniki hamujące wyłączone albo zniszczone), skrypt wyłącza autopilota, włącza tłumienie i pisze `brak ciagu hamujacego`.
4. Przerwanie: `lec` bez numeru, `stop` albo wyłączenie autopilota w bloku Remote Control.

- Przed startem skrypt wyłącza wiertła, zdejmuje override z żyroskopów, włącza tłumienie i unikanie kolizji. Prędkość: `FlySpeed` (95 m/s).
- Dziób statku to dziób fotela, niezależnie od tego, jak obrócony jest Remote Control.
- Skrypt kasuje punkty zapisane wcześniej w bloku Remote Control.
- Nie wystartuje z portu, z korytarza portu (najpierw wyleć po osi) ani gdy dron naprawia statek. Podłączenie do portu albo wejście w korytarz przerywa lot. W trakcie lotu dron naprawczy nie przylatuje.
- Punkt postoju leży na prostej między statkiem a złożem. Bez kamery, przy asteroidzie większej niż 1000 m albo podejściu od drugiej strony, może wypaść w skale; wtedy liczysz na unikanie kolizji autopilota gry, więc patrz na ekran i miej `stop` pod ręką.
- Lot jest zapamiętany: po Recompile albo wczytaniu świata skrypt dalej go pilnuje (i `stop` działa), o ile Remote Control nadal leci do tego samego punktu.

## Dokowanie do bazy przez radio

Dla bazy, która ma osobny PB ze skryptem `src/TrafficControl` (np. PaoloStartShip; sam `StartShip` radia portów już nie obsługuje). Lecisz sam, skrypt tylko rozmawia z bazą i pokazuje drogę. Protokół: `docs/dock-protocol.md`.

1. W zasięgu anteny bazy (2 km) uruchom PB z argumentem `dok`. Baza przydziela wolny konektor. Gdy obok stoi kilka baz, wpisz tę samą linię `DockChannel=nazwa` w Custom Data dwóch bloków: PB `TrafficControl` na bazie i PB `HydroSpaceMiner` na koparce (koparka czyta ją przy Recompile). Jeśli baza ma drony `WelderDrone`, wpisz tę linię także w ich PB i zrób Recompile, inaczej zostaną na starym kanale i nie dostaną portu. Bez niej kanałem jest `PaoloDock`.
2. Ekran ładunku zmienia się w ekran portu: strzałka i odległość do wlotu korytarza, potem do portu, odchyłka konektora od osi portu (`os`), kąt do portu (`kat`) i prędkość względem portu.
3. Stań u wlotu korytarza i czekaj, aż nagłówek zmieni się z `PORT: CZEKAJ` na `PORT: ZGODA`. Dopiero wtedy wejdź powoli po osi, przy porcie najwyżej 0,3 m/s. Strzałka pokazuje wtedy port.
4. Po połączeniu konektora prośba sama się kończy.
5. Odlot: w porcie znów `dok`, czekaj na `ODLOT: ZGODA, odepnij`, odepnij i odleć po osi do wylotu korytarza. Skrypt sam wyłącza konektor na pierwsze 6 m, bo konektor gry po 4 s przyciąga z powrotem; odwołanie odlotu przez `dok` nie włącza go wcześniej. Po wyjściu z korytarza port jest zwalniany dla innych.

- `COFNIJ PO OSI` (czerwony nagłówek): jesteś w korytarzu bez zgody - baza ją cofnęła, radio zamilkło, baza przydzieliła inny port albo sam odwołałeś prośbę. Wycofaj się po osi do wylotu. Do nowego portu ekran poprowadzi dopiero po opuszczeniu starego korytarza.
- Korytarz liczy się jako zajęty od wejścia ze zgodą (albo od odpięcia) do chwili, gdy konektor z niego wyjdzie. Sama cisza w radiu portu nie zwalnia. Skrypt pamięta to także po Recompile i wczytaniu świata; jeśli po nim baza milczy (albo konektor manewru został zniszczony) i ekran pokazuje `brak pomiaru portu: za korytarzem dok zwalnia port`, wyleć z korytarza i uruchom `dok`.
- Poza zasięgiem radia: skrypt pamięta, gdzie ostatnio słyszał port bazy, także po Recompile i wczytaniu świata. Po `dok` ekran pokazuje strzałkę i odległość do tego miejsca (`BAZA: NIE SLYSZE`), a `gps` dopisuje je do Custom Data jako `Baza (ostatnio)`. Skrypt sam nie leci, a baza mogła się od tamtej pory przesunąć.
- Baza daje zgodę jednemu statkowi naraz. Jeśli zrezygnujesz, uruchom `dok` jeszcze raz, inaczej blokujesz kolejkę.
- Zgoda nie znaczy, że droga jest wolna od statków, które tylko stoją obok bazy.
- Oba PB muszą mieć tego samego właściciela albo frakcję.
- Radio włącza antenę z nadawaniem i ustawia jej co najmniej 2000 m, także gdy w CONFIG jest `AntennaBroadcast = false` i po `setup`. `DockAsk = false` wyłącza całe radio portu.

## Naprawa przez drona spawającego

Koparka sama sprawdza integralność swoich bloków i prosi o naprawę drona spawającego (`src/WelderDrone`) bazy z frakcji. Nic nie uruchamiasz. Protokół: `docs/net-protocol.md`.

1. Co 10 s skrypt przegląda bloki. Uszkodzone (poniżej 99% integralności) trafiają na listę, panel PB pokazuje `Naprawa: do zespawania N`, a ekran stanu ostrzeżenie.
2. Koparka woła drona na kanale frakcji. Dron musi mieć dyżur (komenda `start` w dronie) i bazę najdalej 10 km od koparki. Dalej niż 2 km wezwanie dojdzie tylko wtedy, gdy antena koparki sięga bazy drona.
3. Na wezwanie koparki (poza portem) dron przylatuje tylko do statku, który stoi: poniżej 0,5 m/s, prawie bez obrotu, silniki z tłumieniem i żyroskopy włączone, nikt nie steruje (możesz siedzieć w fotelu).
4. Na takie wezwanie dron nie przyleci, gdy koparka wierci (także myszą i wiertłem z `Ignore`: skrypt to wykrywa, choć takich wierteł nie zatrzymuje), wyrzuca kamień (także przez Throw Out włączony ręcznie), jest zadokowana (także przez konektor z `Ignore`; w porcie drona może wysłać sama baza, patrz niżej) albo sama nie utrzyma miejsca: żaden silnik nie pracuje, żaden żyroskop nie pracuje, żyroskop na override ma ustawiony obrót albo tłumienie jest wyłączone. Panel pokazuje powód po `czeka:`.
5. Części dron bierze ze swojej bazy. Koparka nic nie dostarcza.

- Każdy uszkodzony blok z terminalem dostaje `Show on HUD`, więc widać go przez ściany: zarówno te, które zespawa dron, jak i te z listy `Do naprawy recznie`. Po naprawie skrypt sam to wyłącza (tylko tam, gdzie sam włączył). Znaczniki działają tylko przy włączonych obu ustawieniach: `RepairHud` i `RepairAsk`.
- Skrypt widzi tylko bloki z terminalem. Uszkodzonego pancerza, który jeszcze stoi, nie zobaczy.
- Naprawiana jest siatka, na której stoi PB. Musi na niej być sprawny fotel albo Remote Control (główny w pierwszej kolejności); bez niego panel pokazuje `Naprawa: brak sprawnego kokpitu na siatce PB`. Ekrany mogą być na innym fotelu.
- Blok z `Ignore` w nazwie nie jest zgłaszany.
- Na czas naprawy antena dostaje zasięg co najmniej 2000 m (większego skrypt nie zmniejsza), potem wraca poprzedni. W tym czasie koparkę widzi każdy w zasięgu. Żeby wezwać drona z dalszej odległości, większy zasięg ustaw sam.
- Poza portem od kuli koparki do kuli bazy drona musi być więcej niż 20 m. Gdy dron odmówi z tego powodu, panel pokaże, ile metrów odlecieć.
- W porcie koparka sama nie daje dronowi zgody na podlot i warunki z punktów 3-4 nie obowiązują. Drona do zadokowanej koparki wysyła baza: `TrafficControl` z włączonym `RepairDocked`, o ile konektor koparki nie ma `Ignore` w nazwie.
- Ustawienia są w bloku `CONFIG` modułu: `RepairAsk = false` wyłącza prośby do drona, przegląd uszkodzeń i znaczniki HUD, `RepairBelow` to próg integralności.
- Stan: wezwanie drona i spawanie sprawdzone w grze 28.12.2026; odbudowa zniszczonych bloków i naprawa w porcie tylko w symulatorze.

## Ekrany fotela

| Ekran | Co pokazuje |
|---|---|
| Góra środek | Stan (STOI / LECI / KOPIE / WYRZUCA KAMIEN / PODLACZONY / ROZLADOWUJE), ostrzeżenie, zapełnienie ładowni, tryb kamienia, prędkość i droga hamowania |
| Góra lewo | Ładunek: zapełnienie i cztery najcięższe rodzaje. Gdy nie kopiesz i masz zakładki: cztery złoża, od najbliższych (`zloza` zmienia stronę). Po `dok`: droga do portu |
| Góra prawo | Paliwo: wodór, bateria, lód, pracujące generatory, silniki H2 |
| Klawiatura | Sześć lampek: KAMIEN, ROZLADUJ, GEN, SILNIK H2, WIERTLA, PORT |
| Dół lewo | Wodór w procentach |
| Dół prawo | Bateria w procentach |

Który widok trafia na który ekran, ustawia `ScreenNo` w CONFIG. Ten sam stan tekstem jest na ekranie PB. Kreska na pasku wodoru to próg startu generatorów, na pasku baterii próg startu silników H2.

Droga hamowania liczy się z obecnej prędkości, masy i ciągu silników, które mogą działać przeciw ruchowi. Powyżej 800 m jest żółta, powyżej 2 km czerwona.

## Co robi samo

- **Generatory O2/H2:** włącza wszystkie, gdy wodór spadnie poniżej 95% i na pokładzie jest lód; wyłącza przy 98%. Wczesny start ogranicza masę wożonego lodu: wodór nic nie waży, a lód spowalnia statek. Między progami są 3 punkty procentowe histerezy: po wyłączeniu przy 98% generatory ruszają dopiero poniżej 95%. Progi: `GenOnPct`, `GenOffPct`. Dosypuje lód z ładowni. Wyłączony generator dalej przepuszcza konwejer.
- **Silniki H2:** włącza, gdy baterie spadną poniżej 20%, wyłącza przy 50%. Przy 10% wodoru i w porcie są wyłączone; ruszają dopiero powyżej 12%.
- **Wiertła:** wyłącza, gdy kontenery i wiertła są zapełnione w 95%. Dotyczy wierteł włączonych przez On/Off. Wiercenia przyciskiem myszy skrypt nie zatrzyma (widzi je tylko po to, żeby nie wpuścić drona naprawczego); wtedy zostaje ostrzeżenie LADOWNIA PELNA na ekranie.
- **Kamień** (po `kamien`): poza portem przenosi kamień do konektora i włącza Throw Out. Rudę, która trafi do konektora, najpierw odkłada z powrotem. Gdy kamień nie ubywa przez 20 s, robi 60 s przerwy.
- **Port** (konektor połączony z innym statkiem lub stacją):
  - gdy nikt nie siedzi za sterami, silniki i żyroskopy są wyłączane, żeby nie walczyły z manewrami statku, do którego miner jest przypięty; włączają się z powrotem, gdy pilot wsiądzie albo konektor zostanie rozłączony, a po wyjściu pilota w porcie znów gasną (`DockQuiet`; blok z `Ignore` w nazwie zostaje nietknięty),
  - ruda i sztabki idą do kontenerów drugiej strony; na pokładzie zostaje 20 t lodu; stos, którego port nie przyjął, jest pomijany i reszta idzie dalej,
  - amunicja z kontenerów portu trafia do działek,
  - zbiorniki idą na Stockpile do 99%; jeśli wodór nie rośnie przez 15 s, Stockpile jest zdejmowany ("port nie daje H2") i ruszają własne generatory,
  - baterie ładują się po jednej na Recharge, i tylko gdy inna sprawna bateria na Auto ma zapas energii; jeśli płacą za to pozostałe baterie statku, ładowanie jest przerywane ("port nie daje pradu"),
  - po odłączeniu zbiorniki i baterie wracają do normalnego trybu.

Blok z `Ignore` w nazwie jest pomijany.

## Zakładki złóż

PB nie umie czytać detektora rudy, więc skrypt patrzy na ładownię: gdy poza portem przybędzie co najmniej 100 kg jakiejś rudy (kamień się nie liczy, lód tak), zapisuje to miejsce jako zakładkę. Działa także przy wierceniu przyciskiem myszy.

- Ta sama ruda bliżej niż 150 m trafia do istniejącej zakładki i tylko zwiększa jej licznik wydobycia.
- Ekran ładunku pokazuje zakładki, gdy wiertła stoją i od 15 s nic nie wpadło do ładowni: ikona rudy, kierunek względem fotela, numer, odległość, ile ton już stąd wyszło. Zielona kropka znaczy "prosto przed dziobem", strzałka pokazuje, w którą stronę obrócić statek, pomarańczowa znaczy "za plecami".
- Pozycja to środek statku w chwili kopania, nie samo złoże.
- Zakładek jest najwyżej 60. Siedzą w pamięci PB, więc przeżywają rekompilację i wczytanie świata; giną, gdy wkleisz skrypt do nowego PB.
- Przy więcej niż czterech zakładkach nagłówek pokazuje stronę, np. `ZLOZA 13 2/4`. Argument `zloza` przechodzi do następnej; wygodnie podpiąć go pod przycisk na pasku fotela.
- Lista jest zawsze w Custom Data fotela, w sekcji `[ZLOZA GPS]`: skrypt wpisuje ją po Recompile, po znalezieniu albo usunięciu złoża, a zmienione liczby ton najwyżej co 30 s. Reszty Custom Data fotela nie rusza. Usuniętą albo poprawioną sekcję odtwarza w ciągu 30 s. Pisze tylko do prawdziwego fotela, nie do Remote Control. Wyłącznik: `DepositsToSeat`.
- `gps` zapisuje je także do Custom Data PB w sekcji `[ZLOZA GPS]`, razem z ostatnią znaną pozycją bazy, jeśli skrypt ją zna. Skopiuj linie `GPS:...` i w grze użyj zakładki GPS -> New from clipboard. Gra bierze najwyżej 20 punktów naraz, więc przy większej liczbie kopiuj partiami po 20 linii. Jeśli sekcja w Custom Data bloku jest uszkodzona albo jego Custom Data przekroczyłoby 64 000 znaków, skrypt tego bloku nie zapisuje i mówi o tym; drugi blok (PB albo fotel) zapisuje normalnie. Błąd listy w fotelu stoi na panelu PB (`Zloza w fotelu: ...`), dopóki go nie poprawisz.

Pomysł uczenia się złóż z ładowni pochodzi z Minerka (Zbig281, github.com/Zbig281/SEAI); kod jest napisany tutaj od zera.

## Setup bloków

Po wczytaniu świata skrypt pamięta wybory `kamien` i `rozladuj` oraz to, czy generatory i silniki H2 właśnie pracowały. Throw Out konektora jest przy starcie zawsze zamykany.

Setup robi się raz po wklejeniu skryptu, ponownie po zmianie wartości radia, detektora lub wieżyczki w `CONFIG`, oraz na argument `setup`. Wczytanie świata i zwykły Recompile bez zmian go nie powtarzają, więc to, co przestawisz ręcznie, zostaje.

| Blok | Ustawienie |
|---|---|
| Antena | włączona, zasięg 2000 m, nadaje, nazwa statku na HUD |
| Beacon | włączony, zasięg 2000 m, nazwa na HUD |
| Detektor rudy | włączony, zasięg 150 m, znaczniki rudy przez antenę |
| Wieżyczka | włączona, zasięg 800 m, strzela do wrogów: postaci, meteorów, rakiet, statków, stacji; neutralnych pomija |
| Baterie, zbiorniki | włączone, Auto i bez Stockpile (poza portem) |
| Konektor | włączony, Throw Out i Collect All wyłączone |
| Silniki, żyroskopy | override zdjęty; włączone, a w porcie bez pilota wyłączone (`DockQuiet`) |

Raport z setupu (z wartościami odczytanymi z bloków) jest w panelu informacji PB.

## Konfiguracja

Blok `CONFIG` na górze skryptu: zasięgi, progi generatorów (`GenOnPct`, `GenOffPct`) i silników (`EngOnPct`, `EngOffPct`, `EngMinH2`), próg ładowni (`MaxFill`), kamień (`DumpStone`, `DumpMinKg`), port (`AutoUnload`, `UnloadStone`, `IceKeepKg`, `DockCharge`, `DockRearm`, `DockQuiet`, `DockAsk`), zakładki złóż (`DepositMarks`, `DepositMinKg`, `DepositMergeM`, `DepositMax`, `DepositsToSeat`), autopilot (`FlyTo`, `FlyStopM`, `FlyLookM`, `FlyBaseStopM`, `FlySpeed`), ostrzeżenia (`LowH2`, `LowBat`), numery ekranów (`ScreenNo`, `-1` wyłącza ekran).

`GenControl = false` i `EngineControl = false` oddają generatory i silniki H2 w Twoje ręce.

## Stan

Kompiluje się lokalnie w C# 6, także wersja zminifikowana (ok. 31 tys. znaków). W grze jeszcze nie sprawdzony.
