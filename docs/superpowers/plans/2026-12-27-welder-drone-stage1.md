# WelderDrone etap 1: lot i dokowanie - plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans. Paweł kazał zacząć od razu, wykonanie w tej samej sesji.

**Cel:** dron `IonWelderDrone` na komendę odlatuje z portu bazy, wisi obok i sam wraca do portu.

**Architektura:** `src/WelderDrone` steruje 6 osiami przez override silników i żyroskopu, wszystko względem portu z radia. StartShip nadaje port i na prośbę drona wstrzymuje obrót.

**Spec:** `docs/superpowers/specs/2026-12-27-welder-drone-design.md`

## Ograniczenia

- C# 6, API `Sandbox.ModAPI.Ingame`, `static readonly bool` dla przełączników, Update10 w locie, Update100 w porcie.
- Antena 2 km, beacon 1 km, ustawiane przy starcie i rekompilacji. Do 20 m/s w drodze.
- Nie commitować bez polecenia Pawła. `src/StartShip` zmieniać dopiero po zgodzie sesji, która ma tam otwarte zmiany.

## Interfejs radiowy (kanał `PaoloWelder`)

- `PaoloWelder.port`, baza -> dron: `MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>` = czoło connectora, prędkość, prędkość kątowa, środek i promień kuli bazy, (zgoda, port działa, ID connectora portu, ID podłączonego connectora albo 0, ID PB bazy, zasłonięty odcinek wylotu: X = od, Y = do w metrach od portu, Y < 0 = wolny). ID connectora 0 = port, przed którym stoi dron, zniknął i nie ma innego.
- `PaoloWelder.dron`, dron -> baza: `MyTuple<long, long, long, int>` = ID connectora drona, ID PB jego bazy (0 = nieznana), ID znanego mu portu, 1 = prosi o miejsce + 2 = jest w korytarzu + 4 = stał już na tym porcie. Samo 8 = trzecie pole to jeden z portów, na których dron już stał (po kolei wszystkie). Co 1 s, gdy prosi, inaczej co 4 s.
- Decyzja Pawła z 2026-12-27: bez `[Dron]` w nazwach, baza sama wybiera connector; port, na którym dron stoi, wygrywa; zajęty przez inny statek jest zamieniany na wolny. Przebudowa statku = Recompile, bez cyklicznego szukania bloków.

## Zadania

- [x] **1. Skrypt drona** `src/WelderDrone` (projekt, sln, README). Komendy `wylot`, `dock`, `stop`. Test: build LangVersion=6 bez błędów i nowych ostrzeżeń.
- [x] **2. Symulator** (scratchpad, 6DoF, prawdziwe DLL). Przebiegi: dokowanie pusty i z 10 t; start z każdej strony bazy; baza dryfująca; baza obracająca się, dopóki dron nie poprosi. Wynik: podłączony, kontakt poniżej 0,5 m/s, środek drona nigdy w kuli bazy poza korytarzem portu.
- [x] **3. Awarie w symulatorze:** cisza radiowa w korytarzu, utrata żyroskopu, utrata jednego silnika, rekompilacja w locie, brak potwierdzenia wstrzymania, przejęcie sterów.
- [x] **4. Port w StartShip** po uzgodnieniu: nadawanie i wstrzymanie obrotu. Test: build i symulator na prawdziwym formacie wiadomości.
- [x] **5. pbmin, build skróconej wersji, review.**

## Na co patrzeć w review

- Obca siatka w korytarzu portu: dron nie ma tylnej kamery, więc jej nie widzi.
- Nośność: 10 t zmienia hamowanie prawie trzykrotnie.
- Odpięcie ręczne w porcie, gdy baterie są na Recharge.
- Baza bez prądu: dron w porcie nie może zgasnąć.
- Rekompilacja bazy w trakcie dokowania.
