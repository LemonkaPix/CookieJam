#!/usr/bin/env python3
"""Offline sound catalogue. Run with Python 3; no third-party packages required.

Synth formulas and seeded System.Random ported from DutchAudio.cs. This is a
reference rendering, not a Unity recording: Python uses double precision and
the preview fixes pitch instead of reproducing runtime pitch randomisation.
"""

import argparse
import base64
import html
import io
import math
from pathlib import Path
import struct
import wave
import webbrowser


ROOT = Path(__file__).resolve().parents[1]
RATE = 44100
TAU = 2 * math.pi


class SeededRandom:
    """Subtractive seeded System.Random sequence used by Unity/Mono."""

    def __init__(self, seed):
        self.values = [0] * 56
        mj = 161803398 - abs(seed)
        self.values[55] = mj
        mk = 1
        for i in range(1, 55):
            slot = (21 * i) % 55
            self.values[slot] = mk
            mk = mj - mk
            if mk < 0:
                mk += 2147483647
            mj = self.values[slot]
        for _ in range(4):
            for i in range(1, 56):
                self.values[i] -= self.values[1 + (i + 30) % 55]
                if self.values[i] < 0:
                    self.values[i] += 2147483647
        self.index, self.partner = 0, 21

    def next(self):
        self.index = self.index % 55 + 1
        self.partner = self.partner % 55 + 1
        value = self.values[self.index] - self.values[self.partner]
        if value == 2147483647:
            value -= 1
        if value < 0:
            value += 2147483647
        self.values[self.index] = value
        return value / 2147483647

    def noise(self):
        return self.next() * 2 - 1


def clamp(value, low=0.0, high=1.0):
    return max(low, min(high, value))


def smooth(value):
    value = clamp(value)
    return value * value * (3 - 2 * value)


# id, Polish name, use, material to find, duration, game volume, RNG seed
SOUNDS = [
    ("card_slide", "Szuranie karty", "Rozdawanie, dobieranie, przesuwanie i podgląd kart.",
     "4–6 krótkich szelestów karty przesuwanej po blacie.", .14, .35, 101),
    ("card_place", "Odłożenie karty", "Odrzucanie, wymiany, odkładanie kart.",
     "3–5 lekkich pacnięć papierowej karty o stół.", .08, .45, 202),
    ("dutch_bell", "Dzwonek Dutch", "Ogłoszenie Dutch przez obie strony.",
     "Mosiężny dzwonek recepcyjny z naturalnym wybrzmieniem.", 1.15, .65, 0),
    ("penalty", "Sygnał kary", "Błędne dopasowanie, nieudany Dutch, obecnie też upadki.",
     "Krótki, niski, nieprzyjemny akcent.", .35, .45, 0),
    ("ability", "Przywilej / sukces", "Walet, dama, udane dopasowanie.",
     "Krótki, czytelny akcent pasujący do mrocznego klimatu.", .45, .45, 0),
    ("dealer_cheat", "Oszustwo przeciwniczki", "Trzy rodzaje jawnego oszustwa i miganie lampy.",
     "Złowrogi basowy akcent z elektrycznym trzaskiem.", .85, .60, 666),
    ("drug_snort", "Wciągnięcie proszku", "Kara obu stron po przegranej rundzie.",
     "Krótki, mocny wdech nosem; wariant gracza i przeciwniczki.", .55, .55, 420),
    ("wake_up", "Przebudzenie", "Wstęp i przebudzenie po przegranej.",
     "Ciężki oddech, przytłumiony pomruk i delikatny pisk w uszach.", 1.45, .45, 515),
    ("dealer_emerge", "Pojawienie się przeciwniczki", "Wyłonienie z ciemności we wstępie.",
     "Niski dźwięk grozy: 1 s narastania i 4 s łagodnego wygaszania.", 5.0, .52, 616),
    ("plastic_rustle", "Szelest woreczków", "Prezentacja i usuwanie woreczków.",
     "3–4 warianty szelestu cienkiej folii.", .34, .40, 717),
    ("powder_pour", "Sypanie proszku", "Usypywanie sześciu kresek na stole.",
     "Delikatne przesypywanie drobnego, suchego materiału.", .44, .42, 818),
]

