# HydroMiner - koparka, która sama wierci szyb i rozładowuje się w LargeSunChaser

Data: 2026-12-25. Status: zaakceptowany (2026-12-25). Statek: blueprint `HydroMinerS_2`.

Oznaczenia: **[Paweł]** = powiedziane wprost, **[propozycja]** = moja decyzja, do poprawienia.

## Po co

HydroMinerS to koparka i kopanie jest jej głównym zadaniem [Paweł]. Skrypt ma wywiercić szyb, w który statek sam wlatuje, przerwać, zanim ładunek będzie za ciężki, i odwieźć towar do stojącego na ziemi LargeSunChaser.

## Cele

1. Ekrany z ikonkami, w stylu SunChaser i MoonRover [Paweł].
2. Asysta jak w SunChaser [Paweł].
3. Tryb kopania: statek zablokowany w pionie, wiertła włączone, powolne zejście w dół [Paweł]. Koniec, zanim ładunek przekroczy udźwig [Paweł].
4. Automatyczny rozładunek: dolot od tyłu do Chasera stojącego na ziemi, podłączenie konektorem, wyładunek [Paweł].
5. Podczas podłączenia tankowanie H2 do pełna [Paweł].
6. Na starcie skrypt sam konfiguruje bloki: antenę, beacon itp. [Paweł].

## Nie-cele [propozycja]

- Dokowanie do Chasera, który wisi w powietrzu.
- Automatyczny powrót do szybu i kopanie w pętli. Po rozładunku koparka ląduje za Chaserem i czeka.
- Szukanie rudy.
- Omijanie gór przednią kamerą podczas dolotu. Lot odbywa się na bezpiecznej wysokości.

## Anty-cele

- Statek spada, bo był za ciężki albo zabrakło H2.
- Po `stop`, błędzie lub zniknięciu bloku zostaje override silników lub żyroskopów albo włączone wiertła.
- Zadokowana koparka rozładowuje albo odcina prąd Chaserowi.

## Fakty o statku (blueprint i pliki gry)

- Large grid, ok. 115 t na pusto, przekrój 3x3 bloki (7,5 m), 6 małych kontenerów, 1 mały zbiornik H2 (1 mln L).
- 4 małe silniki wodorowe w górę po 1,08 MN = 4,32 MN. Przy 9,81 m/s2 to najwyżej ok. 440 t całości. Po 1 silniku w przód, tył, lewo i prawo. Brak silnika pchającego w dół: statek schodzi pod własnym ciężarem.
- Zużycie wg danych gry: ok. 803 L/s na silnik przy pełnym ciągu. Pusty zawis to ok. 840 L/s, czyli ok. 20 min na pełnym zbiorniku. Przy 350 t ok. 6,5 min. H2 jest więc drugim ograniczeniem kopania obok masy.
- Konektor (Inset) jest z przodu i patrzy do przodu. Statek dokuje dziobem.
- Brak Remote Control. Pomiary (grawitacja, prędkość, masa) daje kokpit.
- Kamery: przód i dół.
- Kokpit ma 6 ekranów: górny środkowy, górny lewy, górny prawy, klawiatura, dolny lewy, dolny prawy.
- 5 wierteł w układzie X, promień cięcia 1,9 m, odstęp 2,5 m. Między wiertłami, pod czterema silnikami, zostają niewycięte słupki skały. Szyb trzeba więc wiercić z obrotem wokół osi. Wtedy wiertła narożne wycinają pierścień do ok. 5,4 m od osi, a róg kadłuba jest w odległości ok. 5,3 m (kamery przód i dół są na osi, ok. 4,3 m). Zapas jest mały, do sprawdzenia w grze.

## Rozważone podejścia

**Skąd koparka zna położenie konektora Chasera**

| Wariant | Plus | Minus |
|---|---|---|
| **A. SunChaser nadaje je przez antenę (IGC)** - rekomendacja | Działa po każdym przestawieniu Chasera, bez nowych bloków | Mały dopisek do SunChaser |
| B. Osobny PB na Chaserze | Nie rusza SunChaser | Dodatkowy blok i drugi skrypt, a baterie Chasera i tak wymagają poprawki w SunChaser |
| C. Zapamiętana pozycja z ręcznego dokowania | Żadnej komunikacji | Przestaje działać, gdy Chaser się przestawi |

Beacon odpada: PB nie ma dostępu do pozycji cudzego beacona.

