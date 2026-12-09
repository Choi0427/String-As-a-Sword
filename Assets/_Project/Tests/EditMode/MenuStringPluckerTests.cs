using System.Collections.Generic;
using NUnit.Framework;
using StringAsASword.Presentation;
using UnityEngine;

namespace StringAsASword.Tests
{
    public sealed class MenuStringPluckerTests
    {
        private const float Pixel = 1 / MenuStringPlucker.ReferenceWidth, Mid = .5f;
        private MenuStringPlucker plucker;
        private List<(int index, float strength)> plucks;

        [SetUp]
        public void SetUp()
        {
            plucker = new MenuStringPlucker { MaxBend = 8 };
            plucks = new List<(int, float)>();
            plucker.Plucked += (index, strength) => plucks.Add((index, strength));
        }
        // A point `pixels` right of string `index` at mid-height (half pixels keep clear of the line itself).
        private static Vector2 Beside(int index, float pixels) => new Vector2(MenuStringPlucker.RestX(index, Mid) + pixels * Pixel, Mid);
        private void Move(Vector2 from, Vector2 to, bool active = true) => plucker.Step(from, to, active, 1 / 60f);

        [Test]
        public void ASlowPushCatchesTheStringBendsItUnderTheMouseThenLetsItRing()
        {
            Move(Beside(0, -2.5f), Beside(0, -.5f));
            Assert.That(plucker[0].Hooked, Is.False, "not caught before the mouse reaches it");
            Move(Beside(0, -.5f), Beside(0, .5f));
            Assert.That(plucker[0].Hooked, "crossing catches it");
            for (float x = .5f; x < 7; x += 1) Move(Beside(0, x), Beside(0, x + 1));
            Assert.That(plucker[0].Hooked, "still held at 7.5 px");
            Assert.That(plucker[0].Bend, Is.EqualTo(7.5f).Within(.01f), "bent right under the mouse");
            Assert.That(plucker[0].BendAt, Is.EqualTo(Mid).Within(1e-5f));
            Assert.That(plucks, Is.Empty);

            Move(Beside(0, 7.5f), Beside(0, 8.5f));
            Assert.That(plucker[0].Hooked, Is.False, "slips off at the full pull");
            Assert.That(plucks.Count, Is.EqualTo(1));
            Assert.That(plucks[0].index, Is.Zero); Assert.That(plucks[0].strength, Is.EqualTo(1).Within(1e-5f));
            Assert.That(plucker[0].Amplitude, Is.EqualTo(8).Within(1e-4f), "rings from where it was let go");
            Assert.That(plucker[0].Age, Is.Zero);
            Move(Beside(0, 8.5f), Beside(0, 9.5f));
            Assert.That(plucker[0].Age, Is.EqualTo(1 / 60f).Within(1e-6f));
            Assert.That(plucker[1].Hooked || plucker[1].Age < 1, Is.False, "the next string is untouched");
        }

        [Test]
        public void AQuickSweepStrumsEveryStringItCrosses()
        {
            Move(new Vector2(.1f, Mid), new Vector2(.7f, Mid));
            Assert.That(plucks.Count, Is.EqualTo(MenuStringPlucker.Count));
            for (int i = 0; i < MenuStringPlucker.Count; i++)
            {
                Assert.That(plucks[i].index, Is.EqualTo(i), "thickest first, the way the mouse went");
                Assert.That(plucks[i].strength, Is.EqualTo(1));
                Assert.That(plucker[i].Amplitude, Is.EqualTo(8).Within(1e-4f), "pulled the way the mouse went");
                Assert.That(plucker[i].At, Is.EqualTo(Mid).Within(1e-4f), "plucked where the path crossed it");
                Assert.That(plucker[i].Hooked, Is.False);
            }
            plucks.Clear();
            Move(new Vector2(.7f, Mid), new Vector2(.1f, Mid));
            Assert.That(plucks.Count, Is.EqualTo(MenuStringPlucker.Count), "and back again");
            for (int n = 0; n < MenuStringPlucker.Count; n++)
            {
                int index = MenuStringPlucker.Count - 1 - n;
                Assert.That(plucks[n].index, Is.EqualTo(index));
                Assert.That(plucker[index].StrumDelay, Is.EqualTo(n * .004f).Within(.00001f));
            }
            Assert.That(plucker[0].Amplitude, Is.EqualTo(-8).Within(1e-4f));
        }

        [Test]
        public void PickToneTracksHeightAndTransverseSpeedWithoutChangingTheString()
        {
            for (int zone = 0; zone < 3; zone++)
            {
                float y = zone * .5f;
                float x = MenuStringPlucker.RestX(2, y);
                var from = new Vector2(x - 3 * Pixel, y);
                var to = new Vector2(x + 9 * Pixel, y);
                plucker.Step(from, to, true, .04f);
                Assert.That(plucker[2].Tone, Is.EqualTo(zone * 2));
                plucker.Step(to, from - Vector2.right * 6 * Pixel, true, .01f);
                Assert.That(plucker[2].Tone, Is.EqualTo(zone * 2 + 1));
            }
            Assert.That(plucks.Count, Is.EqualTo(6));
        }

        [Test]
        public void StrumSpacingScalesWithSpeedAndResetsOnNextFrame()
        {
            var from = Beside(0, -3);
            var to = Beside(2, 10);
            plucker.Step(from, to, true, .025f);
            Assert.That(plucker[0].StrumDelay, Is.Zero);
            Assert.That(plucker[1].StrumDelay, Is.InRange(.009f, .012f));
            Assert.That(plucker[2].StrumDelay, Is.GreaterThan(plucker[1].StrumDelay));
            plucker.Step(to, Beside(3, 10), true, .02f);
            Assert.That(plucker[3].StrumDelay, Is.Zero);
        }

        [Test]
        public void BackingOffLetsTheStringGoSoftlyAndCatchesItFromTheOtherSide()
        {
            Move(Beside(2, -.5f), Beside(2, 3));
            Assert.That(plucker[2].Hooked); Assert.That(plucker[2].Bend, Is.EqualTo(3).Within(.01f));
            Move(Beside(2, 3), Beside(2, -.5f));
            Assert.That(plucks.Count, Is.EqualTo(1));
            Assert.That(plucks[0].strength, Is.EqualTo(3 / 8f).Within(.01f), "let go with the bend it had");
            Assert.That(plucker[2].Hooked, "caught again, now pulled to the left");
            Assert.That(plucker[2].Side, Is.EqualTo(-1));
        }

        [Test]
        public void LeavingTheStringsOrTheMenuLetsGoAndNothingIsCaughtWhileTheMenuIsBusy()
        {
            Move(Beside(4, -.5f), Beside(4, 4));
            Move(Beside(4, 4), new Vector2(Beside(4, 4).x, 1.2f));
            Assert.That(plucker[4].Hooked, Is.False, "off the top of the strings");
            Assert.That(plucks.Count, Is.EqualTo(1)); Assert.That(plucks[0].strength, Is.EqualTo(.5f).Within(.01f));

            plucks.Clear();
            Move(Beside(4, -.5f), Beside(4, 4));
            Move(Beside(4, 4), Beside(4, 5), active: false);
            Assert.That(plucker[4].Hooked, Is.False, "settings opened: let go");
            plucks.Clear();
            Move(new Vector2(.1f, Mid), new Vector2(.7f, Mid), active: false);
            Assert.That(plucks, Is.Empty, "nothing is caught while the menu is busy");
        }
    }
}
