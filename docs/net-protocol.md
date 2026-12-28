# SWFNet: wspólny kanał frakcji

Dla każdego, kto pisze skrypt statku lub drona we frakcji. Stan 2026-12-28: moduły radia są gotowe i sprawdzone w symulatorze. **StartShip i WelderDrone jeszcze ich nie używają**, więc na prośbę o naprawę nikt teraz nie odpowie.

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
| statek do wszystkich | `NAPRAWA` | `poz`, `promien` (m), `bloki` (ile) | co 10 s, dopóki nie ma drona |
| dron do statku | `MOGE` | `daleko` (m) | tylko wolny dron |
| statek do drona | `BIERZ` | - | po 3 s, do najbliższego; powtarza co 2 s do `LECE` i odpowiada nim na każde `LECE` |
| dron do statku | `LECE` | - | od razu po `BIERZ`, potem co 5 s aż do końca |
| obie strony | `KONIEC` | `powod` | naprawione, dron zajęty albo rezygnuje |

- Dron pracuje dla jednego statku. Pozostałe drony czekają na inne prośby.
- Kolejność drona: własna baza, potem najbliższy statek, najdalej 2 km od bazy.
- Wybrany dron nie odpowie w 10 s: statek pyta od nowa i pomija go przez 60 s.
- 60 s ciszy zrywa umowę po obu stronach.
- Po Recompile statku dron, który dalej mówi `LECE`, zostaje. Przez pierwsze 30 s także wtedy, gdy statek nie zna jeszcze swoich uszkodzeń.
- Dron, który 3 razy zgłosił się na próżno, pomija ten statek przez minutę.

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
- Statek: `_nhWho` to id drona, `0` = nikt.
- Dron: `_netOn += WorkHear`, w każdym przebiegu `WorkTick(wolny, idBazy, gdzieDron, gdzieBaza)`. `_nwFor` to id statku. `WorkEnd(powod)` kończy pracę. `_nwBaseAsks` = własna baza prosi: dokończ blok i zawołaj `WorkEnd`.
