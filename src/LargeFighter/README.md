# LargeFighter

Skrypt okrętu `LargeFighterMK1`: pilnuje statku, gdy pilot walczy sam albo nie ma go na pokładzie.

- prostuje statek w grawitacji i pilnuje kąta, przy którym ciąg jeszcze go utrzymuje;
- pod nieobecność pilota włącza blok AI Move, żeby blok Defensive mógł uciec;
- pokazuje stan światłami, ikonkami na ekranach kokpitów i survival kitu i tekstem na bloku programowalnym, rysuje skaner na przezroczystym LCD;
- pilnuje gazu i zasilania, w walce włącza własne spawarki i projektor, w porcie bazy dobiera zapas części;
- wzywa drony bojowe, gdy widzi wroga, a po walce drona spawacza;
- nazywa i ustawia bloki, zamyka drzwi;
- działa na dwóch blokach programowalnych: jeden pracuje, drugi czuwa.

**Jeszcze nie uruchomiony w grze**: przechodzi build, kompilator gry i testy na atrapach bloków. Lista "Do sprawdzenia w grze" jest niżej.

Projekt: `docs/superpowers/specs/2026-12-29-large-fighter-design.md`.

## Wgranie

1. `python tools/pbmin.py src/LargeFighter/Program.cs` skraca skrypt i kopiuje go do schowka (z `--no-clip` zapisuje tylko plik `Program.min.cs`).
2. Na ziemi albo w doku wklej skrypt ze schowka do **obu** bloków programowalnych statku i w każdym kliknij Recompile. Oba mają stać na głównym gridzie, nie na tłoku ani rotorze.
3. Po każdym dobudowaniu albo wymianie bloków sam kliknij Recompile w obu: skrypt nie szuka nowych bloków.
4. Ustaw ręcznie to, czego skrypt nie ustawia: `Flee trigger` w bloku Defensive (patrz "Ucieczka pod nieobecność") i projektor (patrz "Samonaprawa").

**Listę bloków statku (patrz "Naprawa przez drona") wklej na końcu**, nie przy pierwszym wgraniu:

1. Wgraj skrypt bez listy i sprawdź całą resztę.
2. Wklej listę do `CustomData` **jednego** bloku, głównego (tego, który nie pisze `CZUWA`), kliknij w nim Recompile i w pierwszych sekundach odczytaj w jego opisie liczbę `max` z linii `instr. N (max M)`. `max` to najcięższy przebieg od ostatniego Recompile; nie obejmuje samego startu skryptu ani przebiegu, który gra przerwała błędem `Script Too Complex`.
3. Dopiero gdy zostaje wyraźnie poniżej 50 000 (z szacunku, nie z pomiaru: samo czytanie listy to 20-30 tysięcy) i nie ma `Script Too Complex`, wklej listę do drugiego bloku i kliknij w nim Recompile.

Powód: skrypt czyta całą listę w jednym przebiegu zaraz po każdym starcie. Gdy ten przebieg jest za ciężki, a listę mają oba bloki, oba stają przy każdym starcie, dopóki jej nie usuniesz.

## Komendy

Argument bloku programowalnego. Wielkość liter i polskie znaki nie mają znaczenia.

- `odswiez` - szuka bloków od nowa, nazywa je i ustawia (bez stanu wyjściowego);
- `ucieczka` - wyłącza albo włącza ucieczkę pod nieobecność;
- `poziom` - wyłącza albo włącza poziomowanie w grawitacji;
- `skaner` - wyłącza albo włącza skaner i promienie kamer;
- `drony` - wyłącza albo włącza wzywanie dronów bojowych.

Nieznaną komendę skrypt zgłasza w opisie bloku programowalnego.

## Światła

Wszystkie światła statku (narożne i wewnętrzne) pokazują jeden stan, najwyższy z listy, który akurat trwa:

| Stan | Kolor | Miganie |
|---|---|---|
| ucieczka: leci blok Move, a do tego blok Defensive ucieka albo nikogo nie ma na pokładzie (sam `Flee trigger` z wyłączonym blokiem Move się nie liczy, trasa ustawiona ręcznie przy pilocie na pokładzie też nie) | czerwony | szybkie (co 0,5 s) |
| uszkodzenie albo utrata bloku w ostatnich 30 s | czerwony | wolne (co 1,5 s) |
| wróg (do 60 s po tym, jak zniknął, tak jak `WALKA` na ekranie) | pomarańczowy | stałe |
| mało wodoru albo amunicji, `MALO TLENU, BRAK LODU` albo `ZA CIEZKI` (alarm na ekranie stanu) | żółty | wolne |
| dron spawacz leci albo naprawia | niebieski | stałe |
| zadokowany (konektor połączony; samo podwozie się nie liczy) | zielony | stałe |
| spokój | biały | stałe |

- Skrypt ustawia kolor i miganie (`BlinkLength` 50%). Nie włącza ani nie wyłącza świateł: wyłączone przez Ciebie zostaje wyłączone.
- Zapisuje je tylko przy zmianie stanu, po starcie, przejęciu i `odswiez`, i tylko to, co się różni. Ręcznie zmieniony kolor zostaje do następnej zmiany stanu.
- Światło z `Ignore` w nazwie zostaje w spokoju. `LightControl = false` w CONFIG zostawia w spokoju wszystkie. Nowe światło dostaje stan po `odswiez` albo Recompile.

## Ekrany

Ekrany z ikonkami, jak w `StartShip`. Oba kokpity pokazują to samo:

| Ekran kokpitu | Co pokazuje |
|---|---|
| środek na górze: `LOT` | prędkość, droga i czas hamowania, przechył i limit (albo `ZA CIEZKI`), tłumiki, poziomowanie (szare `wl` = włączone, ale teraz nic nie robi: brak grawitacji, port, ziemia, leci blok Move). Tytuł zmienia się w czerwony alarm |
| lewy górny: `ENERGIA` | baterie z paskiem, reaktory (`wl` = któryś pracuje), uran, silnik wodorowy |
| prawy górny: `WALKA` | w tytule stan (`spokoj`, `WROG`, `TRAFIENIE`, `UCIECZKA`); najbliższy wróg i liczba kontaktów, amunicja dział (ikona i sztuki, najmniej z lewej), ucieczka (`uzbrojona` = czeka, aż nikogo nie będzie), wzywanie dronów bojowych |
| lewy dolny: naprawa (kafelki) | patrz niżej |
| prawy dolny: gaz (kafelki) | patrz niżej |
| klawiatura | skrypt jej nie rusza |

| Kafelek (rzędami) | Gaz | Naprawa |
|---|---|---|
| 1 | H2 w %, wypełnia się jak zbiornik | znak ostrzeżenia: uszkodzone bloki |
| 2 | O2 w %, tak samo | krzyżyk: stracone bloki |
| 3 | lód: kilogramy we wszystkich blokach | znak budowy: ile bloków brakuje według projektora, `-` = nie wiadomo |
| 4 | lód -> H2: generatory (`wyl` także, gdy żaden nie działa) | spawarka: własne spawarki |
| 5 | H2 -> prąd: silnik wodorowy (`PRACUJE`, `wyl`, `NIEDOSTEPNY`) | część: `ok` = zapas pełny; inaczej ikona pierwszej brakującej części i ile jej brakuje; `LISTA?` = niezrozumiały wpis w `Stock`; `-` = ładunek jeszcze nie policzony; `wyl` = `StockControl = false` |
| 6 | uran | antena: dron spawacz: `spawa`, `leci`, `wzywa`, `czeka`, powód, dla którego nie może przylecieć (`walka`, `start`...), `-` = nic do naprawy albo `RepairAsk = false` |

**Kolory:** zielony = dobrze, żółty = uważaj, czerwony = źle.

- wodór: czerwony poniżej 25% (`LowH2`), żółty poniżej 50%; baterie: 20% (`EngOnPct`) i 40%;
- tlen: żółty poniżej 50%, czerwony, gdy przy tym nie ma lodu (alarm `MALO TLENU, BRAK LODU`); lód: `brak` żółty, a przy niskim tlenie czerwony;
- amunicja: czerwona poniżej 50 sztuk (`LowAmmo`; po alarmie dopiero od 60 przestaje), żółta poniżej 100;
- hamowanie: czerwone `NIEMOZLIWE`, gdy silników nie starczy; przechył żółty ponad limitem.

