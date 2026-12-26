#ifndef ELAPSONG_SURFACE_INCLUDED
#define ELAPSONG_SURFACE_INCLUDED
#include "Studio.hlsl"

struct Surf
{
    float3 ws, N, geomN, base, across;   // across: direction perpendicular to the machining grooves
    float metallic, rough, ao, spread, groove, grain;
    float3 emission;
};

static const float kTap[9] = { -1.0, -.72, -.46, -.22, 0, .22, .46, .72, 1.0 };
static const float kWeight[9] = { .06, .10, .125, .14, .15, .14, .125, .10, .06 };

float3 LightSurface(Surf s, float shadow)
{
    float3 V0 = GetWorldSpaceNormalizeViewDir(s.ws);
    float NoV = saturate(dot(s.N, V0));
    float3 f0 = lerp(0.045, s.base, s.metallic);
    float3 key = 0, fill = 0;
    if (s.spread > 0.001)
    {
        // Grooves reflect a fan of directions. Tapping along it stretches the highlight across the grain only.
        for (int t = 0; t < 9; t++)
        {
            float3 n2 = normalize(s.N + s.across * (kTap[t] * s.spread + s.groove * .10 * s.grain));
            float3 k, f; Studio(s.ws, reflect(-V0, n2), max(s.rough, s.spread * .30), k, f);
            key += k * kWeight[t]; fill += f * kWeight[t];
        }
    }
    else Studio(s.ws, reflect(-V0, s.N), s.rough, key, fill);

    float specOcc = saturate(s.ao * s.ao * 1.15 + s.ao * .1);
    float3 F = Fresnel(f0, NoV) * lerp(1, .6, s.rough);
    float3 col = (key * lerp(.12, 1, shadow) + fill * lerp(.75, 1, shadow)) * F * specOcc;
    float3 dk, df; StudioDiffuse(s.ws, s.N, dk, df);
    col += s.base * (1 - s.metallic) * (dk * shadow + df * s.ao) * lerp(.35, 1, s.ao);

    // Alignment light pours down from the needle and rakes across everything nearby.
    float2 toN = s.ws.xy - (_StudioNeedle.xy + float2(0, _StudioNeedle.z * .55));
    float glow = _StudioAlign.a / (1 + dot(toN, toN) * 2.2);
    col += _StudioAlign.rgb * glow * (f0 * .55 + s.base * .25) * s.ao;
    return col + s.emission;
}

// Radius-following streaks for lathe-turned faces, in the part's own frame.
float3 TurnedGrain(Texture2D tex, SamplerState smp, float2 os, float scale)
{
    float r = length(os), a = atan2(os.y, os.x) * 0.15915494;
    float w = length(fwidth(os));
    return SAMPLE_TEXTURE2D_GRAD(tex, smp, float2(a * 3, r * scale), float2(w / max(r, .05) * .48, 0), float2(0, fwidth(r) * scale)).rgb - .5;
}
#endif
