using NUnit.Framework;
using StringAsASword.Core;

namespace StringAsASword.Tests
{
    public sealed class FinaleStrikesTests
    {
        // A triplet 172 ms apart, the song's Good window, a deadline well after the notes.
        private static readonly double[] Notes = { 10.0, 10.172, 10.344 };
        private const double Good = .14, Deadline = 14, Gap = .172;
        private static FinaleStrikes Make() => new FinaleStrikes(Notes, Good, 0, Deadline);

        [Test] public void TheRollOpensWhenItsFirstNoteReachesTheLine()
        {
            var strikes = Make();
            Assert.That(strikes.Open(Notes[0] - Good - .01), Is.False);
            Assert.That(strikes.Press(Notes[0] - Good - .01, true, out _), Is.False, "Too early: the notes are still coming.");
            Assert.That(strikes.Open(Notes[0] - Good), Is.True);
            Assert.That(strikes.Press(Notes[0] - Good, true, out int first));
            Assert.That(first, Is.Zero);
        }
        [Test] public void ThreePressesAtAnyPaceStrikeThreeTimes()
        {
            var strikes = Make();
            // The notes wait: seconds apart or all at once, every press is one strike.
            double[] presses = { Notes[0] + 2, Notes[0] + 2.01, Notes[0] + 3.5 };
            for (int i = 0; i < 3; i++)
            {
                Assert.That(strikes.Press(presses[i], true, out int strike));
                Assert.That(strike, Is.EqualTo(i));
            }
            Assert.That(strikes.Done);
            Assert.That(strikes.LastStrikeTime, Is.EqualTo(presses[2]));
        }
        [Test] public void APressOffTheAttackRowDoesNothing()
        {
            var strikes = Make();
            Assert.That(strikes.Press(Notes[0] + 1, false, out _), Is.False);
            Assert.That(strikes.Struck, Is.Zero);
            Assert.That(strikes.Press(Notes[0] + 1.1, true, out _), Is.True);
            Assert.That(strikes.Struck, Is.EqualTo(1));
        }
        [Test] public void NothingFiresByItselfBeforeTheDeadline()
        {
            var strikes = Make();
            Assert.That(strikes.Advance(Notes[2] + 1, out _), Is.False);
            Assert.That(strikes.Press(Notes[2] + 1, true, out _));
            Assert.That(strikes.Advance(Deadline - .01, out _), Is.False, "A started roll waits for the player too.");
            Assert.That(strikes.Struck, Is.EqualTo(1));
        }
        [Test] public void TheSongPerformsWhatIsLeftFromTheDeadline()
        {
            var strikes = Make();
            Assert.That(strikes.Advance(Deadline, out int first));
            Assert.That(first, Is.Zero);
            Assert.That(strikes.Advance(Deadline + .1, out _), Is.False, "One note of the triplet apart.");
            Assert.That(strikes.Advance(Deadline + Gap, out int second));
            Assert.That(second, Is.EqualTo(1));
            Assert.That(strikes.Advance(Deadline + 2 * Gap, out int third));
            Assert.That(third, Is.EqualTo(2));
            Assert.That(strikes.Done);
        }
        [Test] public void TheDeadlineFinishesARollThePlayerStarted()
        {
            var strikes = Make();
            Assert.That(strikes.Press(Notes[0] + 1, true, out _));
            Assert.That(strikes.Advance(Deadline, out int second));
            Assert.That(second, Is.EqualTo(1));
            Assert.That(strikes.Advance(Deadline + Gap, out int third));
            Assert.That(third, Is.EqualTo(2));
        }
        [Test] public void AFourthPressDoesNothing()
        {
            var strikes = Make();
            for (int i = 0; i < 3; i++) Assert.That(strikes.Press(Notes[0] + i, true, out _));
            Assert.That(strikes.Press(Notes[0] + 4, true, out _), Is.False);
            Assert.That(strikes.Advance(Deadline + 5, out _), Is.False);
            Assert.That(strikes.Struck, Is.EqualTo(3));
        }
        [Test] public void ResetStartsOver()
        {
            var strikes = Make();
            strikes.Press(Notes[0] + 1, true, out _);
            strikes.Reset();
            Assert.That(strikes.Struck, Is.Zero);
            Assert.That(double.IsNegativeInfinity(strikes.LastStrikeTime));
        }
    }
}
