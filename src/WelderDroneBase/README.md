# WelderDroneBase

Skrypt na stację z projektorem, z której dron spawający buduje statek. Wie, których bloków z projekcji brakuje, sprawdza to z licznikiem projektora i wysyła dronowi (`src/WelderDrone`) następny blok razem ze stroną, z której ma podlecieć.

## Wgranie do gry

1. Na PC: `python tools/bplist.py "Space Hydro Minner" "Large BP Station"`. Lista z planem budowy jest w schowku.
2. Na stacji: PB -> Custom Data, skasuj starą treść, wklej listę, OK.
3. Na PC: `python tools/pbmin.py src/WelderDroneBase/Program.cs`, wklej skrypt do tego PB, Recompile.

Najpierw lista, potem skrypt: skrypt czyta listę tylko przy starcie i Recompile. PB musi być na tym samym gridzie co projektor. Nic nie wpisujesz w nazwy bloków.

Na starcie skrypt sam włącza `Keep Projection`, antenę stacji (2 km), beacon stacji, jeśli jest (1 km), i ustawia baterie stacji na Auto.

Na budowanym statku wyłącza od razu po postawieniu podwozie i płyty magnetyczne (razem z `AutoLock`), connectory, silniki, spawarki, szlifierki i wiertła: podwozie złapałoby drona, a dysza by go przypaliła. Po budowie wpisz w PB komendę `wlacz`: wracają do poprzedniego stanu i skrypt już ich nie rusza. `wylacz` włącza pilnowanie z powrotem. Connectora, w którym coś stoi, skrypt nie wyłącza.

## Panel

| Napis | Znaczenie |
|---|---|
| `lista wczytana, postaw pierwszy blok` | na pustej budowie nie da się sprawdzić, czy pozycje się zgadzają |
| `LISTA OK` | liczba brakujących bloków jest taka sama jak w projektorze |
| `LISTA NIE PASUJE, nie buduj` | inna. Zrób listę od nowa z tego blueprintu, który jest w projektorze |
| `Niedospawane` | bloki z terminalem, które stoją, ale nie są skończone. **Pancerza i przenośników to nie obejmuje**, gra nie mówi skryptowi, czy są dospawane |
| `INNY BLOK W TYM MIEJSCU` | trzeba go zeszlifować |
| `BEZ DOJSCIA DLA DRONA` | obok nie ma miejsca na drona, zespawaj ręcznie |
| `Wylaczone na czas budowy` | ile bloków statku skrypt wyłączył. Włącza je komenda `wlacz` |

`Do postawienia teraz: 4 (projektor: 4)`: obie liczby powinny być takie same.

Buduje jeden dron naraz, ten, który pierwszy poprosi. Następny przejmuje budowę, gdy tamten milczy 60 s.

`Dron: spawa ...` / `leci` / `nie melduje pracy`: ostatni meldunek drona. Komenda `reset` w PB kasuje zapamiętane niedospawane i nieudane bloki.

## Kolejność budowy

Statek rośnie od długiej osi na zewnątrz: najpierw rdzeń, potem kolejne warstwy, a w każdej bloki bliżej stacji. Pancerz, który gra stawia sama obok spawanego bloku, trafia wtedy za drona, a nie przed niego.

- **Gdzie projektor:** ustaw go tak, żeby statek stykał się ze stacją blisko osi: jej końcem albo brzuchem, pod rdzeniem, byle nie skrzydłem. `bplist.py` wypisuje, przez które bloki oś idzie. Oś to najdłuższy wymiar statku. Gdy inny jest krótszy najwyżej o jedną komórkę, spośród nich wygrywa ten, wzdłuż którego patrzy pilot.
- **Strażnik dojścia:** dla każdego nieskończonego bloku skrypt pamięta wolną drogę. Zanim odda dronowi następny blok, sprawdza, czy ten blok i wszystko, co spawarka postawi obok, nie odetnie innych. Jeśli odetnie, bierze inną stronę albo inny blok (porównuje do 25), a w ostateczności ten, który odcina najmniej.
- **Droga** ma 3 komórki szerokości. Dron wchodzi też w dziurę głęboką na jeden blok, a przy ścianie wystarczą mu 2 komórki: trzyma się wtedy 0,8 m dalej od niej, tak samo jak przy naprawach.
- **Części dla sąsiadów:** dron zabiera też części do niedokończonych bloków obok. Bez tego spawarka oddawała im to, co przywiózł dla właściwego bloku, i latał po to samo w kółko.