# Prepared material means ready to import/use, not connected to Unity playback.
PREPARED = {
    "card_slide": ("card_slide_01.wav",),
    "card_place": ("card_place_01.wav", "card_place_02.wav", "card_place_03.wav"),
    "dutch_bell": ("dutch_bell_01.wav",),
    "drug_snort": ("drug_snort_01.wav",),
    "wake_up": ("wake_up_bag_01.wav",),
    "plastic_rustle": ("plastic_rustle_01.wav",),
    "powder_pour": ("powder_pour_01.wav",),
    "Tasowanie talii": ("card_shuffle_01.wav",),
    "Podniesienie zasad": ("rules_pickup_01.wav",),
    "Podniesienie karty": ("card_pickup_01.wav",),
    "Obrócenie karty": ("card_flip_01.wav",),
    "Odłożenie / rzut zasad": ("rules_place_01.wav",),
    "Upadek przeciwniczki": ("table_hit_01.wav",),
    "Uderzenie gracza o stół": ("table_hit_01.wav",),
    "Wnętrze hangaru": ("hangar_ambience_01.wav",),
    "Oddech po dawce": ("heavy_breath_01.wav",),
    "Pisk / szum w uszach": ("tinnitus_01.wav",),
    "Bicie serca": ("heartbeat_01.wav",),
    "Uderzenie substancji": ("substance_rush_01.wav",),
    "Podkład napięcia": ("the_tick_beneath_the.mp3",),
}

LOOP_PREVIEWS = {"hangar_ambience_01.wav", "the_tick_beneath_the.mp3"}

# Unity call-site/source gains; body layers show the first-dose level.
RUNTIME_GAINS = {
    "card_pickup_01.wav": .35, "card_flip_01.wav": .35, "card_shuffle_01.wav": .35,
    "plastic_rustle_01.wav": .40, "powder_pour_01.wav": .14, "drug_snort_01.wav": 1.0,
    "substance_rush_01.wav": .50, "hangar_ambience_01.wav": .45,
    "heavy_breath_01.wav": .45, "tinnitus_01.wav": .07, "heartbeat_01.wav": .40,
    "the_tick_beneath_the.mp3": .35,
}


