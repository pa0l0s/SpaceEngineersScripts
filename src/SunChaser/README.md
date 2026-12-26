# SunChaser

Skrypt PB: trzyma statek atmosferyczny na energii słonecznej pod słońcem (waypoint Remote Controla) i sam ląduje, gdy kończy się bateria. Projekt: `docs/superpowers/specs/2026-12-21-sun-chaser-design.md`. Budowa statku: [STATEK.md](STATEK.md).

## Wgranie do gry

1. `python tools/pbmin.py src/SunChaser/Program.cs` - wersja do wklejenia trafia do schowka.
2. PB -> Edit -> Ctrl+V -> Check Code -> OK.

## Czego potrzebuje statek

- **Remote Control** dziobem do przodu.
- **Panele:** płasko na dachu + pionowe na wszystkich 4 bokach (przód, tył, lewo, prawo), nic nad nimi nie wystaje. Panele narożne (Corner) też liczą się do kierunku.
- **Bez tylnej ściany (MicroSolarChaser):** wystarczy przód, lewo i prawo, ale ściany muszą wisieć pod krawędzią dachu (dach je zacienia, gdy słońce jest z drugiej strony).
- **Thrustery atmosferyczne:** nośne w dół + po kilka w każdą stronę (RC potrzebuje 6 kierunków).
- **Bateria.**
- Opcjonalnie: sensor w dół (szybsze przyziemienie), spadochrony, podwozie (auto-lock), Sound Block i światła z `[Sun]` w nazwie (alarm), ekran z `[SunChaser]` w nazwie (status).

## Lot

1. Na baterii wznieś się na wysokość przelotową (nisko: thrustery atmosferyczne słabną z wysokością) i ustaw się pod słońcem, trochę za nim.
2. Argument `start`. Skrypt zapamiętuje wysokość, ustawia waypoint 5 km w stronę słońca i reguluje prędkość tak, żeby słońce było ok. 15° od pionu przed statkiem.
3. `stop` - oddaje sterowanie od razu (RC wyłączony, override zdjęty, dampenery włączone).
4. `land` - lądowanie na żądanie.

Lądowanie automatyczne: gdy bateria spadnie poniżej progu (30% albo więcej, jeśli zejście z obecnej wysokości wymaga więcej energii). Statek opada 5 m/s, od 30 m (albo gdy sensor zobaczy ziemię) 1 m/s, kończy po zablokowaniu podwozia. Przy szybkim spadaniu (> 20 m/s poniżej 300 m) otwiera spadochrony.

Alarm (światła i Sound Block z `[Sun]` w nazwie) - każdy powód ma swój kolor i miganie, wygrywa ważniejszy:

| Powód | Światła | Dźwięk |
|---|---|---|
| WROG (wieżyczka ma cel, trzyma 5 s po zgubieniu - `EnemyHoldSec`) | fioletowe, szybko (0,4 s) | EnemyDetected, w pętli |
| Mało prądu (bateria < 40% w locie) | czerwone, 0,8 s | Alert 2, w pętli |
| Brak amunicji (pusty magazynek wieżyczki) | żółte, krótki błysk co 2 s | Alert 3, raz |
| Lądowanie | pomarańczowe, 1,2 s | Alert 1, raz |

Bez alarmu światła `[Sun]` świecą stale kolorem trybu: stop - biały, auto nisko - zielony, auto wysoko - niebieski, ECO nisko - turkusowy, ECO wysoko - różowy (`ColStop`, `ColAutoLow`, `ColAutoHigh`, `ColEcoLow`, `ColEcoHigh`). Skrypt w pełni steruje tymi lampami - ich własny kolor nie wraca. Ekran klawiatury kokpitu (gdy kokpit ma pełny HUD) pokazuje legendę 4x3 - słowo w kolorze lampy, aktualny tryb/alarm w ramce i pulsuje (`KeyLegend`). Echo PB pokazuje linię `Alarm: ...` z liczbą lamp i głośnikiem (dźwięk + głośność) - jeśli głośnika brak, nazwij Sound Block z `[Sun]`. Bez wieżyczki nie ma alarmów wroga i amunicji. Kolory w CONFIG: `ColEnemy`, `ColLowBat`, `ColAmmo`, `ColLand`.

