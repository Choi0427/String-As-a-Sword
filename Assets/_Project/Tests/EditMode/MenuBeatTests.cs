using NUnit.Framework;
using StringAsASword.Presentation;

namespace StringAsASword.Tests
{
    public sealed class MenuBeatTests
    {
        private const double Beat = 60.0 / 87;

        [Test]
        public void TheSilentClockBeatsAt87BpmFromItsStart()
        {
            Assert.That(MenuBeat.LastBeat(-.01, Beat, 0, 0, out _, out _), Is.False, "nothing before the clock starts");
            Assert.That(MenuBeat.LastBeat(0, Beat, 0, 0, out int index, out double age));
            Assert.That(index, Is.Zero); Assert.That(age, Is.Zero.Within(1e-9));
            MenuBeat.LastBeat(Beat * 5 + .1, Beat, 0, 0, out index, out age);
            Assert.That(index, Is.EqualTo(5)); Assert.That(age, Is.EqualTo(.1).Within(1e-9));
            MenuBeat.LastBeat(Beat * 1000 + .02, Beat, 0, 0, out index, out age);
            Assert.That(index, Is.EqualTo(1000), "no drift over a long stay on the menu");
            Assert.That(age, Is.EqualTo(.02).Within(1e-6));
        }

        [Test]
        public void BeatOneFallsWhereTheMusicSaysItDoes()
        {
            // Music with a 0.5 s lead-in before beat 1.
            Assert.That(MenuBeat.LastBeat(.4, Beat, .5, 0, out _, out _), Is.False, "no pulse during the lead-in");
            MenuBeat.LastBeat(.5 + Beat * 2 + .05, Beat, .5, 0, out int index, out double age);
            Assert.That(index, Is.EqualTo(2)); Assert.That(age, Is.EqualTo(.05).Within(1e-9));
        }

        [Test]
        public void TheBeatStartsAgainEachTimeTheMusicLoops()
        {
            // A 16-beat loop with beat 1 on its first sample: round two starts on beat 0 again, exactly on time.
            double loop = Beat * 16;
            MenuBeat.LastBeat(loop * 3 + Beat * 4 + .03, Beat, 0, loop, out int index, out double age);
            Assert.That(index, Is.EqualTo(4)); Assert.That(age, Is.EqualTo(.03).Within(1e-6));
            MenuBeat.LastBeat(loop - .01, Beat, 0, loop, out index, out _);
            Assert.That(index, Is.EqualTo(15));
        }

        [Test]
        public void BeforeBeatOneOfALaterRoundTheLastBeatRingsOn()
        {
            // A loop of 8 beats and a bit, with beat 1 at 0.3 s: its last beat (7) is followed by the tail and the next lead-in.
            double first = .3, loop = first + Beat * 7 + .5;
            Assert.That(MenuBeat.LastBeat(loop + .1, Beat, first, loop, out int index, out double age), "later rounds keep ringing");
            Assert.That(index, Is.EqualTo(7));
            Assert.That(age, Is.EqualTo(.5 + .1).Within(1e-9), "seconds since beat 7 of the round before");
            MenuBeat.LastBeat(loop + first + .01, Beat, first, loop, out index, out age);
            Assert.That(index, Is.Zero); Assert.That(age, Is.EqualTo(.01).Within(1e-9));
        }

        [Test]
        public void TheStringsRingOnTheBeatAndRestBetween()
        {
            const float decay = .16f;
            Assert.That(MenuStrings.Swing(0, 1, decay), Is.Zero, "a pluck rises from rest");
            Assert.That(MenuStrings.Swing(.03, 1, decay), Is.GreaterThan(.7f), "and peaks within a few hundredths of a second");
            Assert.That(MenuStrings.Swing(.03, .65f, decay), Is.LessThan(MenuStrings.Swing(.03, 1, decay)), "beat 1 rings hardest");
            Assert.That(MenuStrings.Swing(Beat * .95, 1, decay), Is.LessThan(.02f), "the strings are still again before the next beat");
        }
    }
}