**Zmiana 2026-12-25 [Paweł]:** wariant C bez komunikacji radiowej. Komenda `port` przy podłączonym konektorze zapamiętuje port, a skrypt sam wybiera punkt odniesienia: konektor drugiego statku. Referencja do bloku działa także po rozłączeniu (sprawdzone w MissileGuidance), więc pozycja jest żywa do przeładowania skryptu. Potem obowiązuje zapisane miejsce, potwierdzane przednią kamerą (ten sam grid, port przesunięty najwyżej o 0,3 m). Radio i `[SunPort]` nie są potrzebne do działania. Punkty o sygnale IGC niżej dotyczą wariantu A, który nie jest robiony.

**Czym sterować:** własny regulator prędkości i pionu (żyroskopy + override silników). Autopilot Remote Control odpada: wymaga dołożenia bloku i jest za mało dokładny do konektora.

## Działanie

### Argumenty

`asyst`, `kop`, `kamien`, `rozladuj`, `odlacz`, `stop`, `refresh`.

`stop` z każdego stanu: wiertła wyłączone, override zdjęte, dampenery włączone. Klawisze ruchu lub Q/E w trybie automatycznym działają jak `stop`; mysz jest ignorowana [propozycja].

### Konfiguracja na starcie

Po kompilacji i po `refresh`, raz, z pominięciem bloków z `Ignore` w nazwie (jak w MoonRover). Wartości [propozycja], do zmiany w CONFIG:

- Antena: włączona, nadawanie włączone, zasięg 5000 m, nazwa statku widoczna. Bez niej nie ma łączności z Chaserem.
- Beacon: włączony, zasięg 5000 m, tekst HUD = nazwa statku.
- Kamery przód i dół: raycast włączony.
- Żyroskopy i silniki: włączone, bez override. Wiertła: wyłączone.
- Baterie: Auto. Zbiornik H2: Stockpile wyłączony, gdy statek nie jest podłączony.
- Generatory O2/H2, konektor, piec: włączone, z użyciem przenośników. Konektor bez wyrzucania i bez zbierania.
- Ekrany kokpitu: tryb skryptu.

Jak w SunChaser: po puszczeniu sterów (0,6 s) żyroskopy powoli prostują statek do pionu, kurs zostaje. Omijanie gór przednią kamerą też jak tam.

### Kopanie (`kop`)

1. Warunki: grawitacja, zapas udźwigu, H2 powyżej progu, statek niepodłączony. Inaczej komunikat i brak startu.
2. Zapamiętanie osi szybu (pozycja startu i kierunek grawitacji) i wysokości startu.
3. Wyprostowanie do pionu, włączenie wierteł, obrót 0,6 rad/s, zejście najwyżej 0,3 m/s. Podczas wiercenia (także gdy brak odczytu kamery) zejście jest ograniczone do 0,5 m na radian zmierzonego obrotu (kolejne wiertła mijają ten sam kierunek co ok. 0,8 m), a bez obrotu statek nie schodzi. Silniki boczne trzymają statek na osi. Szybciej (2 m/s) tylko nad ziemią, przy potwierdzonym prześwicie, aż do 5 m między końcami wierteł a gruntem: odczyt kamery w dół minus jej wysokość nad końcami wierteł, z zapasem na drogę hamowania. Bez odczytu od razu prędkość wiercenia.
4. Koniec, gdy zajdzie pierwszy warunek:
   - ciąg do ciężaru spadnie do 1,25 (na Ziemi ok. 350 t całości),
   - ładownie pełne w 95%,
   - H2 spadnie do rezerwy: wyjazd z szybu + dolot do Chasera (gdy jest sygnał) + 90 s na jedno pełne podejście z odwrotem, przy zużyciu dla bieżącej masy, razy 1,3, plus 15% zbiornika na lądowanie awaryjne (nie wlicza się do lotu), razem nie mniej niż 25%,
   - głębokość osiągnie limit z CONFIG (domyślnie 100 m),
   - statek utknął: brak postępu 10 s, cofnięcie o 2 m i ponowienie, po 3 nieudanych próbach koniec.
5. Wyłączenie wierteł, wyjazd po osi szybu na 15 m ponad punkt startu, komunikat z powodem.
6. Potem [propozycja]: sam zaczyna rozładunek (`AutoUnload = true`), jeśli spełnione są wszystkie warunki z punktu 1 rozładunku. Inaczej po 60 s bez ruchu pilota przesuwa się 15 m w bok od szybu i ląduje na wyłączonych wiertłach.

