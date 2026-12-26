# OrbitDrone - projekt (2026-12-26)

Zatwierdzone przez Pawła: strażnik bazy, głowica jako samozniszczenie, port nadawany radiem ze statku matki.

- **Cel:** skrypt dla drona `OneDirectionThrustDrone_1` (ciąg tylko w jedną stronę) i drugi skrypt dla statku matki.
- **Dron (blueprint z 13:06):** mały grid, ok. 4 t, 2 małe silniki jonowe w tę samą stronę (7,2 m/s2), 1 żyroskop, 2 baterie, connector z tyłu między dyszami, 2 gatlingi na 2 rotorach z 2 CTC (jedna oś), głowica, antena, Remote Control, czujnik, 3 kamery, blok Defensive AI.
- **Skrypty:** `src/OrbitDrone` (dron), `src/OrbitDroneBase` (statek matka). Kanał radiowy `PaoloOrbitDrone`.
- **Ograniczenia:** C# 6, dron w locie liczy co tick (Update1), w porcie co 100 ticków.

## Jak lata

- Żyroskop obraca drona, silniki pchają tam, gdzie patrzy dziób. Hamowanie = obrót i ciąg w przeciwną stronę. Dampenery są wyłączone.
- Ciąg najwyżej 90%, bo baterie dają tyle mocy, ile biorą silniki.
- Kadłub statku matki omija po kuli (środek i promień przychodzą radiem).

## Przebieg akcji

1. `W PORCIE`: ładuje baterie (po jednej naraz), CTC wypatrują wroga do 600 m.
2. Start: komenda `attack` albo wróg w zasięgu przy baterii od 80%. Wyjazd 25 m na wprost z portu.
3. `WALKA`: orbita ok. 450 m z losową zmianą promienia, prędkości i płaszczyzny. Dron obraca się wokół osi tak, żeby cel leżał w płaszczyźnie rotorów; celują i strzelają CTC.
4. Powrót: bateria 25%, brak amunicji, uszkodzony silnik, brak działek, 2 km od portu, 20 s bez sygnału portu, brak celu przez 60 s.
5. `DOKUJE`: tyłem, od punktu 60 m przed portem. Ostatni metr bez ciągu, kontakt przy 0,3 m/s. Nieudane podejście = odjazd na 25 m i od nowa.

## Samozniszczenie

- Powody: zniszczony żyroskop, oba silniki, connector albo Remote Control; prąd nie starczy na powrót; ponad 3 km od portu; komenda `boom`.
- **Czuwak:** w locie głowica stale odlicza 30 s, a skrypt co sekundę cofa licznik. Gdy skrypt albo prąd padnie, dron wybucha sam.
- **Bezpieczniki:** w porcie głowica rozbrojona. Bliżej niż 55 m od portu albo gdy czujnik widzi własny lub sojuszniczy grid albo gracza (50 m), dron nie wybucha: gasi silniki, zgłasza awarię i wybucha dopiero, gdy oddryfuje. `safe` wyłącza samozniszczenie.
- Bez znanego portu wybucha tylko na `boom`. Limit 3 km liczy się tylko przy świeżym sygnale portu.
- Po 60 s bez sygnału skrypt przestaje przesuwać port z ostatnią prędkością i traktuje go jako stojący.
- Blokady wymagają działającego PB: gdy PB padnie w locie, licznik biegnie do końca.

## Rekompilacja

Przy każdej rekompilacji skrypt ustawia: czujnik (50 m, swoi i sojusznicy, gracze i statki, bez subgridów), głowicę (rozbrojona, 30 s), antenę (włączona, co najmniej 3,5 km), CTC (małe i duże gridy, postacie, bez neutralnych, odchylenie 1,5°). Rekompilacja w locie kończy się powrotem do portu.

## Statek matka

Nadaje co 10 ticków (gdy dron leci) pozycję i kierunek portu, prędkość liniową i kątową, kulę kadłuba. Przekazuje komendy i pokazuje stan drona na LCD z `[DronLCD]`. Port: jedyny mały connector albo ten z `[Dron]` w nazwie.

## Sprawdzone w plikach gry

- `DetonationTime` głowicy można nadpisywać w trakcie odliczania.
- Magnes connectora próbuje złapać co 0,67 s.
- CTC z zablokowanym rotorem wpisuje cel na czarną listę, więc w porcie rotory mają prędkość 0, a nie blokadę.
- Znak override żyroskopu (`AttitudeSign = -1`) jest potwierdzony w grze przez HydroMinera.

## Poza zakresem

- Kamery i blok Defensive AI: skrypt ich nie używa. Defensive AI podaje tylko identyfikator wroga, bez pozycji.
- Kilka dronów na jednym statku (wspólny kanał = wspólne komendy i jeden port).

## Stan

- Symulator (fizyka 6DoF, oba skrypty z prawdziwych DLL): 31 przebiegów bez błędu - dokowanie do stojącego i lecącego statku, pełna akcja, mała bateria, utrata żyroskopu, silnika, PB i radia, kopnięcie przy porcie.
- W grze (2026-12-26): `dock` z drona zbudowanego w kosmosie zadokował prawidłowo; `attack` bez wroga - start, powrót i dokowanie działają. Walka, ładowanie i `boom` jeszcze niesprawdzone. Lista testów: `src/OrbitDrone/README.md`.
