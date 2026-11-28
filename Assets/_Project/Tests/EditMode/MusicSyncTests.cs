using NUnit.Framework;
using StringAsASword.Core;
using UnityEngine;

namespace StringAsASword.Tests
{
    public sealed class MusicSyncTests
    {
        private const string Old = "StringAsASword.VisualOffsetMs", New = "StringAsASword.MusicSyncMs";
        private bool hadOld, hadNew; private int oldValue, newValue;

        [SetUp] public void Keep()
        {
            hadOld = PlayerPrefs.HasKey(Old); oldValue = PlayerPrefs.GetInt(Old, 0);
            hadNew = PlayerPrefs.HasKey(New); newValue = PlayerPrefs.GetInt(New, 0);
        }
        [TearDown] public void Restore()
        {
            if (hadOld) PlayerPrefs.SetInt(Old, oldValue); else PlayerPrefs.DeleteKey(Old);
            if (hadNew) PlayerPrefs.SetInt(New, newValue); else PlayerPrefs.DeleteKey(New);
            PlayerPrefs.Save();
        }

        [Test] public void AnOldNoteDisplayOffsetIsCarriedOverAsMusicSyncWithItsSignFlipped()
        {
            PlayerPrefs.DeleteKey(New); PlayerPrefs.SetInt(Old, -25);
            Assert.That(GameFlow.MusicSyncMs, Is.EqualTo(25), "Notes drawn 25 ms earlier = music 25 ms later.");
            Assert.That(PlayerPrefs.HasKey(Old), Is.False);
            Assert.That(GameFlow.MusicSyncSeconds, Is.EqualTo(.025).Within(1e-9));
        }
        // How the battle applies an input sync changed mid-run (PrototypeGame.JudgeShift): a battle fed times moved back by
        // the change plays exactly like one built with the new sync, so its log still replays with the sync it was built with.
        [Test] public void ShiftingBattleTimeEqualsBuildingWithTheNewInputSync()
        {
            const double change = .1;
            var built = new StringAsASword.Combat.BattleSettings { Bpm = 87, NoteCount = 12 };
            var rebuilt = built.Copy(); rebuilt.InputOffset = change;
            var shifted = new StringAsASword.Combat.BattleSession(built, 3);
            var fresh = new StringAsASword.Combat.BattleSession(rebuilt, 3);
            double beat = 60.0 / 87;
            double[] late = { .1, .16, .04, .23, .1, .1 };
            for (int n = 1; n <= late.Length; n++)
            {
                double time = n * beat + late[n - 1];
                var kind = n % 2 == 0 ? StringAsASword.Player.PlayerActionKind.Guard : StringAsASword.Player.PlayerActionKind.Move;
                shifted.Request(kind, StringAsASword.Board.MoveDirection.Up, time - change);
                fresh.Request(kind, StringAsASword.Board.MoveDirection.Up, time);
            }
            shifted.Advance(11 * beat - change); fresh.Advance(11 * beat);
            Assert.That(shifted.Records.Count, Is.EqualTo(fresh.Records.Count));
            for (int i = 0; i < fresh.Records.Count; i++)
            {
                Assert.That(shifted.Records[i].judgement, Is.EqualTo(fresh.Records[i].judgement), "note " + i);
                Assert.That(shifted.Records[i].category, Is.EqualTo(fresh.Records[i].category), "note " + i);
            }
            Assert.That(shifted.Session.Position, Is.EqualTo(fresh.Session.Position));
        }
        [Test] public void MusicSyncIsSavedAndClamped()
        {
            GameFlow.MusicSyncMs = 500;
            Assert.That(GameFlow.MusicSyncMs, Is.EqualTo(200));
            GameFlow.MusicSyncMs = -12;
            Assert.That(GameFlow.MusicSyncMs, Is.EqualTo(-12));
        }
    }
}
