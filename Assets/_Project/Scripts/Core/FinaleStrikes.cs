namespace StringAsASword.Core
{
    /// <summary>
    /// The three finishing strikes the player performs with J once the boss is empty. The three notes stop at the judge line
    /// and wait there (a drum roll): each J press from the attack row performs the next one, with no timing to hit and no way
    /// to fail. Strikes still left when the song is about to end are performed by the song. Pure logic on song time;
    /// PrototypeGame feeds it.
    /// </summary>
    public sealed class FinaleStrikes
    {
        public const int Count = 3;
        private readonly double open, gap, deadline;
        private double lastTime = double.NegativeInfinity;
        public int Struck { get; private set; }
        public bool Done => Struck >= Count;
        /// <summary>Song time of the latest strike (the third, once Done); -inf before the first.</summary>
        public double LastStrikeTime => lastTime;

        /// <param name="noteTimes">Song times of the three strike notes.</param>
        /// <param name="deadline">Song time at which the song performs whatever strikes are still left.</param>
        public FinaleStrikes(double[] noteTimes, double goodWindow, double inputOffset, double deadline)
        {
            if (noteTimes == null || noteTimes.Length != Count) throw new System.ArgumentException("Three strike notes are needed.", nameof(noteTimes));
            // The roll opens when its first note reaches the judge line (a Good window early, as for any note).
            open = noteTimes[0] + inputOffset - goodWindow;
            gap = System.Math.Max(.05, System.Math.Min(noteTimes[1] - noteTimes[0], noteTimes[2] - noteTimes[1]));
            this.deadline = deadline;
        }
        public void Reset() { Struck = 0; lastTime = double.NegativeInfinity; }

        /// <summary>The first strike note has reached the judge line: presses count from now on.</summary>
        public bool Open(double songTime) => songTime >= open;

        /// <summary>A J press: performs the next strike when the roll is open and the knight stands on the attack row.</summary>
        public bool Press(double songTime, bool onAttackRow, out int strike)
        {
            strike = Struck;
            if (Done || !onAttackRow || !Open(songTime)) return false;
            lastTime = songTime; Struck++;
            return true;
        }

        /// <summary>
        /// The song's own strikes: from the deadline it performs what is left, wherever the knight stands, one note of the
        /// triplet apart. At most one strike per call.
        /// </summary>
        public bool Advance(double songTime, out int strike)
        {
            strike = Struck;
            if (Done || songTime < deadline || !Open(songTime) || songTime < lastTime + gap) return false;
            lastTime = songTime; Struck++;
            return true;
        }
    }
}