**Alarmy w tytule `LOT`:** nowy alarm od razu (w ciągu ułamka sekundy od wykrycia) pojawia się w obu kokpitach, razem z trwającymi. Potem przy pilocie zmieniają się co 2 s, a przy pustym fotelu stoją wszystkie naraz. `Malo amunicji` jest bez rodzaju: który to, widać na `WALKA`.

**Survival kit:** na ekranie każdego kitu statku `ZAPASY STATKU`: H2, O2, baterie i lód. `NIE DZIALA` = któryś zbiornik albo bateria jest uszkodzona, wyłączona lub bez prądu (zniszczonych nie liczy), `STOCKPILE` = któryś zbiornik tylko się napełnia.

**Jak często:** każdy obrazek idzie przez sieć do wszystkich graczy, więc skrypt rysuje tylko tyle, ile trzeba. Kokpit z pilotem co sekundę, pusty kokpit i kit raz na 30 s (`SlowSec`), każdy ekran w innej sekundzie. W jednym przebiegu powstają najwyżej 2 ekrany i nigdy razem ze skanerem. Gdy piloci siedzą w obu kokpitach, ekrany odświeżają się co około 2 s. Po starcie i przejęciu najpierw rysuje się kokpit z pilotem, reszta w kilka sekund.

**Jak zwolnić ekran:** ustaw jego `Scr...` na `-1` w CONFIG (`ScrFlight`, `ScrEnergy`, `ScrFight`, `ScrRepair`, `ScrGas`; inna liczba przenosi obrazek na inny ekran). `CockpitScreens = false` zostawia w spokoju oba kokpity, `KitScreen = false` kit, `Ignore` w nazwie jeden blok. Skrypt zastępuje wbudowane aplikacje tych ekranów (horyzont, zegar); zwolniony ekran trzeba ustawić z powrotem ręcznie.

## Ekran stanu

Tekst na ekranie głównego bloku programowalnego, ze wszystkimi szczegółami. Pojawia się po ustawieniu bloków i zmienia najwyżej raz na sekundę. Czcionkę (Monospace, 0,65) skrypt ustawia tylko wtedy, gdy sam przełącza ekran na tekst.

| Linia | Znaczenie |
|---|---|
| `! ...` | alarmy: `Malo wodoru` (poniżej 25%, gaśnie powyżej 28%), `Malo amunicji: rodzaj sztuki` (poniżej 50 sztuk, gaśnie od 60; także rodzaj, którego nie ma wcale), `MALO TLENU, BRAK LODU` (tlen poniżej 50% albo brak sprawnego zbiornika tlenu, a lodu brak; gaśnie powyżej 53%), `SILNIK H2 PRACUJE`, `BRAK ZASILANIA: silnik H2 niedostepny` (silnik jest potrzebny, a żaden nie może ruszyć: zniszczony, uszkodzony, brak go albo ma `Ignore`), `BRAK URANU` (nie ma uranu i żaden reaktor nie pracuje), `ZA CIEZKI` (ciąg w górę nie przekracza ciężaru o 2%: statek nie utrzyma wysokości; w porcie się nie pojawia), `WALKA: wrog` / `WALKA: obrazenia` (60 s po ostatnim wrogu albo uszkodzeniu) |
| `Predkosc`, `Hamowanie` | prędkość oraz droga i czas do zatrzymania na tłumikach, z działającymi silnikami i przy obecnej grawitacji; `NIEMOZLIWE`, gdy silników nie starczy; `brak`, gdy nie ma kokpitu ani Remote Control |
| `Ucieczka` | stan ucieczki, patrz niżej |
| `Poziom` | przechył i limit w stopniach (`12 / 25 st.`) albo powód, dla którego asysta nie działa, patrz niżej |
| `Wodor`, `Tlen`, `Baterie` | poziom; `brak`, gdy nie ma zbiornika albo baterii |
| `Lod`, `uran` | kilogramy we wszystkich ładowniach i blokach statku |
| `Amunicja` | sztuki w ładowniach i broniach, tylko rodzajów, które przyjmują bronie statku (magazynki broni ręcznej się nie liczą). Rodzaje są poznawane przy starcie i po `odswiez` |
| `Uszkodzone`, `stracone` | bloki z terminalem: uszkodzone albo niedospawane, oraz zniszczone od startu (lub `odswiez`). Pancerz się nie liczy |
| `Brakuje blokow (projektor)` | ile bloków projekcji nie jest zbudowanych, według ostatniego odczytu; linia znika, gdy nic nie brakuje albo skrypt tego nie wie |
| `Naprawa: do zespawania`, `Zniszczone`, `Odbudowa`, `Do naprawy recznie` | co ma zrobić dron spawacz i na co czeka, patrz "Naprawa przez drona" |
| `Dron naprawczy nie teraz` | statek jest uszkodzony, ale milczy; powód: `walka`, `ucieczka`, `statek leci`, `start` (pierwsze 60 s po starcie skryptu) |
| `Brak w zapasie` | części z listy zapasu, których na statku jest za mało, i ilu brakuje (patrz "Samonaprawa") |

Wroga widzą wieżyczki, czujnik (wróg na pokładzie; skrypt sam włącza w nim wykrywanie wrogów) i blok Defensive. Same kamery skanera walki nie przedłużają: potrafią śledzić statek albo stację na 10 km i walka nigdy by się nie skończyła. Stan paliwa i ładunku ma najwyżej około 1 s, uszkodzeń około 2 s.

## Dwa bloki programowalne

- Główny jest działający blok o niższym numerze (EntityId, nie widać go w grze). Tylko on pracuje.
- Drugi czuwa i niczego na statku nie dotyka. Jego opis i ekran pokazują `CZUWA` i `Znak zycia: N s temu` (`brak`, dopóki żadnego nie usłyszał).
- Przejmuje po 5 s bez znaku życia (główny stanął po błędzie albo jego znak nie dochodzi), a gdy główny jest wyłączony albo zniszczony, w ciągu około 1 s. Po Recompile drugi blok czeka do 5 s na znak życia głównego, zanim sam zacznie pracować.
- Gdy główny wróci, drugi znów czuwa i przy tym raz zwalnia Override żyroskopów.
- Komendę można podać dowolnemu z nich: czuwający przekazuje ją głównemu. Komenda podana czuwającemu w ciągu 5 s po awarii głównego przepada bez komunikatu: podaj ją jeszcze raz.
- Blok programowalny z `Ignore` w nazwie zawsze czuwa, a drugi nie liczy go jako rywala.
- **Uwaga przy wymianie bloku programowalnego:** nowy blok, który dostanie niższy numer od drugiego, to świeżo uruchomiony blok główny, więc wprowadza stan wyjściowy (blok Move, spawarki i projektor wyłączone, drzwi zamknięte) także w locie. Recompile rób na ziemi albo w doku.
- Gdyby przy włączonym głównym drugi nie przechodził w czuwanie albo pisał `Znak zycia: brak`, ustaw w CONFIG `BeatByData = true` w obu blokach: znakiem życia jest wtedy licznik w pierwszej linii `CustomData` głównego bloku. W tym trybie po wymianie bloku programowalnego **koniecznie** Recompile w obu: inaczej oba mogą pracować naraz.

**Po dobudowaniu albo wymianie bloków kliknij Recompile w obu blokach programowalnych** (albo podaj `odswiez`: odświeża tylko główny blok, więc np. Override nowego żyroskopu czuwający po przejęciu by zostawił). Skrypt sam nie szuka nowych bloków (wyjątek: blok odbudowany z listy statku, patrz "Samonaprawa"); zniszczone pomija. `Ignore` w nazwie bloku zostawia go w spokoju.

## Nazwy bloków

Główny blok nadaje nazwy przy każdym starcie i Recompile, gdy przejmuje statek oraz po `odswiez`. Robi to po 40 bloków na przebieg, więc przy około 230 blokach trwa to około 2 s. Przedrostek to wielkie litery i cyfry z nazwy siatki (`LargeFighterMK1` daje `LFMK1`); kierunki są względem kokpitu.

