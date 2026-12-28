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
| `stop` | Wyłącza wiertła (te włączone przez On/Off) i wyrzut kamienia; wyrzut wraca po 60 s |
| `setup` | Ustawia bloki od nowa (patrz niżej), wyłącza wiertła |
| `refresh` | Szuka bloków od nowa. Samo dzieje się też co minutę |
| `gps` | Zapisuje wszystkie zakładki złóż jako linie GPS w Custom Data tego PB |
| `usun 3` | Usuwa zakładkę numer 3; następne przesuwają się o jeden numer |
| `dok` | Prosi bazę PaoloStartShip o wolny port, a w porcie o zgodę na odlot. Drugi raz: odwołuje prośbę |

## Dokowanie do bazy przez radio

Dla bazy ze skryptem `StartShip` (PaoloStartShip). Lecisz sam, skrypt tylko rozmawia z bazą i pokazuje drogę. Protokół: `docs/dock-protocol.md`.

1. W zasięgu anteny bazy (2 km) uruchom PB z argumentem `dok`. Baza przydziela wolny konektor.
2. Ekran ładunku zmienia się w ekran portu: strzałka i odległość do wlotu korytarza, potem do portu, odchyłka konektora od osi portu (`os`), kąt do portu (`kat`) i prędkość względem portu.
3. Stań u wlotu korytarza i czekaj, aż nagłówek zmieni się z `PORT: CZEKAJ` na `PORT: ZGODA`. Dopiero wtedy wejdź powoli po osi, przy porcie najwyżej 0,3 m/s. Strzałka pokazuje wtedy port.
4. Po połączeniu konektora prośba sama się kończy.
5. Odlot: w porcie znów `dok`, czekaj na `ODLOT: ZGODA, odepnij`, odepnij i odleć po osi do wylotu korytarza. Skrypt sam wyłącza konektor na pierwsze 6 m, bo konektor gry po 4 s przyciąga z powrotem; odwołanie odlotu przez `dok` nie włącza go wcześniej. Po wyjściu z korytarza port jest zwalniany dla innych.

- `COFNIJ PO OSI` (czerwony nagłówek): jesteś w korytarzu bez zgody - baza ją cofnęła, radio zamilkło, baza przydzieliła inny port albo sam odwołałeś prośbę. Wycofaj się po osi do wylotu. Do nowego portu ekran poprowadzi dopiero po opuszczeniu starego korytarza.
- Korytarz liczy się jako zajęty od wejścia ze zgodą (albo od odpięcia) do chwili, gdy konektor z niego wyjdzie. Sama cisza w radiu portu nie zwalnia. Skrypt pamięta to także po Recompile i wczytaniu świata; jeśli po nim baza milczy (albo konektor manewru został zniszczony) i ekran pokazuje `brak pomiaru portu: za korytarzem dok zwalnia port`, wyleć z korytarza i uruchom `dok`.
- Baza daje zgodę jednemu statkowi naraz. Jeśli zrezygnujesz, uruchom `dok` jeszcze raz, inaczej blokujesz kolejkę.
- Zgoda nie znaczy, że droga jest wolna od statków, które tylko stoją obok bazy.
- Oba PB muszą mieć tego samego właściciela albo frakcję.
- Radio włącza antenę z nadawaniem i ustawia jej co najmniej 2000 m, także gdy w CONFIG jest `AntennaBroadcast = false` i po `setup`. `DockAsk = false` wyłącza całe radio portu.

## Ekrany fotela

| Ekran | Co pokazuje |
|---|---|
| Góra środek | Stan (STOI / LECI / KOPIE / WYRZUCA KAMIEN / PODLACZONY / ROZLADOWUJE), ostrzeżenie, zapełnienie ładowni, tryb kamienia, prędkość i droga hamowania |
| Góra lewo | Wodór w procentach |
| Góra prawo | Bateria w procentach |
| Klawiatura | Sześć lampek: KAMIEN, ROZLADUJ, GEN, SILNIK H2, WIERTLA, PORT |
| Dół lewo | Ładunek: zapełnienie i cztery najcięższe rodzaje. Gdy nie kopiesz i masz zakładki: cztery najbliższe złoża. Po `dok`: droga do portu |
| Dół prawo | Paliwo: wodór, bateria, lód, pracujące generatory, silniki H2 |

Ten sam stan tekstem jest na ekranie PB. Kreska na pasku wodoru to próg startu generatorów, na pasku baterii próg startu silników H2.

Droga hamowania liczy się z obecnej prędkości, masy i ciągu silników, które mogą działać przeciw ruchowi. Powyżej 800 m jest żółta, powyżej 2 km czerwona.

## Co robi samo

- **Generatory O2/H2:** włącza wszystkie, gdy wodór spadnie poniżej 50% i na pokładzie jest lód; wyłącza przy 98%. Dosypuje lód z ładowni. Wyłączony generator dalej przepuszcza konwejer.
- **Silniki H2:** włącza, gdy baterie spadną poniżej 20%, wyłącza przy 50%. Przy 10% wodoru i w porcie są wyłączone; ruszają dopiero powyżej 12%.
- **Wiertła:** wyłącza, gdy kontenery i wiertła są zapełnione w 95%. Dotyczy wierteł włączonych przez On/Off. Wiercenia przyciskiem myszy skrypt nie widzi i nie zatrzyma; wtedy zostaje ostrzeżenie LADOWNIA PELNA na ekranie.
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
- `gps` zapisuje je do Custom Data PB w sekcji `[ZLOZA GPS]`. Skopiuj linie `GPS:...` i w grze użyj zakładki GPS -> New from clipboard. Gra bierze najwyżej 20 punktów naraz, więc przy większej liczbie kopiuj partiami po 20 linii. Jeśli sekcja w Custom Data jest uszkodzona albo Custom Data przekroczyłoby 64 000 znaków, skrypt nic nie zapisuje i mówi o tym.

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

Blok `CONFIG` na górze skryptu: zasięgi, progi generatorów (`GenOnPct`, `GenOffPct`) i silników (`EngOnPct`, `EngOffPct`, `EngMinH2`), próg ładowni (`MaxFill`), kamień (`DumpStone`, `DumpMinKg`), port (`AutoUnload`, `UnloadStone`, `IceKeepKg`, `DockCharge`, `DockRearm`, `DockQuiet`, `DockAsk`), zakładki złóż (`DepositMarks`, `DepositMinKg`, `DepositMergeM`, `DepositMax`), ostrzeżenia (`LowH2`, `LowBat`), numery ekranów (`ScreenNo`, `-1` wyłącza ekran).

`GenControl = false` i `EngineControl = false` oddają generatory i silniki H2 w Twoje ręce.

## Stan

Kompiluje się lokalnie w C# 6, także wersja zminifikowana (ok. 31 tys. znaków). W grze jeszcze nie sprawdzony.
