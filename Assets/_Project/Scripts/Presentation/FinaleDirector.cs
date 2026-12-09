using StringAsASword.Core;
using StringAsASword.Player;
using StringAsASword.Rhythm;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StringAsASword.Presentation
{
    /// <summary>
    /// Everything after the boss HP is emptied: the desperate king (still attacking until the finishing run), the finishing triplet (three J strikes the player performs, none can be missed) with light breaking through the
    /// centre of the board, the centre bursting open when the song ends, the white world where the knight walks freely
    /// toward one noise, the noise fading away at its touch, a short plain white, the ending picture cut in all at once,
    /// and the return to the white menu.
    /// Rules stay in BattleSession; this only reads them.
    /// </summary>
    public sealed class FinaleDirector : MonoBehaviour
    {
        public const float BurstSeconds = 2, RevealSeconds = .8f, TouchDistance = .6f;
        // The end: the picture (and its boom) eases into white, the white holds a moment, then the menu opens under the
        // same white and clears into view (MainMenuView.ArrivalFadeSeconds), so there is no cut anywhere.
        public const float ExitSeconds = 1.4f, ExitHoldSeconds = .3f;
        // The part of the burst light's radius that is solid white.
        // The solid part of the burst light, as a share of its picture's half size. The rest is halo and rays.
        private const float BloomCore = .2f;
        private const float RoamSpeed = 2.6f, RoamBounds = 4.2f, NoiseCorner = 3.2f;
        // The camera sees least at the near (bottom) edge: wide enough that the knight is whole at RoamBounds in both corners.
        private static readonly Vector2 WhiteWorldView = new Vector2(1400, 990);
        // The song plays at 0.03, so the noise stays in the same quiet range.
        private const float NoiseFar = .002f, NoiseNear = .05f, NoiseRange = 7;
        // After the touch: the noise (picture and sound) fades away, white covers everything (the knight too) and stays,
        // then the ending picture cuts in at full size with no fade or zoom, holds, and the exit white takes it.
        // Space, Enter or Esc moves on at once.
        public const float NoiseVanishSeconds = .8f, WhiteInSeconds = .5f, WhiteHoldSeconds = 2, EndingShowSeconds = 5;
        public const float EndingStart = NoiseVanishSeconds + WhiteInSeconds + WhiteHoldSeconds;

        private PrototypeGame game;
        private PrototypeView view;
        private BoardWorldPresenter board;
        private RectTransform layer;
        private UnityEngine.UI.Image flash, whiteCover, white, exitWhite;
        private UnityEngine.UI.RawImage epilogueView, bloom;
        private Texture2D bloomTexture;
        private CutscenePlayer cutscene;
        private KeyPromptCard prompt;
        private UnityEngine.UI.Image endingImage;
        private float endingAge = -1;
        private AudioSource noiseSource, boomSource;
        private AudioClip noiseClip;
        private Material noiseMaterial;
        private float flashAge = 10, epilogueAge, exitAge = -1;
        private int lastFinishHit = -1, checkedSession = -1;
        private Vector3 roam, noiseAt;
        private bool placed, entered, touched, returned;
        public float EpilogueAge => epilogueAge;
        /// <summary>Board-local position of the noise in the white world.</summary>
        public Vector3 NoisePosition => noiseAt;
        public float NoiseVolume => noiseSource.volume;
        public bool InWhiteWorld => entered;
        /// <summary>The ending picture (or, without one, the cutscene) is on screen and has not been skipped or finished.</summary>
        public bool EndingPlaying => (endingAge >= 0 && exitAge < 0) || cutscene.Playing;
        /// <summary>The ending picture is on screen (from EndingStart after the touch).</summary>
        /// <summary>The white world (knight and board view) can be seen: on screen and not fully covered by the white.</summary>
        public bool WhiteWorldVisible => epilogueView.gameObject.activeSelf && white.color.a < 1 && exitWhite.color.a < 1;
        public bool EndingShown => endingImage != null && endingImage.gameObject.activeSelf;

        public void Initialize(PrototypeGame owner, PrototypeView prototypeView)
        {
            game = owner; view = prototypeView; board = view.BoardWorld;
            layer = PrototypeView.MakeRect(view.CanvasRect, "Finale Layer", Vector2.zero, Vector2.zero);
            Stretch(layer);
            flash = FullScreen("Strike Flash", Color.white);
            whiteCover = FullScreen("White World", Color.white);
            epilogueView = PrototypeView.MakeRect(layer, "White World View", Vector2.zero, WhiteWorldView).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            epilogueView.texture = board.Texture; epilogueView.raycastTarget = false;
            // The floating noise is drawn on its own layer the board camera skips (its overlay sits in the battle HUD,
            // under this layer's white), so the white world lays that view over its own copy of the board.
            var noiseRect = PrototypeView.MakeRect((RectTransform)epilogueView.transform, "White World Noise", Vector2.zero, Vector2.zero);
            Stretch(noiseRect);
            var noiseView = noiseRect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            noiseView.texture = board.NoiseTexture; noiseView.raycastTarget = false;
            var noiseShader = Shader.Find("StringAsASword/UI/NoiseOverlay");
            if (noiseShader != null) { noiseMaterial = new Material(noiseShader) { name = "White World Noise" }; noiseView.material = noiseMaterial; }
            // The light that covers the screen grows out of the hole like a sun seen through a lens:
            // an uneven core, a soft halo, and rays of different lengths and widths at uneven angles.
            const int size = 256; const float half = (size - 1) / 2f;
            bloomTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Burst Light", wrapMode = TextureWrapMode.Clamp };
            var shape = new System.Random(5);
            float Next() => (float)shape.NextDouble();
            // The core's edge wobbles with a few slow waves around the circle.
            float[] wave = { Next() * 6.28f, Next() * 6.28f, Next() * 6.28f };
            const int rays = 17;
            var rayAngle = new float[rays]; var rayLength = new float[rays]; var rayWidth = new float[rays];
            for (int i = 0; i < rays; i++)
            {
                rayAngle[i] = (i + Next() * .9f) / rays * 6.2832f;
                bool major = i % 3 == 0;
                rayLength[i] = major ? .8f + .2f * Next() : .4f + .35f * Next();
                rayWidth[i] = major ? .035f + .025f * Next() : .012f + .02f * Next();
            }
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x - half, y - half) / half;
                float d = p.magnitude, angle = Mathf.Atan2(p.y, p.x);
                float core = BloomCore * (1 + .16f * Mathf.Sin(2 * angle + wave[0]) + .1f * Mathf.Sin(3 * angle + wave[1]) + .07f * Mathf.Sin(5 * angle + wave[2]));
                float light = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(core * .8f, core * 1.5f, d));
                float halo = Mathf.SmoothStep(1, 0, d / (core * 3)); light = Mathf.Max(light, .45f * halo * halo);
                for (int i = 0; i < rays; i++)
                {
                    // A ray is widest at the core and runs out to a point.
                    float along = d * Mathf.Cos(angle - rayAngle[i]), across = Mathf.Abs(d * Mathf.Sin(angle - rayAngle[i]));
                    if (along <= 0 || along >= rayLength[i]) continue;
                    float taper = 1 - along / rayLength[i];
                    light = Mathf.Max(light, Mathf.SmoothStep(1, 0, across / (rayWidth[i] * taper + .002f)) * Mathf.Sqrt(taper));
                }
                pixels[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01(light));
            }
            bloomTexture.SetPixels32(pixels); bloomTexture.Apply();
            bloom = PrototypeView.MakeRect(layer, "Burst Light", Vector2.zero, Vector2.zero).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            bloom.texture = bloomTexture; bloom.raycastTarget = false;
            // J, until the first finishing strike (the same card as the prologue's J prompt); the white covers it later.
            prompt = new KeyPromptCard(layer, "Strike Prompt", view.Art, view.LatinFont, 84, 40, 36);
            prompt.SetKeyIcon("J", view.Art.promptJKeyIcon);
            prompt.Rect.anchoredPosition = new Vector2(0, -250);
            white = FullScreen("White", Color.white);
            var font = UiFonts.Korean(view.Art.menuFont, view.LatinFont);
            cutscene = layer.gameObject.AddComponent<CutscenePlayer>();
            cutscene.Initialize(layer, font, view.Art.endingCutscene);
            if (view.Art.endingImage != null)
            {
                // Lettering on a transparent background, so the white under it is the game's own white. Centred, 80% of the
                // screen height, its width following the picture's shape.
                var rect = PrototypeView.MakeRect(layer, "Ending Image", Vector2.zero, Vector2.zero);
                rect.anchorMin = new Vector2(.5f, .1f); rect.anchorMax = new Vector2(.5f, .9f);
                rect.anchoredPosition = Vector2.zero; rect.sizeDelta = Vector2.zero;
                endingImage = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
                endingImage.sprite = view.Art.endingImage; endingImage.raycastTarget = false;
                var fitter = rect.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
                fitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.HeightControlsWidth;
                fitter.aspectRatio = view.Art.endingImage.rect.width / view.Art.endingImage.rect.height;
            }
            exitWhite = FullScreen("Exit White", Color.white);
            // One second of white noise, looped. Its volume is the only thing that tells how close the knight is.
            var samples = new float[44100]; var random = new System.Random(87);
            for (int i = 0; i < samples.Length; i++) samples[i] = (float)(random.NextDouble() * 2 - 1);
            noiseClip = AudioClip.Create("Ending Noise", samples.Length, 1, 44100, false); noiseClip.SetData(samples, 0);
            noiseSource = gameObject.AddComponent<AudioSource>();
            noiseSource.clip = noiseClip; noiseSource.loop = true; noiseSource.playOnAwake = false; noiseSource.volume = 0;
            boomSource = gameObject.AddComponent<AudioSource>();
            boomSource.playOnAwake = false; boomSource.loop = false; boomSource.spatialBlend = 0;
            game.FinaleTap += OnTap; game.FinaleStrike += OnStrike;
            ResetVisuals();
        }
        // J presses that perform a strike arrive as FinaleStrike. Any other key pulses the rims; a J that does nothing
        // (off the attack row, or before the notes are at the line) only flickers.
        private void OnTap(PlayerActionKind kind) { if (kind != PlayerActionKind.Attack) view.Pulse(); else view.Tap(); }
        private void OnStrike(int strike)
        {
            lastFinishHit = strike; flashAge = 0;
            // Not a judged note: the sword swings and the screen flashes, no grade is written.
            view.ShowStrike(new ActionResult(PlayerActionKind.Attack, new TimingResult(game.Battle.Settings.FinishNote + strike, 0, Judgement.Perfect),
                game.Session.Position, ActionRejection.None));
        }
        private void ResetVisuals()
        {
            prompt.Hide(); promptLeft = -1; board.AttackRowGuide = false;
            SetAlpha(flash, 0); SetAlpha(whiteCover, 0); SetAlpha(white, 0); SetAlpha(exitWhite, 0);
            epilogueView.gameObject.SetActive(false); bloom.gameObject.SetActive(false);
            flashAge = 10; epilogueAge = 0; exitAge = -1; endingAge = -1; lastFinishHit = -1;
            if (endingImage != null) endingImage.gameObject.SetActive(false);
            placed = entered = touched = returned = false;
            cutscene.Hide(); noiseSource.Stop(); noiseSource.volume = 0; boomSource.Stop();
            // The board puts itself back (pieces, white world) when the next session starts.
            board.FreeRoam = false; board.BreakOverride = -1; board.SetKingDown(0);
            game.Audio.SetMusicFade(1);
        }
        private void Update()
        {
            if (game == null || game.Battle == null) return;
            var settings = game.Battle.Settings;
            if (!settings.HasFinale) return;
            // A new run of the song (it starts straight in, with no count-in) puts the board back after an ending.
            if ((game.State == PrototypeState.Playing || game.State == PrototypeState.CountIn) && game.SessionId != checkedSession)
            {
                checkedSession = game.SessionId;
                if (lastFinishHit >= 0 || epilogueAge > 0 || board.FreeRoam) ResetVisuals();
            }
            double time = game.SongTime;
            flashAge += Time.unscaledDeltaTime;
            SetAlpha(flash, .55f * Mathf.Exp(-12 * flashAge));
            ShowPrompt(time);

            if (game.State == PrototypeState.Finale)
            {
                // The player's three strikes (OnStrike) lead the way: the king goes down from the third.
                if (game.FinaleStruck)
                {
                    double sinceLast = time - game.FinaleLastStrikeTime;
                    board.SetKingDown((float)(sinceLast / 1.2));
                    // From the last strike to the end of the song the centre cracks and white light leaks through, brighter and brighter.
                    board.BreakOverride = 2 + Mathf.Clamp01((float)(sinceLast / System.Math.Max(.5, game.FinaleEndTime - game.FinaleLastStrikeTime)));
                }
                else { board.SetKingDown(0); board.BreakOverride = 2; }
            }
            else if (game.State == PrototypeState.Epilogue) Epilogue();
        }
        /// <summary>
        /// The finishing run is announced: the boss is empty and the song is in its last bar before the strikes (or the strikes
        /// are waiting). "J 벤다 ×3" counts the strikes left, until the third.
        /// </summary>
        public bool StrikeCall => Calling(StrikeCallNotes);
        /// <summary>
        /// The attack row lights up earlier than the call: from the moment the chart's last flood starts showing (note 290), so
        /// the row the flood leaves safe is the row that glows while it rises. It stays lit until the third strike.
        /// </summary>
        public bool RowGuide => Calling(RowGuideNotes);
        /// <summary>How many notes before the finishing note the call starts.</summary>
        public const int StrikeCallNotes = 4;
        /// <summary>How many notes before the finishing note the attack row lights up.</summary>
        public const int RowGuideNotes = 14;
        private bool Calling(int notesBefore)
        {
            var battle = game.Battle;
            if (battle == null || !battle.Settings.HasFinale || game.InTutorialBattle) return false;
            if (game.State == PrototypeState.Finale) return !game.FinaleStruck;
            return game.State == PrototypeState.Playing && battle.KingStunned && battle.Outcome == Combat.BattleOutcome.Running &&
                battle.LastClosedNote + 1 >= battle.Settings.FinishNote - notesBefore;
        }
        private int promptLeft = -1;
        private void ShowPrompt(double time)
        {
            board.AttackRowGuide = RowGuide;
            bool call = StrikeCall;
            if (!call) { if (prompt.Visible) prompt.Hide(); promptLeft = -1; return; }
            int left = FinaleStrikes.Count - game.FinaleStrikeCount;
            if (!prompt.Visible || left != promptLeft) { promptLeft = left; prompt.Show("J", "벤다 ×" + left); }
            prompt.Pulse((float)((time / game.Timeline.SecondsPerBeat) % 1));
        }
        private void Epilogue()
        {
            float dt = Time.unscaledDeltaTime;
            epilogueAge += dt;
            float a = epilogueAge;
            board.FreeRoam = true; board.BreakOverride = 3;
            if (!placed)
            {
                placed = true;
                roam = BoardWorldPresenter.CellPosition(game.Session.Position);
                // The noise waits in the corner farthest from where the knight stands.
                noiseAt = new Vector3(roam.x > 0 ? -NoiseCorner : NoiseCorner, 0, roam.z > 0 ? -NoiseCorner : NoiseCorner);
            }
            if (a < BurstSeconds)
            {
                // The centre bursts open and its light swallows the screen.
                float burst = a / BurstSeconds;
                board.SetBurst(burst);
                // The disc starts on the hole and ends with its solid part reaching every corner of the screen.
                var boardRect = (RectTransform)board.transform;
                Vector3 hole = boardRect.TransformPoint(board.ProjectToBoard(Vector3.zero, boardRect.rect.size));
                bloom.gameObject.SetActive(true);
                bloom.rectTransform.position = hole;
                // It stays small while the pieces fly, then opens fast.
                float spread = Mathf.InverseLerp(.35f, 1, burst);
                // The rays lead: they are already out while the core is small, and turn a little as it grows.
                float grow = Mathf.Lerp(spread * spread, spread * spread * spread, spread);
                bloom.rectTransform.sizeDelta = Vector2.one * (grow * 2.2f * layer.rect.size.magnitude / BloomCore);
                bloom.rectTransform.localRotation = Quaternion.Euler(0, 0, 14 * burst);
                SetAlpha(white, Mathf.InverseLerp(.9f, 1, burst));
                game.Audio.SetMusicFade(1 - burst);
            }
            else
            {
                if (!entered)
                {
                    entered = true;
                    board.EnterWhiteWorld(noiseAt, WhiteWorldView);
                    epilogueView.gameObject.SetActive(true); SetAlpha(whiteCover, 1); bloom.gameObject.SetActive(false);
                    game.Audio.SetMusicFade(0);
                    noiseSource.Play();
                }
                // Once the knight has touched the noise the ending owns this white (ShowEnding): it must stay up through
                // the picture and the exit, or the white world (the knight) shows through the transparent lettering.
                if (endingAge < 0) SetAlpha(white, 1 - Mathf.Clamp01((a - BurstSeconds) / RevealSeconds));
            }
            if (!touched)
            {
                // Free movement: no grid, no beat, no time limit. WASD (or arrows), diagonals at the same speed.
                var keyboard = Keyboard.current;
                Vector2 move = Vector2.zero;
                if (keyboard != null)
                {
                    if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1;
                    if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1;
                    if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1;
                    if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1;
                }
                if (move.sqrMagnitude > 1) move.Normalize();
                roam += new Vector3(move.x, 0, move.y) * RoamSpeed * dt;
                roam.x = Mathf.Clamp(roam.x, -RoamBounds, RoamBounds); roam.z = Mathf.Clamp(roam.z, -RoamBounds, RoamBounds);
                board.PlayerTransform.localPosition = new Vector3(roam.x, .08f * Mathf.Sin(Time.unscaledTime * 2.2f), roam.z);
                // In the white world the knight keeps looking at the noise (its front is +z at no turn). It turns only once
                // the white has covered the screen: while the board bursts it keeps the way it was facing.
                Vector3 toNoise = new Vector3(noiseAt.x - roam.x, 0, noiseAt.z - roam.z);
                if (entered && toNoise.sqrMagnitude > 1e-6f) board.PlayerTransform.localRotation = Quaternion.LookRotation(toNoise);
            }
            if (entered && !touched)
            {
                // The noise looks the same from anywhere; only its sound grows as the knight comes near.
                float distance = new Vector2(roam.x - noiseAt.x, roam.z - noiseAt.z).magnitude;
                float near = 1 - Mathf.Clamp01((distance - TouchDistance) / NoiseRange);
                noiseSource.volume = Mathf.Lerp(NoiseFar, NoiseNear, near * near) * GameFlow.MusicVolume;
                if (distance <= TouchDistance)
                {
                    touched = true;
                    if (endingImage != null) endingAge = 0;
                    else cutscene.Play(() => exitAge = 0);
                }
            }
            else if (touched) noiseSource.volume = Mathf.MoveTowards(noiseSource.volume, 0, dt * NoiseNear / NoiseVanishSeconds);
            if (endingAge >= 0 && exitAge < 0)
            {
                endingAge += dt;
                ShowEnding();
                var keyboard = Keyboard.current;
                bool skip = keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame);
                if (skip || endingAge >= EndingStart + EndingShowSeconds) exitAge = 0;
            }
            if (exitAge >= 0)
            {
                // Ending over or skipped: white again, then the white menu.
                exitAge += dt;
                SetAlpha(exitWhite, Mathf.SmoothStep(0, 1, exitAge / ExitSeconds));
                // A skipped ending takes the boom down with the white instead of cutting it at the scene change.
                boomSource.volume = Mathf.MoveTowards(boomSource.volume, 0, dt * view.Art.endingSoundVolume * GameFlow.MusicVolume / ExitSeconds);
                if (!returned && exitAge >= ExitSeconds + ExitHoldSeconds)
                {
                    returned = true;
                    GameFlow.MarkCleared();
                    noiseSource.Stop(); game.Audio.Stop();
                    if (GameFlow.HasMenu) GameFlow.ReturnToMenuFromEnding();
                }
            }
        }
        // Noise fades away -> white covers the screen -> white alone -> the picture cuts in. Runs after the white world's
        // own reveal in the same frame, so its white wins.
        private void ShowEnding()
        {
            board.EndingNoiseFade = 1 - Mathf.Clamp01(endingAge / NoiseVanishSeconds);
            SetAlpha(white, Mathf.SmoothStep(0, 1, (endingAge - NoiseVanishSeconds) / WhiteInSeconds));
            // Fully white: the white world (knight and board view) is no longer needed, so it goes away for good.
            bool covered = endingAge >= NoiseVanishSeconds + WhiteInSeconds;
            if (epilogueView.gameObject.activeSelf == covered) epilogueView.gameObject.SetActive(!covered);
            bool shown = endingAge >= EndingStart;
            if (endingImage.gameObject.activeSelf == shown) return;
            endingImage.gameObject.SetActive(shown);
            // The boom lands with the picture.
            if (shown && view.Art.endingSound != null)
            {
                boomSource.volume = view.Art.endingSoundVolume * GameFlow.MusicVolume;
                boomSource.clip = view.Art.endingSound; boomSource.Play();
            }
        }
        private UnityEngine.UI.Image FullScreen(string name, Color color)
        {
            var rect = PrototypeView.MakeRect(layer, name, Vector2.zero, Vector2.zero); Stretch(rect);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>(); image.color = color; image.raycastTarget = false;
            return image;
        }
        private void OnDestroy()
        {
            if (noiseClip != null) Destroy(noiseClip); if (bloomTexture != null) Destroy(bloomTexture);
            if (noiseMaterial != null) Destroy(noiseMaterial);
        }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.sizeDelta = Vector2.zero; }
        private static void SetAlpha(UnityEngine.UI.Graphic g, float alpha) { var c = g.color; c.a = alpha; g.color = c; }
    }
}
