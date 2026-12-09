using StringAsASword.Player;
using StringAsASword.Presentation;
using StringAsASword.Rhythm;
using StringAsASword.Stage;
using StringAsASword.Combat;
using UnityEngine;

namespace StringAsASword.Core
{
    // Finale: the battle is won, the song plays on with no judgement. Epilogue: free movement and the ending.
    // Prologue: the opening cutscene; its last downbeat hands over to the tutorial (or straight to Playing without one).
    // Tutorial: a practice battle of its own, on an even beat with no song; its end hands over to the song's start.
    // Dying: the last hit landed; the board is frozen while the knight topples (DeathDirector), then Finished.
    public enum PrototypeState { Ready, CountIn, Playing, Paused, Finished, Finale, Epilogue, Prologue, Tutorial, Dying }

    [RequireComponent(typeof(PlayerInputAdapter), typeof(ScheduledSongAudio))]
    public sealed class PrototypeGame : MonoBehaviour
    {
        [SerializeField] private SongDefinition song;
        [SerializeField] private StageDefinition stage;
        [SerializeField] private bool pauseOnFocusLoss = true;
        private SongClock clock;
        private PlayerInputAdapter input;
        private ScheduledSongAudio audioPlayer;
        private PrototypeView view;
        private double previousTime;
        private bool runSaved;
        // Play log (PlayLog): when the song's battle started (realtime), the next progress line, the tutorial lesson last logged.
        private float runStarted, nextProgress;
        private int runPlay;
        private const float ProgressSeconds = 15;
        private TutorialStep? loggedStep;
        // The judge's input sync is fixed when the battle is built (and logged with it). A later change (the pause settings)
        // is applied by moving the battle's clock instead: the battle runs judgeShift seconds behind the song, so an input
        // is judged as if the judge had the new sync, and the run still replays from its log as it was played.
        private int inputOffsetMs;
        private double judgeShift;
        /// <summary>Song time to the bound battle's time: the input sync changed since the battle was built, in seconds.</summary>
        public double JudgeShift => judgeShift;
        private double BattleTime(double songTime) => songTime - judgeShift;
        public SongDefinition Song => song;
        public IBeatTimeline Timeline { get; private set; }
        public RhythmSession Session { get; private set; }
        public NoisePickupSystem Noise { get; private set; }
        public StageDefinition Stage => stage;
        public AttackResolver Attacks { get; private set; }
        public BossHealthGate Health { get; private set; }
        public CombatResolver Combat { get; private set; }
        public PhaseController Phases { get; private set; }
        public BattleSession Battle { get; private set; }
        public PrototypeState State { get; private set; } = PrototypeState.Ready;
        public double SongTime => clock?.SongTime ?? 0;
        public int CurrentBeat { get; private set; } = -1;
        public int SessionId { get; private set; }
        // The player's 음악 싱크 보정 moves the music (ScheduledSongAudio), not the notes: only the song's own offset is here.
        public double VisualOffset => song.VisualOffset;
        /// <summary>Song time at which the finale hands over to the epilogue: just after the last note (or its hold) ends.</summary>
        public double FinaleEndTime { get; private set; }
        /// <summary>Song time of the finishing triplet's last note. The strikes themselves follow the player (<see cref="FinaleLastStrikeTime"/>).</summary>
        public double FinaleStrikeTime { get; private set; }
        public event System.Action FinaleStarted, EpilogueStarted;
        /// <summary>One of the three finishing strikes was performed (index 0..2), by a J press or by the song.</summary>
        public event System.Action<int> FinaleStrike;
        private FinaleStrikes strikes;
        /// <summary>All three finishing strikes are done: the king falls and the board is free to walk.</summary>
        public bool FinaleStruck => strikes != null && strikes.Done;
        /// <summary>The finishing notes are waiting at the judge line: a J press from the attack row performs the next strike.</summary>
        public bool FinaleStrikesOpen => State == PrototypeState.Finale && strikes != null && !strikes.Done && strikes.Open(BattleTime(SongTime));
        /// <summary>The knight stands on the row attacks reach from (the board's far row).</summary>
        public bool OnAttackRow => Battle != null && Battle.Attacks.IsInRange(Session.Position);
        /// <summary>Strikes performed so far (0..3).</summary>
        public int FinaleStrikeCount => strikes?.Struck ?? 0;
        /// <summary>Song time of the third strike; -inf until it is struck.</summary>
        public double FinaleLastStrikeTime => FinaleStruck ? strikes.LastStrikeTime + judgeShift : double.NegativeInfinity;
        // The king's fall after the third strike, before the epilogue may start.
        private const double KingFallSeconds = 1.2, StrikeDeadlineLead = 1.5;
        public event System.Action<PlayerActionKind> FinaleTap;
        public ScheduledSongAudio Audio => audioPlayer;
        public PrototypeView View => view;
        private IntroDirector intro;
        /// <summary>The prologue cutscene; null when its data (Resources/Prologue) is missing.</summary>
        public IntroDirector Intro => intro;
        private TutorialDirector tutorial;
        /// <summary>The tutorial; null when the prologue's data (its clock tick) is missing.</summary>
        public TutorialDirector Tutorial => tutorial;
        private DeathDirector death;
        /// <summary>The knight's fall after the last hit.</summary>
        public DeathDirector Death => death;
        // The song's battle, and the tutorial's: a battle of its own on an even beat, bound in its place while it runs.
        private BattleSession mainBattle, tutorialBattle;
        private IBeatTimeline mainTimeline, tutorialTimeline;
        // DSP time the tutorial hands over to the song (-1 = none pending).
        private double tutorialHandover = -1;
        /// <summary>Notes on the tutorial's even beat: far more than it ever takes.</summary>
        public const int TutorialNotes = 4000;
        /// <summary>The tutorial's battle is the one bound now.</summary>
        public bool InTutorialBattle => Battle != null && Battle == tutorialBattle;
        /// <summary>DSP time to song time on the battle clock (valid once the clock runs).</summary>
        public double SongClockOrigin => clock.Origin;
        /// <summary>After a resume the song rewinds a count-in; actions count again from here (song time). -inf otherwise.</summary>
        public double ResumeAt { get; private set; } = double.NegativeInfinity;
        /// <summary>
        /// After a resume: the song's beat at or before <see cref="ResumeAt"/>, where the 4-3-2-1 count lands. The count runs
        /// on the music's own beats from here, not from the moment of the pause. -inf otherwise.
        /// </summary>
        public double CountdownEnd { get; private set; } = double.NegativeInfinity;

