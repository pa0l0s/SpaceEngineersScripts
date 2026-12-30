# JumpFighter - projekt

Data: 2026-12-30. Blueprint: `JumpFighterS_1` (najnowszy folder `JumpFighterS*`). Projekt pokazany Pawłowi w rozmowie; jego odpowiedź: "sam konfiguruj bloki skryptem przy inicjalizacji. ucieczka away 2500m". Przyjęte jako zgoda z tą poprawką.

## Po co

Duży (large grid) myśliwiec z jump drive'em na serwer PvP. Paweł lata i walczy sam, skrypt robi resztę na **jednym** bloku programowalnym.

## Decyzje Pawła

- Dokowanie autopilotem.
- Ucieczka pod nieobecność: tryb "away from target", 2500 m. Blueprint `_1` ma do tego AI Move i Remote Control.
- Bloki konfiguruje skrypt przy inicjalizacji, Paweł niczego nie klika w terminalu.
- Zakres: skaner, dokowanie, wzywanie napraw, wzywanie dronów, O2/H2 i silnik wodorowy, nazwy i ustawienia bloków, łączność radio i laser, serwer PvP.

## Poza zakresem

- Eskorta i odwoływanie dronów: `AssaultDrone` leci tylko w podane miejsce. To osobna zmiana w tamtym skrypcie.
- Skakanie ze skryptu, autopilot bojowy, wybór celu (`cel`), poziomowanie w grawitacji, drugi PB, warhead.
- Dokowanie autopilotem w grawitacji (powyżej 0,05 g skrypt odmawia).

## Podejścia

1. **Szkielet FiteBriteDrone bez trybu drona, z ucieczką, nazwami i wezwaniem z LargeFighter (wybrane).**
2. LargeFighter z dokowaniem: odpada, ma 99 013 ze 100 000 znaków.
3. Prowadzenie na ekranie zamiast autopilota: Paweł wybrał autopilota.

## Zachowanie

- **Stany:** `PILOT` (skrypt nie dotyka sterów), `W PORCIE`, `LECI DO PORTU`, `DOKUJE`. Lecą same tylko po komendzie `dok`; `stop` oddaje stery od razu.
- **Connector:** autopilot używa tego, który patrzy do tyłu (albo ze znacznikiem `[Dok]`). Drugi jest ręczny. "Port" to połączenie ze stacją albo z większym statkiem; coś mniejszego przypięte do statku nie wyłącza silników.
- **Silniki:** autopilot leci na jonowych. Wodorowe dokłada, gdy same jonowe dają za mało przyspieszenia (ładunek) i jest wodór.
- **Koniec prób:** po `MaxTries` nieudanych podejściach, zepsutym connectorze, braku ciągu, żyroskopu albo prądu skrypt oddaje stery i pisze powód.
- **Ucieczka:** nikogo na pokładzie przez 10 s, czujnik działa, statek wolny (żaden connector, żadne podwozie) -> AI Move włączony. Ucieka blok Defensive. Kto leży w kriokomorze, jest nieobecny. Siadasz -> Move gaśnie w najbliższym przebiegu.
- **Ustawiane przy inicjalizacji:** Defensive: `Flee trigger` Always, `FleeMode` 0 (away), `FleeDistance` 2500, uniki, zachowanie włączone. Move: omijanie kolizji, wyłączony. Wieżyczki, czujnik, kamery, anteny, beacon, connectory, jump drive (ładowanie), zbiorniki, baterie, nazwy.
- **Drony bojowe:** kanał `PaoloDrone.foe`. Same, dopóki widać wroga, i 3 razy na komendę `drony`.
- **Naprawa:** moduły `Service`/`NetHelp`, po 60 s bez wroga i bez trafienia, gdy statek stoi.
- **Laser:** `LaserShip.cs`. Zwolniony w porcie, na komendę i dalej niż `LaserFarM` (20 km) od bazy, czyli też po skoku. Wraca sam po powrocie.
- **Radio:** 3500 m, przy działającym laserze 200 m, na czas wezwania dronów 5000 m. Beacon wyłączony.
- **Gaz i prąd:** generatory pracują, gdy H2 albo O2 jest poniżej 90 % i jest lód. Silnik H2: start poniżej 20 % baterii, gdy reaktory nie wystarczają, stop powyżej 40 %. W porcie: ładowanie baterii, `Stockpile` zbiorników H2, uran, lód i amunicja z kontenerów bazy.

## Ograniczenia

C# 6, whitelist gry, 100 000 znaków po `pbmin.py`, żadnych wartości gry wpisanych na stałe. Bloki szukane tylko przy Recompile i na `odswiez`. Gdy zabraknie znaków, ustępują ikonki kokpitu.

## Sprawdzanie

Build z `LangVersion=6`, symulator `tests/JumpFighterSim` na świecie z `tests/FiteBriteSim`, `pbmin.py`, kompilator gry (`pbcheck`), recenzja Codexa. Lot w grze sprawdza Paweł.
