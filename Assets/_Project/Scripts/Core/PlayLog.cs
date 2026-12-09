using System;
using System.Globalization;
using System.IO;
using System.Text;
using StringAsASword.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StringAsASword.Core
{
    /// <summary>
    /// Play data for the exhibition, next to the battle logs (persistentDataPath/PlayLogs):
    /// <list type="bullet">
    /// <item>events-*.jsonl: one file per launch of the game, one line per event (play start/end, prologue, tutorial, battle,
    /// pause, progress, errors). Each line is written and closed at once, so a crash loses nothing written before it.</item>
    /// <item>runs.csv: one row per song battle that ended (won, died, restarted, quit or interrupted), for a quick count.</item>
    /// </list>
    /// A "play" is one visitor's go: from 시작 (or 튜토리얼) on the main menu until the game is back on the menu.
    /// </summary>
    public static class PlayLog
    {
        private const string PlayKey = "StringAsASword.PlayLogPlay";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static string eventsPath;
        private static bool writing, failed;
        private static float playStarted;
        /// <summary>The play now running (numbered across launches), or 0 on the menu.</summary>
        public static int Play { get; private set; }
        public static string Folder => Path.Combine(Application.persistentDataPath, "PlayLogs");
        public static string RunsPath => Path.Combine(Folder, "runs.csv");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            Play = 0; failed = false; writing = false;
            eventsPath = Path.Combine(Folder, $"events-{DateTime.Now:yyyyMMdd-HHmmss}.jsonl");
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            Application.quitting -= OnQuit; Application.quitting += OnQuit;
            Application.logMessageReceived -= OnUnityLog; Application.logMessageReceived += OnUnityLog;
            Event("app-start", "version", Application.version, "editor", Application.isEditor,
                "screen", Screen.width + "x" + Screen.height, "folder", Folder);
        }
        private static void OnScene(Scene scene, LoadSceneMode mode) => Event("scene", "name", scene.name);
        private static void OnQuit()
        {
            if (Play != 0) EndPlay("app-quit");
            Event("app-quit");
        }
        private static void OnUnityLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            Event("error", "kind", type.ToString(), "message", Clip(message, 400), "stack", Clip(stack, 600));
        }
        private static string Clip(string text, int max) => text == null || text.Length <= max ? text : text.Substring(0, max);

        /// <summary>The menu sent a visitor into the game.</summary>
        public static void BeginPlay(bool prologue, bool tutorial)
        {
            if (Play != 0) EndPlay("new-play");
            Play = PlayerPrefs.GetInt(PlayKey, 0) + 1;
            PlayerPrefs.SetInt(PlayKey, Play); PlayerPrefs.Save();
            playStarted = Time.realtimeSinceStartup;
            Event("play-start", Settings("prologue", prologue, "tutorial", tutorial));
        }
        /// <summary>Back to the menu (or the game closed): the visitor's go is over.</summary>
        public static void EndPlay(string how)
        {
            if (Play == 0) return;
            Event("play-end", "how", how, "seconds", Math.Round(Time.realtimeSinceStartup - playStarted, 1));
            Play = 0;
        }
        /// <summary>The saved settings, added after <paramref name="fields"/>.</summary>
        public static object[] Settings(params object[] fields)
        {
            var all = new object[fields.Length + 8];
            fields.CopyTo(all, 0);
            int i = fields.Length;
            all[i++] = "difficulty"; all[i++] = GameFlow.Difficulty.ToString();
            all[i++] = "volume"; all[i++] = Math.Round(GameFlow.MusicVolume, 2);
            all[i++] = "inputSyncMs"; all[i++] = GameFlow.InputOffsetMs;
            all[i++] = "musicSyncMs"; all[i++] = GameFlow.MusicSyncMs;
            return all;
        }

        /// <summary>A song battle ended: its summary as an event and as a row of runs.csv.</summary>
        /// <param name="play">The play the battle started in: the game may already be back on the menu (or closing) when it ends.</param>
        public static void BattleEnded(BattleSession b, int play, int session, string termination, string logFile, double wallSeconds)
        {
            int perfect = 0, good = 0, miss = 0, hurt = 0, damageTaken = 0, prevHp = b.Settings.PlayerMaxHp, minHp = prevHp;
            foreach (var n in b.Records)
            {
                if (n.judgement == "Perfect") perfect++; else if (n.judgement == "Good") good++; else if (n.judgement == "Miss") miss++;
                if (n.playerHp < prevHp) { hurt++; damageTaken += prevHp - n.playerHp; }
                prevHp = n.playerHp; minHp = Math.Min(minHp, n.playerHp);
            }
            int heals = 0, noise = 0;
            foreach (var e in b.Events) { if (e.type == "player-heal") heals++; else if (e.type == "noise-collect") noise++; }
            int bossMax = 0;
            for (int i = 0; i < b.Health.SegmentCount; i++) bossMax += b.Health.Maximum(i);
            int lastNote = b.Records.Count == 0 ? -1 : b.Records[b.Records.Count - 1].noteIndex;
            double songSeconds = Math.Round(Math.Max(0, b.AdvancedTime), 2);
            string difficulty = b.HealOnNoise ? "Easy" : "Hard";

            int now = Play; Play = play;
            Event("battle-end", "session", session, "termination", termination, "outcome", b.Outcome.ToString(),
                "difficulty", difficulty, "phase", b.Phases.PhaseId, "lastNote", lastNote, "noteCount", b.Settings.NoteCount,
                "perfect", perfect, "good", good, "miss", miss, "hitsTaken", hurt, "damageTaken", damageTaken, "heals", heals,
                "playerHp", b.PlayerHp, "minPlayerHp", minHp, "bossHp", b.Health.TotalHp, "bossMaxHp", bossMax, "noise", noise,
                "songSeconds", songSeconds, "wallSeconds", Math.Round(wallSeconds, 1), "invincible", b.Invincible, "log", logFile);
            Play = now;

            const string header = "localTime,play,session,editor,difficulty,termination,outcome,phase,lastNote,noteCount," +
                "perfect,good,miss,hitsTaken,damageTaken,heals,playerHp,minPlayerHp,bossHp,bossMaxHp,noise,songSeconds,wallSeconds,invincible,battleLog";
            string row = string.Join(",", new object[] { DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                play, session, Application.isEditor ? 1 : 0, difficulty, termination, b.Outcome, b.Phases.PhaseId, lastNote, b.Settings.NoteCount,
                perfect, good, miss, hurt, damageTaken, heals, b.PlayerHp, minHp, b.Health.TotalHp, bossMax, noise,
                Number(songSeconds), Number(Math.Round(wallSeconds, 1)), b.Invincible ? 1 : 0, logFile });
            try
            {
                Directory.CreateDirectory(Folder);
                // A new file gets a BOM so that Excel opens it as UTF-8.
                if (!File.Exists(RunsPath)) File.WriteAllText(RunsPath, header + "\r\n", new UTF8Encoding(true));
                File.AppendAllText(RunsPath, row + "\r\n", Utf8);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { Warn(error); }
        }

        /// <summary>
        /// One line of events-*.jsonl: the local time, the seconds since launch, the play, the event and its fields
        /// (<paramref name="fields"/> alternate name and value; a nested object[] is spliced in, as from <see cref="Settings"/>).
        /// </summary>
        public static void Event(string type, params object[] fields)
        {
            if (eventsPath == null || writing) return;
            writing = true; // An error logged while writing must not write again.
            try
            {
                var line = new StringBuilder(160).Append("{\"time\":\"").Append(DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture))
                    .Append("\",\"up\":").Append(Number(Math.Round(Time.realtimeSinceStartup, 2)))
                    .Append(",\"play\":").Append(Play).Append(",\"ev\":");
                Value(line, type);
                Fields(line, fields);
                line.Append("}\n");
                Directory.CreateDirectory(Folder);
                File.AppendAllText(eventsPath, line.ToString(), Utf8);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { Warn(error); }
            finally { writing = false; }
        }
        private static void Fields(StringBuilder line, object[] fields)
        {
            if (fields == null) return;
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i] is object[] nested) { Fields(line, nested); continue; }
                if (i + 1 >= fields.Length) break;
                line.Append(',');
                Value(line, Convert.ToString(fields[i], CultureInfo.InvariantCulture));
                line.Append(':');
                Value(line, fields[++i]);
            }
        }
        private static void Value(StringBuilder line, object value)
        {
            switch (value)
            {
                case null: line.Append("null"); return;
                case bool b: line.Append(b ? "true" : "false"); return;
                case int _: case long _: case float _: case double _: line.Append(Number(value)); return;
            }
            line.Append('"');
            foreach (char c in value.ToString())
            {
                if (c == '"' || c == '\\') line.Append('\\').Append(c);
                else if (c == '\n') line.Append("\\n");
                else if (c == '\r') line.Append("\\r");
                else if (c == '\t') line.Append("\\t");
                else if (c < ' ') line.Append("\\u").Append(((int)c).ToString("x4"));
                else line.Append(c);
            }
            line.Append('"');
        }
        private static string Number(object value)
        {
            if (value is double d && (double.IsNaN(d) || double.IsInfinity(d))) return "null";
            if (value is float f && (float.IsNaN(f) || float.IsInfinity(f))) return "null";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        private static void Warn(Exception error)
        {
            if (failed) return;
            failed = true; // A warning, not an error: it does not come back through OnUnityLog.
            Debug.LogWarning("Could not write play log: " + error.Message);
        }
    }
}
