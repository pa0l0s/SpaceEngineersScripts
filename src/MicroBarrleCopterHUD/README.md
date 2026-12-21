# MicroBarrleCopterHUD

HUD na ikonach i paskach dla MicroBarrleCopter (BuggyCockpit, 3 ekrany 256 px). Ten sam silnik co [BastionCopterHUD](../BastionCopterHUD/README.md), bez ekranu celu po locku.

## Wgranie do gry

1. Z katalogu repo: `python tools/pbmin.py src/MicroBarrleCopterHUD/Program.cs` - wersja bez komentarzy i wcięć trafia do schowka.
2. W grze: PB -> Edit -> zaznacz wszystko -> Ctrl+V -> Check Code -> OK.

Komentarze z sekcji `CONFIG` zostają w wersji do gry, reszta jest tylko w repo.

## Ekrany

W CustomData PB, sekcja `[MicroBarrleCopterHUD]`, klucze `Screen0`..`Screen2`. Każdy ekran to lista widgetów po przecinku.

- `off` - skrypt nie rusza ekranu.
- `tss:<nazwa>` - wbudowana aplikacja gry, np. `tss:TSS_ArtificialHorizon`.

Domyślnie:

| Ekran | Miejsce | Widgety |
|---|---|---|
| 0 | środek | `lamps,alert,alt,lift,thr` |
| 1 | lewy | `pwr,reactor,hull` |
| 2 | prawy | `ammo,enemy,enemies` |

Stara sekcja `[CopterHUD]` i dawne wartości `flight` / `power` / `combat` / `cycle` przechodzą na nowe automatycznie.

## Widgety

| Widget | Co pokazuje |
|---|---|
| `alert` | migające czerwone pole z najważniejszym alertem, zielona kropka gdy OK, niebieskie "ECO" w trybie oszczędzania |
| `pwr` | bateria: zielony = ładuje, pomarańczowy = rozładowuje, stalowy = stoi, czerwony = mało |
| `reactor` | uran w reaktorach; kolor paska: zielony = przybywa, pomarańczowy = ubywa, żółty = stoi; ikona = stan reaktora |
| `h2` | zbiorniki H2 (jeśli są) |
| `ice` | lód we wszystkich ekwipunkach, kolor ikony = generator O2/H2 (jeśli jest) |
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

- Rząd 1: **D** dampenery, **P** podwozie, **C** konektor, **AI** autopilot/bloki AI, **T** wieżyczki i Custom Turret Controllery, **Z** ECO (stalowy = śpi, cyjan = odlicza).
- Rząd 2 (tylko źródła, które statek ma): **R** reaktor (zielony = daje prąd, cyjan = czeka, żółty = brak uranu, czerwony = zepsuty), **H** silnik H2, **G** generator O2/H2, potem grupy alertów: strzałka = lot, piorun = zasilanie, celownik = walka.

## Alerty

Ekrany migają, a jeśli na statku jest Sound Block, gra dźwięk.

ZIEMIA (opadasz szybciej niż zdążysz wyhamować), RAKIETA, TRAFIENIE, ZAGROZENIE (wróg blisko i się zbliża), MASA > UDZWIG, PRZECIAZENIE, MALO ENERGII, BAT RECHARGE (bateria w Recharge poza dokiem), WROG, MALO AMMO, USZKODZENIA.

## Nadlatująca rakieta i lock

Event Controller, zdarzenie "Incoming Missile", dystans np. 3000 m: slot 1 = PB Run `missile`, slot 2 = PB Run `nomissile`.

Ekran celu jest wyłączony (`TargetScreenOnLock = false`), ale `lock` / `unlock` dalej śledzą cel. Kamery skanują losowy punkt stożka `ScanConeDeg` przed nosem; kamera dalej niż `CamSideM` od środka statku skanuje tylko w stronę od kadłuba.

## ECO (oszczędzanie energii)

Podwozie zablokowane albo konektor podłączony + nikt w kokpicie + brak walki przez `EcoDelaySec` (30 s):

- wyłącza thrustery, żyroskopy, projektory, światła (`EcoLightsOff`), opcjonalnie wieżyczki (`EcoTurretsOff`) - tylko te, które były włączone,
- reaktor pracuje tylko do ładowania: start poniżej `EcoBatResume` (90%), stop przy `EcoBatFull` (98%) i tylko gdy jest uran (`EcoMinUraniumKg`),
- wyjście natychmiast: pilot w kokpicie, odblokowanie, walka. Stan przeżywa recompile (Storage).

Nie zapisuj blueprintu w trakcie ECO - wyłączone bloki zostaną wyłączone w blueprincie.

## Argumenty PB

`mute`, `refresh`, `reset` (bazowa integralność kadłuba), `test` (dźwięk), `lock`, `unlock`, `missile`, `nomissile`, `eco on`, `eco off`.

## Wydajność

Update10, kontrola lotu co tick, reszta to jedno małe zadanie na uruchomienie (wzorzec z AutoManagr).
