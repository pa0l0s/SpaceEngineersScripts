# WelderDroneBase

Skrypt na stację z projektorem, z której dron spawający buduje statek. Wie, których bloków z projekcji brakuje, sprawdza to z licznikiem projektora i wysyła dronowi (`src/WelderDrone`) następny blok razem ze stroną, z której ma podlecieć.

## Wgranie do gry

1. Na PC: `python tools/bplist.py "Space Hydro Minner" "Large BP Station"`. Lista z planem budowy jest w schowku.
2. Na stacji: PB -> Custom Data, skasuj starą treść, wklej listę, OK.
3. Na PC: `python tools/pbmin.py src/WelderDroneBase/Program.cs`, wklej skrypt do tego PB, Recompile.

Najpierw lista, potem skrypt: skrypt czyta listę tylko przy starcie i Recompile. PB musi być na tym samym gridzie co projektor. Nic nie wpisujesz w nazwy bloków.

Na starcie skrypt sam włącza `Keep Projection`, antenę stacji (2 km), beacon stacji, jeśli jest (1 km), i ustawia baterie stacji na Auto. Bloków budowanego statku nie rusza.

## Panel

| Napis | Znaczenie |
|---|---|
| `lista wczytana, postaw pierwszy blok` | na pustej budowie nie da się sprawdzić, czy pozycje się zgadzają |
| `LISTA OK` | liczba brakujących bloków jest taka sama jak w projektorze |
| `LISTA NIE PASUJE, nie buduj` | inna. Zrób listę od nowa z tego blueprintu, który jest w projektorze |
| `Niedospawane` | bloki z terminalem, które stoją, ale nie są skończone. **Pancerza i przenośników to nie obejmuje**, gra nie mówi skryptowi, czy są dospawane |
| `INNY BLOK W TYM MIEJSCU` | trzeba go zeszlifować |
| `BEZ DOJSCIA DLA DRONA` | obok nie ma miejsca na drona, zespawaj ręcznie |

`Do postawienia teraz: 4 (projektor: 4)`: obie liczby powinny być takie same.

Buduje jeden dron naraz, ten, który pierwszy poprosi. Następny przejmuje budowę, gdy tamten milczy 60 s.

`Dron: spawa ...` / `leci` / `nie melduje pracy`: ostatni meldunek drona. Komenda `reset` w PB kasuje zapamiętane niedospawane i nieudane bloki.

## Plan budowy

`bplist.py` rozbiera na PC gotowy statek blok po bloku, zawsze taki, do którego jest wolna droga szerokości 3 bloków (dron ma 1, `Clear` = 1 z każdej strony) i na którym nic już nie wisi. Odwrócona kolejność to plan budowy.

- Plan zależy od stacji. Po przesunięciu projekcji albo przebudowie stacji zapisz jej blueprint jeszcze raz, zrób nową listę i kliknij Recompile.
- Gdy blueprint stacji ma w projektorze inny statek, lista i tak powstaje, z ostrzeżeniem. Plan jest wtedy liczony dla starego przesunięcia. Jeśli statek się tam nie mieści, lista jest bez planu.
- Spawarka stawia też sąsiednie bloki, których dotyka, więc kolejność w praktyce odbiega od planu. Skrypt wybiera wtedy stronę, z której dotknie ich najmniej, i pilnuje, żeby dokończyć też ten postawiony przy okazji pancerz.
- Kamerę dron spawa od strony, w którą ona patrzy, i wjeżdża spawarką 1,6 m w głąb jej bloku. Zostaw przed kamerą wolne miejsce.
- Wieżyczkę Gatling i rakietową (duża siatka, 3x3x3) dron spawa tylko z góry, środkiem. Gdy już stoi, zjeżdża spawarką w głąb: 2,6 m przy zwykłym Gatlingu, 1,8 m przy Gatlingu Reskin i zwykłej rakietowej. Sam dron przesuwa się o 0,5 m więcej, bo zaczyna pół metra nad blokiem. Budowany model wieżyczki kończy się daleko pod górną ścianą obszaru 3x3x3. Zostaw nad nią wolne miejsce.
- W dziurę głęboką na jeden blok dron też wchodzi, bo spawarka ma tylko 1,5 m szerokości.
- **Licz się z tym, że kilka bloków dokończysz ręcznie.** W symulatorze zwykle 2-3, w najgorszym przebiegu 10 ze 172. Bloki bez dojścia skrypt wypisze w `BEZ DOJSCIA DLA DRONA`.
- Bez podania stacji lista nie ma planu, a skrypt układa kolejność sam, warstwami. Dla Minnera zabudowuje wtedy 5 bloków.

## Stan

W symulatorze: 172 ze 172 bloków w kolejności z planu, każdy miał na czym wisieć i wolną drogę; 40 losowych obrotów i przesunięć projektora z 60 postawionymi blokami; ucięta, pusta i obca lista. **W grze** (2026-12-27): `LISTA OK` po 3 blokach postawionych ręcznie. Współpraca z dronem na razie tylko w symulatorze.

## Obciążenie serwera

Gdy dron nie spawa od 90 s, stacja zwalnia z 6 uruchomień na sekundę do jednego na ok. 1,7 s. Wraca do pełnego tempa, gdy dron zacznie spawać. Zmiany postawione ręcznie zauważa wtedy po ok. 30-60 s.
