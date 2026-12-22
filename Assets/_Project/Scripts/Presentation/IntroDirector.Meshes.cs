using System.Collections.Generic;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // Building blocks: easing, materials, meshes and lines.
    public sealed partial class IntroDirector
    {
        // ---------------------------------------------------------------- building blocks
        private static Vector3 Cell(string name) => new Vector3(name[0] - 'a' - 3.5f, 0, name[1] - '1' - 3.5f);
        internal static float Smooth(float s, float a, float b) => Smooth01(Mathf.Clamp01((s - a) / (b - a)));
        private static float Smooth01(float u) => u * u * (3 - 2 * u);
        private static Key Lerp(Key a, Key b, float u) => new Key(Vector3.Lerp(a.Pos, b.Pos, u), Vector3.Lerp(a.Look, b.Look, u), Mathf.Lerp(a.Fov, b.Fov, u));
        private static Matrix4x4 LerpMatrix(Matrix4x4 a, Matrix4x4 b, float u)
        {
            var m = new Matrix4x4();
            for (int i = 0; i < 16; i++) m[i] = Mathf.Lerp(a[i], b[i], u);
            return m;
        }
        private Material Flat(Color color, Texture texture = null)
        {
            var material = new Material(flatTemplate) { name = "Prologue Flat" };
            material.SetTexture("_MainTex", texture != null ? texture : Texture2D.whiteTexture);
            material.color = color; resources.Add(material);
            return material;
        }
        private Material Lit(Texture2D texture)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(shader) { name = "Prologue Marble" };
            material.SetTexture("_BaseMap", texture); material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", .15f); material.SetFloat("_Metallic", 0);
            resources.Add(material);
            return material;
        }
        private GameObject MakeMesh(Transform parent, string name, Mesh mesh, Material material)
        {
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(parent, false);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return item;
        }
        private GameObject MakeQuad(Transform parent, string name, Color color, Texture texture = null)
        {
            var mesh = new Mesh { name = name, vertices = new Vector3[4], uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            resources.Add(mesh);
            return MakeMesh(parent, name, mesh, Flat(color, texture));
        }
        private static void SetQuad(Transform quad, Vector3[] corners, Vector3 pivot)
        {
            var mesh = quad.GetComponent<MeshFilter>().sharedMesh;
            var local = new Vector3[4]; for (int i = 0; i < 4; i++) local[i] = corners[i] - pivot;
            mesh.vertices = local; mesh.RecalculateBounds(); mesh.RecalculateNormals();
            quad.localPosition = pivot;
        }
        private void Billboard(Transform quad, Vector3 at, float width, float alpha)
        {
            quad.gameObject.SetActive(alpha > .01f); if (alpha <= .01f) return;
            quad.localPosition = at;
            quad.rotation = cam.transform.rotation;
            quad.localScale = Vector3.one * width;
            var material = quad.GetComponent<MeshRenderer>().sharedMaterial;
            var c = material.color; c.a = alpha; material.color = c;
        }
        private static void SetAlpha(Material material, float alpha) { var c = material.color; c.a = alpha; material.color = c; }
        // Flat shapes lie on the board (y up). Built in the XZ plane.
        private static Mesh FlatMesh(string name, Vector3[] vertices, int[] triangles)
        {
            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            var uv = new Vector2[vertices.Length]; mesh.uv = uv;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
        /// <summary>A square (inner 0) or a square frame lying on the board, centred, sides in board units.</summary>
        private static Mesh SquareMesh(float outer, float inner)
        {
            float h = outer / 2, i = inner / 2;
            if (inner <= 0)
                return FlatMesh("Square", new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) }, new[] { 0, 1, 2, 0, 2, 3 });
            return FlatMesh("Frame", new[] {
                new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h),
                new Vector3(-i, 0, -i), new Vector3(-i, 0, i), new Vector3(i, 0, i), new Vector3(i, 0, -i) },
                new[] { 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 });
        }
        private LineRenderer MakeLine(Transform parent, string name, int points, float width)
        {
            var line = new GameObject(name, typeof(LineRenderer)).GetComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false; line.positionCount = points; line.widthMultiplier = width;
            line.numCapVertices = 2; line.sharedMaterial = Flat(Color.white);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; line.receiveShadows = false;
            line.gameObject.SetActive(false);
            return line;
        }
        private static void SetLineColor(LineRenderer line, Color c) { line.startColor = line.endColor = c; }
        /// <summary>A straight string from <paramref name="a"/> to <paramref name="b"/>, hidden when it is all but transparent.</summary>
        private static void SetSegment(LineRenderer line, Vector3 a, Vector3 b, float width, float alpha)
        {
            line.gameObject.SetActive(alpha > .01f); if (alpha <= .01f) return;
            line.SetPosition(0, a); line.SetPosition(1, b);
            line.widthMultiplier = width;
            SetLineColor(line, new Color(1, 1, 1, alpha));
        }
        /// <summary>A string from <paramref name="a"/> to <paramref name="b"/> swinging by its first two partials (see Ring).</summary>
        private static void StringCurve(Vector3[] points, Vector3 a, Vector3 b, float first, float second)
        {
            var across = Vector3.Cross((b - a).normalized, Vector3.up).normalized;
            for (int i = 0; i <= Segments; i++)
            {
                float u = i / (float)Segments, w = Mathf.Sin(Mathf.PI * u) * first + Mathf.Sin(2 * Mathf.PI * u) * second;
                points[i] = Vector3.Lerp(a, b, u) + across * w + Vector3.up * (w * .5f);
            }
        }

        // Chess pieces: the boss's own pieces (the ones he throws at the knight in battle), so the puppets of the prologue
        // are the pieces of the fight. Both sides keep their tone: the model's stone texture and normals, opaque, tinted pale
        // or dark. Smaller than in battle: the whole set stands on the board. Each side faces the other.
        private const float BossModelScale = .65f;
        private static readonly Color WhiteSide = new Color(1, .98f, .95f), BlackSide = new Color(.13f, .13f, .15f);
        private readonly Dictionary<(Material, bool), Material> sideMaterials = new Dictionary<(Material, bool), Material>();
        /// <summary>The opaque Lit material the prologue's pieces are made from (a Resources asset, so its shader variant is in every build).</summary>
        public const string SideTemplateName = "ProloguePiece";
        private static readonly string[] SideMaps = { "_BaseMap", "_MainTex", "_BumpMap" }, SideValues = { "_Smoothness", "_Metallic", "_BumpScale" },
            SidePasses = { "DepthOnly", "SHADOWCASTER", "MOTIONVECTORS" };
        private Material sideTemplate;
        private GameObject BossPrefab(string type)
        {
            var art = view.Art;
            switch (type)
            {
                case "pawn": return art.bossPawn;
                case "rook": return art.bossRook;
                case "bishop": return art.bossBishop;
                case "knight": return art.bossKnight;
                case "king": return art.bossKing;
                default: return art.bossQueen;
            }
        }
        /// <summary>
        /// The boss's piece model for a prologue piece, in its side's tone, with its height (where its string meets it) in
        /// board units; null when the model is not in the art set (the previz silhouette stands in).
        /// </summary>
        private Transform BossPieceModel(string type, bool white, Transform parent, out float height)
        {
            height = 0;
            var prefab = BossPrefab(type);
            if (prefab == null) return null;
            var item = new GameObject(type).transform; item.SetParent(parent, false);
            var model = Instantiate(prefab);
            float top = 0;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                top = Mathf.Max(top, renderer.bounds.max.y - model.transform.position.y);
                var shared = renderer.sharedMaterials;
                for (int i = 0; i < shared.Length; i++) shared[i] = SideMaterial(shared[i], white);
                renderer.sharedMaterials = shared;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            model.transform.SetParent(item, false);
            // Each side faces the other across the board (it shows on the knights).
            model.transform.localRotation = Quaternion.Euler(0, white ? WhiteYaw : WhiteYaw + 180, 0) * model.transform.localRotation;
            item.localScale = Vector3.one * BossModelScale;
            height = top * BossModelScale;
            return item;
        }
        // Yaw that turns a model to face the dark side (down the board, toward the camera end): the models face -z already
        // (the knight's muzzle), so the pale side needs none and the dark side is turned round.
        private const float WhiteYaw = 0;
        // The battle's pieces are see-through; here they are opaque stone, pale or dark.
        private Material SideMaterial(Material source, bool white)
        {
            if (source == null) return null;
            if (sideMaterials.TryGetValue((source, white), out var material)) return material;
            // The boss's materials are see-through, and a build holds only the shader variants its material assets use.
            // Turning a copy opaque by switching keywords asks for a variant no asset uses: fine in the editor, which
            // compiles it on the spot, but in a build the piece is not drawn. So the opaque piece starts from an opaque
            // material asset (Resources/ProloguePiece, which keeps that variant in the build) and takes the model's maps.
            if (sideTemplate == null) sideTemplate = Resources.Load<Material>(SideTemplateName);
            if (sideTemplate != null)
            {
                material = new Material(sideTemplate);
                foreach (string map in SideMaps) if (source.HasProperty(map) && material.HasProperty(map)) material.SetTexture(map, source.GetTexture(map));
                foreach (string value in SideValues) if (source.HasProperty(value) && material.HasProperty(value)) material.SetFloat(value, source.GetFloat(value));
                // As before: the same passes as the model's own material, so the look does not change.
                foreach (string pass in SidePasses) material.SetShaderPassEnabled(pass, source.GetShaderPassEnabled(pass));
            }
            else
            {
                material = new Material(source);
                material.SetFloat("_Surface", 0); material.SetFloat("_Blend", 0);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One); material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                material.SetFloat("_ZWrite", 1);
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                material.SetOverrideTag("RenderType", "Opaque");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            }
            material.name = source.name + (white ? " (white)" : " (black)");
            material.SetColor("_BaseColor", white ? WhiteSide : BlackSide);
            sideMaterials.Add((source, white), material); resources.Add(material);
            return material;
        }

        // Without the boss's models: the previz silhouettes, turned on a lathe, in marble (A3-A), three quarters the size (A2-C).
        private static float SilhouetteHeight(string type)
            => type == "pawn" ? .73f : type == "bishop" ? 1.17f : type == "rook" ? .93f : type == "knight" ? .98f : type == "king" ? 1.36f : 1.27f;
        private Mesh pieceBall, pieceBox;
        private Transform MakePiece(string type, Material material, Transform parent)
        {
            var item = new GameObject(type).transform; item.SetParent(parent, false);
            void Add(Mesh mesh, Vector3 at, Vector3 scale) { if (!resources.Contains(mesh)) resources.Add(mesh); var g = MakeMesh(item, type, mesh, material); g.transform.localPosition = at; g.transform.localScale = scale; g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
            if (pieceBall == null) { pieceBall = Lathe(Semicircle(1)); pieceBox = Box(); resources.Add(pieceBall); resources.Add(pieceBox); }
            Mesh ball = pieceBall;
            switch (type)
            {
                case "pawn":
                    Add(Lathe(new[] { V(0,0),V(.3f,0),V(.3f,.06f),V(.24f,.1f),V(.2f,.13f),V(.11f,.36f),V(.09f,.44f),V(.17f,.47f),V(.17f,.5f),V(0,.5f) }), Vector3.zero, Vector3.one);
                    Add(ball, new Vector3(0, .6f, 0), Vector3.one * .13f); break;
                case "bishop":
                    Add(Lathe(new[] { V(0,0),V(.32f,0),V(.32f,.07f),V(.25f,.11f),V(.2f,.16f),V(.12f,.5f),V(.1f,.62f),V(.19f,.66f),V(.19f,.7f),V(0,.7f) }), Vector3.zero, Vector3.one);
                    Add(ball, new Vector3(0, .88f, 0), new Vector3(.15f, .22f, .15f)); Add(ball, new Vector3(0, 1.12f, 0), Vector3.one * .05f); break;
                case "rook":
                    Add(Lathe(new[] { V(0,0),V(.33f,0),V(.33f,.07f),V(.27f,.12f),V(.22f,.17f),V(.2f,.6f),V(.27f,.64f),V(.27f,.82f),V(0,.82f) }), Vector3.zero, Vector3.one);
                    for (int i = 0; i < 4; i++) { float a = (i * 90 + 45) * Mathf.Deg2Rad; Add(pieceBox, new Vector3(Mathf.Cos(a) * .2f, .87f, Mathf.Sin(a) * .2f), Vector3.one * .11f); }
                    break;
                case "knight":
                    Add(Lathe(new[] { V(0,0),V(.32f,0),V(.32f,.07f),V(.25f,.11f),V(.2f,.16f),V(.14f,.5f),V(.2f,.56f),V(0,.56f) }), Vector3.zero, Vector3.one);
                    Add(pieceBox, new Vector3(0, .74f, .05f), new Vector3(.18f, .4f, .26f)); Add(pieceBox, new Vector3(0, .86f, .16f), new Vector3(.16f, .14f, .26f)); break;
                case "king":
                    Add(Lathe(new[] { V(0,0),V(.35f,0),V(.35f,.07f),V(.28f,.12f),V(.22f,.18f),V(.12f,.72f),V(.1f,.86f),V(.22f,.9f),V(.18f,.96f),V(.2f,1.08f),V(0,1.08f) }), Vector3.zero, Vector3.one);
                    Add(pieceBox, new Vector3(0, 1.2f, 0), new Vector3(.05f, .24f, .05f)); Add(pieceBox, new Vector3(0, 1.24f, 0), new Vector3(.16f, .05f, .05f)); break;
                default:
                    Add(Lathe(new[] { V(0,0),V(.35f,0),V(.35f,.07f),V(.28f,.12f),V(.22f,.18f),V(.12f,.72f),V(.1f,.86f),V(.22f,.9f),V(.18f,.96f),V(.2f,1.08f),V(0,1.08f) }), Vector3.zero, Vector3.one);
                    for (int i = 0; i < 8; i++) { float a = i * 45 * Mathf.Deg2Rad; Add(ball, new Vector3(Mathf.Cos(a) * .19f, 1.11f, Mathf.Sin(a) * .19f), Vector3.one * .045f); }
                    Add(ball, new Vector3(0, 1.2f, 0), Vector3.one * .07f); break;
            }
            item.localScale = Vector3.one * PieceScale;
            return item;
        }
        private static Vector2 V(float r, float y) => new Vector2(r, y);
        private static Vector2[] Semicircle(float r) { var p = new Vector2[13]; for (int i = 0; i <= 12; i++) { float a = -Mathf.PI / 2 + i * Mathf.PI / 12; p[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r); } return p; }
        private static Mesh Lathe(Vector2[] profile, int steps = 32)
        {
            int rows = profile.Length, cols = steps + 1;
            var v = new Vector3[rows * cols]; var uv = new Vector2[rows * cols]; var t = new List<int>();
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
            {
                float a = c * Mathf.PI * 2 / steps;
                v[r * cols + c] = new Vector3(Mathf.Cos(a) * profile[r].x, profile[r].y, Mathf.Sin(a) * profile[r].x);
                uv[r * cols + c] = new Vector2(c / (float)steps, profile[r].y);
            }
            for (int r = 0; r < rows - 1; r++) for (int c = 0; c < steps; c++)
            {
                int i = r * cols + c;
                t.Add(i); t.Add(i + cols); t.Add(i + 1); t.Add(i + 1); t.Add(i + cols); t.Add(i + cols + 1);
            }
            var mesh = new Mesh { name = "Lathe", vertices = v, uv = uv, triangles = t.ToArray() };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
        /// <summary>
        /// A surface turned about y from a profile of (radius, height) points, bottom to top, with its own normals: smooth
        /// where the profile bends by less than 40°, a hard edge where it bends more.
        /// </summary>
        private static Mesh Turned(Vector2[] profile, int steps = 32)
        {
            int segments = profile.Length - 1;
            var normals = new Vector2[segments];
            for (int k = 0; k < segments; k++)
            {
                var d = profile[k + 1] - profile[k];
                normals[k] = d.sqrMagnitude > 1e-12f ? new Vector2(d.y, -d.x).normalized : Vector2.zero;
            }
            // A segment's normal at its end next to segment j: shared with j across a gentle bend, its own at a hard edge.
            Vector2 EndNormal(int k, int j) =>
                j < 0 || j >= segments || normals[j] == Vector2.zero || Vector2.Angle(normals[k], normals[j]) >= 40 ? normals[k] : (normals[k] + normals[j]).normalized;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int k = 0; k < segments; k++)
            {
                if (normals[k] == Vector2.zero) continue;
                Vector2 p0 = profile[k], p1 = profile[k + 1], n0 = EndNormal(k, k - 1), n1 = EndNormal(k, k + 1);
                for (int c = 0; c < steps; c++)
                {
                    float a0 = c * Mathf.PI * 2 / steps, a1 = (c + 1) * Mathf.PI * 2 / steps;
                    int first = v.Count;
                    foreach (var (p, normal, a) in new[] { (p0, n0, a0), (p1, n1, a0), (p0, n0, a1), (p1, n1, a1) })
                    {
                        v.Add(new Vector3(Mathf.Cos(a) * p.x, p.y, Mathf.Sin(a) * p.x));
                        n.Add(new Vector3(Mathf.Cos(a) * normal.x, normal.y, Mathf.Sin(a) * normal.x));
                    }
                    t.Add(first); t.Add(first + 1); t.Add(first + 2); t.Add(first + 2); t.Add(first + 1); t.Add(first + 3);
                }
            }
            return BuiltMesh("Turned", v, n, t);
        }
        private static Mesh BuiltMesh(string name, List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
        /// <summary>
        /// A flat piece cut to <paramref name="outline"/> (anticlockwise in x-y seen from +z): its faces at ±z, each domed by
        /// <paramref name="dome"/>, joined by a rim rounded to <paramref name="round"/>. The tuning key's wing.
        /// </summary>
        private static Mesh Slab(Vector2[] outline, float thickness, float round, float dome, int roundSteps = 4)
        {
            int n = outline.Length;
            var outward = new Vector2[n]; var inner = new Vector2[n];
            for (int j = 0; j < n; j++)
            {
                Vector2 before = outline[(j + n - 1) % n], at = outline[j], after = outline[(j + 1) % n];
                Vector2 e0 = (at - before).normalized, e1 = (after - at).normalized;
                outward[j] = (new Vector2(e0.y, -e0.x) + new Vector2(e1.y, -e1.x)).normalized;
                inner[j] = at - outward[j] * round;
            }
            var v = new List<Vector3>(); var normals = new List<Vector3>(); var t = new List<int>();
            // The rim: a quarter round from the front face out to the edge, then one from the edge back to the back face.
            float flat = thickness / 2 - round;
            int rings = 0;
            for (int half = 0; half < 2; half++)
                for (int k = 0; k <= roundSteps; k++, rings++)
                {
                    float angle = Mathf.PI / 2 * (half + (float)k / roundSteps), centre = half == 0 ? flat : -flat;
                    float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                    for (int j = 0; j < n; j++)
                    {
                        var q = inner[j] + outward[j] * (round * sin);
                        v.Add(new Vector3(q.x, q.y, centre + round * cos));
                        normals.Add(new Vector3(outward[j].x * sin, outward[j].y * sin, cos));
                    }
                }
            for (int k = 0; k < rings - 1; k++)
                for (int j = 0; j < n; j++)
                {
                    int next = (j + 1) % n, a = k * n + j, b = (k + 1) * n + j, c = k * n + next, d = (k + 1) * n + next;
                    t.Add(a); t.Add(b); t.Add(c); t.Add(c); t.Add(b); t.Add(d);
                }
            // Each face, domed: rings drawn in towards the middle and raised, their normals leaning out.
            var middle = Vector2.zero;
            foreach (var q in inner) middle += q;
            middle /= n;
            (float scale, float lift, float lean)[] levels = { (1, 0, 0), (.7f, .55f, .22f), (.38f, .88f, .12f) };
            foreach (float side in new[] { 1f, -1f })
            {
                int first = v.Count;
                foreach (var (scale, lift, lean) in levels)
                    for (int j = 0; j < n; j++)
                    {
                        var q = middle + (inner[j] - middle) * scale;
                        v.Add(new Vector3(q.x, q.y, side * (thickness / 2 + dome * lift)));
                        normals.Add(new Vector3(outward[j].x * lean, outward[j].y * lean, side).normalized);
                    }
                int centre = v.Count;
                v.Add(new Vector3(middle.x, middle.y, side * (thickness / 2 + dome))); normals.Add(new Vector3(0, 0, side));
                for (int k = 0; k < levels.Length - 1; k++)
                    for (int j = 0; j < n; j++)
                    {
                        int next = (j + 1) % n, a = first + k * n + j, b = first + (k + 1) * n + j, c = first + k * n + next, d = first + (k + 1) * n + next;
                        if (side > 0) { t.Add(a); t.Add(c); t.Add(b); t.Add(c); t.Add(d); t.Add(b); }
                        else { t.Add(a); t.Add(b); t.Add(c); t.Add(c); t.Add(b); t.Add(d); }
                    }
                int last = first + (levels.Length - 1) * n;
                for (int j = 0; j < n; j++)
                {
                    int next = last + (j + 1) % n;
                    if (side > 0) { t.Add(last + j); t.Add(next); t.Add(centre); }
                    else { t.Add(last + j); t.Add(centre); t.Add(next); }
                }
            }
            return BuiltMesh("Slab", v, normals, t);
        }
        /// <summary>A square lying on the board (y up), centred, half a side of <paramref name="half"/>, with uv.</summary>
        private static Mesh ShadowQuad(float half)
        {
            var mesh = new Mesh { name = "Shadow",
                vertices = new[] { new Vector3(-half, 0, -half), new Vector3(-half, 0, half), new Vector3(half, 0, half), new Vector3(half, 0, -half) },
                uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
        /// <summary>A soft round shadow: opaque in the middle, fading out to the edge.</summary>
        private Texture2D SoftSpot()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Prologue Soft Spot", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = (y + .5f) / size * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = 1 - Smooth01(Mathf.Clamp01((r - .15f) / .85f));
                    pixels[y * size + x] = new Color(1, 1, 1, alpha * alpha);
                }
            texture.SetPixels(pixels); texture.Apply();
            resources.Add(texture);
            return texture;
        }
        private static Mesh Box()
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = Instantiate(probe.GetComponent<MeshFilter>().sharedMesh);
            DestroyImmediate(probe);
            return mesh;
        }
        // Marble: a pale or dark stone with soft veins, so the pieces sit with the scratched stone board.
        private Texture2D Marble(Color stone, Color vein, int seed)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Prologue Marble", wrapMode = TextureWrapMode.Repeat };
            var random = new System.Random(seed); float ox = (float)random.NextDouble() * 50, oy = (float)random.NextDouble() * 50;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, w = y / (float)size;
                float turbulence = 0, amplitude = 1, frequency = 3;
                for (int o = 0; o < 4; o++) { turbulence += amplitude * Mathf.PerlinNoise(ox + u * frequency, oy + w * frequency); amplitude *= .5f; frequency *= 2; }
                float veins = Mathf.Pow(1 - Mathf.Abs(Mathf.Sin((u * 3 + w * 1.5f + turbulence * 2.2f) * Mathf.PI)), 7);
                float speck = Mathf.PerlinNoise(ox * 2 + u * 40, oy * 2 + w * 40) * .08f;
                pixels[y * size + x] = Color.Lerp(stone, vein, veins * .8f) * (1 - speck + .04f);
            }
            texture.SetPixels(pixels); texture.Apply(true);
            resources.Add(texture);
            return texture;
        }
    }
}
