# StartShip

Skrypt PB dla statku kosmicznego `PaoloStartShip`: ustawia panele do słońca żyroskopem, pokazuje drogę hamowania i zapasy na 5 ekranach kokpitu, steruje generatorem O2/H2 i tlenem w kabinie. Silników nigdy nie rusza. Projekt: `docs/superpowers/specs/2026-12-26-start-ship-design.md`.

## Wgranie do gry

1. `python tools/pbmin.py src/StartShip/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.
3. Zatrzymaj statek z dala od asteroid i uruchom PB z argumentem `slonce`.

## Argumenty

- `slonce` - włącza ustawianie do słońca, drugi raz wyłącza. Statek staje do słońca górą albo dołem, jak ma bliżej.
- `gora` - to samo, ale do słońca zawsze staje góra statku. Drugi raz wyłącza.
- `odwroc` - użyj, gdy w trybie `gora` słońce świeci od spodu. Statek się przewraca i zapamiętuje stronę.
- `stop` - wyłącza i od razu oddaje żyroskop.
- Wielkość liter i polskie znaki nie mają znaczenia (`Góra` = `gora`). Panel PB od razu pokazuje ostatnie polecenie w wierszu `Polecenie`. Nie ma tego wiersza = od ostatniego Recompile żadne polecenie nie dotarło (Recompile czyści ten wiersz).
- `refresh` - szuka bloków od nowa (po dobudowaniu czegoś; Recompile robi to samo).

## Ustawianie do słońca

- Wszystkie panele patrzą w jedną stronę, więc znają tylko kąt do słońca. Skrypt przechyla statek 3 razy o 25°, liczy kierunek i obraca się na niego. Trwa to ok. 30 s. Kierunek pamięta także po Recompile.
- **Tryb `gora`:** panele i farmy są dwustronne, więc skrypt nie zmierzy, czy słońce jest nad statkiem, czy pod nim. Za pierwszym razem przyjmuje stronę bliższą górze. Jeśli trafi źle, daj raz `odwroc`. Potem śledzi słońce i pamięta stronę, także po Recompile. Po ok. 30 min bez śledzenia (tryb wyłączony, długi lot) słońce mogło przejść na drugą stronę, wtedy znowu `odwroc`.
- Mysz, Q/E albo WASD od razu oddają Ci stery. Po 5 s bez ruchu (`SunDelay`) statek wraca do słońca. W długim locie na wprost użyj `stop`, jeśli dziób ma zostać na celu.
- Na słońcu żyroskop jest wolny. Gdy moc spadnie, skrypt szuka od nowa. W cieniu czeka 2 minuty i próbuje znowu, potem coraz rzadziej (do 10 min).
- Nie obraca: w grawitacji, z zablokowaną płytą/podwoziem i po zadokowaniu do stacji albo dużego statku. Mały statek (np. koparka) zadokowany do Twojego nie przeszkadza, chyba że sam jest jeszcze gdzieś zadokowany albo trzyma się podwoziem lub płytą, także Twojego statku (`podwozie malego statku trzyma`).
- **Pierwszy test:** jeśli statek ucieka od celu i po minucie pokazuje "statek sie nie obraca", daj `stop` i zmień `AttitudeSign` na `1`.
- Zanim wyłączysz PB, daj `stop`. PB wyłączony w trakcie obrotu zostawia żyroskop zablokowany (ratunek: w panelu żyroskopu odznacz Override).

## Moc żyroskopu

- Skrypt sam ustawia moc żyroskopu do masy (z ładunkiem i zadokowaną koparką). Statek obraca się tak samo pusty i pełny, także pod myszą. Dla `PaoloStartShip`: ok. 12% przy 181 t, ok. 6% przy 88 t. Moc widać w panelu PB (`Zyroskop: moc`).
- Dalej za ostro albo za wolno: zmień `GyroAccel` (0.6). 0.3 = dwa razy łagodniej, 1.2 = dwa razy ostrzej.
- Suwak mocy przestawiony ręcznie skrypt cofa (różnicy do 5% wartości nie rusza). `GyroAccel = 0` wyłącza sterowanie mocą (ostatnia moc zostaje, ustaw ją suwakiem), a żyroskop z `Ignore` w nazwie skrypt pomija całkiem.

## Ekrany

| Ekran | Co pokazuje |
|---|---|
| środek: LOT | prędkość, droga i czas hamowania, ile H2 zje zatrzymanie, tłumiki. Tytuł zmienia się w czerwony alarm |
| lewy górny: ENERGIA | bateria, moc paneli, pobór, czas do pełnej / pustej |
| prawy górny: SLONCE | moc paneli w %, kąt; słońce w środku koła = panele prosto na słońce, w górę = dziób |
| lewy dolny: farmy (ikonki) | góra, ikona ze słońcem = produkcja teraz: tlen z farmy w %, algi na godzinę. Dół = zapas: algi, jedzenie (sztuki gotowe do zjedzenia) |
| prawy dolny: gaz (ikonki) | H2, O2, lód, generator (lód -> H2), silnik = na ile rozpędów do 100 m/s i zatrzymań starczy H2, domek = tlen w kabinie |

Kafelek wypełnia się jak zbiornik. Tło zapasu alg to postęp następnej algi: rośnie od dołu do góry, a gdy alga jest gotowa, zaczyna od początku. Liczy się najbliższa alga z dowolnej farmy (jedna farma robi 1 algę na 3 min w pełnym słońcu). Bez słońca pasek stoi. Jedzenie: czerwone = mniej niż pół żołądka, żółte = mniej niż półtora. Nie liczy nasion, surowego mięsa, zepsutych dań i napojów. Dokładną sytość pokazuje panel PB (100% = jeden pusty żołądek do pełna).

Skrypt zastępuje wbudowane aplikacje na tych ekranach (horyzont, zegar itd.). Ekran zwolnisz, ustawiając jego `Scr...` na `-1` w CONFIG.

**Survival kit:** na dużym ekranie każdego survival kitu statku skrypt pokazuje `ZAPASY STATKU`: H2, O2, baterie, jedzenie i algi (pomysł i układ kolegi, liczby te same co w kokpicie). `H2 / STOCKPILE` = któryś zbiornik tylko się napełnia. `NIE DZIALA` = któryś zbiornik albo bateria jest wyłączona, uszkodzona lub bez prądu. Ekran kitu z `Ignore` w nazwie zostaje w spokoju, a `KitScreen = false` wyłącza całość.

Hamowanie liczy każdy kierunek osobno, bo w bok, w górę i w dół ciągnie tylko 1 silnik, a w przód i w tył 2.

## Alarmy

`NIE WYHAMUJE` (brak ciągu w potrzebnym kierunku), `HAMOWANIE NIEPEWNE` (silniki działają, ale żaden zbiornik nie może im dać H2, np. wszystkie są w Stockpile), `MALO H2 NA STOP`, `MALO O2` (<15%), `SLABA BATERIA` (<20%), `MALO H2` (<15%).

## Generator O2/H2

- Włącza się, gdy H2 albo O2 spadnie poniżej 30% i jest lód. Wyłącza przy pełnych zbiornikach.
- Bateria poniżej 15%: generator stoi, chyba że O2 jest poniżej 15%.
- Ręczne przełączenie skrypt cofa. Generator z `Ignore` w nazwie zostawia w spokoju, a `GenControl = false` wyłącza sterowanie.

## Nikogo nie ma: oszczędzanie prądu

- Potrzebny sensor. Recompile i `refresh` ustawiają jego zasięg na cały statek i 2,5 m dookoła (`SensorMargin`, sensor sięga najwyżej 50 m w każdą stronę) oraz włączają wykrywanie graczy, właściciela i sojuszników. Liczy też to, co stoi na tłokach i rotorach, w położeniu z chwili Recompile. Po rozbudowie statku albo wysunięciu tłoka daj `refresh`. Sensor z `Ignore` w nazwie zostaje w spokoju i skrypt go nie używa.
- Gdy przez 30 s (`AwayDelay`) nikt nie siedzi w fotelu i sensor nikogo nie widzi, skrypt wyłącza assemblery, rafinerie, światła, wykrywacz rud i panele LCD oraz ustawia górę statku do słońca (jak `gora`).
- Dalej działa wszystko inne: survival kit, farmy, zbiorniki, generator, silniki, beacon, antena.
- Ktoś wraca albo siada: w ciągu sekundy włączają się te bloki, które wyłączył skrypt, i wraca poprzedni tryb słońca. To, co było wyłączone wcześniej, zostaje wyłączone. Skrypt pamięta to także po Recompile i restarcie serwera.
- Kolejki assemblerów i rafinerii stoją, gdy Cię nie ma. Blok, który ma pracować dalej, nazwij z `Ignore`.
- Bez sensora, z wyłączonym, zniszczonym albo bez wykrywania graczy nic się nie wyłącza. Gdy sensorowi zabraknie prądu, zostaje tak, jak było (żeby rafinerie nie dobiły baterii), a siadając w fotelu, włączasz wszystko. Wróg w zasięgu nie liczy się jako osoba. `AwayControl = false` wyłącza całość.
- **Uwaga przy dokowaniu koparką:** pilot w koparce nie siedzi w statku, więc pusty statek może się akurat obracać do słońca. Przed dokowaniem poczekaj, aż stanie.
- Panel PB: `Ludzie: sensor 1, fotele 0`.

### Ucieczka przed wrogiem (bloki AI)

- W trybie oszczędnym skrypt włącza blok AI Move (Flight), żeby blok AI Defensive mógł odlecieć statkiem. Gdy ktoś wraca albo siada, Move się wyłącza, w ciągu sekundy. Move włączony ręcznie wcześniej zostaje włączony.
- O tym, kiedy i dokąd uciekać, decyduje blok Defensive. Skrypt nie zmienia jego ustawień. `Flee trigger`: `Always` = ucieka, gdy wykryje pasujący statek w promieniu 2500 m; `When target locked` = dopiero gdy wróg namierzy statek; `When taking damage` = gdy statek dostaje obrażenia.
- Oba bloki muszą mieć włączone `AI Behavior`, a Defensive musi być włączony. Skrypt tego nie sprawdza dla `AI Behavior`.
- Podczas ucieczki skrypt nie obraca statku (zwalnia Override żyroskopu), dalej tylko dopasowuje moc żyroskopu do masy. Do słońca wraca 5 s po jej końcu. Zniszczony w ucieczce sensor jej nie przerywa.
- Skrypt nie włącza Move, a włączony przez siebie wyłącza, gdy coś trzyma statek: zablokowane podwozie, stacja albo zadokowany mały statek, który sam się czegoś trzyma. Zwykłe zadokowanie koparki nie przeszkadza. Move włączony ręcznie działa dalej także po zadokowaniu, wyłącz go wtedy sam.
- **Uwaga:** gdy wyjdziesz poza zasięg sensora, statek może odlecieć bez Ciebie. Jeśli siedzisz w koparce, zabierze ją ze sobą tylko zadokowaną.
- Panel PB: `Ucieczka: gotowa`, `czeka, az nikogo nie bedzie`, `LECI` albo `nie, ...` z powodem. Blok Move z `Ignore` w nazwie zostaje w spokoju, a `AwayFlee = false` wyłącza całość.

## Butle H2 i O2

- Recompile i `refresh` włączają Auto-Refill we wszystkich zbiornikach statku.
- Co 10 s skrypt przenosi butle z kontenerów statku do działającego zbiornika ich gazu z włączonym Auto-Refill. Tam się napełniają i zostają, więc pełne bierzesz prosto ze zbiornika. Butli z Twojego ekwipunku nie widzi: puste włóż do dowolnego kontenera. Butli z innych bloków (generator, kokpit, assembler) nie rusza.
- Mieści się 6 butli H2 (`LargeHydrogenTankSmall`) i 33 O2. Panel PB pokazuje `Butle: 4 w zbiornikach, 0 poza`. "Poza" to wszystkie butle na statku, które nie są w zbiorniku. Przyczyna to np. brak miejsca, brak połączenia przenośnikami, pusty lub wyłączony zbiornik, wyłączony Auto-Refill, butla w innym bloku niż kontener, `Ignore` w nazwie albo `BottleControl = false`.
- Zbiornik lub kontener z `Ignore` w nazwie zostaje w spokoju, a `BottleControl = false` wyłącza całość.

## Kabina

- Siadasz w fotelu: drzwi się zamykają, za każdym razem. Do tego czasu wentylator jest wyłączony, tlen rusza dopiero, gdy wszystkie drzwi są naprawdę zamknięte. Zablokowane drzwi = brak tlenu, a skrypt dalej próbuje je zamknąć.
- Wstajesz: po 2 s (`CabinDelay`) wentylator odsysa tlen do zbiornika. Drzwi zostają zamknięte, otwierasz je sam. **Zamknij hełm, zanim wstaniesz.**
- Skrypt działa tylko w chwili siadania i wstawania, pomiędzy możesz przełączać drzwi i wentylator ręcznie. Recompile przy pustym fotelu niczego nie rusza.
- Domek na ekranie gazu: tlen w %, `drzwi` (nie są zamknięte), `dziura`, `pelny zb.`, `brak zb.`, `brak` (nie ma działającego wentylatora). Pełny opis jest w panelu PB, wiersz `Kabina`: `zamyka drzwi`, `drzwi otwarte`, `nieszczelna` (dziura w kadłubie), `tlen 100%`, `odsysa 40%`, `bez tlenu`, `zbiornik pelny` (pełny zbiornik O2 nie przyjmie tlenu, kabina się nie opróżni), `brak zbiornika` (żaden zbiornik O2 nie działa).
- Dotyczy wszystkich drzwi i wentylatorów statku. Te z `Ignore` w nazwie zostają w spokoju, a `CabinControl = false` wyłącza całość.

## Sprawdzone

W symulatorze (prawdziwy skrypt, atrapa statku): szukanie słońca, cień, oddawanie sterów, hamowanie, generator, kabina, moc żyroskopu, jedzenie, butle, tryb oszczędny, ekran survival kitu, ucieczka (bloki AI jako atrapy), brak bloków.

W grze: skrypt się kompiluje i działa, kabina (drzwi, tlen), obrót do słońca w trybie `gora`, `odwroc`, obrót z zadokowaną koparką, moc żyroskopu, ekrany z ikonkami, tankowanie butli, pasek postępu alg, tryb oszczędny z sensorem, ekran survival kitu i włączanie bloku AI Move w trybie oszczędnym też. Do sprawdzenia w grze: odczyt produkcji alg na godzinę, prawdziwa ucieczka przed wrogiem.
