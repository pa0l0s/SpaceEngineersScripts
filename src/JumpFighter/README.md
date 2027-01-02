# JumpFighter

Skrypt pomocnika pilota dla myśliwca z jump drive'em `JumpFighterS` (large grid). Jeden blok programowalny. Ty latasz i strzelasz, skrypt robi resztę.

**Stan:** przechodzi build, kompilator gry i testy w symulatorze (`tests/JumpFighterSim`). **W grze jeszcze nie latał.** Zacznij od [Do sprawdzenia w grze](#do-sprawdzenia-w-grze).

## Wgranie

1. `python tools/pbmin.py src/JumpFighter/Program.cs` - skrypt jest w schowku.
2. Zadokuj statek ręcznie w porcie bazy (skrypt zapamięta, gdzie ona jest).
3. Wklej do bloku programowalnego, Recompile. Bloki ustawią się same.
4. Dodaj na pasek kokpitu PB z argumentami `dok` i `stop`.

Baza potrzebuje `TrafficControl` w swoim PB, tego samego właściciela albo frakcji i anteny radiowej na co najmniej 3500 m.

## Komendy

| Komenda | Co robi |
|---|---|
| `dok` (też `wroc`) | leci do wolnego portu bazy i dokuje tylnym connectorem |
| `stop` | oddaje stery od razu |
| `drony` | 3 razy wzywa drony bojowe: do widzianego wroga, a bez wroga do statku |
| `ucieczka` | włącza / wyłącza ucieczkę pod nieobecność |
| `laser` | zwalnia łącze laserowe / pozwala na nie znowu |
| `skaner` | włącza / wyłącza ekran skanera |
| `filtr` | kogo pokazuje skaner: wszyscy -> wrogowie -> neutralni -> wszyscy |
| `namierz` | przednia kamera szuka statku prosto przed dziobem, do 4 km, także neutralnego |
| `odswiez` | szuka bloków od nowa, nazywa je i ustawia. Podaj po przebudowie |

Z portu wylatujesz sam: usiądź w fotelu, silniki i żyroskopy włączą się w ciągu 2 s, potem odłącz connector.

## Co robi sam

**Ucieczka.** Gdy przez 10 s nikogo nie ma na pokładzie, włącza blok AI Move. Blok AI Defensive ucieka wtedy od wroga na 2500 m (`FleeAway`). Siadasz w fotelu i stery są Twoje.
- Kto leży w kriokomorze, jest nieobecny.
- Nie ucieka z żadnym połączonym connectorem ani z zaczepionym podwoziem.
- Bez działającego czujnika nie zaczyna ucieczki, bo nie wie, czy ktoś jest na pokładzie.

**Dokowanie.** Leci na silnikach jonowych. Wodorowe dokłada, gdy z ładunkiem same jonowe są za słabe (`BoostAcc`). Po 5 nieudanych próbach albo awarii oddaje stery i pisze dlaczego. Odmawia:
- w grawitacji powyżej około 0,05 g: tam dokuj ręcznie;
- dalej niż 20 km od bazy (`DockMaxKm`): najpierw skocz bliżej.

**Pozycja bazy.** W porcie skrypt zapisuje ją w Custom Data PB, razem z antenami laserowymi bazy: `Baza=x;y;z;promień;x,y,z;x,y,z`. Odświeża co minutę, także po zmianie bazy.
- **`dok` bez sygnału bazy:** leci do zapisanej pozycji, staje około 120 m od bazy i czeka na sygnał portu. Samego portu nie zgaduje.
- **Laser:** celuje w zapisane anteny od razu, bez radia. Zapis powstaje w porcie, więc raz zadokuj. Bazę w ruchu znajdzie dopiero przez radio.

**Silniki w porcie.** Gdy ktoś siedzi w fotelu, silniki i żyroskopy są włączone i statek jest gotowy do odlotu. Gdy nikt nie siedzi, w porcie są wyłączone. Uwaga: w porcie na ruchomym statku klawisze ruchu pchają wtedy oba statki.

Dolny connector jest dla Ciebie. Port złapany nim też liczy się jako port. Mały statek podpięty do któregoś connectora nie wyłącza silników.

**Neutralni, którzy strzelają.** Zwykle wieżyczki nie ruszają neutralnych. Gdy statek obrywa raz za razem, a wroga nie widać, skrypt włącza wieżyczkom `Target neutrals`:
- Potrzebne są co najmniej dwa osobne uderzenia, najwyżej 20 s od siebie, i 5 s bez wroga. Jedna stłuczka nie wystarczy.
- Trwa do 60 s po ostatnim trafieniu (`NeutralKeep`) i kończy się od razu po zadokowaniu. Kokpit pokazuje `WALKA: NEUTRALNI`, światła migają na czerwono.
- W porcie się nie włącza. Bez pilota działa tak samo.
- **Uwaga:** wieżyczki strzelają wtedy do **każdego** neutralnego w zasięgu. Skrypt nie wie, kto trafił. Tarcie o skałę dłuższe niż 2 s i szlifowanie własnego statku też wyglądają jak ostrzał. Wyłącznik: `NeutralOnHit = false`.
- Napastnik spoza zasięgu wieżyczek (około 800 m) dalej jest bezkarny.

**Drony bojowe.** Dopóki widać wroga, co 5 s wzywa drony (`AssaultDrone`). Antena rośnie wtedy do 5000 m, chyba że działa laser. **Każdy w tym zasięgu widzi statek**; `AutoCall = false` zostawia tylko komendę `drony`. Drony lecą w podane miejsce, nie eskortują i nie da się ich odwołać stąd.

**Log wrogów.** Każdy wróg, którego widział skaner, ma linię GPS w Custom Data kokpitu, najnowszy na górze, najwyżej 20 (`FoeLog`):

`GPS:Wrog duzy 987654242 31.12 14.05:-548806:-778271:-374492:#FFFF0000:`

- Skopiuj całość i na karcie GPS kliknij "New from clipboard". `duzy` / `maly` to rozmiar statku, `osoba` to gracz, liczba to końcówka id, dalej data i czas serwera.
- Ten sam wróg ma jedną linię z ostatnim miejscem, odświeżaną najwyżej co 15 s. Twoje własne linie zostają.
- Wróg, którego widzi tylko AI Defensive, nie trafia do logu: ten blok nie podaje miejsca.
- `Ignore=1` w Custom Data kokpitu wyłącza log.

**Naprawa.** Po 60 s bez wroga i bez trafienia stojący statek wzywa drona spawacza. Zniszczone bloki odbuduje, gdy masz projektor i listę z `tools/bplist.py` w Custom Data PB. Blueprint `_1` nie ma projektora.

**Radio i laser.** Bez lasera antena ma 3500 m, z laserem 200 m. Beacon jest wyłączony. Łącze zwalnia się w porcie, na `laser` i dalej niż 20 km od bazy (czyli po skoku), a po powrocie wraca samo.

**Gaz i prąd.**
- Generatory O2/H2 pracują, gdy H2 albo O2 spadnie poniżej 90% i jest lód.
- Silnik wodorowy rusza poniżej 20% baterii, gdy reaktory nie wystarczają, i gaśnie powyżej 40%.

**Uzupełnianie w porcie.** Samo, od razu po zadokowaniu, z kontenerów bazy. Jeden transfer na sekundę albo dwie:

| Co | Dokąd | Ile | Linia w Custom Data tego bloku |
|---|---|---|---|
| prąd, wodór | baterie (jedna zostaje na Auto, żeby statek po odpięciu miał prąd), zbiorniki | do pełna | - |
| uran | każdy reaktor | 100 kg | `Uran kg=100` |
| lód | każdy generator O2/H2 | 2500 kg | `Lod kg=2500` |
| amunicja | każde działko | do pełna (przy ekwipunku 10x gatling 240 sztuk, assault i artyleria po 60) | `Amunicja NATO_25x184mm=1000` |
| amunicja tego działka | skrzynia pod nim, `Dzialko=1` | 70 sztuk | `Amunicja NATO_25x184mm=70` |
| zapasowa amunicja | 2 skrzynie `Ammo=1` | w każdej 50 sztuk każdego rodzaju | `Amunicja LargeCalibreAmmo=50` |
| części do naprawy | 3 skrzynie `Czesci=1` | w każdej cała lista `Parts` z CONFIG, około 6 t | `Czesci SteelPlate=150` |

- Skrypt sam dopisuje brakujące linie. Potem liczy się linia, nie CONFIG: zmień liczbę w bloku, 0 = nie bierz.
- Części bierze tylko z kontenerów Twojego właściciela, nie sojusznika. Amunicję, uran i lód także z bazy sojusznika.
- **Skrzynie wybiera skrypt** i zapisuje to w ich Custom Data. Pod działkiem: ta, na której działko stoi. `Ammo=1` i `Czesci=1`: wolne skrzynie najbliżej środka statku. Żeby wybrać inną, wpisz tę linię w jej Custom Data, w starej zmień na `0`, i podaj `odswiez`. Linia w większej liczbie skrzyń też działa, w mniejszej skrypt dobierze brakujące (`AmmoBoxes`, `PartBoxes`). Każda skrzynia ma jedną rolę: spod działka skrypt zdejmuje `Ammo` i `Czesci`.
- **Masa:** pełny zapas z lodem i amunicją w działkach to najwyżej 120 t, przy domyślnych ilościach i bez nadwyżek w skrzyniach (amunicja do 92 t, części 18 t), około 15% masy pustego statku. Przyspiesza i hamuje wtedy słabiej.
- Ilości z poprzedniej wersji skrypt podmienia na nowe, raz. Zapamiętuje to linią `Ilosci=4` w Custom Data PB. Twoje późniejsze zmiany zostają.
- **Łup z walki.** W porcie wszystko, czego nie ma na liście danej skrzyni, i nadwyżki ponad ilość z linii idą do kontenerów bazy (Twojego właściciela), po jednym stosie na raz. Dotyczy kontenerów i connectorów statku, nie kokpitu. Własne rzeczy trzymaj w skrzyni z linią `Ignore=1` w Custom Data (działa od razu), w kokpicie albo w cryo: ich skrypt nie rozładowuje. Panel `loot zostaje`: baza jest pełna, cudza albo nie ma drogi przenośnikami. Wyłącznik: `UnloadLoot = false`.
- Panel PB pokazuje `Zapas: ... czesci 900/1287`, a przy kłopocie `brak dostawy` (baza tego nie ma albo nie ma drogi przenośnikami) lub `brak miejsca`.
- Dron spawacz przywozi własne komponenty z bazy. Zapas na statku jest dla Ciebie, do ręcznej naprawy w polu.
- Skrzynia i działka muszą mieć połączenie przenośnikami z connectorem.

## Co ustawia przy starcie i na `odswiez`

- **AI Defensive:** flee trigger Always, tryb "away from target", 2500 m, uniki, bez neutralnych, AI Behavior włączone.
- **AI Move:** omijanie kolizji, wyłączony do czasu ucieczki.
- **Wieżyczki:** pełny zasięg, bez neutralnych (wyjątek: ostrzał, wyżej). Artyleria i assault: statki i stacje. Gatlingi: małe statki, rakiety, ludzie.
- **Czujnik:** cały kadłub i 1 m wokół. Kamery: raycast. Jump drive: ładowanie. Żyroskopy: 100%.
- **Nazwy:** `JFS.Thruster Ion Front 1`, `JFS.Connector Back` i tak dalej. Własna nazwa, która zaczyna się od `JFS.`, zostaje.

Gdy blok nie da się ustawić, panel PB to napisze.

## Ekrany

- Kokpit: górny środkowy - lot, lewy górny - energia i jump drive, prawy górny - gaz i amunicja (`ScrFlight`, `ScrEnergy`, `ScrGas`). Rysuje je tylko, gdy ktoś siedzi.
- Przezroczysty LCD (`Skaner=1` w Custom Data): kto jest wokół statku. `filtr` zmienia tylko obraz: licznik `Wrogow`, alarm i obrona działają bez zmian. Po Recompile widać wszystkich.

**Namierzanie kamerą.** Wieżyczki nie zgłaszają neutralnych, więc na skanerze zwykle ich nie ma. Wyceluj dziobem w statek i podaj `namierz`: kamera wysyła jeden promień i statek pojawia się na skanerze (neutralny na żółto). Potem kamery same go śledzą, dopóki go widzą. Po 20 s bez trafienia znika.

- Pudło? Popraw dziób i podaj `namierz` jeszcze raz. Promień jest cienki, a kamery same nikogo nie szukają.
- W porcie kamery śledzą tylko, gdy ktoś siedzi w fotelu.
- Wieżyczki nie dostają tego celu. Zasięg: `AimRange` w CONFIG, serwer może go skrócić.
- Drzwi: co 10 s skrypt zamyka wszystkie otwarte (`DoorSec` w CONFIG, 0 = nigdy). Drzwi z `Ignore=1` w Custom Data zostawia.
- Światła: czerwone miga - wróg albo ucieczka, pomarańczowe - uszkodzenie, żółte - ostrzeżenie, niebieskie - dron spawacz, zielone - port, białe - spokój.

## Ustawienia bloków w Custom Data

Wpisz linię w Custom Data bloku i podaj `odswiez`. `0` zamiast `1` = nie ten blok.

| Linia | Znaczenie |
|---|---|
| `Ignore=1` | skrypt nie rusza ustawień ani zawartości tego bloku (także HUD, zbiorniki, jump drive, AI). Wyjątek: silniki, żyroskopy, baterie i connectory skrypt mimo to włącza i używa |
| `Dok=1` | connector dla autopilota (bez tej linii: ten, który patrzy do tyłu) |
| `Skaner=1` | panel skanera |
| `Ammo=1` | skrzynia na zapas amunicji każdego rodzaju |
| `Czesci=1` | skrzynia na części do naprawy |

`Dzialko=1` wpisuje skrypt: skrzynia pod działkiem, tylko jego amunicja.

- Stare znaczniki z nazw (`[Ammo]`, `[Czesci]`, `[Dzialko]`, `[Skaner]`, `[Dok]`) skrypt sam przenosi do Custom Data i usuwa z nazwy.
- `Ignore` w nazwie też działa. Jest potrzebne w jednym przypadku: gdy dron spawacz ma nie naprawiać bloku, bo on czyta tylko nazwy.

## Do sprawdzenia w grze

1. Po Recompile: w AI Defensive tryb ucieczki "away" i 2500 m, w panelu PB brak linii "ustaw recznie".
2. `dok` z około 500 m w pustej przestrzeni, z ręką na `stop`. Potem `stop` w połowie drogi.
3. Wylot z portu: silniki zapalają się od razu.
4. Ucieczka: wysiądź obok statku, poczekaj 15 s (panel: `Ucieczka: gotowa`), wsiądź. AI Move musi zgasnąć. Z prawdziwym wrogiem dopiero potem.
5. Port z pełnymi kontenerami: po około 2 minutach w panelu pełne `amunicja` i `czesci`, w działkach są magazynki.
6. Ostrzał neutralnych: kolega z neutralnej frakcji strzela seriami. Po kilku sekundach `WALKA: NEUTRALNI`, minutę po ostatnim trafieniu napis znika, a `Target neutrals` jest odznaczone.
7. `namierz` na neutralnym statku z 1-3 km: biała kropka na skanerze i zostaje, gdy odwrócisz dziób. `filtr`: kropki wrogów i neutralnych znikają zgodnie z napisem w rogu.
8. Skok dalej niż 20 km od bazy i powrót: laser rozłącza się i wraca.
