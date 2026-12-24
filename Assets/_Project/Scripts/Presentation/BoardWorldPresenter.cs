using System.Collections.Generic;
using StringAsASword.Board;
using StringAsASword.Combat;
using StringAsASword.Core;
using StringAsASword.Player;
using UnityEngine;

namespace StringAsASword.Presentation
{
    /// <summary>Replaceable 3D presentation. All cell, pickup and combat rules live in the domain.</summary>
    public sealed partial class BoardWorldPresenter : MonoBehaviour
    {
        private PrototypeGame game;
        private GameObject world;
        private Transform player, knightBody, selection, sword;
        private Renderer[] knightRenderers; // the knight's own (not the sword swing or the glow quad)
        // How white the knight turns at the start of a guard (1 = solid white); it fades back over the guard's .34 s.
        private const float GuardWhite = .5f;
        private KnightGlow knightGlow;
        private SpriteRenderer slashRenderer;
        private Transform[] pickups;
        private Renderer[][] pickupRenderers;
        // [pickup][renderer] material arrays, so a delivered prefab keeps its own materials while active.
        private Material[][][] pickupActive, pickupDormant;
        private bool lastNoiseDormant;
        private ArtSet art;
        private GameObject king;
        private int lastTelegraphId = -1, lastCollected;
        private readonly List<Object> resources = new List<Object>();
        private Mesh box;
        private Material edgeMaterial;
        private Material materialTemplate;
        private Renderer[] outlineEdges = new Renderer[0];
        private bool outlineShown = true;
        // Two tile kinds: normal (guard or leave; the full-board guard attack looks the same) and strong (a guard does not
        // protect: AttackResponse.DodgeOnly).
        private const int NormalTile = 0, StrongTile = 1;
        private readonly GameObject[][] warnings = { new GameObject[64], new GameObject[64] };
        private Transform attackRowGuide;
        /// <summary>
        /// The finishing strikes are called (FinaleDirector): the far row, where attacks reach from, is framed in white. It
        /// blinks with the beat until the knight stands on it, then stays lit.
        /// </summary>
        public bool AttackRowGuide { get; set; }
        private int lastClosedNote = -1;
        private ulong impactCells;
        private readonly int[] cellCounts = new int[64], cellSoonest = new int[64];
        private readonly AttackResponse[] cellResponses = new AttackResponse[64];
        private Vector3 moveFrom, moveTarget;
        private float moveAge = 1, attackAge = 1, guardAge = 1;
        private int guardNote = -1;
        private int lastSession = -1;
        private readonly List<Transform> cellPieces = new List<Transform>();
        // A delivered board model is cut into one shard per cell at load, so the board can break apart.
        private Transform boardModel;
        private GameObject boardShards;
        public bool BoardShatters => boardShards != null;
        private Canvas canvas;
        private Vector2 viewHome;
        private bool whiteWorld;
        private readonly List<GameObject> hiddenForWhite = new List<GameObject>();
        private Transform endingNoise;
        /// <summary>Ending: the knight is placed by the caller instead of following the grid.</summary>
        public bool FreeRoam { get; set; }
        public Camera BoardCamera { get; private set; }
        public RenderTexture Texture { get; private set; }
        public Transform PlayerTransform => player;
        /// <summary>
        /// The outline of the knight's cell. It only shows (orange) while a move-away attack is aimed at that cell; there is no
        /// plain mint outline. The prologue hides it until it hands over to the battle.
        /// </summary>
        public Transform CellOutline => selection;
        /// <summary>The root every board object hangs under (cells are its local space).</summary>
        public Transform WorldRoot => world.transform;
        public int TileCount { get; private set; }
        /// <summary>Board camera angle above the board; upright silhouettes tilt by it to face the camera.</summary>
        public float Elevation { get; private set; }
        private Color clearColor;
        // Noise always draws on top: its floating picture lives on its own layer, which the board camera skips. A second
        // camera at the same view draws only that layer, with no depth from the board, into its own texture, and that
        // texture is shown over the whole battle HUD (BuildNoiseOverlay). So no piece, mark, number or string covers it.
        private const int NoiseLayer = 30;
        private Camera noiseCamera;
        private RenderTexture noiseTexture;
        /// <summary>The noise layer's own view (same size and camera as <see cref="Texture"/>), to lay over any copy of the board view.</summary>
        public RenderTexture NoiseTexture => noiseTexture;
        private UnityEngine.UI.RawImage boardOutput, noiseOverlay;

