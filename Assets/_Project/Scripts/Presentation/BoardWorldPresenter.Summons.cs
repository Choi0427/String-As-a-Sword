using System.Collections.Generic;
using StringAsASword.Combat;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // The chess pieces the boss summons for its attacks.
    public sealed partial class BoardWorldPresenter
    {
        // Chess pieces the boss summons for chart attacks, one per strike (PieceStrikePlanner). Just before the hit a sweeping
        // piece rises on its path's first cell and a slamming one comes to hover over its point; on the hit the sweeper runs
        // the path and the slammer drops straight down. Then they hold a moment and sink into the board.
        private sealed class StrikeActor
        {
            public Transform Body; public ChessPiece Piece; public PieceStrike Strike; public int TelegraphId;
            /// <summary>Song time of the hit.</summary>
            public double Impact;
            /// <summary>A slammer's shadow on its cell while it is in the air. Null for sweepers.</summary>
            public SpriteRenderer Shadow;
            /// <summary>The hit has jolted the view.</summary>
            public bool Struck;
        }
        // The board view's jolt when a piece hits (see PoseActor): pixels, and seconds since.
        private float slamPower, slamAge = 1;
        private readonly Stack<SpriteRenderer> shadowPool = new Stack<SpriteRenderer>();
        private SpriteRenderer TakeShadow()
        {
            if (shadowPool.Count > 0) { var pooled = shadowPool.Pop(); pooled.gameObject.SetActive(true); return pooled; }
            var shadow = new GameObject("Boss Piece Shadow", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            shadow.transform.SetParent(world.transform, false);
            shadow.transform.localRotation = Quaternion.Euler(90, 0, 0);
            shadow.sprite = ShadowSprite(); shadow.sharedMaterial = BoardSpriteMaterial();
            return shadow;
        }
        private readonly List<StrikeActor> strikeActors = new List<StrikeActor>();
        private readonly Dictionary<ChessPiece, Stack<Transform>> piecePool = new Dictionary<ChessPiece, Stack<Transform>>();
        private readonly HashSet<int> summonedTelegraphs = new HashSet<int>();
        // Kept: written inline it would allocate every frame.
        private System.Predicate<int> summonOver;
        private Material pieceFace, pieceSide;
        // Lead: how long before the hit a piece shows up. Enter: its rise or descent into place. Drop: the slam's fall, ending on the hit.
        // WindUp: the draw-back before the hit (a sweeper pulls back, a slammer rises). Drop: the slam's fall, ending on the hit.
        public const float LeadSeconds = .45f, EnterSeconds = .2f, WindUpSeconds = .2f, DropSeconds = .07f, HoldSeconds = .3f, SinkSeconds = .3f;
        // Hover: a slammer's height over its cell. EnterDrop: how far above that it comes down from. SinkDepth: how far below the board it hides.
        // WindUpHeight / PullBack: how far it draws back. Bounce / Overrun: how far it jolts up off a slam / runs past a sweep's end.
        public const float HoverHeight = 1f, EnterDrop = 1.2f, SinkDepth = 2f, WindUpHeight = .4f, PullBack = .3f, Bounce = .07f, Overrun = .18f;
        public int LiveSummons => strikeActors.Count;
        // Outlines in the knight's 0..1 box, counter-clockwise, each one convex (Extrude fans from the first corner).
        private static Vector2[] Outline(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            return points;
        }
        private static readonly Vector2[] PieceBase = Outline(.2f,0, .8f,0, .72f,.14f, .28f,.14f);
        private static readonly Vector2[] PieceBody = Outline(.35f,.14f, .65f,.14f, .59f,.6f, .41f,.6f);
        private static Vector2[][] PieceOutlines(ChessPiece piece)
        {
            switch (piece)
            {
                case ChessPiece.Pawn: return new[] { PieceBase, Outline(.37f,.14f, .63f,.14f, .56f,.48f, .44f,.48f),
                    Outline(.4f,.46f, .6f,.46f, .67f,.59f, .6f,.72f, .4f,.72f, .33f,.59f) };
                case ChessPiece.Rook: return new[] { PieceBase, Outline(.33f,.14f, .67f,.14f, .63f,.62f, .37f,.62f), Outline(.28f,.62f, .72f,.62f, .72f,.74f, .28f,.74f),
                    Outline(.28f,.74f, .38f,.74f, .38f,.86f, .28f,.86f), Outline(.45f,.74f, .55f,.74f, .55f,.86f, .45f,.86f), Outline(.62f,.74f, .72f,.74f, .72f,.86f, .62f,.86f) };
                case ChessPiece.Bishop: return new[] { PieceBase, Outline(.37f,.14f, .63f,.14f, .56f,.5f, .44f,.5f),
                    Outline(.5f,.46f, .66f,.67f, .5f,.94f, .34f,.67f), Outline(.46f,.91f, .54f,.91f, .5f,1.02f) };
                case ChessPiece.Knight: return new[] { PieceBase, Outline(.3f,.14f, .76f,.14f, .82f,.22f, .24f,.22f), Outline(.24f,.22f, .82f,.22f, .67f,.64f, .49f,.60f),
                    Outline(.35f,.50f, .68f,.64f, .72f,.80f, .43f,.91f, .22f,.72f), Outline(.08f,.59f, .35f,.52f, .45f,.75f, .22f,.73f), Outline(.43f,.88f, .59f,.83f, .48f,1f) };
                case ChessPiece.Queen: return new[] { PieceBase, PieceBody, Outline(.3f,.6f, .7f,.6f, .76f,.86f, .24f,.86f),
                    Outline(.24f,.84f, .36f,.84f, .29f,1f), Outline(.44f,.84f, .56f,.84f, .5f,1.03f), Outline(.64f,.84f, .76f,.84f, .71f,1f) };
                default: return new[] { PieceBase, PieceBody, Outline(.31f,.6f, .69f,.6f, .73f,.8f, .27f,.8f),
                    Outline(.47f,.8f, .53f,.8f, .53f,1.04f, .47f,1.04f), Outline(.4f,.9f, .6f,.9f, .6f,.96f, .4f,.96f) };
            }
        }
        private GameObject PiecePrefab(ChessPiece piece)
        {
            switch (piece)
            {
                case ChessPiece.Pawn: return art.bossPawn;
                case ChessPiece.Rook: return art.bossRook;
                case ChessPiece.Bishop: return art.bossBishop;
                case ChessPiece.Knight: return art.bossKnight;
                case ChessPiece.King: return art.bossKing;
                default: return art.bossQueen;
            }
        }
        private Transform TakePiece(ChessPiece piece)
        {
            if (piecePool.TryGetValue(piece, out var pool) && pool.Count > 0) { var pooled = pool.Pop(); pooled.gameObject.SetActive(true); return pooled; }
            var root = new GameObject("Boss " + piece).transform; root.SetParent(world.transform, false);
            var model = new GameObject("Model").transform; model.SetParent(root, false);
            var prefab = PiecePrefab(piece);
            if (prefab != null) { Instantiate(prefab, model, false); model.localScale = Vector3.one * art.bossPieceScale; }
            else
            {
                // No model delivered: the flat silhouette, tilted to face the camera.
                if (pieceFace == null) { pieceFace = Material(new Color(.78f, .79f, .84f)); pieceSide = Material(new Color(.10f, .11f, .13f)); }
                var body = new GameObject("Silhouette").transform; body.SetParent(model, false);
                body.localRotation = Quaternion.Euler(Elevation, 0, 0); body.localScale = Vector3.one * 1.5f;
                foreach (var outline in PieceOutlines(piece)) Extrude(body, piece.ToString(), pieceFace, pieceSide, outline);
            }
            return root;
        }
        private void ReleasePiece(StrikeActor actor)
        {
            if (actor.Shadow != null) { actor.Shadow.gameObject.SetActive(false); shadowPool.Push(actor.Shadow); actor.Shadow = null; }
            actor.Body.gameObject.SetActive(false);
            if (!piecePool.TryGetValue(actor.Piece, out var pool)) piecePool.Add(actor.Piece, pool = new Stack<Transform>());
            pool.Push(actor.Body);
        }
        private static Vector3 BoardLocal(BoardPoint p) => new Vector3(p.X - 3.5f, 0, p.Y - 3.5f);
        private static float SweepSeconds(PieceStrike strike) => Mathf.Clamp(.07f * (strike.Path.Count - 1), .35f, .7f);
        /// <summary>From the impact until the piece stops: a slam lands on the impact, a sweep starts on it.</summary>
        private static float StrikeSeconds(PieceStrike strike) => strike.Motion == StrikeMotion.Slam ? 0 : SweepSeconds(strike);
        /// <summary>A point along a sweep path, by share of its length (0..1), and the travel direction there.</summary>
        private static (Vector3 at, Vector3 heading) AlongPath(IReadOnlyList<BoardPoint> path, float share)
        {
            float total = 0;
            for (int i = 1; i < path.Count; i++) total += Vector3.Distance(BoardLocal(path[i - 1]), BoardLocal(path[i]));
            float left = share * total;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 a = BoardLocal(path[i - 1]), b = BoardLocal(path[i]);
                float length = Vector3.Distance(a, b);
                if (left <= length || i == path.Count - 1) return (Vector3.Lerp(a, b, length > 0 ? Mathf.Clamp01(left / length) : 1), b - a);
                left -= length;
            }
            return (BoardLocal(path[0]), Vector3.back);
        }
        private void RenderSummons(BattleSession battle)
        {
            // Driven by the song clock, so the pieces keep time with the music (and stop when it is paused).
            if (game.Timeline == null) return;
            double now = game.SongTime;
            // Summon a hit's pieces only just before it lands.
            var active = battle.Patterns.Active;
            for (int i = 0; i < active.Count; i++)
            {
                var telegraph = active[i];
                // A following lock-on keeps moving; its pieces appear once it locks (the lock comes before the lead time).
                if (telegraph.Strikes.Count == 0 || telegraph.Following || summonedTelegraphs.Contains(telegraph.Id)) continue;
                double impact = game.Timeline.TimeOf(telegraph.ImpactNote);
                if (now < impact - LeadSeconds) continue;
                summonedTelegraphs.Add(telegraph.Id);
                foreach (var strike in telegraph.Strikes)
                    strikeActors.Add(new StrikeActor { Body = TakePiece(strike.Piece), Piece = strike.Piece, Strike = strike, TelegraphId = telegraph.Id, Impact = impact,
                        Shadow = strike.Motion == StrikeMotion.Slam ? TakeShadow() : null });
            }
            for (int i = strikeActors.Count - 1; i >= 0; i--)
            {
                var actor = strikeActors[i];
                float t = (float)(now - actor.Impact);
                // Cancelled before landing (the boss stunned, a phase change), or done.
                bool cancelled = t < -.05f && !IsActive(battle, actor.TelegraphId);
                if (cancelled || t > StrikeSeconds(actor.Strike) + HoldSeconds + SinkSeconds) { ReleasePiece(actor); strikeActors.RemoveAt(i); continue; }
                PoseActor(actor, t);
            }
            if (summonedTelegraphs.Count > 0) summonedTelegraphs.RemoveWhere(summonOver ??= id => !IsActive(game.Battle, id) && !HasActor(id));
        }
        private static bool IsActive(BattleSession battle, int id)
        {
            var active = battle.Patterns.Active;
            for (int i = 0; i < active.Count; i++) if (active[i].Id == id) return true;
            return false;
        }
        private bool HasActor(int id)
        {
            for (int i = 0; i < strikeActors.Count; i++) if (strikeActors[i].TelegraphId == id) return true;
            return false;
        }
        // Easing: out-back overshoots the end a little and settles, out-cubic starts fast and eases in, in-quart starts slow and slams.
        private static float OutBack(float x, float s = 1.7f) { x -= 1; return 1 + (s + 1) * x * x * x + s * x * x; }
        private static float OutCubic(float x) { x = 1 - x; return 1 - x * x * x; }
        /// <summary>A rigid wobble after a hit: degrees, fading out over a few tenths of a second.</summary>
        private static float Wobble(float t, float degrees) => t < 0 ? 0 : degrees * Mathf.Sin(t * 38) * Mathf.Exp(-t * 11);
        /// <summary>
        /// Rigid moves only (a chess piece does not stretch). <paramref name="t"/> is song seconds from the impact.
        /// Sweep: rises out of the board on its first cell, runs the path from the impact, holds, sinks back in.
        /// Slam: comes down from above to hover over its point, drops to land on the impact, holds, sinks into the board.
        /// </summary>
        private void PoseActor(StrikeActor actor, float t)
        {
            var strike = actor.Strike;
            Vector3 ground = BoardLocal(strike.Path[0]), position, heading = Vector3.back;
            float enter = Mathf.Clamp01((t + LeadSeconds) / EnterSeconds), lean = 0, tilt = 0;
            if (strike.Motion == StrikeMotion.Sweep)
            {
                // Pops up out of the board, a touch too far, and settles.
                float rise = -SinkDepth * (1 - OutBack(enter, 1.2f));
                var (start, firstDir) = AlongPath(strike.Path, 0);
                var forward = firstDir.normalized;
                if (t < 0)
                {
                    // Wind-up: draws back and leans back, ready to spring.
                    float wind = OutCubic(Mathf.Clamp01((t + WindUpSeconds) / WindUpSeconds));
                    position = start - forward * PullBack * wind + Vector3.up * rise; heading = firstDir; lean = -9 * wind;
                }
                else
                {
                    // Bursts off fast and eases to the end, leaning into the run, then runs a little past and comes back.
                    float run = Mathf.Clamp01(t / SweepSeconds(strike));
                    var (at, dir) = AlongPath(strike.Path, OutCubic(run));
                    float past = Mathf.Clamp01((t - SweepSeconds(strike)) / .16f);
                    position = at + dir.normalized * (Overrun * Mathf.Sin(past * Mathf.PI)); heading = dir;
                    lean = 14 * (1 - run) - 6 * Mathf.Sin(past * Mathf.PI);
                }
            }
            else
            {
                float height;
                if (t < -DropSeconds)
                {
                    // Comes down to hover, dips a little below and settles; then winds up, rising before the strike.
                    float arrive = HoverHeight + EnterDrop * (1 - OutBack(enter));
                    float wind = OutCubic(Mathf.Clamp01((t + WindUpSeconds) / (WindUpSeconds - DropSeconds)));
                    height = arrive + WindUpHeight * wind;
                }
                else if (t < 0)
                {
                    // The strike: from the top of the wind-up, gathering speed all the way down.
                    float drop = (t + DropSeconds) / DropSeconds;
                    height = (HoverHeight + WindUpHeight) * (1 - drop * drop * drop * drop);
                }
                else height = Bounce * Mathf.Sin(Mathf.Clamp01(t / .14f) * Mathf.PI); // a short jolt off the board
                position = ground + Vector3.up * height;
                tilt = Wobble(t, 6);
                // The shadow sits on the cell while the piece is up: fainter and wider the higher it is, gone once it lands.
                float lift = Mathf.Clamp01(height / (HoverHeight + EnterDrop));
                actor.Shadow.gameObject.SetActive(t < 0);
                actor.Shadow.transform.localPosition = ground + Vector3.up * .012f;
                actor.Shadow.transform.localScale = Vector3.one * Mathf.Lerp(.7f, .95f, lift);
                actor.Shadow.color = new Color(0, 0, 0, Mathf.Lerp(.75f, .35f, lift) * Mathf.Clamp01(enter * 2));
            }
            // The board view jolts once when the piece hits: hardest for a queen.
            if (t >= 0 && !actor.Struck)
            {
                actor.Struck = true;
                float power = strike.Motion == StrikeMotion.Sweep ? 2 : actor.Piece == ChessPiece.Queen ? 7 : actor.Piece == ChessPiece.King ? 5 : 3;
                if (slamAge > .05f || power > slamPower) { slamPower = power; slamAge = 0; }
            }
            float sink = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - StrikeSeconds(strike) - HoldSeconds) / SinkSeconds));
            actor.Body.localPosition = position + Vector3.down * sink * SinkDepth;
            actor.Body.localScale = Vector3.one;
            // Knights slam side-on so their profile reads; sweeping pieces face where they go; the rest face the camera.
            // Leaning and wobbling turn the piece about its base, so it never changes shape.
            Quaternion facing;
            if (actor.Piece == ChessPiece.Knight && strike.Motion == StrikeMotion.Slam) facing = Quaternion.Euler(0, 90, 0);
            else if (strike.Motion == StrikeMotion.Sweep && new Vector2(heading.x, heading.z).sqrMagnitude > 1e-6f) facing = Quaternion.LookRotation(new Vector3(heading.x, 0, heading.z));
            else facing = Quaternion.identity;
            actor.Body.localRotation = facing * Quaternion.Euler(lean, 0, tilt);
        }
        private void HideSummons()
        {
            foreach (var actor in strikeActors) ReleasePiece(actor);
            strikeActors.Clear(); summonedTelegraphs.Clear();
        }
    }
}
