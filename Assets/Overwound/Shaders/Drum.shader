Shader "Overwound/Drum"
{
    // A row of counter wheels behind one window, or (Lit = 1) a row of glowing amber digits behind smoked glass.
    Properties
    {
        [NoScaleOffset] _Digits ("Digits", 2D) = "black" {}
        [NoScaleOffset] _Suffix ("Suffixes", 2D) = "black" {}
        _Lit ("Lit", Float) = 0
        [HDR] _Ink ("Ink", Color) = (0.86, 0.78, 0.62, 1)
        _Shape ("Aspect, corner, count, suffix count", Vector) = (4, 0.12, 6, 1)
        _Mark ("Mark after cell, kind 0 none 1 comma 2 point", Vector) = (3, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Studio.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Ink, _Shape, _Mark; float _Lit;
                float _Pos[12]; float _Blur[12]; float _Dim[12];
            CBUFFER_END
            TEXTURE2D(_Digits); SAMPLER(sampler_Digits);
            TEXTURE2D(_Suffix); SAMPLER(sampler_Suffix);
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vert(float4 p : POSITION, float2 uv : TEXCOORD0) { V o; o.ws = TransformObjectToWorld(p.xyz); o.cs = TransformWorldToHClip(o.ws); o.uv = uv; return o; }

            float Digit(float x, float v, float blur, float2 gx, float2 gy, bool suffix)
            {
                // Wheels carry the digits upwards as they count. Wrapping happens in the texture row, so gradients are passed in.
                float ink = 0; float n = suffix ? 16 : 10;
                for (int i = 0; i < 5; i++)
                {
                    float row = v + (i - 2) * blur * .22;
                    float r = frac(row / n) * n, cell = floor(r), f = r - cell; // f: 0 at the top of the cell
                    float2 uv = float2(x, 1 - (cell + f) / n);
                    ink += suffix ? SAMPLE_TEXTURE2D_GRAD(_Suffix, sampler_Suffix, uv, gx / float2(1, n), gy / float2(1, n)).r : SAMPLE_TEXTURE2D_GRAD(_Digits, sampler_Digits, uv, gx / float2(1, n), gy / float2(1, n)).r;
                }
                ink *= .2;
                // A wheel too fast to read becomes one even smear instead of a stack of digits.
                float fast = smoothstep(.30, .70, blur);
                if (fast > 0)
                {
                    float smear = 0;
                    for (int j = 0; j < 20; j++) { float2 uv = float2(x, (j + .5) / 20); smear += suffix ? 0 : SAMPLE_TEXTURE2D_LOD(_Digits, sampler_Digits, uv, 1).r; }
                    ink = lerp(ink, smear * .05 * .6, fast);
                }
                return ink;
            }

            float4 frag(V i) : SV_Target
            {
                float2 uv = i.uv, half2 = float2(_Shape.x, 1) * .5, p = (uv - .5) * float2(_Shape.x, 1);
                float2 q = abs(p) - half2 + _Shape.y; float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - _Shape.y;
                float px = length(fwidth(p)) * .7;
                float alpha = saturate(.5 - d / px);
                float cells = _Shape.z + _Shape.w;
                float margin = .10; // in heights
                float inner = _Shape.x - margin * 2, cw = inner / cells;
                float cx = (p.x + inner * .5) / cw; int c = clamp((int)floor(cx), 0, (int)cells - 1); float fx = cx - c;
                bool suffix = c >= (int)_Shape.z;
                float3 col;

                float y = p.y * 2; // -1 to 1
                if (_Lit < .5)
                {
                    float ang = asin(clamp(y * .80, -1, 1));
                    float row = .5 - ang * 1.02; // in digits from the centre of the wheel's current one
                    float tx = (fx - .5) * 1.10 + .5;
                    float s = row; // gradients in cell units
                    float2 gx = float2(ddx(p.x) / cw * 1.1, -ddx(s)), gy = float2(ddy(p.x) / cw * 1.1, -ddy(s));
                    float ink = Digit(tx, _Pos[c] + row, _Blur[c], gx, gy, suffix) * step(abs(tx - .5), .5);
                    float cs = cos(ang);
                    float edge = min(fx, 1 - fx) * cw;
                    float gap = saturate((edge - .012) / px * .5 + .5);
                    float side = saturate(edge / .05);
                    float3 body = float3(.030, .028, .026);
                    float3 dk, df; StudioDiffuse(i.ws, normalize(float3(0, sin(ang), -cs)), dk, df);
                    float3 light = dk + df;
                    float sheen = pow(saturate(1 - abs(ang - .52) * 1.9), 3) * .055;
                    float3 paint = _Ink.rgb * lerp(1, .30, _Dim[c]);
                    col = lerp(body, paint, ink) * light * 1.9 + sheen * (1 - ink * .5);
                    col *= lerp(.35, 1, side) * gap;
                    col *= lerp(.12, 1, smoothstep(-.98, -.35, -y)) * lerp(.30, 1, smoothstep(-1.02, -.55, y)); // the window frame shades the top most
                }
                else
                {
                    float row = .5 - y * .5 * 1.12; float tx = (fx - .5) * 1.05 + .5;
                    float2 gx = float2(ddx(p.x) / cw * 1.05, -ddx(row)), gy = float2(ddy(p.x) / cw * 1.05, -ddy(row));
                    float ink = row > 0 && row < 1 ? Digit(tx, _Pos[c] + row, 0, gx, gy, suffix) * step(abs(tx - .5), .5) : 0;
                    float halo = exp(-dot(p, p) * 2.2 / (_Shape.x * .6));
                    col = float3(.016, .010, .007) + _Ink.rgb * (.010 * halo) + _Ink.rgb * ink * (1 - _Dim[c]);
                    float3 key, fill; Studio(i.ws, float3(.0, .28, -.96), .25, key, fill);
                    col += fill * .035 * smoothstep(-.2, 1, y);
                    col *= lerp(.35, 1, smoothstep(-1, -.6, -y));
                }

                if (_Mark.y > .5)
                {
                    float2 m = float2(p.x + inner * .5 - _Mark.x * cw, p.y + .27);
                    float dot1 = length(m) - .046;
                    if (_Mark.y < 1.5) { float2 t = float2(.006, -.004) , e = float2(-.034, -.112) - t, a = m - t; float f = saturate(dot(a, e) / dot(e, e)); dot1 = min(dot1, length(a - e * f) - lerp(.040, .009, f)); } // a tapering tail
                    col = lerp(col, _Ink.rgb * (_Lit > .5 ? 1 : .58 + .8 * m.y), saturate(.5 - dot1 / px));
                }
                col *= lerp(.25, 1, saturate(-d / .05));
                return float4(Dithered(col * _StudioTilt.z, i.cs.xy), alpha);
            }
            ENDHLSL
        }
    }
}
