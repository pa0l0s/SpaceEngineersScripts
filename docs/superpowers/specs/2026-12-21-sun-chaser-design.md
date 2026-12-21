# SunChaser - statek, który goni słońce

Data: 2026-12-21. Status: do akceptacji (po recenzji budowniczego).

## Po co

Paweł chce statek atmosferyczny (pewnie large grid), który utrzymuje się w powietrzu tylko z energii słonecznej. Leci w okolicy równika na zachód z prędkością, z jaką przesuwa się słońce, więc panele cały czas mają pełne słońce. Na start i w razie problemów zostaje bateria.

Z wyliczeń na danych gry: duży panel (160 kW, 517 kg) utrzymuje ok. 6,3 t statku na thrusterach Large Flat Atmo (388 kN/MW), czyli panele to ok. 8% masy. Przy dobie 120 min punkt podsłoneczny na równiku (promień planety ok. 60 km) przesuwa się z prędkością ok. 52 m/s, a limit gry to 100 m/s.

## Cele

1. Pilot ręcznie wznosi się na baterii, ustawia pod słońcem i włącza asystę (argument `start`).
2. Skrypt co ok. 1 s wylicza kierunek słońca z mocy paneli i przesuwa waypoint Remote Controla. Statek leci na stałej wysokości, a słońce zostaje ok. 15° od zenitu, po zachodniej stronie.
3. Gdy bateria spadnie poniżej progu albo pilot da `land`, skrypt zniża lot i ląduje. Próg = większy z `LandBatPct` (30%) i energii potrzebnej na zejście (wysokość / `DescentSpeed` × moc zawisu × 1,5). *(decyzja budowniczego: chroni przed anty-celem "za późno")*
4. Przy niskiej baterii i w trakcie lądowania: alarm dźwiękowy (Sound Block) i światła w kolorze ostrzegawczym.
5. Spadochron jako ostatnia deska ratunku.

## Nie-cele

- Pełny autopilot ze startem i wznoszeniem: pilot robi to ręcznie.
- Powrót do bazy, nawigacja po GPS, omijanie gór (RC ma collision avoidance, ale nie jest planowane jako cecha).
- Biegun słońca (Paweł z doświadczenia: tam jest ciemno).
- Sterowanie żyroskopami i ciągiem w locie (wariant B, ewentualnie później).

## Anty-cele (porażka, nawet jeśli "działa")

- Statek spada, bo skrypt za późno zaczął lądować albo lądowanie jest za szybkie.
- Skrypt zostawia thrustery w override albo RC w autopilocie po `stop`/lądowaniu, przez co pilot traci kontrolę.
- Alarm nie odzywa się, kiedy bateria się kończy.

## Ograniczenia

- PB: C# 6, limit 100 000 znaków (do gry przez `tools/pbmin.py`), wzorzec Update10 + małe zadania jak w innych skryptach repo.
- API PB nie podaje kierunku słońca. Wylicza się go z `MaxOutput` paneli: moc panelu ≈ moc nominalna × |n·s| × niezasłonięta część (panele w grze są dwustronne, `TwoSidedPanel`; wewnętrzną stronę paneli ściennych zasłania kadłub, a strona osi wynika z położenia panelu względem środka masy), gdzie n to normalna panelu (dla paneli w grze `PanelOrientation` = (0,0,-1), czyli `WorldMatrix.Forward` bloku), a s to kierunek na słońce.
- Panele: płasko na dachu (główna moc, wysokość słońca) + pionowe na 4 bokach statku (strona świata). Nic nie może wystawać nad bocznymi panelami. Dokładnie pod słońcem panele pionowe dają ~0, stąd utrzymywanie słońca 15° od zenitu.
- Moc nominalna paneli (API jej nie podaje) z tabeli jak w BastionCopterHUD: large 160 kW, small 40 kW, narożne/skośne połowa.

- Statek ma osobne thrustery nośne (w dół) oraz nieliczne do przodu i do tyłu. RC używa poziomych thrusterów agresywnie, co marnuje energię (Paweł z doświadczenia), więc sterowanie w CHASE musi być łagodne: bez szarpania prędkością i kursem. Statek ma lecieć poziomo (pion jest ważny dla nośności).

## Wybrane podejście

**A: Remote Control prowadzi po waypoincie, skrypt ląduje sam** - wybór Pawła.

