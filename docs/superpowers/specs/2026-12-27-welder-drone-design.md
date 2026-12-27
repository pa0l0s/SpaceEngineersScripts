# WelderDrone - projekt (2026-12-27)

Status: zaakceptowany przez Pawła 2026-12-27, uzupełniony po review Codexa (sekcja "Uzupełnienia po review" ma pierwszeństwo przed resztą). Punkty z dopiskiem (P) ustalił Paweł, reszta to propozycje.

## Po co

Dron `IonWelderDrone` sam buduje statek z projekcji (P). Pierwsza budowa: `Space Hydro Minner`, 172 bloki, 203,5 t, 84 tys. litrów komponentów, siatka 5 x 5 x 15 bloków. Komponenty bierze z bazy `PaoloStartShip` (P). Naprawa bazy to osobny, późniejszy etap.

**Sukces:** po komendzie `start` dron kursuje sam, aż projektor pokaże 0 brakujących bloków, a potem zostaje zadokowany.

**Porażka:** dron uderza w bazę albo budowę, dryfuje bez prądu, zostawia niedospawane bloki bez zgłoszenia.

## Ograniczenia

- 3 PB: baza, dron, grid projektora (P: mieszczą się w limicie serwera).
- Grid projektora jest osobny: bateria, projektor, antena, PB (P). Stoi jako stacja. Minner rośnie przyczepiony do niego i na końcu jest odcinany szlifierką.
- Dron zostaje kompaktowy, z 8 małymi bateriami (P).
- C# 6, mała praca na każdy przebieg, wynik mieści się w 100 tys. znaków.

## Co sprawdzono

W publicznym źródle gry (starsze niż obecna wersja, więc do potwierdzenia w teście 2):

- API projektora dla PB nie podaje pozycji brakujących bloków. Podaje `RemainingBlocks`, offset i obrót.
- Pozycja bloku `p` z blueprintu na siatce projektora: `projektor.Position + O * (R * (p - p0)) - O * offset`. `p0` = pozycja pierwszego bloku na liście w blueprincie, `R` = obrót z ustawień projektora (yaw, pitch, roll co 90 stopni), `O` = orientacja bloku projektora.
- `GetCubeBlock` w PB zwraca tylko bloki z terminalem. **Pancerza i przenośników nie zwraca**, więc PB wie, czy taki blok istnieje (`CubeExists`), ale nie wie, czy jest dospawany albo uszkodzony.
- Spawarka stawia nowy blok z projekcji dopiero, gdy w jej zasięgu nie ma niedokończonych bloków, i potrzebuje pierwszego komponentu z przepisu. Komponenty sama ciągnie z kontenera.

W blueprincie drona: 6,2 t; ciąg 28,8 kN przód/tył/boki i 57,6 kN góra/dół; spawarka, kontener i connector są połączone przenośnikami.

## Podejścia

1. **Lista bloków z pliku blueprintu (wybrane przeze mnie).** Dron zna kolejność i potrzebne komponenty. Koszt: przy nowym blueprincie trzeba raz uruchomić narzędzie na PC i wkleić listę.
2. **Przeczesywanie całej objętości projekcji** z włączoną spawarką. Nie wymaga listy, ale dron nie wie, co zabrać, i lata w ciemno koło gotowych bloków.
3. **Ręczny spawacz `Paolo.SpaceWelderL`.** Bez kodu, ale ok. 20 kursów ręcznie. Paweł wybrał drona.

## Części

### 1. `tools/bplist.py` (PC)

Czyta `bp.sbc` i definicje gry. Do schowka daje listę do Custom Data PB projektora: `p0`, typy bloków z przepisami, a dla każdego bloku typ, pozycję, zajęte komórki. Ok. 10 KB dla Minnera. Pomija siatki zapisane wewnątrz projektorów.

### 2. `src/WelderDroneBase` (PB na gridzie projektora)