        public void Initialize(PrototypeGame owner, UnityEngine.UI.RawImage output, Material template, ArtSet artSet)
        {
            if (template == null || template.shader == null)
                throw new System.InvalidOperationException("Assign the board material to PrototypeView before building. Use String As a Sword > Prepare Windows Build.");
            materialTemplate = template;
            game = owner; art = artSet;
            world = new GameObject("Board World");
            // A separate render target keeps the board projection independent of HUD/screen aspect ratio.
            world.transform.position = new Vector3(1000, 0, 1000);
            Texture = new RenderTexture(960, 880, 24) { name = "Board View", antiAliasing = 4 };
            Texture.Create(); output.texture = Texture; resources.Add(Texture);
            BoardCamera = new GameObject("Board Camera", typeof(Camera)).GetComponent<Camera>();
            BoardCamera.transform.SetParent(world.transform, false);
            Elevation = art.cameraElevation > 0 ? art.cameraElevation : game.Stage.CameraElevation;
            float size = art.cameraSize > 0 ? art.cameraSize : 4.6f;
            // A perspective camera stands back far enough that the same half-height fits at the board centre.
            bool perspective = art.cameraFieldOfView > 0;
            float distance = perspective ? size / Mathf.Tan(art.cameraFieldOfView * .5f * Mathf.Deg2Rad) : 14;
            BoardCamera.transform.localRotation = Quaternion.Euler(Elevation, 0, 0);
            BoardCamera.transform.localPosition = -(BoardCamera.transform.localRotation * Vector3.forward) * distance
                + BoardCamera.transform.localRotation * Vector3.up * art.cameraLift;
            BoardCamera.orthographic = !perspective; BoardCamera.orthographicSize = size;
            if (perspective) BoardCamera.fieldOfView = art.cameraFieldOfView;
            BoardCamera.nearClipPlane = .1f; BoardCamera.farClipPlane = distance + 16;
            cameraHome = BoardCamera.transform.localPosition;
            BoardCamera.clearFlags = CameraClearFlags.SolidColor;
            // With background art the board view is see-through, so the board sits in the scene instead of on a panel.
            // See-through uses black: anti-aliased edges blend toward the clear colour, and a tinted one leaves a fringe.
            clearColor = art.HasBackground ? new Color(0, 0, 0, 0) : new Color(.035f, .043f, .052f, 1);
            BoardCamera.backgroundColor = clearColor;
            BoardCamera.targetTexture = Texture; BoardCamera.allowHDR = false;
            BoardCamera.cullingMask &= ~(1 << NoiseLayer);
            boardOutput = output;
            noiseTexture = new RenderTexture(Texture.width, Texture.height, 24) { name = "Noise View", antiAliasing = 4 };
            noiseTexture.Create(); resources.Add(noiseTexture);
            noiseCamera = new GameObject("Noise Camera", typeof(Camera)).GetComponent<Camera>();
            noiseCamera.transform.SetParent(BoardCamera.transform, false);
            noiseCamera.clearFlags = CameraClearFlags.SolidColor; noiseCamera.backgroundColor = Color.clear;
            noiseCamera.cullingMask = 1 << NoiseLayer; noiseCamera.allowHDR = false;
            noiseCamera.targetTexture = noiseTexture;
            SyncNoiseCamera();
            box = BuildBox(); resources.Add(box);
            edgeMaterial = art.boardEdge != null ? art.boardEdge : Material(new Color(.075f, .095f, .105f));
            var ivory = art.lightTile != null ? art.lightTile : Material(new Color(.72f, .74f, .70f));
            var dark = art.darkTile != null ? art.darkTile : Material(new Color(.15f, .20f, .22f));
            tileLight = ivory; tileDark = dark;
            if (art.useLighting)
            {
                var light = new GameObject("Board Light", typeof(Light)).GetComponent<Light>(); light.transform.SetParent(world.transform, false);
                light.type = LightType.Directional; light.transform.localRotation = Quaternion.Euler(50, -30, 0);
                light.color = art.lightColor; light.intensity = art.lightIntensity;
                // The scene has no baked lighting, so its ambient comes from the default sky and tints the grey stone blue.
                // A flat grey keeps the stone neutral; the probe is set as well, since a runtime mode change does not rebuild it.
                var ambient = art.ambientColor.a > 0 ? art.ambientColor : new Color(.32f, .32f, .32f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = ambient;
                var probe = new UnityEngine.Rendering.SphericalHarmonicsL2(); probe.AddAmbientLight(ambient);
                RenderSettings.ambientProbe = probe;
                RenderSettings.reflectionIntensity = 0;
            }
            var gold = Material(new Color(.84f, .66f, .32f));
            // Shown only under a move-away attack on the knight's own cell, so it is always the strong attack's colour.
            var accent = Material(TelegraphHud.ResponseColor(AttackResponse.DodgeOnly, Color.white));
            if (art.boardPrefab != null)
            {
                var model = Instantiate(art.boardPrefab, world.transform, false); model.name = "Board Model";
                boardModel = model.transform;
                // Without readable meshes the model cannot be cut; it then only cracks and stays in one piece.
                BuildShards();
            }
            else
            {
                Box("Board Plinth", world.transform, new Vector3(0, -.30f, 0), new Vector3(8.40f, .38f, 8.40f), edgeMaterial);
                Box("Board Rim", world.transform, new Vector3(0, -.13f, 0), new Vector3(8.20f, .14f, 8.20f), gold);
                Box("Board Deck", world.transform, new Vector3(0, -.115f, 0), new Vector3(8, .08f, 8), edgeMaterial);
            }
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            {
                if (art.boardPrefab == null)
                    cellPieces.Add(Box($"Cell_{x}_{y}", world.transform, CellPosition(new GridPosition(x, y)) - Vector3.up * .05f,
                        new Vector3(.975f, .10f, .975f), (x + y) % 2 == 0 ? dark : ivory));
                TileCount++;
            }
            selection = new GameObject("Player Cell Outline").transform; selection.SetParent(world.transform, false);
            Frame(selection, .91f, .026f, .042f, accent);
            outlineEdges = selection.GetComponentsInChildren<Renderer>(true);
            ShowOutline(false);
            // The attack row's guide: one white frame around the whole far row (not a tile, so it never reads as an attack).
            attackRowGuide = new GameObject("Attack Row Guide").transform; attackRowGuide.SetParent(world.transform, false);
            {
                var white = Material(new Color(.97f, .97f, .94f));
                Rect left = CellRect(0, 7), right = CellRect(7, 7);
                float x0 = left.xMin, x1 = right.xMax, z0 = left.yMin, z1 = left.yMax, lift = MarkDrop + .03f;
                const float edge = .06f;
                Box("Edge", attackRowGuide, new Vector3((x0 + x1) / 2, lift, z0 + edge / 2), new Vector3(x1 - x0, .018f, edge), white);
                Box("Edge", attackRowGuide, new Vector3((x0 + x1) / 2, lift, z1 - edge / 2), new Vector3(x1 - x0, .018f, edge), white);
                Box("Edge", attackRowGuide, new Vector3(x0 + edge / 2, lift, (z0 + z1) / 2), new Vector3(edge, .018f, z1 - z0), white);
                Box("Edge", attackRowGuide, new Vector3(x1 - edge / 2, lift, (z0 + z1) / 2), new Vector3(edge, .018f, z1 - z0), white);
            }
            attackRowGuide.gameObject.SetActive(false);
            BuildPlayer();
            // Built before the sword swing is added, so only the knight itself glows.
            knightRenderers = player.GetComponentsInChildren<Renderer>(true);
            knightGlow = new KnightGlow(BoardCamera, player, knightRenderers, art);
            if (art.kingPrefab != null)
            {
                king = Instantiate(art.kingPrefab, world.transform, false); king.name = "King";
                king.transform.localPosition = art.kingAnchor; king.transform.localScale = Vector3.one * art.kingScale;
            }
            BuildNoise();
            BuildTelegraphs();
            BuildSwordSwing(gold);
            BuildBreak();
            ResetVisuals();
        }
        private const float SlashFps = 24f;

        private void BuildSwordSwing(Material fallbackMaterial)
        {
            sword = new GameObject("Sword Swing").transform;
            sword.SetParent(player, false);
            if (art.attackSlashFrames != null && art.attackSlashFrames.Length > 0)
            {
                slashRenderer = sword.gameObject.AddComponent<SpriteRenderer>();
                slashRenderer.sharedMaterial = BoardSpriteMaterial();
                slashRenderer.sortingOrder = 2;
                sword.localPosition = Vector3.up * .96f + BoardCamera.transform.localRotation * Vector3.back * .2f;
                sword.localRotation = BoardCamera.transform.localRotation;
            }
            else
            {
                var arc = sword.gameObject.AddComponent<LineRenderer>();
                arc.useWorldSpace = false; arc.sharedMaterial = fallbackMaterial; arc.startWidth = .10f; arc.endWidth = .018f;
                arc.positionCount = 18; arc.numCapVertices = 3;
                for (int i = 0; i < 18; i++)
                {
                    float angle = Mathf.Lerp(-100, 95, i / 17f) * Mathf.Deg2Rad;
                    arc.SetPosition(i, new Vector3(Mathf.Sin(angle) * .72f, .52f + i * .022f, Mathf.Cos(angle) * .68f));
                }
            }
            sword.gameObject.SetActive(false);
        }

        private void RenderSwordSwing()
        {
            if (!sword.gameObject.activeSelf) return;
            if (slashRenderer != null)
            {
                int frame = (int)(attackAge * SlashFps);
                bool visible = frame < art.attackSlashFrames.Length;
                sword.gameObject.SetActive(visible);
                if (visible) slashRenderer.sprite = art.attackSlashFrames[frame];
                return;
            }

            sword.gameObject.SetActive(attackAge < .23f);
            sword.localRotation = Quaternion.Euler(0, -80 + attackAge / .23f * 125, 0);
        }

        /// <summary>0 = standing, 1 = fallen over.</summary>
        public void SetKingDown(float t)
        {
            if (king == null) return;
            king.transform.localRotation = Quaternion.Euler(-80 * Mathf.SmoothStep(0, 1, t), 0, 0);
        }
        // Where the battle camera stands; the death close-up moves it and the next session puts it back.
        private Vector3 cameraHome;
        private bool cameraFocused;
        /// <summary>Battle camera position (board-local).</summary>
        public Vector3 CameraHome => cameraHome;
        /// <summary>
        /// Moves the board camera along its own view toward <paramref name="localFocus"/> (board-local), without turning it:
        /// 0 = the battle view, 1 = <paramref name="closeDistance"/> in front of the focus.
        /// </summary>
        public void FocusCamera(Vector3 localFocus, float closeDistance, float t)
        {
            var cam = BoardCamera.transform;
            Vector3 close = localFocus - cam.localRotation * Vector3.forward * closeDistance;
            cam.localPosition = Vector3.LerpUnclamped(cameraHome, close, t);
            cameraFocused = true;
        }
        /// <summary>
        /// The knight tipped over like a chess piece: it turns about the rim of its base on the side it falls to.
        /// <paramref name="side"/> is +1 (falls toward +x) or -1; <paramref name="degrees"/> is the tilt from upright;
        /// <paramref name="roll"/> turns the fallen piece about its own long axis. Needs FreeRoam, or Render puts it back.
        /// </summary>
        public void SetKnightDown(Vector3 basePosition, float side, float degrees, float roll, float baseRadius)
        {
            var tilt = Quaternion.AngleAxis(-side * degrees, Vector3.forward) * Quaternion.AngleAxis(roll, Vector3.up);
            Vector3 rim = new Vector3(side * baseRadius, 0, 0);
            player.localRotation = tilt;
            player.localPosition = basePosition + rim - tilt * rim;
            player.localScale = Vector3.one;
            sword.gameObject.SetActive(false);
            if (knightGlow != null) knightGlow.Whiten = 0;
        }
        /// <summary>Jolts the board view for a quarter second, as a break of the board does.</summary>
        public void Jolt() => shakeAge = 0;
        // A layer no other object uses: while the knight dies the board camera draws it alone, on a clear background.
        private const int KnightAloneLayer = 31;
        private readonly List<(GameObject go, int layer)> knightLayers = new List<(GameObject, int)>();
        private int cullingHome;
        /// <summary>The board camera draws only the knight (the death close-up), until the next session.</summary>
        public bool KnightIsolated { get; private set; }
        public void IsolateKnight()
        {
            if (KnightIsolated) return;
            KnightIsolated = true;
            cullingHome = BoardCamera.cullingMask;
            knightLayers.Clear();
            foreach (var part in player.GetComponentsInChildren<Transform>(true))
            { knightLayers.Add((part.gameObject, part.gameObject.layer)); part.gameObject.layer = KnightAloneLayer; }
            BoardCamera.cullingMask = 1 << KnightAloneLayer;
            BoardCamera.backgroundColor = Color.clear;
        }
        private void ReleaseKnight()
        {
            if (!KnightIsolated) return;
            KnightIsolated = false;
            foreach (var (go, layer) in knightLayers) if (go != null) go.layer = layer;
            knightLayers.Clear();
            BoardCamera.cullingMask = cullingHome;
            ResetVoid();
        }
        private const float StepSeconds = .13f, StepHeight = .13f;
        /// <summary>Back to the battle's clear colour (transparent when background art is assigned).</summary>
        public void ResetVoid() => BoardCamera.backgroundColor = clearColor;
        public static Vector3 CellPosition(GridPosition cell) => new Vector3(cell.X - 3.5f, 0, cell.Y - 3.5f);
        // The delivered board's painted squares are not an exact 1-unit grid: each one is 0.98-1.04 wide. These are its
        // square edges in board space (x for files A-H, z for ranks 1-8), measured 2026-11-28 by sampling
        // ChessBoard_BaseColor through the prefab's mesh and fitting a line to each edge (the edges are straight and
        // square to the axes within 0.02). Re-measure if the model, its texture or BoardArtSetup's fit changes.
        private static readonly float[] ModelEdgesX = { -4.010f, -2.999f, -2.010f, -1.017f, -.022f, .964f, 1.964f, 2.977f, 4.005f };
        private static readonly float[] ModelEdgesZ = { -4.005f, -2.970f, -1.956f, -.963f, .033f, 1.030f, 2.011f, 3.004f, 4.038f };
        /// <summary>
        /// The cell's painted square in board space (x, z): on the delivered board its measured square, otherwise the 1-unit cell.
        /// </summary>
        public Rect CellRect(int x, int y) => art.boardPrefab != null
            ? Rect.MinMaxRect(ModelEdgesX[x], ModelEdgesZ[y], ModelEdgesX[x + 1], ModelEdgesZ[y + 1])
            : new Rect(x - 4, y - 4, 1, 1);
        /// <summary>The top of the knight's head (the highest point of its own renderers) in board-view coordinates.</summary>
        public Vector2 ProjectKnightHead(Vector2 rectSize)
        {
            var bounds = new Bounds(); bool any = false;
            if (knightRenderers != null)
                foreach (var part in knightRenderers)
                {
                    if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                    if (any) bounds.Encapsulate(part.bounds); else { bounds = part.bounds; any = true; }
                }
            // Without renderers: a knight-sized guess above its cell.
            Vector3 head = any ? world.transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z))
                : player.localPosition + Vector3.up * 1.2f;
            return ProjectToBoard(head, rectSize);
        }
        public Vector2 ProjectToBoard(Vector3 local, Vector2 rectSize)
        {
            Vector3 point = BoardCamera.WorldToViewportPoint(world.transform.TransformPoint(local));
            return new Vector2((point.x - .5f) * rectSize.x, (point.y - .5f) * rectSize.y);
        }
        public void ResetVisuals()
        {
            moveAge = attackAge = guardAge = 1;
            guardNote = -1;
            moveFrom = moveTarget = CellPosition(game.Session.Position);
            player.localPosition = moveTarget; selection.localPosition = moveTarget;
            player.localScale = Vector3.one; player.localRotation = Quaternion.identity;
            sword.gameObject.SetActive(false);
            if (knightGlow != null) knightGlow.Whiten = 0;
            if (cameraFocused) { BoardCamera.transform.localPosition = cameraHome; cameraFocused = false; }
            ReleaseKnight();
            impactCells = 0; lastClosedNote = -1;
            lastTelegraphId = -1; lastCollected = game.Noise.Collected;
            for (int i = 0; i < 64; i++)
            {
                foreach (var pool in warnings) pool[i].SetActive(false);
            }
            ShowOutline(false);
            lastSession = game.SessionId;
            HideSummons();
            FreeRoam = false; SetKingDown(0); AttackRowGuide = false;
            LeaveWhiteWorld();
            BreakLevel = 0; breakEased = 0; BreakOverride = -1; burst = 0; shakeAge = 1;
            ((RectTransform)transform).anchoredPosition = viewHome;
            shownBreak = shownBurst = -1;
            SetBreak(0);
        }
        public void ShowAction(ActionResult result)
        {
            if (!result.Accepted) return;
            if (result.Kind == PlayerActionKind.Attack)
            {
                attackAge = 0;
                sword.gameObject.SetActive(true);
                RenderSwordSwing();
                Cue("Attack", art.attackVfx);
            }
            if (result.Kind == PlayerActionKind.Guard) { guardAge = 0; guardNote = result.Timing.BeatId; Cue("Guard", art.guardVfx); }
        }
        public void ShowOutcome(string text)
        {
            if (text == TelegraphHud.Blocked) Cue("Block", art.blockVfx); else Cue("Hit", art.hitVfx);
        }
        public void ShowDamage(int damage) { if (damage > 0) ArtCue.Trigger(king, "Hurt"); }
        public void ShowPhase()
        {
            ArtCue.Trigger(king, "PhaseUp");
            ArtCue.Spawn(art.phaseVfx, world.transform, king != null ? art.kingAnchor : Vector3.zero);
        }
        // VFX stay on the board where the action happened instead of following the knight.
        private void Cue(string trigger, GameObject vfx)
        {
            ArtCue.Trigger(player.gameObject, trigger);
            ArtCue.Spawn(vfx, world.transform, moveTarget);
        }
        // The board view's render target follows the view's size on screen, one texel per pixel:
        // a fixed size is shrunk without mipmaps (grain shimmers) or stretched (blurs) at any other resolution.
        private void MatchTargetToScreen()
        {
            if (canvas == null) canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            Vector2 size = (whiteWorld ? whiteWorldView : ((RectTransform)transform).rect.size) * canvas.rootCanvas.scaleFactor;
            // Over the largest target (4K) both sides shrink together, so the knight keeps its shape.
            if (whiteWorld) size *= Mathf.Min(1, 2560 / Mathf.Max(size.x, size.y));
            int width = Mathf.Clamp(Mathf.RoundToInt(size.x), 256, 2560), height = Mathf.Clamp(Mathf.RoundToInt(size.y), 256, 2560);
            if (width == Texture.width && height == Texture.height) return;
            // The same object is resized, so every view showing it (the epilogue, the verification) keeps working.
            Texture.Release(); Texture.width = width; Texture.height = height; Texture.Create();
            BoardCamera.ResetAspect();
            noiseTexture.Release(); noiseTexture.width = width; noiseTexture.height = height; noiseTexture.Create();
            noiseCamera.ResetAspect();
        }
        private void LateUpdate()
        {
            if (noiseCamera == null) return;
            SyncNoiseCamera();
            SyncNoiseOverlay();
        }
        private void OnDisable() { if (noiseOverlay != null) noiseOverlay.gameObject.SetActive(false); }
        public void Render()
        {
            MatchTargetToScreen();
            if (lastSession != game.SessionId) ResetVisuals();
            float dt = Time.unscaledDeltaTime;
            int level = BreakLevelNow();
            if (level > BreakLevel) shakeAge = 0;
            BreakLevel = level;
            breakEased = Mathf.MoveTowards(breakEased, level, dt / .6f);
            SetBreak(BreakOverride >= 0 ? BreakOverride : breakEased);
            // Each new break jolts the board view for a quarter second.
            shakeAge += dt;
            // While the centre comes apart the view keeps trembling, more as the light grows.
            slamAge += dt;
            float jolt = Mathf.Clamp01(1 - shakeAge / .25f) * 7 + Mathf.Clamp01(BreakStage - 2) * 2 + Mathf.Clamp01(1 - slamAge / .18f) * slamPower;
            ((RectTransform)transform).anchoredPosition = viewHome + new Vector2(Mathf.Sin(shakeAge * 95), Mathf.Cos(shakeAge * 71)) * jolt;
            bool guide = AttackRowGuide && !FreeRoam && !whiteWorld;
            if (guide && !game.OnAttackRow) guide = Mathf.Repeat((float)(game.SongTime / game.Timeline.SecondsPerBeat), 1f) < .6f;
            if (attackRowGuide.gameObject.activeSelf != guide) attackRowGuide.gameObject.SetActive(guide);
            if (FreeRoam)
            {
                ShowOutline(false);
                if (whiteWorld && endingNoise != null)
                {
                    if (noiseSprites != null) RenderNoiseSprite(EndingNoiseSlot, false, EndingNoiseFade);
                    else endingNoise.gameObject.SetActive(EndingNoiseFade > 0);
                }
                return;
            }
            RenderTelegraphs();
            Vector3 target = CellPosition(game.Session.Position);
            if (target != moveTarget)
            {
                moveFrom = player.localPosition; moveTarget = target; moveAge = 0;
                ArtCue.Trigger(player.gameObject, "Move");
            }
            if (game.Noise.Collected > lastCollected) ArtCue.Spawn(art.pickupVfx, world.transform, target);
            lastCollected = game.Noise.Collected;
            moveAge += dt; guardAge += dt;
            float t = Mathf.Clamp01(moveAge / StepSeconds);
            player.localPosition = Vector3.Lerp(moveFrom, moveTarget, Mathf.SmoothStep(0, 1, t)) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * StepHeight);
            selection.localPosition = target;
            RenderSwordSwing();
            attackAge += dt;
            bool guarding = guardAge < .34f && game.Battle.LastClosedNote < guardNote;
            // A guard shows as the knight turning white for a moment (fading back) and bracing; no shield icon pops out.
            if (knightGlow != null) knightGlow.Whiten = guarding ? GuardWhite * (1 - Mathf.Clamp01(guardAge / .34f)) : 0;
            player.localScale = new Vector3(1, guarding && guardAge < .18f ? .9f : 1, 1);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (lastNoiseDormant != game.Noise.GoalReached)
                    for (int r = 0; r < pickupRenderers[i].Length; r++)
                        pickupRenderers[i][r].sharedMaterials = game.Noise.GoalReached ? pickupDormant[i][r] : pickupActive[i][r];
                bool active = i < game.Noise.Pickups.Count;
                pickups[i].gameObject.SetActive(active);
                if (!active) continue;
                // Re-sent every frame: an Animator forgets its parameters while the pickup is inactive.
                if (art.noisePrefab != null) ArtCue.SetBool(pickups[i].gameObject, "Dormant", game.Noise.GoalReached);
                if (noiseSprites != null)
                {
                    pickups[i].localPosition = CellPosition(game.Noise.Pickups[i].Cell);
                    RenderNoiseSprite(i, game.Noise.GoalReached);
                    continue;
                }
                pickups[i].localPosition = CellPosition(game.Noise.Pickups[i].Cell) + Vector3.up * (.12f + .025f * Mathf.Sin(Time.unscaledTime * 3 + i));
            }
            lastNoiseDormant = game.Noise.GoalReached;
        }
        private void BuildPlayer()
        {
            player = new GameObject("Knight").transform; player.SetParent(world.transform, false);
            if (art.knightPrefab != null) { Instantiate(art.knightPrefab, player, false).name = "Knight Model"; return; }
            var cream = Material(new Color(.97f, .93f, .80f));
            var shade = Material(new Color(.45f, .49f, .45f));
            Box("Pedestal", player, new Vector3(0, .06f, 0), new Vector3(.68f, .12f, .52f), cream);
            Box("Base", player, new Vector3(0, .17f, 0), new Vector3(.55f, .10f, .38f), cream);
            knightBody = new GameObject("Knight Silhouette").transform; knightBody.SetParent(player, false);
            knightBody.localPosition = new Vector3(0, .08f, 0);
            knightBody.localRotation = Quaternion.Euler(Elevation, 0, 0);
            Extrude("Neck", cream, shade, new Vector2(.24f,.22f), new Vector2(.82f,.22f), new Vector2(.67f,.64f), new Vector2(.49f,.60f));
            Extrude("Head", cream, shade, new Vector2(.35f,.50f), new Vector2(.68f,.64f), new Vector2(.72f,.80f), new Vector2(.43f,.91f), new Vector2(.22f,.72f));
            Extrude("Muzzle", cream, shade, new Vector2(.08f,.59f), new Vector2(.35f,.52f), new Vector2(.45f,.75f), new Vector2(.22f,.73f));
            Extrude("Ear", cream, shade, new Vector2(.43f,.88f), new Vector2(.59f,.83f), new Vector2(.48f,1f));
            Box("Eye", knightBody, new Vector3(-.108f, .84f, -.133f), new Vector3(.047f, .052f, .024f), edgeMaterial);
        }
        private void Frame(Transform parent, float width, float height, float thickness, Material material)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Outline", parent, new Vector3(0, height, side * width / 2), new Vector3(width, .018f, thickness), material);
                Box("Outline", parent, new Vector3(side * width / 2, height, 0), new Vector3(thickness, .018f, width), material);
            }
        }
        private Material Material(Color color)
        {
            // A serialized material reference keeps the shader and its used variant in standalone builds.
            var material = new Material(materialTemplate) { name = "Prototype " + color, color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            resources.Add(material); return material;
        }
        private Transform Box(string label, Transform parent, Vector3 position, Vector3 scale, Material top)
        {
            var item = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(parent, false); item.transform.localPosition = position; item.transform.localScale = scale;
            item.GetComponent<MeshFilter>().sharedMesh = box;
            item.GetComponent<MeshRenderer>().sharedMaterials = new[] { top, edgeMaterial };
            return item.transform;
        }
        private Mesh BuildBox()
        {
            var mesh = new Mesh { name = "Two Tone Box" };
            mesh.vertices = new[] { new Vector3(-.5f,-.5f,-.5f),new Vector3(.5f,-.5f,-.5f),new Vector3(.5f,-.5f,.5f),new Vector3(-.5f,-.5f,.5f),
                new Vector3(-.5f,.5f,-.5f),new Vector3(.5f,.5f,-.5f),new Vector3(.5f,.5f,.5f),new Vector3(-.5f,.5f,.5f) };
            // Top-face UVs span 0..1 so a delivered tile texture covers one cell; side faces are left untextured.
            mesh.uv = System.Array.ConvertAll(mesh.vertices, v => new Vector2(v.x + .5f, v.z + .5f));
            mesh.subMeshCount = 2;
            mesh.SetTriangles(new[] { 4,7,6,4,6,5 }, 0);
            mesh.SetTriangles(new[] { 0,1,2,0,2,3, 0,4,5,0,5,1, 1,5,6,1,6,2, 2,6,7,2,7,3, 3,7,4,3,4,0 }, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        private void Extrude(string label, Material face, Material side, params Vector2[] outline) => Extrude(knightBody, label, face, side, outline);
        private void Extrude(Transform parent, string label, Material face, Material side, Vector2[] outline)
        {
            int count = outline.Length;
            var vertices = new Vector3[count * 2]; var front = new List<int>(); var sides = new List<int>();
            for (int i = 0; i < count; i++)
            {
                vertices[i] = new Vector3((outline[i].x - .5f) * .8f, outline[i].y + .08f, -.12f);
                vertices[i + count] = new Vector3(vertices[i].x, vertices[i].y, .12f);
            }
            for (int i = 1; i < count - 1; i++)
            { front.AddRange(new[] { 0,i+1,i, count,count+i,count+i+1 }); }
            for (int i = 0; i < count; i++)
            { int next = (i + 1) % count; sides.AddRange(new[] { i,next,i+count, next,next+count,i+count }); }
            var mesh = new Mesh { name = label, vertices = vertices, subMeshCount = 2 };
            mesh.SetTriangles(front, 0); mesh.SetTriangles(sides, 1); mesh.RecalculateNormals(); mesh.RecalculateBounds(); resources.Add(mesh);
            var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)); part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh; part.GetComponent<MeshRenderer>().sharedMaterials = new[] { face, side };
        }
        private void OnDestroy()
        {
            knightGlow?.Dispose();
            if (BoardCamera != null) BoardCamera.targetTexture = null;
            if (noiseCamera != null) noiseCamera.targetTexture = null;
            if (Texture != null) Texture.Release();
            if (noiseTexture != null) noiseTexture.Release();
            if (noiseOverlay != null) Destroy(noiseOverlay.gameObject);
            if (world != null) Destroy(world);
            foreach (var resource in resources) if (resource != null) Destroy(resource);
        }
    }
}
