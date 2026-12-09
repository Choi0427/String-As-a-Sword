using NUnit.Framework;
using StringAsASword.Board;
using StringAsASword.Combat;
using StringAsASword.Player;
using StringAsASword.Presentation;
using StringAsASword.Simulation;

namespace StringAsASword.Tests
{
    public sealed class FinaleTests
    {
        private static BattleSettings Settings(int finish) => new BattleSettings
        {
            Bpm = 87, NoteCount = 160, FinishNote = finish, Health = new[] { 1, 1, 1, 1 },
            PlayerMaxHp = 5, Patterns = PatternDefinition.Defaults()
        };
        private static double Time(int note) => note * 60.0 / 87;
        private static void Play(BattleSession battle, int untilNote)
        {
            for (int note = 0; note <= untilNote && battle.Outcome == BattleOutcome.Running; note++)
            {
                battle.Advance(Time(note));
                var decision = BattleStrategies.Decide(StrategyKind.CollectFirst, battle.Observe());
                battle.Request(decision.Kind, decision.Direction, Time(note));
                battle.Advance(Time(note) + .2);
            }
        }

        // A small hand-built battle: no random attacks, the knight on the top row, one boss HP segment left to empty.
        private static BattleSettings Duel(int finish)
        {
            var settings = new BattleSettings { Bpm = 87, NoteCount = 60, FinishNote = finish, Health = new[] { 1, 1, 1, 1 },
                Patterns = new PatternDefinition[0], ResonanceNotes = 8, PlayerMaxHp = 1, MaxNoise = 1, StartX = 3, StartY = 7 };
            settings.Schedule.Enabled = false;
            return settings;
        }
        private static double Close(BattleSettings s, int note) => note * 60.0 / s.Bpm + s.GoodWindow + .01;

        [Test] public void EmptyingTheBossMakesTheKingFightOnUntilTheFinishingRun()
        {
            var settings = Settings(150); settings.PlayerMaxHp = 1000;   // the bot cannot die: only the king's behaviour is under test
            var battle = new BattleSession(settings, 7);
            Play(battle, 148);
            Assert.That(battle.KingStunned, "The fixture must empty the boss before the finishing run.");
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Running));
            Assert.That(battle.Events.Exists(e => e.type == "king-desperate"));
            Assert.That(battle.Events.Exists(e => e.type == "pattern-publish" && e.noteIndex > battle.StunnedNote), "Attacks keep being shown.");
            Assert.That(battle.Events.Exists(e => e.type == "pattern-fire" && e.impactNote > battle.StunnedNote), "...and keep landing.");
            battle.Advance(Time(149) + .2);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Won), "Decided as the finishing run (note 150) begins.");
            Assert.That(battle.LastClosedNote, Is.EqualTo(149));
            Assert.That(battle.Patterns.Active, Is.Empty, "Nothing is left shown to land in the finale.");
        }
        [Test] public void DyingAfterTheBossFallsIsAFailure()
        {
            var battle = new BattleSession(Settings(150), 7);
            for (int note = 0; note <= 148 && !battle.KingStunned && battle.Outcome == BattleOutcome.Running; note++)
            {
                battle.Advance(Time(note));
                var decision = BattleStrategies.Decide(StrategyKind.CollectFirst, battle.Observe());
                battle.Request(decision.Kind, decision.Direction, Time(note));
                battle.Advance(Time(note) + .2);
            }
            Assert.That(battle.KingStunned && battle.Outcome == BattleOutcome.Running, "The fixture must empty the boss with the knight alive.");
            // From here the knight stands still (no input) while the king keeps attacking.
            for (int note = battle.LastClosedNote + 1; note <= 149 && battle.Outcome == BattleOutcome.Running; note++) battle.Advance(Time(note) + .2);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Dead), "The king's attacks still cost HP once its own HP is empty.");
            Assert.That(battle.KingStunned);
            Assert.That(battle.PlayerHp, Is.Zero);
        }
#if UNITY_EDITOR
        [Test] public void AKillAndADeathOnTheSameNoteStillWins()
        {
            var settings = Duel(30);
            var battle = new BattleSession(settings, 7);
            battle.DevPrimeFinishingBlow();                    // 1 boss HP, the string charged
            battle.InjectAttack(BossChart.Parse(TutorialDirector.LessonShapes).Shapes["룩가로"], 3);   // lands on note 2: the top row
            battle.Advance(Close(settings, 1));
            battle.Request(PlayerActionKind.Attack, MoveDirection.Up, 2 * 60.0 / settings.Bpm);        // the finishing strike, on the beat
            battle.Advance(Close(settings, 2));
            Assert.That(battle.PlayerHp, Is.Zero, "The same note's hit empties the knight.");
            Assert.That(battle.KingStunned && battle.StunnedNote == 2);
            Assert.That(battle.Events.Exists(e => e.type == "king-stunned"), "A kill and a death together read as the kill.");
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Running));
            Assert.That(battle.Patterns.Active, Is.Empty);
            battle.Advance(Close(settings, 29));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Won));
        }