| Blok | Nazwa |
|---|---|
| kamera | `LFMK1.Camera Front 1` ... `Front 7`, `Back 1`, `Back 2`, `Up`, `Down`, `Left`, `Right` |
| silnik (kierunek, w który pcha statek) | `LFMK1.Thruster H2 Up 3`, `LFMK1.Thruster Ion Back 1` |
| wieżyczka (strona, na której stoi) | `LFMK1.Artillery Top 1`, `LFMK1.Assault Bottom 2`, `LFMK1.Gatling Left 1`, `LFMK1.Interior Front` |
| konektor | `LFMK1.Connector Down` |
| spawarka, wabik | `LFMK1.Welder Wing Left`, `LFMK1.Welder Tank 1`, `LFMK1.Decoy Wing Right` |
| bloki programowalne | `LFMK1.PB 1` (ten o niższym numerze, główny), `LFMK1.PB 2` |
| reszta | przedrostek i dotychczasowa nazwa: `LFMK1.Gyroscope 1`, `LFMK1.Tools` |

- Numer dostają bloki o tej samej nazwie, w kolejności położenia na statku. Numer nadany przez grę (`Gyroscope 2`) znika, numer w nazwie wpisanej ręcznie zostaje.
- **Własna nazwa:** nazwa zaczynająca się od `LFMK1.` nie jest zmieniana. Zmień nazwę jak chcesz, byle z przedrostkiem z kropką.
- `Ignore` w nazwie: skrypt nie zmienia ani nazwy, ani ustawień.
- Po zmianie nazwy siatki zmieni się przedrostek i bloki dostaną drugi przed dotychczasowym. Żeby tego uniknąć, wpisz `NamePrefix = "LFMK1"` w CONFIG.
- Bez kokpitu i Remote Control nie ma kierunków, więc bloki zostają bez nazw; ustawienia są wprowadzane. Po naprawie kokpitu podaj `odswiez` albo Recompile.
- Nazwa siatki bez wielkich liter i cyfr nie daje przedrostka: bloki zostają bez nazw, a opis bloku programowalnego to zgłasza.

## Ustawienia bloków

W tych samych chwilach co nazwy (zapisywane jest tylko to, co się różni):

- wszystkie bloki: ukryte na HUD (`ShowOnHUD` wyłączone);
- anteny: włączone, nadają, zasięg `QuietRange` (1000 m), poza czasem wezwania dronów bojowych albo drona spawacza (niżej); beacon wyłączony (`BeaconRange = 0`);
- kamery: raycast włączony; czujnik: włączony, obejmuje kadłub, wykrywa graczy, właściciela, sojuszników i wrogów;
- żyroskopy: moc 100%; blok Move: unikanie kolizji i wyrównanie do grawitacji włączone;
- wieżyczki: zasięg na koniec suwaka i cele z tabeli niżej; neutralni nie są celem. Artyleryjska strzela także do małych statków, bo to wieżyczki wykrywają wrogów dla skanera.

| Wieżyczka | Duże statki i stacje | Małe statki | Postacie | Rakiety | Meteory |
|---|---|---|---|---|---|
| artyleryjska | tak | tak | nie | nie | nie |
| szturmowa | tak | tak | nie | nie | nie |
| Gatlinga | nie | tak | tak | tak | tak |
| wewnętrzna | nie | tak | tak | tak | nie |

**Stan wyjściowy** skrypt wprowadza tylko po starcie i Recompile głównego bloku: spawarki, projektor i blok Move wyłączone, drzwi zamknięte, Override żyroskopów wyłączony, stary znacznik zasięgu `SWFNet zasieg ...` w `CustomData` anten usunięty (znacznika wezwania dronów `LF zasieg ...` to nie dotyczy). Gdy drugi blok przejmuje statek albo podasz `odswiez`, nie jest to ruszane (poza Override żyroskopów, który przejmujący zawsze zwalnia).

Przełączniki w CONFIG: `NameBlocks`, `NamePrefix`, `SetAntennas` (anteny i beacon; przy `false` zasięg podnosi już tylko wołanie drona spawacza, wyłączysz je przez `RepairAsk = false`), `SetTurrets`, `SetSensor`, `QuietRange`, `BeaconRange`, `SensorMargin`, `WingOff`.

Jeśli w opisie bloku programowalnego pojawi się `Wiezyczki: zasieg i cele ustaw recznie (...)`, gra na tym serwerze nie dała skryptowi ustawić wieżyczki; reszta działa.

## Gaz i zasilanie

**Generatory O2/H2** (wszystkie naraz):

- włączają się, gdy wodór spadnie poniżej 90% albo tlen poniżej 50%, i jest lód;
- wyłączają się, gdy wodór dojdzie do 99% i tlen do 90%, albo gdy skończy się lód;
- generator robi oba gazy naraz: przy pełnym wodorze i niskim tlenie pracuje dalej (tlen ma pierwszeństwo);
- po zadokowaniu wyłączają się i statek bierze gaz z bazy. Własny lód idzie w ruch, gdy gaz, którego brakuje, nie rośnie przez 15 s (`DockWait`); potem pracują do pełna. Skrypt nie przełącza zbiorników na `Stockpile`;
- generatory włączone przed Recompile albo przejęciem przez drugi blok programowalny pracują dalej, także w porcie, aż zbiorniki będą pełne;
- lód z ładowni skrypt przenosi do generatorów (jeden stos na sekundę).

**Silnik wodorowy** (ostateczność):

- włącza się, gdy żaden reaktor nie pracuje (zniszczony, wyłączony albo bez uranu) i baterie spadną poniżej 20% (liczone są tylko te, które oddają prąd: włączone i nie w trybie `Recharge`); wyłącza się przy 50%, gdy reaktor wróci, i zawsze w porcie;
- **rezerwa lotu:** gdy wodoru jest mniej niż 30%, silnik rusza dopiero poniżej 5% baterii i staje przy 10%. Po spadku pod rezerwę ponownie rusza normalnie dopiero od 35% wodoru.

Skrypt przełącza też bloki przełączone ręcznie. Żeby blok zostawić w spokoju, dopisz `Ignore` do nazwy albo w CONFIG ustaw `GenControl = false` / `EngineControl = false`.

## Ucieczka pod nieobecność

Gdy przez 10 s (`AwayDelay`) nikogo nie ma na pokładzie, a statek jest wolny (konektor nie połączony, podwozie nie zaczepione), skrypt włącza blok AI Move. Kiedy i dokąd lecieć, decyduje blok AI Defensive; jego ustawień skrypt nie zmienia.

**Ustaw raz w bloku Defensive:** `Flee trigger` = `Always` (ucieka, gdy tylko wykryje wroga; `When target locked`: dopiero gdy wróg namierzy statek, `When taking damage`: gdy statek dostaje obrażenia, `Never`: nigdy) i cel ucieczki (GPS albo beacon), jeśli ma lecieć w konkretne miejsce. Blok ma być włączony.

- **Na pokładzie** jest ten, kto siedzi w kokpicie albo steruje przez Remote Control, i każdy, kogo widzi czujnik (poza wrogami). Kto leży w kriokomorze, liczy się jako nieobecny.
- Gdy ktoś siada, skrypt wyłącza blok Move od razu (przebieg albo dwa); gdy wchodzi w zasięg czujnika, w ciągu około 1 s.
- Bez działającego czujnika skrypt nie wie, czy ktoś jest na pokładzie, więc nie zaczyna ucieczki. Czujnik zniszczony w trakcie lotu jej nie przerywa.
- Gdy w trakcie nieobecności przejmuje drugi blok programowalny, Move zostaje włączony i lot trwa dalej.
- Blok Move włączony ręcznie (np. do trasy) skrypt zostawia, dopóki blok Defensive nie ucieka. Gdy Defensive ucieka, a ucieczka nie jest dozwolona, skrypt wyłącza każdy blok Move bez `Ignore`, także włączony ręcznie: statek nie odleci z pilotem przy sterach. Niedozwolona jest, gdy ktoś jest na pokładzie, nikogo nie ma krócej niż 10 s, nie działa czujnik, statek jest zadokowany albo zaczepiony, albo ucieczka jest wyłączona komendą. Blok Move zostawiony włączony ręcznie i użyty do ucieczki też wyłącza się po powrocie pilota. Potem trasę trzeba włączyć od nowa.
- **Wyjątek po przejęciu przez drugi blok programowalny:** jeśli pilot usiadł, zanim drugi blok zaczął pracę, a blok Defensive właśnie przestał uciekać albo został zniszczony, lecący blok Move wygląda jak trasa ustawiona ręcznie i zostaje włączony. Wyłącz go wtedy ręcznie.
- W grawitacji skrypt włącza blokowi Move wyrównanie do poziomu, poza nią wyłącza.
- `Ignore` w nazwie bloku Move: skrypt go nie rusza, więc sam pilnuj, żeby nie uciekł z pilotem albo z portu.

