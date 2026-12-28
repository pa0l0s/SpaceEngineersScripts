# WelderDrone: naprawa statków - projekt (2026-12-28)

Status: zaakceptowany przez Pawła 2026-12-28. Punkty z dopiskiem (P) ustalił Paweł, reszta to propozycje.

## Po co

Dron ma sam naprawiać `PaoloStartShip`, a w przyszłości też inne statki, które poproszą o naprawę (P). Gra toczy się na serwerze PvP (P).

**Sukces:** uszkodzony blok z terminalem jest naprawiony bez udziału gracza, a dron sam wraca do przerwanej budowy.

**Porażka:** dron uderza w statek, goni statek w ruchu, zdradza wrogom pozycję bazy albo zapycha się złomem.

**Poza zakresem etapu 1:** zniszczone bloki (potrzebny projektor) i uszkodzony pancerz, który nadal stoi (gra nie podaje jego stanu skryptom).

## Warianty

1. **Moduł `Service` w skrypcie StartShip. Wybrany: baza musi obsłużyć wszystko jednym PB (P).** Ten sam moduł wchodzi do skryptów innych statków.
2. Osobny skrypt w drugim PB na bazie. Odrzucone przez Pawła.
3. Projektor na statku, żeby odbudować zniszczone bloki. Etap 4, w tym samym module.

## Kod w modułach (P)

- Moduł to osobny plik `src/Modules/Service.cs` z częścią klasy `Program` (`partial`). Projekt StartShip dołącza go do kompilacji.
- `tools/pbmin.py` łączy główny plik i moduły w jeden tekst do wklejenia. W grze nadal jest jeden skrypt i jeden PB.
- Miejsce: limit gry to 100 tys. znaków, StartShip ma 89,6 tys. Nowe ściskanie w `pbmin.py` usuwa zbędne spacje i końce linii (config zostaje czytelny). Próba 2026-12-28: 77,1 tys., kompiluje się, wolne zostaje ok. 23 tys.
- Statek bez własnego skryptu dostaje mały skrypt `ShipService`, który zawiera tylko ten moduł.
- Podział reszty StartShip na moduły nie jest potrzebny do napraw i nie wchodzi w zakres.

## Moduł Service na statku

- Co 10 s sprawdza po kawałku bloki z terminalem swojego statku, najwyżej jedno małe zadanie na przebieg. Zgłasza te, które nie są w pełni sprawne, i brakujące części (`GetMissingComponents`).
- Kolejność: zasilanie, silniki i gyro, connectory, antena, reszta. Blok z `Ignore` w nazwie pomija.
- Dla każdego szuka strony z wolnym korytarzem dla drona, tak jak stacja budowy. Liczy też statki zadokowane obok.
- Blok bez dojścia pokazuje na panelu jako "do naprawy ręcznie" i nie wysyła do niego drona.
- Prosi o drona tylko wtedy, gdy statek stoi: prędkość poniżej 0,5 m/s, bez obrotu.

## Dron

- **Priorytet (P):** naprawa przed budową. Kończy blok, który właśnie spawa, naprawia i wraca do budowy tam, gdzie przerwał.
- Leci prosto do naprawy, jeśli ma potrzebne części. Jeśli nie, najpierw do bazy, a brakujące zleca montowni.
- `start` oznacza dyżur: naprawia, buduje, a gdy nie ma nic do roboty, czeka zadokowany. `dock` i `stop` wyłączają dyżur.
- Kilka statków naraz: najpierw własna baza, potem najbliższy, do 2 km od bazy.
- Pozycję i prędkość statku bierze z radia i leci razem z nim. Gdy statek ruszy albo ucichnie na 5 s, dron odsuwa się prosto do tyłu i wraca do bazy.
- StartShip stoi podczas naprawy, bo dron prosi o to tym samym sygnałem, co przy dokowaniu. Inne statki czekają wtedy na port.
- Gdy z jednej strony się nie da, próbuje z innej. Gdy z żadnej, blok trafia na listę "do naprawy ręcznie".

## Złom (P: trzeba go usuwać)

Złom z naprawy trafia do inwentarza spawarki, a dron opróżnia dziś w bazie tylko kontener.

