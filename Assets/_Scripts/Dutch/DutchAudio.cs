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
        private AudioClip _cardSlideClip;
        private AudioClip _cardPlaceClip;
        private AudioClip _bellClip;
        private AudioClip _penaltyClip;
        private AudioClip _abilityClip;
        private AudioClip _winClip;
        private AudioClip _loseClip;
        private AudioClip _cheatClip;

        private const int SampleRate = 44100;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.spatialBlend = 0f;
            _source.playOnAwake = false;

            _cardSlideClip = CreateCardSlideClip();
            _cardPlaceClip = CreateCardPlaceClip();
            _bellClip = CreateBellClip();
            _penaltyClip = CreatePenaltyClip();
            _abilityClip = CreateAbilityClip();
            _winClip = CreateChordClip(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.65f);
            _loseClip = CreateChordClip(new[] { 311.13f, 293.66f, 233.08f }, 0.7f);
            _cheatClip = CreateCheatClip();
        }

        public void PlayCardSlide() => Play(_cardSlideClip, 0.35f, Random.Range(0.94f, 1.07f));
        public void PlayCardPlace() => Play(_cardPlaceClip, 0.45f, Random.Range(0.92f, 1.08f));
        public void PlayDutchBell() => Play(_bellClip, 0.65f, 1.0f);
        public void PlayPenalty() => Play(_penaltyClip, 0.45f, 1.0f);
        public void PlayAbility() => Play(_abilityClip, 0.45f, 1.0f);
        public void PlayWin() => Play(_winClip, 0.45f, 1.0f);
        public void PlayLose() => Play(_loseClip, 0.45f, 1.0f);
        public void PlayDealerCheat() => Play(_cheatClip, 0.60f, 1.0f);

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
    }
}