- Liczy komórki z listy i sprawdza `CubeExists`, po kilkanaście bloków na przebieg.
- **Samokontrola:** liczba brakujących według listy musi zgadzać się z `RemainingBlocks`. Zgodność na pustej budowie niczego nie dowodzi, więc sprawdza ponownie po pierwszym postawionym bloku. Niezgodność = stop i komunikat.
- **Kolejność:** warstwami od projektora na zewnątrz, wzdłuż najdłuższej osi. Dron stoi zawsze po wolnej stronie. Wybiera tylko bloki sąsiadujące z istniejącymi. Odłożone bloki sprawdza ponownie po każdej warstwie i szuka dla nich innej wolnej strony z 6.
- Blok bez wolnego dojścia trafia na listę "do ręcznego spawania", a budowa idzie dalej.
- Wysyła dronowi paczkę następnych bloków: pozycja w świecie, kierunek podejścia, komponenty. Dla bloków z terminalem podaje też, czy są dospawane.

### 3. `src/WelderDrone` (PB na dronie)

Stany: `W PORCIE` -> `LOT` -> `SPAWA` -> `POWROT` -> `DOKUJE`.

- **W porcie:** ładuje baterie i pobiera z bazy komponenty na następne bloki, do 10 t (`MaxCargoKg`) albo pełnego kontenera. Zbędne oddaje. Blok większy niż ładowność robi w kilku kursach.
- **Lot:** 6 osi, silniki sterowane skryptem, żyroskop trzyma kierunek. Do 20 m/s w drodze, 1 m/s przy budowie. Omija kule wokół bazy i budowy.
- **Spawa:** staje przed blokiem, włącza spawarkę. Blok z terminalem jest gotowy, gdy potwierdzi to PB projektora. Pancerz i przenośniki: blok istnieje, a z kontenera ubył cały przepis. Gdy przez 5 s nic nie ubywa, dron próbuje raz z innej strony, potem zgłasza blok.
- **Niedospawane bloki** zapisuje w `Storage`, żeby przeżyły rekompilację i powrót po komponenty.
- **Powrót:** brak komponentów, bateria 35%, uszkodzony silnik, żyroskop lub spawarka, 20 s bez sygnału projektora, koniec budowy.
- Zawsze zostawia prąd na powrót i ciąg na hamowanie z ładunkiem.

### 4. Dodatek do `src/StartShip`

Baza obraca się do słońca, więc dron musi znać bieżące położenie portu. StartShip nadaje pozycję, kierunek i prędkość connectora z `[Dron]` w nazwie, na wzór `OrbitDroneBase.SendPort`. Kanał jest inny niż w OrbitDrone. Na czas dokowania obrót wstrzymuje istniejące `NearControl`. Plik ma niezacommitowane zmiany innej sesji: dopisać dopiero po uzgodnieniu.

## Konfiguracja bloków przez skrypt (P)

Na starcie i przy każdej rekompilacji skrypty ustawiają:

| Blok | Dron | Grid projektora |
|---|---|---|
| Antena | włączona, nadaje, 2 km | włączona, nadaje, 2 km |
| Beacon | włączony, 1 km (dziś 20 km) | tak samo, jeśli jest |
| Spawarka | wyłączona | - |
| Baterie | Auto | Auto |
| Silniki, żyroskop | zdjęte override'y | - |
| Connector | bez wyrzucania | - |

Zasięgi to stałe w sekcji CONFIG: `AntennaRange`, `BeaconRange` (0 = beacon wyłączony). Rekompilacja w locie kończy się powrotem do portu. Antena bazy musi sięgać drona: StartShip ustawia jej co najmniej 2 km.

## Komendy

`start` (buduj), `stop` (stań w miejscu), `dock` (wracaj), `reset` (zapomnij listę zgłoszonych bloków). Ruch pilota przejmuje stery.

## Etapy i testy w grze

1. **Lot i port:** `dock` z 100 m, 5 razy z rzędu bez uderzenia, także z 10 t ładunku.
2. **Lista:** projektor pokazuje `lista OK` po ręcznym postawieniu 3 bloków, w tym jednego większego niż 1x1x1.
3. **Jeden blok, jeden kurs, potem cała budowa.**
4. **Później, osobny projekt:** naprawa PaoloStartShip. Wymaga projektora na bazie. Bloki zniszczone i uszkodzone bloki z terminalem da się wykryć, uszkodzonego pancerza nie.

Przed grą: build z `LangVersion=6`, `pbmin.py` i symulator z makietami, jak przy OrbitDrone.

## Poza zakresem

