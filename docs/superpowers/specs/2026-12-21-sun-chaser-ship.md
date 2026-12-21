# SunChaser - propozycja statku

Wyliczenia z plików gry (masa z komponentów, moc i ciąg z definicji bloków), grawitacja 1 g, słońce 15° od zenitu (cos 0,966). Wymaganie: moc słońca ≥ 1,25 × (zawis + odbiorniki).

## Small grid czy large grid

| | Small grid | Large grid |
|---|---|---|
| Panele na dachu | **20** (40 kW, 143 kg) | 18 (160 kW, 517 kg) |
| Dach | **ok. 12,5 × 20 m** | ok. 30 × 30 m |
| Masa | **ok. 12,8 t** | ok. 81 t |
| Zawis | 0,55 MW | 2,0 MW |
| Moc słońca | 0,77 MW (zapas 1,37×) | 2,8 MW (zapas 1,3×) |
| Ciąg / ciężar | 3,7 | 6,6 |

Large grid ma lepsze thrustery (388 vs 230 kN/MW), ale przegrywa masą bloków, których i tak potrzebujesz: żyroskop 12,8 t, podwozie 3,3 t sztuka, bateria 3,8 t. Na small grid te same funkcje ważą ok. 5 t.

**Rekomendacja: small grid.** Kokpit myśliwski jest szczelny, więc osobne pomieszczenie dla załogi nie jest potrzebne.

## Lista bloków (small grid, wersja Pawła)

Zmiany Pawła: po 2 thrustery w każdą stronę (symetria), więcej paneli po bokach, jedna bateria. Przeliczone: **24 panele na dachu** (układ 4 × 6, ok. 15 × 20 m), masa **ok. 14,9 t**, zawis 0,64 MW, słońce 0,95 MW, zapas **1,43×** (0,29 MW wolnej mocy), ciąg/ciężar 3,2.

| Blok | Ile | Uwagi |
|---|---|---|
| Panel słoneczny (zwykły, nie narożny) | 24 na dachu + 8 pionowych (po 2 na bok) | dach płasko; boki: przód, tył, lewo, prawo, nic nad nimi nie wystaje |
| Large Flat Atmospheric Thruster | 2 w dół | symetrycznie pod środkiem masy, 230 kN i 1 MW każdy |
| Small Flat Atmospheric Thruster | 8: po 2 przód, tył, lewo, prawo | para ciągnie 0,4 MW - więcej niż wolna moc, więc RC musi sterować łagodnie (bateria łata krótkie skoki) |
| Small Flat Atmospheric Thruster | 2 pchające w dół (dysza w górę) | RC potrzebuje ciągu w 6 kierunkach; na krawędziach poza dachem, płomień w niebo, nie wyżej niż dach (cień) |
| Bateria (zwykła mała, 1 MWh) | 1 | największa na small grid (2 MWh ma tylko prototechowa); start, wznoszenie, ok. 1,6 h zawisu bez słońca, nadwyżka słońca ją doładowuje |
| Żyroskop | 1 | drugi tylko jeśli obrót będzie za wolny (dach 20 m to duża bezwładność) |
| Kokpit myśliwski | 1 | albo zwykły kokpit |
| Remote Control | 1 | dziobem do przodu, tak samo jak kokpit |
| Programmable Block | 1 | SunChaser |
| Podwozie | 3 | trójnóg, auto-lock |
| Sensor | 1 | w dół, wykrywa ziemię |
| Spadochron | 2 | z Canvas w środku, Auto Deploy |
| Sound Block `[Sun]` | 1 | alarm |
| Światła `[Sun]` | 2-4 | alarm na pomarańczowo |
| Mały kontener | 1 | minimalne cargo |
| Antena / beacon | 1 | jeśli serwer wymaga |
| Light armor | tylko szkielet pod panelami | bez heavy armor |

## Lot

- Wysokość przelotowa: niska (np. 500-1500 m nad terenem). Thrustery atmosferyczne słabną z wysokością.
- Zapas mocy ok. 0,2 MW pokrywa jeden thruster poziomy pracujący na pełnym ciągu. Dlatego ważne, żeby RC sterował łagodnie (patrz projekt).
- Wieczorem i rano słońce jest nisko i dach daje mniej mocy, ale przy gonieniu słońca statek ciągle ma "południe".
