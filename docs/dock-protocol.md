# Zadanie: dokowanie do PaoloStartShip po radiu (IGC)

Instrukcja dla agenta, który pisze skrypt statku dokującego (koparka, cysterna itp.) do gry Space Engineers.

Cel: statek pyta bazę o wolny connector i dostaje jego pozycję. Gracz niczego nie taguje i **nie dokuje ręcznie, żeby sparować statki**.

Każdy statek tego samego właściciela albo frakcji, który zapyta, dostaje własny port. Statku bez skryptu baza nie zna: to statek odzywa się pierwszy. Naraz baza obsługuje 12 statków i dronów, miejsce zwalnia się po 10 min ciszy.

## Najkrócej: gotowy moduł radia

`src/Modules/DockRadio.cs` załatwia całą rozmowę z bazą. Twój skrypt ma tylko lecieć. Nie pisz radia od nowa.

1. W `.csproj` statku, obok `Program.cs`: `<Compile Include="..\Modules\DockRadio.cs" />`. Klasa w `Program.cs`: `public partial class Program : MyGridProgram`. `tools/pbmin.py` sam sklei oba pliki.
2. W `Program()`: `DockRadioLoad(...)` z tekstem zapisanym w `Storage`, potem `DockRadioStart(connector)`. W `Save()` zapisz `DockRadioSave()`. `DockRadioStart(connector, false)` nie rusza anten: statek sam pilnuje ich zasięgu i nadawania (tak robi `src/AssaultDrone`).
3. W każdym `Main()`, jeden raz: `DockRadioTick(chce, wKorytarzu, tenSamObrot)`. Działa przy `Update10`, w locie w korytarzu też wystarcza.
4. Leć według pól niżej, w kolejności z rozdziałów `Dokowanie` i `Odlot`.

| Z modułu | Znaczenie |
|---|---|
| `DockHasPort` | znam port i słyszę bazę. Gdy `false`, pozostałych pól nie używaj |
| `DockGo` | zgoda, port sprawny, korytarz wolny: możesz wejść w korytarz albo odpiąć się. Gaśnie po 3 s ciszy, wtedy się cofnij |
| `DockPortNow()` | czoło portu w tej chwili, `Forward` = na zewnątrz. Ruch bazy między wiadomościami jest już doliczony |
| `DockSpeed`, `DockBall`, `DockBallR` | prędkość portu; kula bazy, którą omijasz |
| `DockRadioKeep(id)` | wołaj z id portu, gdy wchodzisz w korytarz albo odpinasz się, i z `0` po wyjściu: w korytarzu odpowiedzi o innym porcie nie zmieniają osi ani pytania |
| `DockRadioText()` | jedna linia na panel. Statkowi latanemu ręcznie wystarczy ona sama: pokazuje odległość do portu i `ZGODA` |

Moduł sam włącza anteny statku i ustawia im 2000 m, także przy Recompile (`DockRadioRange = 0` wyłącza). Czyta `IGC.UnicastListener`: jeśli skrypt sam z niego korzysta, przekazuj mu wiadomości przez `DockRadioHear(m)` przed wywołaniem `DockRadioTick`.

Reszta opisuje sam protokół: potrzebna, gdy moduł nie pasuje, oraz do lotu.

Działający przykład innego autora: koparka `Minerek`, `CargoBatteryDashboard/Source.cs` w https://github.com/Zbig281/SEAI (część `DOCK`).

## Zasady

