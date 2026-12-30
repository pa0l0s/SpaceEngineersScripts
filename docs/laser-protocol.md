# Łącze laserowe statek-baza

Dla każdego, kto pisze skrypt statku albo bazy we frakcji. Stan 2026-12-29: kod się kompiluje i przechodzi kompilator gry, w grze sprawdzone: pierwsze połączenie (latająca baza, `baza` w Custom Data), obrót statku o 180°, lot na ponad 5 km bez radia z zasięgiem idącym za dystansem (6,5 km przy 5,0 km), chwilami dwa łącza naraz. zgłoszenie wroga laserem i start zadokowanego drona., powrót łącza po zerwaniu, sterowanie statkiem z bazy przez Remote Control.

Po co: radio zdradza pozycję, laser nie. Scout lata z radiem na krótki zasięg, a z bazą rozmawia laserem. Dokowanie i naprawy zostają na radiu (`docs/dock-protocol.md`, `docs/net-protocol.md`).

## Jak to działa

1. **Start przy bazie, radiem.** Statek woła `LASER` do wszystkich, baza odpowiada. Obie strony znają teraz pozycje swoich anten laserowych.
2. **Celuje tylko statek.** Wybiera antenę od strony bazy, ustawia jej punkt na najbliższą antenę bazy i łączy. Antena bazy obraca się sama (tak działa gra).
3. **Po łączu** obie strony co 3 s podają pozycje anten i prędkość. Wiadomości IGC idą laserem tak samo jak radiem.
4. **Zerwane łącze:** statek celuje od nowa tam, gdzie baza jest teraz (ostatnia pozycja + prędkość x czas). Próba trwa 20 s, potem następna antena.
5. **Dwie pary anten:** gdy obie pary się widzą, statek zestawia drugie łącze. Obrót statku zrywa wtedy jedno, drugie zostaje.

Baza trzyma jeden statek, na wszystkich swoich antenach. Drugi dostaje `zajety=1` i pyta dalej; miejsce zwalnia się po 120 s ciszy albo od razu, gdy statek sam je odda (`koniec=1`, np. po zadokowaniu).

## Wiadomości

Kanał `SWFNet`, forma jak w `docs/net-protocol.md`.

| Kto | Rodzaj | Treść | Kiedy |
|---|---|---|---|
| statek do wszystkich | `LASER` | `n` (ile anten), `p0`..`p3` (pozycje anten), `v` (prędkość), `on` (bity połączonych anten) | co 5 s, dopóki nie ma bazy albo baza nie odbiera |
| statek do bazy, baza do statku | `LASER` | to samo | co 3 s |
| baza do statku | `LASER` | `zajety=1` | baza ma inny statek |
| statek do bazy | `LASER` | `koniec=1` | statek oddaje łącze (zadokował albo na komendę); baza jest od razu wolna dla następnego. Od innego statku niż trzymany nic nie znaczy |
| statek do bazy | `WROG` | `id`, `poz`, `v`, `nazwa`, `wiek` (s, gdy zgłoszenie czekało na łącze) | ten sam wróg najwyżej co 5 s |

Po `WROG` baza nadaje wezwanie dla dronów bojowych: kanał `PaoloDrone.foe`, dane `MyTuple<Vector3D, double>(pozycja, 0)`, czyli to samo, co `src/AssaultDrone` nadaje sam. Drony zadokowane w bazie startują jak na wezwanie innego drona. `WROG` baza przyjmuje od każdego statku frakcji, także radiem.

## Moduł

`src/Modules/LaserLink.cs`, razem z `Net.cs`. Do `.csproj`: `<Compile Include="..\Modules\LaserLink.cs" />`.

```csharp
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update10; _netOn += LaserHear; _llBase = false; }

public void Main(string arg, UpdateType u)
{
    while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage());
    NetTick(Runtime.TimeSinceLastRun.TotalSeconds);
    LaserTick(predkoscStatku);
}
```

- `LaserSetup(bloki)`: po każdym szukaniu bloków. Bierze do 4 anten laserowych statku, bez `Ignore` w nazwie.
- `_llBase = true`: ta siatka jest bazą. Baza nie celuje i nie woła.
- `LaserFoe(id, pozycja, predkosc, nazwa)`: statek widzi wroga. Bez łącza zgłoszenie czeka do 120 s.
- `_llOnFoe`: na bazie, własna reakcja na zgłoszenie (obok wezwania dronów).
- `_llUp`: jest łącze. `LaserText()`: tekst na panel.
- Kolejka `IGC.UnicastListener` jest jedna na PB, zasady jak w `docs/net-protocol.md`.

Skrypt bez własnej logiki: gotowy `src/ShipLaser`, ten sam dla statku i bazy. Baza z portami i naprawami: `src/TrafficControl` ma stronę "baza" w sobie, osobny ShipLaser jest tam zbędny.

