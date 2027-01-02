# ShipReport

Podsumowanie statku w budowie: odpalasz na nim skrypt, a on liczy, co statek potrafi. Raport jest na dużym ekranie bloku programowalnego i w konsoli (opis bloku po prawej w terminalu). Skrypt tylko czyta: nie zmienia żadnego innego bloku.

**W grze jeszcze nie sprawdzony.** Przechodzi build, kompilator gry i testy na atrapach bloków (`tests/ShipReportSim`).

## Wgranie

1. `python tools/pbmin.py src/ShipReport/Program.cs` kopiuje skrypt do schowka.
2. Wklej do bloku programowalnego na statku i kliknij Recompile. Raport policzy się sam.
3. Po zmianach na statku kliknij Run.

## Argumenty

- pusty: policz od nowa;
- numer, np. `3`: zatrzymaj tę stronę na ekranie, także po ponownym Run;
- `auto`: strony znowu zmieniają się same (co ok. 8 s).

W konsoli raport jest zawsze w całości.

## Co liczy

- **Masa i przyspieszenie** w 6 kierunkach: pusty, teraz, pełny. Pełny = kontenery zasypane rudą. Przód wyznacza główny kokpit.
- **Hamowanie** z pełnej prędkości i **udźwig** na Ziemi, Marsie i Księżycu.
- **Prąd:** czy starczy na wszystkie włączone bloki, z ciągiem do przodu i z ciągiem w 3 osiach naraz. `OK z bat.` = tylko razem z (pełnymi) bateriami i na tyle czasu.
- **Uran:** kg na godzinę i na 30 minut: na postoju (tyle samo zużywa lot na samym H2), z ciągiem do przodu i przy reaktorach na 100%. Czas dla uranu na pokładzie i dla założonej ilości.
- **Wodór:** czas ciągu na pełnych zbiornikach, delta-v, liczba rozpędzeń i wyhamowań, ile da lód na pokładzie.
- **Cargo, skok, broń, amunicja, ogień ciągły railgunów**, a na końcu lista braków.
- **Zapas na 30 minut lotu i ognia:** ile trzeba uranu, wodoru (i lodu) oraz magazynków do każdej broni, ile jest i ile brakuje. Najgorszy przypadek: ciąg do przodu bez przerwy, wszystkie działa strzelają, wszystkie włączone bloki biorą maksimum.

## Ustawienia

W Custom Data bloku programowalnego (skrypt sam je tam wpisuje, gdy jest puste):

| Linia | Znaczenie |
|---|---|
| `Uran=100` | zakładana ilość uranu w kg |
| `Minuty=30` | długość długiego lotu i ognia, także w zapasie |
| `Ciag=100` | przez ile % tego czasu silniki pchają do przodu (tylko w zapasie); przy pełnej prędkości w kosmosie nie muszą |
| `Predkosc=100` | maksymalna prędkość na serwerze, m/s |
| `Gestosc=2.7` | kg w litrze ładunku, 2.7 = ruda |
| `Masa=0` | masa pustego statku w tonach; potrzebna tylko, gdy statek jest częścią stacji, bo gra podaje wtedy 0 |

## Ograniczenia

- Skrypt widzi tylko postawione bloki. Z projekcji pokazuje liczbę brakujących bloków, nic więcej. Niedospawane silniki i reaktory liczy jak gotowe, ale masa jest taka, jaka jest teraz.
- Zadokowany statek może mieć w masie to, co jest do niego doczepione. Najlepiej liczyć po oddokowaniu.
- Obrażenia, szybkostrzelność, kondensatory railgunów i zasięg napędów skoku to tabelka z plików gry: API ich nie podaje. Przy modach będą inne. Obrażenia to porównanie broni między sobą, nie czas zniszczenia celu: pancerz i celność nie są liczone.
- Odstęp strzałów "bez baterii" to szacunek: zakłada, że brak prądu rozkłada się po równo.
- Panele słoneczne i turbiny liczą się tak, jak pracują w tej chwili.