def synthesize(kind, duration, seed=0, voice=0):
    """Render the current C# formulas, before PlayOneShot volume and pitch."""
    rng = SeededRandom(seed)
    count = int(RATE * duration)
    lp = lp2 = prev = 0.0
    result = []
    for i in range(count):
        t, n = i / RATE, i / count
        if kind == "card_slide":
            lp += (rng.noise() - lp) * .25
            value = lp * math.sin(n * math.pi) * math.exp(-n * 3.5) * .75
        elif kind == "card_place":
            thud = math.sin(TAU * (145 - t * 600) * t)
            snap = rng.noise() * math.exp(-t * 140) * .4
            value = (thud * .65 + snap) * math.exp(-t * 55)
        elif kind == "dutch_bell":
            value = sum(math.sin(TAU * f * t) * a * math.exp(-t * d)
                        for f, a, d in zip((1046.5, 2093, 3160, 4210),
                                           (.5, .28, .16, .08), (3.2, 4.8, 7.5, 11)))
            value *= clamp(t / .004)
        elif kind == "penalty":
            value = clamp((math.sin(TAU * 155 * t) + math.sin(TAU * 146 * t)) * .7,
                          -.7, .7) * math.exp(-t * 6) * .55
        elif kind == "ability":
            value = math.sin(TAU * 659.25 * t) * math.exp(-t * 9) * .4
            if t > .07:
                value += math.sin(TAU * 987.77 * (t - .07)) * math.exp(-(t - .07) * 7) * .45
        elif kind == "dealer_cheat":
            crackle = rng.noise() * .35 if i % 750 < 90 else 0
            value = (math.sin(TAU * 82.4 * t) * .45 + math.sin(TAU * 116.5 * t) * .38
                     + math.sin(TAU * 50 * t) * .25 + crackle)
            value = clamp(value * clamp(t / .03) * math.exp(-t * 2.2), -.9, .9)
        elif kind == "drug_snort":
            lp += (rng.noise() - lp) * (.18 + (.42 - .18) * n)
            lp2 += (lp - lp2) * .08
            env = math.sin(math.pi * n ** .65) * math.exp(-n * 1.4)
            thump = math.sin(TAU * 58 * t) * math.exp(-(n - .55) * 12) * .45 if n > .55 else 0
            value = clamp((lp - lp2) * 1.55 * env * .85 + thump, -.9, .9)
        elif kind == "wake_up":
            lp += (rng.noise() - lp) * .06
            rumble = math.sin(TAU * (62 - n * 14) * t) * .35
            ring = math.sin(TAU * 1950 * t) * math.exp(-n * 3.8) * .045
            env = math.sin(math.pi * n ** .7) * math.exp(-n * .8)
            value = clamp((rumble + lp * .55 + ring) * env, -.8, .8)
        elif kind == "dealer_emerge":
            lp += (rng.noise() - lp) * .09
            env = smooth(n / .2) * (1 - smooth((n - .2) / .8))
            value = (math.sin(TAU * 55 * t) * .42 + math.sin(TAU * 82.41 * t) * .25
                     + math.sin(TAU * 130.81 * t) * .14 + lp * .18)
            value = clamp(value * env * .85, -.85, .85)
        elif kind == "plastic_rustle":
            white = rng.noise()
            hp, prev = white - prev * .82, white
            crinkle = .35 + .65 * abs(math.sin(n * math.pi * 7.5)) ** 1.8
            value = clamp(hp * crinkle * math.sin(math.pi * n) * math.exp(-n * 1.3) * .52, -.8, .8)
        elif kind == "powder_pour":
            lp += (rng.noise() - lp) * .45
            lp2 += (lp - lp2) * .18
            grain = (lp - lp2) * (.7 + .3 * rng.next())
            value = clamp(grain * smooth(n / .18) * (1 - smooth((n - .72) / .28)) * .72, -.8, .8)
        elif kind == "voice":
            frequency = (92, 100, 108, 96, 115, 86)[voice] * (1 - n * .14)
            formant = (260, 320, 290, 360, 240, 310)[voice]
            glottal = (math.sin(TAU * frequency * t) + .45 * math.sin(TAU * frequency * 2 * t)
                       + .22 * math.sin(TAU * formant * t))
            lp += (rng.noise() - lp) * .14
            value = (math.tanh(glottal * 1.15) * .62 + lp * .28) * math.sin(math.pi * n ** .72) * .72
        else:
            raise ValueError(f"Unknown sound: {kind}")
        result.append(value)
    return result


def wav_uri(samples, volume, pitch=1.0):
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        # Changing sample rate reproduces fixed AudioSource.pitch without a DSP dependency.
        audio.setframerate(round(RATE * pitch))
        audio.writeframes(b"".join(struct.pack("<h", round(clamp(x * volume, -1, 1) * 32767))
                                   for x in samples))
    return "data:audio/wav;base64," + base64.b64encode(buffer.getvalue()).decode("ascii")


