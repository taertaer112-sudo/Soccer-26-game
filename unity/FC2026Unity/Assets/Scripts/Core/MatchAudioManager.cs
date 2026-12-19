using System.Collections.Generic;
using UnityEngine;

namespace FC2026.Core
{
    /// <summary>
    /// Procedural + Resource-backed stadium & match audio manager.
    /// Provides crowd ambience, goal roar, referee whistles, pass/shot kicks,
    /// turf tackles, and metallic goalpost impacts with zero external asset risk.
    /// </summary>
    public sealed class MatchAudioManager : MonoBehaviour
    {
        private const string MutePrefKey = "fml.audio.muted";
        private const string VolumePrefKey = "fml.audio.volume";
        private const int SampleRate = 22050;

        public static MatchAudioManager Instance { get; private set; }

        private readonly List<AudioClip> generatedClips = new();
        private AudioSource ambienceSource;
        private AudioSource[] sfxPool;
        private int nextSfxIndex;

        private AudioClip crowdAmbienceClip;
        private AudioClip crowdRoarClip;
        private AudioClip whistleShortClip;
        private AudioClip whistleFullClip;
        private AudioClip passKickClip;
        private AudioClip shotKickClip;
        private AudioClip tackleClip;
        private AudioClip postClangClip;

        private float lastKickSoundAt = -99f;
        private float lastPostSoundAt = -99f;

