using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Synthesizes tactile procedural sound effects for Dutch (card flick, table tap,
    /// brass Dutch bell, penalty buzz, ability chime, win/lose stingers).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class DutchAudio : MonoBehaviour
    {
        private AudioSource _source;
        private AudioSource _voiceSource;
        private AudioClip _cardSlideClip;
        private AudioClip _cardPlaceClip;
        private AudioClip _bellClip;
        private AudioClip _penaltyClip;
        private AudioClip _abilityClip;
        private AudioClip _winClip;
        private AudioClip _loseClip;
        private AudioClip _cheatClip;
        private AudioClip[] _dealerVoiceClips;

        private const int SampleRate = 44100;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.spatialBlend = 0f;
            _source.playOnAwake = false;

            _voiceSource = gameObject.AddComponent<AudioSource>();
            _voiceSource.spatialBlend = 0f;
            _voiceSource.playOnAwake = false;

            _cardSlideClip = CreateCardSlideClip();
            _cardPlaceClip = CreateCardPlaceClip();
            _bellClip = CreateBellClip();
            _penaltyClip = CreatePenaltyClip();
            _abilityClip = CreateAbilityClip();
            _winClip = CreateChordClip(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.65f);
            _loseClip = CreateChordClip(new[] { 311.13f, 293.66f, 233.08f }, 0.7f);
            _cheatClip = CreateCheatClip();
            _dealerVoiceClips = CreateDealerVoiceClips();
        }

        public void PlayCardSlide() => Play(_cardSlideClip, 0.35f, Random.Range(0.94f, 1.07f));
        public void PlayCardPlace() => Play(_cardPlaceClip, 0.45f, Random.Range(0.92f, 1.08f));
        public void PlayDutchBell() => Play(_bellClip, 0.65f, 1.0f);
        public void PlayPenalty() => Play(_penaltyClip, 0.45f, 1.0f);
        public void PlayAbility() => Play(_abilityClip, 0.45f, 1.0f);
        public void PlayWin() => Play(_winClip, 0.45f, 1.0f);
        public void PlayLose() => Play(_loseClip, 0.45f, 1.0f);
        public void PlayDealerCheat() => Play(_cheatClip, 0.60f, 1.0f);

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

        private void Play(AudioClip clip, float volume, float pitch)
        {
            if (_source == null || clip == null) return;
            _source.pitch = pitch;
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

        private AudioClip CreateChordClip(float[] freqs, float duration)
        {
            int samples = (int)(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 3.8f);
                float sum = 0f;
                for (int k = 0; k < freqs.Length; k++)
                    sum += Mathf.Sin(2f * Mathf.PI * freqs[k] * t);
                data[i] = (sum / freqs.Length) * env * 0.65f;
            }

            AudioClip clip = AudioClip.Create("Stinger", samples, 1, SampleRate, false);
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
