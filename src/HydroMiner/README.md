# HydroMiner

Skrypt PB dla koparki `HydroMinerS`: sam wierci pionowy szyb, w który statek wlatuje, i wyjeżdża, zanim ładunek będzie za ciężki albo zabraknie H2. Do tego asysta i ekrany z ikonkami. Projekt: `docs/superpowers/specs/2026-12-25-hydro-miner-design.md`.

Umie też sam odwieźć ładunek na zapamiętany konektor innego statku (np. LargeSunChaser), wyładować i zatankować H2. Bez radia i bez zmian w skrypcie tamtego statku.

## Wgranie do gry

1. `python tools/pbmin.py src/HydroMiner/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.
3. Przypisz argumenty do paska: PB -> Run z argumentem `kop`, `asyst`, `kamien`, `port`, `rozladuj`, `odlacz`, `stop`.

## Argumenty

| Argument | Co robi |
|---|---|
| `kop` | Schodzi i wierci szyb w tym miejscu |
| `asyst` | Sterujesz sam; po puszczeniu myszy i Q/E statek wraca do pionu. Ponownie = wyłącza |
| `kamien` | Przełącza: zabieram kamień (domyślnie) / wyrzucam. Wybór jest zapamiętany |
| `port` | Zapamiętuje konektor, do którego jesteś teraz podpięty |
| `rozladuj` | Leci na zapamiętany port, podłącza się, wyładowuje i tankuje. Podpięty: wyładowuje od razu |
| `odlacz` | Odłącza się od portu, cofa 40 m i oddaje stery |
| `stop` | Wiertła wyłączone, stery oddane, dampenery włączone |
| `refresh` | Szuka bloków od nowa i ustawia je. Użyj po każdej przebudowie |

W trybach automatycznych każdy klawisz ruchu i Q/E działa jak `stop`. Mysz nie przerywa.

## Kopanie

1. Ustaw się nad rudą, najlepiej do 30 m nad ziemią, i daj `kop`.
2. Statek się prostuje i schodzi 2 m/s. Od 5 m nad gruntem wierci: najwyżej 0,2 m/s z obrotem 0,4 rad/s. Obrót jest potrzebny, bo między 5 wiertłami w układzie X zostają słupki skały. Bez obrotu statek nie schodzi.
3. Kończy, gdy ciąg spadnie do 1,25 ciężaru, ładownie będą pełne w 95%, H2 dojdzie do rezerwy, szyb ma 100 m, statek utknie 3 razy, zepsuje się wiertło albo zjedzie z osi szybu.
4. Wyjeżdża 15 m ponad punkt startu i czeka 60 s na Ciebie. Potem ląduje 15 m obok szybu i wyłącza silniki, żeby nie palić H2. Klawisz ruchu włącza je z powrotem. Przez 10 s po wyłączeniu silników skrypt pilnuje przechyłu. Powyżej 10° (`TipMax`) teren jest nierówny: statek włącza silniki, prostuje się, wstaje i ląduje ok. 12 m dalej. Po 4 nieudanych próbach, przy małym H2, bez silnika bocznego albo z udźwigiem poniżej 1,1 ciężaru stoi prosto z włączonymi silnikami i czeka na Ciebie. To pali H2.

Rezerwa H2 = wyjazd + 90 s zawisu przy obecnej masie, razy 1,3, plus 15% zbiornika, nie mniej niż 25%. Na ekranie PALIWO to biała kreska.

**H2 z lodu:** wykopany lód trafia z ładowni do generatorów O2/H2, aż będą pełne, a przy kopaniu i locie skrypt włącza generatory, w których jest lód. Rezerwa maleje o H2, które generatory zdążą zrobić w czasie powrotu. Liczy się 80% tej ilości (`IceSure`). Cały lód naraz się nie liczy: duży generator robi najwyżej 500 L/s, a ciężka koparka w zawisie pali ok. 2600 L/s. Rezerwa i tak nie spada poniżej 25% zbiornika. Generatorów z `Ignore` w nazwie skrypt nie rusza.

**Wyrzucanie kamienia** (`kamien`): po wyjeździe z szybu statek odsuwa się 15 m dziobem od dziury i wyrzuca konektorem sam kamień. Konektor otwiera się tylko wtedy, gdy nie ma w nim nic innego. W trakcie wiercenia nic nie wypada. Potem:

- statek był pełny i ubyło co najmniej 20% ładunku: wraca do tego samego szybu, jeśli wystarczy H2;
- w pozostałych przypadkach: leci na port albo ląduje.

Kamień zostaje na pokładzie, gdy jest go mniej niż 5% ładunku (`DumpShare`), brakuje H2 na wyrzucenie i dolot, konektor lub silnik boczny nie działa albo statek jest uszkodzony. Powód widać na ekranie portu.

Poza kopaniem `kamien` wyrzuca kamień od razu tam, gdzie statek stoi lub wisi. Ustaw się dziobem w wolną stronę, z dala od dziury i Chasera. Drugie `kamien` przerywa.

**Kamień, który został na pokładzie** (tryb "precz"): gdy przejmiesz stery albo statek wyląduje z kamieniem, wyrzut rusza sam po ok. 3 s bezruchu, co najmniej 12 m od szybu i 50 m od zapisanego portu. W trakcie lotu nie rusza. Bez zapisanego portu statek wyrzuca po kopaniu także małe ilości. Uszkodzony statek nie wyrzuca.

`kop` nie ruszy, gdy któreś wiertło jest uszkodzone, zbiornik H2 jest na Stockpile lub wyłączony albo konektor jest podłączony. Komunikat powie, co przeszkadza. Startując z ziemi, skrypt najpierw przez sekundę włącza silniki.

Komunikat "ZAKLINOWANY W SZYBIE" (stery są już twoje) albo "NIE MOGE ODLECIEC ZNAD SZYBU" = skrypt sam sobie nie radzi, przejmij stery. Ruch klawiszem w trakcie włączania silników anuluje `kop`.

## Port i rozładunek

**Pierwszy raz:** wgraj skrypt, gdy koparka jest odłączona (musi poznać własną masę), podleć ręcznie, podłącz przedni konektor. Gdy żaden port nie jest jeszcze zapisany, skrypt w ciągu sekundy zapisze ten (`AutoPort = false` to wyłącza). Zapisanego portu sam nie podmienia: żeby go zmienić, podłącz się do innego i daj `port`. Punktem odniesienia jest sam konektor tamtego statku - dokładniejszy niż beacon, a widać go tylko w czasie połączenia.

- **Dopóki skrypt działa**, zna bieżące położenie portu, także gdy tamten statek się przestawi.
- **Po wczytaniu świata lub wklejeniu skryptu** zostaje zapisane miejsce. Przednia kamera sprawdza wtedy z 40 m, czy stoi tam ten sam statek (port przesunięty najwyżej o 0,3 m). Gdy nie, koparka ląduje i prosi o ręczne podłączenie i `port`.

Lot: 100 m nad wyższym z dwóch miejsc (start, port), do 30 m/s, zejście 40 m za portem, wejście 0,5 m/s, do 3 prób. Gdy przednia kamera zobaczy coś obcego przed portem, koparka się wycofuje. Ostatnich 5 m przed portem kamera już nie widzi. Gór po drodze **nie omija**. Tamten statek musi stać.

Podpięta koparka niesie własny ciężar silnikami, żeby nie przewrócić statku, na którym wisi. Przenosi rudę i sztabki do jego kontenerów, tankuje do 99%, odłącza się, cofa 40 m i ląduje. Lód w generatorach zostaje. Ładunek oddaje tylko zapisanemu portowi, a odłącza się dopiero, gdy ma własne H2 na odwrót i lądowanie oraz sprawne silniki boczne. Gdy port nie daje H2, a własnego jest za mało, zostaje podpięta: dolej H2 i daj jeszcze raz `rozladuj`. Odlatuje wcześniej, gdy nie dostaje H2 i ma go poniżej 25% albo gdy bateria spadnie do 25%.

**Amunicja:** po podłączeniu skrypt najpierw napełnia działka koparki z kontenerów tamtego statku, a potem z własnych. Każde działko dostaje swój kaliber, więc w kontenerach Chasera trzymaj odpowiednie magazynki (dla obecnego Gatlinga `NATO_25x184mm`). Działka wykrywa sam po Recompile lub `refresh`, także nowe i innego typu. Działko musi mieć połączenie przenośnikiem z konektorem. Stan widać na ekranie portu. Brak amunicji nie przerywa cyklu. Działka z `Ignore` w nazwie są pomijane.

LargeSunChaser bez pilota, z niepełnymi bateriami, po podłączeniu przestawia je na ładowanie i może brać prąd z koparki.

### Cykl

Z zapisanym portem jedno `kop` uruchamia cały cykl: szyb, rozładunek i tankowanie, powrót, następny szyb. Szyby idą w jednym rzędzie co 12 m, na zmianę po prawej i lewej stronie pierwszego. Rząd jest prostopadły do kierunku, w którym patrzył dziób przy `kop`.

Cykl kończy się, gdy:

- **nie da się rozładować:** port zajęty, przesunięty lub nietrafiony, brak miejsca w kontenerach;
- **w szybie był sam kamień:** mniej niż 100 kg rudy i lodu;
- **statek jest uszkodzony** albo wiertła utknęły w skale;
- **nie ma gdzie kopać:** przed szybem kamera sprawdza grunt pod wiertłami. Miejsce nad bazą lub statkiem pomija, po 5 takich kończy cykl. Kończy też, gdy kamera nie widzi gruntu;
- **po tankowaniu jest poniżej 70% H2**, bateria poniżej 30% albo wykopane jest już 20 szybów;
- **przejmiesz stery** albo dasz `stop`.

**Uszkodzenie** to blok, który od `kop` przestał działać, zniknął albo stracił ponad 5% wytrzymałości (`HurtMin`). Skrypt sprawdza to co sekundę. Pancerz i przenośniki widzi dopiero wtedy, gdy znikną: gra nie podaje skryptom ich wytrzymałości. Przerywa kopanie, wyjeżdża, leci na port, rozładowuje i ląduje. Gdy nie może lecieć na port albo go nie ma, ląduje obok szybu. Na ekranie widać nazwę bloku. Uszkodzone bloki dostają "Show on HUD" (zawsze, nie tylko w kopaniu, już od 1% uszkodzeń), a po naprawie znacznik gaśnie. Znaczników włączonych przez Ciebie skrypt nie gasi. `HurtHud = false` to wyłącza. Nowe `kop` przyjmuje obecny stan statku za punkt wyjścia.

Potem koparka ląduje i pokazuje powód. Zwykłe "mało H2" w szybie cyklu nie kończy, bo port dotankuje. Ręczne `rozladuj` rozładowuje raz i zostaje przy porcie. Wczytanie świata przerywa cykl, a skrypt zapomina, gdzie są stare dziury - nowe `kop` daj z dala od nich.

`AutoCycle = false` w CONFIG wyłącza powrót: jeden szyb, jeden rozładunek. Rozstaw to `ShaftStep`.

Z zapisanym portem po każdym kopaniu leci rozładować się sama (`AutoUnload = false` to wyłącza), a rezerwa H2 obejmuje też ten lot, więc kopie krócej.

## Żyroskopy

Moc żyroskopów idzie za masą statku: ok. 33% na pusto, 100% przy pełnym ładunku. Dotyczy to też ręcznego latania. `GyroByMass = false` w CONFIG to wyłącza (moc zostaje taka, jaka była ostatnio), `GyroMin` to najniższa moc. Żyroskop z `Ignore` w nazwie zostaje bez zmian: dopisz `Ignore`, daj `refresh`, potem ustaw mu moc.

## Ekrany kokpitu

- **Górny środek - stan:** tryb, komunikat, ile ton jeszcze weźmie, ile minut zawisu zostało, głębokość, co robi z kamieniem.
- **Górny lewy - ŁADUNEK:** wykorzystanie udźwigu (x = ciąg do ciężaru), ładownie, 3 najcięższe towary.
- **Górny prawy - LOT:** prędkość, prędkość pionowa, przechył, wysokość.
- **Dolny lewy - PALIWO:** H2 z rezerwą, bateria, lód i generator.
- **Dolny prawy - SZYB:** przekrój z pozycją statku, głębokość, odchyłka od osi, obrót albo powód końca kopania.
- **Klawiatura:** argumenty, aktywne podświetlone.

Kolejność ekranów zmienia `ScreenNo` w CONFIG, `-1` wyłącza ekran.

## Co ustawia na starcie

Antena i beacon (włączone, 5000 m, nazwa statku), kamery, żyroskopy, silniki, generatory i piec włączone, wiertła wyłączone, baterie Auto, zbiornik H2 bez Stockpile, konektor bez wyrzucania i zbierania. Bloki z `Ignore` w nazwie pomija. Całość wyłącza `Setup = false`.

## Sprawdzone w grze

2026-12-25, `HydroMinerS_2`: `asyst`, `kop`, `port` i `rozladuj` działają z ustawieniami domyślnymi.

Jeszcze niepotwierdzone osobno:

- Samoczynny zapis portu przy pierwszym podłączeniu.
- Przerwanie kopania po uszkodzeniu.
- Uzupełnianie amunicji i moc żyroskopów według masy.
- Cykl: powrót i kopanie szybów obok siebie.
- `kamien`: wyrzucanie samego kamienia i powrót do szybu.
- `rozladuj` po przestawieniu Chasera oraz po wczytaniu świata.

Gdy coś się zmieni po przebudowie statku:

- Ociera w szybie: zmniejsz `DigPerRad`.
- Kopie za szybko lub za wolno: `DigSpeed` (schodzenie) i `DigYaw` (obrót).
- Przewraca się zamiast prostować: `stop` i `AttitudeSign` na 1.
- Po kopaniu udźwig poniżej x1,15: zwiększ `MinLiftRatio`.