EXTRAS = [
    ("Tasowanie talii", "Animowane zbieranie kart na stos po zakończeniu rundy.", "Brak efektu", (), "Tasowanie papierowych kart, 2–3 warianty."),
    ("Podniesienie karty", "Dobranie ze stosu i uniesienie karty do podglądu.", "Wspólny efekt kart", ("card_slide",), "Krótki szelest podnoszonej karty."),
    ("Obrócenie karty", "Odkrywanie, zakrywanie, podgląd i ujawnienie wyniku.", "Wspólny efekt kart", ("card_slide",), "Krótki szelest obracanej karty."),
    ("Podniesienie zasad", "Otwarcie kartki z zasadami.", "Wspólny efekt kart", ("card_slide",), "Szelest podnoszonej kartki."),
    ("Odłożenie / rzut zasad", "Zamknięcie zasad lub rzut po tutorialu.", "Wspólne efekty kart", ("card_place", "card_slide"), "Szelest papieru i lekkie uderzenie o blat."),
    ("Udane dopasowanie", "Poprawne zrzucenie pasującej karty.", "Wspólny sygnał przywileju", ("ability",), "Krótki sygnał poprawnego dopasowania."),
    ("Upadek przeciwniczki", "Trzecia przegrana przeciwniczki.", "Obecnie sygnał kary", ("penalty",), "Wspólny efekt uderzenia o stół, taki sam jak u gracza."),
    ("Uderzenie gracza o stół", "Trzecia przegrana gracza.", "Obecnie sygnał kary", ("penalty",), "Wspólny efekt uderzenia o stół, taki sam jak u przeciwniczki."),
    ("Uderzenie substancji", "Zaburzenia obrazu po dawce.", "Brak osobnego efektu", (), "Propozycja syntezowana: narastający szum, niski puls i rozmyte wybrzmienie (2,8 s)."),
    ("Bicie serca", "Narastające zatrucie.", "Brak osobnej warstwy", (), "Przytłumione bicie serca do zapętlenia."),
    ("Pisk / szum w uszach", "Zatrucie i utrata przytomności.", "Brak osobnej warstwy", (), "Pisk z narastającym szumem; delikatny pisk jest już w przebudzeniu."),
    ("Oddech po dawce", "Powrót znad stołu.", "Brak efektu", (), "Ciężki wydech / oddech po wciągnięciu."),
    ("Kliknięcie interfejsu", "Tutorial, koniec tury, pominięcie przywileju.", "Brak podłączenia w grze", (), "Dyskretny klik; plik ButtonBeep w paczce jest tylko materiałem demo."),
    ("Wnętrze hangaru", "Tło całej rozgrywki.", "Opcjonalne tło — brak", (), "Zapętlony szum dużej pustej hali, wiatr i rezonans."),
    ("Brzęczenie lampy", "Tło elektryczne przy stole.", "Opcjonalne tło — brak", (), "Ciche brzęczenie; trzaski oszustwa są już w dealer_cheat."),
    ("Odgłosy budynku", "Sporadyczne akcenty otoczenia.", "Opcjonalne tło — brak", (), "Skrzypnięcia metalu, stuki konstrukcji i podmuchy."),
    ("Podkład napięcia", "Tło sceny gry i menu pauzy.", "Muzyka podłączona", (), "The Tick Beneath the; osobna regulacja głośności muzyki pod ESC."),
]


def player(uri, label, volume=1, loop=False):
    loop_attribute = " loop" if loop else ""
    return (f'<label class="sample">{html.escape(label)}'
            f'<audio controls preload="none" data-volume="{volume}" src="{uri}"{loop_attribute}></audio></label>')


def prepared_preview(key, volume=1):
    filenames = PREPARED.get(key, ())
    ready = bool(filenames) and all((ROOT / "Assets/Sounds" / f).is_file() for f in filenames)
    preview = ""
    for filename in filenames:
        path = ROOT / "Assets/Sounds" / filename
        if path.is_file():
            mime = "audio/mpeg" if path.suffix.lower() == ".mp3" else "audio/wav"
            uri = f"data:{mime};base64," + base64.b64encode(path.read_bytes()).decode("ascii")
            loop = filename in LOOP_PREVIEWS
            label = f"W grze · {filename}" + (" · pętla" if loop else "")
            preview += player(uri, label, RUNTIME_GAINS.get(filename, volume), loop)
    return preview, ready


