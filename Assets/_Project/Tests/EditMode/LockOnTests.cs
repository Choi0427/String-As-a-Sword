using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StringAsASword.Board;
using StringAsASword.Combat;
using StringAsASword.Editor;
using StringAsASword.Presentation;

namespace StringAsASword.Tests
{
    /// <summary>Chart `track=L`: the shape follows the player, then locks L notes before impact.</summary>
    public sealed class LockOnTests
    {
        private static ulong Bit(int x, int y) => 1UL << (y * 8 + x);
        // A plus on the anchor: the center is strong, the four neighbours normal.
        private const string Plus =
            "shape 플러스 anchor=4,4\n00000000\n00000000\n00010000\n00121000\n00010000\n00000000\n00000000\n00000000\n";
        // The anchor cell is normal; a strong cell sits three columns to its left, so it clips off the board when the player stands at x = 0.
        private const string Far =
            "shape 먼곳 anchor=4,4\n00000000\n00000000\n00000000\n20010000\n00000000\n00000000\n00000000\n00000000\n";
        // A 5x5 strong block on the anchor: its centre is three moves from the edge, one more than a lock leaves.
        private const string Block =
            "shape 덩어리 anchor=4,4\n00000000\n02222200\n02222200\n02222200\n02222200\n02222200\n00000000\n00000000\n";
        private const string Area = "shape 장판\n20000002\n02000020\n00100100\n00011000\n00011000\n00100100\n02000020\n20000002\n";

        private static BattleSettings Settings(int notes = 80)
        {
            double beat = 60.0 / 87, t = 1;
            var times = new double[notes];
            for (int i = 0; i < notes; i++) { times[i] = t; t += beat; }
            return new BattleSettings { Bpm = 87, NoteCount = notes, NoteTimes = times };
        }

        private sealed class Rig
        {
            public BossPatternSystem System;
            public BossChart Chart;
            public readonly List<(string type, BossTelegraph t)> Log = new List<(string, BossTelegraph)>();
            public Rig(string chart)
            {
                Chart = BossChart.Parse(chart);
                System = new BossPatternSystem(new PatternDefinition[0], null, 0, null, Chart);
                System.Changed += (type, t) => Log.Add((type, t));
                System.BeginPhase(1, 0);
            }
            /// <summary>Closes note <paramref name="closed"/> with the player ending on (x, y): Resolve, then Publish, as BattleSession does.</summary>
            public ulong Step(int closed, int x, int y)
            {
                ulong fired = System.Resolve(closed);
                System.Publish(closed, new GridPosition(x, y), 80, false);
                return fired;
            }
            public void Until(int closed, int x, int y) { for (int n = -1; n <= closed; n++) Step(n, x, y); }
            public int Count(string type) => Log.Count(e => e.type == type);
        }

        private static ulong CellsAt(BossChartShape shape, int x, int y, bool strong)
        {
            var (n, s) = BossChart.Cells(shape, new GridPosition(x, y));
            return strong ? s : n;
        }

        // ── Parse ──
        [Test] public void TrackIsStoredAndLocksOnTheRightNote()
        {
            var a = BossChart.Parse(Plus + "20 플러스 4 hits=3 every=2 track=2").Attacks.Single();
            Assert.That(a.Track, Is.EqualTo(2));
            Assert.That(a.Tracking, Is.True);
            Assert.That(a.LockNote(0), Is.EqualTo(18));
            Assert.That(a.LockNote(2), Is.EqualTo(22));
            Assert.That(BossChart.Parse(Plus + "20 플러스 4").Attacks.Single().Tracking, Is.False);
        }
        [Test] public void TrackErrorsNameTheLine()
        {
            void Fails(string text, string fragment)
            {
                var e = Assert.Throws<BossChartException>(() => BossChart.Parse(text));
                Assert.That(e.Line, Is.EqualTo(10), e.Message);
                StringAssert.Contains(fragment, e.Message);
            }
            Fails(Area + "10 장판 4 track=2", "anchor");
            Fails(Plus + "10 플러스 2 track=2", "경고보다 작아야");
            Fails(Plus + "10 플러스 4 track=0", "track은 2만");
            Fails(Plus + "10 플러스 4 track=1", "track은 2만");
            Fails(Plus + "10 플러스 5 track=3", "track은 2만");
        }

