# StartShipBase

Skrypt PB dla stacji `PaoloStartShipBase`, czyli `PaoloStartShip` przebudowanego na bazę. To kod z `src/StartShip` bez latania: baza nie szuka słońca, nie rusza żyroskopów i nie ucieka. Doszły Safe Zone i ekran produkcji.

## Wgranie do gry

1. `python tools/pbmin.py src/StartShipBase/Program.cs` - wersja do wklejenia trafia do schowka (ok. 86 z 100 tys. znaków).
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.
3. Wgraj do tego samego PB, w którym był StartShip: bloki, które stary skrypt wyłączył w trybie oszczędnym, nowy włączy z powrotem.

Argumenty: `refresh` - szuka bloków od nowa (Recompile robi to samo); `zlecenia-kasuj` - zeruje dziennik zleceń; `strefa` - potwierdza, że zgaszone strefy wyłączyłeś celowo (gasi alarm `STREFA NIE DZIALA` po wyłączeniu strefy albo zdjęciu bloku; przy kolizji lub `Inactive` usuń przyczynę albo wyłącz przełącznik).

Przy pierwszym starcie po StartShip skrypt raz wyłącza bloki AI Move, które stary skrypt włączył do ucieczki.

## Co zostało ze StartShip

Działa tak samo, opis jest w [README StartShip](../StartShip/README.md):

- generator O2/H2, reaktor, butle, tlen w kabinie
- zapas komponentów, podział kolejki między assemblery, opróżnianie rafinerii i assemblerów
- oszczędzanie prądu, gdy nikogo nie ma (światła, wykrywacz rud, LCD i kuchnia gasną; rafinerie i assemblery pracują, dopóki jest energia albo uran)
- ekrany PB, kuchni i survival kitu

## Co wypadło

- ustawianie do słońca i komendy `slonce`, `gora`, `odwroc`, `stop`
- sterowanie żyroskopem (włączanie, Override, moc według masy)
- droga hamowania i alarmy hamowania
- ucieczka z blokami AI
- postój przy podlatującym małym statku. Sensor dostaje teraz zasięg bazy + 2,5 m (`SensorMargin`) i skrypt nie włącza mu już wykrywania małych statków.

## Porty, naprawy i radio

Od 2026-12-29 robi to skrypt `src/TrafficControl` w osobnym bloku programowalnym tej stacji. StartShipBase nie używa radia. Bez TrafficControl stacja nie daje portów i nie woła drona.

## Safe Zone

Skrypt tylko czyta. Strefy sam nie włącza ani nie wyłącza i chipów nie przenosi.

- Pokazuje: strefa `wl` / `wyl` / `startuje` / `NIE DZIALA`, ile Zone Chipów jest w bloku Safe Zone i ile poza nim na bazie, na ile godzin starczą chipy z bloku. Bloki Safe Zone z `Ignore` w nazwie się nie liczą. Przy kilku strefach liczy się blok, w którym chipów jest najmniej.
- Stan bierze z opisu bloku (prawy dolny róg terminala: `Enabled`, `Initializing...`, `Disabled`, `Inactive`, `Safe Zone collision.`), bo sam przełącznik zostaje włączony także wtedy, gdy strefa się odlicza albo nie ruszyła przez kolizję lub brak chipa. Słowa są w CONFIG (`ZoneTxt...`), dla gry po angielsku.
- `wl?` / `startuje?`: skrypt nie rozpoznał opisu bloku i zna tylko przełącznik. Wtedy 120 s startu (`ZoneStartS`) odlicza sam, a panel PB pokazuje, co podaje blok. Wpisz te słowa do CONFIG.
- **Godziny liczy z całych chipów:** `ZoneChipHours = 1` to 1 chip na godzinę, jak w plikach gry. Serwer może to zmienić, a PB tego nie odczyta: sprawdź w panelu bloku i popraw stałą. Czasu do następnego chipa skrypt celowo nie czyta z opisu bloku, więc prawdziwy czas jest o część godziny dłuższy.
- Alarm `MALO CHIPOW`: strefa włączona, a chipy w bloku starczą na mniej niż 12 h (`ZoneAlarmH`). Chipy w kontenerach się nie liczą, dopóki nie trafią do bloku.
- Alarm `STREFA NIE DZIALA`: któraś strefa była włączona i zgasła, albo przełącznik jest włączony, a blok podaje `Inactive` albo kolizję stref. Gra sama ją wyłącza, gdy blok straci prąd, zostanie uszkodzony albo zabraknie chipa, a PB nie odróżni tego od wyłączenia ręką. Alarm znika, gdy strefa wróci. Po zgaszeniu strefy albo zdjęciu bloku gasi go też argument `strefa`; kolizja i `Inactive` przy włączonym przełączniku alarmują, dopóki trwają.
- Blok z `Ignore` w nazwie skrypt pomija.