def row(name, use, status, material, preview, ready=False, row_id=None):
    identity = html.escape(row_id or name, quote=True)
    checked = " checked" if ready else ""
    checkbox = (f'<td><label><input type="checkbox" class="ready" data-key="{identity}"{checked}>'
                ' Gotowe</label></td>')
    return ("<tr>" + checkbox + "".join(f"<td>{html.escape(value)}</td>" for value in (name, use, status, material))
            + f"<td>{preview or '<span class=muted>Brak aktualnego dźwięku do odsłuchu</span>'}</td></tr>")


def table(title, rows):
    return (f"<section><h2>{html.escape(title)}</h2><div class=scroll><table>"
            "<thead><tr><th>Gotowe</th><th>Dźwięk / plik</th><th>Kiedy</th><th>Aktualny stan</th>"
            "<th>Czego szukać</th><th>Obecny dźwięk</th></tr></thead><tbody>"
            + "".join(rows) + "</tbody></table></div></section>")


def build_page():
    previews = {}
    rows = []
    for key, name, use, material, duration, volume, seed in SOUNDS:
        uri = wav_uri(synthesize(key, duration, seed), volume)
        previews[key] = uri
        label = "Poprzednia synteza" if key in PREPARED else "Obecnie w grze"
        preview = player(uri, f"{label} · {duration:g} s")
        replacement, ready = prepared_preview(key, volume)
        preview += replacement
        status = "Nagranie podłączone w DutchGame.unity" if ready else "Synteza proceduralna"
        rows.append(row(f"{name} · {key}", use, status, material, preview, ready, key))
    voice_samples = [synthesize("voice", .058, 900 + index * 37, index) for index in range(6)]
    voices = "".join(player(wav_uri(samples, .25, .96), f"Sylaba {index + 1}")
                     for index, samples in enumerate(voice_samples))
    # A short demonstration of repeated ticks, not a recording of a dialogue line.
    sequence = []
    for index in (0, 2, 1, 4, 3, 5, 2, 0, 4, 1, 5, 3):
        sequence.extend(voice_samples[index])
        sequence.extend([0.0] * int(RATE * .04))
    for tone, pitch, volume in (("Normalny", .96, .25), ("Złowrogi", .88, .25),
                                ("Kpiący", 1.06, .25), ("Oszustwo", .76, .34)):
        voices += player(wav_uri(sequence, volume, pitch), f"Przykład rytmu · {tone}")
    rows.append(row("Głos przeciwniczki · dealer_voice_01…06", "Odgłosy podczas pisania dialogu.",
                    "6 sylab; 4 tony głosu", "6 krótkich chropowatych sylab / pomruków.", voices))
    sections = table("01 · Dźwięki już obsługiwane przez grę", rows)
    extra_rows = []
    for name, use, status, keys, material in EXTRAS:
        label = "Poprzedni efekt" if name in PREPARED else "Obecnie"
        preview = "".join(player(previews[key], f"{label}: {key}") for key in keys)
        replacement, ready = prepared_preview(name, .4)
        if ready:
            status = "Nagranie podłączone w DutchGame.unity"
        extra_rows.append(row(name, use, status, material, preview + replacement, ready))
    sections += table("02 · Dodatkowe efekty i opcjonalne tło", extra_rows)
    recordings = []
    for relative, name, use in (
        ("Assets/Resources/Dialogue/DealerAbilityJack_p0_02.mp3", "Próbka dubbingu", "Plik w Resources; niepodłączony do dialogów."),
        ("Assets/Packages/SimpleSoundManager/ButtonBeep.mp3", "ButtonBeep — demo", "Materiał paczki demo; niepodłączony do HUD gry."),
    ):
        path = ROOT / relative
        preview = ""
        if path.is_file():
            uri = "data:audio/mpeg;base64," + base64.b64encode(path.read_bytes()).decode("ascii")
            preview = player(uri, "Oryginalny plik", .5)
        recordings.append(row(name, use, "Plik istnieje" if preview else "Pliku nie ma na dysku",
                              relative, preview))
    sections += table("03 · Istniejące nagrania (nie są używane w rozgrywce)", recordings)
    return PAGE.replace("<!-- TABLES -->", sections)


