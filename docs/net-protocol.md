# SWFNet: wspólny kanał frakcji

Dla każdego, kto pisze skrypt statku lub drona we frakcji. Stan 2026-12-28: StartShip i WelderDrone umawiają się na naprawę tym kanałem, sprawdzone w symulatorze. **Dron pomaga na razie tylko własnej bazie** (`_nwGuests = false`), prośby innych statków pomija.

Wiadomości dostają tylko PB tego samego właściciela albo frakcji, w zasięgu anteny.

## Wiadomość

Tag `SWFNet`, dane `MyTuple<long, long, string, string>`:

| Pole | Znaczenie |
|---|---|
| Item1 | nadawca: `Me.EntityId`. Inny niż `Source` wiadomości = odrzucona |
| Item2 | adresat: id PB, `0` = do wszystkich |
| Item3 | rodzaj, wielkie litery bez polskich znaków |
| Item4 | treść `klucz=wartość;klucz=wartość`. Nieznane klucze pomijaj |

- Do wszystkich: `IGC.SendBroadcastMessage("SWFNet", dane)`. Do jednego: `IGC.SendUnicastMessage(adresat, "SWFNet", dane)`.
- Liczby z kropką, niezależnie od języka serwera. Pozycja: `x,y,z` w metrach, współrzędne świata.
- Do wszystkich wysyłaj tylko to, co muszą usłyszeć wszyscy, najwyżej co kilka sekund. Reszta idzie do adresata.
- Nieznany rodzaj pomijaj. Nowy rodzaj dopisz w tym pliku.

## Naprawa

| Kto | Rodzaj | Treść | Kiedy |
|---|---|---|---|
| statek do wszystkich | `NAPRAWA` | `poz`, `promien` (m), `bloki` (ile) | co 10 s, dopóki nie ma drona; potem co 30 s z `ma=1`, żeby znać pozostałe drony |
| dron do statku | `MOGE` | `daleko` (m), `wlasciciel` (`OwnerId` PB drona), `gotowy` (1 = może lecieć teraz, 0 = ładuje się albo zajęty), `port` (1 = umie naprawić statek zadokowany do swojej bazy) | każdy dron na dyżurze |
| dron do statku | `NIE` | `powod` (tekst na panel, np. "za blisko bazy drona, odlec 47 m") | dron na dyżurze, który nie może przylecieć w to miejsce; statek nie liczy go jako chętnego |
| statek do drona | `BIERZ` | - | po 3 s, do najbliższego gotowego, który pasuje (`_nhFits`); powtarza co 2 s do `LECE` i odpowiada nim na każde `LECE` |
| dron do statku | `LECE` | - | od razu po `BIERZ`, potem co 5 s aż do końca |
| obie strony | `KONIEC` | `powod` | naprawione, dron zajęty albo rezygnuje |

- Dron pracuje dla jednego statku. Pozostałe drony czekają na inne prośby.
- `ma=1` nie liczy się jako czekająca prośba.
- Dron, który buduje, dolicza sobie 1000 m: pierwszeństwo ma ten bez pracy.
- Kolejność drona: własna baza, potem najbliższy statek, najdalej 10 km od bazy.
- **Przelot:** dopóki dron leci do statku poza zasięgiem swojej anteny, cisza się nie liczy. 60 s biegnie, odkąd wleci w zasięg.
- **Nowy PB na tym samym statku:** gdy dotychczasowy milczy 10 s, a z tego samego miejsca woła inny, dron odpowiada mu `MOGE` i po `BIERZ` pracuje dalej dla niego.
- Wybrany dron nie odpowie w 10 s: statek pyta od nowa i pomija go przez 60 s.
- 60 s ciszy zrywa umowę po obu stronach.
- Po Recompile statku dron, który dalej mówi `LECE`, zostaje. Przez pierwsze 30 s także wtedy, gdy statek nie zna jeszcze swoich uszkodzeń.
- Dron, który 3 razy zgłosił się na próżno, pomija ten statek przez minutę.
- **Cisza:** skrypt statku ustawia `_nhQuiet = true` (domyślnie `false`), gdy dron ma nie przylatywać, np. w walce. Statek nie nadaje wtedy `NAPRAWA`, umówionego drona odsyła od razu `KONIEC` z `powod=walka`, a `ServiceGuest.cs` przywraca zasięg anten. Używa tego LargeFighter.

## Surowce: czego bazie brakuje

Dla koparek. Nadaje baza (`src/StartShipBase`), sama z siebie, co 30 s. Sprawdzone tylko kompilacją, żadna koparka jeszcze tego nie czyta.

