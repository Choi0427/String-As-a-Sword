using System;
using System.Collections.Generic;
using StringAsASword.Board;
using StringAsASword.Player;
using StringAsASword.Rhythm;
using StringAsASword.Stage;

namespace StringAsASword.Combat
{
    public enum BattleOutcome { Running, Won, Dead, Timeout }
    [Serializable] public sealed class BattleEvent
    {
        public string type, detail, cells;
        public int noteIndex, musicBeat, phase, id, impactNote, x, y;
        public int warningNotes, requiredDodgeActions, selectedInterval, actualInterval, hit;
        public string reason, kind, response;
    }
    [Serializable] public sealed class NoteRecord
    {
        public int noteIndex, phase, musicBeat, beforeX, beforeY, x, y, damage, playerHp, bossHp, collected;
        public int moves, guards, effectiveAttacks, others;
        /// <summary>Resonance notes left after this note; whether the string holds a charge.</summary>
        public int resonance;
        public bool charged;
        public string category, reason, judgement, stateHash;
        public bool attackOpportunity, guardSuccess, hit;
    }
    [Serializable] public sealed class BattleInput
    {
        public double time;
        public PlayerActionKind action;
        public MoveDirection direction;
        public bool release; // true: the key went up (hold notes)
    }
    public sealed class BattleObservation
    {
        public GridPosition Position { get; internal set; }
        public int NoteIndex { get; internal set; }
        public int RemainingNotes { get; internal set; }
        public int PhaseId { get; internal set; }
        public int PlayerHp { get; internal set; }
        public int CurrentHp { get; internal set; }
        /// <summary>1 while the string is empty under the resonance rule (a noise is worth fetching), otherwise 0.</summary>
        public int GoalRemaining { get; internal set; }
        public int RemainingBossHp { get; internal set; }
        public bool Charged { get; internal set; }
        /// <summary>Resonance notes left, counting the next note.</summary>
        public int ResonanceRemaining { get; internal set; }
        public int MaxCollectionCost { get; internal set; }
        public int SpawnInterval { get; internal set; }
        public NoisePickup[] Pickups { get; internal set; }
        public BossTelegraph[] Telegraphs { get; internal set; }
    }
    /// <summary>The only gameplay event loop. Live input, offline agents and replay use this same class.</summary>
    public sealed class BattleSession
    {
        public BattleSettings Settings { get; }
        public RhythmSession Session { get; }
        public BossHealthGate Health { get; }
        public CombatResolver Combat { get; }
        public ResonanceState Resonance { get; }
        public AttackResolver Attacks { get; }
        public PhaseController Phases { get; }
        public NoisePickupSystem Noise { get; }
        public BossPatternSystem Patterns { get; private set; }
        public BattleOutcome Outcome { get; private set; }
        public int PlayerHp { get; private set; }
        public int LastClosedNote { get; private set; } = -1;
        /// <summary>Finale only: the boss HP is empty. The king is desperate: it keeps attacking and dying still fails the battle.
        /// <see cref="StunnedNote"/> is the note the boss HP was emptied.</summary>
        public bool KingStunned { get; private set; }
        /// <summary>
        /// The deciding note passed with the king still standing (finale stages). The battle runs on: from the finishing note
        /// the whole board is struck on every note, with no guard and no way out, until the knight is down (Outcome Timeout).
        /// The first of those hits is shown <see cref="OvertimeWarning"/> notes ahead like any other attack, and withdrawn if
        /// the boss HP is emptied before the deciding note closes. Nothing damages the boss in overtime.
        /// </summary>
        public bool Overtime { get; private set; }
        public const int OvertimeWarning = 4;
        public const string OvertimeName = "연장";
        private static readonly BossChartShape OvertimeShape = new BossChartShape(OvertimeName, 0, ulong.MaxValue, false, default, 0);
        public int StunnedNote { get; private set; } = -1;
        public int CurrentMusicBeat { get; private set; } = -1;
        public int Seed { get; private set; }
        public List<NoteRecord> Records { get; } = new List<NoteRecord>();
        public List<BattleEvent> Events { get; } = new List<BattleEvent>();
        public List<BattleInput> Inputs { get; } = new List<BattleInput>();
        public event Action<int> MusicBeat;
        public event Action<NoteRecord> NoteResolved;
        private readonly IBeatTimeline timeline;
        private readonly BeatScheduler music;
        private readonly int[] analysisEnds;
        public int[] AnalysisEnds => analysisEnds == null ? null : (int[])analysisEnds.Clone();
        private ActionResult? accepted;
        private GridPosition before;
        private double advancedTime = double.NegativeInfinity;
        // Also records a stopped/partial run without inventing unplayed notes during replay.
        public double AdvancedTime => double.IsNegativeInfinity(advancedTime) ? -1e9 : advancedTime;
        public BattleSession(BattleSettings settings, int seed, int[] analysisEnds = null)
        {
            settings.Validate(); settings = settings.Copy(); Settings = settings; this.analysisEnds = analysisEnds == null ? null : (int[])analysisEnds.Clone();
            if (analysisEnds != null && (analysisEnds.Length != 4 || analysisEnds[3] != settings.NoteCount || analysisEnds[0] < 1 ||
                analysisEnds[1] <= analysisEnds[0] || analysisEnds[2] <= analysisEnds[1] || analysisEnds[3] <= analysisEnds[2]))
                throw new ArgumentException("Analysis boundaries must partition the whole chart.");
            timeline = settings.CreateTimeline(); music = new BeatScheduler(timeline);
            var board = new BoardState();
            Session = new RhythmSession(board, new RhythmJudge(timeline, settings.PerfectWindow, settings.GoodWindow, settings.InputOffset), new GridPosition(settings.StartX, settings.StartY), settings.NoteCount, settings.HoldEndTimes);
            Noise = new NoisePickupSystem(board, settings.SpawnInterval, settings.MaxNoise);
            Health = new BossHealthGate(settings.Health);
            Resonance = new ResonanceState(settings.ResonanceNotes, settings.ResonancePerfect, settings.ResonanceGood, settings.ResonanceCadence, settings.GhostDamage);
            Attacks = new AttackResolver(board); Combat = new CombatResolver(Attacks, Health, 1, Resonance);
            Phases = new PhaseController(Health, Noise);
            Session.ActionEvaluated += OnAction; Session.BeatClosed += Close;
            Session.HoldResolved += r => {
                AddEvent("hold-" + r.Grade.ToString().ToLowerInvariant(), Math.Round(r.ErrorSeconds * 1000).ToString(System.Globalization.CultureInfo.InvariantCulture), Session.Position);
                Events[Events.Count - 1].noteIndex = r.BeatId;
            };
            Noise.CandidateAllowed = CandidateAllowed;
            // Charged or resonating: no noise spawns. One that fell due in that time appears right after.
            Noise.SpawnBlocked = () => Resonance.Enabled && (Resonance.Halted || Resonance.Busy(LastClosedNote + 1));
            Resonance.ChargeGained += () => AddEvent("resonance-charge", "", Session.Position);
            Resonance.Ignited += n => { AddEvent("resonance-ignite", Resonance.EndNote.ToString(), Session.Position); Events[Events.Count - 1].noteIndex = n; };
            Resonance.GhostStrike += n => { AddEvent("ghost-strike", "", Session.Position); Events[Events.Count - 1].noteIndex = n; };
            Resonance.Cadence += n => { AddEvent("resonance-cadence", "", Session.Position); Events[Events.Count - 1].noteIndex = n; };
            Noise.Spawned += n => AddEvent("noise-spawn", n.Id.ToString(), n.Cell, n.Id);
            Noise.CollectedPickup += n =>
            {
                AddEvent("noise-collect", n.Id.ToString(), n.Cell, n.Id);
                if (HealOnNoise && PlayerHp > 0 && PlayerHp < Settings.PlayerMaxHp) { PlayerHp++; AddEvent("player-heal", PlayerHp.ToString(), n.Cell, n.Id); }
            };
            Noise.SpawnStatus += (reason, beat) => Events.Add(new BattleEvent { type = "noise-" + reason, musicBeat = beat, noteIndex = LastClosedNote, phase = Phases.PhaseId });
            Reset(1, seed);
        }
        /// <summary>The cell this run started on: the settings' start, or the one <see cref="Reset"/> was given.</summary>
        public GridPosition StartPosition { get; private set; }
        /// <summary>True when this run started on a cell other than the settings' (the knight carried over from the tutorial).</summary>
        public bool CustomStart { get; private set; }
        /// <param name="start">Where the knight starts; null for the settings' start cell.</param>
        public void Reset(int sessionId, int seed, GridPosition? start = null)
        {
            Seed = seed; Records.Clear(); Events.Clear(); Inputs.Clear(); accepted = null;
            Session.Reset(start); music.Reset();
            StartPosition = Session.Position; CustomStart = start.HasValue; Combat.Reset(); Resonance.Reset(); Phases.Reset(sessionId, seed);
            PlayerHp = Settings.PlayerMaxHp; Outcome = BattleOutcome.Running;
            KingStunned = false; StunnedNote = -1; Overtime = false;
            LastClosedNote = CurrentMusicBeat = -1; advancedTime = double.NegativeInfinity; before = Session.Position;
            Patterns = new BossPatternSystem(Settings.Patterns, Settings.Schedule, seed, Settings.FastNotes(), Settings.Chart);
            Patterns.Changed += (type, a) => Events.Add(new BattleEvent { type = "pattern-" + type,
                noteIndex = LastClosedNote, musicBeat = CurrentMusicBeat, phase = Phases.PhaseId,
                id = a.Id, impactNote = a.ImpactNote, cells = a.Cells.ToString("X16"), detail = a.Name,
                warningNotes = a.WarningNotes, requiredDodgeActions = a.RequiredDodgeActions,
                selectedInterval = a.SelectedInterval, actualInterval = a.ActualInterval, reason = a.Reason, kind = a.Kind.ToString(), response = a.Response.ToString(), hit = a.Hit });
            Patterns.CanPublish = CanPublish;
            Patterns.BeginPhase(1, 0); Patterns.Publish(-1, Session.Position, Settings.NoteCount, false);
        }
        /// <summary>
        /// The tutorial: shows a chart shape on the player now, falling <paramref name="warning"/> notes after the last closed
        /// note, as a chart line with that warning would.
        /// </summary>
        public IReadOnlyList<BossTelegraph> InjectAttack(BossChartShape shape, int warning)
            => Patterns.Inject(shape, LastClosedNote + warning, warning, Session.Position, LastClosedNote, Settings.NoteCount);
        /// <summary>Developer mode: hits still land and show, but cost no HP.</summary>
        public bool Invincible { get; set; }
        /// <summary>Difficulty 쉬움: each collected noise heals 1 HP, never above <see cref="BattleSettings.PlayerMaxHp"/>.</summary>
        public bool HealOnNoise { get; set; }
        /// <summary>Developer mode: the finishing run wins the battle whatever boss HP is left.</summary>
        public bool IgnoreBossHp { get; set; }
        /// <summary>Developer mode: empties the boss HP of the phases before this one (1..4) and opens it. Never goes back.</summary>
        public void SkipToPhase(int phase)
        {
            phase = Math.Min(4, phase);
            while (Outcome == BattleOutcome.Running && Phases.PhaseId < phase)
            {
                Phases.AdvanceAnalysisPhase();
                AddEvent("dev-phase", Phases.PhaseId.ToString(), Session.Position);
                Patterns.BeginPhase(Phases.PhaseId, LastClosedNote + 1);
            }
        }
#if UNITY_EDITOR
        // DEV-ENDING-SKIP (editor only, compiled out of builds; remove before release).
        /// <summary>
        /// Editor test: the boss is left on its last segment with 1 HP and the string holds a charge, as if a noise had
        /// just been collected on the next note. The first top-row strike then ignites resonance and staggers the king.
        /// </summary>
        public void DevPrimeFinishingBlow()
        {
            SkipToPhase(4);
            if (Health.CurrentHp > 1) Health.ApplyDamage(Health.CurrentHp - 1, Health.ActiveSegment);
            Resonance.TryCharge(LastClosedNote + 1);
            AddEvent("dev-ending", Health.CurrentHp.ToString(), Session.Position);
        }
#endif
        public ActionResult Request(PlayerActionKind kind, MoveDirection direction, double songTime)
        {
            Inputs.Add(new BattleInput { action = kind, direction = direction, time = songTime });
            Advance(songTime);
            return Session.RequestAction(kind, direction, songTime);
        }
        /// <summary>A key release. Only judges the tail of an active hold note; combat is unaffected.</summary>
        public void Release(PlayerActionKind kind, MoveDirection direction, double songTime)
        {
            if (!Settings.HasHolds) return; // Charts without holds keep their inputs and logs unchanged.
            Inputs.Add(new BattleInput { action = kind, direction = direction, time = songTime, release = true });
            Advance(songTime);
            if (Outcome == BattleOutcome.Running) Session.RequestRelease(kind, direction, songTime);
        }
        public void Advance(double time)
        {
            if (Outcome != BattleOutcome.Running || time < advancedTime) return;
            music.Advance(Math.Min(time, timeline.TimeOf(Settings.NoteCount - 1)), beat => {
                if (Outcome != BattleOutcome.Running) return;
                Session.Advance(timeline.TimeOf(beat));
                if (Outcome != BattleOutcome.Running) return;
                CurrentMusicBeat = beat; Noise.AdvanceToBeat(beat, Session.Position); MusicBeat?.Invoke(beat);
            });
            Session.Advance(time); advancedTime = time;
        }
        private void OnAction(ActionResult action)
        {
            AddEvent(action.Accepted ? "input-accepted" : "input-rejected", action.Kind + ":" + action.Rejection, action.Position);
            Events[Events.Count - 1].noteIndex = action.Timing.BeatId;
            if (!action.Accepted) return;
            accepted = action;
            if (action.Kind == PlayerActionKind.Move)
            {
                // Under resonance a noise is the string's charge; a full or sounding string leaves it on its cell.
                if (!Resonance.Enabled) Noise.TryCollect(action.Position, Noise.SessionId, Noise.PhaseId);
                else if (!Resonance.Halted && !Resonance.Busy(action.Timing.BeatId) &&
                    Noise.TryCollect(action.Position, Noise.SessionId, Noise.PhaseId)) Resonance.TryCharge(action.Timing.BeatId);
            }
            if (analysisEnds == null && !Overtime) Combat.Submit(action);
        }
        private void Close(int note)
        {
            int phase = Phases.PhaseId;
            bool has = accepted.HasValue && accepted.Value.Timing.BeatId == note;
            var action = accepted.GetValueOrDefault();
            bool opportunity = has && action.Kind == PlayerActionKind.Attack && Attacks.IsInRange(action.Position);
            int damage = analysisEnds == null ? Combat.ResolveBeat(note) : opportunity ? 1 : 0;
            ulong danger = Patterns.Resolve(note);
            ulong cell = SafeRoutePlanner.Bit(Session.Position);
            bool threatened = (danger & cell) != 0;
            bool guarded = threatened && has && action.Kind == PlayerActionKind.Guard;
            bool broken = guarded && (Patterns.LastFiredUnblockable & cell) != 0;
            bool guard = guarded && !broken;
            bool hit = threatened && !guard;
            if (hit && !Invincible) PlayerHp = Math.Max(0, PlayerHp - 1);
            LastClosedNote = note;
            var record = new NoteRecord { noteIndex = note, phase = phase, musicBeat = CurrentMusicBeat,
                beforeX = before.X, beforeY = before.Y, x = Session.Position.X, y = Session.Position.Y,
                attackOpportunity = opportunity, damage = damage, guardSuccess = guard, hit = hit,
                playerHp = PlayerHp, bossHp = Health.CurrentHp, collected = Noise.Collected,
                judgement = has ? action.Timing.Grade.ToString() : "Miss",
                category = has && action.Kind == PlayerActionKind.Move ? "Move" : has && action.Kind == PlayerActionKind.Guard ? "Guard" : damage > 0 ? "EffectiveAttack" : "Other",
                reason = !has ? "MissOrWait" : opportunity && damage == 0 ? (Resonance.Enabled && !KingStunned ? "Ghost" : "NoDamage") : has && action.Kind == PlayerActionKind.Attack && !opportunity ? "OutOfRange" : action.Kind.ToString() };
            record.resonance = Resonance.Remaining(note + 1); record.charged = Resonance.Charged;
            Records.Add(record);
            var previous = Records.Count > 1 ? Records[Records.Count - 2] : null;
            record.moves = (previous?.moves ?? 0) + (record.category == "Move" ? 1 : 0);
            record.guards = (previous?.guards ?? 0) + (record.category == "Guard" ? 1 : 0);
            record.effectiveAttacks = (previous?.effectiveAttacks ?? 0) + (record.category == "EffectiveAttack" ? 1 : 0);
            record.others = (previous?.others ?? 0) + (record.category == "Other" ? 1 : 0);
            // player-hit stays one event per lost HP; guard-broken only adds why the guard did not count.
            if (broken) AddResponseEvent("guard-broken", danger, cell);
            if (hit || guard) AddResponseEvent(hit ? "player-hit" : "guard-success", danger, cell);
            bool transition = false;
            if (Overtime) { if (PlayerHp == 0) Outcome = BattleOutcome.Timeout; }
            else if (analysisEnds == null)
            {
                if (Health.Defeated && !Settings.HasFinale) Outcome = BattleOutcome.Won;
                else if (Health.Defeated)
                {
                    // Finale: the boss HP is empty but the king fights on (desperation); the finishing run decides the battle later.
                    if (!KingStunned)
                    {
                        KingStunned = true; StunnedNote = note;
                        AddEvent(PlayerHp == 0 ? "king-stunned" : "king-desperate", note.ToString(), Session.Position);
                        Resonance.Halt();                       // no more damage needed; noise stops via SpawnBlocked
                        if (PlayerHp == 0) Patterns.Halt();     // same-note kill+death: the kill counts, nothing left to fight
                    }
                    else if (hit && PlayerHp == 0) Outcome = BattleOutcome.Dead;
                }
                else if (PlayerHp == 0) Outcome = BattleOutcome.Dead;
                else transition = Phases.ResolveBeat(note);
            }
            else
            {
                if (PlayerHp == 0) Outcome = BattleOutcome.Dead;
                else if (phase < 4 && note + 1 == analysisEnds[phase - 1])
                {
                    Phases.AdvanceAnalysisPhase(); transition = true;
                }
            }
            if (transition)
            { AddEvent("phase", Phases.PhaseId.ToString(), Session.Position); Patterns.BeginPhase(Phases.PhaseId, note + 1); }
            if (Outcome == BattleOutcome.Running && note == Settings.DecidingNote)
            {
                if (KingStunned || IgnoreBossHp) Outcome = BattleOutcome.Won;
                else if (Settings.HasFinale && analysisEnds == null)
                {
                    // The song's window has closed: no more damage, no more noise, and the board strikes on every note left.
                    Overtime = true; Resonance.Halt(); AddEvent("overtime", note.ToString(), Session.Position);
                }
                else Outcome = BattleOutcome.Timeout;
            }
            // Out of notes with the knight still standing (invincible): the battle is lost all the same.
            if (Outcome == BattleOutcome.Running && Overtime && note >= Settings.NoteCount - 1) Outcome = BattleOutcome.Timeout;
            accepted = null; before = Session.Position;
            if (Outcome == BattleOutcome.Running)
            {
                Patterns.Publish(note, Session.Position, Settings.NoteCount, Noise.WaitingForSafeSpawn);
                PublishOvertime(note);
            }
            else
            {
                if (Outcome == BattleOutcome.Won && Settings.HasFinale) Patterns.Halt();   // nothing lands in the finale
                Session.Stopped = true; AddEvent("end", Outcome.ToString(), Session.Position);
            }
            record.stateHash = BattleLog.StateHash(this);
            NoteResolved?.Invoke(record);
        }
        // The overtime attack lands on every note from the finishing note on. Each hit is shown OvertimeWarning notes ahead,
        // so the first is on the board for the song's last notes; emptying the boss HP in that time takes them all back.
        private void PublishOvertime(int note)
        {
            if (!Settings.HasFinale || analysisEnds != null || IgnoreBossHp) return;
            if (KingStunned) { Patterns.Cancel(OvertimeName); return; }
            int impact = note + OvertimeWarning;
            if (impact < Settings.FinishNote) return;
            Patterns.Inject(OvertimeShape, impact, OvertimeWarning, Session.Position, note, Settings.NoteCount);
        }
        public const int ResonanceNoiseTopRow = 4;
        private int NextAvailable => Math.Max(LastClosedNote + 1, Session.Gate.LastConsumedBeat + 1);
        private bool CandidateAllowed(GridPosition candidate, bool fallback)
        {
            int next = NextAvailable;
            // Resonance: noise appears on the lower five rows so fetching it means leaving the top. The fallback lifts this.
            if (Resonance.Enabled && !fallback && candidate.Y > ResonanceNoiseTopRow) return false;
            if (fallback && Math.Abs(candidate.X - Session.Position.X) + Math.Abs(candidate.Y - Session.Position.Y) != 1) return false;
            var targets = new List<GridPosition>();
            foreach (var n in Noise.Pickups) targets.Add(n.Cell);
            targets.Add(candidate);
            // A lock-on hit still following sits on the knight and will move, so routes are checked against settled ones only.
            var route = SafeRoutePlanner.FindAll(Session.Position, targets, next, Plannable(),
                Math.Min(Settings.NoteCount - next, Settings.MaxCollectionCost * targets.Count));
            return route.Found;
        }
        // What routes are planned against: settled hits, without the overtime hit (no route survives it, by design).
        private List<BossTelegraph> Plannable()
        {
            var list = Patterns.Settled();
            list.RemoveAll(t => t.Name == OvertimeName);
            return list;
        }
        private bool CanPublish(IReadOnlyList<BossTelegraph> proposal)
        {
            var all = Plannable(); all.AddRange(proposal);
            var targets = new List<GridPosition>(); foreach (var n in Noise.Pickups) targets.Add(n.Cell);
            if (targets.Count == 0) return true;
            return SafeRoutePlanner.FindAll(Session.Position, targets, NextAvailable, all,
                Math.Min(Settings.NoteCount - NextAvailable, Settings.MaxCollectionCost * targets.Count)).Found;
        }
        private void AddEvent(string type, string detail, GridPosition cell, int id = 0)
            => Events.Add(new BattleEvent { type = type, detail = detail, noteIndex = LastClosedNote,
                musicBeat = CurrentMusicBeat, phase = Phases.PhaseId, x = cell.X, y = cell.Y, id = id });
        // Overlapping fixed patterns report the strictest response that reached the player's cell.
        private void AddResponseEvent(string type, ulong danger, ulong cell)
        {
            var response = AttackResponse.Either;
            foreach (var f in Patterns.LastFired) if ((f.Cells & cell) != 0 && f.Response > response) response = f.Response;
            AddEvent(type, danger.ToString("X16"), Session.Position);
            Events[Events.Count - 1].response = response.ToString();
        }
        public BattleObservation Observe()
        {
            var pickups = new NoisePickup[Noise.Pickups.Count]; for (int i = 0; i < pickups.Length; i++) pickups[i] = Noise.Pickups[i];
            // The overtime hit has no answer, so nothing is planned around it: a bot (like a player) plays the last notes as usual.
            var shown = new List<BossTelegraph>(Patterns.Active.Count);
            foreach (var t in Patterns.Active) if (t.Name != OvertimeName) shown.Add(t);
            var warnings = shown.ToArray();
            return new BattleObservation { Position = Session.Position, NoteIndex = LastClosedNote + 1,
                RemainingNotes = Settings.NoteCount - LastClosedNote - 1, PhaseId = Phases.PhaseId,
                PlayerHp = PlayerHp, CurrentHp = Health.CurrentHp, GoalRemaining = Resonance.Enabled && !Resonance.Halted && !Resonance.Busy(LastClosedNote + 1) ? 1 : 0,
                RemainingBossHp = analysisEnds == null ? Health.TotalHp : 0,
                Charged = Resonance.Charged, ResonanceRemaining = Resonance.Remaining(LastClosedNote + 1),
                MaxCollectionCost = Settings.MaxCollectionCost, SpawnInterval = Settings.SpawnInterval,
                Pickups = pickups, Telegraphs = warnings };
        }
    }
}