        private void Awake()
        {
            if (song == null) { Debug.LogError("Assign a SongDefinition to PrototypeGame.", this); enabled = false; return; }
            clock = new SongClock(() => AudioSettings.dspTime);
            if (stage == null) stage = ScriptableObject.CreateInstance<StageDefinition>();
            var settings = BattleSettings.From(song, stage);
            inputOffsetMs = GameFlow.InputOffsetMs;
            settings.InputOffset += inputOffsetMs / 1000.0;
            mainTimeline = settings.CreateTimeline();
            mainBattle = new BattleSession(settings, stage.NoiseSeed);
            SetBattle(mainBattle, mainTimeline);
            input = GetComponent<PlayerInputAdapter>(); audioPlayer = GetComponent<ScheduledSongAudio>();
            view = GetComponentInChildren<PrototypeView>(true);
            if (view == null) { Debug.LogError("Prototype view is missing.", this); enabled = false; return; }
            view.Initialize(this);
            input.ActionPressed += OnAction; input.ActionReleased += OnRelease; input.CommandPressed += OnCommand;
            Attach();
            int last = song.NoteCount - 1;
            double end = Timeline.TimeOf(last), hold = Session.HoldEnd(last);
            FinaleEndTime = System.Math.Max(end, hold) + .8;
            FinaleStrikeTime = Timeline.TimeOf(System.Math.Min(settings.FinishNote + 2, last));
            view.gameObject.AddComponent<FinaleDirector>().Initialize(this, view);
            if (settings.HasFinale)
            {
                var notes = new double[FinaleStrikes.Count];
                for (int i = 0; i < notes.Length; i++) notes[i] = Timeline.TimeOf(System.Math.Min(settings.FinishNote + i, last));
                strikes = new FinaleStrikes(notes, settings.GoodWindow, settings.InputOffset, FinaleEndTime - StrikeDeadlineLead);
            }
            death = view.gameObject.AddComponent<DeathDirector>(); death.Initialize(this, view);
            var prologue = Resources.Load<PrologueDefinition>(PrologueDefinition.ResourceName);
            if (prologue != null) { intro = view.gameObject.AddComponent<IntroDirector>(); intro.Initialize(this, view, prologue); }
            if (prologue != null) { tutorial = view.gameObject.AddComponent<TutorialDirector>(); tutorial.Initialize(this, view, prologue); }
        }
        // Every presenter reads the bound battle each frame; these are the event hooks that have to move with it.
        private void SetBattle(BattleSession battle, IBeatTimeline timeline)
        {
            Battle = battle; Timeline = timeline;
            Noise = battle.Noise; Attacks = battle.Attacks; Health = battle.Health; Combat = battle.Combat;
            Phases = battle.Phases; Session = battle.Session;
        }
        private void Attach()
        {
            Battle.MusicBeat += OnMusicBeat;
            Session.HoldResolved += view.ShowHold;
            Session.ActionEvaluated += view.ShowAction; Session.NoteMissed += view.ShowMiss;
            Combat.DamageResolved += view.ShowDamage;
            Phases.PhaseUnlocked += view.ShowPhase;
            Battle.Resonance.Ignited += view.ShowIgnition; Battle.Resonance.GhostStrike += view.ShowGhostStrike;
            Battle.Resonance.Cadence += OnCadence;
        }
        private void Detach()
        {
            Battle.MusicBeat -= OnMusicBeat;
            Session.HoldResolved -= view.ShowHold;
            Session.ActionEvaluated -= view.ShowAction; Session.NoteMissed -= view.ShowMiss;
            Combat.DamageResolved -= view.ShowDamage;
            Phases.PhaseUnlocked -= view.ShowPhase;
            Battle.Resonance.Ignited -= view.ShowIgnition; Battle.Resonance.GhostStrike -= view.ShowGhostStrike;
            Battle.Resonance.Cadence -= OnCadence;
        }
        // A cadence (a perfect on the resonance's last note): the HUD answers and the crown throws a bigger burst.
        private void OnCadence(int note)
        {
            view.ShowCadence();
            if (view.BossCrown != null) view.BossCrown.ChipBurst();
        }
        /// <summary>Puts <paramref name="battle"/> on the board: the presenters follow it from the next frame.</summary>
        private void Bind(BattleSession battle, IBeatTimeline timeline)
        {
            if (Battle == battle) return;
            Detach(); SetBattle(battle, timeline); Attach();
            SessionId++; view.ResetFeedback();
        }
        // The judge lines answer judgements, not the beat (PrototypeView.Judge).
        private void OnMusicBeat(int beat) => CurrentBeat = beat;
        private void Start()
        {
            if (!enabled || !GameFlow.AutoStartBattle) return;
            bool prologue = GameFlow.PlayPrologue, practice = GameFlow.PlayTutorial;
            GameFlow.ConsumeAutoStart();
            // A developer start in a later phase has no prologue and no tutorial.
            if (GameFlow.StartPhase != 1) StartSession();
            else if (prologue && intro != null) StartPrologue();
            else if (practice && tutorial != null) StartTutorial();
            else StartSession();
        }
        /// <summary>
        /// The opening cutscene. The battle is reset but its clock waits: the director fixes the song's start once the player
        /// tears the string (J), and hands over on that downbeat. Esc or Space skips to the usual count-in.
        /// </summary>
        public void StartPrologue()
        {
            if (intro == null) { StartSession(); return; }
            SaveRun("Restarted");
            StopTutorial(); Bind(mainBattle, mainTimeline);
            input.Clear(); audioPlayer.Stop(); clock.Stop();
            CurrentBeat = -1; SessionId++; strikes?.Reset();
            runSaved = true; ResumeAt = CountdownEnd = double.NegativeInfinity;
            // Nothing to log until the battle goes live (FinishPrologue): a skipped prologue leaves no empty run behind.
            Battle.Reset(SessionId, stage.NoiseSeed);
            ApplySwitches();
            State = PrototypeState.Prologue; view.ResetFeedback();
            ScheduledSongAudio.Preload(song);
            intro.Play();
            PlayLog.Event("prologue-start");
        }
        /// <summary>The director has fixed the handover: song time <paramref name="songTime"/> falls on DSP time <paramref name="dsp"/>.</summary>
        public void ScheduleSongFromPrologue(double dsp, double songTime)
        {
            if (State != PrototypeState.Prologue) return;
            clock.StartAt(dsp - songTime);
            previousTime = SongTime;
            audioPlayer.Begin(song, clock, Timeline);
        }
        /// <summary>The prologue's last downbeat: the battle is live (the first note is still the song's intro away).</summary>
        public void FinishPrologue()
        {
            if (State != PrototypeState.Prologue) return;
            input.Clear(); runSaved = false;
            previousTime = SongTime;
            State = PrototypeState.Playing;
            BeginRun("Prologue");
        }
        /// <summary>
        /// The prologue is always followed by the tutorial, like it is always played (Esc skips either): its last downbeat goes
        /// there, not to the song. Only without a tutorial in the scene does it hand over to the song itself.
        /// </summary>
        public bool TutorialFollowsPrologue => tutorial != null;
        /// <summary>The prologue's last downbeat, with the tutorial after it: the letterbox stays and the practice battle starts.</summary>
        public void PrologueIntoTutorial(double handoverDsp)
        {
            if (State != PrototypeState.Prologue) return;
            PlayLog.Event("prologue-end");
            StartTutorial(handoverDsp, afterPrologue: true);
        }
        /// <summary>Esc in the prologue: on to the tutorial when it follows this prologue, else the song.</summary>
        public void SkipPrologue()
        {
            if (State != PrototypeState.Prologue) return;
            PlayLog.Event("prologue-skip", "storyBeat", System.Math.Round(intro.StoryBeat, 1), "torn", intro.Torn);
            intro.Stop();
            if (TutorialFollowsPrologue) StartTutorial(); else StartSession();
        }
        /// <summary>Settings > 튜토리얼, or after the prologue: the tutorial now, then the song.</summary>
        public void StartTutorial() => StartTutorial(AudioSettings.dspTime + .35);
        /// <summary>
        /// The tutorial's practice battle is bound in place of the song's and its even beat starts at <paramref name="startDsp"/>
        /// (the director gives it a bar before the first note). It is never logged.
        /// </summary>
        public void StartTutorial(double startDsp, bool afterPrologue = false)
        {
            if (tutorial == null) { StartSession(); return; }
            SaveRun("Restarted");
            if (intro != null && intro.Playing) intro.Stop();
            input.Clear(); audioPlayer.Stop();
            if (tutorialBattle == null) (tutorialBattle, tutorialTimeline) = CreateTutorialBattle();
            Bind(tutorialBattle, tutorialTimeline);
            CurrentBeat = -1; SessionId++; runSaved = true; ResumeAt = CountdownEnd = double.NegativeInfinity; tutorialHandover = -1;
            Battle.Reset(SessionId, stage.NoiseSeed);
            Battle.Invincible = true; ApplyInputSync();
            clock.StartAt(startDsp + TutorialDirector.LeadBeats * Timeline.SecondsPerBeat);
            previousTime = SongTime;
            State = PrototypeState.Tutorial; view.ResetFeedback();
            ScheduledSongAudio.Preload(song);
            tutorial.Play(startDsp, afterPrologue);
            loggedStep = null;
            PlayLog.Event("tutorial-start", "afterPrologue", afterPrologue);
        }
        private (BattleSession, IBeatTimeline) CreateTutorialBattle()
        {
            var settings = mainBattle.Settings.Copy();
            settings.ChartId = "Tutorial"; settings.NoteTimes = null; settings.HoldEndTimes = null;
            settings.NoteCount = TutorialNotes; settings.FinishNote = -1;
            // Nothing attacks or spawns by itself: the director shows each lesson's attack and noise when the player is ready.
            settings.BossChartText = null; settings.Patterns = new PatternDefinition[0]; settings.Schedule.Enabled = false;
            var battle = new BattleSession(settings, stage.NoiseSeed);
            battle.Noise.AutoSpawn = false;
            return (battle, settings.CreateTimeline());
        }
        /// <summary>
        /// The tutorial is done: the song's battle is bound again, fresh, and the song is scheduled so that its intro starts on
        /// <paramref name="downbeatDsp"/> (a tutorial beat), four beats before the first note, as after the prologue.
        /// </summary>
        public void FinishTutorial(double downbeatDsp)
        {
            if (State != PrototypeState.Tutorial || !InTutorialBattle) return;
            // The knight stays where the tutorial left it, so the song does not open with it jumping to the start cell.
            var knight = Battle.Session.Position;
            Bind(mainBattle, mainTimeline);
            CurrentBeat = -1; runSaved = false; ResumeAt = CountdownEnd = double.NegativeInfinity; strikes?.Reset();
            Battle.Reset(SessionId, stage.NoiseSeed, knight);
            // Bind reset the visuals while the song's battle still stood on its old cell (g1), snapping the knight there;
            // set them again from the carried-over cell so nothing moves.
            view.ResetFeedback();
            ApplySwitches();
            clock.StartAt(downbeatDsp - IntroTimeline.HandoverSongTime(Timeline));
            previousTime = SongTime; input.Clear();
            audioPlayer.Begin(song, clock, Timeline);
            tutorialHandover = downbeatDsp;
            PlayLog.Event("tutorial-end");
            BeginRun("Tutorial");
        }
        /// <summary>Esc in the tutorial: straight into the song.</summary>
        public void SkipTutorial()
        {
            if (State != PrototypeState.Tutorial) return;
            PlayLog.Event("tutorial-skip", "step", tutorial != null ? tutorial.Step.ToString() : null);
            StartSession();
        }
        private void StopTutorial()
        {
            if (tutorial != null && tutorial.Playing) tutorial.Stop();
            tutorialHandover = -1;
        }
        public void StartSession()
        {
            var cameFrom = State;
            SaveRun("Restarted");
#if UNITY_EDITOR
            devEndingInvincible = false;
#endif
            StopTutorial(); Bind(mainBattle, mainTimeline);
            if (intro != null && intro.Playing) intro.Stop();
            input.Clear(); audioPlayer.Stop();
            CurrentBeat = -1; SessionId++; strikes?.Reset();
            runSaved = false; ResumeAt = CountdownEnd = double.NegativeInfinity;
            Battle.Reset(SessionId, stage.NoiseSeed);
            Battle.SkipToPhase(GameFlow.StartPhase);
            // No count-in: the song starts at once and its own intro (four beats before the first note) leads in, as after
            // the tutorial. Developer mode: a later phase starts later in the song, the same four beats before its note.
            double lead = song.CountInBeats * Timeline.SecondsPerBeat;
            double from = Timeline.TimeOf(DevPhaseNote(GameFlow.StartPhase)) - lead;
            if (from > 0)
            {
                // The skipped notes pass unplayed and unhurt, so the attacks, the noise and the board are where the song is.
                ApplyInputSync(); Battle.Invincible = true; Battle.Advance(BattleTime(from));
                clock.Start(.30 - from);
            }
            // Music played earlier by the sync setting still starts from its first sample, in good time.
            else clock.Start(.30 + song.AudioStartOffset + System.Math.Max(0, -GameFlow.MusicSyncSeconds));
            ApplySwitches();
            previousTime = SongTime;
            State = PrototypeState.Playing; view.ResetFeedback();
            audioPlayer.Begin(song, clock, Timeline);
            BeginRun(cameFrom.ToString());
        }
        /// <summary>The song's battle is live: logged with the settings it runs with, and where it came from (a retry, the tutorial...).</summary>
        private void BeginRun(string from)
        {
            runPlay = PlayLog.Play; runStarted = Time.realtimeSinceStartup; nextProgress = runStarted + ProgressSeconds;
            PlayLog.Event("battle-start", PlayLog.Settings("session", SessionId, "from", from));
        }
#if UNITY_EDITOR
        // DEV-ENDING-SKIP (editor only, compiled out of builds; remove before release).
        private const double DevEndingLeadSeconds = 10;
        /// <summary>
        /// Editor test (F9): restarts the song's battle 10 s before the finishing run. The skipped notes pass unplayed and
        /// unhurt; then the boss has 1 HP left and the string is charged, as if a noise was just collected on this beat.
        /// </summary>
        public void DevSkipToEnding()
        {
            var settings = mainBattle.Settings;
            if (!settings.HasFinale) return;
            SaveRun("Restarted");
            StopTutorial(); Bind(mainBattle, mainTimeline);
            if (intro != null && intro.Playing) intro.Stop();
            input.Clear(); audioPlayer.Stop();
            CurrentBeat = -1; SessionId++; strikes?.Reset();
            runSaved = false; ResumeAt = CountdownEnd = double.NegativeInfinity;
            Battle.Reset(SessionId, stage.NoiseSeed);
            Battle.SkipToPhase(4);
            double from = System.Math.Max(0, Timeline.TimeOf(settings.FinishNote) - DevEndingLeadSeconds);
            ApplyInputSync(); Battle.Invincible = true; Battle.Advance(BattleTime(from));
            Battle.DevPrimeFinishingBlow();
            clock.Start(.30 - from);
            // The king fights on after the blow (desperation): F9 stays a safe ending test, also across pause settings and F8.
            devEndingInvincible = true;
            ApplySwitches();
            previousTime = SongTime;
            State = PrototypeState.Playing; view.ResetFeedback();
            audioPlayer.Begin(song, clock, Timeline);
        }
#endif
        /// <summary>Tests only: skip the battle and the finale and start the epilogue now.</summary>
        internal void JumpToEpilogueForTests()
        {
            if (!clock.Running) StartSession();
            State = PrototypeState.Epilogue; EpilogueStarted?.Invoke();
        }
        /// <summary>The knight's fall is over (or skipped): the game-over card shows while the song fades out (DeathDirector).</summary>
        public void FinishDeath()
        {
            if (State != PrototypeState.Dying) return;
            State = PrototypeState.Finished;
        }
        public void PauseSession()
        {
            if (State != PrototypeState.Playing && State != PrototypeState.CountIn) return;
            clock.Stop(); audioPlayer.Stop(); input.Clear(); State = PrototypeState.Paused;
            PlayLog.Event("pause", "session", SessionId, "tutorial", InTutorialBattle, "note", Battle.LastClosedNote, "songTime", System.Math.Round(SongTime, 2));
        }
        /// <summary>
        /// Pause screen "판으로 복귀": the song picks up a count-in before where it stopped, so the player can find the beat.
        /// The notes in that stretch were already judged; nothing in it is judged again.
        /// </summary>
        public void ResumeSession()
        {
            if (State != PrototypeState.Paused) return;
            PlayLog.Event("resume", "session", SessionId);
            double at = clock.SongTime, beat = Timeline.SecondsPerBeat, rewind = song.CountInBeats * beat;
            ResumeAt = at;
            // Snap back to the music's beat grid (the chart's first note is on a beat). The pause can fall anywhere in a
            // beat; counting from there would put each number between the song's beats instead of on them.
            double anchor = Timeline.TimeOf(0);
            CountdownEnd = anchor + System.Math.Floor((at - anchor) / beat + 1e-6) * beat;
            clock.Start(.30 + rewind - CountdownEnd);
            previousTime = SongTime; input.Clear();
            State = at < 0 ? PrototypeState.CountIn : PrototypeState.Playing;
            // Its own click on every number of the count, on the beats the numbers change; no count-in clicks besides.
            audioPlayer.Begin(song, clock, Timeline);
            audioPlayer.ScheduleCountdown(CountdownEnd - rewind, song.CountInBeats, beat);
        }
        /// <summary>Game over "첫 수부터": a fresh battle (with the input sync as saved now).</summary>
        public void RestartFromMenu()
        {
            StartSession();
        }
        /// <summary>The pause settings closed: apply what can change mid-battle (developer switches, difficulty, input sync; volume and music sync apply on resume).</summary>
        public void ApplySettings() { ApplySwitches(); PlayLog.Event("settings", PlayLog.Settings("session", SessionId)); }
        /// <summary>The input sync as saved now, against the one the battle was built with.</summary>
        private void ApplyInputSync() => judgeShift = (GameFlow.InputOffsetMs - inputOffsetMs) / 1000.0;
        /// <summary>The run's switches from the saved settings: the developer switches, the difficulty and the input sync.</summary>
        private void ApplySwitches()
        {
            ApplyInputSync();
            Battle.Invincible = GameFlow.Invincible; Battle.IgnoreBossHp = GameFlow.BossHpOff;
            Battle.HealOnNoise = GameFlow.Difficulty == GameDifficulty.Easy;
#if UNITY_EDITOR
            // DEV-F8-INVINCIBLE (editor only, compiled out of builds; remove before release).
            if (devF8Invincible || devEndingInvincible) Battle.Invincible = true;
#endif
        }
#if UNITY_EDITOR
        // F9 ending skip: invincible until the next session starts.
        private bool devEndingInvincible;
#endif
#if UNITY_EDITOR
        // DEV-F8-INVINCIBLE (editor only, compiled out of builds; remove before release).
        // Kept across restarts until F8 is pressed again or play mode ends; no developer mode needed.
        private static bool devF8Invincible;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDevF8Invincible() => devF8Invincible = false;
        public void DevToggleF8Invincible()
        {
            devF8Invincible = !devF8Invincible;
            // Off: back to what the run would have without F8 (the developer switch, or the always-safe tutorial).
            Battle.Invincible = devF8Invincible || devEndingInvincible || GameFlow.Invincible || InTutorialBattle;
            Debug.Log($"[DEV] F8 invincible: {(devF8Invincible ? "ON" : "OFF")}");
        }
#endif
#if UNITY_EDITOR
        // DEV-AUTOPLAY (editor only, compiled out of builds).
        private DevAutoPlayer autoPlayer;
        private int autoPlaySession = -1;
        /// <summary>The auto player of the battle being played now, or null while auto play is off.</summary>
        public DevAutoPlayer AutoPlayer => GameFlow.AutoPlay ? autoPlayer : null;
        // Only the song's battle while it is judged: not the prologue, the tutorial (its lessons wait for the player),
        // the finale, a pause or the fall. A fresh player per run, so a restart starts its notes over.
        private void StepAutoPlay(double time)
        {
            // Off: dropped, so turning it back on (key or settings) picks up from the next note, not a stale plan.
            if (!GameFlow.AutoPlay) { autoPlayer = null; return; }
            if (State != PrototypeState.Playing || InTutorialBattle) return;
            if (autoPlayer == null || autoPlaySession != SessionId) { autoPlayer = new DevAutoPlayer(SessionId); autoPlaySession = SessionId; }
            autoPlayer.Step(Battle, Timeline, time);
        }
        public void DevSetAutoPlay(bool on)
        {
            if (!GameFlow.DevMode) return;
            GameFlow.AutoPlay = on;
            Debug.Log($"[DEV] Auto play: {(on ? "ON" : "OFF")}");
        }
#endif
        public void QuitGame()
        {
            PlayLog.Event("quit", "state", State.ToString());
            PauseSession();
            SaveRun("Quit");
            if (GameFlow.HasMenu) { GameFlow.ReturnToMenu(); return; }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        /// <summary>Developer mode: restarts the battle in this phase (1..4), at the place in the song where it usually opens.</summary>
        public void DevGoToPhase(int phase)
        {
            if (!GameFlow.DevMode) return;
            GameFlow.StartPhase = phase; StartSession();
        }
        /// <summary>
        /// The note a phase is taken to start on. Phases open when the player empties the boss, not at fixed notes, so this is
        /// an estimate: the share of boss HP before the phase, as a share of the notes before the finishing run, moved back
        /// to the start of its chart section.
        /// </summary>
        private static readonly string[] DevPhaseSections = { "간주2", "Interlude", "싸비3" };
        public int DevPhaseNote(int phase)
        {
            var settings = Battle.Settings;
            if (phase <= 1) return 0;
            // Chosen by hand for the boss chart; the estimate below is for charts without these sections.
            if (settings.Chart != null && phase <= 4)
                foreach (var section in settings.Chart.Sections) if (section.Name == DevPhaseSections[phase - 2]) return section.From;
            int total = 0, before = 0;
            for (int i = 0; i < settings.Health.Length; i++) { total += settings.Health[i]; if (i < phase - 1) before += settings.Health[i]; }
            int note = (int)((long)(settings.HasFinale ? settings.FinishNote : settings.NoteCount) * before / total);
            if (settings.Chart != null)
                foreach (var section in settings.Chart.Sections) if (section.From <= note && note <= section.To) note = section.From;
            return note;
        }
        public void DevSetInvincible(bool on)
        {
            if (!GameFlow.DevMode) return;
            GameFlow.Invincible = on; Battle.Invincible = on;
        }
        public void DevSetBossHp(bool on)
        {
            if (!GameFlow.DevMode) return;
            GameFlow.BossHpOff = !on; Battle.IgnoreBossHp = !on;
        }
        private void OnCommand(string command)
        {
            if (State == PrototypeState.Finale || State == PrototypeState.Epilogue) return; // The ending plays through.
#if UNITY_EDITOR
            // DEV-ENDING-SKIP (editor only, compiled out of builds; remove before release).
            if (command == "dev-ending") { DevSkipToEnding(); return; }
            // DEV-F8-INVINCIBLE (editor only, compiled out of builds; remove before release).
            if (command == "dev-f8-invincible") { DevToggleF8Invincible(); return; }
#endif
            // The prologue and the tutorial have no pause menu: Esc, Space or Enter skip on. Nothing else applies yet.
            if (State == PrototypeState.Prologue || State == PrototypeState.Tutorial)
            {
                if (command == "pause" || command == "start") { if (State == PrototypeState.Prologue) SkipPrologue(); else SkipTutorial(); }
                else if (command == "mute") audioPlayer.ToggleMute();
                return;
            }
            // The fall plays without a menu: Esc, Space or Enter go straight to the game-over card.
            if (State == PrototypeState.Dying)
            {
                if (command == "pause" || command == "start") death.Skip();
                else if (command == "mute") audioPlayer.ToggleMute();
                else if (command == "restart") StartSession();
                return;
            }
            if (command.StartsWith("dev-phase")) { DevGoToPhase(command[command.Length - 1] - '0'); return; }
            if (command == "dev-invincible") { DevSetInvincible(!GameFlow.Invincible); return; }
#if UNITY_EDITOR
            if (command == "dev-autoplay") { DevSetAutoPlay(!GameFlow.AutoPlay); return; }
#endif
            if (command == "dev-bosshp") { DevSetBossHp(GameFlow.BossHpOff); return; }
            if (command == "restart") StartSession();
            // Pause and game over have their own menus (Enter/Space press the picked item); Space starts only from the ready card.
            else if (command == "start" && State == PrototypeState.Ready) StartSession();
            else if (command == "pause")
            {
                if (State != PrototypeState.Paused) PauseSession();
                else if (!view.Screens.Back()) ResumeSession();
            }
            else if (command == "mute") audioPlayer.ToggleMute();
        }
        private void OnAction(PlayerInputAdapter.TimedAction request)
        {
            // In the prologue J tears the string; the battle does not take actions yet.
            if (State == PrototypeState.Prologue) { if (request.Kind == PlayerActionKind.Attack) intro.Tear(request.DspTime); return; }
            if (!clock.Running) return;
            double time = clock.ToSongTime(request.DspTime);
            if (State == PrototypeState.Finale || State == PrototypeState.Epilogue)
            {
                // The finishing notes wait at the judge line: each J press from the attack row performs one; there is no way to miss.
                if (State == PrototypeState.Finale && request.Kind == PlayerActionKind.Attack && strikes != null &&
                    strikes.Press(BattleTime(time), OnAttackRow, out int strike))
                { FinaleStrike?.Invoke(strike); return; }
                FinaleTap?.Invoke(request.Kind);
                // The whole finale is walked freely, off the beat: to the attack row for the strikes, anywhere after them.
                if (State == PrototypeState.Finale && request.Kind == PlayerActionKind.Move)
                    Session.MoveFreely(request.Direction);
                return;
            }
            // The first note has the same early Good window as all later notes.
            if (time < -song.GoodWindow + song.InputOffset) return;
            // After a resume the rewound notes are already judged.
            if (time < ResumeAt - song.GoodWindow) return;
            Battle.Request(request.Kind, request.Direction, BattleTime(time));
        }
        private void OnRelease(PlayerInputAdapter.TimedAction request)
        {
            if (!clock.Running || State == PrototypeState.Finale || State == PrototypeState.Epilogue || State == PrototypeState.Prologue) return;
            Battle.Release(request.Kind, request.Direction, BattleTime(clock.ToSongTime(request.DspTime)));
        }
        private void Update()
        {
            if (clock == null) return;
            if (clock.Running && SongTime - previousTime > 2)
                PauseSession(); // A long stall must not replay old queued actions against future notes.
            input.Drain();
            if (clock.Running)
            {
                double time = SongTime;
                if (time >= 0 && State == PrototypeState.CountIn) State = PrototypeState.Playing;
                // The tutorial's last downbeat is the song's start: the battle goes live, as after the prologue.
                if (State == PrototypeState.Tutorial && tutorialHandover >= 0 && AudioSettings.dspTime >= tutorialHandover)
                {
                    StopTutorial(); input.Clear(); previousTime = SongTime; State = PrototypeState.Playing;
                }
#if UNITY_EDITOR
                StepAutoPlay(BattleTime(time));
#endif
                audioPlayer.Schedule();
                Battle.Advance(BattleTime(time));
                // The song performs the strikes still left when it is about to end; at most one per frame, the triplet's spacing keeps them apart.
                if (State == PrototypeState.Finale && strikes != null && strikes.Advance(BattleTime(time), out int auto))
                    FinaleStrike?.Invoke(auto);
                // The epilogue never starts before the king has had its fall after the third strike.
                if (State == PrototypeState.Finale && time >= FinaleEndTime && FinaleStruck && time >= FinaleLastStrikeTime + KingFallSeconds)
                { State = PrototypeState.Epilogue; PlayLog.Event("epilogue"); EpilogueStarted?.Invoke(); }
                else if (Battle.Outcome == BattleOutcome.Won && Battle.Settings.HasFinale && (State == PrototypeState.Playing || State == PrototypeState.CountIn))
                {
                    // Won on the finishing run: keep the song and the notes going, without judgement.
                    strikes?.Reset();
                    State = PrototypeState.Finale; SaveRun("Completed"); FinaleStarted?.Invoke();
                }
                else if ((Battle.Outcome == BattleOutcome.Dead || Battle.Outcome == BattleOutcome.Timeout) && !InTutorialBattle && (State == PrototypeState.Playing || State == PrototypeState.CountIn))
                {
                    // The last hit freezes the board; the song plays on quietly under the knight's fall (DeathDirector), then FinishDeath.
                    clock.Stop(); input.Clear(); State = PrototypeState.Dying;
                    SaveRun("Completed");
                }
                else if (Battle.Outcome != BattleOutcome.Running && (State == PrototypeState.Playing || State == PrototypeState.CountIn))
                {
                    clock.Stop(); audioPlayer.Stop(); State = PrototypeState.Finished;
                    SaveRun("Completed");
                }
                previousTime = time;
                LogProgress();
            }
            view.Render();
        }
        private void OnApplicationFocus(bool focused) { if (!focused && pauseOnFocusLoss && clock != null) PauseSession(); }
        private void OnApplicationPause(bool paused) { if (paused && clock != null) PauseSession(); }
        // While the song's battle plays, a line every ProgressSeconds (a crash mid-run still leaves how far it got);
        // in the tutorial, a line when each lesson starts (where visitors get stuck).
        private void LogProgress()
        {
            if (State == PrototypeState.Playing && !InTutorialBattle && Time.realtimeSinceStartup >= nextProgress)
            {
                nextProgress = Time.realtimeSinceStartup + ProgressSeconds;
                PlayLog.Event("progress", "session", SessionId, "note", Battle.LastClosedNote, "phase", Battle.Phases.PhaseId,
                    "playerHp", Battle.PlayerHp, "bossHp", Battle.Health.TotalHp);
            }
            if (State == PrototypeState.Tutorial && tutorial != null && tutorial.Playing && loggedStep != tutorial.Step)
            {
                loggedStep = tutorial.Step;
                PlayLog.Event("tutorial-step", "step", tutorial.Step.ToString());
            }
        }
        private void SaveRun(string termination)
        {
            if (Battle == null || SessionId == 0 || runSaved || InTutorialBattle) return;
            string name = $"battle-{System.DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{SessionId}.jsonl", file = null;
            try
            {
                BattleLog.Write(System.IO.Path.Combine(Application.persistentDataPath, "BattleLogs", name), Battle, termination);
                file = name;
            }
            catch (System.IO.IOException error) { Debug.LogError("Could not write battle log: " + error.Message); }
            catch (System.UnauthorizedAccessException error) { Debug.LogError("Could not write battle log: " + error.Message); }
            // Once per run, written or not: a failed write is not retried under a later termination.
            runSaved = true;
            PlayLog.BattleEnded(Battle, runPlay, SessionId, termination, file, Time.realtimeSinceStartup - runStarted);
        }
        private void OnDestroy()
        {
            SaveRun("Interrupted");
            if (input != null) { input.ActionPressed -= OnAction; input.ActionReleased -= OnRelease; input.CommandPressed -= OnCommand; }
            if (Session != null && view != null) Detach();
            clock?.Stop(); if (audioPlayer != null) audioPlayer.Stop();
        }
    }
}