| Kto | Rodzaj | Treść | Kiedy |
|---|---|---|---|
| baza do wszystkich | `SUROWCE` | `prog` (np. `0.3`), `lista` = `nazwa:ile,nazwa:ile,...` | co 30 s |

- `lista` ma każdy surowiec, o który baza dba, od najgorszego. `ile` to zapas jako część potrzeb: `0.12` = 12%, najwyżej `99`. Ruda leżąca na bazie jest już wliczona.
- Poniżej `prog` baza uznaje surowiec za brakujący (`KOP` na jej ekranie). Gdy nic nie jest poniżej, koparka może wziąć pierwszy z listy albo nie lecieć.
- `nazwa` to podtyp rudy: `Iron`, `Nickel`, `Cobalt`, `Silicon`, `Silver`, `Gold`, `Platinum`, `Magnesium`, `Stone` (żwir), `Ice`. Nieznaną nazwę pomiń.
- Nadawcę (`Item1`) zapamiętaj, gdy koparka obsługuje więcej niż jedną bazę. Pozycji bazy w wiadomości nie ma.
- Przykład: `prog=0.3;lista=Cobalt:0.12,Ice:0.25,Iron:0.84,Platinum:11.36`

## Zapas: co statek zabierze z bazy

Statek mówi bazie, ile amunicji albo części chce z niej zabrać, także w drodze powrotnej. Montownie bazy robią to, czego brakuje. Strona bazy: `src/Modules/Stock.cs` w `src/TrafficControl`.

| Kto | Rodzaj | Treść | Kiedy |
|---|---|---|---|
| statek do bazy | `ZAPAS` | `lista` = `typ:ile,typ:ile,...` | co 10 s, dopóki czegoś potrzebuje |
| baza do statku | `ZAPAS` | `brak` = `typ,typ,...` | najwyżej co 10 s i tylko wtedy, gdy czegoś nigdy nie zrobi: żadna montownia bazy nie zna receptury. Montownia wyłączona albo w pętli to stan przejściowy, o nim baza nie pisze. Statek może to pominąć |

- **`typ`** to końcówka `TypeId`, ukośnik i `SubtypeId`: `AmmoMagazine/LargeCalibreAmmo`, `Component/SteelPlate`. Baza czyta też pełną nazwę (`MyObjectBuilder_AmmoMagazine/LargeCalibreAmmo`, czyli `MyItemType.ToString()`). Sam `SubtypeId` bez ukośnika oznacza część (`Component`).
- **`ile`** to liczba sztuk, które mają leżeć w bazie do zabrania dla tego statku, najwyżej 5000 jednego rodzaju (`StockMost` w CONFIG bazy). To nie jest "dorób tyle": powtórzona wiadomość niczego nie zleca drugi raz.
- **Rachunek bazy:** suma życzeń wszystkich statków, minus zapas w kontenerach bazy i na wyjściach montowni (tylko tych, z których przenośnik prowadzi do któregoś portu), minus to, co już stoi w kolejkach montowni (czyjekolwiek zlecenie). Zleca tylko różnicę.
- **Nowa lista zastępuje starą** tego samego nadawcy. `lista=;` kasuje życzenie. Bez powtórki życzenie gaśnie po 60 s (`StockKeep`); to, co już jest w kolejce, zostaje.
- **Adres:** do PB bazy, gdy statek go zna (nadawca odpowiedzi `.port` albo baza łącza laserowego). Wiadomość do wszystkich też działa, ale wtedy zleca każda baza w zasięgu.
- **Montownie:** baza pomija te z `Ignore` w nazwie, pracujące w pętli, w trybie współpracy, w trybie rozbiórki, wyłączone i Survival Kit. Zlecenie dostaje ta z najkrótszą kolejką.
- **Receptury:** API nie mówi, która receptura robi daną rzecz. Baza próbuje nazw gry: `SteelPlate`, `ConstructionComponent`, `..._Magazine`, a dla amunicji także `Position0001_` do `Position0300_` przed nazwą.
- **Wyjście montowni:** baza przekłada zamówione rodzaje z wyjścia montowni do swoich kontenerów, żeby statek znalazł je w jednym miejscu.
- O braku sztabek baza nie wie: zlecenie wtedy po prostu czeka w kolejce.

W grze jeszcze nie sprawdzone, tylko w symulatorze (`tests/TrafficSim/Tests5.cs`).

## Łącze laserowe

Rodzaje `LASER` i `WROG`: `docs/laser-protocol.md`.

## Skaner: co kto widzi

Moduł `src/Modules/Share.cs`. Nadaje każdy statek i każda baza z nim, do wszystkich, co 2 s (`HydroFighter` co 10 s). Używają go `src/RailgunDrone`, `src/HydroFighter` i `src/ShipScanner`.

