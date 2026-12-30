# JumpFighter

Skrypt pomocnika pilota dla myśliwca z jump drive'em `JumpFighterS` (large grid). Jeden blok programowalny. Ty latasz i strzelasz, skrypt robi resztę.

**Stan:** przechodzi build, kompilator gry i testy w symulatorze (`tests/JumpFighterSim`). **W grze jeszcze nie latał.** Zacznij od [Do sprawdzenia w grze](#do-sprawdzenia-w-grze).

## Wgranie

1. `python tools/pbmin.py src/JumpFighter/Program.cs` - skrypt jest w schowku.
2. Zadokuj statek ręcznie w porcie bazy (skrypt zapamięta, gdzie ona jest).
3. Wklej do bloku programowalnego, Recompile. Bloki ustawią się same.
4. Dodaj na pasek kokpitu PB z argumentami `dok` i `stop`.

Baza potrzebuje `TrafficControl` w swoim PB, tego samego właściciela albo frakcji i anteny radiowej na co najmniej 3500 m.

## Komendy

| Komenda | Co robi |
|---|---|
| `dok` (też `wroc`) | leci do wolnego portu bazy i dokuje tylnym connectorem |
| `stop` | oddaje stery od razu |
| `drony` | 3 razy wzywa drony bojowe: do widzianego wroga, a bez wroga do statku |
| `ucieczka` | włącza / wyłącza ucieczkę pod nieobecność |
| `laser` | zwalnia łącze laserowe / pozwala na nie znowu |
| `skaner` | włącza / wyłącza ekran skanera |
| `odswiez` | szuka bloków od nowa, nazywa je i ustawia. Podaj po przebudowie |

Z portu wylatujesz sam: odłącz connector. Silniki i żyroskopy, wyłączone w porcie, zapalą się same.

## Co robi sam

**Ucieczka.** Gdy przez 10 s nikogo nie ma na pokładzie, włącza blok AI Move. Blok AI Defensive ucieka wtedy od wroga na 2500 m (`FleeAway`). Siadasz w fotelu i stery są Twoje.
- Kto leży w kriokomorze, jest nieobecny.
- Nie ucieka z żadnym połączonym connectorem ani z zaczepionym podwoziem.
- Bez działającego czujnika nie zaczyna ucieczki, bo nie wie, czy ktoś jest na pokładzie.

**Dokowanie.** Leci na silnikach jonowych. Wodorowe dokłada, gdy z ładunkiem same jonowe są za słabe (`BoostAcc`). Po 5 nieudanych próbach albo awarii oddaje stery i pisze dlaczego. Odmawia:
- w grawitacji powyżej około 0,05 g: tam dokuj ręcznie;
- dalej niż 20 km od bazy (`DockMaxKm`): najpierw skocz bliżej.

Dolny connector jest dla Ciebie. Port złapany nim też liczy się jako port. Mały statek podpięty do któregoś connectora nie wyłącza silników.

**Drony bojowe.** Dopóki widać wroga, co 5 s wzywa drony (`AssaultDrone`). Antena rośnie wtedy do 5000 m, chyba że działa laser. **Każdy w tym zasięgu widzi statek**; `AutoCall = false` zostawia tylko komendę `drony`. Drony lecą w podane miejsce, nie eskortują i nie da się ich odwołać stąd.

**Naprawa.** Po 60 s bez wroga i bez trafienia stojący statek wzywa drona spawacza. Zniszczone bloki odbuduje, gdy masz projektor i listę z `tools/bplist.py` w Custom Data PB. Blueprint `_1` nie ma projektora.

**Radio i laser.** Bez lasera antena ma 3500 m, z laserem 200 m. Beacon jest wyłączony. Łącze zwalnia się w porcie, na `laser` i dalej niż 20 km od bazy (czyli po skoku), a po powrocie wraca samo.

**Gaz i prąd.**
- Generatory O2/H2 pracują, gdy H2 albo O2 spadnie poniżej 90% i jest lód.
- Silnik wodorowy rusza poniżej 20% baterii, gdy reaktory nie wystarczają, i gaśnie powyżej 40%.
- W porcie ładuje baterie i zbiorniki H2, bierze uran, lód i amunicję z kontenerów bazy. Ilości zmienisz w Custom Data bloków: `Uran=20`, `Lod=500`, `Zapas LargeCalibreAmmo=20`.

## Co ustawia przy starcie i na `odswiez`

- **AI Defensive:** flee trigger Always, tryb "away from target", 2500 m, uniki, bez neutralnych, AI Behavior włączone.
- **AI Move:** omijanie kolizji, wyłączony do czasu ucieczki.
- **Wieżyczki:** pełny zasięg, bez neutralnych. Artyleria i assault: statki i stacje. Gatlingi: małe statki, rakiety, ludzie.
- **Czujnik:** cały kadłub i 1 m wokół. Kamery: raycast. Jump drive: ładowanie. Żyroskopy: 100%.
- **Nazwy:** `JFS.Thruster Ion Front 1`, `JFS.Connector Back` i tak dalej. Własna nazwa, która zaczyna się od `JFS.`, zostaje.

Gdy blok nie da się ustawić, panel PB to napisze.

## Ekrany

- Kokpit: górny środkowy - lot, lewy górny - energia i jump drive, prawy górny - gaz i amunicja (`ScrFlight`, `ScrEnergy`, `ScrGas`). Rysuje je tylko, gdy ktoś siedzi.
- Przezroczysty LCD `[Skaner]`: kto jest wokół statku.
- Światła: czerwone miga - wróg albo ucieczka, pomarańczowe - uszkodzenie, żółte - ostrzeżenie, niebieskie - dron spawacz, zielone - port, białe - spokój.

## Znaczniki w nazwach

| Znacznik | Znaczenie |
|---|---|
| `[Dok]` | connector dla autopilota (bez znacznika: ten, który patrzy do tyłu) |
| `[Skaner]` | panel skanera |
| `[Ammo]` | skrzynia na zapas amunicji |
| `Ignore` | skrypt nie rusza ustawień tego bloku (także HUD, zbiorniki, jump drive, AI). Wyjątek: silniki, żyroskopy, baterie i connectory skrypt mimo to włącza i używa |

## Do sprawdzenia w grze

1. Po Recompile: w AI Defensive tryb ucieczki "away" i 2500 m, w panelu PB brak linii "ustaw recznie".
2. `dok` z około 500 m w pustej przestrzeni, z ręką na `stop`. Potem `stop` w połowie drogi.
3. Wylot z portu: silniki zapalają się od razu.
4. Ucieczka: wysiądź obok statku, poczekaj 15 s (panel: `Ucieczka: gotowa`), wsiądź. AI Move musi zgasnąć. Z prawdziwym wrogiem dopiero potem.
5. Skok dalej niż 20 km od bazy i powrót: laser rozłącza się i wraca.
