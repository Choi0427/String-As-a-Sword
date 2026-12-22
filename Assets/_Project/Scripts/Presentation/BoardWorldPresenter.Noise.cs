using System.Linq;
using UnityEngine;

namespace StringAsASword.Presentation
{
    // Noise pickups, their overlay above the HUD, and the ending's white world with its last noise.
    public sealed partial class BoardWorldPresenter
    {
        // Canvas size of the view the white world is shown in; its render target takes this shape instead of the board view's.
        private Vector2 whiteWorldView;
        /// <summary>
        /// After the burst: nothing but white, the knight, and one noise at the given board position, shown in a view of
        /// <paramref name="viewSize"/>. Its width only adds to the sides: the field of view is vertical.
        /// </summary>
        public void EnterWhiteWorld(Vector3 noiseAt, Vector2 viewSize)
        {
            if (whiteWorld) return;
            whiteWorld = true; whiteWorldView = viewSize; EndingNoiseFade = 1;
            foreach (Transform child in world.transform)
            {
                if (child == player || child.GetComponent<Camera>() != null || child.GetComponent<Light>() != null || !child.gameObject.activeSelf) continue;
                child.gameObject.SetActive(false); hiddenForWhite.Add(child.gameObject);
            }
            BoardCamera.backgroundColor = Color.white;
            if (endingNoise == null) endingNoise = BuildEndingNoise();
            endingNoise.localPosition = noiseAt; endingNoise.gameObject.SetActive(true);
        }
        private void LeaveWhiteWorld()
        {
            if (!whiteWorld) return;
            whiteWorld = false; EndingNoiseFade = 1;
            foreach (var item in hiddenForWhite) if (item != null) item.SetActive(true);
            shownBreak = shownBurst = -1;
            hiddenForWhite.Clear();
            endingNoise.gameObject.SetActive(false);
            ResetVoid();
        }
        private Transform BuildEndingNoise()
        {
            if (art.noisePrefab != null) { var made = Instantiate(art.noisePrefab, world.transform, false).transform; made.name = "Ending Noise"; return made; }
            // The same picture the knight picks up in battle, floating and swaying the same way (the slot after the pickups).
            if (noiseSprites != null) { var made = BuildNoiseSprite(EndingNoiseSlot); made.name = "Ending Noise"; return made; }
            // The battle's wave silhouette in near-black: the one thing left on the white.
            var ink = Material(new Color(.07f, .07f, .08f));
            var item = new GameObject("Ending Noise").transform; item.SetParent(world.transform, false);
            var wave = new GameObject("Wave Silhouette").transform; wave.SetParent(item, false);
            wave.localRotation = Quaternion.Euler(Elevation, 0, 0);
            Box("Wave", wave, new Vector3(0, .25f, 0), new Vector3(.65f, .055f, .10f), ink);
            for (int j = 0; j < 3; j++)
                Box($"WaveBar{j}", wave, new Vector3((j - 1) * .20f, .25f, 0), new Vector3(.075f, j == 1 ? .58f : .32f, .12f), ink);
            foreach (var renderer in item.GetComponentsInChildren<Renderer>()) renderer.sharedMaterials = new[] { ink, ink };
            return item;
        }
        /// <summary>
        /// The noise layer's view, drawn over everything in the battle HUD under <paramref name="parent"/>. Build it after the
        /// HUD it must cover; it follows the board view's place, size, shake and tint every frame.
        /// </summary>
        public void BuildNoiseOverlay(RectTransform parent)
        {
            var rect = new GameObject("Noise Overlay", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            noiseOverlay = rect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            noiseOverlay.texture = noiseTexture; noiseOverlay.raycastTarget = false;
            var shader = Shader.Find("StringAsASword/UI/NoiseOverlay");
            if (shader != null) { var material = new Material(shader) { name = "Noise Overlay" }; resources.Add(material); noiseOverlay.material = material; }
            SyncNoiseOverlay();
        }
        private void SyncNoiseCamera()
        {
            noiseCamera.orthographic = BoardCamera.orthographic; noiseCamera.orthographicSize = BoardCamera.orthographicSize;
            noiseCamera.fieldOfView = BoardCamera.fieldOfView;
            noiseCamera.nearClipPlane = BoardCamera.nearClipPlane; noiseCamera.farClipPlane = BoardCamera.farClipPlane;
            // The death close-up draws the knight alone.
            noiseCamera.enabled = BoardCamera.enabled && !KnightIsolated;
        }
        private void SyncNoiseOverlay()
        {
            if (noiseOverlay == null) return;
            var board = (RectTransform)transform; var rect = noiseOverlay.rectTransform;
            bool shown = isActiveAndEnabled && boardOutput.enabled && !KnightIsolated;
            if (noiseOverlay.gameObject.activeSelf != shown) noiseOverlay.gameObject.SetActive(shown);
            if (!shown) return;
            // Same parent as the board view in the battle HUD; otherwise match it through world space.
            if (rect.parent == board.parent)
            {
                rect.anchorMin = board.anchorMin; rect.anchorMax = board.anchorMax; rect.pivot = board.pivot;
                rect.anchoredPosition = board.anchoredPosition; rect.sizeDelta = board.sizeDelta;
                rect.localRotation = board.localRotation; rect.localScale = board.localScale;
            }
            else
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = board.pivot;
                rect.position = board.position; rect.rotation = board.rotation;
                rect.sizeDelta = board.rect.size; rect.localScale = Vector3.one;
                var scale = board.lossyScale; var parentScale = rect.parent.lossyScale;
                rect.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, 1);
            }
            noiseOverlay.color = boardOutput.color;
        }
        private void BuildNoise()
        {
            var noiseMaterial = Material(new Color(.28f, .96f, .74f));
            var dormantMaterial = art.noisePrefab != null ? art.noiseDormantMaterial : Material(new Color(.26f, .34f, .32f));
            pickups = new Transform[game.Stage.MaxActiveNoise]; pickupRenderers = new Renderer[pickups.Length][];
            pickupActive = new Material[pickups.Length][][]; pickupDormant = new Material[pickups.Length][][];
            for (int i = 0; i < pickups.Length; i++)
            {
                Transform item;
                if (art.noisePrefab != null) { item = Instantiate(art.noisePrefab, world.transform, false).transform; item.name = $"Noise_{i}"; }
                else if (art.noiseSprite != null)
                {
                    item = BuildNoiseSprite(i);
                    pickups[i] = item;
                    // Tinted per frame instead of swapping materials, so the sprite keeps its sprite material.
                    pickupRenderers[i] = new Renderer[0]; pickupActive[i] = pickupDormant[i] = new Material[0][];
                    item.gameObject.SetActive(false);
                    continue;
                }
                else
                {
                    item = new GameObject($"Noise_{i}").transform; item.SetParent(world.transform, false);
                    var wave = new GameObject("Wave Silhouette").transform; wave.SetParent(item, false);
                    wave.localRotation = Quaternion.Euler(Elevation, 0, 0);
                    Box("Wave", wave, new Vector3(0, .25f, 0), new Vector3(.65f, .055f, .10f), noiseMaterial);
                    for (int j = 0; j < 3; j++)
                        Box($"WaveBar{j}", wave, new Vector3((j - 1) * .20f, .25f, 0), new Vector3(.075f, j == 1 ? .58f : .32f, .12f), noiseMaterial);
                    Frame(item, .64f, -.075f, .025f, noiseMaterial);
                    foreach (var renderer in item.GetComponentsInChildren<Renderer>()) renderer.sharedMaterials = new[] { noiseMaterial, noiseMaterial };
                }
                pickups[i] = item;
                SetLayer(item, NoiseLayer);
                pickupRenderers[i] = item.GetComponentsInChildren<Renderer>();
                pickupActive[i] = new Material[pickupRenderers[i].Length][]; pickupDormant[i] = new Material[pickupRenderers[i].Length][];
                for (int r = 0; r < pickupRenderers[i].Length; r++)
                {
                    pickupActive[i][r] = pickupRenderers[i][r].sharedMaterials;
                    pickupDormant[i][r] = dormantMaterial == null ? pickupActive[i][r] : Enumerable.Repeat(dormantMaterial, pickupActive[i][r].Length).ToArray();
                }
                item.gameObject.SetActive(false);
            }
        }
        private static void SetLayer(Transform root, int layer)
        {
            foreach (var part in root.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = layer;
        }
        private Material BoardSpriteMaterial()
        {
            if (art.noiseMaterial != null) return art.noiseMaterial;
            if (spriteMaterial == null)
            {
                spriteMaterial = new Material(Shader.Find(NoiseShader)) { name = "Board Sprite" };
                resources.Add(spriteMaterial);
            }
            return spriteMaterial;
        }

        // The picture hovers above the cell while its shadow stays on the board.
        private Transform BuildNoiseSprite(int index)
        {
            if (noiseSprites == null)
            {
                // One slot per pickup, plus the ending's noise in the white world.
                int slots = pickups.Length + 1;
                noiseSprites = new SpriteRenderer[slots]; noiseShadows = new SpriteRenderer[slots]; noiseFloats = new Transform[slots];
                noiseBackings = new SpriteRenderer[slots]; noiseGlows = new SpriteRenderer[slots];
                spriteMaterial = BoardSpriteMaterial();
                noiseGlowSprite = GlowSprite(art.noiseSprite);
            }
            var item = new GameObject($"Noise_{index}").transform; item.SetParent(world.transform, false);
            var shadow = new GameObject("Noise Shadow", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            shadow.transform.SetParent(item, false);
            shadow.transform.localPosition = Vector3.up * .012f; shadow.transform.localRotation = Quaternion.Euler(90, 0, 0);
            shadow.sprite = ShadowSprite(); shadow.sharedMaterial = spriteMaterial; shadow.color = new Color(0, 0, 0, 0);
            var hover = new GameObject("Noise Float").transform; hover.SetParent(item, false);
            var picture = new GameObject("Noise Sprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            picture.transform.SetParent(hover, false);
            picture.sprite = art.noiseSprite; picture.sharedMaterial = spriteMaterial; picture.sortingOrder = 1;
            // Within one cell, dark backing included (1.1x the picture), whatever the picture's pixels-per-unit.
            float scale = NoiseWidth / Mathf.Max(.0001f, art.noiseSprite.bounds.size.x);
            picture.transform.localScale = Vector3.one * scale;
            // The picture is white and the tiles are light: a dark, slightly larger copy right behind it gives the line
            // an outline and a dark cloud to sit on, so it reads on any tile, not only over a darker attack mark.
            var backing = new GameObject("Noise Backing", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            backing.transform.SetParent(hover, false);
            backing.transform.localPosition = Vector3.forward * .02f; backing.transform.localScale = Vector3.one * scale * 1.1f;
            backing.sprite = art.noiseSprite; backing.sharedMaterial = spriteMaterial; backing.sortingOrder = 0;
            // A soft white outer glow that follows the picture's shape, behind the dark backing.
            if (noiseGlowSprite != null)
            {
                var glow = new GameObject("Noise Glow", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                glow.transform.SetParent(hover, false);
                glow.transform.localPosition = Vector3.forward * .04f; glow.transform.localScale = Vector3.one * scale;
                glow.sprite = noiseGlowSprite; glow.sharedMaterial = spriteMaterial; glow.sortingOrder = -1;
                noiseGlows[index] = glow;
            }
            noiseSprites[index] = picture; noiseShadows[index] = shadow; noiseFloats[index] = hover; noiseBackings[index] = backing;
            // The floating picture draws over everything; its shadow stays a board decal, under the marks and numbers.
            SetLayer(hover, NoiseLayer);
            return item;
        }
        // The picture is about .41 cells tall (pivot at its centre): at .26 it floats just clear of its own cell, low
        // enough that it reads as on that cell rather than on the one behind it. The bob stays clear of the tile too.
        private const float NoiseWidth = .85f, NoiseHover = .26f, NoiseBob = .04f;
        public const string NoiseShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        /// <summary>1 = the ending's noise fully shown, 0 = gone. The finale fades it out when the knight touches it.</summary>
        public float EndingNoiseFade { get; set; } = 1;
        public bool NoiseUsesSprite => noiseSprites != null;
        private void RenderNoiseSprite(int index, bool dormant, float fade = 1)
        {
            float time = Time.unscaledTime, wave = Mathf.Sin(time * 2.2f + index * 1.7f);
            float height = NoiseHover + NoiseBob * wave;
            var hover = noiseFloats[index];
            hover.localPosition = Vector3.up * height;
            // Face the board camera, with a slow sway so it never sits still like a decal.
            hover.rotation = BoardCamera.transform.rotation * Quaternion.Euler(0, 0, 3 * Mathf.Sin(time * 1.3f + index));
            // Higher = wider, fainter shadow; lower = tighter, darker.
            float lift = Mathf.InverseLerp(NoiseHover - NoiseBob, NoiseHover + NoiseBob, height);
            // Most of the cell, so it reads on dark tiles as well as light ones.
            noiseShadows[index].transform.localScale = new Vector3(.9f, .62f, 1) * Mathf.Lerp(.9f, 1.05f, lift);
            noiseShadows[index].color = new Color(0, 0, 0, Mathf.Lerp(.85f, .65f, lift) * (dormant ? .55f : 1) * fade);
            noiseSprites[index].color = dormant ? new Color(.42f, .42f, .42f, .7f * fade) : new Color(1, 1, 1, fade);
            noiseBackings[index].color = new Color(.03f, .03f, .035f, (dormant ? .45f : .85f) * fade);
            if (noiseGlows[index] != null) noiseGlows[index].color = new Color(1, 1, 1, (dormant ? NoiseGlowDormant : NoiseGlowAlpha) * fade);
        }
        private SpriteRenderer[] noiseSprites, noiseShadows, noiseBackings, noiseGlows;
        private int EndingNoiseSlot => pickups.Length;
        private Sprite noiseGlowSprite;
        // Outer glow: spread as a share of the picture's width, and its strength (dimmer while the noise is dormant).
        private const float NoiseGlowSpread = .14f, NoiseGlowAlpha = .9f, NoiseGlowDormant = .25f;
        /// <summary>
        /// A white glow in the shape of <paramref name="source"/>: its alpha, widened and blurred, on a canvas padded so the
        /// glow is not cut off. Same pixels-per-unit and pivot as the source, so it lines up at the same scale. The texture is
        /// read through a render texture, so it works even when the source is not marked readable.
        /// </summary>
        private Sprite GlowSprite(Sprite source)
        {
            if (source == null) return null;
            var texture = source.texture; var rect = source.textureRect;
            int w = Mathf.RoundToInt(rect.width), h = Mathf.RoundToInt(rect.height);
            if (w <= 0 || h <= 0) return null;
            var target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(rect.x, rect.y, w, h), 0, 0); read.Apply();
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
            var source32 = read.GetPixels32(); Destroy(read);

            int radius = Mathf.Max(2, Mathf.RoundToInt(w * NoiseGlowSpread)), pad = radius * 2;
            int W = w + 2 * pad, H = h + 2 * pad;
            var alpha = new float[W * H];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) alpha[(y + pad) * W + x + pad] = source32[y * w + x].a / 255f;
            // Three box blurs each way approximate a gaussian; the result is lifted so the glow is bright near the edge.
            var scratch = new float[W * H];
            for (int pass = 0; pass < 3; pass++) { BoxBlur(alpha, scratch, W, H, radius / 2 + 1, true); BoxBlur(scratch, alpha, W, H, radius / 2 + 1, false); }
            var pixels = new Color32[W * H];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(alpha[i] * 2.2f)));
            var glow = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "Noise Glow", wrapMode = TextureWrapMode.Clamp };
            glow.SetPixels32(pixels); glow.Apply(); resources.Add(glow);
            var pivot = (source.pivot - source.textureRectOffset + new Vector2(pad, pad)) / new Vector2(W, H);
            var sprite = Sprite.Create(glow, new Rect(0, 0, W, H), pivot, source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = "Noise Glow"; resources.Add(sprite);
            return sprite;
        }
        private static void BoxBlur(float[] from, float[] to, int width, int height, int radius, bool horizontal)
        {
            int lines = horizontal ? height : width, length = horizontal ? width : height;
            float scale = 1f / (2 * radius + 1);
            for (int line = 0; line < lines; line++)
            {
                int start = horizontal ? line * width : line, step = horizontal ? 1 : width;
                float sum = 0;
                for (int k = -radius; k <= radius; k++) sum += from[start + Mathf.Clamp(k, 0, length - 1) * step];
                for (int i = 0; i < length; i++)
                {
                    to[start + i * step] = sum * scale;
                    sum += from[start + Mathf.Min(i + radius + 1, length - 1) * step] - from[start + Mathf.Max(i - radius, 0) * step];
                }
            }
        }
        private Transform[] noiseFloats;
        private Material spriteMaterial;
        private static Sprite shadowSprite;
        // A soft round shadow: solid in the middle, fading to nothing over the outer part. One unit across.
        private static Sprite ShadowSprite()
        {
            if (shadowSprite != null) return shadowSprite;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = (y + .5f) / size * 2 - 1;
                    float fade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, 1, Mathf.Sqrt(dx * dx + dy * dy)));
                    texture.SetPixel(x, y, new Color(1, 1, 1, fade));
                }
            texture.Apply();
            shadowSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
            shadowSprite.hideFlags = HideFlags.HideAndDontSave;
            return shadowSprite;
        }
    }
}