- W porcie dron opróżnia też spawarkę i connector.
- Złom najpierw oddaje do bazy: rafineria robi z niego żelazo (1 kg złomu = 0,8 kg żelaza).
- Gdy baza go nie przyjmie, wyrzuca go przez connector, w locie i co najmniej 50 m od bazy (razem ze statkami, które są do niej zadokowane) i od stacji budowy. Wyrzuca tylko złom, części zostają w kontenerze.
- Ograniczenie: innych statków w pobliżu dron nie widzi, więc ich nie omija przy wyrzucaniu. Złom oddala się z prędkością ok. 1 m/s względem drona.
- Od etapu 3 miejsce wyrzutu uwzględnia też naprawiany statek, bo dron zna wtedy jego pozycję i rozmiar.
- Ustawienie `ScrapToBase = false`: zawsze wyrzuca. Domyślnie nie, bo wyrzucone przedmioty obciążają serwer i zostawiają ślad dla wrogów.

## Konfiguracja przy starcie i Recompile (P: antena, beacon, gyro; reszta to propozycje)

| Blok | Ustawienie |
|---|---|
| Beacon | wyłączony (`BeaconRange = 0`) |
| Antena | nadaje na odległość do najdalszego rozmówcy + 200 m, najwyżej 2000 m; w porcie nie nadaje; w stanie AWARIA pełne 2000 m |
| Gyro | 100% mocy, bez Override |
| Silniki | włączone, bez Override |
| Remote Control | dampenery włączone, autopilot wyłączony |
| Baterie, reaktor | Auto, włączone |
| Spawarka | wyłączona |
| Connector | bez wyrzucania i zbierania |
| Reflektory | wyłączone |
| HUD | wszystkie bloki ukryte, antena bez opisu stanu |
| Interior Light | światła stanu, `StatusLights = false` je gasi |

W porcie antena jest włączona i odbiera, tylko nie nadaje. Obecność i zlecenia działają dalej: gra przekazuje wiadomości między zadokowanymi statkami przez connector, a do stacji budowy nadaje za drona antena bazy (sprawdzone w kodzie gry: `MyIntergridCommunicationContext.EvaluateConnectionTo`, `MyAntennaSystem.GetCubeGridGroupBroadcasters`).

Zasięg anteny zmienia się skokami co 100 m, w dół najwyżej raz na 5 s, żeby nie obciążać sieci.

## Etapy

1. Dron: konfiguracja PvP i złom.
2. `pbmin.py`: moduły i mocniejsze ściskanie. StartShip po tym działa tak samo jak przed.
3. Moduł `Service` w StartShip i naprawa bloków z terminalem.
4. a) Projektor na statku: odbudowa zniszczonych bloków. Lista z `tools/bplist.py` w Custom Data PB statku, położenie projekcji ustawia skrypt. b) Skrypt `ShipService` dla innych statków, patrz niżej.

## Etap 4b: inne statki proszą o naprawę

Projekt zaakceptowany przez Pawła 2026-12-28, z kanałem `SWFNet` (P: od nazwy frakcji SWF, Swoojeff). Wspólny kanał, format z nadawcą i adresatem oraz negocjacja prośba - odpowiedź - potwierdzenie to pomysł Pawła (P). Protokół: `docs/net-protocol.md`.

Warianty:

1. **Wspólny kanał do próśb, po umowie wiadomości tylko między statkiem a dronem. Wybrany.** Ten sam format, ale PB reszty frakcji nie czytają pozycji statku kilka razy na sekundę.
2. Wszystko na wspólnym kanale. Odrzucone: obciąża każdy PB we frakcji.
3. Osobny kanał na każdą usługę, jak dziś. Odrzucone: statek musi znać kanał drona.

Kroki:

1. Moduły `Net`, `NetHelp` (statek) i `NetWork` (dron): radio i negocjacja, bez zmian w działających skryptach.
2. StartShip i WelderDrone przechodzą na negocjację, dalej tylko własna baza. Ramki z blokiem idą na razie dalej do wszystkich dronów na kanale `DroneChannel`: po nich dron na dyżurze wie, że słyszy bazę. Wysyłka do jednego drona przechodzi do kroku 3.
3. Dron zna osobno pozycję, prędkość i zgodę naprawianego statku, omija też kulę bazy. Skrypt `ShipService`.

Dokowanie zostaje na `PaoloDock` bez zmian: używa go koparka Zbiga. Wszystkie moduły StartShip muszą się zmieścić w jednym PB (P); przed krokiem 2 wolne jest 2,7 tys. znaków.

## Sprawdzanie

Symulator: przerwana i wznowiona budowa, statek rusza w trakcie naprawy, zadokowany sąsiad zasłania drogę, brak części, blok bez dojścia, pełna baza przy oddawaniu złomu, Recompile w trakcie, zasięg anteny przy odlocie i powrocie. Potem próba w grze po każdym etapie.