        public static bool IsMuted => PlayerPrefs.GetInt(MutePrefKey, 0) == 1;
        public static float MasterVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefKey, 0.85f));
        public bool HasGeneratedClips =>
            crowdAmbienceClip != null && whistleShortClip != null && passKickClip != null &&
            shotKickClip != null && crowdRoarClip != null && postClangClip != null;

        public static MatchAudioManager EnsureOn(Transform parent)
        {
            if (Instance != null)
                return Instance;

            var obj = new GameObject("Match Audio Manager");
            if (parent != null)
                obj.transform.SetParent(parent, false);
            return obj.AddComponent<MatchAudioManager>();
        }

        public static void SetMuted(bool muted)
        {
            PlayerPrefs.SetInt(MutePrefKey, muted ? 1 : 0);
            PlayerPrefs.Save();
            if (Instance != null)
                Instance.ApplyVolumeState();
        }

        public static bool ToggleMute()
        {
            var next = !IsMuted;
            SetMuted(next);
            return next;
        }

        public static void SetMasterVolume(float volume)
        {
            PlayerPrefs.SetFloat(VolumePrefKey, Mathf.Clamp01(volume));
            PlayerPrefs.Save();
            if (Instance != null)
                Instance.ApplyVolumeState();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitializeSources();
            InitializeClips();
            ApplyVolumeState();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            foreach (var clip in generatedClips)
            {
                if (clip == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(clip);
                else
                    DestroyImmediate(clip);
            }
            generatedClips.Clear();
        }

        public void SetPaused(bool isPaused)
        {
            if (ambienceSource != null)
            {
                if (isPaused) ambienceSource.Pause();
                else if (!IsMuted) ambienceSource.UnPause();
            }
        }

        public void StartCrowdAmbience()
        {
            if (ambienceSource == null || crowdAmbienceClip == null)
                return;

            ambienceSource.clip = crowdAmbienceClip;
            ambienceSource.loop = true;
            if (!ambienceSource.isPlaying && !IsMuted)
                ambienceSource.Play();
        }

        public void PlayWhistle(bool fullTime = false)
        {
            PlayOneShot(fullTime ? whistleFullClip : whistleShortClip, fullTime ? 0.65f : 0.55f, fullTime ? 0.98f : Random.Range(0.97f, 1.04f));
        }

        public void PlayKick(bool isShot, float intensity = 1f)
        {
            if (Time.unscaledTime - lastKickSoundAt < 0.06f)
                return;
            lastKickSoundAt = Time.unscaledTime;

            var vol = Mathf.Clamp(0.45f + intensity * 0.35f, 0.35f, 0.85f);
            var pitch = Random.Range(0.93f, 1.08f);
            PlayOneShot(isShot ? shotKickClip : passKickClip, vol, pitch);
        }

        public void PlayTackle()
        {
            PlayOneShot(tackleClip, 0.5f, Random.Range(0.92f, 1.08f));
        }

        public void PlayGoalpostHit()
        {
            if (Time.unscaledTime - lastPostSoundAt < 0.14f)
                return;
            lastPostSoundAt = Time.unscaledTime;
            PlayOneShot(postClangClip, 0.72f, Random.Range(0.96f, 1.04f));
        }

        public void PlayGoalCelebration()
        {
            PlayOneShot(crowdRoarClip, 0.9f, 1f);
            PlayOneShot(whistleShortClip, 0.48f, 1.03f);
            StadiumPresentation.TriggerCrowdCelebration(3.0f);
        }

        private void PlayOneShot(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || IsMuted || sfxPool == null || sfxPool.Length == 0)
                return;

            var source = sfxPool[nextSfxIndex];
            nextSfxIndex = (nextSfxIndex + 1) % sfxPool.Length;
            if (source == null)
                return;

            source.pitch = pitch;
            source.volume = Mathf.Clamp01(volume * MasterVolume);
            source.PlayOneShot(clip, 1f);
        }

        private void ApplyVolumeState()
        {
            var muted = IsMuted;
            var vol = MasterVolume;
            if (ambienceSource != null)
            {
                ambienceSource.mute = muted;
                ambienceSource.volume = 0.22f * vol;
                if (!muted && crowdAmbienceClip != null && !ambienceSource.isPlaying)
                    ambienceSource.Play();
            }

            if (sfxPool != null)
            {
                for (var i = 0; i < sfxPool.Length; i++)
                {
                    if (sfxPool[i] != null)
                        sfxPool[i].mute = muted;
                }
            }
        }

        private void InitializeSources()
        {
            ambienceSource = gameObject.AddComponent<AudioSource>();
            ambienceSource.playOnAwake = false;
            ambienceSource.loop = true;
            ambienceSource.spatialBlend = 0f;

            sfxPool = new AudioSource[6];
            for (var i = 0; i < sfxPool.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                sfxPool[i] = src;
            }
        }

        private void InitializeClips()
        {
            crowdAmbienceClip = Resources.Load<AudioClip>("Audio/crowd_ambience") ?? Track(BuildCrowdAmbienceClip());
            crowdRoarClip = Resources.Load<AudioClip>("Audio/goal_roar") ?? Track(BuildGoalRoarClip());
            whistleShortClip = Resources.Load<AudioClip>("Audio/whistle_short") ?? Track(BuildWhistleClip(false));
            whistleFullClip = Resources.Load<AudioClip>("Audio/whistle_full") ?? Track(BuildWhistleClip(true));
            passKickClip = Resources.Load<AudioClip>("Audio/kick_pass") ?? Track(BuildKickClip(false));
            shotKickClip = Resources.Load<AudioClip>("Audio/kick_shot") ?? Track(BuildKickClip(true));
            tackleClip = Resources.Load<AudioClip>("Audio/tackle") ?? Track(BuildTackleClip());
            postClangClip = Resources.Load<AudioClip>("Audio/post_clang") ?? Track(BuildPostClangClip());
        }

        private AudioClip Track(AudioClip clip)
        {
            if (clip != null)
                generatedClips.Add(clip);
            return clip;
        }

        private static AudioClip BuildCrowdAmbienceClip()
        {
            const float duration = 3.0f;
            var samplesCount = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samplesCount];
            var lp1 = 0f;
            var lp2 = 0f;
            var seed = 1337u;

            for (var i = 0; i < samplesCount; i++)
            {
                var t = i / (float)SampleRate;
                seed = seed * 1664525u + 1013904223u;
                var white = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp1 = Mathf.Lerp(lp1, white, 0.08f);
                lp2 = Mathf.Lerp(lp2, lp1, 0.14f);
                var swell = 0.72f + 0.28f * Mathf.Sin(t * Mathf.PI * 2f / duration);
                data[i] = Mathf.Clamp(lp2 * 1.45f * swell, -0.75f, 0.75f);
            }

            // Crossfade loop ends cleanly
            var fade = SampleRate / 10;
            for (var i = 0; i < fade; i++)
            {
                var w = i / (float)fade;
                data[i] = Mathf.Lerp(data[samplesCount - fade + i], data[i], w);
            }

            var clip = AudioClip.Create("FML_CrowdAmbience", samplesCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildGoalRoarClip()
        {
            const float duration = 2.4f;
            var samplesCount = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samplesCount];
            var lp = 0f;
            var seed = 9001u;

            for (var i = 0; i < samplesCount; i++)
            {
                var t = i / (float)SampleRate;
                var p = t / duration;
                seed = seed * 1664525u + 1013904223u;
                var white = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.22f);
                var chord = Mathf.Sin(2f * Mathf.PI * 196f * t) * 0.06f + Mathf.Sin(2f * Mathf.PI * 293.6f * t) * 0.04f;
                var env = Mathf.Sin(Mathf.Min(1f, p * 4.5f) * Mathf.PI * 0.5f) * Mathf.Exp(-Mathf.Max(0f, p - 0.35f) * 2.2f);
                data[i] = Mathf.Clamp((lp * 1.3f + chord) * env, -0.95f, 0.95f);
            }

            var clip = AudioClip.Create("FML_GoalRoar", samplesCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildWhistleClip(bool longFullTime)
        {
            var duration = longFullTime ? 0.92f : 0.38f;
            var samplesCount = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samplesCount];

            for (var i = 0; i < samplesCount; i++)
            {
                var t = i / (float)SampleRate;
                var p = t / duration;
                var env = Mathf.Min(1f, t / 0.02f) * Mathf.Min(1f, (duration - t) / 0.05f);
                if (longFullTime)
                {
                    // Two crisp blasts then sustained final whistle
                    if (p > 0.20f && p < 0.26f) env *= 0.05f;
                    else if (p > 0.46f && p < 0.54f) env *= 0.05f;
                }

                var trill = 1f + 0.28f * Mathf.Sin(2f * Mathf.PI * 38f * t);
                var tone = Mathf.Sin(2f * Mathf.PI * 2840f * t) * 0.55f +
                           Mathf.Sin(2f * Mathf.PI * 3135f * t) * 0.45f;
                data[i] = Mathf.Clamp(tone * trill * env * 0.48f, -0.8f, 0.8f);
            }

            var clip = AudioClip.Create(longFullTime ? "FML_WhistleFull" : "FML_WhistleShort", samplesCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildKickClip(bool shot)
        {
            var duration = shot ? 0.24f : 0.16f;
            var samplesCount = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samplesCount];
            var phase = 0f;
            var seed = 4242u;

            for (var i = 0; i < samplesCount; i++)
            {
                var t = i / (float)SampleRate;
                var freq = Mathf.Lerp(shot ? 175f : 145f, shot ? 42f : 56f, Mathf.Clamp01(t / 0.09f));
                phase += 2f * Mathf.PI * freq / SampleRate;

                seed = seed * 1664525u + 1013904223u;
                var noise = ((seed >> 8) / 16777216f) * 2f - 1f;
                var slap = noise * Mathf.Exp(-t * 95f) * (shot ? 0.55f : 0.35f);
                var thump = Mathf.Sin(phase) * Mathf.Exp(-t * (shot ? 16f : 24f)) * (shot ? 0.85f : 0.65f);
                data[i] = Mathf.Clamp(thump + slap, -0.95f, 0.95f);
            }

            var clip = AudioClip.Create(shot ? "FML_KickShot" : "FML_KickPass", samplesCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildTackleClip()
        {
            const float duration = 0.22f;
            var samplesCount = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samplesCount];
            var lp = 0f;
            var seed = 777u;

            for (var i = 0; i < samplesCount; i++)
            {
                var t = i / (float)SampleRate;
                seed = seed * 1664525u + 1013904223u;
                var white = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.32f);
                var env = Mathf.Min(1f, t / 0.015f) * Mathf.Exp(-t * 15f);
                data[i] = Mathf.Clamp(lp * env * 0.9f, -0.85f, 0.85f);
            }

            var clip = AudioClip.Create("FML_Tackle", samplesCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPostClangClip()
        {
            const float duration = 0.55f;
            var samplesCount = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[samplesCount];

            for (var i = 0; i < samplesCount; i++)
            {
                var t = i / (float)SampleRate;
                var env = Mathf.Exp(-t * 7.5f);
                var clang = Mathf.Sin(2f * Mathf.PI * 412f * t) * 0.45f +
                            Mathf.Sin(2f * Mathf.PI * 694f * t) * 0.35f +
                            Mathf.Sin(2f * Mathf.PI * 1140f * t) * 0.22f;
                data[i] = Mathf.Clamp(clang * env, -0.9f, 0.9f);
            }

            var clip = AudioClip.Create("FML_PostClang", samplesCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
