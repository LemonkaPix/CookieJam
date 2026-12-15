using System.Collections;
using UnityEngine;

namespace DutchGame
{
    /// <summary>Scene-assigned recordings, ambience and body layers; synthesis for remaining cues.</summary>
    [RequireComponent(typeof(AudioSource))]
    public class DutchAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip _cardSlideClip;
        [SerializeField] private AudioClip[] _cardPlaceClips;
        [SerializeField] private AudioClip _cardPickupClip;
        [SerializeField] private AudioClip _cardFlipClip;
        [SerializeField] private AudioClip _shuffleClip;
        [SerializeField] private AudioClip _rulesPickupClip;
        [SerializeField] private AudioClip _rulesPlaceClip;
        [SerializeField] private AudioClip _bellClip;
        [SerializeField] private AudioClip _drugSnortClip;
        [SerializeField] private AudioClip _wakeUpClip;
        [SerializeField] private AudioClip _plasticRustleClip;
        [SerializeField] private AudioClip _powderPourClip;
        [SerializeField] private AudioClip _tableHitClip;
        [SerializeField] private AudioClip _substanceRushClip;
        [SerializeField] private AudioClip _heavyBreathClip;
        [SerializeField] private AudioClip _tinnitusClip;
        [SerializeField] private AudioClip _heartbeatClip;
        [SerializeField] private AudioClip _hangarClip;
        [SerializeField] private AudioClip _musicClip;

        private AudioSource _source;
        private AudioSource _voiceSource;
        private AudioSource _wakeSource;
        private AudioSource _ambienceSource;
        private AudioSource _breathSource;
        private AudioSource _tinnitusSource;
        private AudioSource _heartbeatSource;
        private AudioSource _musicSource;
        private AudioClip _penaltyClip;
        private AudioClip _abilityClip;
        private AudioClip _cheatClip;
        private AudioClip _dealerEmergeClip;
        private AudioClip[] _dealerVoiceClips;
        private Coroutine _wakeRoutine;
        private Coroutine _breathRoutine;
        private bool _matchEnded;
        private int _intoxicationStage;
        private const int SampleRate = 44100;
        // The generated rush WAV places its bass impact 0.42 s after playback starts.
        public const float SubstanceRushLeadIn = 0.42f;

        public float ShuffleDuration => _shuffleClip != null ? _shuffleClip.length : 0f;
        public float PowderPourDuration => _powderPourClip != null ? _powderPourClip.length : 0.4f;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.spatialBlend = 0f;
            _source.playOnAwake = false;
            _source.pitch = 1f;
            _voiceSource = CreateSource();
            _wakeSource = CreateSource();
            _ambienceSource = CreateSource();
            _breathSource = CreateSource();
            _tinnitusSource = CreateSource();
            _heartbeatSource = CreateSource();
            _musicSource = CreateSource();
            _musicSource.clip = _musicClip;
            _musicSource.loop = true;
            _musicSource.ignoreListenerPause = true;
            _musicSource.volume = GameAudioSettings.MusicVolume;
            _ambienceSource.clip = _hangarClip;
            _ambienceSource.loop = true;
            _ambienceSource.volume = 0f;