| Linia `Ucieczka:` | Znaczenie |
|---|---|
| `czeka, az nikogo nie bedzie` | ktoś jest na pokładzie, reszta jest w porządku |
| `gotowa` | nikogo nie ma, Move włączony; statek odleci, gdy blok Defensive znajdzie wroga |
| `LECI` | statkiem leci blok Move |
| `nie, ...` | nie ucieknie; powód: `wylaczona komenda`, `brak dzialajacego sensora`, `konektor polaczony`, `podwozie zaczepione`, `blok Defensive nie dziala`, `Flee trigger = Never`, `blok Move nie dziala` |

Komenda `ucieczka` wyłącza ją i włącza. Drugi blok programowalny zna jej stan i trzyma się go po przejęciu (w trybie `BeatByData = true` nie, bo wiadomości wtedy nie dochodzą). Po Recompile głównego bloku i po wczytaniu świata obowiązuje znów wartość `AwayFlee` z CONFIG (włączona).

## Poziomowanie w grawitacji

W grawitacji (powyżej 0,05 g) statek wisi na silnikach pod spodem. Za mocno przechylony spada, bo ciąg już go nie utrzymuje.

- **Mysz puszczona** (0,5 s bez myszy i klawiszy przechyłu): skrypt włącza Override żyroskopów i ustawia statek do poziomu. Nie obraca go wokół pionu. W poziomie (do 0,5°) zwalnia żyroskopy i włącza się znów od 1°.
- **Pilot rusza myszą albo przechyla:** steruje sam, Override jest wyłączony, dopóki przechył mieści się w limicie.
- **Limit przechyłu:** skrypt nie pozwala przekroczyć kąta, przy którym statek jeszcze utrzyma wysokość, i cofa statek 2° poniżej limitu. Obracać się w lewo i w prawo można wtedy dalej, ale wolniej: najpierw hamowany jest przechył. Przy szybkim obrocie zaczyna hamować wcześniej, przed limitem: duży statek nie zatrzyma się w miejscu.
- Limit skrypt liczy co 0,5 s z ciągu działających silników i masy, więc maleje z ładunkiem i po stracie silników. Gdy ciąg nie wystarcza, limit wynosi 0, ekran pisze `ZA CIEZKI`, a pilot może tylko obracać statek wokół pionu. Żeby mimo to sterować swobodnie, wyłącz asystę komendą `poziom`.
- Limit obowiązuje też przy wyłączonych tłumikach: do celowego nurkowania wyłącz asystę komendą `poziom`.
- Wszystkie kokpity i Remote Control muszą stać tak samo jak główny kokpit (ten sam przód i góra): po utracie głównego skrypt bierze inny działający fotel za wzór, co jest poziomem i przodem.
- Liczy się mysz z fotela, który steruje statkiem (najpierw główny kokpit), nie pasażera.
- Tuż po odłączeniu z portu limit nie działa, dopóki skrypt nie zmierzy ciągu na nowo (około 0,5 s).
- Gdy nikogo nie ma w kokpicie, a statek wisi w grawitacji, asysta trzyma poziom.
- W przestrzeni, w porcie, na zaczepionym podwoziu, na ziemi (wolniej niż 0,5 m/s i niżej niż 25 m nad powierzchnią) i gdy leci blok Move asysta zwalnia żyroskopy. Zawis niżej niż 25 m też liczy się jako ziemia.
- Skrypt zwalnia też Override włączony ręcznie: żeby kręcić statkiem przez Override, dopisz `Ignore` do nazwy żyroskopu. Nie dopisuj `Ignore`, gdy skrypt właśnie prostuje statek: Override zostanie włączony i trzeba go wyłączyć ręcznie.

| Linia `Poziom:` | Znaczenie |
|---|---|
| `12 / 25 st.` | asysta działa: przechył 12°, limit 25° |
| `brak grawitacji`, `konektor polaczony`, `podwozie zaczepione`, `leci blok Move`, `statek stoi na ziemi`, `brak kokpitu` | nic nie robi, żyroskopy wolne |
| `wylaczony komenda` | wyłączona komendą `poziom` |

Komenda `poziom` wyłącza ją i włącza. Drugi blok programowalny zna jej stan, tak jak stan ucieczki; po Recompile głównego bloku asysta jest znów włączona.

Ustawienia w CONFIG: `LevelGain` i `LevelRate` (jak szybko prostuje), `LevelSafety` (jaka część kąta granicznego jest dozwolona), `LevelBack`, `LevelDelay`, `LevelFree`, `TurnStart`, `MouseYaw`, `GroundSpeed`, `GroundAlt`. Jak szybko żyroskopy obracają statek, skrypt uczy się sam z własnych obrotów; pierwszy raz po Recompile hamuje przed limitem ostrożniej.

## Skaner

Na przezroczystym LCD przed przednim kokpitem: kto jest wokół statku. Płaski dysk widziany ukośnie od tyłu, statek (trójkąt) w środku, przód statku w górę ekranu.

```
            . - ~ ~ ~ - .
        . '       |       ' .          o  wrog nad plaszczyzna
      /      .----+----.      \        |  (slupek w dol do dysku)
     |      /     |     \      |       |
     |-----+------A------+-----|   ----+----
     |      \     |     /      |
      \      '----+----'      /     |
        ' .       |       . '       |  wrog pod plaszczyzna
            ' - . _ . - '           o  (slupek w gore do dysku)
   2 km                 Wrogow: 3
```

- Kontakt to kropka na słupku. Stopa słupka (kreska) pokazuje kierunek i odległość w płaszczyźnie statku, długość słupka: jak wysoko nad nią albo pod nią jest kontakt.
- **Barwa** mówi, co to jest:

| Kontakt | Barwa |
|---|---|
| wrogi duży statek albo stacja | czerwony |
| wrogi mały statek | pomarańczowy |
| wroga postać | różowy |
| neutralny i bez właściciela | żółty |
| sojusznik | zielony |

- **Jasność** mówi, kto go jeszcze śledzi:

| Jasność | Co znaczy |
|---|---|
| pełna | celuje w niego wieżyczka albo widzi go czujnik (w ostatnich 2 s, `TurretFresh`). Wróg w zasięgu, którego żadna wieżyczka nie wybrała na cel, jest ciemniejszy |
| ciemniejsza (55%, `ScanDim`) | wieżyczki i czujnik go nie widzą; śledzą go kamery albo ktokolwiek widział go w ostatnich 5 s (`ContactStale`) |
| najciemniejsza (28%, `ScanDark`) | nikt go nie widzi od ponad 5 s; po 20 s od ostatniego widzenia (`ContactKeep`) znika |

  Daleki kontakt śledzony tylko kamerami może skakać między ciemniejszym a najciemniejszym: kamera ładuje zasięg promienia i nie zawsze zdąży potwierdzić go w 5 s.
  Gdy wieżyczka znów go namierzy, wraca pełna jasność. Do zniknięcia kontakt jest rysowany tam, gdzie byłby, lecąc dalej prosto.
- Własnych statków, załogi, sojuszniczych i neutralnych postaci, rakiet i asteroid skaner nie pokazuje. Wrogie postacie wykrywają tylko wieżyczki Gatlinga i wewnętrzne, czujnik i przypadkowo promień kamery (artyleryjskie i szturmowe nie celują w postacie).
- W lewym rogu odległość do brzegu dysku: 1, 2, 5 albo 10 km, najmniejsza, która mieści wszystkich **wrogów** (bez wroga: wszystkie kontakty). Dalszy kontakt, także neutralny podczas walki, jest rysowany na brzegu. Skala rośnie od razu, a maleje dopiero, gdy najdalszy wróg zejdzie poniżej 85% mniejszego stopnia (`ScanBack`), żeby nie skakała.
- Lista ma najwyżej 24 kontakty (`ContactMax`); gdy jest pełna, wypada najdawniej widziany.

