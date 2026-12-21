# SunChaser

Skrypt PB: trzyma statek atmosferyczny na energii słonecznej pod słońcem (waypoint Remote Controla) i sam ląduje, gdy kończy się bateria. Projekt: `docs/superpowers/specs/2026-12-21-sun-chaser-design.md`. Budowa statku: [STATEK.md](STATEK.md).

## Wgranie do gry

1. `python tools/pbmin.py src/SunChaser/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.

## Czego potrzebuje statek

- **Remote Control** dziobem do przodu.
- **Panele:** płasko na dachu + pionowe na wszystkich 4 bokach (przód, tył, lewo, prawo), nic nad nimi nie wystaje. Skrypt liczy kierunek słońca ze zwykłych paneli; narożne/skośne liczą się tylko do mocy.
- **Thrustery atmosferyczne:** nośne w dół + po kilka w każdą stronę (RC potrzebuje 6 kierunków).
- **Bateria.**
- Opcjonalnie: sensor w dół (szybsze przyziemienie), spadochrony, podwozie (auto-lock), Sound Block i światła z `[Sun]` w nazwie (alarm), ekran z `[SunChaser]` w nazwie (status).

## Lot

1. Na baterii wznieś się na wysokość przelotową (nisko: thrustery atmosferyczne słabną z wysokością) i ustaw się pod słońcem, trochę za nim.
2. Argument `start`. Skrypt zapamiętuje wysokość, ustawia waypoint 5 km w stronę słońca i reguluje prędkość tak, żeby słońce było ok. 15° od pionu przed statkiem.
3. `stop` - oddaje sterowanie od razu (RC wyłączony, override zdjęty, dampenery włączone).
4. `land` - lądowanie na żądanie.

Lądowanie automatyczne: gdy bateria spadnie poniżej progu (30% albo więcej, jeśli zejście z obecnej wysokości wymaga więcej energii). Statek opada 5 m/s, od 30 m (albo gdy sensor zobaczy ziemię) 1 m/s, kończy po zablokowaniu podwozia. Przy szybkim spadaniu (> 20 m/s poniżej 300 m) otwiera spadochrony.

Alarm (światła `[Sun]` na pomarańczowo + Sound Block `[Sun]`): w trakcie lądowania i gdy bateria < 40% w locie.

## Ekran `[SunChaser]`

Stan, moc słońca / nominalna, moc zawisu, bateria i próg lądowania, kąt słońca od pionu i jego kierunek względem dziobu (0 = przed nosem, + w prawo), prędkość aktualna / zadana, wysokość i prędkość pionowa, moc thrusterów nośnych i poziomych, przechył.

## Ustawienia (CONFIG)

`LandBatPct`, `WarnBatPct`, `SunZenithDeg`, `SunDeadbandDeg`, `SpeedGain`, `SpeedStep`, `MinSpeed`, `MaxSpeed`, `WaypointAhead`, `HeadingDeadbandDeg`, `DescentSpeed`, `FlareAlt`, `FlareSpeed`, `ChuteAlt`, `ChuteSpeed`, `LandEnergyMargin` - opisy w kodzie.

## Do sprawdzenia w grze

- Czy moc panelu ≈ moc nominalna × cos(kąt do słońca) - od tego zależy dokładność kierunku.
- Jak RC reaguje na zmiany `SpeedLimit` co sekundę.
