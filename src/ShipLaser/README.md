# ShipLaser

Łącze laserowe między jednym statkiem a bazą. Statek zgłasza nim bazie każdego wroga, którego widzi, a baza wzywa drony bojowe (`src/AssaultDrone`). Przez to samo łącze gracz steruje statkiem z bazy. Jak to działa: `docs/laser-protocol.md`.

Stan 2026-12-29: w grze jeszcze nie sprawdzony.

## Wgranie

1. `python tools/pbmin.py src/ShipLaser/Program.cs`
2. Wklej ze schowka do bloku programowalnego **na statku i w bazie** (ten sam skrypt, osobny PB obok skryptu bazy) i kliknij Recompile.
3. Stacja jest bazą sama z siebie. Baza, która lata: wpisz `baza` w Custom Data tego PB.
4. Podleć statkiem w zasięg radia bazy. Na ekranie PB pojawi się `lacze 1/2`.

## Czego potrzeba

- po obu stronach: anteny laserowe (najlepiej 2, po przeciwnych stronach) i antena radiowa,
- na statku: wieżyczki, Custom Turret Controller albo sensor, żeby widział wroga; kokpit albo Remote Control, żeby znał swoją prędkość,
- ten sam właściciel albo frakcja po obu stronach.

## Co warto wiedzieć

- Nie zaznaczaj Permanent na antenach laserowych.
- Zasięg lasera skrypt ustawia sam: dystans + 20% + 500 m. Suwak w terminalu zostaw w spokoju. Górna granica: `LaserMax` w CONFIG.
- Radio jest potrzebne tylko do pierwszego połączenia. Potem statek może je mieć na krótkim zasięgu.
- Baza trzyma jeden statek naraz.
- `Ignore` w nazwie anteny laserowej, wieżyczki albo sensora wyłącza ten blok ze skryptu.
- Zgłaszani są tylko wrogowie, nie neutralni.