Kamień [Paweł]: domyślnie zabierany jak każdy towar i liczony do masy, a ekran ładunku pokazuje, jaka część to kamień. Argument `kamien` włącza i wyłącza wyrzucanie (`DumpStone` w CONFIG = stan domyślny, wybór zapamiętany). Z włączonym wyrzucaniem, gdy kopanie kończy się przez masę lub pełne ładownie, a kamień to co najmniej 20% ładunku i H2 jest ponad rezerwą: statek wyjeżdża, przesuwa się 15 m w bok od szybu dziobem od dziury, wyrzuca konektorem sam kamień, wraca nad oś szybu i kopie dalej.

Limity liczą się z bieżącej masy fizycznej, grawitacji i `MaxEffectiveThrust`, więc działają też na innych planetach i przy mnożniku ekwipunku serwera.

### Rozładunek (`rozladuj`)

1. Warunki: świeży sygnał Chasera (do 5 s), Chaser stoi, jego konektor jest wolny i przechylony najwyżej 10 stopni, wystarcza H2 na dystans.
2. Jeśli statek jest w szybie: najpierw wyjazd po osi.
3. Wznoszenie na 100 m ponad wyższy z dwóch punktów: własny start, konektor Chasera.
4. Przelot w poziomie, do 30 m/s, z hamowaniem liczonym z ciągu i masy, do punktu 40 m za konektorem Chasera.
5. Zejście na wysokość konektora i ustawienie dziobu przodem do niego.
6. Podejście 2 m/s do 10 m przed konektorem, dalej 0,5 m/s (ok. 35 s). Odwrót 2 m/s (ok. 20 s), więc pełna próba z ustawieniem mieści się w 90 s rezerwy. Ruch dopiero przy odchyłce bocznej poniżej 0,3 m. Większa odchyłka: cofnięcie i ponowienie, najwyżej 3 razy, potem zawis i komunikat. Przed każdą próbą: H2 ma starczyć na podejście i odwrót ponad 15%, inaczej lądowanie.
7. Konektor zgłasza `Connectable`: podłączenie. Silniki dalej niosą ciężar koparki (niżej).
8. Utrata sygnału, start Chasera albo jego ruch przed podłączeniem, zależnie od etapu: w szybie dokończenie wyjazdu po osi, w przelocie wyhamowanie i zawis na wysokości, w końcowym podejściu cofnięcie na 40 m i zawis. 

W każdym automatycznym zawisie lub locie: H2 spada do 15% = lądowanie w miejscu, a nad szybem najpierw 15 m w bok.

### Podłączony (także po ręcznym dokowaniu)

- **Koparka niesie własny ciężar przez cały postój.** Chaser waży ok. 538 t i stoi na jednym podwoziu blisko środka masy, a koparka to do 350 t ok. 50 m za nim. Z wyłączonymi silnikami przeważyłaby ogon albo zerwała połączenie. Ciąg nośny = własna masa koparki (z jej bloków i ładowni, nie z całego zespołu) razy grawitacja, malejący w miarę wyładunku. H2 na to idzie z Chasera.
- Zbiornik H2 na Stockpile do 99%, silniki H2 (generatory prądu) wyłączone. Zbiornik na Stockpile nie zasila silników, wtedy karmi je tylko Chaser. Dlatego gdy H2 nie przybywa przez 5 s albo silniki tracą ciąg, Stockpile wyłącza się od razu. Brak H2 w Chaserze: komunikat, dokończenie wyładunku na własnym zapasie i odlot bez czekania na pełny zbiornik. Awaria tankowania ma pierwszeństwo przed punktem o wyładunku: przy 25% przerywa go i odłącza statek w kolejności niżej.
- Kolejność przy każdym odłączeniu: Stockpile wyłączony, sprawdzony ciąg, dopiero potem rozłączenie. Po niespodziewanym rozłączeniu Stockpile wyłącza się natychmiast.
- Wyładunek kontenerów, wierteł, konektora i wyjścia pieca do kontenerów Chasera, po jednym stosie na cykl. Lód w generatorach i amunicja wieżyczki zostają. Brak postępu wyładunku przez 30 s (np. pełne kontenery Chasera): komunikat i koniec wyładunku. Odlot z resztą ładunku po zatankowaniu, a przy awarii tankowania od razu.
- Baterie zostają na Auto po obu stronach. Postój trwa kilka minut, więc drobny pobór z Chasera jest dopuszczalny.
- Po wyładunku i zatankowaniu [propozycja]: sama się odłącza, cofa 40 m i ląduje. Nieoczekiwane rozłączenie: zawis i komunikat.
- `odlacz`: Stockpile wyłączony, silniki włączone, rozłączenie, cofnięcie na 40 m, zawis.

