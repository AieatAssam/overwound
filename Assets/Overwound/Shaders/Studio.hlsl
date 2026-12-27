#ifndef OVERWOUND_STUDIO_INCLUDED
#define OVERWOUND_STUDIO_INCLUDED
// The whole machine is lit by one small photo studio, described here as a few area lights and evaluated per pixel.
// That keeps highlights sharp and HDR at any resolution, and lets turned metal stretch them exactly.
// World space: the panel lies in XY facing -Z, 1 unit is 100 points.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

float4 _StudioTilt;    // xy: light shift from device tilt, z: overall level, w: time in seconds
float4 _StudioAlign;   // rgb: alignment glow colour, a: strength
float4 _StudioNeedle;  // xy: dial centre, z: dial radius, w: unused
float4 _StudioCentre;  // xy: middle of the visible panel, zw: its half size

struct Softbox { float3 c, u, v, n; float2 half2; float3 col; float edge; };

// Reflection of one rectangular softbox. The edge widens with roughness; energy is kept by scaling with the area.
float SoftboxHit(Softbox b, float3 p, float3 r, float rough)
{
    float dn = dot(r, b.n);
    float t = dot(b.c - p, b.n) / (abs(dn) < 1e-4 ? 1e-4 : dn);
    float3 h = p + r * t - b.c;
    float2 q = float2(dot(h, b.u), dot(h, b.v));
    float blur = b.edge + rough * rough * abs(t) * 1.6 + rough * abs(t) * 0.12;
    float2 k = saturate((b.half2 + blur - abs(q)) / (2.0 * blur));
    k = k * k * (3.0 - 2.0 * k);
    float2 keep = b.half2 / (b.half2 + blur * 0.55);
    return t > 0 ? k.x * k.y * keep.x * keep.y : 0;
}

// The lights stand further off, and grow, for a larger window, so a tablet gets the same picture as a phone.
float StudioScale() { return max(1, max(_StudioCentre.z, _StudioCentre.w) / 4.37); }

Softbox KeyBox()
{
    Softbox b;
    float2 s = _StudioTilt.xy;
    b.c = float3(_StudioCentre.x - 3.6 + s.x * 2.4, _StudioCentre.y + 5.6 + s.y * 2.4, -7.5);
    b.c = float3(_StudioCentre.xy, 0) + (b.c - float3(_StudioCentre.xy, 0)) * StudioScale();
    b.n = normalize(b.c - float3(_StudioCentre.xy, 0));
    b.u = normalize(cross(float3(0, 1, 0), b.n)); b.v = cross(b.n, b.u);
    b.half2 = float2(2.3, 1.5) * StudioScale(); b.col = float3(1.0, 0.93, 0.84) * 9.5; b.edge = 0.35;
    return b;
}

Softbox StripBox()
{
    Softbox b;
    float2 s = _StudioTilt.xy;
    b.c = float3(_StudioCentre.x + 6.6 + s.x * 2.0, _StudioCentre.y - 0.6 + s.y * 2.0, -5.5);
    b.c = float3(_StudioCentre.xy, 0) + (b.c - float3(_StudioCentre.xy, 0)) * StudioScale();
    b.n = normalize(b.c - float3(_StudioCentre.xy, 0));
    b.u = normalize(cross(float3(0, 1, 0), b.n)); b.v = cross(b.n, b.u);
    b.half2 = float2(0.55, 4.2) * StudioScale(); b.col = float3(1.0, 0.93, 0.86) * 2.1; b.edge = 0.2;
    return b;
}

Softbox OverheadBox()
{
    Softbox b;
    b.c = float3(_StudioCentre.x + _StudioTilt.x, _StudioCentre.y + 10.5, -2.6);
    b.c = float3(_StudioCentre.xy, 0) + (b.c - float3(_StudioCentre.xy, 0)) * StudioScale();
    b.n = normalize(b.c - float3(_StudioCentre.xy, 0));
    b.u = float3(1, 0, 0); b.v = normalize(cross(b.n, b.u));
    b.half2 = float2(6.0, 0.9) * StudioScale(); b.col = float3(1.0, 0.95, 0.88) * 3.0; b.edge = 0.3;
    return b;
}

