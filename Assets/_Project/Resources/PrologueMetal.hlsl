// Steel for the prologue's binding strings and the tuning keys that pin them into the board (IntroDirector).
// The board turns reflections off (RenderSettings.reflectionIntensity = 0), so a metal in URP's Lit would reflect
// nothing and read black. Instead the metal reflects a made-up studio in greys: a dark board below, a bright horizon,
// a dark band just above it (chrome's signature line), a sky falling off upward and one softbox. It reads as polished
// steel in every shot and stays within the prologue's black and white.
// Values are as seen on screen (sRGB); MetalOut turns them into what the Linear project's target expects.
#ifndef STRING_AS_A_SWORD_PROLOGUE_METAL
#define STRING_AS_A_SWORD_PROLOGUE_METAL

// The softbox: above, a little to the left and in front of the board (towards the knight's side).
static const float3 MetalSoftbox = float3(-0.34913, 0.84788, -0.39900);

// The studio seen along the reflected direction r; blur 0 is a mirror, 1 a dull satin.
half MetalStudio(float3 r, half blur)
{
    float y = r.y;
    half ground = lerp(0.38, 0.20, saturate(-y * 2.0));
    half sky = lerp(0.97, 0.58, pow(saturate(y), 0.6));
    half horizon = smoothstep(-0.03 - blur * 0.25, 0.03 + blur * 0.25, y);
    half studio = lerp(ground, sky, horizon);
    float band = (y - 0.10) / (0.05 + blur * 0.2);
    studio *= 1 - 0.55 * exp(-band * band) * (1 - blur);
    half box = saturate(dot(r, MetalSoftbox));
    studio += pow(box, lerp(400.0, 25.0, blur)) * lerp(2.0, 0.6, blur);
    return studio;
}

// Steel at normal n seen from v (both world space, unit length): the studio by Fresnel, a highlight of the scene's main
// light, and a little diffuse so the shapes in shadow keep their form.
half3 MetalShade(float3 n, float3 v, half3 tint, half blur, half reflectance)
{
    float ndv = saturate(dot(n, v));
    float3 r = 2 * ndv * n - v;
    half fresnel = reflectance + (1 - reflectance) * pow(1 - ndv, 5);
    Light light = GetMainLight();
    half strength = saturate(dot(light.color, half3(0.2126, 0.7152, 0.0722)));
    float3 h = SafeNormalize(light.direction + v);
    float ndh = saturate(dot(n, h)), ndl = saturate(dot(n, light.direction));
    half highlight = (pow(ndh, lerp(180.0, 30.0, blur)) * 1.3 + pow(ndh, 16.0) * 0.12) * strength;
    half diffuse = 0.06 + 0.12 * ndl * strength;
    return (MetalStudio(r, blur) * fresnel + diffuse) * tint + highlight;
}

// Screen greys to the target: in Linear colour space the target is sRGB, so the grey goes in as its linear value.
half3 MetalOut(half3 color)
{
    color = saturate(color);
#if !defined(UNITY_COLORSPACE_GAMMA)
    color = pow(color, 2.2);
#endif
    return color;
}

#endif
