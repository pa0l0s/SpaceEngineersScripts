# FiteBriteDrone - projekt

Data: 2026-12-30. Blueprint: `Fite Brite Drone_7` (najnowszy folder `Fite Brite Drone_N` w lokalnych blueprintach). Zatwierdzone przez Pawła 2026-12-30 ("ok").

## Po co

Duży (large grid) jonowy statek bojowy, który ma działać na dwa sposoby:

- **bez pilota** jak `AssaultDrone`: stoi w porcie bazy, sam wylatuje na wroga, walczy blokami AI z dystansu artylerii (ok. 2 km), sam wraca i dokuje;
- **z pilotem** jak `LargeFighter`: pilot lata i walczy sam, skrypt tylko pomaga (ekrany, skaner, zasilanie, laser, naprawy).

Przełącza się sam, po obecności pilota: w kokpicie **albo przy statku** (sensor).

## Cele

1. Tryb drona i tryb pilota, przełączane same.
2. Powrót do doku bazy i dokowanie tyłem (connector jest na ogonie), po protokole `docs/dock-protocol.md`.
3. Łącze laserowe z bazą (`docs/laser-protocol.md`).
4. Wzywanie drona spawacza (`docs/net-protocol.md`).
5. Silnik wodorowy jako ostatnia rezerwa zasilania.
6. Skaner jak w LargeFighter na przezroczystym LCD przed kokpitem.
7. Ikonki na ekranach kokpitu.
8. **Jeden blok programowalny: skrócony skrypt ma najwyżej 100 000 znaków.**

## Poza zakresem (świadomie wycięte, żeby się zmieścić)

- patrol po okręgu, wzywanie innych dronów bojowych;
- zamawianie amunicji w assemblerze bazy (amunicja tylko przez connector i przenośniki);
- szukanie zgubionej bazy coraz większym zasięgiem, zapalnik "martwej ręki";
- z LargeFighter: poziomowanie w grawitacji, komenda `cel`, samonaprawa spawarkami, drugi PB, ekran survival kitu, zamykanie drzwi;
- skrypt nie szuka nowych bloków na zegarze: tylko Recompile i komenda `odswiez` (decyzja Pawła dla jego statków).

## Czego nie wolno (anty-cele)

- Warhead nie może wybuchnąć z pilotem w kokpicie albo przy statku, w porcie, bliżej niż `SafeM` od bazy ani wtedy, gdy dron nie wie na pewno, gdzie jest baza (reguły z AssaultDrone).
- Statek nie może sam ruszyć, gdy pilot jest w kokpicie albo w zasięgu sensora.
- Żadnych wartości gry wpisanych na stałe (pojemności, ciąg, zasięgi czyta z bloków).

## Statek (z blueprintu `_7`)

- 22 silniki jonowe, ciąg we wszystkie 6 stron; 1 silnik wodorowy; 2 żyroskopy.
- Przód kokpitu = oś Down siatki. Connector na ogonie (przód connectora = oś Up siatki), 6 głównych silników 2 kratki od niego dmucha w stronę portu.
- 4 baterie, 2 małe reaktory, 1 silnik H2, 1 mały zbiornik H2, 1 zbiornik O2, 1 generator O2/H2.
- Broń: 1 stałe działo artyleryjskie (`LargeBlockLargeCalibreGun`), 2 wieżyczki assault, 2 gatlingi, 4 wieżyczki wewnętrzne.
- 2 anteny laserowe, 2 radiowe, beacon, Remote Control, AI Flight + Offensive + Defensive, projektor, sensor, 5 kamer, 4 światła, przezroczysty LCD, warhead, 1 PB.

## Podejścia

1. **Szkielet AssaultDrone + gotowe moduły (wybrane).** Nowy projekt `src/FiteBriteDrone`: lot, dok i automat stanów przeniesione z `src/AssaultDrone/Program.cs` i okrojone; dołączone `Net.cs`, `LaserLink.cs`, `NetHelp.cs`, `Lane.cs`, `Service.cs`, `ServiceGuest.cs`, `Scanner.cs`, `DockRadio.cs`. Szacunek ok. 93 tys. znaków.
2. **LargeFighter + dokowanie.** Odpada: LargeFighter sam ma 97,7 tys. znaków.
3. **Dwa PB (lot osobno, radio osobno).** Odrzucone przez Pawła: ma być jeden PB.

## Tryby

Pilot obecny = ktoś siedzi w kokpicie (`IsUnderControl`) albo sensor wykrywa postać gracza z własnej frakcji/właściciela. Skrypt ustawia sensor przy Recompile (gracze, pełny zasięg).

