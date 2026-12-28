Shader "Overwound/Ring"
{
    // One machined ring, cut like a tape reel with one spoke per beat of its cycle. The cuts are exact distance fields, so
    // every bevel stays sharp at any size and the number of spokes is the prime itself.
    Properties
    {
        _BaseColor ("Colour", Color) = (0.86, 0.72, 0.50, 1)
        _Roughness ("Roughness", Range(0.03,1)) = 0.24
        _Spread ("Highlight fan", Range(0,1)) = 0.60
        _GrainScale ("Grain scale", Float) = 0.6
        _GrainDepth ("Grain contrast", Range(0,1)) = 0.4
        [NoScaleOffset] _Streaks ("Streaks", 2D) = "gray" {}
        [NoScaleOffset] _Numerals ("Numerals", 2D) = "black" {}
        _Radii ("Inner, outer, spoke half width, numeral cell", Vector) = (0.4, 0.6, 0.04, 0)
        _Plate ("Numeral spoke, its half width, numeral half height, one point", Vector) = (-1, 0, 0, .005)
        _Beats ("Prime, echo mask, flashing spoke, echoes owned", Vector) = (5, 2, 3, 0)
        _Lamp ("Lamp levels: notch, echo idle, echo flash, all", Vector) = (0.5, 0.4, 0.4, 1)
        [HDR] _LampColor ("Lamp colour", Color) = (3.6, 0.72, 0.05, 1)
        _WindowDepth ("Window opening", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Surface.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _Radii, _Plate, _Beats, _Lamp, _LampColor;
                float _Roughness, _Spread, _GrainScale, _GrainDepth, _WindowDepth;
            CBUFFER_END
            TEXTURE2D(_Streaks); SAMPLER(sampler_Streaks);
            TEXTURE2D(_Numerals); SAMPLER(sampler_Numerals);

            struct A { float4 pos : POSITION; float3 n : NORMAL; float4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 os : TEXCOORD2; float4 col : COLOR; };
            V vert(A i)
            {
                V o; o.ws = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n); o.os = i.pos.xyz; o.col = i.col; return o;
            }

            float RoundBox(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }

            // Distance to the nearest window edge, negative inside a window. Beat k sits k divisions counter-clockwise from the top.
            float Window(float2 p)
            {
                float mid = (_Radii.x + _Radii.y) * .5, half1 = (_Radii.y - _Radii.x) * .5;
                float r = length(p), step1 = TWO_PI / _Beats.x;
                float a = atan2(-p.x, p.y); // counter-clockwise from the top
                float k = floor(a / step1);
                float local = a - (k + .5) * step1;
                // Straight-sided spokes: measure from the two spoke centre lines rather than by angle.
                float near = k + (local < 0 ? 0 : 1); near -= floor(near / _Beats.x) * _Beats.x;
                float side = r * sin(step1 * .5 - abs(local)) - (abs(near - _Plate.x) < .5 ? _Plate.y : _Radii.z); // one spoke is wide enough to carry the numeral
                side = step1 * .5 - abs(local) > 1.57 ? r : side;
                float rim = half1 * .50 - abs(r - mid);
                float cr = min(half1 * .20, .02);
                float2 q = float2(side, rim) - cr;
                float inside = all(q < 0) ? cr - length(q) : min(q.x, q.y) + cr;
                return -inside;
            }

            float2 AtBeat(float2 p, float beat) // spoke frame: x along the arc, y outwards from the ring's middle
            {
                float t = beat * TWO_PI / _Beats.x, s, c; sincos(t, s, c);
                float2 q = float2(p.x * c + p.y * s, -p.x * s + p.y * c);
                return q - float2(0, (_Radii.x + _Radii.y) * .5);
            }

            float4 frag(V i) : SV_Target
            {
                float2 p = i.os.xy; float half1 = (_Radii.y - _Radii.x) * .5;
                float px = max(length(fwidth(p)) * .7, 1e-5);
                float face = smoothstep(.9, .99, -normalize(TransformWorldToObjectDir(i.n)).z);

                Surf s = (Surf)0;
                s.ws = i.ws; s.geomN = normalize(i.n); s.N = s.geomN; s.ao = i.col.r;
                s.base = _BaseColor.rgb; s.metallic = 1; s.rough = _Roughness; s.grain = _GrainDepth;
                s.across = float3(normalize(TransformObjectToWorldDir(float3(p, 0), false).xy + 1e-5), 0);
                s.spread = _Spread * lerp(.2, 1, face);
                float3 g = TurnedGrain(_Streaks, sampler_Streaks, p, _GrainScale);
                s.groove = g.r * .8 + g.g * .6; s.rough = saturate(s.rough + g.b * .10);
                s.base *= 1 + s.groove * _GrainDepth * .7;

                float bevel = min(half1 * .12, .011), wide = max(bevel, px * 2.2); // never narrower than the pixels that have to show it
                float d = Window(p);
                float open = 0, rimCap = 0;
                if (_WindowDepth > .01)
                {
                    float2 e = float2(px * 1.5, 0);
                    float2 grad = float2(Window(p + e.xy) - Window(p - e.xy), Window(p + e.yx) - Window(p - e.yx));
                    float2 dir = grad / max(length(grad), 1e-5); // away from the window
                    float2 dirW = normalize(TransformObjectToWorldDir(float3(dir, 0), false).xy + 1e-6);
                    float onBevel = saturate(1 - max(d, 0) / wide) * (bevel / wide) * face * _WindowDepth; // carries on inside the edge, so its pixels blend like with like
                    s.N = normalize(s.N + float3(-dirW, 0) * onBevel * .85);
                    s.rough = saturate(s.rough + onBevel * .22); rimCap = saturate(1.4 - d / wide) * face;
                    s.spread *= 1 - onBevel * .8;
                    open = saturate(.5 - d / px) * face * _WindowDepth;
                }
                float shadow = KeyShadow(i.ws, s.geomN, i.cs.xy);

                // Lamps: a bar in the notch, hollow eyes on the echo spokes.
                float2 q0 = AtBeat(p, 0);
                float pt = _Plate.w, lampW = max(min(_Radii.z * .42, half1 * .30), min(half1 * .36, 1.7 * pt)), lampH = half1 * .66; // never too small to read; a lamp may overhang a thin spoke
                float dBar = RoundBox(q0, float2(lampW, lampH), lampW);
                float lit = saturate(.5 - (dBar + bevel * .5) / px);
                float seat = saturate(.5 - (dBar - bevel * .9) / px);
                float glow = _Lamp.x * exp(-max(dBar, 0) / (half1 * .28));
                float core = _Lamp.x * lit * (1 + .8 * saturate(1 - abs(q0.x) / lampW));
                float eyeR = max(min(_Radii.z * .72, half1 * .42), min(half1 * .70, 3.1 * pt));
                // The nearest spoke is the only possible eye at this pixel.
                // All 23 bits of the mask fit exactly in a float.
                if (_Beats.w > 0)
                {
                    float spoke = round(atan2(-p.x, p.y) * _Beats.x / TWO_PI);
                    if (spoke < 0) spoke += _Beats.x;
                    float own = ((uint)_Beats.y >> (uint)spoke) & 1u;
                    float2 qe = AtBeat(p, spoke);
                    float level = _Lamp.y + (spoke == _Beats.z ? _Lamp.z : 0);
                    float dc = length(qe) - eyeR;
                    float annulus = abs(dc + eyeR * .26) - eyeR * .20;
                    seat = max(seat, own * saturate(.5 - (dc - bevel * .6) / px));
                    core += own * level * saturate(.5 - annulus / px);
                    glow += own * level * .7 * exp(-max(dc, 0) / (half1 * .28));
                }
                core *= face; glow *= face; seat *= face;

                // Engraved numeral on the spoke half way round.
                float2 qn = AtBeat(p, max(_Plate.x, 0)); // upright as it passes the needle
                float nh = max(_Plate.z, 1e-4);
                float2 nuv = qn / nh * .5 + .5;
                float ink = 0, lip = 0;
                float2 dx = ddx(qn) / nh * .5 * float2(1, .125), dy = ddy(qn) / nh * .5 * float2(1, .125);
                if (all(abs(nuv - .5) < .5))
                {
                    float2 cell = float2(nuv.x, (7 - _Radii.w + nuv.y) / 8);
                    
                    ink = SAMPLE_TEXTURE2D_GRAD(_Numerals, sampler_Numerals, cell, dx, dy).r;
                    lip = SAMPLE_TEXTURE2D_GRAD(_Numerals, sampler_Numerals, cell + float2(0, .055 / 8), dx, dy).r;
                }
                ink *= step(0, _Plate.x) * face; lip = saturate(lip * step(0, _Plate.x) * face - ink);
                s.base = lerp(s.base, s.base * .10, ink); s.rough = lerp(s.rough, .6, ink); s.ao *= 1 - ink * .5;
                s.base *= 1 + lip * .35;

                s.base = lerp(s.base, float3(.02, .016, .012), seat); s.metallic = lerp(1, .3, seat);
                s.emission = (_LampColor.rgb * core + float3(1.2, .75, .28) * core * core * .35) * _Lamp.w + _LampColor.rgb * _BaseColor.rgb * glow * .16 * (1 - seat) * _Lamp.w;
                float3 lamp = s.emission; s.emission = 0;
                // A hairline edge brighter than the display would break into dashes, so its light is limited before antialiasing.
                float3 col = min(LightSurface(s, shadow), lerp(24, .62, rimCap)) + lamp;

                open *= 1 - seat;
                if (open > 0)
                {
                    // The tape pack a little way below, shaded by the edge that stands between it and the key light.
                    float3 V0 = GetWorldSpaceNormalizeViewDir(i.ws);
                    float scale = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                    float2 toKey = TransformWorldToObjectDir(float3(normalize(KeyBox().c - i.ws).xy, 0), false).xy * scale;
                    float depth = .055;
                    float sh = saturate(.5 + Window(p + toKey * depth) / -.012 * .5);
                    float edge = saturate(-d / .03);
                    Surf t = (Surf)0;
                    t.ws = i.ws; t.N = t.geomN = s.geomN; t.ao = .35 + .5 * edge;
                    float3 tg = TurnedGrain(_Streaks, sampler_Streaks, p, 1.3);
                    t.base = float3(.150, .084, .054) * (1 + tg.r * .9 + tg.g * .5); t.metallic = .35; t.rough = .38; t.grain = .5;
                    t.groove = tg.r; t.across = s.across; t.spread = .5;
                    col = lerp(col, LightSurface(t, shadow * sh) + _LampColor.rgb * glow * .015, open);
                }
                col *= _StudioTilt.z;
                return float4(Dithered(col, i.cs.xy), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert(float4 p : POSITION, float3 n : NORMAL) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(p.xyz);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(n), _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            float4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
