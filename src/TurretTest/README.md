# TurretTest

Mały skrypt testowy: pokazuje, co namierza każdy Custom Turret Controller na statku. Nie zmienia nic poza ekranami. Wynik jest na LCD, na ekranie bloku programowalnego i w jego terminalu.

## Wgranie

1. `python tools/pbmin.py src/TurretTest/Program.cs` - skrypt jest w schowku.
2. Wpisz `TurretTest=1` w Custom Data LCD. Bez tego skrypt weźmie pierwszy pusty LCD na statku i sam dopisze mu tę linię.
3. Wklej do nowego bloku programowalnego, Recompile. LCD z `TurretTest=1` dopisany później zostanie znaleziony w ciągu minuty.

LCD skanera (`Skaner=1`) zostaw w spokoju: dwa skrypty pisałyby na jednym ekranie. Daj osobny.

## Ustawienie kontrolera

1. Postaw rotor albo zawias, a na nim kamerę. Działko nie jest potrzebne.
2. W Custom Turret Controller wybierz ten rotor (Azimuth albo Elevation) i kamerę.
3. Włącz AI, ustaw zasięg na maksimum (800 m) i rodzaje celów, także neutralne, jeśli mają się liczyć.

## Co sprawdzić

1. **Sama kamera:** podleć do obcego statku na mniej niż 800 m. Ma się pojawić `CEL: TAK`, nazwa, typ i odległość.
2. **Namiar z fotela:** daj kontroler na pasek fotela z akcją `Focus Locked Target`, namierz statek i naciśnij ją. `najdalej` pokaże, z jak daleka to działa.

Argument `reset` zapomina ostatni cel i największą odległość. Odczyt jest co 1,7 s (`Fast` w CONFIG: 6 razy na sekundę).

**Stan:** sprawdzony w grze 2027-01-01: kontroler z kamerą bez działka namierza do 800 m, także neutralnych i swoich.