| | Dron (nikogo) | Pilot |
|---|---|---|
| Walka | AI Offensive + Flight, wzorzec "Stay at range", dystans `FightMin`-`FightMax` (domyślnie 1700-1900 m) | AI Offensive i Flight wyłączone, pilot lata sam |
| Wylot z portu | sam, gdy AI Offensive widzi wroga przez `LaunchSec` i statek jest gotowy | nigdy sam |
| Powrót | sam: bateria, amunicja, uszkodzenia, spokój `CalmSec`, smycz `LeashM` | tylko komenda `wroc` |
| Warhead | reguły AssaultDrone | zawsze rozbrojony |
| Silnik wodorowy (thruster) | wyłączony | zostawiony pilotowi |

- **Pilot odszedł:** po `PilotGoneSec` (60 s) bez pilota statek przechodzi w tryb drona: jeśli stoi w przestrzeni, zachowuje się jak dron w stanie `STOI` (atakuje widzianego wroga; nie wraca sam bez powodu).
- **Pilot pojawił się, gdy dron leci sam:** skrypt puszcza stery (Override żyroskopów, ciąg), wyłącza bloki AI, włącza tłumiki i czeka. Wyjątek: `wroc` podane przez pilota w kokpicie wykonuje się z pilotem na pokładzie (autopilot do doku), dowolny ruch sterami go nie przerywa, przerywa `stop`.
- W porcie z pilotem przy statku dron nie wylatuje sam. To moja decyzja: pilot przy statku w porcie zwykle przy nim pracuje.

## Komendy

`atak`, `wroc` (`dock`), `stop`, `auto` jak w AssaultDrone; `odswiez`, `skaner` jak w LargeFighter. Wielkość liter i polskie znaki bez znaczenia.

## Zasilanie

- Silnik H2 włącza się, gdy baterie spadną poniżej `EngOnPct` (20 %) i reaktory nie pokrywają poboru albo nie mają uranu; wyłącza się powyżej `EngOffPct` (40 %). Poza tym jest wyłączony.
- Generator O2/H2 pracuje, gdy zbiornik H2 jest poniżej `H2Fill` i jest lód; inaczej stoi.
- W porcie baterie w trybie ładowania jak w AssaultDrone; w locie Auto.

## Ekrany

- Przezroczysty LCD: skaner (`Scanner.cs`). Skrypt sam dopisuje `[Skaner]` do jego nazwy przy nazywaniu bloków.
- Kokpit, 3 ekrany z ikonkami (indeksy w CONFIG, `-1` zwalnia ekran):
  - `LOT/WALKA`: tryb (DRON/PILOT), stan, prędkość, droga hamowania, najbliższy wróg i liczba kontaktów, amunicja;
  - `ENERGIA`: baterie, reaktory, uran, silnik H2;
  - `GAZ/NAPRAWA`: H2, O2, lód, uszkodzone bloki, dron spawacz, łącze laserowe, port.
- Ekran PB: tekst stanu ze szczegółami (stan, powód, bateria, amunicja, port, laser, naprawa).
- Kokpit z pilotem co sekundę, pusty co `SlowSec`; najwyżej 1 ekran w przebiegu i nigdy razem z klatką skanera.

## Światła

4 światła, jeden stan naraz, jak w AssaultDrone: czerwone szybko = walka, pomarańczowe = uszkodzenia albo nie może wrócić, żółte = ostrzeżenie, niebieskie = dron spawacz, zielone = w porcie / w porządku, białe = tryb pilota, spokój.

## Radio i moduły

- Jeden listener unicast: każda wiadomość idzie najpierw do `NetHear`, potem do `DockRadio`.
- `_netOn += LaserHear`, `HelpHear`. `_nhQuiet` (cisza napraw) w walce, w locie i przy dokowaniu.
- Laser: `LaserSetup` po każdym szukaniu bloków, `LaserTick` w każdym przebiegu, `LaserFoe` dla każdego wroga, którego widzi skaner.
- Dron spawacz może przylecieć, gdy statek stoi (w porcie albo w przestrzeni), nie walczy.

## Podział pracy w przebiegu

Update10. Lot i dok w każdym przebiegu (jak AssaultDrone). Reszta po jednym małym zadaniu na przebieg według `_run`: spojrzenie skanera, promień kamery, klatka skanera, jeden ekran, pomiary, zasilanie. `Main()` kończy się `Echo` z `LastRunTimeMs` i liczbą instrukcji.

## Sprawdzanie

