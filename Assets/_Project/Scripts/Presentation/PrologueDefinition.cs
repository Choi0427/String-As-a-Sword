using UnityEngine;

namespace StringAsASword.Presentation
{
    /// <summary>
    /// Data for the prologue cutscene (Resources/Prologue): its sounds and their level. The timing lives in
    /// <see cref="IntroTimeline"/> and <see cref="IntroDirector"/>.
    ///
    /// Alongside the chain clack (also as the discarded noise comes back in the face shot), tuning key impact and five bass
    /// notes in F# minor as the staff forms, the prologue plays the chess clock, a piece set down, the noise's crackle (the
    /// ending's white noise), and two recordings, a string under strain and a string plucked hard (현을 뜯는다, the J). The
    /// last two are slots: until a file is delivered (String As a Sword > Audio > Set Up Prologue Audio) the strain is
    /// silent and the pluck is the crackle over a heavy piece. A composed cue (S1-B) plays on top of them when assigned; see Docs/IntroAssets.md.
    /// </summary>
    [CreateAssetMenu(menuName = "String As a Sword/Prologue", fileName = "Prologue")]
    public sealed class PrologueDefinition : ScriptableObject
    {
        public const string ResourceName = "Prologue";
        /// <summary>Beats of each composed piece (87 BPM): section A, the waiting bar, section B (the tear to the song).</summary>
        public const int CueABeats = 32, CueWaitBeats = 4, CueBBeats = 20;
        /// <summary>How far a piece may fall short of its beats and still count as on length.</summary>
        public const double LengthTolerance = .01;
        /// <summary>The cue names the prologue plays (<see cref="IntroDirector.Cue"/>).</summary>
        public const string ClockName = "clock", PlaceName = "place", NoiseName = "noise", DistortionName = "distortion",
            StrainName = "strain", PluckName = "pluck";

        public const string TunerSlamName = "tuner_slam";
        public const string ChainPullName = "chain_pull", ChainStopName = "chain_stop";

        /// <summary>Stands for the composed section B (<see cref="cueB"/>) in a cue's Unless: the synthesised bass gives way to it.</summary>
        public const string CueBName = "cue_b";
        // The five strings left after the tear become the staff to a plain bass line in the song's key, F# minor (검을현 opens
        // on F#m): F#2 A2 C#3 E3 F#3, one note a line.
        private static readonly string[] BassNames = { "bass_Fs2", "bass_A2", "bass_Cs3", "bass_E3", "bass_Fs3" };
        /// <summary>The bass line's pitches (Hz), in the order the staff lines fly out.</summary>
        public static readonly float[] BassHz = { 92.50f, 110.00f, 138.59f, 164.81f, 185.00f };
        public static string BassNoteName(int number) => BassNames[number - 1];
        private readonly AudioClip[] bassSynth = new AudioClip[BassNames.Length];

        private void OnDisable()
        {
            foreach (var note in bassSynth)
            {
                if (note == null) continue;
                if (Application.isPlaying) Destroy(note);
                else DestroyImmediate(note);
            }
        }

        [Tooltip("The clips found by name: clock, place, noise, distortion, tuner_slam, chain_pull, chain_stop.")]
        public AudioClip[] clips;
        [Tooltip("Level of the clips at full music volume. The song plays at 0.03; the clips are mastered louder than it.")]
        [Range(0, 1)] public float volume = .12f;

        [Header("String recordings (R6-A): silent / stood in for until delivered")]
        [Tooltip("A taut string creaking under strain: the knight pinned to the board, struggling, the waiting bar.")]
        public AudioClip stringStrain;
        [Tooltip("A string plucked hard enough to come away (현을 뜯는다): the player's J. Until delivered, the noise's crackle over a heavy piece stands in.")]
        public AudioClip stringPluck;