## Ekrany kokpitu

| Ekran | Co pokazuje |
|---|---|
| środek: PRODUKCJA | rafinerie (ile pracuje, ile rudy na bazie), assemblery, zapas komponentów albo czego brakuje, strefa. Tytuł zmienia się w czerwony alarm |
| lewy górny: ENERGIA | bateria, moc paneli, pobór, czas do pełnej / pustej, reaktor |
| prawy górny: SLONCE | ile procent mocy znamionowej dają panele, moc w kW, ile paneli działa |
| lewy dolny: farmy | tlen z farmy, algi na godzinę, zapas alg i jedzenia |
| prawy dolny: gaz | H2, O2, lód, generator, chip = na ile godzin starczy strefa, domek = tlen w kabinie |

- Ruda to wszystko z rudy na bazie poza lodem, także w kontenerach.
- `rafinerie` na żółto = jest ruda, a żadna rafineria nie pracuje.
- Panel PB ma te same dane tekstem: `Strefa:`, `Rafinerie:`, `Assemblery:`.

## Tankowanie statków

Stacja tankuje wodorem mniejsze statki, więc trzyma zbiorniki pełne, dopóki ma lód: generator O2/H2 włącza się, gdy H2 albo O2 spadnie poniżej 95% (`GenOnPct`), i wyłącza przy 98% (`GenOffPct`). Stoi tylko bez lodu albo przy baterii poniżej 15% (`GenMinBat`); po takim postoju rusza dopiero od 20% baterii. Przy O2 poniżej 15% pracuje mimo słabej baterii.

## Surowce: czego jest mało

Dodaj panel LCD i wpisz `[SUROWCE]` w jego nazwie (`MatTag`), potem `refresh`. Ekran pokazuje sztabki do komponentów, najgorszy na górze:

```
SUROWCE  na 1 x baza  KOP!
Co  ██░░░░░░  21%   2.6 t / 12.2 t        KOP
Fe  █████▒▒░  84%   246.0 t / 317.3 t  +ruda 20.0 t
Ag  ████████ 120%   822 kg / 685 kg
```

