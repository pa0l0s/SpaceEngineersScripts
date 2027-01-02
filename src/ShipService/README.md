# ShipService

Statek frakcji sam wzywa drona spawacza (`src/WelderDrone`), gdy ma uszkodzone bloki. Dla statków bez własnego skryptu. Skrypt z własną logiką dołącza zamiast tego moduły, patrz `docs/net-protocol.md`.

## Wgranie

1. `python tools/pbmin.py src/ShipService/Program.cs`
2. Wklej do bloku programowalnego na statku i kliknij Recompile.

Nic nie trzeba ustawiać. Po przebudowie statku kliknij Recompile.

## Czego potrzebuje statek

- duża siatka, kokpit albo Remote Control i antena,
- stoi w miejscu: silniki i tłumienie włączone, nikt nie steruje,
- wolny, niezadokowany, do 10 km od bazy drona i nie tuż przy niej (dalej niż 2 km ustaw antenie statku zasięg do samej bazy),
- dron na dyżurze (komenda `start` w jego PB). Części bierze ze swojej bazy.

## Obciążenie serwera

Serwer może uszkodzić blok programowalny, który liczy za długo ("Your PB ... has overheated due to excessive usage"). Skrypt pilnuje tego sam.

- **Limit:** `CpuTick`, domyślnie 0,05 ms na tick gry (średnia z ok. 3 s, 60 ticków to sekunda). Powyżej skrypt pracuje rzadziej.
- **Zmiana:** linia `CpuTick=0.03` w Custom Data tego PB, potem Recompile. `CpuTick=0` wyłącza limit.
- **Odczyt:** ostatnia linia panelu PB, np. `CPU 0.021 ms na tick, limit 0.05, najdluzszy cykl 1.2 ms`.
- **Co widzi serwer:** wpisz na czacie `!pblimiter status`. Komenda działa, jeśli serwer używa wtyczki HaE PBLimiter (jej komunikat jest identyczny). Jej fabryczny próg to 0,5 ms na tick, dla każdego bloku albo dla wszystkich bloków gracza razem. Progu tego serwera nie znamy.
- **Wzywanie naprawy jest wolne:** bez drona skrypt pracuje raz na ok. 1,7 s i sprawdza 15 bloków z terminalem naraz, a nowy przegląd zaczyna najwcześniej 30 s po początku poprzedniego (`RepairScanSec`). Świeże uszkodzenie, do którego jest łatwe dojście, zgłosi zwykle w ciągu ok. 45 s przy 100 takich blokach, a ok. 2,5 minuty przy 600. Każdy uszkodzony, zabudowany blok sprawdzany wcześniej dodaje do ok. 20 s. Powyżej limitu `CpuTick` nawet trzy razy później. Przyspiesza do 6 razy na sekundę dopiero, gdy dron leci albo spawa.
- Nowe bloki zauważa po minucie i po skończonym przeglądzie, na dużym statku więc po ok. 2 minutach.

## Co warto wiedzieć

- Dopóki statek czeka na drona albo jest naprawiany, antena nadaje na 2000 m i widać go z tej odległości. Potem wraca poprzedni zasięg. Zmiana: `HelpRange`. `Ignore` w nazwie anteny zostawia ją w spokoju.
- `Ignore` w nazwie bloku wyklucza go z naprawy.
- Silnik, do którego nie ma innego dojścia, dron spawa od strony dyszy. Statek wyłącza na ten czas ten silnik i sąsiednie dmuchające w tę samą stronę, a włącza je 20 s po skończonej pracy. Znacznik `[SWFNet off]` w Custom Data silnika pilnuje tego także po Recompile. W grawitacji dron tej strony nie używa.
- Bloki zabudowane z każdej strony skrypt wypisuje jako "Do naprawy recznie".
- Uszkodzonego pancerza gra skryptom nie pokazuje.
- Odbudowa zniszczonych bloków z projektora używa tego samego kodu co w bazie (`src/StartShip/README.md`), ale na innym statku nie była jeszcze sprawdzana.