**Skąd kontakty:** cele wieżyczek i to, co widzi czujnik, raz na sekundę. Gdy wieżyczki zgubią cel, kamery wysyłają promień w miejsce, w którym powinien być (najwyżej jeden na przebieg, każdy kontakt najwyżej raz na sekundę), i trzymają go poza zasięgiem wieżyczek. Kamera z wyłączonym raycastem jest pomijana. Wroga, którego widzi tylko blok Defensive, skaner nie pokaże, dopóki nie wyceluje w niego wieżyczka.

**Ekran:** panel z `[Skaner]` w nazwie, a bez takiego pierwszy przezroczysty LCD statku. Skrypt przejmuje go w całości (tryb skryptu, czarne tło, które na tym ekranie jest przezroczyste). Panel z `Ignore` w nazwie zostawia w spokoju. Ekran jest szukany tylko po starcie i po `odswiez`; poprzedni zostaje wtedy z ostatnim obrazem. `Brak ekranu skanera` w opisie bloku programowalnego: nie ma takiego panelu.

Bez działającego kokpitu i Remote Control nie ma kierunków, więc skaner jest pusty. Po przejęciu przez drugi blok programowalny lista zaczyna się od zera i zapełnia z wieżyczek w ciągu około sekundy od przejęcia.

Komenda `skaner` wyłącza rysowanie i promienie kamer (ekran gaśnie) i włącza je z powrotem. Drugi blok programowalny zna jej stan; po Recompile głównego bloku skaner jest znów włączony.

Ustawienia w CONFIG: `ContactKeep`, `TurretFresh`, `ContactStale`, `ScanDim`, `ScanDark`, `ContactMax`, `RayEvery`, `ScanTag`, `ScannerMirror` (zamienia lewo z prawym), `ScanRanges`, `ScanBack` i kolory `ScanFoe` (duży statek), `ScanSmall`, `ScanMan` (postać), `ScanNeutral`, `ScanFriend`.

## Wezwanie dronów bojowych

Gdy wieżyczki, czujnik albo blok Defensive widzą wroga, główny blok wzywa drony `AssaultDrone` (kanał `PaoloDrone.foe`, ten sam co w ich skrypcie): podaje miejsce najbliższego wroga, a gdy zna go tylko blok Defensive (bez miejsca), własne położenie. Powtarza co 10 s (`CallEvery`), dopóki wróg jest widoczny. Neutralnych nie każe dronom atakować. Same kamery skanera wezwania nie zaczynają ani nie przedłużają.

**Uwaga PvP: wezwanie zdradza statek.** Na czas wezwania obie anteny nadają na 5000 m (`CallRange`), więc statek widzi na HUD i w antenie każdy w tej odległości, także wróg. Po wezwaniu skrypt tylko przywraca to, co antena miała przed nim. Jeśli wolisz ciszę, podaj `drony`. Przy `CallRange = 0` albo `SetAntennas = false` skrypt nie rusza anten i nadaje z takim zasięgiem, jaki mają.

- 30 s (`CallKeep`) po ostatnim wrogu antena wraca do tego, co miała przed wezwaniem: zasięg, nadawanie i włączenie.
- Antena ustawiona dalej niż 5000 m nie jest skracana.
- Na czas wezwania skrypt dopisuje w `CustomData` anteny linię `LF zasieg ...` z poprzednimi ustawieniami. Nie kasuj jej ręcznie. Liczy się tylko na początku linii; nieczytelna daje ustawienia jak po starcie (`QuietRange`, nadawanie i antena włączone). Dzięki niej po Recompile albo przejęciu przez drugi blok programowalny antena i tak wraca: skrypt czeka 30 s na wieżyczki, a jeśli wroga nie ma, przywraca zapisane wartości. Ta linia ma pierwszeństwo przed ustawianiem anten po starcie i po `odswiez`.
- Antena z `Ignore` w nazwie nie jest ruszana (wezwanie jest nadawane tak czy inaczej, z zasięgiem, jaki mają anteny). Antena zniszczona jest pomijana.
- Jeśli w trakcie wezwania przestaną działać oba bloki programowalne, anteny zostają na 5000 m.
- Komenda `drony` wyłącza wzywanie i od razu przywraca anteny; druga włącza. Drugi blok programowalny zna jej stan; po Recompile głównego bloku wzywanie jest znów włączone.

Ustawienia w CONFIG: `CallChannel` (musi być taki sam jak w dronach), `CallEvery`, `CallRange`, `CallKeep`.

## Samonaprawa

### Spawarki

Statek ma 4 spawarki: po jednej na skrzydłach (wabik i wieżyczki skrzydła) i 2 przy głównym zbiorniku i silniku wodorowym. Skrypt włącza je, gdy w ostatnich 120 s (`WelderKeep`) był wróg albo uszkodzenie, a poza tym wyłącza.

- Spawarkę włączoną ręcznie w czasie spokoju skrypt wyłączy po około sekundzie. Żeby nią sterować samemu (np. do dospawania czegoś w porcie), dopisz `Ignore` do nazwy.
- Gdy drugi blok programowalny przejmuje statek i zastaje włączone spawarki, pracują pełne 120 s od przejęcia (nie wie, co widział pierwszy); projektora i spawarek nie wyłącza przez pierwsze 5 s.
- **Przeróbki i szlifowanie:** zeszlifowanie bloku ręczną szlifierką liczy się jak uszkodzenie, więc spawarki włączą się i przyspawają go z powrotem. Na czas przeróbek dopisz `Ignore` do nazw spawarek albo ustaw w CONFIG `WelderControl = false`.
- Spawarka zniszczona i odbudowana z projekcji nie jest skryptowi znana do następnego Recompile: zostaje włączona albo wyłączona tak, jak ją odbudowano.
- Spawarki biorą części przenośnikiem z ładowni statku, stąd zapas niżej.

### Projektor

Przygotowanie (raz):

1. Dopisz `Ignore` do nazwy projektora i kliknij Recompile (albo `odswiez`): inaczej skrypt wyłączy go po sekundzie.
2. Wczytaj do projektora blueprint tego statku i ustaw przesunięcie i obrót tak, żeby projekcja pokrywała kadłub. Projekcja przesunięta choćby o jedną kratkę daje ogromną liczbę w `Brakuje blokow`, a spawarki mogą wtedy budować przesunięte bloki.
3. Zostaw włączone `Keep Projection`, usuń `Ignore` z nazwy i kliknij Recompile.

- W walce (do 120 s po ostatnim zagrożeniu) projektor jest włączony przez cały czas, tak jak spawarki: odstrzelonego pancerza czy drzwi przeciwpancernych nie widać inaczej niż w projekcji. Poza walką jest wyłączony, żeby projekcja nie świeciła na zewnątrz. Gdy projektor pracuje, ale nie ma projekcji, ekran nie pokazuje liczby braków.
- Każde uszkodzenie albo utrata bloku (także w spokoju) zaczyna te 120 s od nowa.
- Gdy w `CustomData` jest lista statku (patrz "Naprawa przez drona"), projektor jest włączony także przez cały czas, gdy dron może przylecieć: statek stoi, a od walki i od startu skryptu minęło 60 s. Kompletny statek nic wtedy nie wyświetla. W locie i poza walką projektor jest wyłączony.
- **Blok odbudowany przez spawarki nie jest na listach skryptu do następnego Recompile** (z listą statku w `CustomData`: do pierwszego przeglądu w spokoju, wtedy skrypt sam szuka bloków od nowa, nazywa go i ustawia). Jego ponowne zniszczenie (np. tego samego wabika) skrypt zauważy tylko razem z innym uszkodzeniem. Po walce i naprawie kliknij Recompile w obu blokach programowalnych.
- `ProjControl = false` w CONFIG albo `Ignore` w nazwie zostawia projektor w spokoju; `WelderControl = false` tak samo spawarki.

### Zapas części

Gdy konektor jest połączony z bazą tego samego właściciela (nie wystarczy frakcja), statek dobiera z jej **kontenerów** (nie ze spawarek, assemblerów ani innych bloków) części do stanu z listy, jeden rodzaj na sekundę, do własnych kontenerów:

