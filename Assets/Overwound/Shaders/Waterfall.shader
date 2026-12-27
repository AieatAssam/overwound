Shader "Overwound/Waterfall"
{
    // The spectrogram inside the scope window: a height field of recent sound drawn as fine glowing lines that hide what is behind them.
    Properties
    {
        [NoScaleOffset] _History ("Height, alignment", 2D) = "black" {}
        [HDR] _Low ("Quiet colour", Color) = (0.75, 0.30, 0.07, 1)
        [HDR] _High ("Loud colour", Color) = (3.4, 1.55, 0.42, 1)
        [HDR] _AlignColor ("Alignment colour", Color) = (0.35, 2.3, 2.4, 1)
        _Rect ("Window centre and half size, world", Vector) = (0, 0, 2, 1)
        _Scroll ("Newest row, fraction, rows, columns", Vector) = (0, 0, 72, 128)
        _Style ("Line weight, height, yaw, fill", Vector) = (1, 1, -0.16, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite On ZTest LEqual Blend One OneMinusSrcAlpha // dark between the lines hides what is behind a crest, and melts into the glass at the edges
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Studio.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Low, _High, _AlignColor, _Rect, _Scroll, _Style;
            CBUFFER_END
            TEXTURE2D(_History); SAMPLER(sampler_History);
            struct V { float4 cs : SV_POSITION; float2 g : TEXCOORD0; float3 hav : TEXCOORD1; float2 local : TEXCOORD2; };

            float2 Sample(float u, float v)
            {
                float row = _Scroll.x - 1 - v + .5; // v counts whole rows, so a crest never falls between two samples
                return SAMPLE_TEXTURE2D_LOD(_History, sampler_History, float2(u, row / _Scroll.z), 0).rg;
            }

            V vert(float2 uv : TEXCOORD0)
            {
                V o; float u = uv.x, k = uv.y, v = (k + _Scroll.y) / (_Scroll.z - 2); // every mesh row rides along with its own moment
                float2 s = Sample(u, k);
                float fade = smoothstep(0, .05, v) * smoothstep(0, .34, 1 - v) * smoothstep(0, .06, u) * smoothstep(0, .06, 1 - u);
                float h = s.x * fade * _Style.y * (1 - v * .35);
                float top = lerp(.60, .34, saturate(v * 2)), rise = top * (1 - exp(-h / top)); // a crest leans towards the ceiling of the window and never reaches it
                float aspect = _Rect.z / _Rect.w;
                // A small camera of its own looks down on the sheet.
                float width = max(aspect * 3.3, 3.6), depth = 3.6;
                float3 P = float3((u - .5) * width, rise * 2.6, (v - .5) * depth);
                float ys, yc; sincos(_Style.z * min(1, 3 / aspect) + _StudioTilt.x * .10, ys, yc);
                P = float3(P.x * yc - P.z * ys, P.y, P.x * ys + P.z * yc);
                float ps, pc; sincos(.52 + _StudioTilt.y * .05, ps, pc);
                float3 C = float3(P.x, P.y * pc + P.z * ps, P.z * pc - P.y * ps);
                float w = (C.z + 5.6) / 5.6;
                float2 scr = float2(C.x / w / aspect, C.y / w * 1.12 - .30);
                o.local = scr;
                float3 ws = float3(_Rect.xy + scr * _Rect.zw, -.036 + saturate((C.z + 7) / 12) * .030);
                o.cs = TransformWorldToHClip(ws);
                o.g = float2(u * (_Scroll.w - 1), k);
                o.hav = float3(h, s.y, v);
                return o;
            }

            float Line(float x, float every, float weight)
            {
                x /= every; float w = fwidth(x); float d = abs(frac(x + .5) - .5);
                float a = saturate(1 - d / max(w * weight, 1e-5));
                return a * saturate(1.6 - w * 2.6); // let lines dissolve before they turn into moire
            }

            float4 frag(V i) : SV_Target
            {
                float2 e = 1 - abs(i.local); clip(min(e.x, e.y));
                float v = i.hav.z, h = i.hav.x;
                // Rows travel with the sound; columns stay put.
                float rows = Line(i.g.y, 1, 1.15 * _Style.x), cols = Line(i.g.x, 2, .95 * _Style.x);
                float loud = saturate(h * 1.25);
                float3 amber = lerp(_Low.rgb, _High.rgb, loud);
                float3 cyan = _AlignColor.rgb * (.22 + loud);
                float3 ink = lerp(amber, cyan, saturate(i.hav.y));
                float far = pow(saturate(1 - v), 1.15), near = smoothstep(0, .06, v);
                float3 col = ink * (rows * (.38 + loud * .9) + cols * (.16 + loud * .4)) * far;
                col += ink * loud * loud * .10 * far * _Style.w;   // a breath of light inside the peaks
                col *= near * smoothstep(0, .10, min(e.x, e.y));
                float solid = near * smoothstep(0, .10, min(e.x, e.y)) * saturate((1 - v) * 5);
                return float4(col * _StudioTilt.z, solid);
            }
            ENDHLSL
        }
    }
}