PAGE = """<!doctype html>
<html lang="pl"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>CookieJam · Katalog dźwięków</title>
<style>
:root{color-scheme:dark;font:16px/1.5 system-ui,sans-serif;background:#151817;color:#ecede8}
body{max-width:1600px;margin:auto;padding:32px}h1{font-size:36px;margin-bottom:8px}
h2{font-size:22px;margin-top:40px}p{max-width:1050px;color:#c3c9c1}
.tools{display:flex;gap:14px;flex-wrap:wrap;align-items:center;margin:24px 0}
input[type=search]{flex:1;min-width:220px}input,button{font:inherit;padding:10px 14px;border:1px solid #536259;border-radius:6px;background:#232c26;color:inherit}
button{cursor:pointer}table{width:100%;border-collapse:collapse;font-size:14px}th{text-align:left;color:#c7e6ac;background:#263226}
th,td{padding:16px;vertical-align:top;border-bottom:1px solid #394038}td:nth-child(2){font-weight:600;min-width:170px}
td:first-child{white-space:nowrap}td:nth-child(5){min-width:200px}td:last-child{min-width:285px}tr:hover{background:#1d2520}
input[type=checkbox]{accent-color:#b6df8e}tr.done td:nth-child(2){color:#b6df8e}
.scroll{overflow-x:auto}.sample{display:block;font-size:12px;color:#b9c9b0;margin-bottom:10px}
audio{display:block;width:280px;height:36px;margin-top:5px}.muted{color:#9ba59c}
[hidden]{display:none!important}@media(max-width:700px){body{padding:16px}h1{font-size:28px}}
</style>
<h1>CookieJam / katalog dźwięków</h1>
<p>Posłuchaj obecnego efektu i sprawdź, jakiego zamiennika szukać. Materiały bez obecnego dźwięku
są oznaczone w tabeli. Wszystko działa lokalnie i bez internetu.</p>
<p><strong>Nowe nagrania są podłączone w grze.</strong> Checkboxy oznaczają przygotowane materiały;
nie włączają ani nie wyłączają efektów Unity. Nowe nagrania WAV pochodzą z Assets/Sounds
i są przypisane w DutchGame.unity; pozostałe efekty są opisane jako synteza proceduralna. Przebudzenie zawiera
szelest torby, przytłumiony szum i odległe stuki oraz zanikający pisk w głowie (3,1 s).
To miks wstępu. Osobny pisk przy zatruciu, ciężki oddech i serce są dostępne w sekcji dodatkowej.
Hangar ma 30-sekundowy odsłuch w pętli; pozostałe nowe warstwy odtwarzają się jednokrotnie.
Poprzednie efekty proceduralne pozostają do porównania. Warstwy ciała prezentują głośność
pierwszej dawki; w grze serce i pisk wzmacniają się przy kolejnych dawkach.
Checkboxy można zmieniać; wybory zapisują się w tej przeglądarce dla tej lokalizacji strony.
Po przeniesieniu HTML lub wyczyszczeniu danych wrócą wartości początkowe.</p>
<p>Efekty zwycięstwa i przegranej usunięto z gry oraz katalogu. Zakończenie tutorialu
również nie uruchamia sygnału wyniku. Sygnały błędu i kary pozostają przy swoich zdarzeniach.</p>
<p id="save-status" role="status" class="muted"></p>
<p><strong>Odsłuch referencyjny syntezy:</strong> efekty odtworzono z formuł DutchAudio.cs (44 100 Hz,
z tymi samymi ziarnami generatora szumu i głośnościami wywołań). To nie jest nagranie z Unity:
precyzja obliczeń i stała wysokość zamiast losowych zmian mogą dać drobne różnice.
Głos zawiera sześć pojedynczych sylab oraz przykłady rytmu w czterech tonach.
Przykłady rytmu nie odtwarzają konkretnej kwestii dialogowej.</p>
<div class="tools"><input type="search" aria-label="Szukaj dźwięku" placeholder="Szukaj: karty, upadek, hangar…">
<button id="stop">Zatrzymaj odsłuch</button><label>Głośność <input id="volume" aria-label="Głośność odsłuchu" type="range" min="0" max="1" step="0.05" value="0.8"></label></div>
<!-- TABLES -->
<p>Pełny dubbing jest osobnym zakresem: nagrania tekstów lines, warmedLines i intoxicatedLines
z Assets/Resources/Dialogue/dealer_dialogue.json. Obecny system korzysta z sylab, a nie nagrań kwestii.
Katalog sam nie zmienia gry; przypisania nagrań są zapisane w scenie Unity. Po zmianie syntezy w Unity trzeba
uaktualnić port w tools/sound_catalog.py i ponownie wygenerować tę stronę.</p>
<script>
const audios = [...document.querySelectorAll('audio')];
const volume = document.querySelector('#volume');
for (const box of document.querySelectorAll('.ready')) {
  const key = 'cookiejam-sounds-ready-v1:' + box.dataset.key;
  try {
    const saved = localStorage.getItem(key);
    if (saved !== null) box.checked = saved === 'true';
  } catch (error) {
    document.querySelector('#save-status').textContent = 'Przeglądarka blokuje zapis checkboxów. Zmiany będą działać tylko do odświeżenia strony.';
  }
  box.closest('tr').classList.toggle('done', box.checked);
  box.addEventListener('change', () => {
    box.closest('tr').classList.toggle('done', box.checked);
    try { localStorage.setItem(key, String(box.checked)); }
    catch (error) {
      document.querySelector('#save-status').textContent = 'Nie udało się zapisać checkboxów. Zmiany będą działać tylko do odświeżenia strony.';
    }
  });
}
function setVolume() { for (const a of audios) a.volume = Number(volume.value) * Number(a.dataset.volume); }
setVolume(); volume.addEventListener('input', setVolume);
for (const a of audios) a.addEventListener('play', () => {
  for (const other of audios) if (other !== a) { other.pause(); other.currentTime = 0; }
});
document.querySelector('#stop').addEventListener('click', () => {
  for (const a of audios) { a.pause(); a.currentTime = 0; }
});
document.querySelector('input[type=search]').addEventListener('input', e => {
  const query = e.target.value.toLocaleLowerCase('pl');
  for (const section of document.querySelectorAll('section')) {
    const rows = [...section.querySelectorAll('tbody tr')];
    for (const row of rows) row.hidden = !row.textContent.toLocaleLowerCase('pl').includes(query);
    section.hidden = rows.every(row => row.hidden);
  }
});
</script></html>
"""


def main():
    parser = argparse.ArgumentParser(description="Tabela dźwięków CookieJam z lokalnym odsłuchem.")
    parser.add_argument("--output", type=Path, default=ROOT / "outputs/sound-catalog/index.html",
                        help="Ścieżka generowanego pliku HTML.")
    parser.add_argument("--no-open", action="store_true", help="Zapisz stronę bez otwierania przeglądarki.")
    args = parser.parse_args()
    output = args.output.resolve()
    page = build_page()
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(page, encoding="utf-8")
    print(f"Katalog zapisany: {output}")
    if not args.no_open:
        if not webbrowser.open(output.as_uri()):
            print("Otwórz powyższy plik HTML w przeglądarce.")


if __name__ == "__main__":
    main()
