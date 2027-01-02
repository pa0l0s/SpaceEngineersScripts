# ShipScanner

Skaner z `src/LargeFighter` dla dowolnego statku: na panelu LCD pokazuje, kto jest dookoła. Skrypt z własną logiką dołącza zamiast tego moduł `src/Modules/Scanner.cs` (co musi mieć: komentarz na początku tego pliku).

**W grze jeszcze nie sprawdzony.** Sam skaner działa w LargeFighter. Ten skrypt przechodzi build, kompilator gry i testy na atrapach bloków.

## Wgranie

1. Dopisz `[Skaner]` do nazwy panelu LCD. Najlepiej przezroczysty przed kokpitem, zwykły też działa.
2. `python tools/pbmin.py src/ShipScanner/Program.cs` kopiuje skrypt do schowka.
3. Wklej do bloku programowalnego na statku i kliknij Recompile.

Po przebudowie statku wydaj komendę `odswiez` albo kliknij Recompile. Skrypt sam nowych bloków nie szuka.

## Czego potrzebuje statek

- panel LCD z `[Skaner]` w nazwie. Gdy jest ich kilka, działa jeden. Ekrany kokpitu się nie nadają;
- kokpit albo Remote Control na tej samej siatce co blok programowalny: od niego zależy, gdzie jest przód. Gdy jest kilka, liczy się główny kokpit (Main Cockpit);
- wieżyczki albo czujnik. Kamery są dodatkiem:

| Blok | Co daje |
|---|---|
| wieżyczka | to, w co właśnie celuje: raz na sekundę, w swoim zasięgu i tylko cele zaznaczone w jej ustawieniach |
| czujnik (Sensor) | to, co jest w jego polu i co ma zaznaczone do wykrywania, np. `Detect Enemy`; także statki neutralne i sojusznicze |
| kamera | trzyma kontakt, którego wieżyczki i czujnik już nie widzą: wysyła promień tam, gdzie powinien być. Po drodze może trafić w inny statek i go dopisać |

## Wspólny skaner przez radio

Z anteną radiową skrypt co 2 s mówi skanerom frakcji, co widzi i gdzie sam jest, i pokazuje to, co one widzą (`src/Modules/Share.cs`). W bazie wklej go do osobnego PB: do nadawania nie potrzebuje ekranu ani kokpitu, tylko anteny oraz wieżyczek albo czujnika. Druga strona: `src/RailgunDrone` albo ten sam skrypt.

**Same kamery nikogo nie znajdą.** Statek bez wieżyczek i bez czujnika zobaczy pusty dysk, a opis bloku programowalnego to powie. Kamery ustaw w różne strony: każda wysyła promienie tylko w stożku wokół kierunku, w którym patrzy.

## Co widać

Dysk widziany z góry i z tyłu, trójkąt pośrodku to statek, przód jest u góry. Kropka to kontakt, kreska pod nią pokazuje, o ile jest wyżej albo niżej.

- czerwony: wrogi duży statek albo stacja, pomarańczowy: wrogi mały statek, różowy: wroga postać, biały: neutralny, zielony: sojusznik;
- pełny kolor: widzi go wieżyczka albo czujnik; ciemniejszy: tylko kamery; najciemniejszy: od ponad 5 s nikt albo wiadomość z radia. Wpis nie znika z czasem: pamiętanych jest 10 gridów, a nowy wypycha ten, o którym najdłużej nie było sygnału;
- w lewym rogu odległość do brzegu dysku (1, 2, 5 albo 10 km, dobiera się sama), w prawym liczba wrogów.

Własnego statku, załogi, rakiet i asteroid nie pokazuje.

## Komendy

Argument bloku programowalnego:

- `skaner`: wyłącza skaner (ekran gaśnie, promienie i pytania ustają) albo włącza go z powrotem. Po Recompile jest włączony;
- `odswiez`: szuka bloków od nowa.

## Czego skrypt nie rusza

Nie zmienia nazw ani ustawień wieżyczek, czujników i innych bloków. Są dwa wyjątki:

- panel z `[Skaner]` przejmuje w całości: tryb skryptu, czarne tło;
- kamerom włącza wysyłanie promieni (`EnableRaycast`), bo w terminalu nie ma takiego przełącznika. Kamera pobiera wtedy więcej prądu.

`Ignore` w nazwie bloku wyklucza go: wieżyczka i czujnik nie dają kontaktów, kamera nie wysyła promieni.

## CONFIG

| Stała | Domyślnie | Znaczenie |
|---|---|---|
| `ScanTag` | `[Skaner]` | tekst w nazwie panelu |
| `ScannerMirror` | `false` | zamienia lewo z prawym, gdy patrzysz na tył przezroczystego ekranu |
| `ScanRanges` | 1/2/5/10 km | stopnie skali |
| `ScanKept` | 10 | tyle gridów pamięta |
| `ShareSec` | 2 s | odstęp nadawania przez radio, 0 = nie nadaje |
| `TurretFresh`, `ContactStale` | 2 s, 5 s | kiedy kolor ciemnieje |
| `RayEvery` | 1 s | najkrótszy odstęp promieni do tego samego kontaktu |
| `ScanFoe`, `ScanSmall`, `ScanMan`, `ScanNeutral`, `ScanFriend` | kolory | kolory kontaktów |
| `IgnoreTag` | `Ignore` | tekst w nazwie bloku, którego skrypt nie używa |

## Ograniczenia

- Najwyżej jeden promień na przebieg i 3 na sekundę. Przy wielu kontaktach trzymanych tylko kamerami część z nich ciemnieje, zanim przyjdzie jej kolej.
- Kamera ładuje zasięg promienia, a serwer może go ograniczyć: daleki kontakt może się zestarzeć.
- Ekran nie działa: skrypt dalej szuka i nadaje. Komenda `skaner` wyłącza to i czyści listę.
- Na statku z LargeFighter nie jest potrzebny: tamten skrypt ma ten sam skaner i zająłby ten sam ekran.

## Testy

`dotnet test tests/ShipScannerSim/sim.csproj` uruchamia skrypt na atrapach bloków. Potrzebuje zainstalowanej gry.
