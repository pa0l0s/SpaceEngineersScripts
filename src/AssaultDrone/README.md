# AssaultDrone

Skrypt małego drona obronnego (blueprint `IonAssalutDrone_1`), który mieszka w porcie PaoloStartShip. W porcie jego blok AI Offensive wypatruje wroga. Gdy go zobaczy, dron wylatuje, bloki AI walczą z dystansu działkiem (assault cannon), a skrypt sprowadza go do bazy i dokuje po radiu. **Nie sprawdzony jeszcze w grze**: przechodzi build i kompilator gry, lotu nie było.

## Wgranie do gry

1. Na bazie dobuduj `Inset Connector Small` (mały port w dużym bloku) na tym samym gridzie co kokpit. Przed portem musi być wolne ok. 40-50 m.
2. Baza: `python tools/pbmin.py src/StartShip/Program.cs`, wklej do PB bazy, Recompile. Starsza wersja StartShip nie daje małych portów.
3. Dron: `python tools/pbmin.py src/AssaultDrone/Program.cs`, wklej do PB drona, Recompile.
4. Zadokuj drona ręcznie albo daj mu `wroc`. PB bazy i drona muszą mieć tego samego właściciela albo frakcję.

W bloku AI Offensive zaznacz działko na liście broni wzorca "Stay at range". Tego jednego skrypt nie umie ustawić.

## Co skrypt ustawia przy każdym Recompile

- **Nazwy:** przed nazwą każdego bloku dopisuje skrót nazwy grida (wielkie litery i cyfry, np. `IAD1.`). Wyłącza to `NameBlocks = false`, własny skrót wpisujesz w `NamePrefix`.
- **AI Offensive:** włączony, cel najbliższy, wzorzec "Stay at range" z dystansem `FightMin`-`FightMax` (1200-1350 m) i unikami.
- **AI Flight:** omijanie przeszkód włączone. Poza walką blok jest wyłączony, żeby nie ruszał dronem w porcie.
- **Warhead:** rozbrojony, odliczanie zatrzymane. Skrypt rozbraja go co sekundę, dopóki sam nie zdecyduje o detonacji.
- **Reszta:** antena włączona z zasięgiem co najmniej 2000 m (w porcie nie nadaje), beacon wyłączony (`BeaconRange`), gyro 100%, autopilot Remote Control wyłączony, connector bez wyrzucania i zbierania, bloki ukryte na HUD.

## Komendy

| Argument | Co robi |
|---|---|
| `atak` | Z portu: wylatuje i patroluje 3 min (`PatrolSec`), nawet bez wroga. W locie: oddaje stery blokom AI |
| `wroc` | Przerywa walkę, leci do portu i dokuje. `dock` działa tak samo |
| `stop` | Puszcza stery i zatrzymuje drona. Wyłącza też samodzielny wylot, aż dasz `atak` albo `auto` |
| `auto` | Włącza z powrotem samodzielny wylot |

## Jak działa