## Tryb ECO (argument `eco`)

Oszczędna alternatywa dla `start`: skrypt leci sam, bez autopilota RC, tak jak pilot.

- Wyłącza thrustery hamujące (pchające do tyłu) i pchające w dół, żeby tłumiki nie zjadały prędkości ani nie walczyły z wznoszeniem. Po `stop`, lądowaniu i nawet po rekompilacji włącza je z powrotem.
- Prędkość: pochyla dziób w dół (do `EcoMaxPitchDeg` = 6°), aż dogoni zadaną, potem leci poziomo siłą rozpędu (w grze nie ma oporu powietrza). Za szybko = dziób lekko w górę.
- Kierunek i poziom trzymają żyroskopy (override), wysokość - override na thrusterach nośnych (z lotem nad terenem jak w trybie RC).
- **Ostrożniej niż RC:** gdy kamera zobaczy wzniesienie, nad które trzeba by się wznosić szybciej niż `EcoSafeClimb` (8 m/s), skrypt włącza hamulce, podnosi dziób i wznosi się pełnym ciągiem (`ECO: GORA!`), a prędkość zadaną tnie do bezpiecznej. Kamera skanuje też ponad horyzont, żeby widzieć szczyty wyższe od statku.
- **Pierwszy test:** jeśli po `eco` statek obraca się od słońca albo przewraca, od razu `stop` i zmień `AttitudeSign` na `1`.

## Tryb wysokości: `wysoko` / `nisko`

Komendy działają w każdej chwili, także w locie (RC i ECO). Na starcie: `StartHigh` (domyślnie wysoko).

- **`wysoko`** (W na środkowym ekranie): statek wznosi się lub opada, aż thrustery nośne mają `TargetAtmEff` = 50% ciągu (NPM na prawym ekranie). Prąd na zawis jest taki sam jak przy ziemi (thruster płaci za faktyczny ciąg), a gór praktycznie nie ma. Gdy kamera zobaczy wyższą górę, podnosi lot nad nią.
- **`nisko`** (N): `Clearance` = 150 m nad gruntem, za wysoko = powolne opadanie.
- Koszt wysokiego lotu: zejście przy niskiej baterii trwa dłużej, więc skrypt każe lądować wcześniej.

## Lot nad terenem (kamery)

Z `TerrainFollow = true` skrypt nie trzyma wysokości startu, tylko `Clearance` (150 m) nad gruntem, więc nad dolinami schodzi niżej i zużywa mniej prądu.

- **Kamera do przodu** (patrzy tam, gdzie dziób RC): co sekundę jeden promień 3-34° pod horyzont wzdłuż kursu, na 2 km. Trafione wzniesienia skrypt pamięta 20 s i podnosi waypoint tak, żeby prosta do niego przechodziła `Clearance` nad przeszkodą.
- **Kamera w dół**: mierzy prześwit pod statkiem (pokazywany na środkowym ekranie). Bez niej skrypt bierze wysokość z RC.
- Kamery skrypt rozpoznaje po kierunku, nazwa nie ma znaczenia. Na środkowym ekranie: `wysokość m  cel +X`, gdzie X to wysokość waypointu nad statkiem.

## HUD w kokpicie

Skrypt rysuje na 3 pierwszych ekranach głównego kokpitu (w Industrial Cockpit to 3 górne). Wyłączysz to przez `CockpitHud = false` w CONFIG, a `HudFirstSurface` przesuwa HUD na dalsze ekrany.

