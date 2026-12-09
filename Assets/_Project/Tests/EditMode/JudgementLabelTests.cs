using NUnit.Framework;
using StringAsASword.Board;
using StringAsASword.Combat;
using StringAsASword.Player;
using StringAsASword.Presentation;
using StringAsASword.Rhythm;

namespace StringAsASword.Tests
{
    public sealed class JudgementLabelTests
    {
        [Test]
        public void EveryGradeHasItsWord()
        {
            Assert.That(JudgementLabel.TextFor(Judgement.Perfect), Is.EqualTo(JudgementLabel.Perfect));
            Assert.That(JudgementLabel.TextFor(Judgement.Good), Is.EqualTo(JudgementLabel.Good));
            Assert.That(JudgementLabel.TextFor(Judgement.Miss), Is.EqualTo(JudgementLabel.Miss));
            Assert.That(JudgementLabel.TextFor(Judgement.None), Is.Null, "no judgement, nothing to write");
        }

        [Test]
        public void PerfectCountsItsStreakFromThree()
        {
            Assert.That(JudgementLabel.TextFor(Judgement.Perfect, 2), Is.EqualTo("PERFECT"));
            Assert.That(JudgementLabel.TextFor(Judgement.Perfect, 3), Is.EqualTo("PERFECT ×3"));
            Assert.That(JudgementLabel.TextFor(Judgement.Perfect, 12), Is.EqualTo("PERFECT ×12"));
            Assert.That(JudgementLabel.TextFor(Judgement.Good, 12), Is.EqualTo("GOOD"));
            Assert.That(JudgementLabel.TextFor(Judgement.Miss, 12), Is.EqualTo("MISS"));
        }

        [Test]
        public void SessionTracksPerfectStreak()
        {
            var judge = new RhythmJudge(new AuthoredBeatTimeline(87, new[] { 1.0, 2.0, 3.0, 4.0, 5.0 }), .07, .14);
            var session = new RhythmSession(new BoardState(), judge, new GridPosition(3, 3), 5, null);
            session.RequestGuard(1.0); session.RequestGuard(2.0);
            Assert.That(session.PerfectStreak, Is.EqualTo(2));
            session.RequestGuard(3.1); // a Good ends the streak
            Assert.That(session.PerfectStreak, Is.Zero);
            session.RequestGuard(4.0);
            Assert.That(session.PerfectStreak, Is.EqualTo(1));
            session.Advance(6.0); // note 5 is never played
            Assert.That(session.PerfectStreak, Is.Zero);
            Assert.That(session.BestPerfectStreak, Is.EqualTo(2));
            session.Reset();
            Assert.That(session.BestPerfectStreak, Is.Zero);
        }
    }
}