`bplist.py` liczy plan z blueprintu stacji. Bez niego (albo gdy statek się tam nie mieści) skrypt układa kolejność sam, też od osi; w symulatorze wychodzi tak samo dobrze. Stara lista, sprzed tej zmiany, też działa, ale bez osi i wymiarów modeli. Zrób nową.

## Z której strony

`bplist.py` czyta z plików gry mocowania i modele wszystkich etapów budowy i zapisuje w liście, z której strony blok spawać i jak głęboko wjechać.

| Blok | Strona |
|---|---|
| kamera | tylko od strony, w którą patrzy (`LargeCameraTopMounted`: od góry), 1,5 m w głąb |
| wieżyczki 3x3 | tylko z góry, środkiem, do 0,8 m od budowanego modelu |
| silnik | najchętniej od dyszy, bo ta strona i tak musi być odsłonięta. Przy dużej dyszy nie środkiem, tylko bokiem otworu |
| connector, spawarka, szlifierka | najchętniej od przodu |
| podwozie, płyta magnetyczna, lampa, czujnik | najchętniej od strony przeciwnej do mocowania |
| wiertło | nigdy od głowicy |
| płaskie panele, kratki, okna, półbloki | od strony, przy której leży model. Od pustej tylko w ostateczności |

Zostaw wolne miejsce przed kamerami i nad wieżyczkami. Kamery, do których nie da się dolecieć nawet na pustej budowie, `bplist.py` wypisze jako `zespawaj je recznie`.

## Stan

**W grze** ta kolejność jeszcze nie była sprawdzona. Poprzednia wersja budowała w grze, razem z tym samym dronem.

W symulatorze, z pancerzem stawiającym się samoczynnie obok spawanego bloku (bloki, które zostają do zrobienia ręcznie):

| Statek | Poprzednia wersja | Teraz |
|---|---|---|
| LargeFighterMK1 (619 bloków) | 124-172 | 27-82 |
| Fite Brite Drone (256 bloków) | 29-48 | 8-28 |

To model ostrzejszy niż gra, licz się raczej z proporcją niż z samymi liczbami. W symulatorze lotu Minner (172 bloki) powstaje cały albo zostaje 1 blok.

## Obciążenie serwera

Serwer może uszkodzić blok programowalny, który liczy za długo ("Your PB ... has overheated due to excessive usage"). Stacja pilnuje tego sama.

- **Limit:** `CpuTick`, domyślnie 0,05 ms na tick gry (średnia z ok. 3 s, 60 ticków to sekunda). Powyżej skrypt pracuje rzadziej.
- **Zmiana:** linia `CpuTick=0.03` w Custom Data tego PB nad listą bloków, potem Recompile. `CpuTick=0` wyłącza limit.
- **Odczyt:** ostatnia linia panelu PB, np. `CPU 0.021 ms na tick, limit 0.05, najdluzszy cykl 1.2 ms`.
- **Co widzi serwer:** wpisz na czacie `!pblimiter status`. Komenda działa, jeśli serwer używa wtyczki HaE PBLimiter (jej komunikat jest identyczny). Jej fabryczny próg to 0,5 ms na tick, dla każdego bloku albo dla wszystkich bloków gracza razem. Progu tego serwera nie znamy.
- **Powyżej limitu** stacja odpowiada dronowi rzadziej, ale co najmniej raz na sekundę. Budowa trwa wtedy trochę dłużej.

Gdy dron nie spawa od 90 s, stacja zwalnia z 6 uruchomień na sekundę do jednego na ok. 1,7 s. Statek z 600 blokami sprawdza w ok. 2 s, a wybór następnego bloku trwa zwykle 3-5 s. Jedno uruchomienie zużywa najwyżej ok. 20 000 z 50 000 instrukcji. Wraca do pełnego tempa, gdy dron zacznie spawać. Zmiany postawione ręcznie zauważa wtedy po ok. 30-60 s.
