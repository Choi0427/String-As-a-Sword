using System.Collections.Generic;
using StringAsASword.Core;
using UnityEngine;

namespace StringAsASword.Presentation
{
    /// <summary>
    /// The prologue (prologue revision R1-A..R7-A: one meaning per shot, no captions). rule: every piece hangs on a string
    /// from the king, who lights the square it is to go to on one beat; it moves there on the next (a ply every two beats
    /// of the chess clock). offbeat:
    /// the king lights h3 for the knight; three times it jumps an L the other way, to e2. The first time on the beat (the
    /// wrong square), and the king's string puts it back; the second half a beat off (the noise is born of it), put back
    /// again; the third, half a beat off again, its own string slipping free. bind: six strings from the king catch it by
    /// the legs in the air, drag it down and pin it low to its square, each held by a guitar's tuning key stuck into the
    /// board; the lowest string lights up and the knight takes it
    /// in its hand. The player plucks that string with J (현을 뜯는다). string: it becomes the sword. lanes: the five left
    /// stretch across the board and become the lanes; the king takes his pieces away. face: the knight and the king alone,
    /// the discarded noise settling on the board, each
    /// piece of it crackling as the knight's off-beat jumps did (the first off the beat). Its last downbeat is the tutorial's (or the song's) start.
    ///
    /// The picture is a pure function of the story beat (<see cref="IntroTimeline"/>). An intro camera renders the board
    /// world full screen; on the handover its pose and projection equal the battle's (board camera through the board
    /// view's rect), and the boss and crown stand in the world exactly where the battle draws them on the canvas, so the
    /// last frame is the battle screen. Rules stay in BattleSession; this only reads them.
    /// </summary>
    public sealed partial class IntroDirector : MonoBehaviour
    {
        // Story beats of the shots (see IntroTimeline.Shot).
        // rule: a ply every PlyBeats beats from FirstPly, each ordered a beat before it lands (the king orders on one beat,
        // the piece obeys on the next). The knight's turn keeps that pattern: its order on 15, its first try on 16.
        private const float FirstPly = 4, PlyBeats = 2, KnightOrder = 15, Glow = 28,
            TearStory = 36, Lanes = 40, Withdraw = 42, Face = 48, Settle = 52, Handover = 54, End = 56;
        // The knight's three tries (offbeat): each an L to the left, landing on the beat (16, a bar line: the right beat,
        // the wrong square), then off it (18.5), then a jump off the beat (20.5) that is caught in the air (21) and pinned
        // (22). After the first two the king puts it back on the beat.
        private const float Try1 = KnightOrder + 1, Back1 = Try1 + 1, Try2 = Back1 + 1.5f, Back2 = Try2 + .5f, Try3 = Back2 + 1.5f,
            Caught = Try3 + .5f, Pinned = Caught + 1;
        // When the king lights the square he wants for the knight (h3): from each order to just after the try against it.
        private static readonly (float from, float to)[] KnightOrders = { (KnightOrder, Try1 + .3f), (Back1 + .1f, Try2 + .2f), (Back2 + .1f, Try3 + .2f) };
        // The chain catches just before the knight reaches the top of its struggle.
        private const float StruggleCatch = .35f;
        // Pinned, it strains against the strings on the king's two-beat pulse, until the lowest string lights (Glow).
        private static readonly float[] Struggles = { Pinned + 2, Pinned + 4 };
        // Beat lists read every frame.
        private static readonly float[] Backs = { Back1, Back2 }, TryGathers = { Try1 - .5f, Try2 - .45f, Try3 },
            OrderEchoes = { Back1 - .45f, Back2 - .4f, Caught, Withdraw };
        private const float BossDepth = 7f, PieceScale = .75f;
        // One ply every two beats 4-14, white and black in turn: the king plays both sides.
        private static readonly (string from, string to)[] PlyMoves =
            { ("e7", "e5"), ("e2", "e4"), ("d7", "d6"), ("g2", "g3"), ("c8", "g4"), ("d2", "d3") };
        private static int Plies => PlyMoves.Length;
        /// <summary>The story beat ply <paramref name="k"/> is set down on; the king orders it a beat before.</summary>
        private static float PlyLand(int k) => FirstPly + PlyBeats * k;

