# OrbitDrone + OrbitDroneBase

Dwa skrypty PB dla drona `OneDirectionThrustDrone_1` (ciąg tylko w jedną stronę) i jego statku matki. Dron pilnuje statku: startuje z portu, krąży wokół wroga i strzela z dwóch gatlingów na rotorach, wraca na ładowanie, dokuje tyłem. Gdy nie może wrócić, wysadza się głowicą. Projekt: `docs/superpowers/specs/2026-12-26-orbit-drone-design.md`.

## Wgranie do gry

1. Statek matka: `python tools/pbmin.py src/OrbitDroneBase/Program.cs`, potem PB -> Edit -> Ctrl+V -> Check Code -> OK.
2. Dron: `python tools/pbmin.py src/OrbitDrone/Program.cs`, tak samo do PB drona.
3. Statek matka potrzebuje: Small Inset Connector (port), anteny z włączonym nadawaniem, kokpitu albo Remote Control na tym samym gridzie co port. Przy kilku małych connectorach dopisz `[Dron]` do nazwy portu.
4. Dron i statek muszą mieć tego samego właściciela albo frakcję. Inaczej radio nie przejdzie, a czujnik nie rozpozna swoich.
5. Opcjonalnie: LCD z `[DronLCD]` w nazwie na statku pokazuje stan drona.

## Komendy

Wpisujesz je w PB statku matki (idą radiem) albo w PB drona.

- `dock` - wróć do portu. Tak sprowadzasz drona zbudowanego w kosmosie.
- `attack` - startuj i szukaj wroga. Po 60 s bez celu wraca.
- `stop` - zgaś silniki i czekaj. Dron dryfuje.
- `auto` - przełącza samodzielny start na widok wroga (domyślnie włączony).
- `safe` - przełącza samozniszczenie. **Na pierwsze testy włącz `safe`.**
- `boom` - samozniszczenie teraz. Nie działa bliżej niż 55 m od portu, przy swoich i z włączonym `safe`.

## Co skrypt ustawia sam przy rekompilacji

- **Czujnik:** 50 m w każdą stronę, wykrywa własne i sojusznicze gridy oraz graczy. Gdy coś widzi, dron nie wybucha.
- **Głowica:** rozbrojona, licznik 30 s. W locie skrypt ją uzbraja i co sekundę cofa licznik; gdy PB padnie, wybucha sama.
- **Antena:** włączona, nadaje, zasięg co najmniej 3,5 km.
- **CTC:** cele = małe i duże gridy oraz postacie, bez neutralnych; odchylenie 1,5°. AI włącza się na czas walki.

Kamer i bloku Defensive AI skrypt nie używa. Kamery zostają do podglądu.

## Kiedy wraca, kiedy wybucha

| Wraca do portu | Wybucha |
|---|---|
| bateria 25% | zniszczony żyroskop, connector albo Remote Control |
| brak amunicji albo działek | oba silniki zniszczone |
| jeden silnik uszkodzony | prąd nie starczy na powrót |
| 2 km od portu | 3 km od portu |
| 20 s bez sygnału portu | PB albo prąd padł (po 30 s) |

Bliżej niż 55 m od portu i przy swoich (czujnik) dron zamiast wybuchu gaśnie i zgłasza `AWARIA`. Wybuchnie, gdy oddryfuje.

Te blokady pilnuje skrypt, więc działają tylko przy sprawnym PB. Gdy PB padnie w locie, licznik głowicy już biegnie i nic go nie zatrzyma, także przy statku. Gdy PB padnie przy swoich (licznik stoi), dron nie wybuchnie wcale.

`boom` przy włączonym `safe` jest odrzucany. Dron, który zepsuł się przy włączonym `safe` (stan `AWARIA`), wybuchnie po wyłączeniu `safe` - jeśli ma zostać, daj najpierw `stop`.

## Pierwsze testy w grze

Z włączonym `safe`, z drona zbudowanego w kosmosie 100-200 m od statku:

1. Wgraj oba skrypty. PB statku ma pokazać nazwę portu i stan drona, a nie `Dron: cisza`.
2. `dock`. Dron ma obrócić się i ruszyć w stronę statku. **Jeśli kręci się albo ucieka: `stop` i zmień `AttitudeSign` na `1`.**
3. Patrz na ostatnie metry: czy trafia w port i czy płomienie nie niszczą kadłuba.
4. W porcie: czy ładuje baterie i czy gatlingi dostają amunicję.
5. `attack` bez wroga: wyjazd, 60 s czekania, powrót.
6. Z wrogiem (np. wrak z innym właścicielem 500 m dalej): czy CTC łapią cel i strzelają na orbicie.
7. Na końcu wyłącz `safe` i sprawdź `boom` z dala od statku.

## Sprawdzone

- Symulator: dokowanie do stojącego i lecącego statku, pełna akcja, awarie żyroskopu, silnika, PB i radia.
- W grze (2026-12-26): `dock` z drona zbudowanego w kosmosie - doleciał i zadokował prawidłowo, `AttitudeSign = -1` jest dobry.
- W grze (2026-12-26): `attack` bez wroga - wyjazd z portu, czekanie, powrót i dokowanie.
- W grze jeszcze nie: walka z wrogiem, ładowanie w porcie, `boom`.
