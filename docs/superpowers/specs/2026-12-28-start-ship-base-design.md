# StartShipBase - projekt (krótki)

Data: 2026-12-28. Zatwierdzony przez Pawła w rozmowie ("TAK").

## Po co

`PaoloStartShip` został przebudowany na stację (`PaoloStartShipBase`, grid `IsStatic`). Skrypt ma dalej obsługiwać wszystko, co robił na statku, razem z ostatnimi zmianami dla dronów z małymi connectorami, ale bez latania. Doszły Safe Zone i więcej przemysłu (druga rafineria, duży kontener, więcej modułów).

## Cele

- porty dla dronów i statków (pełne i małe), naprawa i odbudowa przez drona, w aktualnej wersji modułów
- generator, reaktor, butle, kabina, oszczędzanie prądu, algi, jedzenie, ekrany
- zapas komponentów, podział kolejki, opróżnianie; stan rafinerii i assemblerów na ekranie
- podgląd Safe Zone: wł./wył., chipy, godziny, alarm

## Poza zakresem

- szukanie słońca, żyroskop, droga hamowania, ucieczka AI, postój przy dokowaniu
- sterowanie strefą i przenoszenie chipów (skrypt tylko czyta)

## Podejścia

1. **Osobny projekt `src/StartShipBase`, kopia `Program.cs` z wyciętym lotem, wspólne `src/Modules`** - wybrane. StartShip zostaje nietknięty, a porty i naprawy są w modułach, więc poprawki tam trafiają do obu. Koszt: poprawki w `Program.cs` (produkcja, ekrany) trzeba robić w dwóch miejscach.
2. Jeden plik z przełącznikiem statek / baza - odpada: StartShip ma 99,9 z 100 tys. znaków po minifikacji.
3. Wydzielenie reszty `Program.cs` do modułów wspólnych - większa przebudowa działającego skryptu, bez potrzeby na teraz.

## Decyzje wykonawcy (nie Pawła)

- `ZoneChipHours = 1` (pliki gry: 1 chip na 60 min), `ZoneAlarmH = 12`. PB nie odczyta ustawienia serwera ani czasu do następnego chipa.
- Stan strefy z właściwości terminala `SafeZoneCreate`; gdy jej nie ma, działający blok liczy się jako włączona strefa.
- Stacja daje zgodę na dokowanie bez warunku kokpitu; po zamianie w statek wracają warunki statku.
- Ekran środkowy kokpitu: PRODUKCJA zamiast LOT. Kafelek silnika na ekranie gazu zastąpiony chipem strefy. Ekran SLONCE: sama moc paneli.
- Stary `Storage` StartShip jest czytany raz, żeby włączyć bloki wyłączone przez stary skrypt.
- Sensor: zasięg baza + 2,5 m, bez wykrywania małych statków.

## Sprawdzenie

Build pełny i zminifikowany (`LangVersion=6`), kompilator gry z listą dozwolonych typów. W grze nie uruchomiony; symulator StartShip tej wersji nie obejmuje.