        // ── Following and locking ──
        [Test] public void FollowsThePlayerThenLocksAndFiresTheLockedCells()
        {
            var rig = new Rig(Plus + "10 플러스 5 track=2");
            var shape = rig.Chart.Shapes["플러스"];
            rig.Until(5, 3, 4);
            var parts = rig.System.Active.ToList();
            Assert.That(parts.Count, Is.EqualTo(2), "a normal and a strong part");
            Assert.That(parts.All(t => t.Following && t.Track == 2 && t.LockNote == 8), Is.True);
            var ids = parts.Select(t => t.Id).ToList();
            Assert.That(parts.Single(t => t.Response == AttackResponse.DodgeOnly).Cells, Is.EqualTo(CellsAt(shape, 3, 4, true)));

            rig.Step(6, 3, 4);
            Assert.That(rig.Count("retarget"), Is.Zero, "same cell: nothing moved");

            rig.Step(7, 4, 4);
            Assert.That(rig.Count("retarget"), Is.EqualTo(2));
            foreach (var t in rig.System.Active)
                Assert.That(t.Cells, Is.EqualTo(CellsAt(shape, 4, 4, t.Response == AttackResponse.DodgeOnly)));
            var first = rig.System.Active[0]; // the normal part carries the strikes
            var expected = rig.Chart.Attacks[0].PlacedStrikes(new GridPosition(4, 4));
            Assert.That(first.Strikes.SelectMany(s => s.Path).Select(p => (p.X, p.Y)), Is.EqualTo(expected.SelectMany(s => s.Path).Select(p => (p.X, p.Y))),
                "the summoned pieces follow too");

            rig.Step(8, 4, 5);
            Assert.That(rig.Count("lock"), Is.EqualTo(2));
            Assert.That(rig.Count("retarget"), Is.EqualTo(2), "the locking close moves the shape once more but reports a lock");
            Assert.That(rig.System.Active.All(t => !t.Following), Is.True);
            ulong locked = CellsAt(shape, 4, 5, false) | CellsAt(shape, 4, 5, true);

            rig.Step(9, 0, 0);
            Assert.That(rig.Count("lock"), Is.EqualTo(2), "locks once");
            Assert.That(rig.System.Active.Select(t => t.Id), Is.EquivalentTo(ids), "same telegraphs, same ids");
            Assert.That(rig.System.Active.Aggregate(0UL, (m, t) => m | t.Cells), Is.EqualTo(locked), "fixed after the lock");
            Assert.That(rig.Step(10, 0, 0), Is.EqualTo(locked), "the locked cells are what lands");
        }
        [Test] public void EachHitOfAStalkerLocksOnItsOwnNote()
        {
            var rig = new Rig(Plus + "10 플러스 4 hits=3 every=2 track=2");
            var shape = rig.Chart.Shapes["플러스"];
            rig.Until(6, 3, 4);
            var all = rig.System.Active.ToList();
            Assert.That(all.Count, Is.EqualTo(6));
            var ids = all.Select(t => t.Id).ToList();
            Assert.That(all.Where(t => t.Hit == 1).All(t => t.LockNote == 10), Is.True);

            rig.Step(7, 3, 4);
            rig.Step(8, 5, 4);
            bool Following(int hit) => rig.System.Active.Where(t => t.Hit == hit).All(t => t.Following);
            Assert.That(Following(0), Is.False, "hit 0 locks at 10 - 2");
            Assert.That(Following(1) && Following(2), Is.True);
            Assert.That(rig.System.Active.Where(t => t.Hit == 1 && t.Response == AttackResponse.DodgeOnly).Single().Cells, Is.EqualTo(CellsAt(shape, 5, 4, true)));

            rig.Step(9, 6, 4);
            Assert.That(rig.System.Active.Single(t => t.Hit == 0 && t.Response == AttackResponse.Either).Cells, Is.EqualTo(CellsAt(shape, 5, 4, false)), "hit 0 stayed where it locked");
            Assert.That(rig.System.Active.Where(t => t.Hit == 2 && t.Response == AttackResponse.DodgeOnly).Single().Cells, Is.EqualTo(CellsAt(shape, 6, 4, true)));
            rig.Step(10, 6, 5);
            Assert.That(Following(1), Is.False, "hit 1 locks at 12 - 2");
            Assert.That(Following(2), Is.True);
            rig.Step(11, 2, 2);
            rig.Step(12, 2, 3);
            Assert.That(Following(2), Is.False, "hit 2 locks at 14 - 2");
            Assert.That(rig.Count("lock"), Is.EqualTo(6));
            Assert.That(rig.System.Active.Select(t => t.Id), Is.EquivalentTo(all.Where(t => t.Hit == 2).Select(t => t.Id)), "only the last hit is left");
            Assert.That(all.Select(t => t.Id), Is.EqualTo(ids), "ids never change");
        }
        [Test] public void APartClippedOffTheBoardComesBackWhenThePlayerMovesInward()
        {
            var rig = new Rig(Far + "10 먼곳 4 track=2");
            var shape = rig.Chart.Shapes["먼곳"];
            rig.Until(6, 0, 4);
            Assert.That(rig.Count("skip"), Is.Zero, "a following shape is not skipped as off-board");
            var strong = rig.System.Active.Single(t => t.Response == AttackResponse.DodgeOnly);
            Assert.That(strong.Cells, Is.Zero, "clipped off the board for now");
            rig.Step(7, 5, 4);
            Assert.That(strong.Cells, Is.EqualTo(Bit(2, 4)));
            Assert.That(strong.Cells, Is.EqualTo(CellsAt(shape, 5, 4, true)));
            Assert.That(rig.Log.Any(e => e.type == "retarget" && e.t == strong), Is.True);
        }
        [Test] public void AnAttackWithoutTrackStaysWhereItWasPlaced()
        {
            var rig = new Rig(Plus + "10 플러스 4");
            var shape = rig.Chart.Shapes["플러스"];
            rig.Until(6, 3, 4);
            rig.Step(7, 6, 6);
            rig.Step(8, 1, 1);
            Assert.That(rig.System.Active.All(t => !t.Following && t.Track == 0), Is.True);
            Assert.That(rig.System.Active.Aggregate(0UL, (m, t) => m | t.Cells), Is.EqualTo(CellsAt(shape, 3, 4, false) | CellsAt(shape, 3, 4, true)));
            Assert.That(rig.Count("retarget") + rig.Count("lock"), Is.Zero);
        }
        [Test] public void AHitDisclosedInsideItsLockWindowStartsLocked()
        {
            var rig = new Rig(Plus + "10 플러스 3 track=2");
            rig.Until(7, 3, 4);
            Assert.That(rig.System.Active.All(t => t.Following), Is.True, "disclosed at 7, three notes out: still following");
            rig.Step(8, 3, 4);
            Assert.That(rig.System.Active.All(t => !t.Following), Is.True);
            // A late publish (the session reached note 8 first): already inside the window, so nothing follows.
            var late = new Rig(Plus + "10 플러스 3 track=2");
            late.System.Publish(8, new GridPosition(3, 4), 80, false);
            Assert.That(late.System.Active.Count, Is.EqualTo(2));
            Assert.That(late.System.Active.All(t => !t.Following), Is.True);
        }