Fotel z 1-2 ekranami (np. Suspended Control Seat) dostaje jeden wspólny widok z ikonkami: bateria i strzałka bilansu, słońce, pobór, wysokość, prędkość, kompas słońca. Pokazuje "chmura", gdy burza przygasi panele - statek leci wtedy wg zapamiętanego kierunku słońca (najwyżej `CloudMemorySec` = 10 min; tylko statki bez tylnej ściany). Oszczędzanie serwera: bloki skrypt szuka tylko przy kompilacji; na postoju (STOP / wylądowany / zadokowany, bez asysty, statek stoi) cała praca 1x na sekundę zamiast 10x; baterie i masa liczone 1x/s; ekrany CEL i klawiatury oraz wieżyczki 1x/s, przy wrogu 3x/s. Po każdej przebudowie statku kliknij Recompile w PB (albo argument `refresh`). Gdy zniknie kluczowy blok (RC, kokpit, kamera, ekran, konektor), HUD pokaże na czerwono "zmiana statku - Recompile".

- **Lewy - ENERGIA (ikonki):** bateria (ikona wypełnia się, %, strzałka bilansu w górę/w dół zmienia kolor, moc, czas do pełna / do progu lądowania), słońce, pobór (thrustery na tle całego statku), ładunek (masa towaru jak w inwentarzu i zapas w tonach towaru), gaz (ikona generatora świeci gdy włączony, czerwona bez lodu; O2 %, H2 %, lód).
- **Środek - stan:** nazwa stanu (miga na czerwono przy alarmie), komunikat lub brak bloku, prędkość / zadana, wysokość.
- **Prawy - LOT (ikonki):** prędkość / zadana i prędkość pionowa w jednej linii, mini kompas słońca (w górę = dziób) z podpowiedzią LEWO/PRAWO i kątem od pionu, przechył, wysokość nad poziomem morza i gęstość powietrza (pow %).

Moc każda wartość osobno: poniżej 1000 kW w kW, od 1000 kW w MW (np. "850 kW" obok "36.1 MW").