- **Ile to "mało":** tyle sztabek, ile trzeba, żeby zbudować tę bazę jeszcze raz (`BaseCost`, razy `MatBases = 1`), plus sztabki na komponenty z `StockList`, których jeszcze brakuje do zapasu. Dla `PaoloStartShipBase` to 317 t Fe, 12,2 t Co, 10,7 t Si, 8,9 t Ni, 2,1 t żwiru, 1026 kg Au, 685 kg Ag i 307 kg Pt. Każdy silnik jonowy i wodorowy jest liczony w obu wersjach, bo baza zaopatruje też statki z silnikami drugiego rodzaju (`--as-built` liczy blueprint taki, jaki jest).
- **Zużycie:** każde zlecenie, które skrypt wstawia do assemblera, trafia do dziennika, linia na dzień: `2026-12-30 SteelPlate=1200 Motor=80`. Dziennik trzyma 7 dni (`MatLogDays`). Sztabki, które te zlecenia zjadły, dochodzą do potrzeb, a tytuł ekranu dostaje `+ 7 dni`. Zleceń wpisanych ręcznie dziennik nie widzi. **Dziennik żyje w pamięci bloku programowalnego (Storage)**, więc przeżywa Recompile i restart serwera. `Custom Data` jednego assemblera tylko go pokazuje: blok od linii `[ZLECENIA] zlecenia skryptu bazy...` do linii `[/ZLECENIA]`. Twoja własna linia, która tylko zaczyna się od `[ZLECENIA]`, blokiem nie jest. Skrypt ten blok pisze, ale nigdy z niego nie czyta: zmiana wierszy ręką niczego nie zmienia i zostanie poprawiona, skasowany blok wróci. Cały pozostały tekst w `Custom Data`, nad blokiem i pod nim, zostaje nietknięty, także dopisany w trakcie pracy skryptu. Gdy assembler z dziennikiem zniknie albo dostanie `Ignore` w nazwie, skrypt pokazuje dziennik w następnym; assembler z `Ignore` nigdy go nie dostaje. Gdy po Recompile blok jest na dwóch assemblerach, zostaje na jednym. Nowy blok programowalny zaczyna od pustego dziennika. Dzień z datą późniejszą niż zegar serwera czeka i nie liczy się do potrzeb. Kasowanie: argument `zlecenia-kasuj`. Wyłącznik: `MatLog`.
- **Magnez** idzie na amunicję, a z komponentów tylko na `Explosives` (w `StockList` domyślnie 0), więc ma próg wpisany ręcznie: `MatExtra = "Magnesium=300"` (kg sztabek, czyli ok. 100 skrzynek do gatlinga po 3 kg). Tak samo dopiszesz inne surowce.
- **Lód** ma własny wiersz (`lod`): potrzeba to lód na dopełnienie pustej części zbiorników H2 i O2 plus `IceSpare = 20000` kg rezerwy. 1 kg lodu daje 10 L O2 albo 20 L H2 (pliki gry: `IceO2`, `IceH2`), generator bierze lód na każdy gaz osobno.
- **Po przebudowie bazy** odpal `python tools/bpcost.py "PaoloStartShipBase"` i wklej wypisany wiersz `BaseCost` do CONFIG. PB nie odczyta, ile kosztuje blok, więc ta liczba jest z blueprintu i plików gry.
- Przy pustym `BaseCost` skrypt liczy po staremu: brakujące komponenty plus `MatSpare = 2` zestawy `StockList`. `MatExtra` i wiersz lodu działają zawsze, niezależnie od `BaseCost`, `StockList` i kolejek. Surowiec, którego żaden komponent z listy nie używa, nie ma wiersza, chyba że brakuje go kolejce assemblera.
- **Ruda na bazie liczy się jak sztabki, które da.** Na pasku sztabki są w kolorze, ruda na szaro. Wydajność rud i typów rafinerii jest z plików gry (`OreYield`, `RefYield`), moduły wydajności skrypt czyta sam. Liczy się najlepsza sprawna rafineria, która daną rudę przetopi; gdy żadna nie umie, ruda nie liczy się wcale. Złom (ruda i sztabka Scrap) liczy się jako żelazo.
- **`KOP`**: sztabki razem z rudą to mniej niż 30% potrzeb (`MatLow`). Kolor: czerwony poniżej 30%, żółty poniżej 60%.
- Panel PB ma to samo jednym wierszem: `Surowce do wydobycia:`.
- Ekran ma 10 wierszy (`MatRows`). Większa liczba to gęstsza lista, przy większej liczbie surowców wiersze same się zwężają.
- Sztabki zarezerwowane przez kolejki assemblerów się nie liczą, a to, co już w kolejce, liczy się jak zrobione. Gdy kolejkom brakuje sztabek, ten brak dolicza się do potrzeb.
- **Gwiazdka w tytule (`SUROWCE*`)**: w kolejce assemblera jest coś spoza receptur skryptu (butle, narzędzia, amunicja). Sztabek na to skrypt nie odejmuje, więc wolnych jest mniej, niż pokazuje ekran.
- **Radio dla koparek:** co 30 s (`MatRadioSec`) baza nadaje całą listę na kanale frakcji `SWFNet`, rodzaj `SUROWCE`. Potrzebna jest działająca antena na bazie. Wyłącznik: `MatRadio`. Format: `docs/net-protocol.md`. Koparki jeszcze tego nie czytają.

## Alarmy

`MALO O2` (<15%), `SLABA BATERIA` (<20%), `MALO H2` (<15%), `MALO CHIPOW`, `STREFA NIE DZIALA`.

## Sprawdzone

- Kompiluje się pełny i zminifikowany skrypt, także kompilatorem gry z jej listą dozwolonych typów.
- **W grze jeszcze nie uruchomiony.** Do sprawdzenia: odczyt przełącznika strefy (`SafeZoneCreate`) i opisu bloku (słowa `ZoneTxt...`), ikona chipa na ekranie gazu, ekran PRODUKCJA, dokowanie drona do stacji.
- **Testy:** `bash tests/StartShipBaseSim/run.sh` (generator O2/H2 i dziennik zleceń: zapis, pamięć bloku, 7 dni, cudzy tekst w `Custom Data`, zmiana assemblera, kasowanie, doliczenie sztabek). Prawdziwy skrypt na atrapach bloków, potrzebna zainstalowana gra. Reszty skryptu testy nie obejmują.
- Symulator StartShip nie obejmuje tej wersji.
