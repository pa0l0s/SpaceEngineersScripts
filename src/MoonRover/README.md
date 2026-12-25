# MoonRover

Skrypt PB dla łazików `Moon Rover 1` i `Moon Rover V2`: rysuje 4 ekrany kokpitu i sam włącza / wyłącza generator O2/H2 oraz silnik wodorowy. Zasady jak w [SunChaser](../SunChaser/README.md), dopasowane do łazika.

## Wgranie do gry

1. `python tools/pbmin.py src/MoonRover/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.

Bloków nie trzeba nazywać ani grupować. Po przebudowie skrypt sam znajdzie nowe bloki w ciągu minuty (od razu: argument `refresh`).

## Ekrany

| Ekran kokpitu | Co pokazuje |
|---|---|
| lewy - ENERGIA | bateria (%, bilans, czas do pełna / do zera), słońce, silnik H2, pobór |
| środek - JAZDA | prędkość, przechył na bok i nachylenie (żółte od 25°, czerwone od 35°), koła, ładunek |
| prawy - GAZ | generator i dlaczego działa lub nie, O2, H2, lód; obok lodu ikona silnika H2 (świeci na zielono = pracuje, czerwona = brak H2) i na ile minut pełnej mocy starczy H2 i lodu |
| klawiatura - SŁOŃCE | kompas z góry (trójkąt = dziób łazika), strzałka i kąt skrętu, wysokość słońca nad horyzontem |

Moc silnika widać na ekranie ENERGIA, a powód, dla którego pracuje lub stoi, w panelu PB (Echo).

Numery ekranów: `ScrDrive`, `ScrEnergy`, `ScrGas`, `ScrSun` w CONFIG; `-1` zostawia ekran w spokoju.

## Kierunek słońca

Dach + panel na lewym i prawym boku (`Moon Rover V2`):

- Na postoju skrypt zna wysokość i bok słońca, ale nie wie, czy jest z przodu, czy z tyłu. Pokazuje wtedy dwa słońca, żółte `?` i napis `skrec`.
- Po pierwszym skręcie (w symulacji 35°) zostaje jedno słońce, a potem skrypt pilnuje go także na postoju. Błąd w symulacji zwykle do 7°.
- Boki lekko zasłonięte (20% mniej mocy) dają błąd do ok. 30°, ale strona dalej się zgadza.

Sam panel na dachu mierzy tylko kąt między sobą a słońcem:

- Wysokość słońca jest od razu (na pochyłości przybliżona).
- Stronę skrypt wylicza z przechyłów łazika podczas jazdy po nierównym terenie (w symulacji: ok. 1 min przy pochyłościach 8-15°, ok. 5 min przy 4°, błąd zwykle do 10°). Do tego czasu, a na płaskim stale, widać `?`.
- Szara ikona = kierunek sprzed ponad minuty albo cień / noc. Po 10 minutach bez nowego pomiaru wraca `?`.

Z jednym panelem więcej, z przodu albo z tyłu, strona jest znana od razu, bez skręcania: oświetlony panel jest po stronie słońca, ciemny po przeciwnej. Panele montuj przodem na zewnątrz, tak by nic ich nie zasłaniało: zasłonięty panel wygląda dla skryptu jak ciemny. Skrypt sam je znajdzie.

Słońce tuż nad horyzontem, po stronie bez panelu, nie oświetla żadnego panelu: ekran pokazuje wtedy `CIEN / NOC`, dopóki łazik nie skręci bokiem do słońca.

## Generator O2/H2

- Włącza się, gdy O2 albo H2 spadnie poniżej 30%, wyłącza, gdy oba mają 98%.
- Gdy lodu jest mniej niż `IceReserveKg` (300 kg), pracuje tylko dla tlenu. Wyjątek: bateria poniżej 10% (aż wróci do 15%).
- Argument `gen` przełącza go ręcznie (np. dolewka przed wyjazdem); potem wracają zwykłe progi.

## Silnik wodorowy

- Włącza się, gdy bateria spadnie poniżej 30% i słońce nie pokrywa poboru.
- Wyłącza się przy 60% albo gdy panele dają ponad 110% poboru przez 60 s, np. ponad 110 kW przy poborze 100 kW (krótki postój go nie gasi).
- Argument `h2` włącza go ręcznie do 60%; drugie `h2` wraca do trybu auto.
- Silnik włączony w chwili startu skryptu (restart PB, Recompile) pracuje dalej do 60%. Jeśli tego nie chcesz, wyłącz go przed wgraniem.
- To rezerwa, nie główne źródło: na pełnej mocy pali ok. 50 L H2/s, czyli 2,5 kg lodu/s. Pełny zbiornik to 5 minut.

Generator lub silnik z `Ignore` w nazwie jest pomijany: skrypt go nie przełącza i nie liczy do minut zapasu, ale ikona pokazuje, czy coś naprawdę pracuje. Ręczne przełączenie w panelu skrypt cofa w ciągu sekundy.

## Inne automaty na łaziku

- **Event Controller H2 on / off** z blueprintu przełączają ten sam generator (6% / 97% H2). Skrypt ma pierwszeństwo, więc można je usunąć.
- **RoverHUD** pisze po tych samych ekranach. Jeśli ma działać obok (strojenie kół), ustaw w jego CustomData `Screen0`-`Screen3` na `off` i wgraj MoonRover do drugiego PB.
