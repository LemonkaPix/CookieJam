# Dźwięki CookieJam

Uruchom z katalogu projektu:

```bash
python3 tools/sound_catalog.py
```

Python 3 i standardowa biblioteka wystarczą. Program generuje samodzielny
`outputs/sound-catalog/index.html` z osadzonym WAV/MP3 i otwiera przeglądarkę.
Nie wymaga Unity, serwera ani internetu. `--no-open` zapisuje bez otwierania;
`--output /ścieżka/katalog.html` wybiera plik wynikowy (zostanie nadpisany).

Próbki „W grze” są przypisane do `DutchAudio` w `Assets/_Scenes/DutchGame.unity`.
Poprzednie proceduralne efekty pozostają do porównania. Wyszukiwarka filtruje
wiersze, odtworzenie nowego dźwięku zatrzymuje poprzedni, a suwak reguluje poziom
odsłuchu (domyślnie 80%). Hangar odtwarza się w pętli. Dźwięki ciała pokazują
poziom pierwszej dawki; w grze pisk i serce wzmacniają się wraz z dawkami.
Checkboxy „Gotowe” śledzą przygotowanie materiałów, nie sterują Unity.
Zmiany zapisują się w localStorage dla tej przeglądarki/lokalizacji strony.
Wcześniejszy ręczny wybór ma pierwszeństwo nad stanem początkowym. Przy blokadzie
zapisu strona wyświetla komunikat; przeniesienie HTML może zresetować stan.

## Podłączenie w grze

Pliki pozostają w `Assets/Sounds`; scena przechowuje referencje do ich GUID-ów.
Nie ma kopii w Resources ani ładowania przez ścieżkę w buildzie.

| Zdarzenie | Plik / zachowanie |
|---|---|
| Przesunięcie/rozdanie karty | `card_slide_01.wav` |
| Odłożenie/odrzucenie karty | Losowy `card_place_01.wav`–`03.wav` |
| Dobranie i podniesienie karty | `card_pickup_01.wav` |
| Odkrycie/zakrycie, dama, wynik rundy | `card_flip_01.wav` |
| Zbieranie kart po rundzie | `card_shuffle_01.wav` gra przez animację powrotu kart do talii (2,77 s); pierwsze i kolejne rozdania nie uruchamiają tasowania |
| Podniesienie zasad | `rules_pickup_01.wav` |
| Odłożenie/rzut zasad | `rules_place_01.wav`; rzut ma opóźnienie 0,62 s do lądowania |
| Dutch obu stron | `dutch_bell_01.wav` |
| Wciąganie obu stron | `drug_snort_01.wav`, tempo i wysokość oryginału, gain 1 |
| Przebudzenie | `wake_up_bag_01.wav`, 3,1 s; rewanż wygasza przy 2 s bez zmiany wysokości |
| Prezentacja/usunięcie woreczków | `plastic_rustle_01.wav` |
| Sypanie | `powder_pour_01.wav`, ruch woreczka trwa 0,80 s; gain 0,14 dla każdej z trzech równoczesnych kresek |
| Końcowy upadek gracza i dealerki | Ten sam `table_hit_01.wav`, gain 0,4 |
| Działanie dawki na gracza | `substance_rush_01.wav`, pisk, serce oraz ciężki oddech po 0,35 s |
| Tło gry | `hangar_ambience_01.wav`, pętla stereo; gain 0,45, po dawce 0,30 |
| Muzyka w scenie gry | `the_tick_beneath_the.mp3` (The Tick Beneath the), pętla, domyślnie 35%; gra także w pauzie |

ESC otwiera menu pauzy: Wznów, Restart gry i Wyjdź z gry oraz suwaki Muzyka
i Cała gra (0–100%). Muzyka ma osobne źródło; Cała gra skaluje cały miks,
w tym muzykę. Ustawienia zapisują się w PlayerPrefs przy zamknięciu pauzy,
także przez restart lub wyjście, i obowiązują po kolejnym uruchomieniu.
Pauza zatrzymuje rozgrywkę, dialogi i efekty dźwiękowe; muzyka pozostaje
aktywna do odsłuchu ustawień. Restart przeładowuje DutchGame bez filmu MP4.
Nagranie muzyki skopiowano bez obróbki z dostarczonego `The Tick Beneath the.mp3`.
Jest importowane jako strumieniowany AudioClip. Katalog pokazuje poziom
domyślny 35%, bez odczytu ustawień użytkownika z Unity.

