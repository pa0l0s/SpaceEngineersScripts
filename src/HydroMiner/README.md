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
2. Statek się prostuje i schodzi 2 m/s. Od 5 m nad gruntem wierci: najwyżej 0,3 m/s z obrotem 0,6 rad/s. Obrót jest potrzebny, bo między 5 wiertłami w układzie X zostają słupki skały. Bez obrotu statek nie schodzi.
3. Kończy, gdy ciąg spadnie do 1,25 ciężaru, ładownie będą pełne w 95%, H2 dojdzie do rezerwy, szyb ma 100 m, statek utknie 3 razy, zepsuje się wiertło albo zjedzie z osi szybu.
4. Wyjeżdża 15 m ponad punkt startu i czeka 60 s na Ciebie. Potem ląduje 15 m obok szybu i wyłącza silniki, żeby nie palić H2. Klawisz ruchu włącza je z powrotem.

Rezerwa H2 = wyjazd + 90 s zawisu przy obecnej masie, razy 1,3, plus 15% zbiornika, nie mniej niż 25%. Na ekranie PALIWO to biała kreska.

**Wyrzucanie kamienia** (`kamien`): gdy statek jest pełny, a kamień to co najmniej 20% ładunku, po wyjeździe odsuwa się 15 m dziobem od dziury i wyrzuca konektorem sam kamień. Konektor otwiera się tylko wtedy, gdy nie ma w nim nic innego. Potem wraca kopać, jeśli wystarczy H2. Wyłączenie `kamien` w trakcie od razu przerywa wyrzucanie.

`kop` nie ruszy, gdy któreś wiertło jest uszkodzone, zbiornik H2 jest na Stockpile lub wyłączony albo konektor jest podłączony. Komunikat powie, co przeszkadza. Startując z ziemi, skrypt najpierw przez sekundę włącza silniki.

Komunikat "ZAKLINOWANY W SZYBIE" (stery są już twoje) albo "NIE MOGE ODLECIEC ZNAD SZYBU" = skrypt sam sobie nie radzi, przejmij stery. Ruch klawiszem w trakcie włączania silników anuluje `kop`.

## Port i rozładunek

**Pierwszy raz:** wgraj skrypt, gdy koparka jest odłączona (musi poznać własną masę), podleć ręcznie, podłącz przedni konektor i daj `port`. Punktem odniesienia jest sam konektor tamtego statku - dokładniejszy niż beacon, a widać go tylko w czasie połączenia.

- **Dopóki skrypt działa**, zna bieżące położenie portu, także gdy tamten statek się przestawi.
- **Po wczytaniu świata lub wklejeniu skryptu** zostaje zapisane miejsce. Przednia kamera sprawdza wtedy z 40 m, czy stoi tam ten sam statek (port przesunięty najwyżej o 0,3 m). Gdy nie, koparka ląduje i prosi o ręczne podłączenie i `port`.

Lot: 100 m nad wyższym z dwóch miejsc (start, port), do 30 m/s, zejście 40 m za portem, wejście 0,5 m/s, do 3 prób. Gdy przednia kamera zobaczy coś obcego przed portem, koparka się wycofuje. Ostatnich 5 m przed portem kamera już nie widzi. Gór po drodze **nie omija**. Tamten statek musi stać.

Podpięta koparka niesie własny ciężar silnikami, żeby nie przewrócić statku, na którym wisi. Przenosi rudę i sztabki do jego kontenerów, tankuje do 99%, odłącza się, cofa 40 m i ląduje. Lód w generatorach zostaje. Ładunek oddaje tylko zapisanemu portowi, a odłącza się dopiero, gdy ma własne H2 na odwrót i lądowanie oraz sprawne silniki boczne. Gdy port nie daje H2, a własnego jest za mało, zostaje podpięta: dolej H2 i daj jeszcze raz `rozladuj`. Odlatuje wcześniej, gdy nie dostaje H2 i ma go poniżej 25% albo gdy bateria spadnie do 25%.

Z zapisanym portem po każdym kopaniu leci rozładować się sama (`AutoUnload = false` to wyłącza), a rezerwa H2 obejmuje też ten lot, więc kopie krócej.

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

## Do sprawdzenia w grze

- Czy przednia kamera koparki (2 bloki nad konektorem) nie zahacza o wieżyczki z tyłu Chasera.
- Czy pozycja portu jest żywa po odłączeniu: daj `port`, `odlacz`, przestaw Chasera, `rozladuj`.
- LargeSunChaser bez pilota po podłączeniu przestawia baterie na ładowanie i może brać prąd z koparki.

- Czy szyb wiercony z obrotem jest dość szeroki. Gdy statek ociera, zmniejsz `DigPerRad`.
- Kierunek żyroskopów: gdy po `kop` statek się przewraca zamiast prostować, daj `stop` i zmień `AttitudeSign` na 1.
- Jak szybko przybywa ładunku. Gdy po końcu kopania udźwig jest poniżej x1,15, zwiększ `MinLiftRatio`.
