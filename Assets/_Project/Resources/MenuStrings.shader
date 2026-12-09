// The main menu's strings layer (Art/UI/Menu/MainMenu_Strings.png: six white strings at 25%, thick to thin, leaning right
// towards the top). Each string is drawn on its own, moved sideways by three things:
//  - the beat (MenuBeat): plucked like a down-strum, thickest first, it trembles faintly and glows, then rests;
//  - the mouse holding it (MenuStringPlucker): pulled out right under the mouse, the pull fading out above and below;
//  - the mouse letting go: it rings from that spot, the vibration spreading along the string in waves as it dies down.
// A ringing string swings visibly and blurs into the band a vibrating string leaves to the eye, brightening and glowing.
// When nothing moves the layer is drawn exactly as delivered. MenuStrings sets every value below each frame.
// Opacities are worked out as Photoshop or Figma would show white over black, then the alpha is raised to 2.2 in Linear
// colour space so the strings stay as faint as they are in the art (the correction KnightGlow and UiKit.CardFill use).
// It lives in a Resources folder so player builds include it and Shader.Find finds it.
Shader "Hidden/String As a Sword/Menu Strings"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Shake ("Beat: peak swing (uv.x)", Float) = 0.00083
        _Decay ("Beat: swing decay (s)", Float) = 0.16
        _Strum ("Beat: strum, thickest to thinnest string (s)", Float) = 0.045
        _BeatAge ("Beat: seconds since it", Float) = 1000
        _BeatPeriod ("Beat: seconds per beat", Float) = 0.6897
        _Accent ("Beat: strength of this one", Float) = 0
        _PrevAccent ("Beat: strength of the one before", Float) = 0
        _PluckDecay ("Mouse: ring decay after letting go (s)", Float) = 0.5
        _MaxBend ("Mouse: full pull (uv.x)", Float) = 0.0042
        _Glow ("Glow strength", Float) = 2.2
        _GlowColor ("Glow colour", Color) = (1,1,1,1)
        _GlowSize ("Glow sigma (uv.x)", Float) = 0.0026
        _Brighten ("Brightening when ringing", Float) = 0.7
        _Clock ("Seconds, unscaled", Float) = 0
        _Lean ("String lean (uv.x per uv.y)", Float) = 0.0996
        _HalfWidth ("Room either side of a string (uv.x)", Float) = 0.0052
        _Linear ("Linear colour space", Float) = 1
        _Invert ("Dark strings on white", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex; float4 _MainTex_TexelSize; fixed4 _Color, _GlowColor;
            float _Shake, _Decay, _Strum, _BeatAge, _BeatPeriod, _Accent, _PrevAccent, _PluckDecay, _MaxBend;
            float _Glow, _GlowSize, _Brighten, _Clock, _Lean, _HalfWidth, _Linear, _Invert;
            // Per string, thickest first (MenuStringPlucker). _StringX: uv.x at the bottom edge.
            // _Pluck: x = seconds since the mouse let it go, y = where (uv.y), z = the pull it was let go from (uv.x, + = right).
            // _Bend: x = the pull while the mouse holds it (uv.x, 0 = free), y = where the mouse holds it (uv.y).
            float _StringX[6];
            float4 _Pluck[6];
            float4 _Bend[6];

            v2f vert (appdata v)
            {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color * _Color; return o;
            }

            // How far (uv.y) above and below the mouse a held string's pull reaches.
            static const float BendReach = 0.22;
            // A ring starts this wide (uv.y) round where the mouse let go, spreads this fast (uv.y per second) and travels
            // out in waves this long (uv.y).
            static const float RingWidth = 0.16;
            static const float RingSpread = 0.9;
            static const float RingWave = 0.3;

            // How string j sits at height v: the centre of its sideways shift (uv.x), the half width of the blur band it
            // vibrates in, and how strongly it glows (0 = still).
            void Motion(int j, float v, out float centre, out float band, out float glowing)
            {
                float s = j / 5.0;
                // The beat strums the thinner strings a little later; until then they still ring from the beat before.
                float age = _BeatAge - s * _Strum;
                float accent = _Accent;
                if (age < 0) { age += _BeatPeriod; accent = _PrevAccent; }
                float onset = accent * (1 - exp(-age / 0.012));
                float swing = onset * exp(-age / _Decay);
                glowing = onset * exp(-age / (_Decay * 1.9));
                float amp = _Shake * swing * (0.35 + 0.65 * sin(UNITY_PI * v));
                // A visible wobble (9 Hz on the thickest string, 14 Hz on the thinnest, each out of step with the next).
                centre = amp * 0.55 * sin(6.2831853 * lerp(9.0, 14.0, s) * _Clock + j * 2.1);
                band = amp * 0.45;

                // Held by the mouse: pulled out right under it.
                float4 bend = _Bend[j];
                float reach = saturate(1 - abs(v - bend.y) / BendReach);
                centre += bend.x * reach;
                glowing += 0.5 * saturate(abs(bend.x) / _MaxBend) * reach;

                // Let go: it swings back from the pull, 11 Hz (thickest) to 17 Hz (thinnest), strongest where the mouse let
                // go; the vibration spreads along the string in waves travelling out from there, and dies down.
                float4 pluck = _Pluck[j];
                float t = pluck.x;
                float away = abs(v - pluck.y);
                float width = RingWidth + RingSpread * t;
                float spread = exp(-(away / width) * (away / width));
                float ring = pluck.z * exp(-t / _PluckDecay) * spread;
                float blur = 1 - exp(-t / 0.02);
                float phase = 6.2831853 * (lerp(11.0, 17.0, s) * t - away / RingWave * saturate(t / 0.06));
                centre += ring * cos(phase) * (1 - 0.45 * blur);
                band += abs(ring) * 0.45 * blur;
                glowing += saturate(abs(pluck.z) / _MaxBend) * exp(-t / (_PluckDecay * 1.3)) * (0.25 + 0.75 * spread);
            }

            // String j alone: whatever lies further than _HalfWidth from its rest line belongs to a neighbour, so a string
            // moved sideways never drags its neighbours' pixels along.
            float Own(float x, float v, float rest, float2 dx, float2 dy)
            {
                return abs(x - rest) < _HalfWidth ? tex2Dgrad(_MainTex, float2(x, v), dx, dy).a : 0;
            }
            float OwnBlurred(float x, float v, float rest, float lod)
            {
                return abs(x - rest) < _HalfWidth ? tex2Dlod(_MainTex, float4(x, v, 0, lod)).a : 0;
            }

            // Shown opacity (white over black, as the art file blends) to the alpha this project blends with.
            float ToBlendAlpha(float c)
            {
                if (_Linear < 0.5) return c;
                return _Invert > 0.5 ? 1 - pow(1 - c, 2.2) : pow(c, 2.2);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Explicit gradients: the taps below sit inside branches, where the GPU cannot work out a mip itself.
                float2 uv = i.uv;
                float2 dx = ddx(uv);
                float2 dy = ddy(uv);
                float4 base = tex2Dgrad(_MainTex, uv, dx, dy);

                // The two strings either side of this pixel: the only ones close enough to reach it.
                float r = uv.x - _Lean * uv.y;
                int k = 0;
                [unroll] for (int n = 1; n < 5; n++) if (r > _StringX[n]) k = n;
                float centre0, band0, glowing0, centre1, band1, glowing1;
                Motion(k, uv.y, centre0, band0, glowing0);
                Motion(k + 1, uv.y, centre1, band1, glowing1);

                float c = base.a;
                float3 rgb = base.rgb;
                bool still0 = glowing0 <= 0.002 && abs(centre0) + band0 < 1e-5;
                bool still1 = glowing1 <= 0.002 && abs(centre1) + band1 < 1e-5;
                if (!(still0 && still1))
                {
                    float stepUv = _GlowSize * 0.5;
                    // Glow taps read the mip whose texels are one tap step wide, so thin strings do not flicker between taps.
                    float lod = log2(max(1.0, stepUv * _MainTex_TexelSize.z));
                    float lit = 0, glow = 0;
                    [unroll] for (int m = 0; m < 2; m++)
                    {
                        int j = k + m;
                        float centre = m == 0 ? centre0 : centre1;
                        float band = m == 0 ? band0 : band1;
                        float glowing = m == 0 ? glowing0 : glowing1;
                        float rest = _StringX[j] + _Lean * uv.y;
                        // Drawn moved by `centre`: read the art that far back. Four taps over one cycle of the fast vibration
                        // give its band, brightest at the edges as a real string's is.
                        float x = uv.x - centre;
                        float core = (Own(x + band * 0.5, uv.y, rest, dx, dy) * 2 + Own(x + band, uv.y, rest, dx, dy)
                                    + Own(x - band * 0.5, uv.y, rest, dx, dy) * 2 + Own(x - band, uv.y, rest, dx, dy)) / 6;
                        lit += core * (1 + _Brighten * glowing);
                        if (glowing > 0.002 && _Glow > 0)
                        {
                            // A gaussian across the string (they are near upright): taps half a sigma apart out to three sigma.
                            float sum = 0, total = 0;
                            [unroll] for (int t = -6; t <= 6; t++)
                            {
                                float w = exp(-0.125 * t * t);
                                sum += w * OwnBlurred(x + t * stepUv, uv.y, rest, lod);
                                total += w;
                            }
                            glow += sum / total * _Glow * glowing;
                        }
                    }
                    c = saturate(lit + glow);
                    rgb = lerp(base.rgb, _GlowColor.rgb, glow / max(lit + glow, 1e-4));
                }

                rgb *= i.color.rgb;
                if (_Invert > 0.5) rgb = 1 - rgb;
                return fixed4(rgb, ToBlendAlpha(c * i.color.a));
            }
            ENDCG
        }
    }
}