        private PrototypeGame game;
        private PrototypeView view;
        private BoardWorldPresenter board;
        private PrologueDefinition data;
        private Transform world, root;
        private Camera cam;
        private RenderTexture target;
        private Light rimLight;
        private RectTransform layer;
        private UnityEngine.UI.RawImage introView;
        private UnityEngine.UI.Image voidCover, flash, barTop, barBottom;
        // The prologue's whole-board background layers (null entries where the set has none); null without the set.
        private UnityEngine.UI.Image[] wholeBoard;
        /// <summary>The whole-board layers' opacity now, back to front (tests and captures).</summary>
        public float[] WholeBoardAlpha => wholeBoard == null ? new float[0] : System.Array.ConvertAll(wholeBoard, i => i == null ? 0 : i.color.a);
        private CanvasGroup skipHintGroup;
        private KeyPromptCard prompt;
        private CanvasGroup contentGroup, bossGroup;
        private Material flatTemplate;
        private Texture2D whiteMarble, blackMarble;
        private readonly List<Object> resources = new List<Object>();

        private double spb, origin, tearIntroBeat = -1;
        private float seek = -1, story;
        private bool playing, built;
        private Vector3 battlePos; private Quaternion battleRot;

        public bool Playing => playing;
        /// <summary>The story beat shown now (see <see cref="IntroTimeline"/>).</summary>
        public float StoryBeat => story;
        public bool Torn => tearIntroBeat >= 0;
        /// <summary>DSP time of the handover once the string is torn, else -1.</summary>
        public double HandoverDsp => Torn ? origin + (tearIntroBeat + IntroTimeline.AfterTear) * spb : -1;

