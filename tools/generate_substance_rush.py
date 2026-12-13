#!/usr/bin/env python3
"""Generate the proposed substance rush cue using Python's standard library."""

import array
import json
import math
from pathlib import Path
import random
import sys
import wave


RATE = 44100
DURATION = 2.8
IMPACT = .42
SEED = 90421


def generate():
    rng = random.Random(SEED)
    signal = []
    low = mid = 0.0
    bass_phase = wobble_phase = 0.0
    for i in range(round(RATE * DURATION)):
        t = i / RATE
        noise = rng.uniform(-1, 1)
        low += .025 * (noise - low)
        mid += .22 * (noise - mid)
        if t < IMPACT:
            rise = t / IMPACT
            # A soft inward rush, growing darker just before the low impact.
            sample = (mid - low) * rise ** 2 * min(1, (1 - rise) / .12) * .40
        else:
            age = t - IMPACT
            attack = 1 - math.exp(-age * 65)
            bass_frequency = 43 + 54 * math.exp(-age * 7)
            bass_phase += math.tau * bass_frequency / RATE
            bass = (math.sin(bass_phase) + .18 * math.sin(2 * bass_phase))
            bass *= attack * math.exp(-age * 3.2) * .78
            wobble_phase += math.tau * (125 + 155 * math.exp(-age * 2.7)) / RATE
            haze = math.sin(wobble_phase + .45 * math.sin(math.tau * 3.1 * age))
            haze *= attack * math.exp(-age * 2.4) * .10
            air = (low * .65 + (mid - low) * .12) * attack * math.exp(-age * 1.8)
            sample = bass + haze + air
        signal.append(sample)

    # Quiet irregular reflections smear the tail without another sharp attack.
    dry = signal[:]
    for delay, gain in ((.083, .16), (.157, .10), (.263, .06)):
        offset = round(delay * RATE)
        for i in range(offset, len(signal)):
            signal[i] += dry[i - offset] * gain

    mean = sum(signal) / len(signal)
    for i, sample in enumerate(signal):
        fade = max(0, min(1, i / (RATE * .02), (len(signal) - 1 - i) / (RATE * .70)))
        signal[i] = (sample - mean) * fade
    peak = max(map(abs, signal))
    gain = 32767 * 10 ** (-6 / 20) / peak
    pcm = array.array('h', (round(sample * gain) for sample in signal))
    if sys.byteorder != 'little':
        pcm.byteswap()
    folder = Path(__file__).resolve().parents[1] / 'Assets/Sounds'
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / 'substance_rush_01.wav'
    with wave.open(str(path), 'wb') as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(RATE)
        audio.writeframes(pcm.tobytes())
    metadata = {
        'file': path.name,
        'source': 'Original procedural synthesis; no external recordings',
        'generator': 'tools/generate_substance_rush.py',
        'duration_seconds': DURATION,
        'impact_seconds': IMPACT,
        'noise_seed': SEED,
        'layers': ['inward noise swell', '97 to 43 Hz bass drop',
                   'descending modulated tone', 'muffled air', 'quiet delayed reflections'],
        'format': 'mono PCM16 44100 Hz; DC removal; fades 20/700 ms; peak -6 dBFS',
        'status': 'Assigned in DutchGame.unity; played on player intoxication rush',
    }
    (folder / 'substance_rush_sources.json').write_text(
        json.dumps(metadata, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(f'Zapisano {path}: {DURATION:g} s')


if __name__ == '__main__':
    generate()
