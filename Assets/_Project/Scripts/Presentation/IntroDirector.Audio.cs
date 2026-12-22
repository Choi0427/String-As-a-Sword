using System.Collections.Generic;
using StringAsASword.Core;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // Sound, scheduled on the story timeline.
    public sealed partial class IntroDirector
    {
        // ---------------------------------------------------------------- sound (scheduled on the story timeline)
        /// <summary>
        /// A sound on a beat: a clip of <see cref="PrologueDefinition"/> by name, at a level. A cue with <see cref="Unless"/>
        /// stands in for that clip: it plays only while that clip is not delivered.
        /// </summary>
        public struct Cue
        {
            public float Beat; public string Clip; public float Volume; public string Unless;
            public Cue(float b, string c, float v = 1, string unless = null) { Beat = b; Clip = c; Volume = v; Unless = unless; }
        }
        /// <summary>The noise's crackle at its level: about as loud as a piece set down.</summary>
        public const float NoiseVolume = .3f;
        /// <summary>
        /// The chains' short double contact as the knight struggles: a pull, then the stop as the strings go taut.
        /// </summary>
        public const float ChainLead = .115f, ChainPullVolume = .32f, ChainStopVolume = .58f;
        /// <summary>The discarded noise coming back in the face shot: its crackle at <see cref="NoiseVolume"/> times these, loudest first.</summary>
        public static readonly float[] ScatterFalloff = { 1, .85f, .7f, .6f, .5f };
        /// <summary>The staff's bass line: its root (F#2, on the lanes' downbeat) and the four notes after it.</summary>
        public const float BassRootVolume = .28f, BassVolume = .22f;
        /// <summary>A piece set down hard: the knight pinned to its square.</summary>
        public const float HeavyPlace = 1.8f;
        /// <summary>Section A's sounds, on story beats 0-32 (the guide tracks render these too).</summary>
        public static List<Cue> SectionACues()
        {
            var cues = new List<Cue>();
            // The king's beat is a chess clock (S2) on every beat: the knight's off-beat tries are only heard against it.
            for (int b = 0; b < IntroTimeline.LoopStart; b++) cues.Add(new Cue(b, PrologueDefinition.ClockName, b % 4 == 0 ? .45f : .3f));
            // A piece set down every two beats 4-14; the knight's first try (16) and the king putting it back (17, 19) on the beat too.
            for (int k = 0; k < Plies; k++) cues.Add(new Cue(PlyLand(k) + .02f, PrologueDefinition.PlaceName));
            foreach (float t in new[] { Try1, Back1, Back2 }) cues.Add(new Cue(t + .02f, PrologueDefinition.PlaceName));
            // The second try lands between the beats, and the noise is born of it; nothing is set down on 18 or 20.
            cues.Add(new Cue(Try2, PrologueDefinition.NoiseName, NoiseVolume));
            cues.Add(new Cue(Try2 + .02f, PrologueDefinition.PlaceName));
            cues.Add(new Cue(Try3, PrologueDefinition.NoiseName, NoiseVolume * 1.4f));
            cues.Add(new Cue(Caught + .2f, PrologueDefinition.StrainName));
            cues.Add(new Cue(Pinned + .02f, PrologueDefinition.PlaceName, HeavyPlace));
            cues.Add(new Cue(KeySlam, PrologueDefinition.TunerSlamName, .48f));
            for (int i = 0; i < Struggles.Length; i++)
            {
                float t = Struggles[i], force = i == 0 ? 1f : 1.15f;
                cues.Add(new Cue(t, PrologueDefinition.StrainName));
                // A short double contact ending exactly when the strings pull taut.
                float stop = t + StruggleCatch;
                cues.Add(new Cue(stop - ChainLead, PrologueDefinition.ChainPullName, ChainPullVolume * force));
                cues.Add(new Cue(stop, PrologueDefinition.ChainStopName, ChainStopVolume * force));
            }
            cues.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            return cues;
        }
        /// <summary>One waiting bar's sounds, in beats from its bar line.</summary>
        public static List<Cue> WaitBarCues()
        {
            var cues = new List<Cue> { new Cue(0, PrologueDefinition.StrainName) };
            for (int b = 0; b < IntroTimeline.LoopBeats; b++) cues.Add(new Cue(b, PrologueDefinition.ClockName, b == 0 ? .45f : .3f));
            cues.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            return cues;
        }
        /// <summary>Section B's sounds, in beats after the tear (20 beats to the handover).</summary>
        public static List<Cue> SectionBCues()
        {
            // The pluck, then silence while the string becomes the sword; the clock comes back with the lanes (story 40).
            var cues = new List<Cue>
            {
                new Cue(0, PrologueDefinition.PluckName),
                new Cue(0, PrologueDefinition.NoiseName, NoiseVolume, PrologueDefinition.PluckName),
                new Cue(.02f, PrologueDefinition.PlaceName, HeavyPlace, PrologueDefinition.PluckName),
            };
            // The five strings left become the staff to a plain bass line in the song's key (F#m): one note as each line
            // launches, on the eighth notes from the lanes' downbeat, the root first and a little louder. It rings out before
            // the cut to the face shot (48). A composed section B, once delivered, plays instead.
            for (int j = LaneZ.Length - 1; j >= 0; j--)
            {
                int number = LaneZ.Length - j;
                cues.Add(new Cue(LaneStart(j) - TearStory, PrologueDefinition.BassNoteName(number), number == 1 ? BassRootVolume : BassVolume, PrologueDefinition.CueBName));
            }
            for (int b = (int)(Lanes - TearStory); b < IntroTimeline.AfterTear; b++)
                cues.Add(new Cue(b, PrologueDefinition.ClockName, (TearStory + b) % 4 == 0 ? .45f : .3f));
            // The discarded noise comes back: each piece of it with the crackle the knight's off-beat jumps made, quieter as
            // they spread.
            for (int i = 0; i < ScatterFalloff.Length; i++)
                cues.Add(new Cue(FragmentStart(i) - TearStory, PrologueDefinition.NoiseName, NoiseVolume * ScatterFalloff[i]));
            cues.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            return cues;
        }
        private readonly List<Cue> before = new List<Cue>(), after = new List<Cue>(), waitBar = new List<Cue>();
        private readonly List<AudioSource> sources = new List<AudioSource>(), loopSources = new List<AudioSource>();
        private int nextEvent, nextBar, nextAfter, nextSource;
        private bool handoverTick;
        private void BuildAudio()
        {
            for (int i = 0; i < 24; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false; source.spatialBlend = 0; source.ignoreListenerPause = true;
                sources.Add(source);
            }
            // The composed cue (S1-B): a source of its own for each piece; two take turns for the waiting bar so a bar's tail
            // is not cut by the next. It plays under the sounds.
            stemA = StemSource(data.cueA); stemB = StemSource(data.cueB);
            if (data.cueWait != null) waitSources = new[] { StemSource(data.cueWait), StemSource(data.cueWait) };
            foreach (var clip in new[] { data.Tick(false), data.Tick(true) }) if (clip != null) clip.LoadAudioData();
            before.AddRange(SectionACues());
            after.AddRange(SectionBCues());
            // Render the five bass notes before playback, away from the DSP scheduling deadline.
            if (data.cueB == null) for (int i = 1; i <= LaneZ.Length; i++) data.Clip(PrologueDefinition.BassNoteName(i));
            waitBar.AddRange(WaitBarCues());
        }
        private AudioSource stemA, stemB;
        private AudioSource[] waitSources;
        private int nextWait;
        private IEnumerable<AudioSource> Stems()
        {
            yield return stemA; yield return stemB;
            if (waitSources != null) foreach (var w in waitSources) yield return w;
        }
        private AudioSource StemSource(AudioClip clip)
        {
            if (clip == null) return null;
            clip.LoadAudioData();
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = 0; source.ignoreListenerPause = true;
            return source;
        }
        /// <summary>
        /// A composed piece whose first sample belongs on <paramref name="at"/> (DSP time). Late, it starts now from the
        /// matching sample, so it still ends where it should (on the song's start, for section B).
        /// </summary>
        private void PlayStem(AudioSource source, AudioClip clip, double at, double now)
        {
            if (source == null || clip == null) return;
            if (now <= 0) now = AudioSettings.dspTime;
            source.Stop(); source.clip = clip;
            source.volume = data.cueVolume * GameFlow.MusicVolume;
            double start = System.Math.Max(at, now + .02);
            int skip = (int)((start - at) * clip.frequency);
            if (skip >= clip.samples) return;
            source.timeSamples = skip;
            source.PlayScheduled(start);
        }
        /// <summary>Tests: the composed pieces' sources (null where none is assigned).</summary>
        internal AudioSource StemASource => stemA;
        internal AudioSource StemBSource => stemB;
        internal AudioSource[] WaitSources => waitSources;
        /// <summary>Tests: the sounds' sources.</summary>
        internal IReadOnlyList<AudioSource> PoolSources => sources;
        /// <summary>Tests: the DSP time of intro beat 0.</summary>
        internal double OriginDsp => origin;
        /// <summary>Tests: the intro beat the string tore on (-1 before).</summary>
        internal double TearIntroBeat => tearIntroBeat;
        private void ScheduleAudio(double now)
        {
            const double ahead = .25;
            if (!Torn)
            {
                while (nextEvent < before.Count && origin + before[nextEvent].Beat * spb <= now + ahead)
                { Play(before[nextEvent], origin + before[nextEvent].Beat * spb, now, null); nextEvent++; }
                // The waiting bar: the clock on each beat and the strained string, again and again until J.
                double bar = origin + (IntroTimeline.LoopStart + nextBar * IntroTimeline.LoopBeats) * spb;
                if (bar <= now + ahead)
                {
                    if (waitSources != null)
                    {
                        var wait = waitSources[nextWait++ % waitSources.Length];
                        PlayStem(wait, data.cueWait, bar, now);
                        if (!loopSources.Contains(wait)) loopSources.Add(wait);
                    }
                    foreach (var cue in waitBar) Play(cue, bar + cue.Beat * spb, now, loopSources);
                    nextBar++;
                }
            }
            else
            {
                double tear = origin + tearIntroBeat * spb;
                while (nextAfter < after.Count && tear + after[nextAfter].Beat * spb <= now + ahead)
                { Play(after[nextAfter], tear + after[nextAfter].Beat * spb, now, null); nextAfter++; }
                // With the tutorial next, its chess clock begins with an accent on the handover downbeat. The tutorial only
                // starts on the frame after that beat, too late to schedule it, so the prologue puts it there (it rings on).
                if (!handoverTick && game.TutorialFollowsPrologue && HandoverDsp <= now + ahead)
                { Play(new Cue(0, PrologueDefinition.ClockName, .45f), HandoverDsp, now, null); handoverTick = true; }
            }
        }
        private void Play(Cue cue, double at, double now, List<AudioSource> track)
        {
            if (cue.Unless != null && data.Clip(cue.Unless) != null) return;
            // The clock is the recorded take when delivered (S2-A): an accent on the bar line (the louder placeholder cue).
            bool clock = PrologueDefinition.IsClock(cue.Clip), accent = clock && cue.Volume >= .45f;
            var clip = clock ? data.Tick(accent) : data.Clip(cue.Clip);
            if (clip == null) return;
            var source = sources[nextSource]; nextSource = (nextSource + 1) % sources.Count;
            source.Stop(); source.clip = clip;
            source.volume = data.volume * GameFlow.MusicVolume * (clock ? data.TickVolume(accent) : cue.Volume);
            source.PlayScheduled(System.Math.Max(at, now + .01));
            if (track != null && !track.Contains(source)) track.Add(source);
        }
    }
}