Zmieniaj tylko skrypt swojego statku. Baza (`src/TrafficControl/Program.cs`, metody `Dock...` i `Drone...`; do 2026-12-29 ten kod był w StartShip) już to obsługuje. Kanału `PaoloWelder` nie używaj, jest dla dronów spawających. Wzór lotu i dokowania: `src/WelderDrone/Program.cs` (`Listen`, `Corridor`, `StandDist`, `Magnet`). Ograniczenia kompilatora gry (C# 6) i komendy budowania są w `CLAUDE.md`.

## Pytanie: statek -> baza

`IGC.SendBroadcastMessage("PaoloDock.ask", dane)`, co 1 s, gdy prosisz albo jesteś przed portem, inaczej co 4 s. Po 60 s ciszy baza przestaje odpowiadać. Po 5 s bez prośby zgoda przepada.

`MyTuple<long, long, long, int, double, double>`, typy muszą się zgadzać co do joty:

| Pole | Znaczenie |
|---|---|
| Item1 | `EntityId` connectora statku, nigdy `0`. Bez sprawnego connectora nie pytaj: na `0` baza nie odpowiada |
| Item2 | id bazy z ostatniej odpowiedzi, `0` = jeszcze nie znam |
| Item3 | id portu z ostatniej odpowiedzi, `0` = nie znam. Gdy stoisz zadokowany: id connectora bazy (`OtherConnector.EntityId`) |
| Item4 | flagi, suma: `1` chcę zadokować albo odlecieć, `2` jestem w korytarzu przed portem, `4` stałem już w porcie z Item3 i ustawię się z tym samym obrotem, `32` mam mały connector (patrz niżej), `64` jestem small grid |
| Item5 | połowa szerokości statku w m, mierzona od osi connectora do najdalszego bloku na boki, przy dowolnym obrocie |
| Item6 | długość statku w m, od czoła connectora do tyłu |

- Flagi `8` i `16` są zajęte przez drony spawające, nie używaj ich.
- Flagi `1` nie wysyłaj, gdy tylko stoisz w porcie. Lata jeden statek naraz, więc blokujesz innych.
- Zgodę dostaniesz dopiero, gdy Item2 i Item3 są z odpowiedzi tej bazy. Pierwsza odpowiedź tylko je podaje.
- Flagę `4` wysyłaj tylko, gdy naprawdę pamiętasz obrót. Baza pomija wtedy bloki stojące obok wylotu.
- Zapisuj w `Storage` id bazy, id portu i obrót.
- Gdy znana baza milczy 10 s, a gracz chce dokować, wyślij Item2 = 0. Baza mogła dostać nowy PB.

## Odpowiedź: baza -> statek

Unicast, czyli `IGC.UnicastListener`, nie broadcast listener. Tag `PaoloDock.port`. Kilka razy na sekundę, gdy prosisz, inaczej co 1 s.

`MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>`

| Pole | Znaczenie |
|---|---|
| Item1 | środek czoła connectora bazy, `Forward` = na zewnątrz |
| Item2 | prędkość tego punktu w m/s |
| Item3 | prędkość kątowa bazy w rad/s, w układzie świata |
| Item4, Item5 | środek i promień kuli obejmującej bazę i zadokowane statki |
| Item6.Item1 | **zgoda**: baza stoi i masz swoją kolej |
| Item6.Item2 | port sprawny i wolny dla Ciebie |
| Item6.Item3 | id portu, `0` = nie ma wolnego. Ważne jest wtedy tylko Item6.Item5, pozostałych pól nie używaj |
| Item6.Item4 | id connectora, który jest do niego podpięty, `0` = nikt |
| Item6.Item5 | id bazy, zawsze wypełnione, także gdy nie ma portu |
| Item6.Item6 | X..Y = odcinek korytarza w m od portu, który coś zasłania. Y < 0 = wolne |

Sprawdzaj tag i typ (`m.Data is MyTuple<...>`) przed rzutowaniem. Gdy znasz już bazę, odrzucaj odpowiedzi z innym Item6.Item5, chyba że sam wysyłasz Item2 = 0.

## Dokowanie

1. Wysyłaj pytanie z flagą `1`. Port `0`: czekaj i pytaj dalej, baza sama poda port, gdy się zwolni.
2. Leć do punktu na osi portu, `max(30 m, wyjście z kuli bazy + 15 m)` od czoła. Omijaj kulę z Item4/Item5 z zapasem na własny promień.
3. Stań tam czołem do portu, wyrównaj prędkość do bazy i czekaj na: zgodę, port sprawny, korytarz wolny.
4. Wejdź powoli po osi, z flagami `3`. Licz pozycję względem portu, bo baza się porusza. Między wiadomościami przesuwaj port o prędkość z Item2 i Item3.
5. Przy samym porcie najwyżej ok. 0,3 m/s. `Connect()` dopiero, gdy statek jest prosto i status to `Connectable`. Sprawdź, że `OtherConnector.EntityId` to port z odpowiedzi.

W korytarzu trzymaj się portu, do którego wchodzisz, nawet gdy przyjdzie id innego. Cofnij się po osi, gdy zniknie zgoda, port przestanie być sprawny, coś zasłoni drogę albo przez 3 s nie ma odpowiedzi.

## Odlot

1. Stojąc w porcie wysyłaj flagę `1`, aż przyjdzie zgoda i korytarz będzie wolny.
2. `Disconnect()`, **wyłącz connector** (`Enabled = false`) i odlatuj po osi. Connector gry przyciąga ponownie po 4 s. Włącz go z powrotem co najmniej 6 m od portu.
3. W korytarzu wysyłaj flagi `3`. Po wyjściu wyślij raz `0`, wtedy port jest wolny dla innych.

## Kilka baz obok siebie

Każda baza może mieć własny kanał. W Custom Data bloku programowalnego bazy (TrafficControl) i każdego jej statku wpisz tę samą linię, np. `DockChannel=Zbig`. Statek pyta wtedy tylko na `Zbig.ask` i słucha tylko `Zbig.port`, baza tak samo. Bez tej linii obowiązuje kanał ze skryptu (`PaoloDock`). Linia zostaje przy wklejaniu nowej wersji skryptu. Baza czyta ją co 30 s, statek przy Recompile. Inny tekst w Custom Data nie przeszkadza. Dron spawający (WelderDrone) też czyta tę linię: pyta wtedy na `PaoloWelder.Zbig.dron` i słucha `PaoloWelder.Zbig.port`. Naprawy (`PaoloWelder.fix`, `PaoloWelder.fixed`, `SWFNet`) i budowa są wspólne, linia ich nie zmienia.

## Wymagania i pułapki

- Pełnowymiarowy connector dostaje pełnowymiarowy port. Statek z małym connectorem (`ConnectorSmall` albo `SmallBlockInsetConnector`) wysyła flagę `32` i dostaje tylko małe porty bazy (`LargeBlockInsetConnectorSmall`); moduł `DockRadio.cs` robi to sam. Port z `[SMALL]` w nazwie (`SmallGridTag` w skrypcie bazy) dostaje tylko statek z flagą `64`, czyli small grid; `DockRadio.cs` wysyła ją sam, statek ze starszą wersją modułu takiego portu nie dostanie. Portów z `Ignore` w nazwie baza nie daje.
- Mały port podaje się tak samo jak pełny: baza wysyła czoło bloku, a magnesy obu connectorów sięgają się ok. 13 cm przed zetknięciem czół (z modeli gry).
- Antena włączona, `EnableBroadcasting = true`, zasięg 2000 m, ustawiane na starcie i przy Recompile.
- Oba PB muszą mieć tego samego właściciela albo frakcję, inaczej gra nie dostarczy wiadomości.
- Baza nie widzi statków, które tylko latają albo stoją obok. Zgoda nie znaczy, że droga jest wolna od nich.
- Zgody nie ma, gdy gracz steruje bazą, bazą leci blok AI, kolej ma inny statek albo dron właśnie naprawia bazę. Kolej bez wejścia w korytarz przepada po 2 min.
- Panel PB bazy pokazuje `Port dla <statek>: ...` z powodem czekania.

## Gotowe, gdy

- statek, który nigdy nie dokował do bazy, dostaje port po komendzie `dock`,
- gdy jego port zajmie inny statek, leci do drugiego, a gdy oba są zajęte, czeka i dokuje po zwolnieniu,
- traci radio w korytarzu: cofa się zamiast lecieć na pamięć,
- Recompile bazy albo statku w locie nie kończy się zderzeniem,
- build z `-p:LangVersion=6` przechodzi bez błędów.