        public void Initialize(PrototypeGame owner, PrototypeView prototypeView, PrologueDefinition definition)
        {
            game = owner; view = prototypeView; board = view.BoardWorld; data = definition;
            spb = game.Timeline.SecondsPerBeat;
        }
        // Built on first use so a battle that never shows the prologue pays nothing for it.
        private void Build()
        {
            if (built) return;
            built = true;
            world = board.WorldRoot;
            root = new GameObject("Prologue").transform; root.SetParent(world, false);
            battlePos = board.BoardCamera.transform.localPosition; battleRot = board.BoardCamera.transform.localRotation;
            cam = new GameObject("Prologue Camera", typeof(Camera)).GetComponent<Camera>();
            cam.transform.SetParent(world, false);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.nearClipPlane = .1f; cam.farClipPlane = 80; cam.allowHDR = false; cam.enabled = false;
            rimLight = new GameObject("Prologue Rim Light", typeof(Light)).GetComponent<Light>();
            rimLight.transform.SetParent(world, false);
            rimLight.type = LightType.Directional; rimLight.color = Color.white;
            rimLight.transform.localRotation = Quaternion.Euler(28, 180, 0); rimLight.enabled = false;
            // The noise sprite's material: unlit, alpha-blended and tinted by colour, which every flat prologue shape needs.
            flatTemplate = view.Art.noiseMaterial;
            if (flatTemplate == null) { flatTemplate = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")); resources.Add(flatTemplate); }
            whiteMarble = Marble(new Color(.86f, .85f, .82f), new Color(.55f, .55f, .56f), 7);
            blackMarble = Marble(new Color(.075f, .075f, .085f), new Color(.30f, .30f, .32f), 11);
            BuildLayer(); BuildPieces(); BuildOrder(); BuildStrings(); BuildBossAndCrown(); BuildNoise();
            BuildAudio();
        }

        // ---------------------------------------------------------------- control
        public void Play()
        {
            Build();
            playing = true; seek = -1; tearIntroBeat = -1; story = 0;
            origin = AudioSettings.dspTime + .35;
            nextEvent = 0; nextBar = 0; nextAfter = 0; handoverTick = false;
            root.gameObject.SetActive(true); layer.gameObject.SetActive(true);
            cam.enabled = true; rimLight.enabled = true;
            // The battle's picture is hidden until the handover (SetGroups), so its camera rests until then.
            board.BoardCamera.enabled = false;
            board.FreeRoam = true;
            PlayStem(stemA, data.cueA, origin, 0);
            Render(0);
        }
        /// <summary>Takes everything down; the battle's own picture is shown again.</summary>
        public void Stop() { StopInternal(atHandover: false); }
        private void StopInternal(bool atHandover)
        {
            if (!built) return;
            playing = false; seek = -1;
            // Handing over on the last downbeat, nothing of the prologue is still to come: what still sounds (a tail, the
            // composed cue's end) rings out into the tutorial or the song instead of being cut off on a frame, which clicks.
            // Esc and the like stop it all.
            if (!atHandover) foreach (var source in sources) source.Stop();
            foreach (var stem in Stems()) if (stem != null && (!atHandover || stem != stemB)) stem.Stop();
            layer.gameObject.SetActive(false);
            cam.enabled = false; rimLight.enabled = false;
            board.BoardCamera.enabled = true;
            root.gameObject.SetActive(false);
            SetGroups(1);
            board.CellOutline.gameObject.SetActive(true);
            board.PlayerTransform.localPosition = Cell("g1");
            board.PlayerTransform.localRotation = Quaternion.identity;
            board.PlayerTransform.localScale = Vector3.one;
            board.FreeRoam = false;
        }
        /// <summary>
        /// J pressed (at a DSP time): the string tears on the beat. Without a tutorial after the prologue the song is scheduled
        /// from that beat; with one, the handover beat starts the tutorial instead and the song waits for its end.
        /// </summary>
        public void Tear(double dsp)
        {
            if (!playing || Torn) return;
            double beat = IntroTimeline.TearBeat((dsp - origin) / spb);
            if (beat < 0) return;
            tearIntroBeat = beat;
            // The waiting bar (and bars queued past the tear) stops 30 ms into the tear's sound, under it. Pressed a little
            // after the beat, the tear sounds at once (Play's +10 ms) rather than on the beat already gone, so the cut follows
            // it: cut on the beat, the bound strings would fall silent before anything tore them.
            double tearDsp = origin + beat * spb, cut = System.Math.Max(tearDsp, AudioSettings.dspTime + .01) + .03;
            foreach (var source in loopSources) if (source != null) source.SetScheduledEndTime(cut);
            loopSources.Clear();
            if (stemA != null && stemA.isPlaying) stemA.SetScheduledEndTime(cut);
            PlayStem(stemB, data.cueB, tearDsp, 0);
            if (!game.TutorialFollowsPrologue) game.ScheduleSongFromPrologue(HandoverDsp, IntroTimeline.HandoverSongTime(game.Timeline));
        }
        /// <summary>Captures and tests: show this story beat (no sound) instead of the running one; a negative value resumes.</summary>
        public void Seek(float storyBeat)
        {
            seek = storyBeat;
            if (storyBeat >= 0) foreach (var stem in Stems()) if (stem != null) stem.Stop();
        }
        /// <summary>Tests only: move the running intro clock so it reads this intro beat now (cues before it are dropped).</summary>
        internal void JumpForTests(double introBeat)
        {
            origin = AudioSettings.dspTime - introBeat * spb;
            if (!Torn) PlayStem(stemA, data.cueA, origin, 0);
            while (nextEvent < before.Count && before[nextEvent].Beat < introBeat) nextEvent++;
            nextBar = (int)System.Math.Max(0, System.Math.Floor((introBeat - IntroTimeline.LoopStart) / IntroTimeline.LoopBeats) + 1);
        }

        private void LateUpdate()
        {
            if (!playing) return;
            double now = AudioSettings.dspTime;
            double introBeat = (now - origin) / spb;
            story = seek >= 0 ? seek : (float)IntroTimeline.StoryBeat(introBeat, tearIntroBeat);
            board.FreeRoam = true;
            if (seek < 0) ScheduleAudio(now);
            Render(story);
            if (seek < 0 && Torn && now >= HandoverDsp)
            {
                double handover = HandoverDsp;
                StopInternal(atHandover: true);
                if (game.TutorialFollowsPrologue) game.PrologueIntoTutorial(handover); else game.FinishPrologue();
            }
        }

        // ---------------------------------------------------------------- the picture
        private void Render(float s)
        {
            EnsureTarget();
            RenderKnight(s);
            RenderCamera(s);
            RenderPieces(s);
            RenderOrder(s);
            RenderStrings(s);
            RenderBoss(s);
            RenderNoise(s);
            rimLight.intensity = .9f * (1 - Smooth(s, Settle, Handover));
            RenderLayer(s);
        }

        // Camera keys: board-local position, look point, vertical field of view. The king stays within ±25° of front (A6-A).
        // A cut only at 15 (the knight's turn), 22 (the slam), 28, 40 and 48; nothing moves while the waiting bar repeats (32-36).
        private struct Key { public Vector3 Pos, Look; public float Fov; public Key(Vector3 p, Vector3 l, float f) { Pos = p; Look = l; Fov = f; } }
        private Vector3 crownAt, bossMid, kingHand;
        private void RenderCamera(float s)
        {
            Vector3 g1 = Cell("g1");
            Key k; float shake = 0;
            if (s < 12)
                // rule: high over the board, every string running up out of the top of the frame.
                k = Lerp(new Key(new Vector3(0, 12.5f, -6.5f), new Vector3(0, 0, .2f), 42), new Key(new Vector3(0, 10.0f, -9.2f), new Vector3(0, .3f, .8f), 44), Smooth(s, 0, 12));
            else if (s < KnightOrder)
                // Up along the strings to the one who holds them.
                k = Lerp(new Key(new Vector3(0, 10.0f, -9.2f), new Vector3(0, .3f, .8f), 44), new Key(new Vector3(0, 3.2f, -8.6f), Vector3.Lerp(bossMid, crownAt, .45f), 46), Smooth(s, 12, KnightOrder - .4f));
            else if (s < Pinned)
                // offbeat: in front of the knight's corner, a little above: g1, e2 to its left and h3 to its right all in
                // frame, the board's left on the screen's left. It holds through the catch: the strings come down from the
                // top of the frame, from the king, onto the knight's legs.
                k = Lerp(new Key(new Vector3(1.8f, 4.1f, -8.5f), new Vector3(2.0f, .8f, -2.4f), 38), new Key(new Vector3(1.9f, 3.9f, -8.0f), new Vector3(2.0f, 1.1f, -2.4f), 36), Smooth(s, KnightOrder, Pinned));
            else if (s < Glow)
            {
                // bind: cut on the slam, low and close on the pinned knight, the strings round its legs nailed into the board.
                k = Lerp(new Key(new Vector3(4.8f, 1.6f, -6.8f), new Vector3(2.4f, .35f, -3.2f), 36), new Key(new Vector3(4.4f, 1.4f, -6.2f), new Vector3(2.4f, .3f, -3.3f), 31), Smooth(s, Pinned + .5f, 27));
                // The keys strike the board: the picture jolts.
                shake = .06f * SlamBlow(s);
            }
            else if (s < Lanes)
            {
                // The hand and the lit string, from the front right on a long lens so the strings run across the frame and
                // not at the lens; still through the waiting bar; after the tear, out a little to the sword.
                float fov = 30 - 4 * Smooth(s, Glow, (float)IntroTimeline.LoopStart) + 10 * Smooth(s, TearStory + 1.6f, Lanes);
                k = new Key(new Vector3(5.4f, 2.1f, -1.2f), g1 + new Vector3(0, .4f, 0), fov);
                shake = .05f * (s >= TearStory ? 1 - Smooth(s, TearStory, TearStory + 1.2f) : 0);
            }
            else if (s < Face)
                // lanes: from behind the knight up to the whole board, the lanes reaching out, the pieces lifted away.
                k = Lerp(new Key(new Vector3(2.2f, 3.4f, -7.6f), new Vector3(1.6f, .8f, -2.0f), 46), new Key(new Vector3(0, 9.0f, -12.0f), new Vector3(0, .6f, -1.0f), 50), Smooth(s, Lanes, 44));
            else
                // face: from behind the knight, the whole of it in the foreground and the king over the empty board.
                k = Lerp(new Key(new Vector3(3.6f, 2.6f, -8.0f), new Vector3(1.0f, 1.0f, 4.0f), 48), new Key(new Vector3(3.3f, 2.5f, -7.4f), new Vector3(1.0f, 1.1f, 4.0f), 45), Smooth(s, Face, Settle + 1));
            if (shake > 0) { float t = s * (float)spb; k.Pos += new Vector3(Mathf.Sin(t * 13.1f) + .4f * Mathf.Sin(t * 29.7f), Mathf.Sin(t * 17.3f + 1), 0) * shake; }

            var pos = k.Pos; var rot = Quaternion.LookRotation(k.Look - k.Pos, Vector3.up);
            float aspect = (float)target.width / target.height;
            var projection = Matrix4x4.Perspective(k.Fov, aspect, cam.nearClipPlane, cam.farClipPlane);
            // From the face shot the view settles into the battle camera, ending on its exact pose and projection.
            float settle = Smooth(s, Settle, Handover);
            if (settle > 0)
            {
                pos = Vector3.Lerp(pos, battlePos, settle); rot = Quaternion.Slerp(rot, battleRot, settle);
                projection = LerpMatrix(projection, BattleProjection(), settle);
            }
            cam.transform.localPosition = pos; cam.transform.localRotation = rot;
            cam.projectionMatrix = projection;
        }
        /// <summary>The board camera's projection seen through the board view's rect on a full-screen target.</summary>
        private readonly Vector3[] corners = new Vector3[4];
        private Matrix4x4 BattleProjection()
        {
            view.BoardViewRect.GetWorldCorners(corners);
            float W = target.width, H = target.height, x0 = corners[0].x, y0 = corners[0].y, w = corners[2].x - x0, h = corners[2].y - y0;
            var map = Matrix4x4.identity;
            map.m00 = w / W; map.m03 = (2 * x0 + w) / W - 1;
            map.m11 = h / H; map.m13 = (2 * y0 + h) / H - 1;
            return map * board.BoardCamera.projectionMatrix;
        }
        private void EnsureTarget()
        {
            int w = Mathf.Max(16, Screen.width), h = Mathf.Max(16, Screen.height);
            if (target != null && target.width == w && target.height == h) return;
            if (target != null) { cam.targetTexture = null; target.Release(); Destroy(target); }
            target = new RenderTexture(w, h, 24) { name = "Prologue View", antiAliasing = 4 };
            target.Create(); cam.targetTexture = target; introView.texture = target;
            PlaceBossAndCrown();
        }

        // ---------------------------------------------------------------- canvas layer: view, void, letterbox, prompt
        private void BuildLayer()
        {
            layer = PrototypeView.MakeRect(view.CanvasRect, "Prologue Layer", Vector2.zero, Vector2.zero); UiKit.Stretch(layer);
            voidCover = UiKit.FullScreen(layer, "Void", Color.black);
            // The whole-board world (A5-B), above the void; without it the void alone stands for it.
            if (view.Art.HasPrologueBackground)
            {
                var whole = PrototypeView.MakeRect(layer, "Whole Board", Vector2.zero, Vector2.zero); UiKit.Stretch(whole);
                wholeBoard = PrototypeView.BuildBackgroundLayers(whole, view.Art.prologueBackgroundLayers, "Whole Board Layer");
            }
            introView = PrototypeView.MakeRect(layer, "Prologue View", Vector2.zero, Vector2.zero).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            UiKit.Stretch(introView.rectTransform); introView.raycastTarget = false;
            flash = UiKit.FullScreen(layer, "Crack Flash", Color.white);
            barTop = Bar("Letterbox Top", 1); barBottom = Bar("Letterbox Bottom", 0);
            var art = view.Art;
            var font = UiFonts.Korean(art.screenFont != null ? art.screenFont : art.menuFont, view.LatinFont);
            BuildPrompt();
            skipHintGroup = Letterbox.MakeSkipHint(barBottom.rectTransform, font, art.skipKeyIcon);
            contentGroup = Group(view.ContentRect);
            if (view.BossPortrait != null) bossGroup = Group((RectTransform)view.BossPortrait.transform);
            layer.gameObject.SetActive(false);
        }
        /// <summary>
        /// The J prompt on a card like the pause screen's, so it reads over any part of the board. 5 px in the 1920 frame is
        /// about 4 on this 1600 canvas.
        /// </summary>
        private void BuildPrompt()
        {
            prompt = new KeyPromptCard(layer, "Prompt", view.Art, view.LatinFont, 84, 40, 36);
            // The J of '현을 뜯는다' is the delivered key art (ArtSet.promptJKeyIcon); without it, the plain keycap.
            prompt.SetKeyIcon("J", view.Art.promptJKeyIcon);
        }
        private void RenderLayer(float s)
        {
            // The board is whole and the world around it empty until the string tears; then it cracks into the battle's
            // world of floating debris (A5-B; placeholder until the "whole board" background set exists).
            UiKit.SetAlpha(voidCover, 1 - Smooth(s, TearStory, TearStory + 1.6f));
            // Under the flash the whole board gives way layer by layer, front layers first and the opaque back last, to the
            // battle's broken twins underneath.
            for (int i = 0; wholeBoard != null && i < wholeBoard.Length; i++)
            {
                if (wholeBoard[i] == null) continue;
                float start = TearStory + .12f * (wholeBoard.Length - 1 - i);
                UiKit.SetAlpha(wholeBoard[i], 1 - Smooth(s, start, start + 1.2f));
            }
            UiKit.SetAlpha(flash, s >= TearStory ? .75f * Mathf.Exp(-(s - TearStory) * 3.5f) : 0);
            // The letterbox is the king's board, with no control. It lifts on the handover.
            // With the tutorial next the bars stay: its letterbox takes over at the same height and narrows from there.
            float bars = s < Handover || game.TutorialFollowsPrologue ? Smooth(s, 0, 2) : 1 - Smooth(s, Handover, Handover + 1.5f);
            var size = layer.rect.size;
            float bar = Mathf.Max((size.y - size.x / CutscenePlayer.Aspect) / 2, size.y * .06f);
            barTop.rectTransform.sizeDelta = barBottom.rectTransform.sizeDelta = new Vector2(0, bar);
            barTop.rectTransform.anchoredPosition = new Vector2(0, bar * (1 - bars));
            barBottom.rectTransform.anchoredPosition = new Vector2(0, -bar * (1 - bars));
            skipHintGroup.alpha = Letterbox.SkipHintOpacity * bars;
            // The handover: the battle's own picture comes up over one beat while the prologue's goes.
            float handover = Smooth(s, Handover + 1, End - .15f);
            board.BoardCamera.enabled = handover > 0;
            SetGroups(handover);
            introView.color = new Color(1, 1, 1, 1 - handover);
            board.CellOutline.gameObject.SetActive(handover > .5f);
            // The one prompt: J, while the loop waits for it (R7-A: the only words in the prologue).
            bool waiting = s >= IntroTimeline.LoopStart && s < TearStory && !Torn;
            if (!waiting) prompt.Hide();
            else
            {
                if (!prompt.Visible) prompt.Show("J", "현을 뜯는다");
                // The keycap kicks on every beat of the waiting bar.
                prompt.Pulse(s % 1);
                // Beside the knight's hand on the lowest string; the intro camera renders at screen size, so its screen point is a screen point.
                var screen = cam.WorldToScreenPoint(world.TransformPoint(board.PlayerTransform.localPosition + new Vector3(0, .6f, 0)));
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var local))
                {
                    // Kept inside the letterbox's picture, clear of its edges.
                    var card = prompt.Size;
                    float limitX = size.x * .5f - card.x * .5f - 40, limitY = size.y * .5f - bar - card.y * .5f - 24;
                    prompt.Rect.anchoredPosition = new Vector2(Mathf.Clamp(local.x + 60 + card.x * .5f, -limitX, limitX), Mathf.Clamp(local.y, -limitY, limitY));
                }
            }
        }
        private void SetGroups(float alpha)
        {
            if (contentGroup != null) contentGroup.alpha = alpha;
            if (bossGroup != null) bossGroup.alpha = alpha;
        }

        private UnityEngine.UI.Image Bar(string name, float edge)
        {
            var rect = PrototypeView.MakeRect(layer, name, Vector2.zero, Vector2.zero);
            rect.anchorMin = new Vector2(0, edge); rect.anchorMax = new Vector2(1, edge); rect.pivot = new Vector2(.5f, edge);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>(); image.color = Color.black; image.raycastTarget = false;
            return image;
        }
        private static CanvasGroup Group(RectTransform rect)
        {
            var group = rect.GetComponent<CanvasGroup>();
            if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();
            return group;
        }
        private void OnDestroy()
        {
            if (target != null) { if (cam != null) cam.targetTexture = null; target.Release(); Destroy(target); }
            foreach (var item in resources) if (item != null) Destroy(item);
        }
    }
}
