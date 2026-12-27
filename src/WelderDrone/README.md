# WelderDrone

Skrypt drona `IonWelderDrone`, który ma budować statki z projekcji. **Na razie etap 1: odlot z portu bazy, czekanie obok i samodzielne dokowanie.** Spawania jeszcze nie ma. Projekt całości: `docs/superpowers/specs/2026-12-27-welder-drone-design.md`.

## Wgranie do gry

1. `python tools/pbmin.py src/WelderDrone/Program.cs`, wklej ze schowka do PB na dronie, Recompile.
2. Na bazie (PaoloStartShip) potrzebny jest skrypt StartShip z portem dla drona i antena.
3. Daj `dock`. Nie musisz wcześniej dokować ręcznie ani wpisywać nic w nazwy: baza sama daje mu connector, a gdy inny statek go zajmie, wybiera inny wolny. Miejsce przed portem musi być wolne na ok. 40-50 m: **obcych statków, które tam tylko stoją, ani dron, ani baza nie widzą**.

Na starcie i przy każdym Recompile skrypt sam ustawia: antena włączona, 2 km; beacon 1 km; spawarka wyłączona; moc żyroskopu 100%; connector bez wyrzucania. Zasięgi zmienisz w CONFIG (`AntennaRange`, `BeaconRange`, 0 = beacon wyłączony).

## Komendy

| Argument | Co robi |
|---|---|
| `wylot` | Z portu: czeka, aż baza przestanie się obracać, odpina się i zawisa ok. 30 m lub dalej przed portem. Bateria co najmniej 50% |
| `dock` | Leci do portu z dowolnego miejsca, omija bazę i dokuje tyłem |
| `stop` | Puszcza stery, dampenery zatrzymują drona. Bez sprawnego Remote Control skrypt hamuje dalej sam |

## Ekran bloku programowalnego

Skrypt sam włącza obrazki na głównym ekranie PB. Dokładny powód (np. dlaczego dron czeka) jest w panelu PB w terminalu.

| Obrazek | Znaczenie |
|---|---|
| zielony kwadrat z ptaszkiem przy bazie | w porcie |
| niebieska strzałka od bazy / do bazy | odlatuje / wraca lub dokuje |
| żółte dwie kreski | czeka |
| szary kwadrat | stoi, nic nie robi |
| czerwony trójkąt | awaria, trzeba go zabrać |
| czerwony dron z czarnym trójkątem | coś uszkodzone albo brakuje bloku |
| słupki: zielone / żółte / przekreślone | słyszy port / port zajęty albo bez prądu / nie słyszy portu |
| bateria z piorunem | ładuje się |

Ruch klawiszem albo myszą podczas sterowania przez Remote Control też przejmuje stery. Rekompilacja w locie kończy się powrotem do portu.

## Zachowanie

- Dokuje tylko wtedy, gdy słyszy port i baza potwierdziła, że się nie obraca. Gdy w trakcie zgubi sygnał albo baza ruszy, cofa się i czeka.
- Pamięta swoją bazę, a connector podaje mu baza. Gdy nie zna żadnej albo jego baza milczy 10 s po komendzie `dock`, bierze pierwszą, która odpowie. Bazę zmienisz też, dokując go ręcznie do nowej.
- Port zajęty przez inny statek albo bez prądu: czeka obok.
- Po 5 nieudanych podejściach albo poniżej 12% baterii w drodze do portu zatrzymuje się i woła o pomoc (`AWARIA`). Komenda `dock` próbuje od nowa.
- Bez sygnału portu przez 30 s leci z ostatnią prędkością bazy, potem staje. **Nie widzi bazy bez radia:** gdy dryfująca baza straci łączność i zaraz zmieni prędkość, może w niego wlecieć. Dokuj, gdy baza stoi.
- Sam wraca przy baterii 35% albo uszkodzonym silniku.
- Bez żyroskopu, Remote Control albo ciągu w jedną stronę nie próbuje wracać. Hamuje i pisze na antenie `AWARIA`.
- Przy odlocie wyłącza swój connector na pierwsze 6 m (od connectora do connectora), bo gra po 4 s od odpięcia znów zaczyna przyciągać. Potem sam go włącza.
- W porcie ładuje wszystkie baterie oprócz jednej, która podtrzymuje skrypt.

## Test w grze (etap 1)

1. Zadokuj drona ręcznie, Recompile. Panel PB: `W PORCIE`, bez `BRAK SYGNALU PORTU` i bez `BRAKUJE`.
2. `wylot`: dron odlatuje prosto od portu i zatrzymuje się.
3. `dock`: wraca i dokuje. Powtórz 5 razy.
4. To samo z ok. 10 t komponentów w kontenerze.
5. Odleć ręcznie na drugą stronę bazy, 100 m od niej, i daj `dock`.

Sprawdzone tylko w symulatorze (6DoF, prawdziwe DLL gry): pusty i 16 t, baza dryfująca 8 m/s, baza obracająca się, kopnięcie przy porcie, cisza radiowa, zajęty port, brak zapięcia, awarie silników, żyroskopu i Remote Control.

## Lista bloków do budowy (etap 2, w trakcie)

`python tools/bplist.py "Space Hydro Minner"` czyta blueprint i kopiuje do schowka listę bloków: pozycje, komponenty i to, co na czym wisi. Lista trafi do Custom Data PB przy projektorze. Skrypt tego PB jeszcze nie istnieje.

- Po każdej zmianie blueprintu zrób listę od nowa i wczytaj ten sam blueprint do projektora.
- Bloków z modów program nie zna i wtedy przerywa z komunikatem.