Rozważane:

| Wariant | Opis | Dlaczego tak / nie |
|---|---|---|
| **A (wybrany)** | Skrypt przesuwa waypoint RC kilka km przed statkiem na stałej wysokości i ustawia `SpeedLimit`; lądowanie bez RC: dampenery + override ciągu nośnego | mało kodu, RC robi trudną robotę; RC bywa sztywny |
| B | Własny kontroler (żyroskopy + ciąg), jak w PaoloAtmoDrone | precyzyjny, ale 2-3x więcej pracy i strojenia pod statek |
| C | Blok AI Flight Movement | PB nie ustawia mu trasy - odpada |

## Jak to działa

### Stany

```
OFF --start--> CHASE --bateria<próg lub "land"--> DESCEND --przy ziemi--> FLARE --podwozie/stoi--> LANDED
 ^                                                                                                   |
 +-------------------------------------- stop (z każdego stanu) ------------------------------------+
```

- **OFF**: skrypt tylko pokazuje dane (moc słońca vs potrzebna do zawisu, bateria, kierunek słońca). Niczego nie steruje.
- **CHASE**: RC autopilot włączony, collision avoidance włączone, waypoint co ok. 1 s.
- **DESCEND**: RC autopilot wyłączony, dampenery włączone, override ciągu nośnego tak, żeby opadać `DescentSpeed` (5 m/s). Alarm + światła.
- **FLARE**: poniżej `FlareAlt` (30 m nad gruntem) albo gdy sensor wykryje ziemię - opadanie `FlareSpeed` (1 m/s).
- **LANDED**: podwozie zablokowane (auto-lock) albo prędkość ~0 przy wysokości < 3 m: override zdjęty, alarm wyłączony, światła przywrócone.
- `stop` z każdego stanu: RC autopilot off, override zdjęty, światła i alarm przywrócone, dampenery on.

### Kierunek słońca (co ok. 1 s)

1. Dla każdego sprawnego panelu: r = `MaxOutput` / moc nominalna (0..1), n = `WorldMatrix.Forward`.
2. Najmniejsze kwadraty: s minimalizuje Σ (n·s − r)² po panelach z r > 0,02 (panele w cieniu nie wchodzą). Wynik normalizowany. Do kierunku używane są tylko standardowe panele (bez narożnych/skośnych, bo ich normalna jest niepewna); do mocy liczą się wszystkie.
3. Pion z grawitacji (`GetNaturalGravity`). Kąt od zenitu z = acos(s·up); kierunek poziomy h = s rzutowane na płaszczyznę poziomą.
4. Panele w cieniu (r ≈ 0) wchodzą jako ograniczenie n·s ≤ 0, więc przy oświetlonym dachu i jednej ścianie (typowy lot: słońce przed dziobem) wynik jest dalej jednoznaczny. *(decyzja budowniczego)*
5. Jakość: wynik pewny, gdy dach i co najmniej jedna ściana pionowa mają r > 0,02. Inaczej (zmrok, chmura) - waypoint i prędkość bez zmian. *(decyzja budowniczego)*

### Sterowanie w CHASE

- Kurs: h (słońce po zachodniej stronie, statek leci w jego stronę).
- Prędkość: v += k × (z − z0) co cykl, z0 = 15°, ograniczona do 0..`MaxSpeed` (100 m/s). Poniżej 3 m/s autopilot RC wyłączony, statek wisi na dampenerach, dopóki słońce nie ucieknie. *(decyzja budowniczego: RC z limitem ~0 zachowuje się niepewnie)* Słońce ucieka (z rośnie) → szybciej; słońce przed statkiem wraca do zenitu (z maleje) → wolniej.
- Łagodność (wymóg Pawła, oszczędzanie energii):
  - martwa strefa: przy |z − z0| < 3° prędkość zadana się nie zmienia,
  - zmiana `SpeedLimit` najwyżej o `SpeedStep` (0,5 m/s) na cykl, więc RC przyspiesza i hamuje powoli,
  - waypoint przestawiany tylko, gdy kurs słońca zmieni się o > 2° albo statek zbliży się do niego na < 1/2 `WaypointAhead` - RC nie poprawia kursu co sekundę,
  - waypoint daleko (`WaypointAhead` = 5 km), żeby RC nie hamował przed nim.
