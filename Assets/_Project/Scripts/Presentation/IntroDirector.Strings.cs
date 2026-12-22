using System.Collections.Generic;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // The binding strings, the sword, the lanes and the tuning keys.
    public sealed partial class IntroDirector
    {
        // ---------------------------------------------------------------- the binding strings, the sword and the lanes
        private LineRenderer[] strings, stringUnders, lanes;
        // The six as on a guitar, as thin as real strings beside the tuning keys: an acoustic set (.012-.053 in) at the
        // keys' scale, index 5 (the low E by the knight's hand) the thickest; the four lowest wound (a wire wrapped round
        // the core, as in the reference photo), the two highest plain. Never under MinPixels on screen, so the far ones
        // stay a fine unbroken line instead of flickering.
        private static readonly float[] Gauges = { .0048f, .0063f, .0095f, .0127f, .0166f, .021f };
        private const float MinPixels = 1.5f;
        private static bool Wound(int i) => i >= 2;
        // Each string's nickel steel (Resources/PrologueString.shader); without the shader, a plain steel-grey line.
        private Material[] stringSteel;
        private static readonly Color Steel = new Color(.78f, .79f, .81f);
        // Where each string is fixed to the board: a guitar's tuning key (the chrome wing on its shaft, Fender-style) stuck
        // into it, its wing turned to the bind shot's camera, a soft shadow at its foot.
        private Transform[] tuners, tunerKeys, tunerShadows;
        private Transform leftCuff, rightCuff;
        private const float CuffRadius = .034f, CuffDepth = 1.2f;
        // Ankle centres measured on the fitted knight, in player space.
        private static readonly Vector3 LeftAnkle = new Vector3(-.087f, .282f, -.046f);
        private static readonly Vector3 RightAnkle = new Vector3(.020f, .282f, -.046f);
        private Material[] tunerShadowMaterials;
        private Vector3[] tunerRests;
        // The key's size (1: a wing about a quarter of a square wide) and its shaft: the string ends on the shaft this high,
        // on the side facing the knight.
        private const float KeyScale = 1.2f, StemRadius = .022f, StringOnStem = .05f, ShadowAlpha = .55f;
        // The keys are hammered in, all six at once, on the beat after the knight is slammed down: they come in from above
        // the frame at KeyAppear, gathering speed, and strike the board on KeySlam.
        private const float KeyAppear = Pinned + .72f, KeySlam = Pinned + 1, SlamHeight = 2.4f;
        /// <summary>The blow of the keys striking the board: 1 on the strike, dying away over half a beat.</summary>
        private static float SlamBlow(float s) => s >= KeySlam ? Mathf.Exp(-(s - KeySlam) * 7) : 0;
        private static readonly Vector3 BindCamera = new Vector3(4.8f, 1.6f, -6.8f);
        private const string StringShader = "Hidden/String As a Sword/Prologue String", ChromeShader = "Hidden/String As a Sword/Prologue Chrome";
        private static readonly int WoundId = Shader.PropertyToID("_Wound"), LengthId = Shader.PropertyToID("_Length"),
            WidthId = Shader.PropertyToID("_Width"), GlowId = Shader.PropertyToID("_Glow"), TintId = Shader.PropertyToID("_Tint"),
            BlurId = Shader.PropertyToID("_Blur"), ReflectanceId = Shader.PropertyToID("_F0");
        // One string's points, shared by the string and its dark under-line.
        private readonly Vector3[] stringPoints = new Vector3[Segments + 1];
        private LineRenderer blade;
        private Transform sword;
        private Vector3[] kingBase, anchors;
        private const int Segments = 32;
        private static readonly float[] LaneZ = { -1.6f, -.8f, 0, .8f, 1.6f };
        /// <summary>
        /// The story beat lane <paramref name="j"/> starts out from the board (the lowest first): on the eighth notes from the
        /// lanes' downbeat, each with its bass note.
        /// </summary>
        private static float LaneStart(int j) => Lanes + (4 - j) * .5f;
        private void BuildStrings()
        {
            var parent = new GameObject("Strings").transform; parent.SetParent(root, false);
            strings = new LineRenderer[6]; stringUnders = new LineRenderer[6]; stringSteel = new Material[6];
            var nickel = Shader.Find(StringShader);
            for (int i = 0; i < 6; i++)
            {
                // A faint dark line under each string, its shadow on the board, so it reads on the white squares too.
                stringUnders[i] = MakeLine(parent, "String Under " + (i + 1), Segments + 1, .08f);
                strings[i] = MakeLine(parent, "String " + (i + 1), Segments + 1, Gauges[i]);
                stringUnders[i].sortingOrder = 3; strings[i].sortingOrder = 4;
                // Stretched along the string: the shader counts the windings from its length.
                strings[i].textureMode = LineTextureMode.Stretch;
                if (nickel == null) { strings[i].sharedMaterial.color = Steel; continue; }
                var metal = new Material(nickel) { name = "Prologue String " + (i + 1) };
                metal.SetFloat(WoundId, Wound(i) ? 1 : 0); resources.Add(metal);
                strings[i].sharedMaterial = stringSteel[i] = metal;
            }
            // Where the six strings come from (under the king) and where they pin the knight to the board around g1. #6 (index
            // 5) is the lowest, by the knight's hand: the one it tears.
            kingBase = new Vector3[6]; for (int i = 0; i < 6; i++) kingBase[i] = new Vector3(-1.5f + .6f * i, .45f, 5.6f);
            // Close round g1 and low, so the strings press the knight down by its legs.
            anchors = new[] { new Vector3(1.3f, .02f, -3.3f), new Vector3(1.6f, .02f, -2.4f), new Vector3(2.4f, .02f, -2.2f),
                new Vector3(3.3f, .02f, -2.5f), new Vector3(1.9f, .02f, -3.95f), new Vector3(3.6f, .02f, -3.4f) };
            BuildTuners(parent);
            lanes = new LineRenderer[10];
            for (int i = 0; i < 10; i++) lanes[i] = MakeLine(parent, "Lane " + i, 2, i % 5 == 2 ? .05f : .035f);
            blade = MakeLine(parent, "String Blade", 2, .035f);
            if (view.Art.swordPrefab != null)
            {
                sword = Instantiate(view.Art.swordPrefab, parent, false).transform; sword.name = "Sword";
                sword.gameObject.SetActive(false);
            }
        }
        // A taut string rings at about 16 Hz (11 swings a beat at 87 BPM) and dies away over a beat and a half: a guitar's
        // "ding", not a rubber band's wobble. Its swing is at most about its own width or two, as on a real string.
        private const float RingSwings = 11, RingDecay = 2.1f;
        /// <summary>
        /// How far string <paramref name="i"/> swings at story beat <paramref name="s"/>, in its first two partials (the
        /// whole string, and each half against the other; StringCurve lays them along it). Each pluck sets it ringing from
        /// rest and it dies away; between plucks it is still. Plucks: shot at the knight, drawn taut on its key, the two
        /// struggles, and for the lowest, taken taut into the knight's hand, the strain at each waiting bar (32, so the
        /// bar repeats without a jump: what rang before has died away by then) and the tear, which the others answer faintly.
        /// </summary>
        private static (float first, float second) Ring(int i, float s)
        {
            float first = 0, second = 0, phase = i * 1.7f;
            void Pluck(float at, float strength)
            {
                if (s < at) return;
                float d = s - at, fade = strength * Mathf.Exp(-RingDecay * d), swing = Mathf.PI * 2 * RingSwings * d;
                first += fade * Mathf.Sin(swing + phase * .3f);
                second += .3f * fade * Mathf.Sin(2 * swing + phase);
            }
            Pluck(Caught, .018f);
            Pluck(KeySlam, .025f);
            foreach (float t in Struggles) Pluck(t + StruggleCatch, .02f);
            if (i == 5)
            {
                Pluck(Glow + 1.5f, .01f);
                Pluck((float)IntroTimeline.LoopStart, .012f);
                Pluck(TearStory, .03f);
            }
            else Pluck(TearStory, .007f);
            return (first, second);
        }
        private void BuildCuffs(Transform parent, Material chrome)
        {
            // A hollow steel band with a small bevel on each rim.
            var band = Turned(new[] {
                V(.0275f, -.021f), V(.032f, -.021f), V(CuffRadius, -.019f),
                V(CuffRadius, .019f), V(.032f, .021f), V(.0275f, .021f), V(.0275f, -.021f)
            }, 48);
            resources.Add(band);
            leftCuff = MakeMesh(parent, "Left Ankle Cuff", band, chrome).transform;
            rightCuff = MakeMesh(parent, "Right Ankle Cuff", band, chrome).transform;
            leftCuff.gameObject.SetActive(false);
            rightCuff.gameObject.SetActive(false);
        }

        private void RenderStrings(float s)
        {
            var player = board.PlayerTransform;
            var knight = player.localPosition;
            var hand = knight + new Vector3(.18f, .62f, -.05f);
            void PlaceCuff(Transform cuff, Vector3 ankle, int lastString)
            {
                cuff.localPosition = knight + player.localRotation * Vector3.Scale(ankle, player.localScale);
                cuff.localRotation = player.localRotation;
                cuff.localScale = new Vector3(1, player.localScale.y, CuffDepth);
                cuff.gameObject.SetActive(s >= Caught + .4f && s < LaneStart(lastString) - .5f);
            }
            PlaceCuff(leftCuff, LeftAnkle, 0);
            PlaceCuff(rightCuff, RightAnkle, 2);
            float glow = Smooth(s, Glow, Glow + 1.5f);
            // The board length one pixel covers per unit of distance from the camera, now.
            float pixel = 2f / (cam.projectionMatrix.m11 * target.height);
            for (int i = 0; i < 6; i++)
            {
                var line = strings[i];
                bool torn = i == 5, hidden = s < Caught || (torn && s >= TearStory + 1.5f) || (!torn && s >= LaneStart(i) + .6f);
                line.gameObject.SetActive(!hidden); stringUnders[i].gameObject.SetActive(!hidden);
                if (hidden) { tuners[i].gameObject.SetActive(false); tunerShadows[i].gameObject.SetActive(false); continue; }
                // The key first, since the string ends on it: hammered in with the string's end, gone when the string
                // tears (the lowest) or lets go to become its lane (the others).
                float held = torn ? 1 - Smooth(s, TearStory, TearStory + .3f) : 1 - Smooth(s, LaneStart(i) - .5f, LaneStart(i) - .3f), lane = 0;
                PlaceTuner(i, held, s);
                // Taut, it rings when plucked and is otherwise still (Ring).
                var (first, second) = Ring(i, s);
                var end = s < Pinned + 2 ? TunerExit(i) : tunerRests[i];
                var b = Vector3.Lerp(kingBase[i], end, Smooth(s, Pinned + .1f, KeyAppear));
                // Three keys per ankle. Intersect the string with the oval band in its own space.
                var cuff = i == 0 || i == 1 || i == 4 ? leftCuff : rightCuff;
                var radial = Quaternion.Inverse(cuff.localRotation) * (b - cuff.localPosition);
                radial.y = 0;
                radial.z /= CuffDepth;
                var a = cuff.localPosition + cuff.localRotation * Vector3.Scale(radial.normalized * CuffRadius, cuff.localScale);
                if (s < Caught + .4f)
                {
                    float u = 1 - Mathf.Pow(1 - Mathf.Clamp01((s - Caught) / .4f), 3);
                    a = Vector3.Lerp(kingBase[i], a, u);
                }
                float alpha = .95f, width;
                if (torn)
                {
                    // Lit, it stays the steel string it is, held up in the knight's hand until it becomes the sword.
                    width = Gauges[i];
                    // Lit, the knight takes it up from its legs into its hand and holds it taut.
                    a = Vector3.Lerp(a, hand, glow);
                    if (s >= TearStory)
                    {
                        // Torn: it comes off its key, whips up into the knight's hand and straightens into the blade.
                        float u = Mathf.Clamp01((s - TearStory) / 1.5f);
                        b = Vector3.Lerp(tunerRests[i], hand + Vector3.up * .9f, 1 - Mathf.Pow(1 - u, 3));
                        first *= 1 - u; second *= 1 - u;
                    }
                }
                else
                {
                    // The lit string is the brightest thing on screen; the others step back until the tear.
                    float back = glow * (1 - .5f * Smooth(s, TearStory, TearStory + 1));
                    alpha = Mathf.Lerp(.95f, .3f, back); width = Gauges[i] * Mathf.Lerp(1, .72f, glow);
                    // Then each lets go of the knight and the board and lies straight across the board as its lane,
                    // whitening into it.
                    float start = LaneStart(i), slide = Smooth(s, start - .5f, start);
                    a = Vector3.Lerp(a, new Vector3(4.45f, .03f, LaneZ[i]), slide);
                    b = Vector3.Lerp(b, new Vector3(-4.45f, .03f, LaneZ[i]), slide);
                    first *= 1 - slide; second *= 1 - slide;
                    alpha *= 1 - Smooth(s, start, start + .6f);
                    lane = slide;
                }
                StringCurve(stringPoints, a, b, first, second);
                width = Mathf.Max(width, MinPixels * pixel * Vector3.Distance(cam.transform.localPosition, (a + b) * .5f));
                line.SetPositions(stringPoints); SetLineColor(line, new Color(1, 1, 1, alpha));
                line.widthMultiplier = width;
                var metal = stringSteel[i];
                if (metal != null)
                {
                    metal.SetFloat(LengthId, Vector3.Distance(a, b)); metal.SetFloat(WidthId, width);
                    // Only the strings becoming lanes whiten into them; the lit one keeps its steel.
                    metal.SetFloat(GlowId, torn ? 0 : lane);
                }
                else line.sharedMaterial.color = Color.Lerp(Steel, Color.white, torn ? 0 : lane);
                stringUnders[i].SetPositions(stringPoints); SetLineColor(stringUnders[i], new Color(0, 0, 0, alpha * .3f));
                stringUnders[i].widthMultiplier = width * 1.8f;
            }
            // The lanes start out from the board's edges, lowest first; they fade into the lane art at the handover.
            float fadeOut = 1 - Smooth(s, Handover + .6f, End - .2f);
            for (int i = 0; i < 10; i++)
            {
                int j = i % 5; float side = i < 5 ? -1 : 1;
                float length = 30 * (1 - Mathf.Pow(1 - Mathf.Clamp01((s - LaneStart(j)) / 2.6f), 3));
                var lane = lanes[i];
                lane.gameObject.SetActive(length > .01f && fadeOut > .01f); if (!lane.gameObject.activeSelf) continue;
                lane.SetPosition(0, new Vector3(side * 4.45f, .03f, LaneZ[j]));
                lane.SetPosition(1, new Vector3(side * (4.45f + length), .03f, LaneZ[j]));
                SetLineColor(lane, new Color(1, 1, 1, (j == 2 ? .8f : .5f) * fadeOut));
            }
            // The torn string becomes the sword in the knight's hand: the string straightens into the blade from the hand out,
            // with a white flash along it. Facing the king it is raised at him; it is put away for the battle.
            float raise = Smooth(s, Face, Face + 1.2f) * (1 - Smooth(s, Settle, Settle + 1.5f));
            var pose = Quaternion.AngleAxis(50 * raise, Vector3.right) * Quaternion.AngleAxis(-14, Vector3.forward);
            Vector3 up = pose * Vector3.up;
            float drawn = Smooth(s, TearStory + 1.35f, TearStory + 1.75f) * (1 - Smooth(s, Handover, Handover + .8f));
            if (sword != null)
            {
                sword.gameObject.SetActive(drawn > .001f);
                sword.localPosition = hand; sword.localRotation = pose;
                sword.localScale = new Vector3(1, drawn, 1);
            }
            // Without the model the line is the blade; with it, the line is only the flash of the string becoming it.
            float glint = sword == null ? (s >= TearStory + 1.4f ? Smooth(s, TearStory + 1.3f, TearStory + 1.6f) * (1 - Smooth(s, Handover, Handover + .8f)) : 0)
                : Smooth(s, TearStory + 1.3f, TearStory + 1.5f) * (1 - Smooth(s, TearStory + 1.6f, TearStory + 2.4f));
            blade.gameObject.SetActive(glint > .001f);
            if (glint > .001f) { blade.SetPosition(0, hand); blade.SetPosition(1, hand + up * .95f); SetLineColor(blade, new Color(1, 1, 1, glint)); }
        }

        // ---------------------------------------------------------------- the tuning keys stuck in the board
        // The wing of a Fender-style key, seen face on (x across, y up, from the top of the shaft): a narrow neck flaring to
        // a wide, slightly domed top with rounded corners. The right half, bottom to top; the left mirrors it.
        private static readonly Vector2[] WingHalf =
        {
            new Vector2(.028f, .100f), new Vector2(.036f, .112f), new Vector2(.060f, .124f), new Vector2(.092f, .140f),
            new Vector2(.112f, .158f), new Vector2(.121f, .178f), new Vector2(.123f, .198f), new Vector2(.119f, .214f),
            new Vector2(.106f, .225f), new Vector2(.080f, .231f), new Vector2(.040f, .234f),
        };
        /// <summary>
        /// One tuning key per string, at its anchor round g1: the chrome wing of a guitar's tuning key on its short shaft,
        /// stuck into the board, the wing turned to the bind shot's camera. The wing is a flat piece with a rounded rim and
        /// faces domed a little, as on a Fender key; the shaft has a collar under it. A soft shadow lies at its foot.
        /// </summary>
        private void BuildTuners(Transform parent)
        {
            var chromeShader = Shader.Find(ChromeShader);
            Material chrome;
            if (chromeShader != null)
            {
                chrome = new Material(chromeShader);
                chrome.SetColor(TintId, new Color(.95f, .96f, .98f)); chrome.SetFloat(BlurId, .05f); chrome.SetFloat(ReflectanceId, .74f);
            }
            else
            {
                // Without the shader: URP's Lit as a dull metal (with reflections off, a polished one reads black).
                chrome = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                chrome.SetColor("_BaseColor", new Color(.7f, .72f, .76f)); chrome.SetFloat("_Metallic", 0); chrome.SetFloat("_Smoothness", .6f);
            }
            chrome.name = "Prologue Tuning Key"; resources.Add(chrome);
            // The shaft, sunk a little into the board, with its collar; the wing on top of it.
            var stem = Turned(new[] { V(0, -.03f), V(StemRadius, -.03f), V(StemRadius, .084f), V(.036f, .088f), V(.038f, .096f), V(.034f, .104f), V(0, .104f) }, 24);
            var outline = new List<Vector2>(WingHalf) { new Vector2(0, .235f) };
            for (int k = WingHalf.Length - 1; k >= 0; k--) outline.Add(new Vector2(-WingHalf[k].x, WingHalf[k].y));
            var wing = Slab(outline.ToArray(), .07f, .024f, .008f);
            var shadow = ShadowQuad(.16f);
            var shadowTexture = SoftSpot();
            resources.Add(stem); resources.Add(wing); resources.Add(shadow);
            tuners = new Transform[6]; tunerKeys = new Transform[6]; tunerShadows = new Transform[6];
            tunerShadowMaterials = new Material[6]; tunerRests = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                var tuner = tuners[i] = new GameObject("Tuning Key " + (i + 1)).transform; tuner.SetParent(parent, false);
                // The key turns about its shaft (the tuner's y); at rest its wing faces the bind shot's camera.
                var key = tunerKeys[i] = new GameObject("Key").transform; key.SetParent(tuner, false);
                MakeMesh(key, "Shaft", stem, chrome);
                MakeMesh(key, "Wing", wing, chrome);
                var spot = tunerShadows[i] = MakeMesh(parent, "Tuning Key Shadow " + (i + 1), shadow, tunerShadowMaterials[i] = Flat(Color.black, shadowTexture)).transform;
                spot.GetComponent<MeshRenderer>().sortingOrder = 2;
                spot.localPosition = new Vector3(anchors[i].x, .012f, anchors[i].z); spot.localScale = Vector3.one * KeyScale;
                tuner.localPosition = TunerBase(i); tuner.localScale = Vector3.one * KeyScale;
                tuner.gameObject.SetActive(false); spot.gameObject.SetActive(false);
                tunerRests[i] = TunerExit(i);
            }
            BuildCuffs(parent, chrome);
        }
        private Vector3 TunerBase(int i) => new Vector3(anchors[i].x, -.01f, anchors[i].z);
        /// <summary>Where string <paramref name="i"/> ends on its key's shaft now, in the strings' space.</summary>
        private Vector3 TunerExit(int i)
        {
            var tuner = tuners[i];
            var toKnight = Cell("g1") - anchors[i]; toKnight.y = 0;
            return tuner.localPosition + Vector3.up * (StringOnStem * tuner.localScale.y) + toKnight.normalized * (StemRadius * tuner.localScale.x);
        }
        /// <summary>
        /// Key <paramref name="i"/> at story beat <paramref name="s"/>, <paramref name="held"/> 1 while its string holds and
        /// 0 once it has let go. No turning: it comes down from above the frame on the string's end, faster and faster,
        /// and is hammered into the board on KeySlam, driven a little past its seat by the blow; its shadow gathers under
        /// it as it falls. When its string lets go it sinks back into the board.
        /// </summary>
        private void PlaceTuner(int i, float held, float s)
        {
            var tuner = tuners[i];
            bool shown = s >= KeyAppear && held > .01f;
            tuner.gameObject.SetActive(shown); tunerShadows[i].gameObject.SetActive(shown);
            float fall = Mathf.Clamp01((s - KeyAppear) / (KeySlam - KeyAppear));
            float height = SlamHeight * (1 - fall * fall) - .045f * SlamBlow(s) - .3f * KeyScale * (1 - held);
            tuner.localPosition = TunerBase(i) + Vector3.up * height;
            var facing = BindCamera - anchors[i]; facing.y = 0;
            tunerKeys[i].localRotation = Quaternion.LookRotation(facing);
            tunerShadows[i].localScale = Vector3.one * (KeyScale * Mathf.Lerp(1.8f, 1, fall));
            SetAlpha(tunerShadowMaterials[i], ShadowAlpha * fall * fall * held);
        }
    }
}
