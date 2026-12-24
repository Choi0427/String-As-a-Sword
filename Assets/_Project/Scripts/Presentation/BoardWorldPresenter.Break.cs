using System.Collections.Generic;
using System.Linq;
using StringAsASword.Combat;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // The board breaking apart: cracks, chips, light, and the pose of every piece at a break stage.
    public sealed partial class BoardWorldPresenter
    {
        // The board breaks in steps: cracks after chorus 1, sunken cells and chips breaking off after chorus 2,
        // light through the centre once the king falls, and the centre bursting open when the song ends.
        private Material crackMaterial;
        private GameObject crackOverlay;
        private Vector3[] cellHome, cellTilt, cellScale, cellSpin;
        private float[] cellSink, cellChance;
        // Where a piece lies, from the outside in: untouched, tipping at the hole's edge, thrown late, thrown first.
        private const int Outer = 0, Rim = 1, Ring = 2, Centre = 3;
        private int[] cellZone;
        private readonly HashSet<Transform> borderPieces = new HashSet<Transform>();
        // Which side of the cut a border piece lies on (x, z: -1, 0 or 1). A corner piece has both.
        private readonly Dictionary<Transform, Vector2> borderSides = new Dictionary<Transform, Vector2>();
        private bool[] cellFalls;
        // Light under the centre (seen through the gaps), a glow over it, and rays across the board when it bursts.
        private Transform lightFloor, lightGlow, lightRays;
        private float lightFloorY;
        // The lowest point of the stone's playing surface in the middle; the light lies just under it.
        private float stoneLow;
        private Material glowMaterial, rayMaterial;
        public bool LightBelow => lightFloor != null && lightFloor.gameObject.activeSelf;
        private Material tileLight, tileDark;
        private float breakEased, burst, shakeAge = 1;
        // The break pose last laid out (-1: lay it out again).
        private float shownBreak = -1, shownBurst = -1;
        private static readonly int CrackId = Shader.PropertyToID("_Crack"), LightId = Shader.PropertyToID("_Light"),
            HoleId = Shader.PropertyToID("_Hole"), HoleRadiusId = Shader.PropertyToID("_HoleRadius"),
            ReachId = Shader.PropertyToID("_Reach"), LightColorId = Shader.PropertyToID("_LightColor");
        // The chart's chorus ends, read once per chart (the lookup builds strings).
        private BossChart breakChart;
        private int chorusEnd1, chorusEnd2;
        /// <summary>How many choruses have ended (0..2): the break step the board is heading to.</summary>
        public int BreakLevel { get; private set; }
        /// <summary>The break shown now: 0 intact, 1 cracked, 2 crumbling, 3 light through the centre.</summary>
        public float BreakStage { get; private set; }
        /// <summary>A value of 0 or more replaces the stage the song position gives: the ending (2..3), captures and tests.</summary>
        public float BreakOverride { get; set; } = -1;
        private void BuildBreak()
        {
            viewHome = ((RectTransform)transform).anchoredPosition;
            // A build finds the shader through the ArtSet's material; Shader.Find covers a project that has not run the setup menu.
            var shader = Shader.Find("String As a Sword/Board Crack");
            if (art.boardCrack != null) crackMaterial = new Material(art.boardCrack);
            else if (shader != null) crackMaterial = new Material(shader);
            if (crackMaterial != null)
            {
                resources.Add(crackMaterial);
                // Just above the stone, below the attack tiles (y .024).
                var mesh = new Mesh { name = "Board Cracks",
                    vertices = new[] { new Vector3(-4,.004f,-4), new Vector3(-4,.004f,4), new Vector3(4,.004f,4), new Vector3(4,.004f,-4) },
                    uv = new[] { new Vector2(0,0), new Vector2(0,1), new Vector2(1,1), new Vector2(1,0) }, triangles = new[] { 0,1,2,0,2,3 } };
                mesh.RecalculateNormals(); mesh.RecalculateBounds(); resources.Add(mesh);
                crackOverlay = new GameObject("Board Cracks", typeof(MeshFilter), typeof(MeshRenderer));
                crackOverlay.transform.SetParent(world.transform, false);
                crackOverlay.GetComponent<MeshFilter>().sharedMesh = mesh;
                crackOverlay.GetComponent<MeshRenderer>().sharedMaterial = crackMaterial;
                // The same shader in its light modes, on the same quad laid out three ways.
                Transform Sheet(string label, int mode, int queue, out Material material)
                {
                    material = new Material(crackMaterial) { name = label, renderQueue = queue }; resources.Add(material);
                    material.SetFloat("_Mode", mode);
                    var sheet = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
                    sheet.transform.SetParent(world.transform, false);
                    sheet.GetComponent<MeshFilter>().sharedMesh = mesh; sheet.GetComponent<MeshRenderer>().sharedMaterial = material;
                    sheet.SetActive(false);
                    return sheet.transform;
                }
                // Just under the stone, so it shows even through a narrow seam seen from the side.
                lightFloor = Sheet("Light Below", 3, 2985, out _); lightFloorY = stoneLow - .008f; lightFloor.localPosition = new Vector3(0, lightFloorY, 0);
                // A little smaller than the cut: its edge stays under the border pieces, whose outer edge never moves.
                lightFloor.localScale = new Vector3((FragmentHalf - .12f) / 4, 1, (FragmentHalf - .12f) / 4);
                lightRays = Sheet("Light Rays", 2, 3010, out rayMaterial); lightRays.localPosition = new Vector3(0, .03f, 0);
                // The glow faces the camera and washes over whatever is in front of it.
                lightGlow = Sheet("Light Glow", 1, 3020, out glowMaterial);
                lightGlow.localRotation = BoardCamera.transform.localRotation * Quaternion.Euler(-90, 0, 0);
                glowMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                if (boardShards != null) BuildLightBlades();
            }
            var random = new System.Random(87);
            float Next() => (float)random.NextDouble();
            cellHome = cellPieces.Select(p => p.localPosition).ToArray();
            cellScale = cellPieces.Select(p => p.localScale).ToArray();
            int count = cellHome.Length;
            cellSink = new float[count]; cellTilt = new Vector3[count];
            cellZone = new int[count]; cellFalls = new bool[count]; cellChance = new float[count]; cellSpin = new Vector3[count];
            int firstFragment = count - fragmentCount;
            for (int i = 0; i < count; i++)
            {
                // About one piece in five settles. The sink is deeper than a tilted corner rises, so nothing pokes through the tiles,
                // and shallow enough that the wall it bares stays inside the crack drawn along its edge.
                bool settles = Next() < .2f; float sink = .025f + .015f * Next(); var tilt = new Vector3(Next() * 2.4f - 1.2f, 0, Next() * 2.4f - 1.2f);
                // Fragments follow the rule the crack map is baked with, so every edge of one that settles lies in a crack.
                if (i >= firstFragment) settles = FragmentSettles(i - firstFragment);
                if (settles) { cellSink[i] = sink; cellTilt[i] = tilt; }
                float reach = Mathf.Max(Mathf.Abs(cellHome[i].x), Mathf.Abs(cellHome[i].z));
                float radius = new Vector2(cellHome[i].x, cellHome[i].z).magnitude;
                bool cut = boardShards != null;
                cellZone[i] = reach >= 3 ? Outer : radius < 1.9f ? Centre : (cut ? borderPieces.Contains(cellPieces[i]) : radius >= 2.75f) ? Rim : Ring;
                cellChance[i] = Next();
                cellSpin[i] = new Vector3(Next() - .5f, Next() - .5f, Next() - .5f).normalized;
            }
            // The four pieces nearest the centre drop out first and leave the hole.
            foreach (int i in Enumerable.Range(0, count).OrderBy(i => new Vector2(cellHome[i].x, cellHome[i].z).sqrMagnitude).Take(4)) cellFalls[i] = true;
            BuildChips();
        }
        // ---- Chips: bits of the surface that break off along the cracks at the second break and slide aside ----
        private sealed class Chip { public Transform Root, Scar; public Vector3 From, To; public Quaternion Turn; public float Delay; }
        private readonly List<Chip> chips = new List<Chip>();
        public int ChipCount => chips.Count;
        /// <summary>Chips shown now that have left the spot they broke from.</summary>
        public int ChipsMoved => chips.Count(c => c.Root.gameObject.activeSelf && (c.Root.localPosition - c.From).sqrMagnitude > .0004f);
        private struct ChipPlan
        {
            public List<Vector2> Outline; public Vector2 Centre, Destination, Low, High;
            public float Thickness, Yaw, Delay; public Vector2 Tilt;
        }
        private void BuildChips()
        {
            var plans = ChipLayout();
            var surfaces = CutChipSurfaces(plans);
            var parent = new GameObject("Board Chips").transform; parent.SetParent(world.transform, false);
            // The stone under the surface: darker than a light tile and lighter than a dark one, like the lip of a crack.
            var stone = Material(new Color(.42f, .43f, .42f));
            // The spot a chip left is a shallow pit in shadow, a shade darker than the stone.
            var pit = Material(new Color(.27f, .28f, .28f));
            for (int i = 0; i < plans.Count; i++)
            {
                var plan = plans[i]; var surface = surfaces[i];
                var origin = new Vector3(plan.Centre.x, 0, plan.Centre.y);
                var root = new GameObject($"Chip_{i}").transform; root.SetParent(parent, false); root.localPosition = origin;
                float top;
                if (surface.Parts.Count > 0)
                {
                    // The chip's face is the board's own surface, cut out where it broke off.
                    foreach (var (mesh, materials) in surface.Parts)
                    {
                        var face = new GameObject("Face", typeof(MeshFilter), typeof(MeshRenderer));
                        face.transform.SetParent(root, false);
                        face.GetComponent<MeshFilter>().sharedMesh = mesh; face.GetComponent<MeshRenderer>().sharedMaterials = materials;
                    }
                    top = surface.Low;
                    // The broken sides are bare stone, lighter than the board's dark core, so the flake's edge catches the eye.
                    AddPrism(root, "Core", plan.Outline, origin, top - .0005f, top - .002f, top - plan.Thickness, stone);
                }
                else
                {
                    // A board of plain cells: the chip is a slab of the tile it came off.
                    top = 0;
                    int x = Mathf.FloorToInt(plan.Centre.x + 4), z = Mathf.FloorToInt(plan.Centre.y + 4);
                    AddPrism(root, "Core", plan.Outline, origin, top, top, top - plan.Thickness, (x + z) % 2 == 0 ? tileDark : tileLight);
                }
                // Where it broke off, the stone underneath shows: a little smaller than the chip, just over the surface.
                float scarY = (surface.Parts.Count > 0 ? surface.High : top) + .0015f;
                var scarOutline = plan.Outline.Select(p => plan.Centre + (p - plan.Centre) * .85f).ToList();
                var scar = new GameObject($"Scar_{i}").transform; scar.SetParent(parent, false); scar.localPosition = origin;
                AddPrism(scar, "Scar", scarOutline, origin, scarY, scarY, scarY - .001f, pit);
                // It lands with most of its thickness above the surface and lies nearly flat, so no edge hangs in the air.
                var destination = new Vector3(plan.Destination.x, plan.Thickness * .65f, plan.Destination.y);
                var turn = Quaternion.Euler(0, plan.Yaw, 0) * Quaternion.Euler(plan.Tilt.x, 0, plan.Tilt.y);
                chips.Add(new Chip { Root = root, Scar = scar, From = origin, To = destination, Turn = turn, Delay = plan.Delay });
            }
        }
        private void AddPrism(Transform parent, string label, List<Vector2> outline, Vector3 origin, float wallTop, float lidTop, float bottom, Material material)
        {
            var mesh = Prism($"{label} {parent.name}", outline, origin, wallTop, lidTop, bottom); resources.Add(mesh);
            var item = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(parent, false);
            item.GetComponent<MeshFilter>().sharedMesh = mesh; item.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
        /// <summary>
        /// Where chips break off: on cracks the crack map always draws by the second break (the outlines near the impact
        /// and the seams of fragments that settle), mostly near the impact. A few large chips, many small ones.
        /// </summary>
        private static List<ChipPlan> ChipLayout()
        {
            var random = new System.Random(61);
            float Next() => (float)random.NextDouble();
            var outlines = FragmentOutlines();
            var centroids = outlines.Select(o => o.Aggregate(Vector2.zero, (sum, p) => sum + p) / o.Count).ToList();
            long Key(Vector2 p) => (long)Mathf.RoundToInt((p.x + 8) * 500) * 100000 + Mathf.RoundToInt((p.y + 8) * 500);
            var sides = new Dictionary<long, (Vector2 a, Vector2 b, List<int> fragments)>();
            for (int f = 0; f < outlines.Count; f++)
                for (int i = 0; i < outlines[f].Count; i++)
                {
                    Vector2 a = outlines[f][i], b = outlines[f][(i + 1) % outlines[f].Count], middle = (a + b) / 2;
                    if (Mathf.Max(Mathf.Abs(middle.x), Mathf.Abs(middle.y)) > FragmentHalf - .01f || (b - a).sqrMagnitude < .01f) continue;
                    long ka = Key(a), kb = Key(b), key = System.Math.Min(ka, kb) * 10000000000L + System.Math.Max(ka, kb);
                    if (!sides.TryGetValue(key, out var edge)) sides[key] = edge = (a, b, new List<int>());
                    edge.fragments.Add(f);
                }
            var candidates = new List<(Vector2 a, Vector2 b, int settling, float weight)>();
            foreach (var (a, b, fragments) in sides.Values)
            {
                var settling = fragments.Where(FragmentSettles).ToList();
                float radius = ((a + b) / 2).magnitude;
                if (settling.Count == fragments.Count || (radius >= 1.5f && settling.Count == 0)) continue;
                candidates.Add((a, b, settling.Count > 0 ? settling[0] : -1, Mathf.Exp(-radius / 1.2f) * (b - a).magnitude));
            }
            float total = candidates.Sum(c => c.weight);
            var plans = new List<ChipPlan>();
            for (int n = 0; n < 36; n++)
            {
                float pick = Next() * total; var edge = candidates[candidates.Count - 1];
                foreach (var c in candidates) { if (pick < c.weight) { edge = c; break; } pick -= c.weight; }
                Vector2 along = (edge.b - edge.a).normalized, across = new Vector2(-along.y, along.x);
                var at = Vector2.Lerp(edge.a, edge.b, .15f + .7f * Next());
                // Away from a fragment that settles: a chip on it would be left in the air.
                float side = edge.settling >= 0 ? -Mathf.Sign(Vector2.Dot(centroids[edge.settling] - at, across)) : Next() < .5f ? -1 : 1;
                float radius = .028f + .1f * Mathf.Pow(Next(), 2), stretch = Mathf.Sqrt(1 + .8f * Next());
                var centre = at + across * side * radius * .5f;
                var corners = new List<Vector2>();
                int count = 5 + random.Next(3); float turn = Next() * Mathf.PI * 2;
                for (int k = 0; k < count; k++)
                {
                    float angle = turn + (k + (Next() - .5f) * .5f) * Mathf.PI * 2 / count, reach = radius * (.75f + .25f * Next());
                    // Longer along the crack than across it: a chip splits off the edge.
                    corners.Add(centre + along * (Mathf.Cos(angle) * reach * stretch) + across * (Mathf.Sin(angle) * reach / stretch));
                }
                var outline = ConvexHull(corners);
                float lean = 3 + 4 * Next(), lean2 = Next() * Mathf.PI * 2;
                plans.Add(new ChipPlan
                {
                    Outline = outline, Centre = centre,
                    Destination = centre + across * side * (.04f + .11f * Next()) + along * ((Next() - .5f) * .06f),
                    Low = new Vector2(outline.Min(p => p.x), outline.Min(p => p.y)), High = new Vector2(outline.Max(p => p.x), outline.Max(p => p.y)),
                    // Flakes: thin for their size.
                    Thickness = Mathf.Max(.01f, radius * (.28f + .17f * Next())),
                    Yaw = (Next() - .5f) * 140, Tilt = new Vector2(Mathf.Cos(lean2), Mathf.Sin(lean2)) * lean,
                    // Near the impact first.
                    Delay = .5f * Mathf.Clamp01(centre.magnitude / 2.5f),
                });
            }
            return plans;
        }
        // Counter-clockwise seen from above, as Clip and Prism expect.
        private static List<Vector2> ConvexHull(List<Vector2> points)
        {
            var sorted = points.OrderBy(p => p.x).ThenBy(p => p.y).ToList();
            float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            var hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                foreach (var p in sorted)
                {
                    while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
                sorted.Reverse();
            }
            return hull;
        }
        private sealed class ChipSurface { public readonly List<(Mesh mesh, Material[] materials)> Parts = new List<(Mesh, Material[])>(); public float Low = float.MaxValue, High = float.MinValue; }
        /// <summary>Cuts each chip's outline out of the delivered board's playing surface, with its own UVs and materials.</summary>
        private ChipSurface[] CutChipSurfaces(List<ChipPlan> plans)
        {
            var result = plans.Select(_ => new ChipSurface()).ToArray();
            if (boardModel == null) return result;
            var polygon = new List<ShardVertex>(12); var scratch = new List<ShardVertex>(12);
            foreach (var filter in boardModel.GetComponentsInChildren<MeshFilter>(true))
            {
                var source = filter.sharedMesh; var renderer = filter.GetComponent<MeshRenderer>();
                if (source == null || !source.isReadable || renderer == null) continue;
                var toBoard = world.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var normalToBoard = toBoard.inverse.transpose;
                var positions = source.vertices; var normals = source.normals; var uvs = source.uv;
                bool hasNormals = normals.Length == positions.Length, hasUv = uvs.Length == positions.Length;
                for (int v = 0; v < positions.Length; v++)
                {
                    positions[v] = toBoard.MultiplyPoint3x4(positions[v]);
                    if (hasNormals) normals[v] = normalToBoard.MultiplyVector(normals[v]).normalized;
                }
                ShardVertex Vertex(int index) => new ShardVertex { Position = positions[index],
                    Normal = hasNormals ? normals[index] : Vector3.up, Uv = hasUv ? uvs[index] : Vector2.zero };
                var builders = new ShardBuilder[plans.Count];
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var triangles = source.GetTriangles(sub);
                    for (int t = 0; t < triangles.Length; t += 3)
                    {
                        ShardVertex a = Vertex(triangles[t]), b = Vertex(triangles[t + 1]), c = Vertex(triangles[t + 2]);
                        // The playing surface only: not the rim's sides, nor faces deep in the board that also look up.
                        if (a.Normal.y < .5f || b.Normal.y < .5f || c.Normal.y < .5f) continue;
                        if (Mathf.Min(a.Position.y, Mathf.Min(b.Position.y, c.Position.y)) < -PlateDepth) continue;
                        float minX = Mathf.Min(a.Position.x, Mathf.Min(b.Position.x, c.Position.x)), maxX = Mathf.Max(a.Position.x, Mathf.Max(b.Position.x, c.Position.x));
                        float minZ = Mathf.Min(a.Position.z, Mathf.Min(b.Position.z, c.Position.z)), maxZ = Mathf.Max(a.Position.z, Mathf.Max(b.Position.z, c.Position.z));
                        for (int p = 0; p < plans.Count; p++)
                        {
                            var plan = plans[p];
                            if (maxX < plan.Low.x || minX > plan.High.x || maxZ < plan.Low.y || minZ > plan.High.y) continue;
                            polygon.Clear(); polygon.Add(a); polygon.Add(b); polygon.Add(c);
                            var outline = plan.Outline;
                            for (int e = 0; e < outline.Count && polygon.Count >= 3; e++)
                            {
                                Vector2 from = outline[e], along = outline[(e + 1) % outline.Count] - from;
                                Clip(polygon, scratch, along.y, -along.x, along.y * from.x - along.x * from.y);
                            }
                            if (polygon.Count < 3) continue;
                            foreach (var corner in polygon) { result[p].Low = Mathf.Min(result[p].Low, corner.Position.y); result[p].High = Mathf.Max(result[p].High, corner.Position.y); }
                            (builders[p] ?? (builders[p] = new ShardBuilder(source.subMeshCount))).Add(polygon, sub, new Vector3(plan.Centre.x, 0, plan.Centre.y));
                        }
                    }
                }
                for (int p = 0; p < plans.Count; p++)
                {
                    if (builders[p] == null) continue;
                    var mesh = builders[p].Build($"Chip {p} {source.name}", hasUv); resources.Add(mesh);
                    result[p].Parts.Add((mesh, renderer.sharedMaterials));
                }
            }
            return result;
        }
        private GameObject lightBlades;
        private Material bladeMaterial;
        /// <summary>The light that stands in the cracks of the centre is shown (from the king's fall on).</summary>
        public bool LightInCracks => lightBlades != null && lightBlades.activeSelf;
        // A thin sheet of light stands on every crack between two centre fragments and leans away from the centre,
        // bright at the crack and fading upward. Together they read as light leaking out along the cracks.
        private void BuildLightBlades()
        {
            var seen = new HashSet<long>();
            var positions = new List<Vector3>(); var lifts = new List<Vector3>(); var uvs = new List<Vector2>(); var traits = new List<Vector2>();
            var triangles = new List<int>();
            var random = new System.Random(53);
            long Key(Vector2 p) => (long)Mathf.RoundToInt((p.x + 8) * 500) * 100000 + Mathf.RoundToInt((p.y + 8) * 500);
            foreach (var outline in FragmentOutlines())
                for (int i = 0; i < outline.Count; i++)
                {
                    Vector2 a = outline[i], b = outline[(i + 1) % outline.Count], middle = (a + b) / 2;
                    // Two fragments share each crack: one blade for both. None on the border of the cut, which would draw its square.
                    long ka = Key(a), kb = Key(b);
                    if (!seen.Add(System.Math.Min(ka, kb) * 10000000000L + System.Math.Max(ka, kb))) continue;
                    if (Mathf.Max(Mathf.Abs(middle.x), Mathf.Abs(middle.y)) > FragmentHalf - .01f || (b - a).sqrMagnitude < .0004f) continue;
                    float chance = (float)random.NextDouble(), distance = middle.magnitude;
                    Vector3 outward = distance > .05f ? new Vector3(middle.x, 0, middle.y) / distance : Vector3.zero;
                    // The upper edge is lifted in the shader by this much per unit of reach: up and about 30 degrees outward.
                    Vector3 lift = (Vector3.up * .87f + outward * .5f) * (.55f + .9f * chance);
                    int first = positions.Count;
                    positions.Add(new Vector3(a.x, stoneLow - .004f, a.y)); positions.Add(new Vector3(b.x, stoneLow - .004f, b.y));
                    positions.Add(positions[first]); positions.Add(positions[first + 1]);
                    lifts.Add(Vector3.zero); lifts.Add(Vector3.zero); lifts.Add(lift); lifts.Add(lift);
                    uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1));
                    // x: when it lights up, from the centre outward. y: its own strength and flicker.
                    var trait = new Vector2(Mathf.Clamp01(distance / FragmentHalf), chance);
                    for (int k = 0; k < 4; k++) traits.Add(trait);
                    triangles.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
                }
            var mesh = new Mesh { name = "Light Blades" };
            mesh.SetVertices(positions); mesh.SetNormals(lifts); mesh.SetUVs(0, uvs); mesh.SetUVs(1, traits); mesh.SetTriangles(triangles, 0);
            // The shader moves the upper edges: bounds that hold the tallest blade.
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(16, 12, 16)); resources.Add(mesh);
            bladeMaterial = new Material(crackMaterial) { name = "Light Blades", renderQueue = 3005 }; resources.Add(bladeMaterial);
            bladeMaterial.SetFloat("_Mode", 4);
            lightBlades = new GameObject("Light Blades", typeof(MeshFilter), typeof(MeshRenderer));
            lightBlades.transform.SetParent(world.transform, false);
            lightBlades.GetComponent<MeshFilter>().sharedMesh = mesh; lightBlades.GetComponent<MeshRenderer>().sharedMaterial = bladeMaterial;
            lightBlades.SetActive(false);
        }
        /// <summary>Shows a break stage at once (0..3). During play Render sets it from the song position.</summary>
        public void SetBreak(float stage)
        {
            BreakStage = Mathf.Clamp(stage, 0, 3);
            if (whiteWorld) return;
            // The pose depends only on the stage and the burst (the camera only matters while the burst runs, when it
            // changes every frame anyway), so most frames would write the same values again.
            if (BreakStage == shownBreak && burst == shownBurst) return;
            shownBreak = BreakStage; shownBurst = burst;
            float settle = Mathf.SmoothStep(0, 1, Mathf.Clamp01(BreakStage - 1));
            // 0..1 from the king's fall to the end of the song: the centre comes apart over the light below.
            float leak = Mathf.Clamp01(BreakStage - 2);
            float gap = Mathf.SmoothStep(0, 1, leak / .25f);
            if (crackMaterial != null)
            {
                crackMaterial.SetFloat(CrackId, Mathf.Clamp01(BreakStage / 2));
                crackMaterial.SetFloat(LightId, leak);
                crackMaterial.SetFloat(HoleId, burst > 0 ? 1 : gap);
                // Up to the burst only the pieces inside the border move; then the whole cut does.
                crackMaterial.SetFloat(HoleRadiusId, burst > 0 ? FragmentHalf * 1.45f : FragmentHalf - .3f);
                crackOverlay.SetActive(BreakStage > 0 || burst > 0);
                bool lit = leak > 0 || burst > 0;
                lightFloor.gameObject.SetActive(lit); lightGlow.gameObject.SetActive(lit); lightRays.gameObject.SetActive(burst > 0);
                // Pieces that sank at stage 2 are still coming back up: the light starts below the deepest of them
                // and rises with them, or it would lie over them as flat white patches.
                lightFloor.localPosition = new Vector3(0, lightFloorY - .16f * (1 - gap), 0);
                if (lightBlades != null)
                {
                    lightBlades.SetActive(lit);
                    // The blades come up from the centre outward, grow to the end of the song, jump at the burst and are lost in its light.
                    bladeMaterial.SetFloat(LightId, leak + burst);
                    bladeMaterial.SetFloat(ReachId, .25f + .75f * Mathf.SmoothStep(0, 1, leak) + 1.4f * Mathf.Clamp01(burst * 3));
                    bladeMaterial.SetColor(LightColorId, new Color(1, 1, 1, 1 - Mathf.InverseLerp(.45f, .85f, burst)));
                }
                // Until the burst the glow only marks the hole: the light belongs to the cracks.
                float glow = (.7f + 1.1f * leak + 16 * burst * burst) / 8;
                lightGlow.localScale = new Vector3(glow, 1, glow);
                glowMaterial.SetFloat(LightId, Mathf.Clamp01(.28f * leak + 1.3f * burst));
                float rays = (5 + 20 * burst) / 8;
                lightRays.localScale = new Vector3(rays, 1, rays);
                rayMaterial.SetFloat(LightId, Mathf.Clamp01(burst * 2.5f));
            }
            bool broken = settle > 0 || burst > 0;
            if (boardShards != null) { boardShards.SetActive(broken); boardModel.gameObject.SetActive(!broken); }
            Vector3 eye = BoardCamera.transform.localPosition;
            for (int i = 0; i < cellPieces.Count; i++)
            {
                // A sunken piece in the centre comes back up first: it would lie under the light.
                Vector3 home = cellHome[i], position = home + Vector3.down * (cellSink[i] * settle * (cellZone[i] != Outer ? 1 - gap : 1));
                var rotation = Quaternion.Euler(cellTilt[i] * (settle * (cellZone[i] != Outer ? 1 - gap : 1)));
                float scale = 1, chance = cellChance[i]; bool shown = true;
                var outward = new Vector3(home.x, 0, home.z); float distance = outward.magnitude;
                outward = distance > .01f ? outward / distance : Vector3.forward;
                // Tipping about this axis lifts the edge that faces the centre.
                Vector3 hinge = Vector3.Cross(outward, Vector3.up), toEye = (eye - home).normalized;
                // Every loose piece of the middle shrinks a little at once, so light shows in every seam.
                if (cellZone[i] >= Ring) scale = 1 - .05f * gap;
                if (cellZone[i] == Centre && (leak > 0 || burst > 0))
                {
                    // Pieces nearer the centre start first.
                    float order = Mathf.Clamp01(distance / 2.8f);
                    float lift = Mathf.SmoothStep(0, 1, Mathf.Clamp01((leak - order * .6f) / .4f));
                    position += Vector3.up * (lift * (.04f + .2f * (1 - order))) + outward * (.05f * lift);
                    rotation = Quaternion.AngleAxis(lift * (6 + 20 * chance) * (1 - .5f * order), (hinge + cellSpin[i] * .5f).normalized) * rotation;
                    if (cellFalls[i])
                    {
                        float fall = Mathf.Clamp01((leak - .7f) / .3f);
                        position += Vector3.down * (1.4f * fall * fall);
                        rotation = Quaternion.AngleAxis(fall * 70, cellSpin[i]) * rotation;
                        shown = burst <= 0;
                    }
                    else if (burst > 0)
                    {
                        // Thrown out of the hole and toward the camera, so the pieces grow as they come.
                        float start = order * .25f, flight = Mathf.Clamp01((burst - start) / (1 - start));
                        flight = 1 - (1 - flight) * (1 - flight);
                        position += (outward * .6f + toEye + cellSpin[i] * .25f).normalized * (flight * (4 + 5 * chance));
                        rotation = Quaternion.AngleAxis(flight * (200 + 300 * chance), cellSpin[i]) * rotation;
                        shown = burst < 1;
                    }
                }
                else if (cellZone[i] == Ring && (leak > 0 || burst > 0))
                {
                    // Around the centre the pieces only stir, then tip away from it and follow the centre out.
                    // The pieces on the border of the cut (Rim) are never pushed out: a gap along it would draw the cut's square in light.
                    float stir = Mathf.SmoothStep(0, 1, Mathf.Clamp01((leak - .5f) / .5f)), push = Mathf.SmoothStep(0, 1, Mathf.Clamp01(burst * 2));
                    position += Vector3.up * (.02f * stir + .3f * push) + outward * (.25f * push);
                    rotation = Quaternion.AngleAxis(stir * (2 + 4 * chance) + push * (18 + 30 * chance), hinge) * rotation;
                    float flight = Mathf.Clamp01((burst - .2f - .2f * chance) / .6f);
                    flight = 1 - (1 - flight) * (1 - flight);
                    position += (outward * .8f + toEye).normalized * (flight * (4 + 3 * chance));
                    rotation = Quaternion.AngleAxis(flight * 240, cellSpin[i]) * rotation;
                    shown = burst < 1;
                }
                else if (cellZone[i] == Rim && burst > 0 && borderSides.TryGetValue(cellPieces[i], out var side) && side.x * side.y == 0)
                {
                    // A border piece swings up like a flap about the border itself: its outer edge stays shut,
                    // so no light draws the square of the cut. Corner pieces and about a quarter of the rest stay flat.
                    float flap = Mathf.SmoothStep(0, 1, Mathf.Clamp01(burst * 2)) * 44 * Mathf.Clamp01((chance - .25f) / .75f);
                    var pivot = side.x != 0 ? new Vector3(side.x * FragmentHalf, home.y, home.z) : new Vector3(home.x, home.y, side.y * FragmentHalf);
                    var swing = side.x != 0 ? Quaternion.AngleAxis(-side.x * flap, Vector3.forward) : Quaternion.AngleAxis(side.y * flap, Vector3.right);
                    position = pivot + swing * (position - pivot); rotation = swing * rotation;
                }
                cellPieces[i].localPosition = position; cellPieces[i].localRotation = rotation;
                cellPieces[i].localScale = cellScale[i] * scale;
                cellPieces[i].gameObject.SetActive(shown);
            }
            // Chips break out of the cracks near the impact first, hop and slide aside. They all lie in the middle,
            // which comes apart once the king falls: there they go with it.
            float chipKeep = 1 - Mathf.Max(gap, burst > 0 ? 1 : 0);
            foreach (var chip in chips)
            {
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((settle - chip.Delay) / .35f));
                bool shown = k > 0 && chipKeep > 0;
                chip.Root.gameObject.SetActive(shown); chip.Scar.gameObject.SetActive(shown);
                if (!shown) continue;
                chip.Root.localPosition = Vector3.Lerp(chip.From, chip.To, k) + Vector3.up * (.05f * Mathf.Sin(Mathf.PI * k));
                chip.Root.localRotation = Quaternion.Slerp(Quaternion.identity, chip.Turn, k);
                chip.Root.localScale = Vector3.one * chipKeep;
            }
        }
        /// <summary>Song end: 0..1, the centre of the board is thrown out and the hole of light opens.</summary>
        public void SetBurst(float progress) { burst = Mathf.Clamp01(progress); SetBreak(BreakStage); }
        // The steps follow the boss chart's sections, the same boundaries where the boss's attacks change.
        private int BreakLevelNow()
        {
            var chart = game.Battle.Settings.Chart;
            if (chart == null) return 0;
            if (!ReferenceEquals(chart, breakChart)) { breakChart = chart; chorusEnd1 = chart.ChorusEnd(1); chorusEnd2 = chart.ChorusEnd(2); }
            int closed = game.Battle.LastClosedNote;
            return (chorusEnd1 >= 0 && closed >= chorusEnd1 ? 1 : 0) + (chorusEnd2 >= 0 && closed >= chorusEnd2 ? 1 : 0);
        }
    }
}