- Zlecanie produkcji. Zapas robi StartShip. Do Minnera potrzeba 3 Medical Components, a StartShip ma je w `StockList` na 0: zrobić ręcznie. Gdy czegoś brakuje, dron czeka w porcie i podaje nazwę i liczbę.
- Kilka dronów naraz, budowa w grawitacji, budowa na ruchomym gridzie.

## Decyzje zostawione wykonawcy

Format wiadomości, wielkości porcji na przebieg, dokładna odległość spawarki od bloku (stała `WeldDist`, dobrana w teście 3), wygląd komunikatów w Echo.

## Uzupełnienia po review (Codex, 2026-12-27)

**Etap 1 (lot i port)**

- Port nadaje też, czy baza wstrzymała obrót. Dron prosi o wstrzymanie, zanim odepnie connector i zanim wejdzie w korytarz portu, i czeka na potwierdzenie. Samo `NearControl` nie wystarcza: zależy od sensora i wygasa po 120 s.
- Punkt oczekiwania leży na osi portu, poza kulą bazy. Kulę przecina się tylko prostym korytarzem wzdłuż osi portu.
- Utrata sygnału portu w korytarzu: wycofanie do punktu oczekiwania i czekanie, bez zgadywania.
- Utrata jedynego żyroskopu albo wszystkich silników jednej osi: dron nie wraca. Spawarka wyłączona, dampenery hamują, antena woła o odzyskanie. Pojedynczy uszkodzony silnik = powrót.

**Etap 2 (lista)**

- Eksportować obrócone MountPoints. Następny blok wybierać po pasujących mocowaniach, nie po samym sąsiedztwie komórek. Określić blok startowy i miejsce odcięcia od stacji.
- Rozbieżność z `RemainingBlocks` liczy się dopiero po wstrzymaniu spawania i powtórnym pełnym skanie przy stabilnym liczniku.
- Test listy: punkty asymetryczne, sprawdzane pozycja, typ i orientacja, przy niezerowym offsecie i obrocie. Kokpit i dwa wiertła nie wystarczą, bo są symetryczne.
- Wyposażenie stacji ma tag `[Stacja]`. Skrypt ustawia tylko te bloki, bo Minner na tym samym gridzie ma własne anteny, beacon i baterie.
- Obrys liczyć ze wszystkich zajętych komórek.

**Etap 3 (spawanie)**

- `RemainingBlocks` odejmuje już sam szkielet bloku. Koniec budowy = 0 braków, projekcja nadal aktywna (Keep Projection włączone) i wszystkie spawy zamknięte. Gdy zostały bloki zgłoszone: dokowanie z wynikiem "nieukończone" i listą.
- Zużycie liczyć ze wszystkich magazynów drona, także ze spawarki. Po każdym spawaniu skanować cały jej zasięg i sprawdzać `IsFullIntegrity` tam, gdzie PB widzi blok. Niepewny spaw pancerza oznaczać do kontroli.
- StartShip trzyma najwyżej 10 Radio Communication i 50 Power Cell, a antena Minnera potrzebuje 40, bateria 80. Dron bierze więc części partiami, w kolejności przepisu, i odejmuje już dostarczone.
- PB projektora przekazuje przeszkody albo gotową trasę. Korytarz sprawdzać dla całej bryły drona (2,5 x 2,5 x 5,5 m), także przy wycofaniu po postawieniu bloku.

## Ustalenia przed etapem 2 (2026-12-27)