            // Keep missing-recording fallbacks for scenes without these assignments.
            if (_cardSlideClip == null) _cardSlideClip = CreateCardSlideClip();
            if (_cardPlaceClips == null || _cardPlaceClips.Length == 0)
                _cardPlaceClips = new[] { CreateCardPlaceClip() };
            if (_bellClip == null) _bellClip = CreateBellClip();
            if (_drugSnortClip == null) _drugSnortClip = CreateDrugSnortClip();
            if (_wakeUpClip == null) _wakeUpClip = CreateWakeUpClip();
            if (_plasticRustleClip == null) _plasticRustleClip = CreatePlasticRustleClip();
            if (_powderPourClip == null) _powderPourClip = CreatePowderPourClip();
            _penaltyClip = CreatePenaltyClip();
            _abilityClip = CreateAbilityClip();
            _cheatClip = CreateCheatClip();
            _dealerEmergeClip = CreateDealerEmergeClip();
            _dealerVoiceClips = CreateDealerVoiceClips();
        }

        private AudioSource CreateSource()
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        private void OnEnable()
        {
            if (_musicClip != null) _musicSource.Play();
            if (_ambienceSource != null && _hangarClip != null)
                _ambienceSource.Play();
        }

        private void Update()
        {
            _musicSource.volume = GameAudioSettings.MusicVolume;
            float step = Time.deltaTime * 0.5f;
            float ambienceVolume = _matchEnded ? 0f : (_intoxicationStage > 0 ? 0.30f : 0.45f);
            _ambienceSource.volume = Mathf.MoveTowards(_ambienceSource.volume, ambienceVolume, step);
            if (!_matchEnded) return;
            if (_ambienceSource.volume <= 0f) _ambienceSource.Stop();
            FadeBodySource(_breathSource, step);
            FadeBodySource(_tinnitusSource, step);
            FadeBodySource(_heartbeatSource, step);
        }

        private static void FadeBodySource(AudioSource source, float step)
        {
            source.volume = Mathf.MoveTowards(source.volume, 0f, step);
            if (source.volume <= 0f) source.Stop();
        }

        public void ResetForMatch()
        {
            StopAllCoroutines();
            _wakeRoutine = null;
            _breathRoutine = null;
            _source.Stop();
            _voiceSource.Stop();
            _wakeSource.Stop();
            _breathSource.Stop();
            _tinnitusSource.Stop();
            _heartbeatSource.Stop();
            _matchEnded = false;
            _intoxicationStage = 0;
            if (_hangarClip != null && !_ambienceSource.isPlaying) _ambienceSource.Play();
        }

        public void FadeOutMatchAudio()
        {
            _matchEnded = true;
            if (_breathRoutine != null) StopCoroutine(_breathRoutine);
            _breathRoutine = null;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            foreach (AudioSource source in new[] { _source, _voiceSource, _wakeSource, _ambienceSource,
                                                  _breathSource, _tinnitusSource, _heartbeatSource, _musicSource })
                if (source != null) source.Stop();
            _wakeRoutine = null;
            _breathRoutine = null;
        }

        public void PlayCardSlide() => Play(_cardSlideClip, 0.35f);
        public void PlayCardPlace() => Play(_cardPlaceClips[Random.Range(0, _cardPlaceClips.Length)], 0.45f);
        public void PlayCardPickup() => Play(_cardPickupClip != null ? _cardPickupClip : _cardSlideClip, 0.35f);
        public void PlayCardFlip() => Play(_cardFlipClip != null ? _cardFlipClip : _cardSlideClip, 0.35f);
        public void PlayShuffle() => Play(_shuffleClip, 0.35f);
        public void PlayRulesPickup() => Play(_rulesPickupClip, 0.4f);
        public void PlayRulesPlace(float delay = 0f)
        {
            if (delay <= 0f) Play(_rulesPlaceClip, 0.4f);
            else StartCoroutine(DelayedRulesPlace(delay));
        }
        private IEnumerator DelayedRulesPlace(float delay)
        {
            yield return new WaitForSeconds(delay);
            Play(_rulesPlaceClip, 0.4f);
        }
        public void PlayDutchBell() => Play(_bellClip, 0.65f);
        public void PlayPenalty() => Play(_penaltyClip, 0.45f);
        public void PlayAbility() => Play(_abilityClip, 0.45f);
        public void PlayDealerCheat() => Play(_cheatClip, 0.60f);
        public void PlayDrugSnort() => Play(_drugSnortClip, 1f);
        public void PlayDealerEmerge() => Play(_dealerEmergeClip, 0.52f);
        public void PlayPlasticRustle() => Play(_plasticRustleClip, 0.40f);
        // Three staggered baggies pour together; keep their summed level restrained.
        public void PlayPowderPour() => Play(_powderPourClip, 0.14f);
        public void PlayTableHit() => Play(_tableHitClip, 0.4f);

        public void PlayWakeUpBreath(float duration = 3.1f)
        {
            if (_wakeRoutine != null) StopCoroutine(_wakeRoutine);
            _wakeRoutine = StartCoroutine(WakeUpRoutine(duration));
        }
        private IEnumerator WakeUpRoutine(float duration)
        {
            _wakeSource.clip = _wakeUpClip;
            _wakeSource.volume = 0.45f;
            _wakeSource.Play();
            float fade = Mathf.Min(0.5f, duration);
            yield return new WaitForSeconds(Mathf.Max(0f, duration - fade));
            for (float elapsed = 0f; elapsed < fade; elapsed += Time.deltaTime)
            {
                _wakeSource.volume = 0.45f * (1f - elapsed / fade);
                yield return null;
            }
            _wakeSource.Stop();
            _wakeRoutine = null;
        }

        public void PlaySubstanceRush(int stage)
        {
            Play(_substanceRushClip, 0.5f);
            if (_breathRoutine != null) StopCoroutine(_breathRoutine);
            _breathRoutine = StartCoroutine(BodyAfterDose(stage));
        }
        private IEnumerator BodyAfterDose(int stage)
        {
            yield return new WaitForSeconds(SubstanceRushLeadIn);
            if (_matchEnded)
            {
                _breathRoutine = null;
                yield break;
            }
            _intoxicationStage = Mathf.Clamp(stage, 1, 3);
            PlayBody(_tinnitusSource, _tinnitusClip, 0.05f + _intoxicationStage * 0.02f);
            PlayBody(_heartbeatSource, _heartbeatClip, 0.30f + _intoxicationStage * 0.10f);
            yield return new WaitForSeconds(0.35f);
            if (!_matchEnded) PlayBody(_breathSource, _heavyBreathClip, 0.45f);
            _breathRoutine = null;
        }
        private static void PlayBody(AudioSource source, AudioClip clip, float volume)
        {
            source.clip = clip;
            source.volume = volume;
            if (clip != null) source.Play();
        }

        /// <summary>
        /// Plays a single low, gravelly Inscryption-inspired syllable tick for the Dealer's typewriter dialogue.
        /// </summary>
        public void PlayDealerVoiceTick(DialogueTone tone = DialogueTone.Normal)
        {
            if (_voiceSource == null || _dealerVoiceClips == null || _dealerVoiceClips.Length == 0)
                return;

            AudioClip clip = _dealerVoiceClips[Random.Range(0, _dealerVoiceClips.Length)];
            float basePitch = tone switch
            {
                DialogueTone.Cheat => 0.76f,
                DialogueTone.Ominous => 0.88f,
                DialogueTone.Mocking => 1.06f,
                _ => 0.96f
            };
            float volume = tone == DialogueTone.Cheat ? 0.34f : 0.25f;

            _voiceSource.pitch = basePitch + Random.Range(-0.07f, 0.07f);
            _voiceSource.PlayOneShot(clip, volume);
        }

        private void Play(AudioClip clip, float volume)
        {
            if (_source == null || clip == null) return;
            _source.PlayOneShot(clip, volume);
        }

        private AudioClip CreateCardSlideClip()
        {
            int samples = (int)(SampleRate * 0.14f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(101);
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Sin(t * Mathf.PI) * Mathf.Exp(-t * 3.5f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.25f);
                data[i] = lp * env * 0.75f;
            }

            AudioClip clip = AudioClip.Create("CardSlide", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateCardPlaceClip()
        {
            int samples = (int)(SampleRate * 0.08f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(202);

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 55f);
                float thud = Mathf.Sin(2f * Mathf.PI * (145f - t * 600f) * t);
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 140f) * 0.4f;
                data[i] = (thud * 0.65f + snap) * env;
            }

            AudioClip clip = AudioClip.Create("CardPlace", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateBellClip()
        {
            int samples = (int)(SampleRate * 1.15f);
            float[] data = new float[samples];
            float[] partials = { 1046.5f, 2093f, 3160f, 4210f };
            float[] amps = { 0.5f, 0.28f, 0.16f, 0.08f };
            float[] decays = { 3.2f, 4.8f, 7.5f, 11f };

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float attack = Mathf.Clamp01(t / 0.004f);
                float sum = 0f;
                for (int p = 0; p < partials.Length; p++)
                    sum += Mathf.Sin(2f * Mathf.PI * partials[p] * t) * amps[p] * Mathf.Exp(-t * decays[p]);
                data[i] = sum * attack;
            }

            AudioClip clip = AudioClip.Create("DutchBell", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreatePenaltyClip()
        {
            int samples = (int)(SampleRate * 0.35f);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 6f);
                float f1 = Mathf.Sin(2f * Mathf.PI * 155f * t);
                float f2 = Mathf.Sin(2f * Mathf.PI * 146f * t);
                data[i] = Mathf.Clamp((f1 + f2) * 0.7f, -0.7f, 0.7f) * env * 0.55f;
            }

            AudioClip clip = AudioClip.Create("PenaltyBuzz", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateAbilityClip()
        {
            int samples = (int)(SampleRate * 0.45f);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float s1 = Mathf.Sin(2f * Mathf.PI * 659.25f * t) * Mathf.Exp(-t * 9f);
                float s2 = t > 0.07f ? Mathf.Sin(2f * Mathf.PI * 987.77f * (t - 0.07f)) * Mathf.Exp(-(t - 0.07f) * 7f) : 0f;
                data[i] = (s1 * 0.4f + s2 * 0.45f);
            }

            AudioClip clip = AudioClip.Create("AbilityChime", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateCheatClip()
        {
            int samples = (int)(SampleRate * 0.85f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(666);

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 2.2f);
                // Dark ominous bass tritone + fluorescent lamp buzz crackle
                float bass1 = Mathf.Sin(2f * Mathf.PI * 82.4f * t);
                float bass2 = Mathf.Sin(2f * Mathf.PI * 116.5f * t);
                float buzz = Mathf.Sin(2f * Mathf.PI * 50f * t) * 0.25f;
                float crackle = ((i % 750) < 90 ? (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f : 0f);
                data[i] = Mathf.Clamp((bass1 * 0.45f + bass2 * 0.38f + buzz + crackle) * env, -0.9f, 0.9f);
            }

            AudioClip clip = AudioClip.Create("DealerCheat", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateDrugSnortClip()
        {
            int samples = (int)(SampleRate * 0.55f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(420);
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < samples; i++)
            {
                float norm = i / (float)samples;
                float t = i / (float)SampleRate;
                // Sharp rising inhale breath envelope
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(norm, 0.65f)) * Mathf.Exp(-norm * 1.4f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Band-pass breath hiss sweeping slightly upward
                lp1 = Mathf.Lerp(lp1, white, Mathf.Lerp(0.18f, 0.42f, norm));
                lp2 = Mathf.Lerp(lp2, lp1, 0.08f);
                float breath = (lp1 - lp2) * 1.55f;
                // Subtle low heartbeat thump at the tail as it hits
                float thump = norm > 0.55f
                    ? Mathf.Sin(2f * Mathf.PI * 58f * t) * Mathf.Exp(-(norm - 0.55f) * 12f) * 0.45f
                    : 0f;
                data[i] = Mathf.Clamp(breath * env * 0.85f + thump, -0.9f, 0.9f);
            }

            AudioClip clip = AudioClip.Create("DrugSnort", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateWakeUpClip()
        {
            int samples = (int)(SampleRate * 1.45f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(515);
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float norm = i / (float)samples;
                float t = i / (float)SampleRate;
                // Muffled low-pass ringing fade + gentle deep waking exhale
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(norm, 0.7f)) * Mathf.Exp(-norm * 0.8f);
                float rumble = Mathf.Sin(2f * Mathf.PI * (62f - norm * 14f) * t) * 0.35f;
                float ring = Mathf.Sin(2f * Mathf.PI * 1950f * t) * Mathf.Exp(-norm * 3.8f) * 0.045f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.06f);
                data[i] = Mathf.Clamp((rumble + lp * 0.55f + ring) * env, -0.8f, 0.8f);
            }

            AudioClip clip = AudioClip.Create("WakeUpBreath", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateDealerEmergeClip()
        {
            int samples = (int)(SampleRate * 5f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(616);
            float lp = 0f;

            for (int i = 0; i < samples; i++)
            {
                float norm = i / (float)samples;
                float t = i / (float)SampleRate;
                // Low eerie cello-like dark swell + subtle leather/shadow rustle
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(norm / 0.2f)) *
                            Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((norm - 0.2f) / 0.8f));
                float sub = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.42f;
                float fifth = Mathf.Sin(2f * Mathf.PI * 82.41f * t) * 0.25f;
                float minor = Mathf.Sin(2f * Mathf.PI * 130.81f * t) * 0.14f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.09f);
                data[i] = Mathf.Clamp((sub + fifth + minor + lp * 0.18f) * env * 0.85f, -0.85f, 0.85f);
            }

            AudioClip clip = AudioClip.Create("DealerEmerge", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreatePlasticRustleClip()
        {
            int samples = (int)(SampleRate * 0.34f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(717);
            float prev = 0f;

            for (int i = 0; i < samples; i++)
            {
                float norm = i / (float)samples;
                // Crisp crinkled polyethylene bursts (high-passed noise modulated by crinkle impulses)
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - prev * 0.82f;
                prev = white;

                float crinkle = 0.35f + 0.65f * Mathf.Pow(Mathf.Abs(Mathf.Sin(norm * Mathf.PI * 7.5f)), 1.8f);
                float env = Mathf.Sin(Mathf.PI * norm) * Mathf.Exp(-norm * 1.3f);
                data[i] = Mathf.Clamp(hp * crinkle * env * 0.52f, -0.8f, 0.8f);
            }

            AudioClip clip = AudioClip.Create("PlasticRustle", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreatePowderPourClip()
        {
            int samples = (int)(SampleRate * 0.44f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(818);
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < samples; i++)
            {
                float norm = i / (float)samples;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Delicate sandy/granular sifting band-pass noise
                lp1 = Mathf.Lerp(lp1, white, 0.45f);
                lp2 = Mathf.Lerp(lp2, lp1, 0.18f);
                float grain = (lp1 - lp2) * (0.7f + 0.3f * (float)rng.NextDouble());
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(norm / 0.18f)) *
                            Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((norm - 0.72f) / 0.28f));
                data[i] = Mathf.Clamp(grain * env * 0.72f, -0.8f, 0.8f);
            }

            AudioClip clip = AudioClip.Create("PowderPour", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip[] CreateDealerVoiceClips()
        {
            float[] fundamentals = { 92f, 100f, 108f, 96f, 115f, 86f };
            float[] formants = { 260f, 320f, 290f, 360f, 240f, 310f };
            AudioClip[] clips = new AudioClip[fundamentals.Length];

            for (int c = 0; c < fundamentals.Length; c++)
            {
                float duration = 0.058f;
                int samples = (int)(SampleRate * duration);
                float[] data = new float[samples];
                System.Random rng = new System.Random(900 + c * 37);

                float f0 = fundamentals[c];
                float fFormant = formants[c];
                float lpNoise = 0f;

                for (int i = 0; i < samples; i++)
                {
                    float norm = i / (float)samples;
                    float t = i / (float)SampleRate;

                    // Smooth window with quick warm onset and natural syllable decay (no clicks)
                    float env = Mathf.Sin(Mathf.PI * Mathf.Pow(norm, 0.72f));

                    // Gravelly low fundamental with slight downward pitch bend
                    float freq = f0 * (1f - norm * 0.14f);
                    float glottal = Mathf.Sin(2f * Mathf.PI * freq * t)
                                  + 0.45f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t)
                                  + 0.22f * Mathf.Sin(2f * Mathf.PI * fFormant * t);
                    // Soft saturation for raspy timbre
                    float voice = (float)System.Math.Tanh(glottal * 1.15f);

                    // Filtered breath/rasp texture
                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lpNoise = Mathf.Lerp(lpNoise, white, 0.14f);

                    data[i] = (voice * 0.62f + lpNoise * 0.28f) * env * 0.72f;
                }

                AudioClip clip = AudioClip.Create($"DealerVoice_{c}", samples, 1, SampleRate, false);
                clip.SetData(data, 0);
                clips[c] = clip;
            }

            return clips;
        }
    }
}