| Część | Sztuk |
|---|---|
| Steel Plate | 4040 |
| Construction Comp. | 920 |
| Metal Grid | 330 |
| Large Steel Tube | 194 |
| Small Steel Tube | 60 |
| Motor | 50 |
| Computer | 68 |
| Radio-comm Comp. | 2 |

To jeden komplet: 2 wabiki, duży silnik wodorowy, duży zbiornik wodoru, wieżyczka szturmowa i artyleryjska oraz płyty na 20 bloków blast door. Liczby pochodzą z receptur w plikach gry; API ich nie podaje. Żeby zmienić listę, popraw w CONFIG `Stock`: `"Nazwa:sztuki,Nazwa:sztuki"`, z nazwami jak w grze bez spacji (`SteelPlate`, `Construction`, `MetalGrid`, `LargeTube`, `SmallTube`, `Motor`, `Computer`, `RadioCommunication`, `InteriorPlate`, `Girder`, `Display`, `Thrust`...). Wpis, którego skrypt nie rozumie, ekran pokazuje jako `Zapas, niezrozumiale: ...`.

- Liczone są części we wszystkich blokach statku (także w spawarkach); uszkodzone i z `Ignore` się nie liczą.
- Z bazy nic nie jest brane z kontenerów z `Ignore` w nazwie ani z kontenerów innego właściciela (np. sojusznika). Kontenery bazy skrypt szuka raz po zadokowaniu; dobudowane później zobaczy po ponownym zadokowaniu.
- W dużej bazie skrypt przegląda po 40 kontenerów na sekundę (`BasePerRun`). Części, której baza nie miała dość, szuka ponownie po 30 s (`BaseAgain`).
- Nadmiaru skrypt nie oddaje. `StockControl = false` wyłącza dobieranie.

## Naprawa przez drona

Uszkodzony statek sam wzywa drona spawacza (`src/WelderDrone`), Twojego albo z frakcji. Nie trzeba żadnej komendy.

**Czego potrzebuje:**

- dron jest na dyżurze (komenda `start` w jego bloku programowalnym), a jego baza najdalej 2 km od statku i nie tuż obok (ekran pisze wtedy, ile odlecieć). Części dron bierze ze swojej bazy;
- statek stoi (najwyżej 0,5 m/s; zostaw włączone tłumiki i silniki) i nikt nie rusza sterami;
- od ostatniego wroga i ostatniego uszkodzenia minęło 60 s (`RepairQuiet`);
- od startu skryptu minęło 60 s: po każdym Recompile, włączeniu bloku albo przejęciu przez drugi blok skrypt nie wie, czy przed chwilą nie było walki. Także spokojny Recompile oznacza więc minutę czekania na pierwsze wezwanie.

**Kiedy statek milczy:** w walce i 60 s po niej, w czasie ucieczki, w locie (powyżej 0,5 m/s) i 60 s po starcie skryptu. Nie woła wtedy drona i nie podnosi dla niego zasięgu anten. Gdy walka zaczyna się w trakcie naprawy, dron jest odsyłany od razu, a w ciągu 4 s antena wraca do poprzedniego zasięgu (albo rośnie do 5000 m, jeśli statek wzywa drony bojowe).

- **Uwaga PvP:** dopóki uszkodzony statek czeka na drona albo jest naprawiany, antena nadaje na 2000 m (`HelpRange`) i widać go z tej odległości. W `CustomData` anteny jest wtedy linia `SWFNet zasieg ...`, a przy antenie, która była wyłączona albo nie nadawała, także `LF przed ...`; nie kasuj ich. Po naprawie antena wraca do zasięgu, nadawania i włączenia sprzed wołania. Nieuszkodzony statek niczego nie nadaje.
- `Ignore` w nazwie bloku wyklucza go z naprawy, w nazwie anteny zostawia ją w spokoju. `RepairAsk = false` w CONFIG wyłącza wzywanie.
- Silnik, do którego nie ma innego dojścia, dron spawa od strony dyszy. Skrypt wyłącza na ten czas ten silnik i sąsiednie dmuchające w tę samą stronę i włącza je 20 s po pracy. Gdy zacznie się walka albo ucieczka, wracają już po 3 s od odesłania drona (`FlameGrace` w CONFIG; to czas dla drona na odsunięcie się od dysz, 0 = od razu): dron, który nie zdąży, może się spalić. W grawitacji dron tej strony nie używa.
- Uszkodzonego pancerza gra skryptom nie pokazuje.
- Z dronem rozmawia tylko główny blok programowalny. Gdy w trakcie naprawy przejmie drugi, dron kończy po 60 s ciszy, a drugi blok, który sam milczy 60 s po przejęciu, wzywa go od nowa. Trwa to około 2 minut, a dłużej, gdy dron wraca wtedy do bazy, uzupełnia części albo ładuje baterie: odpowie dopiero, gdy znów będzie wolny. Nie musisz nic robić.

**Zniszczone bloki** dron odbuduje, gdy statek ma projektor ze swoim blueprintem i listę bloków:

1. Zapisz statek jako blueprint i wczytaj go do projektora (wyżej). Projekcję skrypt ustawia na miejsce sam.
2. `python tools/bplist.py "LargeFighterMK1_9"` (nazwa tego samego blueprintu) kopiuje listę do schowka i zapisuje ją obok blueprintu.
3. Wklej ją najpierw do `CustomData` głównego bloku i sprawdź `max` instrukcji (patrz "Wgranie"); dopiero potem wklej do drugiego i w obu kliknij Recompile. Przy `BeatByData = true` zostaw pierwszą linię pustą: skrypt trzyma w niej licznik.
4. Po każdej przebudowie statku zrób nowy blueprint i nową listę.

Projektora ani obu bloków programowalnych dron nie odbuduje, gdy zginą.

## Drzwi

Co 30 s (`DoorSec`) skrypt zamyka wszystkie otwarte drzwi bez `Ignore` w nazwie, niezależnie od tego, kiedy je otwarto. `DoorSec = 0` wyłącza.

## CONFIG

Stałe na początku skryptu (wklejonego też: komentarze w blokach CONFIG zostają). Po zmianie wklej skrypt do obu bloków i Recompile.

**Przełączniki** (domyślnie włączone, poza `BeatByData` i `ScannerMirror`):

| Stała | Co robi |
|---|---|
| `BeatByData` | znak życia przez `CustomData` zamiast wiadomości |
| `NameBlocks` | nadawanie nazw |
| `SetAntennas` | ustawienia anten i beacona, podnoszenie zasięgu na wezwanie dronów bojowych |
| `SetTurrets`, `SetSensor` | ustawienia wieżyczek i czujnika |
| `GenControl`, `EngineControl` | generatory O2/H2, silnik wodorowy |
| `AwayFlee` | ucieczka pod nieobecność po Recompile |
| `LightControl` | światła |
| `WelderControl`, `ProjControl`, `StockControl` | spawarki, projektor, dobieranie części |
| `ScannerMirror` | skaner: zamienia lewo z prawym |
| `CockpitScreens`, `KitScreen` | ekrany z ikonkami w kokpitach i na survival kicie |
| `RepairAsk`, `Rebuild` | wzywanie drona spawacza, odbudowa zniszczonych bloków (blok CONFIG modułu `Service`) |

**Liczby, które najpewniej będziesz zmieniać:**