1. `dotnet build` z `-p:LangVersion=6` (projekt odwołuje się do `SEBin`, bo `lib/` nie ma bloków AI - jak AssaultDrone).
2. `python tools/pbmin.py src/FiteBriteDrone/Program.cs`: wynik poniżej 100 000 znaków.
3. Kompilator gry offline na `.min.cs` (pamięć: `reference_pb_whitelist_check.md`).
4. Lot w grze sprawdza Paweł; README ma listę "Do sprawdzenia w grze".

## Zmiany po zatwierdzeniu (Paweł, 2026-12-30)

- **Gdy zabraknie miejsca, ustępują ikonki** i nic innego: 3 ekrany, a jak się nie zmieszczą 1 ekran, a jak i to nie, sam tekst na ekranie PB. Kolejność cięć niżej ("Zostawione budującemu") już nie obowiązuje w części o światłach i nazywaniu.
- **Laser prościej:** nowy moduł `src/Modules/LaserShip.cs`, tylko strona statku, te same wiadomości co `LaserLink.cs` (baza bez zmian). Bez drugiego łącza, bez wyboru anteny "od strony bazy" (anteny próbują po kolei), bez kolejki wrogów widzianych bez łącza. Skutki: przy obrocie statku łącze może zniknąć na czas jednej próby (do 20 s), a wróg widziany bez łącza i bez radia nie jest zgłaszany później. To mój wybór tego, co uprościć; Paweł powiedział tylko "prościej".

- **Cisza radiowa przy łączu laserowym (Paweł):** gdy jest łącze laserowe do bazy, statek nie używa radia, żeby go nie wykryto; anteny radiowe idą na krótki zasięg. Wiadomości (dok, naprawy, wróg) idą wtedy laserem przez bazę. Bez łącza radio wraca od razu do pełnego zasięgu. Liczby są moim wyborem i siedzą w CONFIG: `RadioRange` 2000 m, `QuietRange` 200 m, cisza po 3 s nieprzerwanego łącza. Do sprawdzenia w grze: czy dron spawacz i port bazy dogadują się ze statkiem tylko przez laser.

- **Sensor liczy się tylko na postoju (moja decyzja przy zadaniu 4):** osoba wykryta sensorem przełącza w tryb pilota tylko wtedy, gdy statek stoi (w porcie albo w przestrzeni, poniżej 1 m/s). W locie (wylot, walka, powrót, dokowanie) liczy się tylko ktoś, kto steruje: kokpit, wieżyczka albo Remote Control. Powód: dron wracający do bazy nie może stawać 50 m przed portem, przy którym stoją ludzie. Zmienia to zdanie "Pilot pojawił się, gdy dron leci sam" wyżej: dotyczy ono tylko pilota, który steruje.
- **`atak` przy osobie tylko obok statku** wylatuje (komenda to wola właściciela); z pilotem za sterami odpowiada `Pilot na pokladzie`. Sam z siebie dron nie wylatuje, gdy ktoś stoi obok.
- **Działo stałe przy wejściu pilota:** skrypt włącza je raz w chwili przejęcia, potem go nie rusza.
- **Obecność to także sterowanie przez wieżyczkę i Remote Control** (w grze pilot celujący przez wieżyczkę nie "siedzi" w kokpicie). Przy `wroc` z pilotem na pokładzie skrypt trzyma na każdym silniku Override 0,1 %, żeby klawisze i tłumiki nie walczyły z autopilotem. Do sprawdzenia w grze.

- **Laser, ustalenia końcowe (Paweł):** baza zawsze daje obie anteny jednemu statkowi (bez zmian po stronie bazy), więc statek trzyma dwa łącza naraz: drugie łącze wróciło do `LaserShip.cs`. Po zadokowaniu statek zwalnia łącze laserowe (baza jest wolna dla następnego) i prosi o nie znowu po wylocie. Komenda `laser` zwalnia łącze ręcznie i trzyma je zwolnione do ponownego `laser`. Cisza radiowa obowiązuje tylko przy łączu z bazą, która odpowiada; gdy statek czeka na odpowiedź portu albo drona spawacza dłużej niż 10 s, radio wraca na pełny zasięg (to ostatnie to moja decyzja).

- **Po recenzji końcowej:** sensor liczy się na postoju (`Idle`) przy każdej prędkości i w porcie, nie tylko poniżej 1 m/s (dron dryfujący z właścicielem na pokładzie ruszał do ataku). "Brak prądu, nie wrócę" liczy się dopiero wtedy, gdy baterie są puste, reaktory nic nie dają i silnik wodorowy nie pracuje. Przy błędzie skryptu w locie włączane są tłumiki. `RadioRange` 3500 m (musi być większy niż smycz 3000 m).

