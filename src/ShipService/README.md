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

## Co warto wiedzieć

- Dopóki statek czeka na drona albo jest naprawiany, antena nadaje na 2000 m i widać go z tej odległości. Potem wraca poprzedni zasięg. Zmiana: `HelpRange`. `Ignore` w nazwie anteny zostawia ją w spokoju.
- `Ignore` w nazwie bloku wyklucza go z naprawy.
- Silnik, do którego nie ma innego dojścia, dron spawa od strony dyszy. Statek wyłącza na ten czas ten silnik i sąsiednie dmuchające w tę samą stronę, a włącza je 20 s po skończonej pracy. Znacznik `[SWFNet off]` w Custom Data silnika pilnuje tego także po Recompile. W grawitacji dron tej strony nie używa.
- Bloki zabudowane z każdej strony skrypt wypisuje jako "Do naprawy recznie".
- Uszkodzonego pancerza gra skryptom nie pokazuje.
- Odbudowa zniszczonych bloków z projektora używa tego samego kodu co w bazie (`src/StartShip/README.md`), ale na innym statku nie była jeszcze sprawdzana.