#endif
        [Test] public void AWinClearsAttacksStillShown()
        {
            var settings = Duel(10); settings.PlayerMaxHp = 5;
            var battle = new BattleSession(settings, 7) { IgnoreBossHp = true };
            battle.Advance(Close(settings, 0));
            battle.InjectAttack(BossChart.Parse(TutorialDirector.LessonShapes).Shapes["룩가로"], 12);   // impact on note 12, after the deciding note 9
            Assert.That(battle.Patterns.Active, Is.Not.Empty);
            battle.Advance(Close(settings, 9));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Won));
            Assert.That(battle.Patterns.Active, Is.Empty);
            Assert.That(battle.Events.Exists(e => e.type == "pattern-cancel"));
        }
        [Test] public void BossLeftStandingGoesIntoOvertimeUntilTheKnightIsDown()
        {
            var settings = Duel(10); settings.PlayerMaxHp = 3;
            var battle = new BattleSession(settings, 7);
            battle.Advance(Close(settings, 5));
            Assert.That(battle.Patterns.Active, Is.Empty, "Nothing is shown before the song's last four notes.");
            battle.Advance(Close(settings, 6));
            Assert.That(battle.Patterns.Active.Count, Is.EqualTo(1), "The first overtime hit is shown four notes ahead, like any attack.");
            var first = battle.Patterns.Active[0];
            Assert.That(first.ImpactNote, Is.EqualTo(10));
            Assert.That(first.Cells, Is.EqualTo(ulong.MaxValue), "No way out.");
            Assert.That(first.Response, Is.EqualTo(AttackResponse.DodgeOnly), "No guard.");
            battle.Advance(Close(settings, 9));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Running), "The deciding note no longer ends the battle by itself.");
            Assert.That(battle.Overtime);
            Assert.That(battle.Events.Exists(e => e.type == "overtime"));
            battle.Request(PlayerActionKind.Guard, MoveDirection.Up, 10 * 60.0 / settings.Bpm);
            battle.Advance(Close(settings, 10));
            Assert.That(battle.PlayerHp, Is.EqualTo(2), "A guard does not stop it.");
            battle.Advance(Close(settings, 11));
            Assert.That(battle.PlayerHp, Is.EqualTo(1), "It lands on every note.");
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Running));
            battle.Advance(Close(settings, 12));
            Assert.That(battle.PlayerHp, Is.Zero);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Timeout), "Down in overtime is the song running out, not a plain death.");
            Assert.That(battle.LastClosedNote, Is.EqualTo(12));
        }
        [Test] public void OvertimeEndsInFailureEvenWhenTheKnightCannotDie()
        {
            var settings = Duel(10); settings.PlayerMaxHp = 3;
            var battle = new BattleSession(settings, 7) { Invincible = true };
            battle.Advance(Close(settings, settings.NoteCount - 1));
            Assert.That(battle.PlayerHp, Is.EqualTo(3));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Timeout));
        }
#if UNITY_EDITOR
        [Test] public void EmptyingTheBossInTheLastNotesTakesTheOvertimeAttackBack()
        {
            var settings = Duel(10); settings.PlayerMaxHp = 3;
            var battle = new BattleSession(settings, 7);
            battle.Advance(Close(settings, 7));
            Assert.That(battle.Patterns.Active, Is.Not.Empty);
            battle.DevPrimeFinishingBlow();                    // 1 boss HP, the string charged
            battle.Request(PlayerActionKind.Attack, MoveDirection.Up, 8 * 60.0 / settings.Bpm);
            battle.Advance(Close(settings, 8));
            Assert.That(battle.KingStunned);
            Assert.That(battle.Patterns.Active, Is.Empty, "The king fell in time: nothing is coming any more.");
            battle.Advance(Close(settings, 9));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Won));
            Assert.That(battle.Overtime, Is.False);
            Assert.That(battle.PlayerHp, Is.EqualTo(3));
        }
#endif
        [Test] public void WithoutAFinaleTheOldRulesHold()
        {
            var battle = new BattleSession(Settings(-1), 7);
            Play(battle, 159);
            Assert.That(battle.KingStunned, Is.False);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Won));
            Assert.That(battle.LastClosedNote, Is.LessThan(159), "Without a finale the boss falls on the spot.");
        }
        [Test] public void DeveloperSkipOpensALaterPhaseAndNeverGoesBack()
        {
            var battle = new BattleSession(Settings(150), 7);
            battle.SkipToPhase(3);
            Assert.That(battle.Phases.PhaseId, Is.EqualTo(3));
            Assert.That(battle.Health.ActiveSegment, Is.EqualTo(2));
            battle.SkipToPhase(1);
            Assert.That(battle.Phases.PhaseId, Is.EqualTo(3));
            battle.SkipToPhase(9);
            Assert.That(battle.Phases.PhaseId, Is.EqualTo(4));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Running));
        }
        [Test] public void InvincibleHitsLandButCostNoHp()
        {
            var hurt = new BattleSession(Settings(150), 7);
            hurt.Advance(Time(120));
            Assert.That(hurt.PlayerHp, Is.LessThan(5), "The fixture must hit a knight that stands still.");
            var safe = new BattleSession(Settings(150), 7) { Invincible = true };
            safe.Advance(Time(120));
            Assert.That(safe.Records.Exists(r => r.hit));
            Assert.That(safe.PlayerHp, Is.EqualTo(5));
            Assert.That(safe.Outcome, Is.EqualTo(BattleOutcome.Running));
        }
        [Test] public void WithBossHpOffTheFinishingRunWinsWithTheBossStanding()
        {
            var battle = new BattleSession(Settings(5), 7) { IgnoreBossHp = true };
            battle.Advance(Time(4) + .2);
            Assert.That(battle.KingStunned, Is.False);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Won));
        }
        [Test] public void FinishNoteMustLieInsideTheChart()
        {
            Assert.Throws<System.ArgumentException>(Settings(160).Validate);
            Assert.Throws<System.ArgumentException>(Settings(0).Validate);
            Assert.DoesNotThrow(Settings(-1).Validate);
        }
    }
}