- Lot bez oporu powietrza: po rozpędzeniu utrzymanie prędkości prawie nic nie kosztuje, energia idzie na zmiany prędkości - stąd ważniejsza stała prędkość niż idealna pozycja pod słońcem.
- Ekran pokazuje osobno moc thrusterów nośnych i poziomych oraz przechył od pionu, żeby było widać, ile RC marnuje.
- Kierunek słońca liczony z rzeczywistych normalnych paneli (`WorldMatrix`), więc lekki przechył nie psuje wyniku.
- Waypoint: pozycja + h × `WaypointAhead`, na wysokości (odległości od środka planety) zapamiętanej przy `start`. RC: `ClearWaypoints`, `AddWaypoint`, `SpeedLimit = v`, `FlightMode = OneWay`, autopilot on.

### Lądowanie

- Wysokość nad gruntem z `TryGetPlanetElevation(Surface)`; sensor w dół (opcjonalny, z `[Sun]`/dowolny sensor skierowany w dół) przyspiesza przejście do FLARE.
- Override: thrustery, których ciąg działa w górę względem grawitacji. Regulator P na prędkość pionową; reszta thrusterów bez override, dampenery hamują ruch poziomy.
- Spadochron: Auto Deploy ustawiany w grze przez Pawła; dodatkowo skrypt otwiera spadochrony, jeśli prędkość opadania > `ChuteSpeed` (20 m/s) poniżej `ChuteAlt` (300 m).

### Alarm

- Sound Block z `[Sun]` w nazwie *(decyzja budowniczego, jak światła)*: dźwięk alarmowy w pętli w DESCEND/FLARE i gdy bateria < próg ostrzegawczy (40%) w CHASE.
- Światła: tylko światła z `[Sun]` w nazwie (żeby nie kłócić się z BastionCopterHUD, gdyby oba skrypty były na statku) zmieniają kolor na pomarańczowy/czerwony i migają; poprzedni kolor, stan i miganie zapamiętane i przywracane.

### Wyświetlanie

- `Echo` + opcjonalnie ekran z `[SunChaser]` w nazwie (LCD albo ekran kokpitu): stan, moc słońca vs potrzebna do zawisu, bateria, kąt od zenitu, prędkość zadana, wysokość.
- Moc potrzebna do zawisu: masa × grawitacja / (ciąg/moc thrusterów nośnych), z tabeli jak w BastionCopterHUD.

### Konfiguracja (CONFIG na górze skryptu)

`LandBatPct = 0.30`, `WarnBatPct = 0.40`, `SunZenithDeg = 15`, `MaxSpeed = 100`, `WaypointAhead = 5000`, `SpeedGain`, `SpeedStep = 0.5`, `SunDeadbandDeg = 3`, `HeadingDeadbandDeg = 2`, `DescentSpeed = 5`, `FlareAlt = 30`, `FlareSpeed = 1`, `ChuteAlt = 300`, `ChuteSpeed = 20`, kolory alarmu.

Argumenty: `start`, `stop`, `land`.

## Co skrypt rusza (i przywraca)

Tylko: autopilot, waypointy i `SpeedLimit` RC; dampenery kokpitu (włącza w DESCEND i przy `stop`); override thrusterów nośnych (zawsze zdjęty po LANDED/`stop`); światła i Sound Block z `[Sun]`; otwarcie spadochronów. Trybu baterii nie zmienia. *(decyzja budowniczego)*

## Zostawione budowniczemu

- Dokładne wzmocnienie regulatora prędkości (`SpeedGain`) i override - do dostrojenia w grze.
- Wybór dźwięku alarmu z `GetSounds` (jak w BastionCopterHUD).
- Nazwa projektu: `src/SunChaser`, dodany do solucji wg CLAUDE.md.

## Do sprawdzenia w grze (ryzyka)

1. Czy `MaxOutput` panelu rzeczywiście ≈ nominalna × cos(kąt) (i nie zależy od czegoś jeszcze, np. ułamka niezasłoniętych punktów).
2. Jak RC zachowuje się przy waypoincie przesuwanym co sekundę (czy nie hamuje przy każdej zmianie).
3. Długość doby na serwerze - wpływa na wymaganą prędkość, ale regulator dostosuje się sam, o ile mieści się w 100 m/s.