- **Brak ciągu w jedną stronę (Paweł):** statek czeka na ratunek i woła drona spawacza, warheada nie odpala, niezależnie od `SelfDestruct`. Detonacja zostaje tylko dla zniszczonych żyroskopów i braku zasilania.

- **Tryby bez wykrywania pilota (Paweł, po pierwszej wersji):** to zastępuje przełączanie trybu obecnością opisane wyżej. Statek jest zwykłą droną (`auto`, domyślnie) bez względu na to, kto w nim siedzi albo stoi obok; Paweł chce móc siedzieć w kokpicie, gdy statek działa automatem. `stop` oddaje stery od razu (tryb ręczny = dawny tryb pilota), `auto`, `atak` i `wroc` je zabierają. Tryb ręczny kończy się też sam `PilotGoneSec` = 180 s po wyjściu z fotela; `stop` wydany przy pustym fotelu trzyma bez limitu (to ostatnie to moja decyzja). Reguła "statek nie rusza sam przy ludziach" przestaje obowiązywać. Reguła warheada zostaje i jest mocniejsza: lot, w którym ktokolwiek był na pokładzie, jest "załogowy" aż do zadokowania pustego statku i warhead się w nim nie uzbroi. Beacon włączony na 1500 m.

- **Zaopatrzenie w porcie (Paweł):** po zadokowaniu statek dobiera z kontenerów bazy uran do reaktorów, lód do generatora O2/H2 i zapas amunicji do jednego kontenera w środku statku (znacznik `[Ammo]`, bez znacznika najbliższy środka). Ilości są w Custom Data: `Uran=` na reaktorze, `Lod=` na generatorze, `Zapas <rodzaj>=` w kontenerze amunicji; brakujące linie skrypt dopisuje sam (20 uranu, 500 lodu, 20 sztuk na rodzaj - dwie ostatnie liczby to moja decyzja). Przenośnik reaktorów i generatora jest wyłączony w porcie i przy dokowaniu, włączony w locie. Najdłużej czekająca pozycja jest obsługiwana pierwsza.

- **Kanał na terminalu i zlecenia do assemblera (Paweł, 2026-12-31):** terminal bloku programowalnego pokazuje `Kanal: <nazwa>` (kanał portów, którego radio naprawdę używa). Gdy baza nie ma amunicji, statek zleca brakującą ilość assemblerowi bazy i bierze gotową prosto z jego wyjścia; raz na postój, bez dublowania tego, co już stoi w kolejce. Uranu i lodu nie zleca. Nazwę receptury skrypt znajduje sam (`PositionNNNN_...`), bez tabeli nazw.

## Zostawione budującemu

- Rozkład ikon na ekranach i dokładne progi kolorów (wzór: LargeFighter).
- Co ciąć dalej, jeśli po złożeniu wyjdzie ponad 100 000: najpierw trzeci ekran kokpitu (GAZ/NAPRAWA zostaje tylko na ekranie PB), potem światła, potem nazywanie bloków. Każde takie cięcie zgłosić Pawłowi.

## Ryzyka

- Główne silniki dmuchają w port przy hamowaniu podejścia tyłem. Podejście końcowe jest powolne (0,15 m/s), ale przy włączonych na serwerze uszkodzeniach od silników port może obrywać: w README do sprawdzenia.
- AssaultDrone to mały grid z jednym działkiem; tu jest 270 t i 2 żyroskopy, więc obrót i hamowanie są wolniejsze. Wszystkie wielkości lotu liczone z masy i ciągu, nie z tablic.
- Stałe działo artyleryjskie strzela tylko, gdy blok AI Offensive ma je zaznaczone na liście broni: ustawienie ręczne, w README.
- **Zlecenia przeniesione do kontroli lotu (Paweł, 2026-12-31):** statek nie zleca już niczego assemblerom i nie bierze nic z ich wyjścia. Zgłasza brakującą amunicję kontroli lotu (TrafficControl) wiadomością `ZAPAS` w sieci SWFNet: `lista=<typ>:<ile>,...;`, gdzie `ile` to liczba sztuk, które mają leżeć w bazie dla tego statku. Zgłasza już w drodze do domu, przy dokowaniu i w porcie, co `SupplySec` i od razu po każdym przeniesieniu; `lista=;` kasuje zgłoszenie. Baza sprawdza zapas, zleca produkcję i przenosi gotowe do swoich kontenerów. Odpowiedź `brak=<typ>,...;` (żaden assembler nie zna receptury) statek pokazuje jako `brak w bazie`. Zastępuje to poprzedni punkt w części o assemblerze. Opis wiadomości: `docs/net-protocol.md`.