- **W porcie:** silniki, gyro i działko wyłączone, baterie się ładują, AI Offensive wypatruje. Wróg widziany 3 s (`LaunchSec`) = wylot, jeśli bateria ma 60% (`ReadyCharge`), jest amunicja i nic nie jest zepsute.
- **Wylot:** prosi bazę o zgodę. Po 10 s bez zgody (`ConsentSec`) wylatuje bez niej, bo atakowana baza może lecieć albo się obracać.
- **Walka:** latają i strzelają bloki AI. Skrypt tylko pilnuje, kiedy wracać: bateria poniżej 30%, brak amunicji, zepsute działko, silnik albo gyro, 45 s bez wroga (`CalmSec`), dalej niż 1800 m od bazy (`LeashM`).
- **Poza portem:** dron stojący w przestrzeni (`STOI`) też atakuje sam, gdy widzi wroga przez `LaunchSec`. Wystarczy mu wtedy bateria powyżej `HomeCharge`, a limit odległości od bazy (`LeashM`) nie odwołuje walki zaczętej poza nim. `stop` to wyłącza, `auto` włącza.
- **Amunicja w porcie:** co 10 s dron sam przenosi amunicję z magazynów bazy do działka (nie z jej działek). Gdy baza jej nie ma, zamawia brakującą ilość w assemblerze bazy i czeka; tego, co już jest w kolejce, nie zamawia drugi raz. Nazwę blueprintu podaje `AmmoBlueprints` (API jej nie zdradza). Wyłącznik: `OrderAmmo`.
- **Lot do bazy:** do 100 m/s (`Cruise`), dziobem do przodu według Remote Control; 300 m przed portem (`TurnM`) obraca się connectorem do portu.
- **Powrót do walki:** gdy dron wrócił tylko po amunicję, z pełnym działkiem sam leci tam, gdzie ostatnio widział wroga (`WRACA DO WALKI`). Czeka tam `CalmSec`; bez wroga wraca do portu i czuwa. `wroc` i `stop` to odwołują, wyłącznik: `Resume`.
- **Wzywanie innych dron:** dron, który widzi wroga, nadaje przez antenę swoje położenie, cokolwiek robi (walka, powrót, patrol, postój; w porcie milczy): 3 razy na każdego wroga w jednym locie (`CallTimes`), ponownie dopiero po przesunięciu walki o 1 km (`CallAgainM`) (położenia samego wroga API nie podaje). Daleko od bazy sam wydłuża zasięg anteny tak, żeby sięgnąć bazy, i przywraca go po walce. Inne drony z tym skryptem lecą w to miejsce jak przy powrocie do walki: znajdą wroga, to walczą; nie znajdą przez `CalmSec`, to wracają i czuwają. Odpowiadają drony w porcie, stojące w przestrzeni, na patrolu i wracające po spokojnej walce, tylko gotowe do lotu, bez `stop`, do `CallM` (10 km). Wyłącznik: `CallOthers`.
- **Komenda `patrol`:** dron wylatuje i lata po okręgu 5 km od bazy (`PatrolM`, 12 punktów). Gdy zobaczy wroga, kończy patrol i walczy jak zawsze. Gdy bateria spadnie do `HomeCharge`, wraca do portu i zostaje; kolejny patrol wymaga nowej komendy. `wroc` i `stop` przerywają.
- **Dyskretna antena (`Discreet`):** skrypt sam ustawia zasięg anteny. W walce, w drodze do domu i na postoju to `QuietRange` (500 m). Na patrolu zasięg sięga bazy, żeby było drona widać i dało się z nim połączyć. Wezwanie innych dron wydłuża zasięg do bazy na 1 s. Skutek: daleko od bazy dron jej nie słyszy i wraca na ostatnią znaną pozycję. `Discreet = false` zostawia zasięg taki, jak ustawisz.
- **Neutralni po obrażeniach (`NeutralSec`):** gdy bloki drona stracą wytrzymałość, blok AI przez 5 minut celuje też w neutralne statki, potem znów tylko we wrogów. Gra nie mówi, kto zadał obrażenia: w tym czasie celem może być każdy neutralny w zasięgu, także po zwykłym zderzeniu. Wezwane drony przejmują ten czas. Liczą się wszystkie bloki drona; pancerza gra skryptowi nie pokazuje, więc zauważone jest dopiero odstrzelenie jego kawałka, nie wgniecenie. `0` wyłącza i zostawia ustawienie bloku AI.
- **Odstęp od innych dron (`KeepM`):** wymaga sensora na dronie (blueprint go nie ma, trzeba dobudować; skrypt ustawia go przy Recompile). W drodze do bazy, na patrolu i podczas czekania przed portem dron trzyma 20 m od innych małych statków. Z dwóch dron ustępuje ta o wyższym numerze siatki, druga leci dalej. W korytarzu portu odstęp nie działa. Dużych statków sensor nie pilnuje, bazę dron omija po swojemu.
- **Pod ostrzałem w porcie:** gdy dron widzi wroga i w ostatnich 60 s (`HitSec`) dostał obrażenia, wylatuje bez czekania na baterię. Wystarczy mu wtedy poziom powyżej `HomeCharge`; poniżej wylot nie ma sensu, bo od razu by zawrócił. Gra nie mówi, kto zadał obrażenia: liczy się każda utrata wytrzymałości, także po zderzeniu. Uszkodzenia w trakcie samego dokowania i wylotu z portu nie są liczone.
- **Zgubiona baza:** gdy w miejscu, gdzie powinna być baza, przez 2 minuty (`SeekWait`) nikt nie odpowiada, dron pyta coraz dalej: 2, 10, 20, 30, 50 i 100 km (`SeekRanges`), każdy zasięg przez 3 s, co 30 s. Bez odpowiedzi odlatuje 350 m od ostatniego miejsca bazy i detonuje warhead (`LostBoom`). Odpowiedź bazy w dowolnej chwili to przerywa. Uwaga: baza z wyłączonym skryptem przez ok. 5 minut traci drony, które akurat wracają.
- **Wezwanie przy powrocie:** wezwanie z daleka domyślnie nie podnosi zasięgu anteny (`LoudCall = false`), bo w grze dociera chyba tylko wtedy, gdy obie anteny sięgają siebie nawzajem. Dron walczy i nadaje wezwanie na 5 km przez 2 s (`CallRange`), dla dronów na patrolu, a gdy wraca z niedokończonej walki (amunicja, bateria) i baza mu odpowiada, nadaje 3 razy miejsce walki. Drony w portach wtedy wylatują.
- **Światła stanu** (`StatusLights`): interior lights pokazują stan. Czerwone migające szybko = walka, czerwone migające wolno = leci do miejsca walki, pomarańczowe migające szybko = nie może wrócić albo autodestrukcja, pomarańczowe migające wolno = uszkodzone bloki, żółte migające = ostrzeżenie (ładuje baterię, brak amunicji, wraca z powodu, czeka na port), niebieskie = patrol, zielone = w porządku (w locie miga co 3 s). Światło z `Ignore` w nazwie skrypt zostawia.
- **Pamięć bazy:** gdy baza odpowie, dron zapisuje jej położenie w Custom Data swojego PB jako `Baza=x;y;z;promień` (ponownie, gdy baza przesunie się o 200 m). Po Recompile i po wczytaniu świata wraca w to miejsce. Linię można wpisać ręcznie (metry, środek bazy).
- **Kanał bazy:** linia `DockChannel=nazwa` w Custom Data PB drona ustawia kanał, na którym dron prosi bazę o port (ta sama linia musi być w PB TrafficControl bazy). Bez tej linii obowiązuje `PaoloDock`. Dron czyta ją przy Recompile. Kanał w użyciu widać na ekranie PB w linii `Dok: ... [kanal nazwa]`. Linia `Baza=` jej nie rusza. Wezwania między dronami (`PaoloDrone.foe`) i zgłoszenie przed autodestrukcją (`PaoloDrone.lost`) mają stałe kanały.
- **Przeniesiony do innej bazy:** dron pamięta bazę, z którą rozmawiał, a baza nie odpowiada statkowi, który podaje inną. Gdy stoi (albo siedzi w porcie) i przez 30 s nie ma odpowiedzi, zapomina starą bazę i przyjmuje tę, która odpowie na jego kanale. Szybciej: komenda `wroc`.
- **Zgłoszenie przed autodestrukcją:** zanim warhead wybuchnie, dron dwa razy nadaje na kanale `PaoloDrone.lost` swoją nazwę, położenie i powód, z zasięgiem do 50 km (`ReportRange`). Baza musi tego kanału słuchać, żeby to pokazać.
- **Powrót:** staje przed portem, czeka na zgodę bazy i wsuwa się tyłem. Od czoła portu sunie powoli (0,15 m/s) najwyżej 1,5 m w głąb (`PastFace`), aż connector zgłosi, że port jest w zasięgu magnesu, i wtedy się zapina. Na ekranie PB jest wtedy linia `Podejscie:` z odległością i odchyłkami. Po 5 nieudanych podejściach czeka obok bazy.
- **Autodestrukcja:** gdy w locie nie ma sprawnego gyro, nie ma ciągu w którąś stronę albo bateria spadła poniżej 5%, i trwa to 3 s. Warhead odlicza 5 s (`BoomSec`). **Nigdy bliżej niż 200 m od kadłuba bazy (`SafeM`), nigdy w porcie i nigdy, gdy dron nie wie na pewno, gdzie jest baza** (ostatnia odpowiedź bazy starsza niż 2 s, czyli także poza zasięgiem radia albo po stracie anteny): wtedy hamuje i czeka, aż go zabierzesz. Wyłącza to `SelfDestruct = false`.
- **Zniszczony PB:** domyślnie nic się nie dzieje. `DeadManSec` większe od 0 włącza zapalnik: w locie warhead cały czas odlicza, a skrypt co sekundę go cofa. Uzbraja się tylko tak daleko od bazy, żeby ta nie zdążyła podlecieć: `SafeM` + 2 x `MaxSpeed` x `DeadManSec` (przy 3 s to 800 m od kadłuba), więc ustawiaj krótki czas. Uwaga: wyłączenie PB albo błąd skryptu daleko od bazy też kończy się wybuchem.