        // ── Validator ──
        [Test] public void ValidatorRejectsTrackingTogetherWithAnAreaAttack()
        {
            var result = BossChartValidator.Check(Plus + Area + "20 플러스 4 track=2\n21 장판 2", Settings());
            Assert.That(result.Passed, Is.False);
            Assert.That(result.Findings.Any(f => f.Error && f.Message.Contains("동시에 보여요")), Is.True, string.Join("\n", result.Findings.Select(f => f.Message)));
            var apart = BossChartValidator.Check(Plus + Area + "20 플러스 4 track=2\n40 장판 2", Settings());
            Assert.That(apart.Findings.Any(f => f.Error), Is.False, string.Join("\n", apart.Findings.Select(f => f.Message)));
        }
        [Test] public void ValidatorRejectsOverlappingLockWindows()
        {
            var within = BossChartValidator.Check(Plus + "20 플러스 4 hits=2 every=1 track=2", Settings());
            Assert.That(within.Findings.Any(f => f.Error && f.Message.Contains("겹쳐")), Is.True);
            var across = BossChartValidator.Check(Plus + "20 플러스 4 track=2\n21 플러스 4 track=2", Settings());
            Assert.That(across.Findings.Any(f => f.Error && f.Message.Contains("겹쳐")), Is.True);
            var fine = BossChartValidator.Check(Plus + "20 플러스 4 hits=2 every=2 track=2", Settings());
            Assert.That(fine.Findings.Any(f => f.Error), Is.False, string.Join("\n", fine.Findings.Select(f => f.Message)));
        }
        [Test] public void ValidatorNeedsAWayOutAfterTheLock()
        {
            var one = BossChartValidator.Check(Block + "20 덩어리 3 track=2", Settings());
            Assert.That(one.Passed, Is.False);
            Assert.That(one.Findings.Any(f => f.Error && f.Message.Contains("잠긴 뒤 2노트 안에 피할 길 없음")), Is.True, string.Join("\n", one.Findings.Select(f => f.Message)));
            var two = BossChartValidator.Check(Plus + "20 플러스 3 track=2", Settings());
            Assert.That(two.Passed, Is.True, string.Join("\n", two.Findings.Select(f => f.Message)));
        }

        // ── Presentation rules ──
        [Test] public void FollowingOnlyAndLockedAtReadTheTelegraphs()
        {
            var rig = new Rig(Plus + "10 플러스 5 track=2");
            var shape = rig.Chart.Shapes["플러스"];
            rig.Until(7, 3, 4);
            ulong plus = CellsAt(shape, 3, 4, false) | CellsAt(shape, 3, 4, true);
            Assert.That(TelegraphHud.FollowingOnly(rig.System.Active), Is.EqualTo(plus));
            Assert.That(TelegraphHud.LockedAt(rig.System.Active, 7), Is.False);
            // A fixed attack on the same cells takes them off the blinking set.
            var withFixed = new List<BossTelegraph>(rig.System.Active) { new BossTelegraph(99, "장판", plus, 12) };
            Assert.That(TelegraphHud.FollowingOnly(withFixed), Is.Zero);
            rig.Step(8, 3, 4);
            Assert.That(TelegraphHud.FollowingOnly(rig.System.Active), Is.Zero);
            Assert.That(TelegraphHud.LockedAt(rig.System.Active, 8), Is.True);
            Assert.That(TelegraphHud.LockedAt(rig.System.Active, 9), Is.False);
        }
    }
}