| Stała | Domyślnie | Co to |
|---|---|---|
| `NamePrefix` | `""` | przedrostek nazw; pusty: z nazwy siatki |
| `QuietRange`, `BeaconRange` | 1000, 0 m | zasięg anten na co dzień, beacon (0: wyłączony) |
| `CallRange`, `CallKeep`, `CallEvery` | 5000 m, 30, 10 s | wezwanie dronów bojowych |
| `HelpRange` | 2000 m | zasięg anten przy wołaniu drona spawacza |
| `RepairQuiet`, `FlameGrace` | 60, 3 s | spokój przed wezwaniem drona; powrót silników wyłączonych do spawania |
| `AwayDelay` | 10 s | nieobecność przed ucieczką |
| `DoorSec` | 30 s | zamykanie drzwi, 0: wyłączone |
| `FightKeep`, `WelderKeep` | 60, 120 s | jak długo trwa walka; jak długo potem pracują spawarki |
| `LowH2`, `LowAmmo` | 0,25, 50 | progi alarmów |
| `GenOnPct`, `GenOffPct`, `OxyOnPct`, `OxyOffPct`, `DockWait` | 0,90, 0,99, 0,50, 0,90, 15 s | generatory |
| `EngOnPct`, `EngOffPct`, `FlightH2Pct`, `CriticalPct` | 0,20, 0,50, 0,30, 0,05 | silnik wodorowy |
| `LevelSafety`, `LevelBack`, `LevelDelay`, `LevelGain`, `LevelRate`, `MouseYaw` | 0,8, 2 st., 0,5 s, 2, 1 rad/s, 0,1 | poziomowanie |
| `GroundSpeed`, `GroundAlt` | 0,5 m/s, 25 m | kiedy statek "stoi na ziemi" |
| `ContactKeep`, `TurretFresh`, `ContactStale`, `ContactMax`, `ScanRanges` | 20 s, 2 s, 5 s, 24, 1/2/5/10 km | skaner |
| `ScanDim`, `ScanDark` | 0,55, 0,28 | jasność kontaktu, którego śledzą tylko kamery i którego nikt nie widzi |
| `HurtShow` | 30 s | czerwone światło po trafieniu |
| `Stock` | patrz "Zapas części" | zapas części |
| `ScrFlight`, `ScrEnergy`, `ScrFight`, `ScrRepair`, `ScrGas` | 0, 1, 2, 4, 5 | numer ekranu kokpitu dla obrazka, -1: nie ruszać |
| `SlowSec` | 30 s | co ile rysowane są ekrany bez pilota (najmniej 11) |

## Do sprawdzenia w grze

### Etap 1: podstawy, dwa bloki, nazwy

- Po Recompile w obu: jeden blok pisze `LARGE FIGHTER / Bloki: ...`, drugi `CZUWA`.
- Po Recompile: nie ma błędu `Script Too Complex`, po około 2 s wszystkie bloki mają nazwy; zanotuj czas i `max` z linii `instr.`.
- Wyłącz główny blok: drugi przejmuje prawie od razu; włącz go: drugi wraca do czuwania.
- Wyłącz obie anteny: w czuwającym nadal `Znak zycia: 0 s temu` albo `1 s temu`.
- Wyłącz blok programowalny albo odetnij mu prąd na kilka sekund i włącz: po powrocie przejmuje poprawnie (gra podaje skryptowi czas przerwy).
- Kamery `Front/Back/Up/Down/Left/Right`, silniki i wieżyczki: kierunki w nazwach zgadzają się z widokiem z kokpitu.
- Nazwy nadane przez grę tracą numer (np. nie ma `LFMK1.Gyroscope 2 1`).
- Po ręcznej zmianie nazwy (z przedrostkiem) i Recompile nazwa zostaje.
- Po Recompile wieżyczki mają zasięg na końcu suwaka i cele jak w "Ustawieniach bloków"; w opisie bloku nie ma `Wiezyczki: ... ustaw recznie`.
- Ekrany kokpitu czytelne, właściwe obrazki na właściwych miejscach (`LOT` w środku na górze, `ENERGIA` lewy górny, `WALKA` prawy górny, naprawa lewy dolny, gaz prawy dolny); kit pokazuje `ZAPASY STATKU`.
- Wszystkie ikonki są (żadnej fioletowej albo pustej): amunicja, spawarka, części, uran, znaki na naprawie.
- W grze wieloosobowej ekrany nie gubią obrazków; po wejściu do pustego kokpitu ożywają w ciągu około 2 s.
- `LastRunTimeMs` z ekranami i bez nich (`CockpitScreens = false`): różnica niewielka.
- Ekran stanu: czytelny i mieści się na ekranie bloku programowalnego (jeśli nie: Monospace, 0,65 lub mniej).
- Z wrogiem w zasięgu pojawia się `WALKA: wrog` i znika 60 s po zniknięciu wroga.
- Droga hamowania przy 50 i 100 m/s zgadza się z prawdziwą.
- Przy pustej ładowni i broni ekran pokazuje `Malo amunicji ... 0` dla każdego rodzaju amunicji dział.
- Drzwi zamykają się co 30 s.

### Etap 2: ucieczka

- Wyjście ze statku: po 10 s blok Move włączony, ekran pisze `Ucieczka: gotowa`.
- Czujnik widzi gracza siedzącego w kokpicie i stojącego w każdym miejscu kadłuba.
- Kriokomora: po położeniu się po 10 s też `Ucieczka: gotowa`.
- Ucieczka rusza na wroga (`Flee trigger = Always`): blok Move leci, ekran pisze `LECI`.
- W grawitacji statek w czasie ucieczki trzyma się w limicie przechyłu (blok Move z wyrównaniem do poziomu).
- Powrót do kokpitu w trakcie ucieczki: blok Move wyłączony, stery od razu słuchają.
- Zadokowany nie rusza (`Ucieczka: nie, konektor polaczony`); z uszkodzonym, ale zaczepionym podwoziem też nie rusza.
- Wyłączenie głównego bloku programowalnego w trakcie ucieczki: statek leci dalej, blok Move ani na chwilę się nie wyłącza.
- Gdzie statek kończy po ucieczce, czy blok Move tam hamuje i staje, także przy wyłączonych tłumikach.
- Przy następnej nieobecności blok Move nie rusza od razu do starego punktu.

### Etap 3: światła, gaz, zasilanie, poziomowanie

- Światła: spokój białe, zadokowany zielone, wróg pomarańczowe, mało amunicji żółte wolno, ucieczka czerwone szybko; kolory i miganie da się odróżnić w kabinie i z zewnątrz (`BlinkLength` to procenty).
- W fotelu przy wrogu, z `Flee trigger = Always`: światła pomarańczowe albo czerwone wolno (po trafieniu), nie czerwone szybko.
- Przełączenie na drugi blok programowalny przy tym samym stanie nie mruga światłami.
- Wodór, tlen, baterie, lód i amunicja zgadzają się z blokami.
- Pełne zbiorniki: generatory wyłączone; lód z ładowni trafia do generatorów.
- Zadokowany z niepełnymi zbiornikami: baza napełnia (bez `Stockpile` może nie; wtedy po 15 s ruszają generatory).
- Reaktory wyłączone i baterie poniżej 20%: silnik wodorowy rusza.
- W próżni mysz działa jak zwykle (`Poziom: brak grawitacji`).
- Nad planetą po puszczeniu myszy statek wraca do poziomu bez kołysania (odwraca się od poziomu: `AttitudeSign = 1`; kołysze się: mniejsze `LevelGain`).
- 2 żyroskopy zdążają wyprostować statek, zanim zacznie opadać.
- Powolne celowanie myszą: skrypt nie szarpie i nie prostuje w trakcie (jeśli prostuje: większe `LevelDelay`).
- Nie da się przechylić ponad limit w przód, w tył i na boki, także szybkim ruchem myszy; na limicie statek nie opada.
- Skrypt nie hamuje przechylania dużo za wcześnie.
- Na limicie mysz w prawo obraca w prawo w dobrym tempie (`MouseYaw`); oceń po kilku sekundach, bo obrót narasta.
- Na ziemi z odpiętym podwoziem, także na zboczu: żyroskopy wolne (`statek stoi na ziemi`).
- Recompile w trakcie prostowania: żyroskopy wolne, potem asysta rusza od nowa.
- Wyłączenie głównego bloku w trakcie prostowania: drugi przejmuje i kończy.
- Pusty statek w porcie i załadowany w locie: kiedy pojawia się `ZA CIEZKI`.
- Blok Move włączony, ale nie leci (`gotowa`): statek stoi w poziomie i nie drga.

### Etap 4: skaner i wezwanie dronów bojowych