Pisk (8 s), serce (10 s) i oddech (3,72 s) są osobnymi jednorazowymi warstwami.
Uderzenie substancji zaczyna narastać po 0,83 s wciągania, a jego basowy akcent,
pisk, serce i efekty obrazu wchodzą po 1,25 s. Oddech dochodzi 0,35 s później.
Dawki przeciwniczki nie uruchamiają efektów zatrucia gracza. Koniec meczu wygasza
warstwy ciała i hangar; nowy mecz/reset czyści oczekujące korutyny audio i stare
dźwięki. Głośność tła wraca płynnie. Wyłączenie komponentu zatrzymuje źródła.
Wspólne SFX mają stałą wysokość, dzięki czemu nowe zdarzenie nie przestroi
odtwarzanej próbki. Głos ma osobne źródło i dawną zmianę tonu.

Zbieranie kart odbywa się po rozliczeniu zwykłej rundy, tutorialu i końca meczu,
przed odblokowaniem kliknięcia przejścia dalej. Karty lecą po łuku ze stopniowym
startem, rozłożonym na długość nagrania. Wyniki zachowują dane rozegranych rąk.
Odtworzenie talii z odrzuconych kart w trakcie tury nie odtwarza tego dźwięku.
Pisk przy zatruciu ma gain 0,07 / 0,09 / 0,11 dla dawek 1–3, czyli amplitudę
czterokrotnie mniejszą (około −12 dB) niż poprzednio. Odsłuch pierwszej dawki
w katalogu ma ten sam nowy poziom.

Kara/błąd, sygnał przywileju/udanego dopasowania, oszustwo, sylaby głosu i
`dealer_emerge` pozostają proceduralne. `dealer_emerge` trwa 5 s: 1 s narastania
i 4 s wygaszania. Wygrana i przegrana nie mają osobnych jingli.
Próbka dubbingu `DealerAbilityJack_p0_02.mp3` i demonstracyjny `ButtonBeep.mp3`
pozostają materiałami do odsłuchu, nie zastępują dialogów ani przycisków gry.

## Pochodzenie i regeneracja

Dokładne źródła, wycięcia, kanały, poziomy i wyciszenia opisują pliki w
`Assets/Sounds`: `card_sources.json`, `bell_sources.json`, `wake_sources.json`,
`prop_sources.json`, `ambience_sources.json` i `substance_rush_sources.json`.
Wdech to oryginał 1,5–2,75 s z fade 50/150 ms, bez filtrów/normalizacji.
Hangar to 30 s stereo z fragmentu 10–42 s, z 2 s przenikania końca w początek.
Pozostałe pliki są mono PCM16 / 44,1 kHz. Ich poziomy różnią się zgodnie
z metadanymi. Głośności Unity opisuje `DutchAudio`; kopię dla katalogu zawierają
parametry wierszy i `RUNTIME_GAINS`.

```bash
python3 tools/generate_substance_rush.py
python3 tools/sound_catalog.py
```

Generator uderzenia substancji tworzy autorski efekt 2,8 s: narastający szum,
basowe uderzenie po 0,42 s i rozmyty ogon z odbiciami. Nie wymaga nagrań
zewnętrznych ani zależności. Nadpisuje WAV i opis syntezy.

Po zmianach materiałów aktualizuj referencje sceny i katalog. Po zmianach
syntezy aktualizuj jej port w Pythonie. Referencje proceduralne używają precyzji
Pythona i PCM16, dlatego nie są nagraniami z Unity. Rytm sylab głosu jest
przykładem, nie odtworzeniem konkretnego dialogu. Katalog nie symuluje miksu
równoczesnych zdarzeń ani czasów animacji. Nie wykonano testów, lintowania,
buildu ani odsłuchu integracji w Unity; poziomy i synchronizacja wymagają oceny
podczas ręcznej rozgrywki.
