using System;
using StringAsASword.Core;
using UnityEngine;

namespace StringAsASword.Presentation
{
    /// <summary>
    /// The main menu's beat (ArtSet.mainMenuBpm, 87), on the DSP clock like the battle's song clock. With ArtSet.mainMenuMusic
    /// the music loops and the beat follows the music's own position (ArtSet.mainMenuFirstBeat = where beat 1 is in the file),
    /// so it stays on the music however long the menu is open. Without music a silent clock keeps the same tempo, and
    /// ArtSet.mainMenuMetronome ticks the prologue's metronome on it. The music is scheduled with the saved 음악 싱크 보정, as the
    /// battle song is, and follows the saved 음량.
    /// </summary>
    public sealed class MenuBeat : MonoBehaviour
    {
        public const int BeatsPerBar = 4;
        public const float DefaultBpm = 87;
        // Scheduled this far ahead, so the first beat (and the music's first sample) is on time.
        private const double LeadIn = .25;
        // The metronome's beat 1 against its other beats: the prologue's accented beat (0.12) over its ordinary one (0.036).
        private const float TickAccent = 1 / .3f;

        private ArtSet art;
        private AudioSource music;
        private readonly AudioSource[] ticks = new AudioSource[2];
        private double origin = double.NaN;
        private int nextTick;

        /// <summary>A beat has sounded (false until the clock, or the music, has started).</summary>
        public bool HasBeat { get; private set; }
        /// <summary>The latest beat, counted from beat 1 of the first bar (0). With music it starts again each time round.</summary>
        public int Index { get; private set; }
        /// <summary>Seconds since the latest beat.</summary>
        public double Age { get; private set; }
        /// <summary>Strength of the latest beat (1 on beat 1 of a bar) and of the one before it (0 when there was none).</summary>
        public float Accent { get; private set; }
        public float PreviousAccent { get; private set; }
        public float Bpm => Mathf.Max(1, art != null ? art.mainMenuBpm : DefaultBpm);
        public double SecondsPerBeat => 60.0 / Bpm;
        /// <summary>The menu music is assigned and playing (false: the silent clock).</summary>
        public bool PlaysMusic => music != null && music.clip != null;

        public static MenuBeat Create(GameObject host, ArtSet art)
        {
            var beat = host.AddComponent<MenuBeat>();
            beat.art = art;
            if (art != null && art.mainMenuMusic != null)
            {
                beat.music = beat.AddSource();
                beat.music.clip = art.mainMenuMusic; beat.music.loop = true;
                art.mainMenuMusic.LoadAudioData();
            }
            for (int i = 0; i < beat.ticks.Length; i++) beat.ticks[i] = beat.AddSource();
            return beat;
        }
        private AudioSource AddSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = 0; source.ignoreListenerPause = true;
            return source;
        }

        private void Update()
        {
            if (art == null) return;
            double now = AudioSettings.dspTime;
            if (double.IsNaN(origin) && !TryStart(now)) return;
            if (music != null) music.volume = art.mainMenuMusicVolume * GameFlow.MusicVolume;

            double elapsed = now - origin, secondsPerBeat = SecondsPerBeat;
            double loop = PlaysMusic ? music.clip.samples / (double)music.clip.frequency : 0;
            double firstBeat = PlaysMusic ? art.mainMenuFirstBeat : 0;
            HasBeat = LastBeat(elapsed, secondsPerBeat, firstBeat, loop, out int index, out double age);
            Index = index; Age = age;
            Accent = HasBeat ? AccentOf(index) : 0;
            bool laterRound = loop > 0 && elapsed >= loop;
            if (!HasBeat || (index == 0 && !laterRound)) PreviousAccent = 0;
            else PreviousAccent = AccentOf(index > 0 ? index - 1 : LastIndexOfRound(secondsPerBeat, firstBeat, loop));

            if (!PlaysMusic && art.mainMenuMetronome) ScheduleTick(now, secondsPerBeat);
        }

        private bool TryStart(double now)
        {
            if (music != null)
            {
                var clip = music.clip;
                // Streamed clips start as they load; the others wait for their samples, so the first beat is not late.
                if (clip.loadType != AudioClipLoadType.Streaming)
                {
                    if (clip.loadState == AudioDataLoadState.Unloaded) { clip.LoadAudioData(); return false; }
                    if (clip.loadState == AudioDataLoadState.Loading) return false;
                    if (clip.loadState == AudioDataLoadState.Failed) { Destroy(music); music = null; }
                }
            }
            origin = now + LeadIn;
            if (music != null)
            {
                music.volume = art.mainMenuMusicVolume * GameFlow.MusicVolume;
                music.PlayScheduled(origin + GameFlow.MusicSyncSeconds);
            }
            return true;
        }

        private void ScheduleTick(double now, double secondsPerBeat)
        {
            if (art.uiMoveSound == null) return;
            int beat = Math.Max(nextTick, (int)Math.Ceiling((now + .005 - origin) / secondsPerBeat));
            double at = origin + beat * secondsPerBeat;
            if (at > now + .2) return;
            // Two sources in turn: scheduling a source again would cancel a tick it still has to play.
            var source = ticks[beat & 1];
            source.clip = art.uiMoveSound;
            source.volume = Mathf.Clamp01(art.uiMoveVolume * (beat % BeatsPerBar == 0 ? TickAccent : 1)) * GameFlow.MusicVolume;
            source.PlayScheduled(at + GameFlow.MusicSyncSeconds);
            nextTick = beat + 1;
        }

        private float AccentOf(int index) => index % BeatsPerBar == 0 ? 1 : Mathf.Clamp01(art.mainMenuOffbeat);
        private static int LastIndexOfRound(double secondsPerBeat, double firstBeat, double loop) =>
            Math.Max(0, (int)Math.Ceiling((loop - firstBeat) / secondsPerBeat) - 1);

        /// <summary>
        /// The latest beat <paramref name="elapsed"/> seconds after the clock started (with music: after its first sample):
        /// its index from the first beat and the seconds since it. Beats fall every <paramref name="secondsPerBeat"/> from
        /// <paramref name="firstBeat"/>. With a <paramref name="loop"/> length (the music's; 0 = none) they start again each time
        /// round, and the stretch before the first beat of a later round still belongs to the last beat of the round before.
        /// False before the very first beat.
        /// </summary>
        public static bool LastBeat(double elapsed, double secondsPerBeat, double firstBeat, double loop, out int index, out double age)
        {
            index = -1; age = double.PositiveInfinity;
            if (secondsPerBeat <= 0 || elapsed < 0) return false;
            bool looping = loop > 0 && firstBeat < loop;
            double position = looping ? elapsed % loop : elapsed;
            if (position >= firstBeat)
            {
                index = (int)Math.Floor((position - firstBeat) / secondsPerBeat);
                age = position - firstBeat - index * secondsPerBeat;
                return true;
            }
            if (!looping || elapsed < loop) return false;
            index = LastIndexOfRound(secondsPerBeat, firstBeat, loop);
            age = position + loop - firstBeat - index * secondsPerBeat;
            return true;
        }

        private void OnDestroy()
        {
            if (music != null) music.Stop();
            foreach (var source in ticks) if (source != null) source.Stop();
        }
    }
}
