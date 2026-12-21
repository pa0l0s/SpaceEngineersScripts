# SunChaser - jak zbudować statek (small grid)

Dach 4 × 6 paneli, wszystko symetrycznie względem osi przód-tył i lewo-prawo. 1 kratka small grid = 0,5 m.

Masa ok. 15 t, zawis ok. 0,64 MW, słońce ok. 0,95 MW (zapas 1,43×). Liczby z plików gry.

## Lista elementów

| # | Blok | Ile | Nazwa / ustawienie |
|---|---|---|---|
| 1 | Solar Panel (zwykły, nie narożny) | 24 dach + 8 boki = **32** | bez tagu |
| 2 | Large Flat Atmospheric Thruster | **2** | dysze w dół (nośne) |
| 3 | Small Flat Atmospheric Thruster | **10** | po 2: przód, tył, lewo, prawo, góra (pchające w dół) |
| 4 | Battery (zwykła mała, 1 MWh) | **1** | Auto |
| 5 | Gyroscope | **1** | |
| 6 | Fighter Cockpit | **1** | Main Cockpit |
| 7 | Remote Control | **1** | dziobem do przodu jak kokpit |
| 8 | Programmable Block | **1** | skrypt SunChaser |
| 9 | Landing Gear | **4** | Auto Lock |
| 10 | Sensor | **1** | tylko w dół, zasięg ok. 50 m, wykrywa: wszystko poza graczami |
| 11 | Parachute Hatch | **2** | Canvas w środku, Auto Deploy |
| 12 | Sound Block | **1** | nazwa z `[Sun]` |
| 13 | Interior Light / Spotlight | **4** | nazwa z `[Sun]` |
| 14 | Small Cargo Container | **1** | |
| 15 | Conveyor / rury | wg potrzeby | kokpit, cargo, spadochrony (Canvas) |
| 16 | Light Armor Block | szkielet | bez heavy armor |
| 17 | Antenna / Beacon | 1 | jeśli serwer wymaga |
| 18 | LCD (opcjonalnie) | 1 | nazwa z `[SunChaser]` - status skryptu (albo dopisz `[SunChaser]` do nazwy kokpitu) |

## Widok z góry - dach

Panel 2,5 × 5 m (5 × 10 kratek). 6 paneli w poprzek, 4 rzędy = **15 m × 20 m**.

```
                 PRZÓD (dziób)
            [CH]              [CH]        CH = spadochron na krawędzi,
      ┌─────┬─────┬─────┬─────┬─────┬─────┐     poza panelami
      │  P  │  P  │  P  │  P  │  P  │  P  │
      ├─────┼─────┼─────┼─────┼─────┼─────┤
 [TU] │  P  │  P  │  P  │  P  │  P  │  P  │ [TU]   TU = thruster "do góry"
      ├─────┼─────┼─────┼─────┼─────┼─────┤        (dysza w niebo, pcha w dół)
 [TU] │  P  │  P  │  P  │  P  │  P  │  P  │ [TU]   na krawędzi, nie wyżej niż dach
      ├─────┼─────┼─────┼─────┼─────┼─────┤
      │  P  │  P  │  P  │  P  │  P  │  P  │
      └─────┴─────┴─────┴─────┴─────┴─────┘
                  TYŁ
```

Uwaga: TU to 2 thrustery razem - po jednym na lewej i prawej krawędzi na środku długości (na rysunku zaznaczone na wysokości 2. i 3. rzędu, bo tam jest środek).

## Widok z dołu - pod dachem

Wszystko ciężkie blisko środka. Środek masy ma wypaść pod środkiem dachu, między dwoma nośnymi.

```
                 PRZÓD
      ┌───────────────────────────────────┐
      │ [L][TB]    [KOKPIT]     [TB][L]   │   TB = thruster hamujący (dysza do przodu)
      │ [TS]        [RC]           [TS]   │   TS = thruster boczny (dysza na bok)
      │ [G]                         [G]   │   G  = podwozie
      │         [NOS]  ║  [NOS]           │   NOS = Large Flat, dysza w dół
      │                ║                  │   ║  = kręgosłup z light armor
      │      [BAT][GYRO][PB][CARGO]       │       (wzdłuż osi statku)
      │         [SND]  ║  [SENSOR↓]       │
      │ [G]                         [G]   │
      │ [TS]                       [TS]   │
      │ [L][TF]                 [TF][L]   │   TF = thruster do przodu (dysza do tyłu)
      └───────────────────────────────────┘
                  TYŁ
```

- **Nośne (NOS):** 2 Large Flat w lewo i prawo od osi, na środku długości dachu.
- **Poziome:** każda para symetrycznie lewo-prawo. Boczne (TS) jedna para z przodu, druga z tyłu (jednakowo daleko od środka), żeby nie obracały statkiem.
- **Kokpit** na środku z przodu, pod krawędzią dachu, z widokiem do przodu.
- **Bateria, żyroskop, PB, cargo** w rzędzie na kręgosłupie, blisko środka.
- **Sensor** na środku spodu, patrzy w dół.
- **Podwozie:** 4 sztuki w narożnikach prostokąta ok. 10 × 14 m (stabilnie na nierównym terenie).
- **Światła (L):** 4 dolne narożniki.

## Widok z boku - panele pionowe

Po 2 pionowe panele na każdym boku, **zwisają od krawędzi dachu w dół**, aktywną stroną na zewnątrz. Nic nie może wystawać nad nimi ani przed nimi.

```
   dach  ════════════════════════════════
         ║▓▓▓▓║                  ║▓▓▓▓║      ▓ = panel pionowy 2,5 × 5 m
         ║▓▓▓▓║    [NOS]  [NOS]  ║▓▓▓▓║        (krawędź dachu, w dół)
         ║▓▓▓▓║                  ║▓▓▓▓║
            [G]                    [G]
```

- **Przód:** 2 panele po bokach kokpitu (zostaw środek na widok z kokpitu).
- **Tył, lewa, prawa:** 2 panele symetrycznie od środka boku.
- Panele pionowe są wysokie (5 m) - podwozie musi być na tyle długie, żeby nie zahaczały o ziemię, albo panel kończy się nad spodem statku.

## Sprawdzenie w grze

1. Terminal → Info → **Show Center of Mass**: środek masy na osi, między nośnymi.
2. Bez słońca na samej baterii: wznoszenie i zawis - statek nie przechyla się.
3. W południe na ziemi: `refresh`, potem na ekranie `[SunChaser]` linia "Slonce" ma pokazać ok. 0,9 MW, a "kierunek" ma wskazywać słońce.