// Radiance arriving from direction r at p. key receives the shadowed part.
void Studio(float3 p, float3 r, float rough, out float3 key, out float3 fill)
{
    Softbox k = KeyBox(), s = StripBox(), o = OverheadBox();
    key = k.col * SoftboxHit(k, p, r, rough);
    fill = s.col * SoftboxHit(s, p, r, rough) + o.col * SoftboxHit(o, p, r, rough);
    // The room: warm dark walls, lighter towards the ceiling and behind the camera, a floor bounce below.
    float up = r.y * 0.5 + 0.5, toCam = saturate(-r.z);
    float3 room = lerp(float3(0.045, 0.036, 0.030), float3(0.20, 0.175, 0.150), smoothstep(0.30, 1.0, up));
    room += float3(0.25, 0.225, 0.195) * pow(toCam, 4.0); // the white card beside the lens
    room += float3(0.05, 0.03, 0.018) * smoothstep(0.35, 0.0, up);
    fill += room;
}

// Cosine-weighted light for matt surfaces.
void StudioDiffuse(float3 p, float3 n, out float3 key, out float3 fill)
{
    Softbox k = KeyBox(), s = StripBox(), o = OverheadBox();
    float3 a = k.c - p, b = s.c - p, c = o.c - p;
    float ak = 4 * k.half2.x * k.half2.y, bk = 4 * s.half2.x * s.half2.y, ck = 4 * o.half2.x * o.half2.y;
    key = k.col * ak * saturate(dot(n, normalize(a))) / dot(a, a) * 0.36;
    fill = s.col * bk * saturate(dot(n, normalize(b)) * 0.85 + 0.15) / dot(b, b) * 0.20;
    fill += o.col * ck * saturate(dot(n, normalize(c)) * 0.8 + 0.2) / dot(c, c) * 0.30;
    fill += lerp(float3(0.040, 0.032, 0.027), float3(0.10, 0.092, 0.084), n.y * 0.5 + 0.5);
}


// Interleaved gradient noise: breaks up banding on the large dark gradients.
float Dither(float2 px) { return frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715)))) - 0.5; }
// The picture is still linear here, so the noise is scaled to stay near one step of the finished 8-bit image.
float3 Dithered(float3 c, float2 px) { float l = max(dot(max(c, 0), 0.333), 1e-5); return c + Dither(px) * max(0.06, 1.7 * pow(l, 0.58)) / 255.0; }

// Shadow of the key light. The softbox has a size, so the penumbra widens with the distance between an edge and what it shades.
TEXTURE2D_SHADOW(_KeyMap);
float4x4 _KeyMatrix; float4 _KeyInfo, _KeyRight, _KeyUp, _KeyTo; // info: map widths per unit in x and y, depth per unit, texel
float KeyShadow(float3 ws, float3 n, float2 px)
{
    float3 c = mul(_KeyMatrix, float4(ws, 1)).xyz;
    if (any(c.xy < 0) || any(c.xy > 1)) return 1;
    // Slope of the shaded surface as the light sees it, so a wide filter does not shade the surface with itself.
    float3 nl = float3(dot(n, _KeyRight.xyz), dot(n, _KeyUp.xyz), max(dot(n, _KeyTo.xyz), .25)); float2 slope = -nl.xy / nl.z;
    float turn = (Dither(px) + .5) * TWO_PI, s0, c0; sincos(turn, s0, c0); float2x2 spin = float2x2(c0, -s0, s0, c0);
    float sum = 0, count = 0; const float reach = .065;
    [unroll] for (int i = 0; i < 12; i++)
    {
        float r = sqrt((i + .5) / 12.0) * reach, s, k; sincos(i * 2.39996, s, k); float2 o = mul(spin, float2(k, s)) * r;
        float z = SAMPLE_TEXTURE2D_LOD(_KeyMap, sampler_PointClamp, c.xy + o * _KeyInfo.xy, 0).r;
        float gap = (z - c.z) / _KeyInfo.z - dot(o, slope); if (gap > .012) { sum += gap; count++; }
    }
    float wide = clamp(count > 0 ? sum / count * .13 : .02, 1.6 * _KeyInfo.w / _KeyInfo.x, .062), lit = 0;
    [unroll] for (int j = 0; j < 14; j++)
    {
        float r = sqrt((j + .5) / 14.0) * wide, s, k; sincos(j * 2.39996, s, k); float2 o = mul(spin, float2(k, s)) * r;
        lit += SAMPLE_TEXTURE2D_SHADOW(_KeyMap, sampler_LinearClampCompare, float3(c.xy + o * _KeyInfo.xy, c.z + (dot(o, slope) + .006 + r * .1) * _KeyInfo.z));
    }
    return lit / 14.0;
}

float3 Fresnel(float3 f0, float c) { float m = 1 - saturate(c); float m2 = m * m; return f0 + (1 - f0) * (m2 * m2 * m); }

#endif