        [Header("Composed cue (S1-B): music under the sounds when assigned")]
        [Tooltip("Section A: sample 0 = story beat 0; 32 beats (22.069 s), a tail may run on.")]
        public AudioClip cueA;
        [Tooltip("The waiting bar: sample 0 = its first beat; 4 beats (2.7586 s), played again every bar until J. Its tail overlaps the next.")]
        public AudioClip cueWait;
        [Tooltip("Section B: sample 0 = the tear's beat; 20 beats (13.793 s) to the song's start. Its tail may run under the song.")]
        public AudioClip cueB;
        [Tooltip("Recorded bass notes for the staff, F#2 A2 C#3 E3 F#3 in that order; an empty entry is synthesised. Not played once cueB is assigned.")]
        public AudioClip[] bassNotes;
        [Tooltip("Level of the composed cue at full music volume. The song plays at 0.03: a cue mastered as loud as the song uses the same.")]
        [Range(0, 1)] public float cueVolume = .03f;

        [Header("Tutorial bed: the prologue's music carried on under the tutorial when assigned")]
        [Tooltip("Audio/Tutorial/Tutorial_Loop: the same piece as cueB, cut from the sample where cueB's 20 beats end, on the 87 BPM grid, looped whole bars (its end crossfades back into the bar before its start). cueB's tail overlaps its first beats (TutorialDirector.BedCrossfadeBeats, linear on both), so the music runs on unbroken; it dies away with the clock before the song. Played at cueVolume.")]
        public AudioClip tutorialLoop;

        [Header("Chess clock (S2-A): replaces the placeholder 'clock' when assigned")]
        [Tooltip("The clock on an ordinary beat.")]
        public AudioClip clockTick;
        [Tooltip("The clock on a bar line. Recorded in the same session as the tick: its own level carries the accent.")]
        public AudioClip clockAccent;

        /// <summary>
        /// The clip a cue names: the string recordings and section B from their slots (null until delivered), the staff's bass
        /// notes recorded or else synthesised, the rest by clip name.
        /// </summary>
        public AudioClip Clip(string clipName)
        {
            if (clipName == StrainName) return stringStrain;
            if (clipName == PluckName) return stringPluck;
            if (clipName == CueBName) return cueB;
            int note = System.Array.IndexOf(BassNames, clipName);
            if (note >= 0)
            {
                if (bassNotes != null && note < bassNotes.Length && bassNotes[note] != null) return bassNotes[note];
                if (bassSynth[note] == null) bassSynth[note] = MenuStrings.Bass("Staff bass " + BassNames[note], BassHz[note]);
                return bassSynth[note];
            }
            if (clips == null) return null;
            foreach (var clip in clips) if (clip != null && clip.name == clipName) return clip;
            return null;
        }
        /// <summary>The clock for a beat: the recorded takes when delivered (the accent on bar lines), else the placeholder.</summary>
        public AudioClip Tick(bool accent)
        {
            if (accent && clockAccent != null) return clockAccent;
            if (clockTick != null) return clockTick;
            return clockAccent != null ? clockAccent : Clip(ClockName);
        }
        /// <summary>
        /// Level of a clock beat (times <see cref="volume"/>). The placeholder is one sound, made louder on bar lines; a
        /// recorded accent take carries its own accent, so both takes play at the same level.
        /// </summary>
        public float TickVolume(bool accent) => clockAccent != null || accent ? .45f : .3f;
        public static bool IsClock(string clipName) => clipName == ClockName;
        /// <summary>
        /// Checks a composed piece's length against its beats: null when it is long enough (a tail is allowed), otherwise
        /// what is wrong, for the setup menu's report.
        /// </summary>
        public static string CheckLength(string name, double seconds, int beats, double secondsPerBeat)
        {
            double wanted = beats * secondsPerBeat;
            if (seconds < wanted - LengthTolerance)
                return $"{name}: {seconds:0.000} s is shorter than {beats} beats ({wanted:0.000} s).";
            return null;
        }
    }
}
