# BastionCopterHUD

Kompaktowy HUD na ikonach i paskach dla Bastion Copter (fighter cockpit z 6 małymi ekranami). Każdy wiersz to ikona + kolorowy pasek + liczba, bez podpisów.

## Wgranie do gry

1. Z katalogu repo: `python tools/pbmin.py src/BastionCopterHUD/Program.cs` - wersja bez komentarzy i wcięć trafia do schowka.
2. W grze: PB -> Edit -> zaznacz wszystko -> Ctrl+V -> Check Code -> OK.

Komentarze z sekcji `CONFIG` zostają w wersji do gry, reszta jest tylko w repo.

## Ekrany

W CustomData PB, sekcja `[BastionHUD]`, klucze `Screen0`..`Screen5`. Każdy ekran to lista widgetów po przecinku.

- `off` - skrypt nie rusza ekranu.
- `tss:<nazwa>` - wbudowana aplikacja gry, np. `tss:TSS_ArtificialHorizon` (domyślnie ekran 0).

Domyślnie:

| Ekran | Miejsce | Widgety |
|---|---|---|
| 0 | górny środek | `tss:TSS_ArtificialHorizon` (cel po locku) |
| 1 | górny lewy | `pwr,h2,ice` |
| 2 | górny prawy | `ammo,enemy` |
| 3 | klawiatura | `lamps,alert` |
| 4 | dolny środek | `alt,spd,lift,thr,hull,enemies` |
| 5 | numpad | `off` |

## Widgety

| Widget | Co pokazuje |
|---|---|
| `alert` | migające czerwone pole z najważniejszym alertem, zielona kropka gdy OK, niebieskie "ECO" w trybie oszczędzania |
| `pwr` | bateria: zielony = ładuje, pomarańczowy = rozładowuje, stalowy = stoi, czerwony = mało. Za nim: niebieski = ile doładuje H2 ze zbiorników, ciemnoniebieski = ile doładuje lód (szary: generator wyłączony) |
| `h2` | zbiorniki H2: zielony = napełnia, pomarańczowy = ubywa, cyjan = stoi, czerwony = mało |
| `reactor` | uran w reaktorach, kolor ikony = stan reaktora |
| `ice` | lód we wszystkich ekwipunkach, kolor ikony = generator O2/H2 |
| `lamps` | 2 rzędy lampek (niżej) |
| `load` | obciążenie zasilania |
| `alt` | wysokość + prędkość pionowa, czerwony = ZIEMIA |
| `spd` | prędkość |
| `lift` | masa vs udźwig sprawnych thrusterów (w ECO niebieski) |
| `thr` | sprawne / wszystkie thrustery |
| `hull` | integralność kadłuba (z pancerzem) |
| `ammo` | wiersz na typ amunicji: ikona, pasek, ilość |
| `enemy` | liczba wrogów + najbliższy dystans |
| `enemies` | 3 najbliższe kontakty: dystans, prędkość zbliżania |

### Lampki

- Rząd 1: **D** dampenery, **P** podwozie, **C** konektor, **AI** autopilot/bloki AI, **T** wieżyczki, **Z** ECO (stalowy = śpi, cyjan = odlicza).
- Rząd 2 (tylko źródła, które statek ma):
  - **H** silnik H2 (zielony = daje prąd, cyjan = czeka, żółty = brak paliwa, czerwony = zepsuty),
  - **G** generator O2/H2 (zielony = produkuje, cyjan = czeka, stalowy = wyłączony przez skrypt bo H2 pełny),
  - **R** reaktor,
  - **S** panele słoneczne (zielony = mocne słońce, żółty = słabe, ciemny = noc, czerwony = zepsuty panel),
  - potem grupy alertów: strzałka = lot, piorun = zasilanie, celownik = walka.

## Alerty

Ekrany migają, a jeśli na statku jest Sound Block, gra dźwięk.

ZIEMIA (opadasz szybciej niż zdążysz wyhamować), RAKIETA, TRAFIENIE, ZAGROZENIE (wróg blisko i się zbliża), MASA > UDZWIG, PRZECIAZENIE, MALO ENERGII, BAT RECHARGE (bateria w Recharge poza dokiem), WROG, MALO AMMO, USZKODZENIA, CEL ZALOCKOWANY.

## Lock celu i nadlatująca rakieta

API PB nie widzi locka gracza ani wrogiego locka. Przekazują je Event Controllery:

1. Event Controller #1, zdarzenie "Distance to Locked Target", blok = kokpit, próg np. 10000 m, warunek `<=`: slot 1 = PB Run `lock`, slot 2 = PB Run `unlock`.
2. Event Controller #2, zdarzenie "Incoming Missile", dystans np. 3000 m: slot 1 = PB Run `missile`, slot 2 = PB Run `nomissile`.

Po locku ekran `TargetScreen` zamiast horyzontu pokazuje cel: nazwa/relacja, dystans + prędkość zbliżania, strzałka kierunku, prędkość celu, czas do kontaktu, rozmiar. `lock`/`unlock` działają też z przycisku na pasku.

Źródło danych o celu:

1. Wieżyczki, które mają go za cel (nagłówek `TUR`).
2. Kamery (nagłówek `CAM`): raycast w losowym punkcie stożka `ScanConeDeg` przed nosem, kolejne gotowe kamery na zmianę. Kamera dalej niż `CamSideM` od środka statku skanuje tylko w stronę od kadłuba, żeby nie trafiać we własny statek. Przy śledzeniu celu promień trafia w losowy punkt celu.

## ECO (oszczędzanie energii)

Podwozie zablokowane albo konektor podłączony + nikt w kokpicie + brak walki przez `EcoDelaySec` (30 s):

- wyłącza thrustery, żyroskopy, projektory, światła (`EcoLightsOff`), opcjonalnie wieżyczki (`EcoTurretsOff`) - tylko te, które były włączone,
- silnik H2 / reaktor pracuje tylko do ładowania: start poniżej `EcoBatResume` (90%), stop przy `EcoBatFull` (98%) i tylko gdy jest paliwo (`EcoMinH2`, `EcoMinUraniumKg`),
- wyjście natychmiast: pilot w kokpicie, odblokowanie, walka. Stan przeżywa recompile (Storage).

Nie zapisuj blueprintu w trakcie ECO - wyłączone bloki zostaną wyłączone w blueprincie.

## Generator O2/H2

Bez zbiornika O2 gra trzyma generator na 100 kW nawet przy pełnym H2. Skrypt: wyłącza przy `GenH2Off` (95%), włącza poniżej `GenH2On` (50%), gdy tlen w kokpicie spadnie poniżej `GenO2On` albo w walce.

## Wartości z gry (zmierzone BuildInfo)

| Co | Wartość |
|---|---|
| Generator O2/H2 | 5 kg lodu/s -> 100 L/s H2, 100 kW niezależnie od produkcji |
| Mały silnik H2 | 500 kW przy 50 L/s (duży: 5 MW przy 1000 L/s) |
| Bateria | sprawność ładowania 80% |
| Panel słoneczny (mały) | 40 kW, narożny/skośny 20 kW |
| Masa ładunku | dzielona przez mnożnik ekwipunku serwera (x3 -> 1/3) |

## Argumenty PB

`mute`, `refresh`, `reset` (bazowa integralność kadłuba), `test` (dźwięk), `lock`, `unlock`, `missile`, `nomissile`, `eco on`, `eco off`, `gen off`, `gen auto`.

## Wydajność

Update10, kontrola lotu co tick, reszta to jedno małe zadanie na uruchomienie (wzorzec z AutoManagr).
