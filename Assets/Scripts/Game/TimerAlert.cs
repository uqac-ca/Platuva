using UnityEngine;

namespace Platuva.Game
{
    // Sounds of the turn timer: a tick for each of the last seconds, then an end sound at zero
    // Fed by the TurnTimer events, short beeps are generated when no clip is set
    [RequireComponent(typeof(AudioSource))]
    public class TimerAlert : MonoBehaviour
    {
        [SerializeField] TurnTimer timer;
        [Tooltip("Played once per second during the last seconds")]
        [SerializeField] AudioClip tickClip;
        [Tooltip("Played when the time is up")]
        [SerializeField] AudioClip endClip;
        [Tooltip("Ticks start this many seconds before the end")]
        [SerializeField] int soundSeconds = 5;
        [SerializeField, Range(0f, 1f)] float volume = 0.8f;
        [Tooltip("Only on this machine's turn, else for every turn")]
        [SerializeField] bool onlyMyTurn;

        AudioSource source;
        int lastSecond;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            if (!tickClip) tickClip = Beep("TimerTick", 880f, 0.08f);
            if (!endClip) endClip = Beep("TimerEnd", 440f, 0.6f);
        }

        void OnEnable()
        {
            timer.TurnStarted += OnTurnStarted;
            timer.Tick += OnTick;
            timer.Expired += OnExpired;
        }

        void OnDisable()
        {
            timer.TurnStarted -= OnTurnStarted;
            timer.Tick -= OnTick;
            timer.Expired -= OnExpired;
        }

        bool Audible => !onlyMyTurn || timer.IsMyTurn;

        void OnTurnStarted(int player, float total) => lastSecond = int.MaxValue;

        void OnTick(float remaining, float total)
        {
            // 5, 4, 3, 2, 1: one tick when each of these seconds starts
            int second = Mathf.CeilToInt(remaining);
            if (second == lastSecond) return;
            lastSecond = second;
            if (second > 0 && second <= soundSeconds && Audible) source.PlayOneShot(tickClip, volume);
        }

        void OnExpired()
        {
            if (Audible) source.PlayOneShot(endClip, volume);
        }

        // Sine beep with a short fade in and out so it does not click
        static AudioClip Beep(string name, float frequency, float duration)
        {
            const int rate = 44100;
            int length = Mathf.CeilToInt(rate * duration);
            var samples = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float fade = Mathf.Min(1f, Mathf.Min(t, duration - t) / 0.01f);
                samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * t) * 0.5f * fade;
            }
            var clip = AudioClip.Create(name, length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
