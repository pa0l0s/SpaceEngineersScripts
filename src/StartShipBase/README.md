# StartShipBase

Skrypt PB dla stacji `PaoloStartShipBase`, czyli `PaoloStartShip` przebudowanego na bazę. To kod z `src/StartShip` bez latania: baza nie szuka słońca, nie rusza żyroskopów i nie ucieka. Doszły Safe Zone i ekran produkcji.

## Wgranie do gry

1. `python tools/pbmin.py src/StartShipBase/Program.cs` - wersja do wklejenia trafia do schowka (ok. 86 z 100 tys. znaków).
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.
3. Wgraj do tego samego PB, w którym był StartShip: bloki, które stary skrypt wyłączył w trybie oszczędnym, nowy włączy z powrotem.

Argumenty: `refresh` - szuka bloków od nowa (Recompile robi to samo); `strefa` - potwierdza, że zgaszone strefy wyłączyłeś celowo (gasi alarm `STREFA NIE DZIALA` po wyłączeniu strefy albo zdjęciu bloku; przy kolizji lub `Inactive` usuń przyczynę albo wyłącz przełącznik).

Przy pierwszym starcie po StartShip skrypt raz wyłącza bloki AI Move, które stary skrypt włączył do ucieczki.

## Co zostało ze StartShip

Działa tak samo, opis jest w [README StartShip](../StartShip/README.md):

- porty dla dronów spawających i innych statków, także małe porty (`LargeBlockInsetConnectorSmall`) dla statków z małym connectorem, np. `src/AssaultDrone`
- naprawa i odbudowa bazy przez drona z `src/WelderDrone`
- ekran portów `[SEAI] DOK`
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

## Alarmy

`MALO O2` (<15%), `SLABA BATERIA` (<20%), `MALO H2` (<15%), `MALO CHIPOW`, `STREFA NIE DZIALA`.

## Sprawdzone

- Kompiluje się pełny i zminifikowany skrypt, także kompilatorem gry z jej listą dozwolonych typów.
- **W grze jeszcze nie uruchomiony.** Do sprawdzenia: odczyt przełącznika strefy (`SafeZoneCreate`) i opisu bloku (słowa `ZoneTxt...`), ikona chipa na ekranie gazu, ekran PRODUKCJA, dokowanie drona do stacji.
- Symulator StartShip nie obejmuje tej wersji.