Na serwerze gra czasem gubi pojedyncze ikonki (błąd pamięci sprite'ów po stronie klienta). Skrypt co 6 s zmusza grę do przesłania całego ekranu, więc zgubiony element wraca najpóźniej po 3 s.

## Dolne ekrany kokpitu: CEL i SILNIK H2

Ekrany kokpitu, które zostają po HUD i klawiaturze (w dużym kokpicie 2 dolne), dostają dwa widoki. Wyłączysz to przez `ExtraScreens = false`.

- **CEL:** odległość do najbliższego celu wieżyczek (czerwona poniżej `FleeNear`, fioletowa do `FleeFar`), kropka na kółku = kierunek z góry (w górę = dziób), typ celu i różnica wysokości, nazwa, czy się zbliża czy oddala, ile wież namierza i czy mają amunicję.
- **SILNIK H2:** zapas H2 w zbiornikach, ile silnik teraz daje i dlaczego jest włączony albo wyłączony.

## Silnik wodorowy (`H2Engine`)

Zapas na cień, noc, burzę i awarię. Skrypt włącza silnik, gdy bateria spadnie poniżej `H2OnPct` (30%, albo więcej, jeśli zejście z obecnej wysokości potrzebuje więcej) i słońce nie pokrywa poboru. Wyłącza, gdy słońce znów daje 10% więcej niż pobór, gdy bateria dojdzie do `H2OffPct` (60%), po zadokowaniu albo gdy skończy się H2. Argument `h2` włącza silnik ręcznie do `H2OffPct`; drugie `h2` wraca do trybu auto. Silnik przełączony ręcznie w panelu skrypt przestawia z powrotem.

## Ucieczka przed wrogiem (`Flee`)

W locie (auto lub ECO), gdy wieżyczka ma cel: statek przechodzi na wysoko i leci prosto od wroga (wróg za rufą). Bliżej niż `FleeNear` (1000 m) - pełna prędkość, dalej niż `FleeFar` (1400 m) - zwalnia, żeby wieżyczka sięgała. Między nimi trzyma prędkość. Gdy wieżyczka zgubi cel, leci dalej od ostatniej znanej pozycji; po `FleeHoldSec` (30 s) bez wroga wraca do poprzedniej wysokości i do słońca. Ucieczka zawsze leci jak ECO: pochyla nos w dół do `FleePitchDeg` (35°), więc duże silniki nośne pchają też do przodu - ale nie bardziej, niż pozwala ich zapas ciągu (ze statkiem pełnym i rzadkim powietrzem mniej). Skręca szybciej (`FleeTurnRate` 15°/s). Po ucieczce w trybie auto wraca autopilot. Niski stan baterii nadal ląduje. Bez wieżyczki nic się nie zmienia. Wyłączenie: `Flee = false`.

## Asysta (argument `asyst`)

Sterujesz sam (stan STOP). Gdy puścisz mysz i klawisze obrotu (Q/E), po `AssistDelay` (0,6 s) żyroskopy powoli (`AssistRate` 0,12 rad/s) prostują statek do pionu, kurs zostaje. Każdy ruch myszą lub Q/E od razu oddaje Ci żyroskopy. Nie działa z zablokowanym podwoziem i zadokowanym. `asyst` ponownie, `stop`, `start` lub `eco` wyłącza. HUD: tytuł ASYSTA, światła limonkowe (`ColAssist`).

**Omijanie gór** (`AssistAvoid`): gdy lecisz szybciej niż 10 m/s, przednia kamera skanuje teren wzdłuż kierunku lotu (te same promienie co autopilot). Przeszkoda bliżej niż `AssistLookSec` (15 s lotu) = silniki nośne same wznoszą statek tak, żeby minąć ją `AssistClearance` (60 m) nad szczytem, najszybciej `AssistMaxClimb` (20 m/s). Kurs i prędkość dalej są Twoje. Po minięciu trzyma wysokość 2 s i oddaje silniki. Status: "asyst: teren z przodu - wznosi" / "asyst: teren czysty". Kamera widzi tylko w stożku przed nosem - lecąc bokiem lub tyłem nie ostrzega.

## Dokowanie (konektor)

- Podłączony konektor + nikt nie siedzi za sterami: baterie na Recharge, do 99%.
- Siadasz do fotela, odłączasz konektor albo bateria jest pełna: baterie na Auto.
- `undock` - najpierw baterie na Auto, potem odłączenie konektora. Używaj go, gdy odłączasz statek nie siedząc w fotelu.
- Po odłączeniu skrypt zawsze zamienia Recharge na Auto. Wyłączysz to wszystko przez `DockCharge = false`.
- `start` i `eco` nie działają, dopóki statek jest zadokowany.

## Ekran `[SunChaser]`

Stan, moc słońca / nominalna, moc zawisu, bateria i próg lądowania, kąt słońca od pionu i jego kierunek względem dziobu (0 = przed nosem, + w prawo), prędkość aktualna / zadana, wysokość i prędkość pionowa, moc thrusterów nośnych i poziomych, przechył.

## Ustawienia (CONFIG)

`LandBatPct`, `WarnBatPct`, `SunZenithDeg`, `SunDeadbandDeg`, `SpeedGain`, `SpeedStep`, `MinSpeed`, `MaxSpeed`, `WaypointAhead`, `HeadingDeadbandDeg`, `DescentSpeed`, `FlareAlt`, `FlareSpeed`, `ChuteAlt`, `ChuteSpeed`, `LandEnergyMargin` - opisy w kodzie.

## Do sprawdzenia w grze

- Czy moc panelu ≈ moc nominalna × cos(kąt do słońca) - od tego zależy dokładność kierunku.
- Jak RC reaguje na zmiany `SpeedLimit` co sekundę.
