# StartShip - projekt (2026-12-26)

Zatwierdzony przez Pawła: wariant "z przeżyciem", generator na automacie.

- **Cel:** skrypt podobny do SunChasera dla statku kosmicznego `PaoloStartShip` na nowym serwerze publicznym.
- **Statek:** duży grid, ok. 80 t z ładunkiem, 8 małych silników H2 (2 przód, 2 tył, po 1 w pozostałe strony), 1 żyroskop, 1 bateria 3 MWh, 2 panele (0,32 MW) i farma tlenu w tej samej osi góra/dół, kokpit z 5 ekranami. Bez Remote Control, kamery, anteny i konektora.
- **Zakres:** ustawianie do słońca, droga hamowania, alarmy H2/O2/baterii, generator, HUD.
- **Kabina (dodane po pierwszym teście w grze):** pilot siada - drzwi się zamykają, a po ich domknięciu wentylator napełnia; wstaje - po 2 s odsysa, drzwi zostają zamknięte. Działa tylko na zmianę, nie walczy z ręcznym przełączaniem.
- **Tryb `gora` (dodany na prośbę Pawła):** do słońca zawsze staje góra statku. Wszystkie bloki słoneczne są dwustronne (`TwoSidedPanel`), więc stronę raz potwierdza pilot (`odwroc`), a skrypt dalej ją śledzi.
- **Moc żyroskopu (na prośbę Pawła):** zależy od masy, żeby statek przyspieszał obrót zawsze ok. 0,6 rad/s² (`GyroAccel`). Bezwładność = masa x długość² / 28, policzona z blueprintu. Na 100% mocy było ok. 5 rad/s².
- **Żyroskop sam (na prośbę Pawła):** skrypt włącza wyłączony żyroskop, gdy statek jest wolny albo ktoś steruje, i zdejmuje Override zaznaczony ręcznie. Statek przytrzymany i pusty: wyłączony zostaje (moja decyzja). Blok AI Move steruje bez Override (sprawdzone w Sandbox.Game.dll), więc zdejmowanie nie przerywa ucieczki.
- **Ekrany gazu i farm (na prośbę Pawła):** zamienione miejscami, same ikonki, na ekranie farm także zapas jedzenia.
- **Butle (na prośbę Pawła):** Recompile włącza Auto-Refill w zbiornikach, a butle z kontenerów same trafiają do zbiorników i tam zostają. PB nie odczyta, ile gazu jest w butli.
- **Tryb oszczędny (na prośbę Pawła):** gdy sensor i fotele są puste, światła i inne zbędne bloki stoją, a góra statku idzie do słońca. Rafinerie i assemblery pracują dalej (zmiana z 2026-12-27), dopóki jest energia w bateriach albo uran w reaktorze. Progi 20% / 40% to moja decyzja. Survival kit zawsze działa. Po powrocie skrypt włącza tylko to, co sam wyłączył.
- **Dokowanie koparki (na prośbę Pawła):** gdy sensor widzi mały statek do 20 m, statek się nie obraca. Zaparkowany bez ruchu od 2 min nie wstrzymuje obrotu, bo inaczej panele zostałyby bez słońca (20 m i 2 min to moja decyzja).
- **Ucieczka (na prośbę Pawła):** w trybie oszczędnym skrypt włącza blok AI Move, a blok AI Defensive decyduje o ucieczce. Na czas lotu skrypt oddaje żyroskop. Po powrocie człowieka Move się wyłącza.
- **Ekran survival kitu (pomysł kolegi):** H2, O2, prąd, jedzenie i algi z danych, które skrypt już ma.
- **Zapas komponentów (na prośbę Pawła, uproszczony AutoManagr):** cel liczony z pojemności kontenerów, partie z tego, na co są sztabki, najpierw to, czego brakuje najbardziej. Kolejka gracza ma pierwszeństwo.
- **Wolne ekrany (na prośbę Pawła):** PB, kuchnia, survival kit i pusty kokpit rysują się co 30 s, żeby nie obciążać serwera. Alarm od razu.
- **Opróżnianie (na prośbę Pawła):** produkty rafinerii i assemblerów idą do kontenerów, żeby się nie zapchały.
- **Reaktor (na prośbę Pawła):** zapas mocy, gdy panele nie pokrywają poboru. Próg baterii 40% / 70% to moja decyzja, żeby oszczędzać uran.
- **Poza zakresem:** sterowanie silnikami, własny autopilot, tryb postoju i lista uszkodzeń (ewentualnie po teście w grze). SunChaser bez zmian.
- **Ograniczenia:** C# 6, małe obciążenie serwera (pomiary i ekrany 1x/s), ruch pilota natychmiast zwalnia żyroskop.

## Rozważane warianty

- A: samo słońce + HUD. Najprostszy, bez ostrzeżeń.
- **B: A + hamowanie, alarmy, generator. Wybrany.**
- C: B + postój i uszkodzenia. Najwięcej kodu, odłożony.

## Kierunek słońca

SunChaser liczy go z grawitacji i paneli na ścianach, czego tu nie ma. StartShip mierzy moc w 4 położeniach i liczy kierunek najmniejszymi kwadratami, sprawdzając wszystkie znaki (panele są dwustronne). Pomiar dopiero po 2,5 s bezruchu, bo gra odświeża panel co 1,7 s. Wynik potwierdza pomiarem u celu, a przy podejrzanie małej mocy szuka jeszcze z dwóch innych stron.
