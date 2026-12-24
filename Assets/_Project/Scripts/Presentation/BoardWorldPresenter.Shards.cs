using System.Collections.Generic;
using System.Linq;
using StringAsASword.Board;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // Cutting the delivered board model into cells and fragments.
    public sealed partial class BoardWorldPresenter
    {
        private void BuildShards()
        {
            var filters = boardModel.GetComponentsInChildren<MeshFilter>();
            foreach (var filter in filters)
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.GetComponent<MeshRenderer>() == null) return;
            if (filters.Length == 0) return;
            boardShards = new GameObject("Board Shards");
            boardShards.transform.SetParent(world.transform, false);
            // The outermost cells stay one shard each. The middle 6x6 is cut into angular fragments of uneven size instead.
            var cells = new Transform[64];
            for (int i = 0; i < 64; i++)
            {
                if (Central(i % 8) && Central(i / 8)) continue;
                cells[i] = new GameObject($"Shard_{i % 8}_{i / 8}").transform; cells[i].SetParent(boardShards.transform, false);
                cells[i].localPosition = CellPosition(new GridPosition(i % 8, i / 8));
            }
            var outlines = FragmentOutlines();
            var fragments = new Transform[outlines.Count];
            for (int i = 0; i < fragments.Length; i++)
            {
                Vector2 middle = Vector2.zero; foreach (var corner in outlines[i]) middle += corner;
                middle /= outlines[i].Count;
                fragments[i] = new GameObject($"Fragment_{i}").transform; fragments[i].SetParent(boardShards.transform, false);
                fragments[i].localPosition = new Vector3(middle.x, 0, middle.y);
                // Fragments on the border of the cut stay put until the burst, so the cut's square outline never shows.
                var sides = Vector2.zero;
                foreach (var corner in outlines[i])
                {
                    if (Mathf.Abs(corner.x) > FragmentHalf - .001f) sides.x = Mathf.Sign(corner.x);
                    if (Mathf.Abs(corner.y) > FragmentHalf - .001f) sides.y = Mathf.Sign(corner.y);
                }
                if (sides != Vector2.zero) { borderPieces.Add(fragments[i]); borderSides[fragments[i]] = sides; }
            }
            float bottom = 0;
            foreach (var filter in filters)
            {
                var source = filter.sharedMesh;
                var toBoard = world.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var normalToBoard = toBoard.inverse.transpose;
                var positions = source.vertices; var normals = source.normals; var uvs = source.uv;
                bool hasNormals = normals.Length == positions.Length, hasUv = uvs.Length == positions.Length;
                for (int v = 0; v < positions.Length; v++)
                {
                    positions[v] = toBoard.MultiplyPoint3x4(positions[v]); bottom = Mathf.Min(bottom, positions[v].y);
                    if (hasNormals) normals[v] = normalToBoard.MultiplyVector(normals[v]).normalized;
                }
                ShardVertex Vertex(int index) => new ShardVertex { Position = positions[index],
                    Normal = hasNormals ? normals[index] : Vector3.up, Uv = hasUv ? uvs[index] : Vector2.zero };
                var builders = new ShardBuilder[64]; var fragmentBuilders = new ShardBuilder[fragments.Length];
                var polygon = new List<ShardVertex>(12); var scratch = new List<ShardVertex>(12); var inMiddle = new List<ShardVertex>(12);
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var triangles = source.GetTriangles(sub);
                    for (int t = 0; t < triangles.Length; t += 3)
                    {
                        ShardVertex a = Vertex(triangles[t]), b = Vertex(triangles[t + 1]), c = Vertex(triangles[t + 2]);
                        int x0 = Cell(Mathf.Min(a.Position.x, Mathf.Min(b.Position.x, c.Position.x))), x1 = Cell(Mathf.Max(a.Position.x, Mathf.Max(b.Position.x, c.Position.x)));
                        int z0 = Cell(Mathf.Min(a.Position.z, Mathf.Min(b.Position.z, c.Position.z))), z1 = Cell(Mathf.Max(a.Position.z, Mathf.Max(b.Position.z, c.Position.z)));
                        // Fragments are plates: only the stone near the surface goes with them, not the underside of the board.
                        bool surface = Mathf.Max(a.Position.y, Mathf.Max(b.Position.y, c.Position.y)) > -PlateDepth;
                        if (surface && x1 >= 1 && x0 <= 6 && z1 >= 1 && z0 <= 6)
                        {
                            // The part of the triangle over the middle, shared out among the fragments.
                            inMiddle.Clear(); inMiddle.Add(a); inMiddle.Add(b); inMiddle.Add(c);
                            Clip(inMiddle, scratch, 0, -FragmentHalf, true); Clip(inMiddle, scratch, 0, FragmentHalf, false);
                            Clip(inMiddle, scratch, 2, -FragmentHalf, true); Clip(inMiddle, scratch, 2, FragmentHalf, false);
                            for (int f = 0; f < fragments.Length && inMiddle.Count >= 3; f++)
                            {
                                polygon.Clear(); polygon.AddRange(inMiddle);
                                var outline = outlines[f];
                                for (int e = 0; e < outline.Count && polygon.Count >= 3; e++)
                                {
                                    // Outline corners run counter-clockwise seen from above, so the inside is on the left of each edge.
                                    Vector2 from = outline[e], along = outline[(e + 1) % outline.Count] - from;
                                    Clip(polygon, scratch, along.y, -along.x, along.y * from.x - along.x * from.y);
                                }
                                if (polygon.Count < 3) continue;
                                foreach (var corner in polygon) if (corner.Normal.y > .5f) stoneLow = Mathf.Min(stoneLow, corner.Position.y);
                                (fragmentBuilders[f] ?? (fragmentBuilders[f] = new ShardBuilder(source.subMeshCount))).Add(polygon, sub, fragments[f].localPosition);
                            }
                        }
                        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                        {
                            if (Central(x) && Central(z)) continue;
                            polygon.Clear(); polygon.Add(a); polygon.Add(b); polygon.Add(c);
                            // The outermost cells keep everything beyond the playing field (rim, plinth).
                            if (x0 != x1 || z0 != z1)
                            {
                                if (x > 0) Clip(polygon, scratch, 0, x - 4, true);
                                if (x < 7) Clip(polygon, scratch, 0, x - 3, false);
                                if (z > 0) Clip(polygon, scratch, 2, z - 4, true);
                                if (z < 7) Clip(polygon, scratch, 2, z - 3, false);
                            }
                            if (polygon.Count < 3) continue;
                            int cell = z * 8 + x;
                            (builders[cell] ?? (builders[cell] = new ShardBuilder(source.subMeshCount))).Add(polygon, sub, cells[cell].localPosition);
                        }
                    }
                }
                var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                for (int cell = 0; cell < 64; cell++)
                {
                    if (builders[cell] == null) continue;
                    var mesh = builders[cell].Build($"Shard {cell} {source.name}", hasUv); resources.Add(mesh);
                    var part = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer));
                    part.transform.SetParent(cells[cell], false);
                    part.GetComponent<MeshFilter>().sharedMesh = mesh; part.GetComponent<MeshRenderer>().sharedMaterials = materials;
                }
                for (int f = 0; f < fragments.Length; f++)
                {
                    if (fragmentBuilders[f] == null) continue;
                    var mesh = fragmentBuilders[f].Build($"Fragment {f} {source.name}", hasUv); resources.Add(mesh);
                    var part = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer));
                    part.transform.SetParent(fragments[f], false);
                    part.GetComponent<MeshFilter>().sharedMesh = mesh; part.GetComponent<MeshRenderer>().sharedMaterials = materials;
                }
            }
            // The model is a shell: a dark core under each cell closes the cut faces once the shards drift apart.
            // Its top stays well under the stone: the carved surface dips in places and the core would show through as a black patch.
            float depth = Mathf.Max(.1f, -bottom - .13f);
            for (int cell = 0; cell < 64; cell++)
                if (cells[cell] != null) Box("Core", cells[cell], new Vector3(0, -.12f - depth / 2, 0), new Vector3(.985f, depth, .985f), edgeMaterial);
            for (int f = 0; f < fragments.Length; f++)
            {
                // A fragment is seen from the side once it lifts, so its core has walls right up to the stone.
                var mesh = Prism($"Fragment Core {f}", outlines[f], fragments[f].localPosition, stoneLow - .004f, -.12f, -PlateDepth); resources.Add(mesh);
                var core = new GameObject("Core", typeof(MeshFilter), typeof(MeshRenderer));
                core.transform.SetParent(fragments[f], false);
                core.GetComponent<MeshFilter>().sharedMesh = mesh; core.GetComponent<MeshRenderer>().sharedMaterial = edgeMaterial;
            }
            foreach (var cell in cells) if (cell != null) cellPieces.Add(cell);
            cellPieces.AddRange(fragments); fragmentCount = fragments.Length;
            boardShards.SetActive(false);
        }
        /// <summary>Half the side of the middle square that is cut into fragments (board units).</summary>
        public const float FragmentHalf = 3;
        private const float PlateDepth = .2f;
        // The fragments are the last pieces in cellPieces (none without a cut board).
        private int fragmentCount;
        /// <summary>Whether a fragment (by its index in FragmentOutlines) settles at the second break. Shared with the crack map baker.</summary>
        public static bool FragmentSettles(int fragment) => new System.Random(7919 * (fragment + 1)).NextDouble() < .2;
        private static bool Central(int index) => index >= 1 && index <= 6;
        /// <summary>
        /// Convex outlines that tile the middle 6x6 cells: small near the centre, larger toward its edge.
        /// Each is the square cut down by the bisectors between one seed point and every other.
        /// The crack map baker draws its cracks along these, so the seams of sinking fragments lie in a crack.
        /// </summary>
        public static List<List<Vector2>> FragmentOutlines()
        {
            var random = new System.Random(31);
            float Next() => (float)random.NextDouble();
            var seeds = new List<Vector2>();
            for (int attempt = 0; attempt < 4000 && seeds.Count < 48; attempt++)
            {
                float angle = Next() * Mathf.PI * 2, radius = 4.1f * Mathf.Pow(Next(), 1.3f);
                var seed = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (Mathf.Abs(seed.x) > FragmentHalf - .1f || Mathf.Abs(seed.y) > FragmentHalf - .1f) continue;
                // Seeds too close together would leave slivers.
                float room = .2f + .2f * radius;
                bool crowded = false;
                foreach (var other in seeds) if ((other - seed).sqrMagnitude < room * room) { crowded = true; break; }
                if (!crowded) seeds.Add(seed);
            }
            var outlines = new List<List<Vector2>>();
            var scratch = new List<Vector2>();
            foreach (var seed in seeds)
            {
                const float h = FragmentHalf;
                var outline = new List<Vector2> { new Vector2(-h, -h), new Vector2(h, -h), new Vector2(h, h), new Vector2(-h, h) };
                foreach (var other in seeds)
                {
                    if (other == seed || outline.Count < 3) continue;
                    Vector2 normal = other - seed, middle = (other + seed) / 2;
                    float limit = Vector2.Dot(normal, middle);
                    scratch.Clear();
                    var previous = outline[outline.Count - 1]; float previousSide = limit - Vector2.Dot(normal, previous);
                    foreach (var current in outline)
                    {
                        float side = limit - Vector2.Dot(normal, current);
                        if (side >= 0 != previousSide >= 0) scratch.Add(Vector2.Lerp(previous, current, previousSide / (previousSide - side)));
                        if (side >= 0) scratch.Add(current);
                        previous = current; previousSide = side;
                    }
                    outline.Clear(); outline.AddRange(scratch);
                }
                if (outline.Count >= 3) outlines.Add(outline);
            }
            return outlines;
        }
        /// <summary>A closed column under an outline: walls from wallTop down to bottom, a lid at lidTop, a floor at bottom.</summary>
        private static Mesh Prism(string name, List<Vector2> outline, Vector3 origin, float wallTop, float lidTop, float bottom)
        {
            var positions = new List<Vector3>(); var normals = new List<Vector3>(); var triangles = new List<int>();
            void Face(Vector3 normal, params Vector3[] corners)
            {
                int start = positions.Count;
                foreach (var corner in corners) { positions.Add(corner - origin); normals.Add(normal); }
                // Unity's front faces run clockwise; turn the fan around when it does not face along the normal.
                bool flip = Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), normal) < 0;
                for (int i = 1; i < corners.Length - 1; i++) { triangles.Add(start); triangles.Add(start + (flip ? i + 1 : i)); triangles.Add(start + (flip ? i : i + 1)); }
            }
            Vector3 At(Vector2 corner, float y) => new Vector3(corner.x, y, corner.y);
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count], along = b - a;
                Face(new Vector3(along.y, 0, -along.x).normalized, At(a, wallTop), At(b, wallTop), At(b, bottom), At(a, bottom));
            }
            Face(Vector3.up, outline.Select(corner => At(corner, lidTop)).ToArray());
            Face(Vector3.down, outline.Select(corner => At(corner, bottom)).ToArray());
            var mesh = new Mesh { name = name };
            mesh.SetVertices(positions); mesh.SetNormals(normals); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds(); return mesh;
        }
        private static int Cell(float coordinate) => Mathf.Clamp(Mathf.FloorToInt(coordinate + 4), 0, 7);
        private struct ShardVertex { public Vector3 Position, Normal; public Vector2 Uv; }
        // Keeps the side at or above (or below) the limit on one axis.
        private static void Clip(List<ShardVertex> polygon, List<ShardVertex> scratch, int axis, float limit, bool keepAbove)
        {
            float sign = keepAbove ? -1 : 1;
            Clip(polygon, scratch, axis == 0 ? sign : 0, axis == 2 ? sign : 0, sign * limit);
        }
        // Sutherland-Hodgman against one upright plane; keeps the side where nx * x + nz * z is at most the limit.
        private static void Clip(List<ShardVertex> polygon, List<ShardVertex> scratch, float nx, float nz, float limit)
        {
            if (polygon.Count == 0) return;
            scratch.Clear();
            var previous = polygon[polygon.Count - 1];
            float previousSide = limit - nx * previous.Position.x - nz * previous.Position.z;
            foreach (var current in polygon)
            {
                float side = limit - nx * current.Position.x - nz * current.Position.z;
                if (side >= 0 != previousSide >= 0)
                {
                    float t = previousSide / (previousSide - side);
                    scratch.Add(new ShardVertex { Position = Vector3.Lerp(previous.Position, current.Position, t),
                        Normal = Vector3.Lerp(previous.Normal, current.Normal, t), Uv = Vector2.Lerp(previous.Uv, current.Uv, t) });
                }
                if (side >= 0) scratch.Add(current);
                previous = current; previousSide = side;
            }
            polygon.Clear(); polygon.AddRange(scratch);
        }
        private sealed class ShardBuilder
        {
            private readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int>[] triangles;
            public ShardBuilder(int subMeshes) { triangles = new List<int>[subMeshes]; for (int i = 0; i < subMeshes; i++) triangles[i] = new List<int>(); }
            public void Add(List<ShardVertex> polygon, int subMesh, Vector3 origin)
            {
                int start = positions.Count;
                foreach (var v in polygon) { positions.Add(v.Position - origin); normals.Add(v.Normal); uvs.Add(v.Uv); }
                for (int i = 1; i < polygon.Count - 1; i++) { triangles[subMesh].Add(start); triangles[subMesh].Add(start + i); triangles[subMesh].Add(start + i + 1); }
            }
            public Mesh Build(string name, bool hasUv)
            {
                var mesh = new Mesh { name = name, subMeshCount = triangles.Length };
                if (positions.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(positions); mesh.SetNormals(normals);
                if (hasUv) mesh.SetUVs(0, uvs);
                for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i);
                if (hasUv) mesh.RecalculateTangents();
                mesh.RecalculateBounds(); return mesh;
            }
        }
    }
}
