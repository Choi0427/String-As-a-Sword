using System.Collections.Generic;
using StringAsASword.Board;
using StringAsASword.Combat;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // Attack marks on the cells and the countdown numbers on them.
    public sealed partial class BoardWorldPresenter
    {
        private void BuildTelegraphs()
        {
            var dark = Material(new Color(.045f, .055f, .065f));
            var white = Material(new Color(.97f, .97f, .94f));
            var materials = new[] { dark, white };
            Mesh quad = null;
            for (int kind = 0; kind < warnings.Length; kind++)
            {
                bool strong = kind == StrongTile;
                // Delivered tiles are one quad drawn by the Telegraph Tile shader. Without them: a bare frame, hatched when strong.
                var delivered = strong ? art.strongMark : art.normalMark;
                Mesh warning; Material[] marks;
                if (delivered != null) { warning = quad ?? (quad = MarkQuad()); marks = new[] { delivered }; }
                else { warning = TelegraphMesh(strong); resources.Add(warning); marks = materials; }
                for (int i = 0; i < 64; i++) warnings[kind][i] = TelegraphCell(strong ? "StrongWarning" : "NormalWarning", i, warning, marks);
            }
            // No mark at the moment of impact: the summoned chess pieces show the hit (decided 2026-11-28).
        }
        // A mark covers its whole cell, edge to edge, like a tile of the board.
        private const float MarkHalf = .5f;
        // The delivered board model's playing surface sits at y ≈ -0.033 (measured on ChessBoard.fbx through its Fit
        // transform), not at 0 like the fallback tiles. Marks drawn at their fallback height would float ~0.055 above
        // it, and the tilted camera would show them shifted off their cell. They are lowered onto the stone instead,
        // the lowest layer (underlay, y .015) just clear of its highest points (about -0.032).
        private const float ModelMarkDrop = -.044f;
        private float MarkDrop => art.boardPrefab != null ? ModelMarkDrop : 0;
        /// <summary>The highest render queue among the attack marks; what is drawn on a mark goes right after it.</summary>
        public int MarkQueue
        {
            get
            {
                int queue = 2000;
                foreach (var kind in warnings) foreach (var mark in kind)
                    if (mark != null) foreach (var material in mark.GetComponent<MeshRenderer>().sharedMaterials)
                        if (material != null) queue = Mathf.Max(queue, material.renderQueue);
                return queue;
            }
        }
        // Just above the marks (y .024), still well under the knight's base.
        private const float CountdownHeight = .03f;
        /// <summary>
        /// The countdown number for one cell, lying flat on its attack mark in the board world, so whatever stands in front
        /// of the cell (the knight, a summoned piece) covers it. It is sized and placed per cell so that on screen it reads
        /// like a flat label of <paramref name="fontSize"/> board-view units: centred halfway between the cell's projected
        /// near and far edges, less <paramref name="drop"/>, and stretched along the board's depth to undo the tilt.
        /// </summary>
        public TMPro.TMP_Text BuildCountdownLabel(int index, TMPro.TMP_FontAsset font, Material material, float fontSize, float drop, Vector2 viewSize)
            => BuildFlatLabel($"Countdown_{index % 8}_{index / 8}", CellRect(index % 8, index / 8), font, material, fontSize, drop, viewSize, new Vector2(10, 5));
        private TMPro.TMP_Text BuildFlatLabel(string name, Rect square, TMPro.TMP_FontAsset font, Material material, float fontSize, float drop, Vector2 viewSize, Vector2 boxSize)
        {
            var label = new GameObject(name).AddComponent<TMPro.TextMeshPro>();
            label.transform.SetParent(world.transform, false);
            label.font = font; label.fontSharedMaterial = material;
            label.fontSize = fontSize; label.color = Color.black; label.fontStyle = TMPro.FontStyles.Bold;
            label.alignment = TMPro.TextAlignmentOptions.MidlineGeoAligned; label.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = boxSize;
            float height = MarkDrop + CountdownHeight, cx = square.center.x;
            Vector2 At(float px, float pz) => ProjectToBoard(new Vector3(px, height, pz), viewSize);
            float nearY = At(cx, square.yMin).y, farY = At(cx, square.yMax).y, target = (nearY + farY) * .5f - drop;
            // The depth on the board that projects to the target (screen height rises with depth).
            float low = square.yMin, high = square.yMax;
            for (int step = 0; step < 24; step++) { float mid = (low + high) * .5f; if (At(cx, mid).y < target) low = mid; else high = mid; }
            float z = (low + high) * .5f;
            // Board-view units per board unit at that spot, across and in depth.
            float across = At(cx + .5f, z).x - At(cx - .5f, z).x;
            float deep = (At(cx, z + .05f).y - At(cx, z - .05f).y) / .1f;
            label.transform.localPosition = new Vector3(cx, height, z);
            // Face up, text's up pointing away from the camera. A 3D TextMeshPro draws fontSize at 0.1 units per point,
            // a board-view label at 1: scaling by 10 / units-per-board-unit gives the same size on screen.
            label.transform.localRotation = Quaternion.Euler(90, 0, 0);
            label.transform.localScale = new Vector3(10 / Mathf.Max(1, across), 10 / Mathf.Max(1, deep), 1);
            label.gameObject.SetActive(false);
            return label;
        }
        private Mesh MarkQuad()
        {
            const float h = MarkHalf;
            var mesh = new Mesh { name = "Telegraph Mark",
                vertices = new[] { new Vector3(-h,.024f,-h), new Vector3(-h,.024f,h), new Vector3(h,.024f,h), new Vector3(h,.024f,-h) },
                uv = new[] { new Vector2(0,0), new Vector2(0,1), new Vector2(1,1), new Vector2(1,0) }, triangles = new[] { 0,1,2,0,2,3 } };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); resources.Add(mesh); return mesh;
        }
        private GameObject TelegraphCell(string name, int index, Mesh mesh, Material[] materials)
        {
            var item = new GameObject($"{name}_{index % 8}_{index / 8}", typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(world.transform, false);
            // Stretched over the cell's own painted square, so every mark meets the square's edges.
            var square = CellRect(index % 8, index / 8);
            item.transform.localPosition = new Vector3(square.center.x, MarkDrop, square.center.y);
            item.transform.localScale = new Vector3(square.width, 1, square.height);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            item.GetComponent<MeshRenderer>().sharedMaterials = materials;
            item.SetActive(false); return item;
        }
        private void RenderTelegraphs()
        {
            var battle = game.Battle;
            bool noteClosed = battle.LastClosedNote != lastClosedNote;
            if (noteClosed)
            {
                lastClosedNote = battle.LastClosedNote; impactCells = 0;
                var lastFired = battle.Patterns.LastFired;
                for (int i = 0; i < lastFired.Count; i++) impactCells |= lastFired[i].Cells;
                // A lock-on shape just stopped following: a small jolt (a real impact is 2-7) so the player knows it is fixed.
                if (TelegraphHud.LockedAt(battle.Patterns.Active, battle.LastClosedNote))
                {
                    ArtCue.Trigger(king, "Telegraph");
                    if (slamAge > .05f) { slamPower = 1.5f; slamAge = 0; }
                }
                if (impactCells != 0)
                {
                    ArtCue.Trigger(king, "Attack");
                    if (art.bossFireVfx != null)
                        for (int i = 0; i < 64; i++)
                            if ((impactCells & (1UL << i)) != 0) ArtCue.Spawn(art.bossFireVfx, world.transform, CellPosition(new GridPosition(i % 8, i / 8)));
                }
            }
            RenderSummons(battle);
            bool published = false;
            var active = battle.Patterns.Active;
            for (int i = 0; i < active.Count; i++)
                if (active[i].Id > lastTelegraphId) { lastTelegraphId = active[i].Id; published = true; }
            if (published) ArtCue.Trigger(king, "Telegraph");
            TelegraphHud.MapCells(active, battle.LastClosedNote, cellCounts, cellSoonest, cellResponses);
            // A cell shows its mark whenever an attack is still coming at it, even in the moment another one just landed
            // there. (Cells used to blank for 0.3 s after an impact, from when an impact cross was drawn; with hits on the
            // same cell less than ~0.3 s apart, the next attack's mark then never showed while its number did.)
            // Cells only a still-following lock-on covers blink: they are not final yet.
            ulong following = TelegraphHud.FollowingOnly(active);
            bool blinkOff = Mathf.Repeat(Time.unscaledTime * 3f, 1f) > .6f;
            // A lock-on is always the plain tile, cannot-guard centre included: it only blinks, then stands still.
            ulong lockOn = TelegraphHud.LockOnOnly(active);
            for (int i = 0; i < 64; i++)
            {
                bool warning = cellCounts[i] > 0 && !(blinkOff && (following & (1UL << i)) != 0);
                int tile = cellResponses[i] == AttackResponse.DodgeOnly && (lockOn & (1UL << i)) == 0 ? StrongTile : NormalTile;
                for (int kind = 0; kind < warnings.Length; kind++)
                    warnings[kind][i].SetActive(warning && kind == tile);
            }
            // The knight's pedestal covers its own cell's mark, so a move-away attack on that cell shows as an orange outline.
            // Any other time the cell has no outline (the plain mint one is gone).
            var position = game.Session.Position;
            int cell = position.Y * 8 + position.X;
            ShowOutline(cellCounts[cell] > 0 && cellResponses[cell] == AttackResponse.DodgeOnly && (lockOn & (1UL << cell)) == 0);
        }
        /// <summary>Turns the cell outline's edges on or off. The prologue's SetActive on <see cref="CellOutline"/> still applies on top.</summary>
        private void ShowOutline(bool show)
        {
            if (outlineShown == show) return;
            outlineShown = show;
            foreach (var edge in outlineEdges) if (edge != null) edge.enabled = show;
        }
        // The fallback marks: a dark underlay and a frame, plus diagonal hatching when striped (strong).
        private static Mesh TelegraphMesh(bool striped)
        {
            var vertices = new List<Vector3>();
            var underlay = new List<int>(); var markings = new List<int>();
            void Quad(float x1, float z1, float x2, float z2, float height, List<int> triangles)
            {
                int start = vertices.Count;
                vertices.Add(new Vector3(x1, height, z1)); vertices.Add(new Vector3(x1, height, z2));
                vertices.Add(new Vector3(x2, height, z2)); vertices.Add(new Vector3(x2, height, z1));
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            // Whole cell: underlay to the cell's edge, frame just inside it, stripes inside the frame.
            const float edge = MarkHalf, frame = MarkHalf - .012f, inner = MarkHalf - .024f;
            void Stripe(float intercept, float slope, float width)
            {
                float low = Mathf.Max(-inner, slope > 0 ? -inner - intercept : intercept - inner);
                float high = Mathf.Min(inner, slope > 0 ? inner - intercept : intercept + inner);
                if (high <= low) return;
                int start = vertices.Count;
                vertices.Add(new Vector3(low, .023f, slope * low + intercept));
                vertices.Add(new Vector3(low, .023f, Mathf.Min(inner, slope * low + intercept + width)));
                vertices.Add(new Vector3(high, .023f, Mathf.Min(inner, slope * high + intercept + width)));
                vertices.Add(new Vector3(high, .023f, slope * high + intercept));
                markings.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            Quad(-edge, -edge, edge, edge, .015f, underlay);
            foreach (float side in new[] { -frame, frame })
            {
                Quad(-edge, side - .012f, edge, side + .012f, .024f, markings);
                Quad(side - .012f, -edge, side + .012f, edge, .024f, markings);
            }
            if (striped) for (int stripe = -3; stripe <= 3; stripe++) Stripe(stripe * .24f, 1, .035f);
            var mesh = new Mesh { name = striped ? "Warning Hatching" : "Warning Frame", subMeshCount = 2 };
            mesh.SetVertices(vertices); mesh.SetTriangles(underlay, 0); mesh.SetTriangles(markings, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
    }
}
