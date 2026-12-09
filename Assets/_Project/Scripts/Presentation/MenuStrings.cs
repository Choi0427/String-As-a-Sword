using StringAsASword.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StringAsASword.Presentation
{
    /// <summary>
    /// The main menu's strings layer, through the "Hidden/String As a Sword/Menu Strings" shader (Resources/MenuStrings.shader).
    /// On each beat of <see cref="MenuBeat"/> the strings are plucked like a down-strum, thickest first over
    /// <see cref="StrumSeconds"/>: they tremble faintly and glow, then rest. The mouse plays them too
    /// (<see cref="MenuStringPlucker"/>): crossing a string catches it and pulls it out under the mouse until it slips off and
    /// rings from that spot, the vibration spreading along the string, and sounds its note: the open strings of a guitar
    /// (E A D G B E, thickest first, synthesised here). Between beats and
    /// touches the layer is drawn exactly as delivered. The ArtSet values (mainMenuString*, mainMenuPluck*) are read every
    /// frame, so they can be tuned in Play mode.
    /// </summary>
    public sealed class MenuStrings : MonoBehaviour
    {
        public const string ShaderName = "Hidden/String As a Sword/Menu Strings";
        /// <summary>Seconds from the thickest string's pluck to the thinnest one's, on a beat.</summary>
        public const float StrumSeconds = .045f;
        /// <summary>The glow seconds against the swing's: the glow lasts a little longer than the strings tremble.</summary>
        public const float GlowDecayScale = 1.9f;
        /// <summary>Room either side of a string's rest line, in uv: a little under half the narrowest gap (45.5 of 3840 px).</summary>
        private const float HalfWidth = 20f / 3840;
        /// <summary>Open strings of a guitar in standard tuning, thickest first (Hz).</summary>
        public static readonly float[] Tuning = { 82.41f, 110f, 146.83f, 196f, 246.94f, 329.63f };
        /// <summary>A pluck this weak (of a full pull) rings without a sound: a string let go almost where it rests.</summary>
        public const float QuietBelow = .15f;

        private static readonly int ShakeId = Shader.PropertyToID("_Shake"), GlowId = Shader.PropertyToID("_Glow"),
            GlowColorId = Shader.PropertyToID("_GlowColor"), GlowSizeId = Shader.PropertyToID("_GlowSize"),
            BrightenId = Shader.PropertyToID("_Brighten"), DecayId = Shader.PropertyToID("_Decay"), StrumId = Shader.PropertyToID("_Strum"),
            BeatAgeId = Shader.PropertyToID("_BeatAge"), BeatPeriodId = Shader.PropertyToID("_BeatPeriod"),
            AccentId = Shader.PropertyToID("_Accent"), PrevAccentId = Shader.PropertyToID("_PrevAccent"),
            ClockId = Shader.PropertyToID("_Clock"), LinearId = Shader.PropertyToID("_Linear"), InvertId = Shader.PropertyToID("_Invert"),
            LeanId = Shader.PropertyToID("_Lean"), HalfWidthId = Shader.PropertyToID("_HalfWidth"), StringXId = Shader.PropertyToID("_StringX"),
            PluckId = Shader.PropertyToID("_Pluck"), BendId = Shader.PropertyToID("_Bend"),
            PluckDecayId = Shader.PropertyToID("_PluckDecay"), MaxBendId = Shader.PropertyToID("_MaxBend");

        private ArtSet art;
        private MenuBeat beat;
        private Material material;
        private RectTransform area;
        private readonly MenuStringPlucker plucker = new MenuStringPlucker();
        private readonly Vector4[] pluck = new Vector4[MenuStringPlucker.Count], bend = new Vector4[MenuStringPlucker.Count];
        private readonly AudioSource[] voices = new AudioSource[MenuStringPlucker.Count];
        // Bridge, middle and neck, each with a light and a hard pick.
        private static readonly float[] PickPositions = { .085f, .19f, .34f };
        private readonly AudioClip[,] notes = new AudioClip[MenuStringPlucker.Count, 2 * PickPositions.Length];
        private double strokeStart, previousOnset;
        private Vector2 lastMouse;
        private bool hadMouse;

        /// <summary>Draw the strings dark on a white menu (the left side inverted in code, when there is no hand-made white art).</summary>
        public bool Invert { get; set; }
        /// <summary>The mouse can play the strings (off while the settings are open, the menu is leaving or still covered).</summary>
        public bool Interactive { get; set; } = true;
        public MenuStringPlucker Plucker => plucker;
        /// <summary>Notes sounded by the mouse since the menu opened, for tests.</summary>
        public int NotesPlayed { get; private set; }

        /// <summary>
        /// Puts the effect on the strings layer's image. Without the shader (not imported yet, or unsupported) the strings are
        /// simply drawn still, as before.
        /// </summary>
        public static MenuStrings Attach(UnityEngine.UI.Image image, ArtSet art, MenuBeat beat)
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null || !shader.isSupported) return null;
            var strings = image.gameObject.AddComponent<MenuStrings>();
            strings.art = art; strings.beat = beat; strings.area = image.rectTransform;
            strings.material = new Material(shader) { name = "Menu Strings" };
            strings.material.SetFloatArray(StringXId, MenuStringPlucker.Bottom);
            image.material = strings.material;
            for (int i = 0; i < MenuStringPlucker.Count; i++)
            {
                var voice = strings.gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false; voice.spatialBlend = 0; voice.ignoreListenerPause = true;
                strings.voices[i] = voice;
                for (int tone = 0; tone < strings.notes.GetLength(1); tone++)
                    strings.notes[i, tone] = Note(i, Tuning[i], PickPositions[tone / 2], tone % 2 == 1);
            }
            strings.plucker.Plucked += strings.Sound;
            strings.Apply();
            return strings;
        }

        /// <summary>
        /// How hard a string is ringing (0..1 of a full swing) <paramref name="age"/> seconds after a beat of strength
        /// <paramref name="accent"/>; the shader's beat envelope for the thickest string.
        /// </summary>
        public static float Swing(double age, float accent, float decay)
        {
            if (age < 0 || accent <= 0) return 0;
            return accent * (1 - Mathf.Exp((float)(-age / .012))) * Mathf.Exp((float)(-age / Mathf.Max(.02f, decay)));
        }

        private void Update()
        {
            if (art == null) return;
            plucker.MaxBend = art.mainMenuPluckBend;
            var mouse = Mouse.current;
            Vector2 now = lastMouse;
            bool active = Interactive && mouse != null && art.mainMenuPluckBend > 0;
            if (mouse != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(area, mouse.position.ReadValue(), null, out var local))
            {
                // Strings uv, unclamped: the art is cropped to the screen, so it can run past the edges.
                var rect = area.rect;
                now = new Vector2((local.x - rect.x) / rect.width, (local.y - rect.y) / rect.height);
            }
            else active = false;
            if (!hadMouse) { lastMouse = now; hadMouse = true; }
            strokeStart = AudioSettings.dspTime + .01;
            plucker.Step(lastMouse, now, active, Time.unscaledDeltaTime);
            lastMouse = now;
        }

        private void Sound(int index, float strength)
        {
            if (strength < QuietBelow || art.mainMenuPluckVolume <= 0) return;
            var voice = voices[index];
            // A string sounds once at a time: a new pluck cuts its last note, as on a guitar.
            voice.Stop();
            var hit = plucker[index];
            voice.clip = notes[index, hit.Tone];
            voice.volume = art.mainMenuPluckVolume * Mathf.Lerp(.4f, 1, strength) * GameFlow.MusicVolume;
            // A sweep may span two frames. Preserve the order without queuing up repeated sweeps.
            double onset = System.Math.Max(strokeStart + hit.StrumDelay, previousOnset + .004);
            previousOnset = System.Math.Min(onset, strokeStart + .07);
            voice.PlayScheduled(previousOnset);
            NotesPlayed++;
        }

        private void LateUpdate() => Apply();

        private void Apply()
        {
            if (material == null || art == null) return;
            const float Reference = MenuStringPlucker.ReferenceWidth;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var glow = art.mainMenuStringGlow;
            var tint = linear ? glow.linear : glow;
            float strength = Mathf.Max(0, glow.a);
            material.SetFloat(ShakeId, Mathf.Max(0, art.mainMenuStringShake) / Reference);
            material.SetFloat(GlowId, strength * 4);
            material.SetFloat(BrightenId, strength * 1.3f);
            material.SetColor(GlowColorId, new Color(tint.r, tint.g, tint.b, 1));
            material.SetFloat(GlowSizeId, Mathf.Max(.5f, art.mainMenuStringGlowSize) / Reference);
            material.SetFloat(DecayId, Mathf.Max(.02f, art.mainMenuStringDecay));
            material.SetFloat(StrumId, StrumSeconds);
            material.SetFloat(LinearId, linear ? 1 : 0);
            material.SetFloat(InvertId, Invert ? 1 : 0);
            material.SetFloat(LeanId, MenuStringPlucker.Lean);
            material.SetFloat(HalfWidthId, HalfWidth);
            // Wrapped so a float keeps millisecond steps however long the menu stays open.
            material.SetFloat(ClockId, (float)(Time.unscaledTimeAsDouble % 600));

            bool ringing = beat != null && beat.HasBeat;
            material.SetFloat(BeatAgeId, ringing ? (float)beat.Age : 1000);
            material.SetFloat(BeatPeriodId, (float)(beat != null ? beat.SecondsPerBeat : 60.0 / MenuBeat.DefaultBpm));
            material.SetFloat(AccentId, ringing ? beat.Accent : 0);
            material.SetFloat(PrevAccentId, ringing ? beat.PreviousAccent : 0);

            material.SetFloat(PluckDecayId, Mathf.Max(.05f, art.mainMenuPluckDecay));
            material.SetFloat(MaxBendId, Mathf.Clamp(art.mainMenuPluckBend, .5f, MenuStringPlucker.BendLimit) / Reference);
            for (int i = 0; i < MenuStringPlucker.Count; i++)
            {
                var s = plucker[i];
                pluck[i] = new Vector4(Mathf.Min(s.Age, 1000), s.At, s.Amplitude / Reference, 0);
                bend[i] = new Vector4(s.Hooked ? s.Bend / Reference : 0, s.BendAt, 0, 0);
            }
            material.SetVectorArray(PluckId, pluck);
            material.SetVectorArray(BendId, bend);
        }

        /// <summary>
        /// An open electric guitar string, through parallel amp and fuzz stages into a band-limited cabinet.
        /// Render each picking variant once when the menu opens so a strum only starts the cached clips.
        /// </summary>
        public static AudioClip Note(int index, float hz, float pickPosition = .19f, bool hard = true)
        {
            const int Rate = 48000;
            const float Seconds = 2.6f, Ring = .92f, Fade = .4f;
            int length = (int)(Rate * Seconds), period = Mathf.Max(2, Mathf.CeilToInt(Rate / hz));
            // Interpolate the loop delay so rounding to whole samples does not sharpen the high strings.
            float fraction = period - Rate / hz;
            var line = new float[period];
            var random = new System.Random(1931 + index);
            // Pick and bridge pickup positions select which harmonics ring. Keep the pick scrape brief.
            for (int h = 1; h <= 24 && h * hz < 5500; h++)
            {
                float weight = Mathf.Sin(pickPosition * Mathf.PI * h) * Mathf.Sin(.12f * Mathf.PI * h) / h;
                for (int i = 0; i < period; i++)
                    line[i] += weight * Mathf.Sin(2 * Mathf.PI * h * i / period);
            }

            float loss = Mathf.Exp(-1f / (Ring * hz));
            float drive = hard ? 12f : 6f;
            float fuzzMix = hard ? .72f : .52f;
            float fuzzLow = 0, dc = 0;
            float fuzzCut = 1 - Mathf.Exp(-2 * Mathf.PI * 850 / Rate);
            float dcCut = 1 - Mathf.Exp(-2 * Mathf.PI * 35 / Rate);
            float scrape = hard ? .28f : .07f, scrapeLoss = Mathf.Exp(-1f / (.009f * Rate));
            float bass = 0, cone = 0, cabinet = 0;
            float lowCut = 1 - Mathf.Exp(-2 * Mathf.PI * 115 / Rate);
            float highCut = 1 - Mathf.Exp(-2 * Mathf.PI * (hard ? 5800 : 3900) / Rate);
            var samples = new float[length];
            float attack = (hard ? .0015f : .005f) * Rate;
            float peak = 1e-6f;
            for (int i = 0; i < length; i++)
            {
                int at = i % period;
                float y = line[at];
                line[at] = loss * (y + fraction * (line[(at + 1) % period] - y));
                if (i < Rate / 20)
                {
                    y += scrape * (float)(random.NextDouble() * 2 - 1);
                    scrape *= scrapeLoss;
                }

                bass += lowCut * (y - bass);
                float input = drive * (y - bass);
                float driven = Mathf.Clamp(input, -1f, 1f);
                float amp = driven * (1.5f - .5f * driven * driven);

                // Emphasize the upper harmonics before asymmetric fuzz clipping. Keep some
                // of the amp in parallel for pitch definition, and block the resulting DC offset.
                fuzzLow += fuzzCut * (input - fuzzLow);
                float fuzz = Mathf.Clamp(4f * (input - .68f * fuzzLow), -.72f, 1f);
                float mix = amp + fuzzMix * (fuzz - amp);
                dc += dcCut * (mix - dc);
                cone += highCut * (mix - dc - cone);
                cabinet += highCut * (cone - cabinet);
                samples[i] = cabinet * Mathf.Clamp01(i / attack);
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            }
            // Overdrive raises the average level, so leave headroom for a six-string strum.
            float peakLevel = hard ? .155f : .15f;
            int fade = (int)(Rate * Fade);
            for (int i = 0; i < length; i++)
            {
                float tail = Mathf.Clamp01((length - i) / (float)fade);
                samples[i] *= peakLevel / peak * tail * tail;
            }
            var clip = AudioClip.Create("Menu string " + (index + 1), length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// A clean electric bass note played with the fingers: the same plucked-string model as <see cref="Note"/>, without the
        /// fuzz, with the lows kept (the guitar's cabinet cuts under 115 Hz, where a bass lives) and a darker, longer ring.
        /// </summary>
        public static AudioClip Bass(string name, float hz)
        {
            const int Rate = 48000;
            const float Seconds = 3.2f, Ring = 1.4f, Fade = .6f, PeakLevel = .3f;
            int length = (int)(Rate * Seconds), period = Mathf.Max(2, Mathf.CeilToInt(Rate / hz));
            float fraction = period - Rate / hz;
            var line = new float[period];
            // Plucked by a finger over the neck end of the pickup: round, few upper harmonics.
            for (int h = 1; h <= 16 && h * hz < 2500; h++)
            {
                float weight = Mathf.Sin(.27f * Mathf.PI * h) / Mathf.Pow(h, 1.3f);
                for (int i = 0; i < period; i++) line[i] += weight * Mathf.Sin(2 * Mathf.PI * h * i / period);
            }
            float loss = Mathf.Exp(-1f / (Ring * hz));
            float dcCut = 1 - Mathf.Exp(-2 * Mathf.PI * 30 / Rate), highCut = 1 - Mathf.Exp(-2 * Mathf.PI * 1800 / Rate);
            float dc = 0, low1 = 0, low2 = 0, attack = .004f * Rate, peak = 1e-6f;
            var samples = new float[length];
            for (int i = 0; i < length; i++)
            {
                int at = i % period;
                float y = line[at];
                line[at] = loss * (y + fraction * (line[(at + 1) % period] - y));
                // A little amp warmth, no fuzz.
                float driven = Mathf.Clamp(1.6f * y, -1f, 1f);
                float amp = driven * (1.5f - .5f * driven * driven);
                dc += dcCut * (amp - dc);
                low1 += highCut * (amp - dc - low1);
                low2 += highCut * (low1 - low2);
                samples[i] = low2 * Mathf.Clamp01(i / attack);
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            }
            int fade = (int)(Rate * Fade);
            for (int i = 0; i < length; i++)
            {
                float tail = Mathf.Clamp01((length - i) / (float)fade);
                samples[i] *= PeakLevel / peak * tail * tail;
            }
            var clip = AudioClip.Create(name, length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (var voice in voices) if (voice != null) voice.Stop();
            foreach (var note in notes) if (note != null) Destroy(note);
            if (material != null) Destroy(material);
        }
    }
}
