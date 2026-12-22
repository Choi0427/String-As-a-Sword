using System.Collections.Generic;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // The pieces, the king's orders, the knight, the boss and the noise.
    public sealed partial class IntroDirector
    {
        // ---------------------------------------------------------------- pieces on the king's strings (R2-A)
        private sealed class Piece { public Transform Root; public Vector3 Home, To; public int Ply = -1; public float Height, Delay; public LineRenderer String; }
        private readonly List<Piece> pieces = new List<Piece>();
        private LineRenderer knightString;
        private void BuildPieces()
        {
            var whiteMat = Lit(whiteMarble); var blackMat = Lit(blackMarble);
            var setup = new List<(string cell, string type)>
            {
                // The full set, every piece on the king's strings, kings and knights too. g1 is the knight who will not be.
                ("a1","rook"),("b1","knight"),("c1","bishop"),("d1","queen"),("e1","king"),("f1","bishop"),("h1","rook"),
                ("a8","rook"),("b8","knight"),("c8","bishop"),("d8","queen"),("e8","king"),("f8","bishop"),("g8","knight"),("h8","rook"),
            };
            foreach (char f in "abcdefgh") { setup.Add(($"{f}2", "pawn")); setup.Add(($"{f}7", "pawn")); }
            var parent = new GameObject("Pieces").transform; parent.SetParent(root, false);
            var strings = new GameObject("Piece Strings").transform; strings.SetParent(root, false);
            foreach (var (cell, type) in setup)
            {
                bool white = cell[1] >= '7';
                var home = Cell(cell);
                var model = BossPieceModel(type, white, parent, out float height);
                var piece = new Piece
                {
                    Root = model != null ? model : MakePiece(type, white ? whiteMat : blackMat, parent), Home = home, To = home,
                    Height = model != null ? height : PieceScale * SilhouetteHeight(type),
                    // The king lifts them away one after another, in no order a player could follow.
                    Delay = Mathf.Repeat(home.x * .37f + home.z * .61f + 10, 1) * 1.6f,
                    String = MakeLine(strings, "String " + cell, 2, .012f),
                };
                for (int k = 0; k < PlyMoves.Length; k++) if (PlyMoves[k].from == cell) { piece.Ply = k; piece.To = Cell(PlyMoves[k].to); }
                piece.Root.name = (white ? "White " : "Black ") + type + " " + cell;
                pieces.Add(piece);
            }
            knightString = MakeLine(strings, "String g1 (knight)", 2, .014f);
        }
        /// <summary>Where a string meets the king, spread a little by the file it hangs over.</summary>
        private Vector3 Hand(float x) => kingHand + new Vector3(x * .12f, 0, 0);
        private void RenderPieces(float s)
        {
            // While the knight's hand and its string fill the frame, the other strings step back.
            float dim = Smooth(s, Glow, Glow + 1) * (1 - Smooth(s, TearStory + 1, TearStory + 2));
            foreach (var piece in pieces)
            {
                Vector3 p = piece.Home; float tug = 0;
                if (piece.Ply >= 0)
                {
                    // Its string draws taut half a beat before the clock; the piece is set down on the beat.
                    float land = PlyLand(piece.Ply), u = Mathf.Clamp01((s - (land - .3f)) / .3f);
                    p = Vector3.Lerp(piece.Home, piece.To, Smooth01(u)); p.y = Mathf.Sin(Mathf.PI * u) * .16f;
                    tug = Smooth(s, land - .5f, land - .3f) * (1 - Smooth(s, land, land + .5f));
                }
                // The board is the knight's now: the king takes his pieces away on their strings.
                float up = Mathf.Clamp01((s - (Withdraw + piece.Delay)) / 2.2f);
                p.y += 9 * up * up;
                piece.Root.localPosition = p;
                piece.Root.gameObject.SetActive(up < 1);
                float alpha = Mathf.Lerp(.3f, .9f, tug) * (1 - .6f * dim);
                if (up > 0) alpha = Mathf.Lerp(.3f, .7f, Smooth01(Mathf.Clamp01(up * 4))) * (1 - up);
                SetSegment(piece.String, p + Vector3.up * piece.Height, Hand(piece.Home.x), Mathf.Lerp(.012f, .022f, tug), alpha);
            }
            // The knight's own string: drawn taut with each order like the others', taut again when the king pulls the knight
            // back; it slips free on the third try.
            var knight = board.PlayerTransform.localPosition;
            Vector3 top = knight + Vector3.up * 1.05f, hand = Hand(knight.x);
            float pull = 0;
            foreach (var (from, _) in KnightOrders) pull = Mathf.Max(pull, Smooth(s, from + .1f, from + .3f) * (1 - Smooth(s, from + .5f, from + .9f)));
            foreach (float back in Backs) pull = Mathf.Max(pull, Smooth(s, back - .5f, back - .4f) * (1 - Smooth(s, back, back + .3f)));
            float free = Smooth(s, Try3, Try3 + .6f);
            float knightAlpha = Mathf.Lerp(.3f, .95f, pull) * (1 - free);
            SetSegment(knightString, Vector3.Lerp(top, hand, free * .85f), hand, Mathf.Lerp(.014f, .03f, pull), knightAlpha);
        }

        // ---------------------------------------------------------------- the king's order: the square he wants a piece on
        private Transform order;
        // Under, fill and frame, each with its share of the square's alpha.
        private (Material material, float share)[] orderParts;
        private void BuildOrder()
        {
            // A soft lit square on the board: a white frame on a dark one (so it reads on either square) round a faint fill.
            order = new GameObject("King's Order").transform; order.SetParent(root, false);
            var under = SquareMesh(.98f, .74f); var frame = SquareMesh(.9f, .82f); var fill = SquareMesh(.82f, 0);
            resources.Add(under); resources.Add(frame); resources.Add(fill);
            Material underMaterial = Flat(Color.black), fillMaterial = Flat(Color.white), frameMaterial = Flat(Color.white);
            orderParts = new[] { (underMaterial, .5f), (fillMaterial, .16f), (frameMaterial, .85f) };
            var u = MakeMesh(order, "Under", under, underMaterial);
            var f = MakeMesh(order, "Fill", fill, fillMaterial); f.transform.localPosition = Vector3.up * .002f;
            var l = MakeMesh(order, "Frame", frame, frameMaterial); l.transform.localPosition = Vector3.up * .004f;
            u.GetComponent<MeshRenderer>().sortingOrder = 2; f.GetComponent<MeshRenderer>().sortingOrder = 3; l.GetComponent<MeshRenderer>().sortingOrder = 3;
            order.gameObject.SetActive(false);
        }
        /// <summary>
        /// Every move the king orders is shown the same way: the square lights on the beat before the piece is set down on it.
        /// The knight's is h3, to its right; it goes left instead.
        /// </summary>
        private void RenderOrder(float s)
        {
            float a = 0; Vector3 at = Vector3.zero;
            for (int k = 0; k < Plies; k++)
            {
                float land = PlyLand(k), w = Smooth(s, land - 1, land - .9f) * (1 - Smooth(s, land + .05f, land + .3f));
                if (w > a) { a = w; at = Cell(PlyMoves[k].to); }
            }
            foreach (var (from, to) in KnightOrders)
            {
                float w = Smooth(s, from, from + .2f) * (1 - Smooth(s, to - .2f, to));
                if (w > a) { a = w; at = Cell("h3"); }
            }
            order.gameObject.SetActive(a > .01f); if (a <= .01f) return;
            order.localPosition = at + Vector3.up * .014f;
            foreach (var (material, share) in orderParts) SetAlpha(material, a * share);
        }

        // ---------------------------------------------------------------- the knight
        /// <summary>The knight's L to the left, g1 to e2: two squares across, then the turn of the L in the air, one square up.</summary>
        private static Vector3 LeftL(float u, float height)
        {
            Vector3 g1 = Cell("g1"), e2 = Cell("e2");
            float across = Smooth01(Mathf.Clamp01(u / .62f)), up = Smooth01(Mathf.Clamp01((u - .62f) / .38f));
            return new Vector3(Mathf.Lerp(g1.x, e2.x, across), height * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u)), Mathf.Lerp(g1.z, e2.z, up));
        }
        /// <summary>u from 0 to 1 while <paramref name="s"/> is in [a, b), else -1.</summary>
        private static float Span(float s, float a, float b) => s >= a && s < b ? (s - a) / (b - a) : -1;
        // The third try: higher and slower, caught at its top.
        private const float Try3Beats = 1.1f, Try3Height = 1.45f;
        private void RenderKnight(float s)
        {
            Vector3 g1 = Cell("g1"), e2 = Cell("e2");
            Vector3 p = g1; float yaw = 0, tilt = 0, squash = 1, u;
            const float left = -80;
            if (s < Caught)
            {
                bool home = false;
                if ((u = Span(s, Try1 - .5f, Try1)) >= 0) { p = LeftL(u, 1.0f); yaw = left * Smooth01(Mathf.Clamp01(u * 3)); squash = u < .2f ? 1.1f : 1; }
                else if ((u = Span(s, Try1, Back1 - .45f)) >= 0) { p = e2; yaw = left; squash = 1 - .12f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u * 2.5f)); }
                // Put back: hauled up by its string and set down on its square, on the beat.
                else if ((u = Span(s, Back1 - .45f, Back1)) >= 0) { p = Vector3.Lerp(e2, g1, Smooth01(u)); p.y = .7f * Mathf.Sin(Mathf.PI * u); yaw = left * (1 - u); tilt = 16 * Mathf.Sin(Mathf.PI * u); }
                else if ((u = Span(s, Try2 - .45f, Try2)) >= 0) { p = LeftL(u, 1.0f); yaw = left * Smooth01(Mathf.Clamp01(u * 3)); squash = u < .2f ? 1.1f : 1; }
                else if ((u = Span(s, Try2, Back2 - .4f)) >= 0) { p = e2; yaw = left; squash = 1 - .12f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u * 2.5f)); }
                // The second time rougher: higher, and spun.
                else if ((u = Span(s, Back2 - .4f, Back2)) >= 0) { p = Vector3.Lerp(e2, g1, Smooth01(u)); p.y = 1.0f * Mathf.Sin(Mathf.PI * u); yaw = left * (1 - u) + 40 * Mathf.Sin(Mathf.PI * u); tilt = 24 * Mathf.Sin(Mathf.PI * u); }
                else if ((u = Span(s, Try3, Caught)) >= 0) { p = LeftL(u * (Caught - Try3) / Try3Beats, Try3Height); yaw = left * Smooth01(Mathf.Clamp01(u * 2)); squash = u < .15f ? 1.12f : 1; tilt = -10 * u; }
                else home = true;
                // On its square between tries, the king's order lit to its right: it gathers itself to go left.
                if (home)
                    foreach (float next in TryGathers)
                        if (s < next) squash = Mathf.Min(squash, 1 - .1f * Smooth(s, next - .2f, next));
            }
            else if (s < Pinned)
            {
                // Caught by the legs at the top of the jump: a jolt, then dragged down to its square and set down hard on the beat.
                var from = LeftL((Caught - Try3) / Try3Beats, Try3Height);
                u = Mathf.Clamp01((s - Caught - .15f) / (Pinned - Caught - .15f));
                p = Vector3.Lerp(from, g1, u * u * u);
                p.y = Mathf.Lerp(from.y, 0, u * u);
                if (s < Caught + .15f) p.y += .12f * Mathf.Sin(Mathf.PI * (s - Caught) / .15f);
                yaw = Mathf.Lerp(left, 0, u); tilt = 18 * (1 - u);
            }
            else if (s < TearStory)
            {
                // Pinned low: pressed down to the board, crouched, until it takes the lit string in its hand.
                squash = Mathf.Min(1 - .22f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((s - Pinned) / .45f)), Mathf.Lerp(1, .86f, Smooth(s, Pinned + .2f, Pinned + .6f)));
                // Yanked down once more as the keys strike the board and the strings go taut.
                if (s >= KeySlam && s < KeySlam + .35f) squash -= .07f * Mathf.Sin(Mathf.PI * (s - KeySlam) / .35f);
                foreach (float t in Struggles)
                {
                    u = (s - t) / .8f;
                    if (u > 0 && u < 1) { p.y += Mathf.Sin(Mathf.PI * u) * .12f; tilt = Mathf.Sin(u * Mathf.PI * 3) * 8; }
                }
                // Rising a little as it grips the lit string; the tremble repeats with the waiting bar (6 a beat).
                if (s >= Glow) { tilt = -6 * Smooth(s, Glow, Glow + 1) + Mathf.Sin(s * Mathf.PI * 12) * .8f; squash = Mathf.Lerp(.86f, .94f, Smooth(s, Glow, Glow + 1.5f)); }
            }
            else if (s < Face)
            {
                u = Mathf.Clamp01((s - TearStory) / .4f);
                tilt = Mathf.Lerp(-6, 0, Smooth(s, TearStory + .4f, TearStory + 1.4f)) + (u < 1 ? 10 * Mathf.Sin(Mathf.PI * u) : 0);
                squash = Mathf.Lerp(.94f, 1, Smooth(s, TearStory, TearStory + .6f));
            }
            // The noise catches the knight for a moment on each off-beat move (the noise's crackle, 18.5 and 20.5).
            float width = 1;
            foreach (float t in NoiseHits)
            {
                u = (s - t) / NoiseGlitchBeats;
                if (u < 0 || u >= 1) continue;
                float strength = 1 - u, step = Mathf.Floor(s * 24);
                p.x += .06f * strength * Hash(step, 1);
                width *= 1 + .25f * strength * Hash(step, 2);
            }
            var knight = board.PlayerTransform;
            knight.localPosition = p;
            knight.localRotation = Quaternion.Euler(0, yaw, tilt);
            knight.localScale = new Vector3(width, squash, 1);
        }
        // When the noise catches the knight, and for how long.
        private static readonly float[] NoiseHits = { Try2, Try3 };
        private const float NoiseGlitchBeats = .35f;
        /// <summary>A steady pseudo-random value in [-1, 1] for a step and a channel (the picture stays a function of the beat).</summary>
        private static float Hash(float step, float channel)
        {
            float h = Mathf.Sin(step * 12.9898f + channel * 78.233f) * 43758.5453f;
            return (h - Mathf.Floor(h)) * 2 - 1;
        }

        // ---------------------------------------------------------------- the boss and the crown
        private Transform bossQuad, crownQuad;
        private Vector3 bossHome, crownHome, pixelUp;
        private void BuildBossAndCrown()
        {
            var parent = new GameObject("King").transform; parent.SetParent(root, false);
            if (view.BossPortrait != null)
            {
                var sprite = view.Art.bossImage;
                bossQuad = MakeQuad(parent, "King Picture", Color.white, sprite != null ? sprite.texture : null).transform;
            }
            if (view.BossCrown != null && view.Art.crown != null)
                crownQuad = MakeQuad(parent, "Crown Picture", Color.white, view.Art.crown.texture).transform;
        }
        /// <summary>
        /// Stands the king and crown in the world where the battle draws them: each UI rect's corners are cast from the
        /// battle camera onto a plane facing it, behind the board, so the battle camera sees them exactly where the canvas has them.
        /// </summary>
        private void PlaceBossAndCrown()
        {
            if (bossQuad == null) { crownAt = new Vector3(0, 6, 7); bossMid = new Vector3(0, 3, 7); kingHand = Vector3.Lerp(bossMid, crownAt, .2f); return; }
            var saved = (cam.transform.localPosition, cam.transform.localRotation);
            cam.transform.localPosition = battlePos; cam.transform.localRotation = battleRot; cam.projectionMatrix = BattleProjection();
            var forward = world.TransformDirection(battleRot * Vector3.forward);
            var plane = new Plane(-forward, world.TransformPoint(new Vector3(0, 0, BossDepth)));
            Vector3[] Project(RectTransform rect)
            {
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                var points = new Vector3[4];
                for (int i = 0; i < 4; i++)
                {
                    var ray = cam.ScreenPointToRay(corners[i]);
                    plane.Raycast(ray, out float d);
                    points[i] = world.InverseTransformPoint(ray.GetPoint(d));
                }
                return points;
            }
            var bossRect = (RectTransform)view.BossPortrait.transform;
            var boss = Project(bossRect);
            // Pivot at the feet, like the portrait, so the breathing can be copied as a plain offset.
            bossHome = (boss[0] + boss[3]) * .5f;
            SetQuad(bossQuad, boss, bossHome);
            pixelUp = (boss[1] - boss[0]) / Mathf.Max(1, bossRect.rect.height);
            bossMid = (boss[0] + boss[2]) * .5f;
            if (crownQuad != null)
            {
                var crown = Project((RectTransform)view.BossCrown.transform);
                crownHome = (crown[0] + crown[2]) * .5f;
                SetQuad(crownQuad, crown, crownHome);
                crownAt = crownHome;
            }
            else crownAt = (boss[1] + boss[2]) * .5f;
            // The strings all meet a little above the middle of the king, a little in front of him.
            kingHand = Vector3.Lerp(bossMid, crownAt, .2f) + new Vector3(0, 0, -.4f);
            cam.transform.localPosition = saved.Item1; cam.transform.localRotation = saved.Item2;
        }
        private void RenderBoss(float s)
        {
            if (bossQuad == null) return;
            // The same breathing as the portrait (5 px at 1.3 rad/s), so the handover does not jump.
            var breath = pixelUp * (5 * Mathf.Sin(Time.unscaledTime * 1.3f));
            bossQuad.localPosition = bossHome + breath;
            if (crownQuad != null)
            {
                crownQuad.localPosition = crownHome + breath;
                // The crown swells with every pull of a string.
                crownQuad.localScale = Vector3.one * (1 + .035f * OrderPulse(s));
            }
        }
        private static float OrderPulse(float s)
        {
            float v = 0;
            for (int k = 0; k < Plies; k++) { float t = PlyLand(k) - 1; if (s >= t) v = Mathf.Max(v, Mathf.Exp(-(s - t) * 4)); }
            foreach (var (from, _) in KnightOrders) if (s >= from) v = Mathf.Max(v, Mathf.Exp(-(s - from) * 4));
            foreach (float t in OrderEchoes) if (s >= t) v = Mathf.Max(v, Mathf.Exp(-(s - t) * 4));
            return v;
        }

        // ---------------------------------------------------------------- noise (R4-A)
        private readonly Transform[] fragments = new Transform[ScatterFalloff.Length];
        // Where the discarded noise settles in the face shot: between the knight and the king, the first (g3) where the
        // tutorial's noise lesson puts its own.
        private static readonly string[] FragmentCells = { "g3", "d4", "f5", "b6", "e7" };
        /// <summary>
        /// When a discarded piece of noise appears in the face shot, with its sound: every half beat from the off beat after
        /// the cut (48.5-50.5). Before, the noise lived only between the beats; on the board the king has left, two of them
        /// come down on his beat.
        /// </summary>
        private static float FragmentStart(int i) => Face + .5f + .5f * i;
        private void BuildNoise()
        {
            var parent = new GameObject("Noise").transform; parent.SetParent(root, false);
            Texture texture = view.Art.noiseSprite != null ? view.Art.noiseSprite.texture : null;
            for (int i = 0; i < fragments.Length; i++) fragments[i] = MakeNoise(parent, texture);
        }
        private Transform MakeNoise(Transform parent, Texture texture)
        {
            var quad = MakeQuad(parent, "Noise", Color.white, texture).transform;
            float aspect = texture != null ? (float)texture.width / texture.height : 2;
            SetQuad(quad, new[] { new Vector3(-.5f, -.5f / aspect), new Vector3(-.5f, .5f / aspect), new Vector3(.5f, .5f / aspect), new Vector3(.5f, -.5f / aspect) }, Vector3.zero);
            return quad;
        }
        private void RenderNoise(float s)
        {
            // The discarded pieces of it come down out of the dark and settle on the board; at the handover they sink into it.
            float sink = Smooth(s, Handover, Handover + 1.4f);
            for (int i = 0; i < fragments.Length; i++)
            {
                float start = FragmentStart(i), u = Mathf.Clamp01((s - start) / 2.4f);
                if (s < start) { Billboard(fragments[i], Vector3.zero, 1, 0); continue; }
                var cell = Cell(FragmentCells[i]);
                var from = cell + new Vector3(1.2f - .5f * i, 4.2f, .6f);
                var p = Vector3.Lerp(from, cell + Vector3.up * .45f, 1 - (1 - u) * (1 - u));
                p.x += Mathf.Sin(s * 2.1f + i) * .15f * (1 - u);
                p.y += .06f * Mathf.Sin(s * 2.2f + i) - .5f * sink;
                Billboard(fragments[i], p, .75f, Smooth(s, start, start + .5f) * (1 - sink));
            }
        }
    }
}