| Kto | Rodzaj | Treść |
|---|---|---|
| każdy do wszystkich | `WIDZE` | `lista` = wpisy rozdzielone `\|`, każdy: `id,x,y,z,vx,vy,vz,relacja,typ,nazwa` |

- `relacja` i `typ` to liczby z `MyRelationsBetweenPlayerAndBlock` i `MyDetectedEntityType`.
- Nadaje się tylko to, co samemu się widziało w ostatnich 3 s, oraz własny grid jako przyjaciel. Usłyszanego nie powtarza się dalej.

## Moduły

Do `.csproj` obok `Program.cs`: `Net.cs` oraz `NetHelp.cs` (statek) albo `NetWork.cs` (dron), wszystkie z `src/Modules`. Klasa: `public partial class Program : MyGridProgram`. Sklei je `tools/pbmin.py`.

```csharp
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update10; _netOn += HelpHear; }

public void Main(string arg, UpdateType u)
{
    while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage());
    NetTick(Runtime.TimeSinceLastRun.TotalSeconds);
    HelpTick(potrzebnaNaprawa, srodekStatku, promien, ileBlokow);
}
```

- `NetHear` zwraca `false` dla cudzych wiadomości, np. portu z `PaoloDock`. Wtedy przekaż je dalej, np. do `DockRadioHear`.
- Statek: `_nhWho` to id drona, `0` = nikt. `_nhFits` mówi, który dron może przylecieć, `_nhOffer` to znane drony z właścicielami.
- Dron: `_netOn += WorkHear`, w każdym przebiegu `WorkTick(naDyzurze, wolny, idBazy, gdzieDron, gdzieBaza)`. `_nwFor` to id statku. `WorkEnd(powod)` kończy pracę. `_nwBaseAsks` = własna baza prosi: dokończ blok i zawołaj `WorkEnd`. `_nwGuests = true`: pomaga też innym statkom.

## Naprawa innego statku niż baza

Sprawdzone w symulatorze, w grze jeszcze nie. Wyłącznik w dronie: `HelpOthers`.

- **Moduły statku:** `Net.cs`, `NetHelp.cs`, `Lane.cs` (co stoi na drodze drona), `Service.cs` (skan, wybór bloku i strony, tekst ramki) oraz `ServiceGuest.cs` (wszystko, co w StartShip dają porty i kokpit). Statek nie układa ramki sam. Statek bez własnego skryptu dostaje gotowy `src/ShipService`.
- **Wywołanie:** jedno na przebieg, `GuestTick(powod)`: `powod` = `""` albo dlaczego dron ma teraz nie podlatywać (np. `wierci`). Tekst na panel: `FixText()`. Skrypt statku ma własne pola `_time` (sekundy), `_tmp` (wszystkie bloki z terminalem tego statku), `_pit` (kokpit), `_cons` (connectory) i metodę `Refresh()`, która je odświeża. Koparka HydroSpaceMiner ma je już wszystkie.
- **Kolejka wiadomości do jednego odbiorcy jest wspólna dla całego PB.** Czyta ją tylko skrypt statku: najpierw `NetHear(m)`, a gdy zwróci `false`, `DockRadioHear` i reszta. `DockRadioTick` sam opróżnia tę kolejkę, dlatego statek z oboma modułami wpisuje raz `_dpOther = NetHear;`.
- **Kanały:** prośba i umowa na `SWFNet` jak wyżej. Po umowie ramki idą tylko do wybranego drona, tag `SWFNet.praca`: położenie siatki, środek i promień statku razem z tym, co do niego zadokowane, prędkość, obrót, zgoda i ten sam tekst `W1|...`, który dostaje dron od bazy. Dron odpowiada rodzajem `SPAW` (`blok`, `co`, `nr`). Statek nie musi znać `DroneChannel`; tego kanału używają dalej baza i jej drony.
- **Statek ma stać:** poniżej 0,5 m/s i prawie bez obrotu (dron wlatuje poniżej 0,005 rad/s, odlatuje powyżej 0,02 rad/s). Pilot może siedzieć, byle nie sterował. Wolno stojący statek musi mieć włączone silniki z tłumieniem i gyro. Wiertła mają być wyłączone.
- **Ruchome części** (rotor, tłok, zawias) są przeszkodą całym swoim pudełkiem i dron ich nie naprawia. Tylko duża siatka.
- **Gdzie:** najdalej 10 km od bazy drona (`WorkRange` w skrypcie drona). Dalej niż 2 km wezwanie dojdzie tylko wtedy, gdy antena statku sięga bazy. Od kuli statku do kuli bazy musi być co najmniej 20 m, od stacji budowy trochę więcej; bliżej dron odpowiada `NIE` i ile metrów odlecieć. Statek zadokowany do bazy drona naprawia sama baza (`src/TrafficControl`), na jego wezwanie dron odpowiada `NIE`.
- **Własna baza ma pierwszeństwo:** gdy ona wzywa, dron kończy zaczęty blok i wysyła `KONIEC`. Do obcego statku wraca potem sam.
- **Antena:** dopóki statek potrzebuje drona, moduł ustawia jej zasięg 2000 m (`HelpRange`), potem przywraca poprzedni. W tym czasie statek jest widoczny dla wszystkich w tym zasięgu. `Ignore` w nazwie anteny wyłącza to.
- **Silnik od strony dyszy:** tylko gdy nie ma innego dojścia i statek nie jest w grawitacji. Moduł sam wyłącza ten silnik i sąsiednie dmuchające w tę samą stronę (znacznik `[SWFNet off]` w Custom Data), a włącza je 20 s po pracy. Skrypt statku nie może ich w tym czasie włączać. Baza (StartShip) tego nie ma.
- **Pole `dla` w `NAPRAWA`:** właściciel bloków, które zostały; 0 = dowolny dron. Dla drona innego właściciela taki statek nie liczy się jako czekający.
- **Części** dron bierze ze swojej bazy. Statek nic nie dostarcza.
- **Dokowanie** zostaje osobno na `PaoloDock` (`DockRadio.cs`, `docs/dock-protocol.md`), bo używają go też statki z innymi skryptami.
- **Przedstawiania się** (rodzaj `JESTEM`) nie ma: stałe nadawanie zdradza pozycję na serwerze PvP. Bazie wystarcza prośba o port.

