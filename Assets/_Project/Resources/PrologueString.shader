// A guitar string for the prologue's binding strings (IntroDirector). They are LineRenderers: flat ribbons that face the
// camera, the texture stretched along them (uv.x 0..1 from the knight to the board) and across them (uv.y 0..1). The
// ribbon is shaded as the round nickel-steel wire it stands for, satin rather than mirror, and the wound strings show
// their windings: fine ridges a fifth of the string's width apart with dark grooves between, as on a real string.
// It lives in a Resources folder so player builds include it and Shader.Find finds it.
Shader "Hidden/String As a Sword/Prologue String"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.93, 0.93, 0.94, 1)
        _Length ("Length (board units)", Float) = 1
        _Width ("Width (board units)", Float) = 0.045
        _Wound ("Wound (0 plain, 1 wound)", Float) = 0
        _Pitch ("Winding pitch (of the width)", Float) = 0.2
        _Glow ("Glow", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Prologue String"
            // Keeping the target's alpha (One OneMinusSrcAlpha) as the knight's glow does: the prologue's picture is see-through.
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PrologueMetal.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Length;
                float _Width;
                float _Wound;
                float _Pitch;
                float _Glow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // Across the ribbon, in the world: the way uv.y grows on screen, taken back through the pixel steps.
                float3 across = ddx(input.positionWS) * ddx(input.uv.y) + ddy(input.positionWS) * ddy(input.uv.y);
                across -= v * dot(across, v);
                across = dot(across, across) > 1e-12 ? normalize(across) : float3(0, 1, 0);
                float3 along = cross(across, v);
                // The wire's surface turns from one edge of the ribbon through its middle (facing the camera) to the other.
                float t = clamp(input.uv.y * 2 - 1, -1, 1);
                float3 n = t * across + sqrt(saturate(1 - t * t)) * v;

                // Wound strings: a round wire wrapped close round the core, a little slanted. Each turn is a ridge that
                // catches the light (the surface tips back and forth along the string) with a dark groove before the
                // next. Where a turn is under about two pixels the windings fade, so the far strings do not shimmer.
                float turns = input.uv.x * _Length / max(_Width * _Pitch, 1e-4) + t * 0.2;
                half windings = step(0.5, _Wound) * saturate(1.5 - fwidth(turns) * 1.5);
                float turn = frac(turns);
                n = normalize(n + along * (cos(turn * 6.2831853) * 0.6 * windings));
                half ridge = sin(turn * 3.14159265);
                half groove = lerp(1.0, 0.58 + 0.42 * sqrt(ridge), windings);

                half3 color = MetalShade(n, v, _Tint.rgb, 0.3, 0.62) * groove;
                // Becoming a lane, the string whitens into it, its windings still faintly there.
                color = lerp(color, half3(0.95, 0.95, 0.95) * lerp(1.0, groove, 0.3), _Glow * 0.85);
                return half4(MetalOut(color) * input.color.rgb, input.color.a);
            }
            ENDHLSL
        }
    }
}