- Obraz wprost czy odbity: wróg po prawej ma być na prawo od trójkąta, a napisy czytać się normalnie (odbite napisy: obróć LCD o 180° albo `ScannerMirror = true`).
- Wróg z przodu jest u góry elipsy; nad statkiem ma słupek w dół, pod statkiem w górę.
- Wieżyczka artyleryjska strzelająca na 2 km do celu od bloku Defensive: cel jest na skanerze, w dobrym miejscu i jako jeden kontakt.
- Wróg poza zasięgiem wieżyczek ciemnieje o jeden stopień i tak zostaje, póki widzą go kamery (promień nie zatrzymuje się na własnym kadłubie, kamery ładują zasięg dość szybko); `LastRunTimeMs` nie rośnie wyraźnie.
- Gdy zgubią go też kamery, po 5 s jest najciemniejszy, po 20 s znika; znaleziony znów przez wieżyczkę ma pełną jasność.
- Kolory rodzajów i trzy poziomy jasności są rozróżnialne na przezroczystym LCD, także najciemniejszy na tle planety.
- Artyleria namierza mały statek (i nie zużywa na niego za dużo amunicji).
- Uwaga: artyleria celuje teraz także w small grid, więc traci pociski i czas przeładowania na drony i myśliwce. `Ignore` w nazwie wieżyczki zostawia jej ręczne ustawienia celów, ale wtedy skaner nie bierze z niej kontaktów; `SetTurrets = false` wyłącza ustawianie celów i zasięgu wszystkich wieżyczek.
- Kontakt śledzony wieżyczką nie mruga między pełną a ciemniejszą jasnością.
- Linie i napisy czytelne na tle kosmosu i planety, dysk nie zasłania celu.
- `skaner` gasi ekran, drugi `skaner` przywraca.
- Czujnik po Recompile ma włączone wykrywanie wrogów.
- Drony w porcie bazy wylatują na wezwanie (5 km antena, dron bierze wezwania do 10 km), także na to z pierwszej sekundy po podniesieniu anteny.
- Czy dron bojowy, który już leci na wezwanie, słucha też wezwań od drugiego bloku programowalnego po przejęciu.
- 30 s po walce antena wraca do 1000 m i nie ma w jej `CustomData` linii `LF zasieg`.
- Recompile w trakcie wezwania i brak wroga: po około 30 s anteny wracają do 1000 m.

### Etap 5: samonaprawa

- Spawarki sięgają wabików, wieżyczek na skrzydłach, zbiornika i silnika i dostają części przenośnikiem.
- Czy spawarki statku spawają też obce siatki albo bazę w swoim zasięgu (np. walka obok stacji).
- Spawarka odbudowuje zestrzelony wabik z projekcji.
- Po włączeniu projektora liczba `Brakuje blokow` pojawia się w ciągu kilku sekund i zgadza się z projektorem; nieuszkodzony statek jej nie ma (ogromna liczba: projekcja przesunięta).
- 120 s po walce projektor się wyłącza.
- W porcie części dochodzą do stanu z listy (znika `Brak w zapasie`); przy bazie bez jakiejś części zostaje tylko ona.
- Dokowanie przy dużej bazie: brak `Script Too Complex`.
- Własne spawanie w walce nie przedłuża czerwonych świateł bez końca (gasną 30 s po ostatnim trafieniu).
- Zeszlifowanie bloku włącza spawarki: czy to przeszkadza przy przeróbkach.

### Etap 6: naprawa przez drony

- Uszkodzony blok w spokoju (statek stoi, 60 s po walce i po Recompile): dron przylatuje, światła niebieskie, po naprawie antena wraca do 1000 m i nie ma linii `SWFNet zasieg`.
- Wróg w trakcie naprawy: dron odlatuje, antena wraca do 1000 m (po walce, jeśli statek woła drony bojowe).
- Lista bloków w obu blokach programowalnych (po pomiarze z "Wgranie"): po Recompile nie ma `Script Too Complex` ani linii `Odbudowa: ...`.
- Zniszczony blok z listą i projektorem: `Zniszczone: 1`, dron go odbudowuje, nowy blok dostaje nazwę z przedrostkiem.
- Wyłączenie głównego bloku w trakcie naprawy: po około 2 minutach (albo dłużej, gdy dron wraca do bazy) dron wraca wezwany przez drugi blok.
- Dron spawa silnik od strony dyszy i pojawia się wróg: silniki włączone po około 4 s, bez `[SWFNet off]` w `CustomData`, dron zdążył odlecieć (pali się: większe `FlameGrace`).

## Znane ograniczenia

**Walka i wrogowie**

- Blok Defensive nie podaje położenia wroga: takiego wroga skaner nie pokaże, a wezwanie dronów niesie wtedy położenie statku.
- Wezwanie dronów bojowych zdradza statek w promieniu `CallRange` (5000 m), wołanie drona spawacza w promieniu `HelpRange` (2000 m, także w porcie).
- Gdy w trakcie wezwania przestaną działać oba bloki programowalne, anteny zostają z podniesionym zasięgiem.
- Skaner nie rysuje rakiet, asteroid, własnej załogi ani nie-wrogich postaci. `ScannerMirror` odbija kontakty, nie napisy.

**Ucieczka i poziomowanie**

- Bez działającego czujnika nie ma ucieczki.
- Za ciężki statek (`ZA CIEZKI`): skrypt trzyma go w poziomie wbrew myszy, pilot może tylko obracać go w lewo i w prawo. Żeby przejąć stery spadającego statku, podaj komendę `poziom`.
- Po przejęciu przez drugi blok pilot, który usiadł przed jego startem, może musieć sam wyłączyć blok Move (patrz "Ucieczka").
- Ręcznie ustawiona trasa bloku Move zostaje przerwana, gdy blok Defensive ucieka z pilotem na pokładzie.
- Szybkie przechylanie skrypt hamuje dużo przed limitem (w symulacji pełny ruch myszy: od około 8-13 st. przy limicie 24).
- Gdy główny blok zamilknie w trakcie prostowania, żyroskopy trzymają ostatnią prędkość do około 5 s (bez drugiego bloku: aż wyłączysz Override ręcznie).
- Utrata siły żyroskopów, której bloki nie pokazują (np. brak prądu), może raz przechylić statek 14-17 st. ponad limit.
- Przez około 0,5 s po odłączeniu z portu, starcie i przejęciu limit nie działa.

**Bloki programowalne i bloki statku**

- Nowy blok programowalny z niższym numerem od drugiego wprowadza stan wyjściowy (blok Move, spawarki, projektor wyłączone, drzwi zamknięte) także w locie.
- Komenda dana czuwającemu w ciągu 5 s po awarii głównego przepada.
- Po przejęciu nowy blok nie zna czasu ostatniego wroga ani trafienia: `WALKA` i światła zaczynają od zera.
- Blok odbudowany w grze jest skryptowi nieznany do Recompile (poza odbudową z listy statku, patrz "Samonaprawa").
- Zeszlifowanie bloku ręczną szlifierką liczy się jak trafienie.
- Pancerza (także blast doorów) skrypt nie widzi; jego braki pokazuje tylko projektor.
- Zniszczony blok odbuduje się tylko z projektorem z blueprintem tego statku: spawarki w swoim zasięgu, dron dodatkowo z listą bloków.

**Naprawa przez drona**

- Po każdym starcie, Recompile i przejęciu statek milczy 60 s: nie woła drona.
- Silniki wyłączone na czas spawania wracają po 3 s od początku walki albo ucieczki (`FlameGrace`): może to spalić drona, który nie zdąży się odsunąć. Gdy drugi blok przejmie w walce, której sam nie widzi, czekają 20 s.
- Statek, który ruszy w trakcie naprawy, odsyła drona z powodem `walka`.

**Gaz, zasilanie, czego nie ma**

- Gdy działa choć jeden reaktor, nawet za słaby, silnik wodorowy nie rusza.
- Silnik z `Ignore` włączony ręcznie nie jest liczony: ekran może pisać `BRAK ZASILANIA`.
- W porcie skrypt nie przełącza zbiorników na `Stockpile`.
- Ekran nie pokazuje drogi hamowania bez grawitacji (tylko jedną, przy obecnej) ani minut wodoru.
- Koszt przebiegu (instrukcje) z listą statku i przy dużej bazie nie jest zmierzony w grze.

## Rozmiar i testy

- Po minifikacji: 89 903 znaki z 100 000, które przyjmuje blok programowalny.
- `dotnet test tests/LargeFighterSim/sim.csproj` uruchamia skrypt na atrapach bloków. Potrzebuje zainstalowanej gry.