## Panel PB

Ekran PB i panel w terminalu pokazują stan (`W PORCIE`, `ODLATUJE`, `WALCZY`, `WRACA`, `DOKUJE`, `AUTODESTRUKCJA`, `STOI`), powód, baterię, amunicję, czy widać wroga, stan portu oraz listę uszkodzonych i brakujących bloków.

## Czego nie robi

- **Nie wzywa drona spawającego.** Moduł naprawy (`src/Modules/Service.cs`) i WelderDrone obsługują tylko large grid. Uszkodzenia widać na panelu, uszkodzony dron zostaje w porcie.
- Nie widzi pancerza: skrypt w grze dostaje tylko bloki z terminalem.
- Nie ładuje amunicji sam. Działko dociąga ją z bazy przez connector, jeśli przenośniki są połączone.

## Do sprawdzenia w grze

1. Czy AI Offensive widzi wroga w porcie przy wyłączonym AI Flight. Jeśli nie: `RadarNeedsMove = true`.
2. Czy przełącznik "AI Behavior" daje się ustawić ze skryptu. Jeśli nie, panel pisze `Wlacz recznie AI Behavior`.
3. Dokowanie do małego portu: czy connector łapie tuż przed czołem bloku.
4. Dwa silniki obok connectora dmuchają w stronę portu przy hamowaniu. Jeśli serwer ma włączone uszkodzenia od silników, obejrzyj blok portu po kilku dokowaniach.