## LaserShip: tylko strona statku

`src/Modules/LaserShip.cs` (z `Net.cs`) to mniejszy moduł dla skryptu, który nigdy nie jest bazą, na przykład `src/FiteBriteDrone`. Mówi tymi samymi wiadomościami do bazy z `LaserLink.cs` i ma te same nazwy (`LaserSetup`, `LaserTick`, `LaserHear`, `LaserFoe`, `LaserText`, `_llUp`). Dołącz jeden z tych dwóch plików, nigdy oba.

- **Zostało:** uzgodnienie przez radio, celowanie w miejsce, gdzie baza jest teraz, nowa próba co `LaserTry` następną anteną, zasięg za dystansem, odznaczanie Permanent.
- **Drugie łącze** jak w `LaserLink.cs`: gdy jedno działa, druga wolna antena statku celuje w wolną antenę bazy. Gdy coś zasłoni jedną antenę, druga trzyma łącze. Wyłącznik: `LaserTwo`. Anteny jednej siatki bliżej niż 12 m (`LaserApart`): jedno łącze.
- **`LaserOn`:** łącze z bazą, która się odzywa. Samo `_llUp` znaczy tylko, że jakaś antena jest połączona, może z obcą stacją.
- **Oddanie łącza:** `LaserFree(true)` wysyła bazie raz `koniec=1`, rozłącza wszystkie anteny laserowe statku i nie wysyła już `LASER`. Wrogów (`WROG`) zgłasza dalej, radiem albo przez connector. `LaserFree(false)` pyta bazę od razu. API nie ma rozłączania, moduł używa akcji terminala `Idle`. `src/FiteBriteDrone` oddaje łącze w porcie i na komendę `laser`.
- **Anteny bazy** moduł bierze od nowa z każdej odpowiedzi `LASER` (od 1 do 4). Po `zajety=1` pyta dalej co `LaserAsk`, bez końca.
- **Nie ma:** strony bazy, wyboru anteny według kierunku (anteny próbują po kolei) i kolejki wrogów. Wróg widziany bez łącza i poza radiem nie jest zgłaszany później.

## Sterowanie dronem z bazy

Moduł tylko trzyma łącze. Gracz siada w bazie, w terminalu wybiera statek widoczny przez laser, na jego Remote Control klika Control. Dopóki jest choć jedno łącze, sterowanie działa.

**Statek strzela, ale nie leci ani się nie obraca:** któryś kokpit ma zaznaczone `Main Cockpit`. Wtedy tylko on steruje silnikami i żyroskopami. Odznacz to. Drugi powód: włączone AI Behavior na bloku AI Flight.

## Co trzeba wiedzieć

- **Nie zaznaczaj Permanent** na antenach. Takiej anteny gra nie znajdzie po pozycji, gdy łącze padnie. Moduł sam to odznacza.
- **Zasięg** każdej anteny moduł ustawia sam, po obu stronach: dystans + 20% + 500 m (`LaserSpare`, `LaserPad`), bo daleki zasięg bierze dużo prądu. Bez wieści od drugiej strony zasięg rośnie o 100 m/s (`LaserDrift`), żeby statek, który odleciał, dalej się w nim mieścił. Górna granica: `LaserMax`, 0 = ile da blok.
- **Anteny jednej siatki bliżej niż 12 m od siebie:** tylko jedno łącze naraz. Gra bierze dowolną antenę do 10 m od punktu i mogłaby zerwać działające łącze.
- **Drugie łącze kosztuje prąd** drugiego lasera, także gdy tylko szuka. Wyłącznik: `LaserTwo`.
- **Która antena jest od strony bazy:** moduł liczy to z kierunku "góra" bloku anteny. Gdy żadna próba nie wychodzi przez minutę, próbuje wszystkich po kolei.
- **Baza, która lata** (StartShip): po zerwaniu statek celuje w wyliczone miejsce. Trafi, jeśli baza nie zmieniła kursu o więcej niż 10 m. Inaczej trzeba wrócić w zasięg radia.
- **Przeszkodę** gra sprawdza co ok. 1,7 s, więc zerwanie widać z takim opóźnieniem.

## Do sprawdzenia w grze

Te rzeczy wynikają ze starego, publicznego kodu gry. Obecna wersja może się różnić.

1. ~~Czy antena bazy sama łączy się zwrotnie, gdy celuje tylko statek.~~ Potwierdzone w grze 2026-12-29: łącze zestawiło się na 100 m, zasięg ustawił się na 0,6 km (`Range` jest w metrach).
2. Czy tolerancja punktu to 10 m.
3. Czy "góra" bloku to oś obrotu głowicy (wybór anteny od strony bazy).
4. ~~Czy drony zadokowane w bazie słyszą wezwanie nadane przez PB bazy.~~ Potwierdzone w grze 2026-12-29: dron wystartował.