- Stacja Pawła to blueprint `Large BP Station`: 9 bloków, **duża siatka** (Minner też jest na dużej), statyczna. Bateria, panel słoneczny, projektor, PB, antena.
- Offset projektora 0, 5, 2, obrót 0. Policzone wzorem z sekcji "Co sprawdzono": Minner nie nachodzi na stację i trzyma się jej jednym mocowaniem, blok 20 listy (`LargeBlockDrill`) na dolnym bloku pancerza. To blok startowy i miejsce odcięcia. Przy odwrotnym znaku offsetu projekcja wchodziłaby w panel słoneczny.
- Tag `[Stacja]` jest niepotrzebny: blok z terminalem, który nie leży w komórce z listy, należy do stacji.
- `Keep Projection` jest wyłączone, a musi być włączone. Skrypt stacji ustawi je na starcie i przy Recompile.
- `tools/bplist.py` nie eksportuje MountPoints, tylko gotową listę bloków, na których dany blok może wisieć. Mocowanie do stacji skrypt pozna po zajętych komórkach obok i `BuildableBlocksCount`.
- Format listy jest opisany na początku `tools/bplist.py`. Lista Minnera ma ok. 10 tys. znaków.
- Kolejność budowy liczy `bplist.py` z blueprintu stacji (rozbieranie od końca), a nie PB. Samo układanie warstwami zabudowuje 5 bloków Minnera: antenę, jej kontener, dwa skosy i żyroskop. PB trzyma się planu i sam szuka dojścia tylko wtedy, gdy plan nie pasuje do stanu budowy.
- Wysyłanie bloków dronowi przechodzi do etapu 3, razem z odbiorem w dronie.

## Etap 3: ustalenia z plików gry (2026-12-27)

- Kula robocza małej spawarki: promień 1,3 m, środek 0,17 m w głębi końcówki. Przy odstępie 0,5 m (`WeldGap`) sięga ok. 0,6 m w głąb bloku i o 5 cm za jego krawędź, więc dotyka też sąsiadów wystających ponad niego.
- Nowe bloki stawia dopiero, gdy w kuli nie ma nic, co da się spawać dalej. Stawia wtedy wszystkie możliwe naraz. Bloku nie postawi tam, gdzie stoi dron.
- Komponenty ciągnie z kontenera sama i przekłada do bloku od razu wszystkie, które mu brakują. Brak ubytku przez `WeldSettle` = pancerz gotowy.
- `IMySlimBlock.GetMissingComponents` działa dla bloków z terminalem, więc stacja podaje dronowi dokładny brak przy kolejnym kursie.
- Radio: stacja nadaje `<kanał>.job` (macierz siatki i tekst, opis przy `Send()`), dron odpowiada `<kanał>.weld` (blok, co, numer meldunku).
- Stan niedospawanego pancerza i nieudanych stron pamięta stacja, nie dron.
- Stojący dron nie rusza przy słabym ciągu. Z dziennika z gry (10,8 t): 1-4% ciągu (do 0,1 m/s2) go nie rusza, 7% (0,19 m/s2) rusza. Mechanizm w fizyce gry nieustalony. `Drive()` daje więc stojącemu dronowi krótkie pchnięcia 0,3 m/s2 (`Kick`).
- Gra usypia wolny statek, gdy nadpisanie żyroskopów jest poniżej 0,0001 rad/s, a siłę silników dodaje tylko obudzonym (kod gry). `Aim()` nie zadaje więc żyroskopom zera. Samo to nie usunęło postoju w grze.
- Duża kamera ma 0,17 m grubości i 0,5 m szerokości i stoi przy tylnej ścianie komórki: od przodu 2,3 m pustki. Stacja wysyła dla niej stronę z listy (przód bloku) i `;1`, dron po postawieniu bloku wsuwa spawarkę o `DeepIn`.
- Po Recompile dron wycofuje się "ogonem" tylko wtedy, gdy był przy bloku. W przelocie między blokami (+200 w Storage) staje i czeka na sygnał stacji, bo ogon może celować w statek.
- Wiertło podchodzone od przodu nie dało się dokończyć w grze (34 s i zmiana strony). Głowica to osobna część, gotowy model kończy się 2,45 m przed końcem komórek. Stacja pomija tę stronę.
- Pomiar z gry: wiertło (30 s w pliku gry) spawa się 5-6 s, kontener (15 s) 4 s. Zwykły blok pancerza (8 s) powinien więc zająć ok. 1,5 s.
- Środek bloku bez `Center` w pliku gry to `(Size-1)/2` (MyCubeBlockDefinition.Init), dla dwóch komórek pierwsza z nich. Lista brała drugą i stacja uznała generator O2/H2 za inny blok. Stacja porównuje teraz `Min` i `Max` bloku, nie `Position`.
- Na życzenie Pawła: dron pokazuje stan przez Interior Light (zielone praca, żółte czeka, czerwone potrzebna pomoc, niebieskie port) i zleca brakujące komponenty montowni bazy.