### Ramka `SWFNet.praca`

Od statku do wybranego drona, `IGC.SendUnicastMessage(dron, "SWFNet.praca", dane)`, co 0,3 s, dopóki trwa umowa. Dane: `MyTuple<MatrixD, string, MyTuple<Vector3D, double, Vector3D, Vector3D, bool>>`.

| Pole | Znaczenie |
|---|---|
| Item1 | `WorldMatrix` naprawianej siatki |
| Item2 | tekst `W1\|...`, taki sam jak z bazy; pole 9 = id PB drona, pole 10 = id PB statku, pole 11 = właściciel bloku, pole 12 = id siatki, której dotyczą kratki. Gdy id się zmieni, a dron jest jeszcze przy bloku, wychodzi według osi poprzedniej siatki |
| Item3.Item1, Item2 | środek i promień (m) kuli wokół statku i wszystkiego, co do niego zadokowane |
| Item3.Item3 | prędkość tego środka, m/s |
| Item3.Item4 | prędkość kątowa, rad/s |
| Item3.Item5 | statek stoi i pozwala podlecieć |

**Odbiór w dronie.** `NetHear` obsługuje tylko dokładny tag `SWFNet` i dla `SWFNet.praca` zwraca `false`, a `Listen()` w WelderDrone przyjmuje potem tylko `PaoloWelder.port`. Między nimi jest więc osobny odbiór (`TakeOther`):

1. `NetHear(m)`: tag `SWFNet`.
2. `TakeOther(m)`: tag `SWFNet.praca`. Przyjmuje ją tylko od statku, z którym dron ma umowę (`Source` = `_nwFor` = pole 10, pole 9 = własny PB). Przez pierwsze 15 s po Recompile, gdy `_nwFor` = 0, przyjmuje statek, który dalej go wzywa. Zły typ danych, zły tekst albo nieprawidłowe liczby = ramka pominięta.
3. `PaoloWelder.port`: port bazy, jak dziś.

**Osobne sprawdzanie i osobny `Feed`.** Ramki gościa nie wolno podać do dzisiejszego `Take(..., ship: true)`: odrzuca on każdą ramkę, w której pole 10 jest inne niż `_pair` (PB własnej bazy). Gość ma własny `Feed` (`_other`), obok `_build` i `_repair`, i własne warunki: pole 10 = `m.Source` i pole 9 = `Me.EntityId`, bez porównania z `_pair`. `Apply` dostaje dopiero sprawdzoną ramkę z tego `Feed`. Ramki bazy przechodzą dalej przez `Take` bez zmian.

**Raport drona** idzie zwykłą wiadomością `SWFNet` do statku, rodzaj `SPAW`: `blok` = numer z ramki, `co` = 1 spawa, 2 gotowe, 3 z tej strony się nie da, 4 brak części, 9 zapomnij nieudane próby; `nr` = numer raportu, powtórzony raport ma ten sam.