### Zmiana w SunChaser (uzgodniona z t9c, który ją dopisze)

- **Port:** konektor Chasera z `[SunPort]` w nazwie służy własnym maszynom (koparka, później dron naprawczy). Połączenie na porcie nie jest stacją: bez Recharge, bez przejścia na stop, silnik H2 działa normalnie, a `undock` nie rozłącza portu. `start` i `eco` są zablokowane, dopóki cokolwiek jest na porcie. Tag trzeba raz dopisać w grze do tylnego konektora.
- **Stoi na ziemi:** stan Off lub Landed, dowolne podwozie zablokowane i prędkość poniżej 0,5 m/s. Bez zablokowanego podwozia koparka nie dokuje.
- **Wiadomość:** broadcast IGC raz na sekundę dla każdego portu, tag `SunChaser/port`, treść `MyTuple<int, long, bool, bool, MatrixD>`: wersja (1), EntityId konektora, stoi, wolny, `WorldMatrix` konektora. W locie idzie z `stoi = false`. Koparka nic nie wysyła do Chasera. Kilka wolnych portów: wybiera najbliższy.
- **Antena:** na starcie włączona, zasięg 5000 m (blok z `[Sun]`, inaczej pierwsza na konstrukcji).
- Kolejność: dopiero gdy Paweł przetestuje i zapisze w gicie obecne zmiany SunChaser.

### Ekrany

```
 górny lewy        górny środek        górny prawy
 ŁADUNEK           KOPIE               LOT
 [ruda] 142 t      zostało 58 t        prędkość  0.4
 [####----] 71%    H2 na 7 min         wysokość  -23 m
 udźwig 1.62       [powód / alarm]     przechył  0°

 dolny lewy        klawiatura          dolny prawy
 PALIWO            argumenty           szyb: głębokość, wiertła
 [H2] 64%          i aktywny tryb      albo dokowanie: dystans,
 [bat] 88% [lód]                       odchyłka, wyładunek
```

Na ekranach ikonki zamiast podpisów wszędzie tam, gdzie gra ma pasującą teksturę.

## Ograniczenia

- C# 6, limit 100 000 znaków po `tools/pbmin.py`, brak `const bool`.
- Oszczędzanie serwera: Update10, ciężkie odczyty raz na sekundę, na postoju praca raz na sekundę, `Runtime` w Echo.
- Nowy projekt `src/HydroMiner`, budowany z DLL gry jak SunChaser. Zapis stanu w `Storage`: po przeładowaniu w trakcie kopania lub lotu skrypt zdejmuje override, wyłącza wiertła i zostaje na stop.

## Etapy

1. Ekrany, asysta, kopanie. Można używać od razu.
2. Rozładunek i dopisek do SunChaser.

## Sprawdzenie

Build źródła i wersji skróconej, potem prawdziwy skrypt w symulacji z atrapami bloków (jak przy MoonRover): kopanie do limitu masy, H2 i utknięcia, `stop` z każdego stanu, dokowanie, utrata sygnału. Symulacja nie sprawdzi cięcia skały ani kolizji, to zostaje na test w grze.

## Do sprawdzenia w grze

- Nowy blueprint Chasera z tylnym konektorem. Przednia kamera koparki jest 2 bloki nad jej konektorem i wystaje przed niego, a w `LargeSunChaser_9` z tyłu są dwie wieżyczki. Mogą się zderzyć.
- Konektor Chasera musi być przynajmniej 3 bloki (7,5 m) nad ziemią, także na nierównym gruncie: wiertła sięgają 2 bloki poniżej konektora koparki.
- Tylny konektor Chasera ma `[SunPort]` w nazwie, a podwozie jest zablokowane.
- Czy szyb wiercony z obrotem jest dość szeroki.

## Zostawione budowniczemu

Wzmocnienia regulatorów, układ i kolory ekranów, format wiadomości IGC, podział na zadania.
