using System.Collections.Generic;
using NUnit.Framework;
using StringAsASword.Presentation;
using UnityEngine;

namespace StringAsASword.Tests
{
    /// <summary>The prologue's sounds (intro review S1-B, S2-A, prologue revision R6-A): what plays when a delivered file is or is not there.</summary>
    public sealed class PrologueDefinitionTests
    {
        private PrologueDefinition data;
        private AudioClip placeholder, tick, accent;
        [SetUp] public void SetUp()
        {
            placeholder = AudioClip.Create("clock", 480, 1, 48000, false);
            tick = AudioClip.Create("Clock_Tick", 480, 1, 48000, false);
            accent = AudioClip.Create("Clock_Accent", 480, 1, 48000, false);
            data = ScriptableObject.CreateInstance<PrologueDefinition>();
            data.clips = new[] { placeholder };
        }
        [TearDown] public void TearDown() { foreach (var o in new Object[] { data, placeholder, tick, accent }) Object.DestroyImmediate(o); }

        [Test] public void TheClockIsTheRecordedTakeWhenThereIsOneAndThePlaceholderOtherwise()
        {
            Assert.That(PrologueDefinition.IsClock(placeholder.name));
            Assert.That(data.Tick(false), Is.SameAs(placeholder));
            Assert.That(data.Tick(true), Is.SameAs(placeholder));
            Assert.That(data.TickVolume(true), Is.GreaterThan(data.TickVolume(false)), "The placeholder is made louder on bar lines.");
            data.clockTick = tick;
            Assert.That(data.Tick(true), Is.SameAs(tick), "Only the tick delivered: it plays on bar lines too.");
            data.clockAccent = accent;
            Assert.That(data.Tick(false), Is.SameAs(tick));
            Assert.That(data.Tick(true), Is.SameAs(accent));
            Assert.That(data.TickVolume(true), Is.EqualTo(data.TickVolume(false)), "A recorded accent carries its own accent.");
            data.clockTick = null;
            Assert.That(data.Tick(false), Is.SameAs(accent), "Only the accent delivered: it plays on every beat.");
        }
        [Test] public void TheStringRecordingsComeFromTheirSlotsAndAreMissingUntilDelivered()
        {
            Assert.That(data.Clip(PrologueDefinition.StrainName), Is.Null);
            Assert.That(data.Clip(PrologueDefinition.PluckName), Is.Null);
            var pluck = AudioClip.Create("String_Pluck", 480, 1, 48000, false);
            try
            {
                data.stringPluck = pluck;
                Assert.That(data.Clip(PrologueDefinition.PluckName), Is.SameAs(pluck));
                Assert.That(data.Clip("String_Pluck"), Is.Null, "Slots are found by cue name, not by file name.");
            }
            finally { Object.DestroyImmediate(pluck); }
        }
        [Test] public void OnlyKnownSoundsAreCuedAndThePluckHasAStandIn()
        {
            var palette = new List<string> { PrologueDefinition.ClockName, PrologueDefinition.PlaceName, PrologueDefinition.NoiseName, PrologueDefinition.DistortionName,
                PrologueDefinition.StrainName, PrologueDefinition.PluckName, PrologueDefinition.TunerSlamName,
                PrologueDefinition.ChainPullName, PrologueDefinition.ChainStopName };
            for (int i = 1; i <= 5; i++) palette.Add(PrologueDefinition.BassNoteName(i));
            var all = new List<IntroDirector.Cue>();
            all.AddRange(IntroDirector.SectionACues()); all.AddRange(IntroDirector.WaitBarCues()); all.AddRange(IntroDirector.SectionBCues());
            foreach (var cue in all) Assert.That(palette, Does.Contain(cue.Clip), $"beat {cue.Beat}: {cue.Clip}");
            var b = IntroDirector.SectionBCues();
            Assert.That(b.Exists(c => c.Beat == 0 && c.Clip == PrologueDefinition.PluckName && c.Unless == null));
            Assert.That(b.FindAll(c => c.Unless == PrologueDefinition.PluckName), Has.Count.EqualTo(2), "The crackle and a heavy piece, until the pluck is delivered.");
        }
        [Test] public void ChainsCatchAtThePeakOfEachStruggleOnly()
        {
            bool Chain(IntroDirector.Cue c) => c.Clip == PrologueDefinition.ChainPullName || c.Clip == PrologueDefinition.ChainStopName;
            var hits = IntroDirector.SectionACues().FindAll(Chain);
            Assert.That(hits.Count, Is.EqualTo(4));
            for (int i = 0; i < 2; i++)
            {
                float start = 24 + 2 * i; // the struggles on the king's two-beat pulse after the pin (22)
                var pull = hits[2 * i];
                var stop = hits[2 * i + 1];
                Assert.That(pull.Clip, Is.EqualTo(PrologueDefinition.ChainPullName));
                Assert.That(stop.Beat - pull.Beat, Is.EqualTo(.115f).Within(.00001f));
                Assert.That(stop.Clip, Is.EqualTo(PrologueDefinition.ChainStopName));
                Assert.That(stop.Beat, Is.EqualTo(start + .35f).Within(.00001f));
                Assert.That(stop.Volume, Is.GreaterThan(pull.Volume));
            }
            Assert.That(IntroDirector.WaitBarCues().Exists(Chain), Is.False);
            Assert.That(IntroDirector.SectionBCues().Exists(Chain), Is.False);
        }
        [Test] public void AllSixTuningKeysStrikeTogetherOneBeatAfterTheKnight()
        {
            var hits = IntroDirector.SectionACues().FindAll(c => c.Clip == PrologueDefinition.TunerSlamName);
            Assert.That(hits.Count, Is.EqualTo(1));
            Assert.That(hits[0].Beat, Is.EqualTo(23f), "one beat after the knight is pinned (22)");
            Assert.That(hits[0].Volume, Is.GreaterThan(0));
        }
        [Test] public void TheStaffFormsToABassLineInFSharpMinorOnTheEighthNotes()
        {
            var b = IntroDirector.SectionBCues();
            Assert.That(b.Exists(c => c.Clip.StartsWith("lane_")), Is.False, "No guitar notes as the staff forms.");
            var notes = b.FindAll(c => c.Clip.StartsWith("bass_"));
            Assert.That(notes.Count, Is.EqualTo(5));
            // Pitch classes of F# natural minor (C = 0): F# G# A B C# D E.
            var key = new[] { 6, 8, 9, 11, 1, 2, 4 };
            double spb = 60.0 / 87;
            for (int i = 0; i < notes.Count; i++)
            {
                Assert.That(notes[i].Clip, Is.EqualTo(PrologueDefinition.BassNoteName(i + 1)));
                Assert.That(notes[i].Beat, Is.EqualTo(4 + .5f * i).Within(.00001f), "One note a line, on the eighth notes from the lanes' downbeat.");
                Assert.That(notes[i].Unless, Is.EqualTo(PrologueDefinition.CueBName), "A composed section B plays instead.");
                Assert.That(notes[i].Volume, Is.GreaterThan(0));
                if (i > 0) Assert.That(notes[i].Volume, Is.LessThan(notes[0].Volume), "The root a little louder.");
                int pitch = (int)System.Math.Round(69 + 12 * System.Math.Log(PrologueDefinition.BassHz[i] / 440.0, 2));
                Assert.That(key, Does.Contain(((pitch % 12) + 12) % 12), $"Note {i} is in F# minor.");
            }
            Assert.That(System.Math.Round(69 + 12 * System.Math.Log(PrologueDefinition.BassHz[0] / 440.0, 2)) % 12, Is.EqualTo(6), "It opens on F#.");
            Assert.That(notes[4].Beat + 3.2 / spb, Is.LessThan(12), "It has rung out before the cut to the face shot.");
        }
        [Test] public void BassNotesAreSynthesisedUntilRecordedAndSectionBIsItsOwnSlot()
        {
            Assert.That(data.Clip(PrologueDefinition.CueBName), Is.Null);
            for (int i = 1; i <= 5; i++)
            {
                string name = PrologueDefinition.BassNoteName(i);
                var note = data.Clip(name);
                Assert.That(note, Is.Not.Null);
                Assert.That(note.name, Does.StartWith("Staff bass"));
                Assert.That(data.Clip(name), Is.SameAs(note), "Rendered once.");
            }
            var recorded = AudioClip.Create("Bass_Fs2", 480, 1, 48000, false);
            var cue = AudioClip.Create("Cue_B", 480, 1, 48000, false);
            try
            {
                data.bassNotes = new[] { recorded };
                Assert.That(data.Clip(PrologueDefinition.BassNoteName(1)), Is.SameAs(recorded));
                Assert.That(data.Clip(PrologueDefinition.BassNoteName(2)).name, Does.StartWith("Staff bass"), "Missing entries stay synthesised.");
                data.cueB = cue;
                Assert.That(data.Clip(PrologueDefinition.CueBName), Is.SameAs(cue));
            }
            finally { Object.DestroyImmediate(recorded); Object.DestroyImmediate(cue); }
        }
        [Test] public void TheKnightsSecondTryLandsBetweenTheBeatsOfAClockThatNeverStops()
        {
            var a = IntroDirector.SectionACues();
            bool Clock(List<IntroDirector.Cue> cues, float beat) => cues.Exists(c => c.Beat == beat && PrologueDefinition.IsClock(c.Clip));
            bool Place(float from, float to) => a.Exists(c => c.Beat >= from && c.Beat < to && c.Clip == PrologueDefinition.PlaceName);
            for (int beat = 0; beat < IntroTimeline.LoopStart; beat++) Assert.That(Clock(a, beat), $"The clock ticks on beat {beat}: an off beat is only heard against it.");
            Assert.That(a.FindAll(c => c.Clip == PrologueDefinition.PlaceName && c.Beat < 15), Has.Count.EqualTo(6), "One piece set down every two beats, 4-14.");
            for (int k = 0; k < 6; k++) Assert.That(Place(4 + 2 * k, 4 + 2 * k + .1f), $"Ply {k} is set down on beat {4 + 2 * k}.");
            Assert.That(Place(5, 5.1f) || Place(7, 7.1f) || Place(13, 13.1f), Is.False, "The king lights the square on the beat before; nothing is set down on it.");
            Assert.That(Place(16, 16.1f), "The first try lands on the beat (the wrong square).");
            Assert.That(Place(17, 17.1f) && Place(19, 19.1f), "The king puts it back on the beat, twice.");
            Assert.That(Place(18, 18.1f), Is.False, "Nothing is set down on the knight's beat.");
            Assert.That(Place(18.45f, 18.6f), "The second try lands half a beat off.");
            Assert.That(a.Exists(c => c.Beat == 18.5f && c.Clip == PrologueDefinition.NoiseName), "The noise is born of it.");
            Assert.That(Place(20, 20.1f), Is.False, "Nothing on beat 20 either: the third try jumps on the off beat.");
            Assert.That(a.Exists(c => c.Beat == 20.5f && c.Clip == PrologueDefinition.NoiseName));
            var b = IntroDirector.SectionBCues();
            for (int beat = 0; beat < 4; beat++) Assert.That(Clock(b, beat), Is.False, $"Silence while the string becomes the sword ({beat}).");
            Assert.That(Clock(b, 4), "The clock comes back with the lanes.");
        }
        [Test] public void TheDiscardedNoiseComesBackWithTheJumpsCrackleEveryHalfBeatQuieterEachTime()
        {
            var b = IntroDirector.SectionBCues();
            // The crackle at the tear (beat 0) stands in for the pluck; the pieces come from 12.5.
            var d = b.FindAll(c => c.Clip == PrologueDefinition.NoiseName && c.Beat >= 12);
            Assert.That(d, Has.Count.EqualTo(5));
            for (int i = 0; i < d.Count; i++)
            {
                Assert.That(d[i].Beat, Is.EqualTo(12.5f + .5f * i).Within(1e-4f), $"Piece {i} comes on the half beat.");
                Assert.That(d[i].Unless, Is.Null, "Always heard, pluck delivered or not.");
                if (i > 0) Assert.That(d[i].Volume, Is.LessThan(d[i - 1].Volume), "Quieter as they spread.");
            }
            Assert.That(d[0].Volume, Is.EqualTo(IntroDirector.NoiseVolume).Within(1e-4f), "As loud as the knight's off-beat landing.");
            Assert.That(b.Exists(c => c.Clip == PrologueDefinition.StrainName || c.Clip == PrologueDefinition.DistortionName), Is.False);
        }
        [Test] public void APieceMayRunLongerThanItsBeatsButNotShorter()
        {
            double spb = 60.0 / 87;
            Assert.That(PrologueDefinition.CheckLength("Cue_B", 20 * spb, 20, spb), Is.Null, "Exactly its beats.");
            Assert.That(PrologueDefinition.CheckLength("Cue_B", 20 * spb + 3, 20, spb), Is.Null, "A tail is allowed.");
            Assert.That(PrologueDefinition.CheckLength("Cue_B", 20 * spb - .005, 20, spb), Is.Null, "Within 10 ms.");
            Assert.That(PrologueDefinition.CheckLength("Cue_B", 20 * spb - .1, 20, spb), Does.Contain("shorter"));
        }
        /// <summary>
        /// A build holds only the shader variants its material assets use. The prologue's opaque pieces are made from this
        /// asset; made by switching keywords on the boss's see-through material they were not drawn in builds (2026-12-10).
        /// </summary>
        [Test] public void TheOpaquePieceMaterialIsAnAssetSoItsShaderVariantIsInBuilds()
        {
            var template = Resources.Load<Material>(IntroDirector.SideTemplateName);
            Assert.That(template, Is.Not.Null, "Resources/" + IntroDirector.SideTemplateName + ".mat is missing.");
            Assert.That(template.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            Assert.That(template.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), Is.False, "It must be opaque.");
            Assert.That(template.renderQueue, Is.LessThan(2500), "It must draw with the opaque geometry.");
        }
    }
}
