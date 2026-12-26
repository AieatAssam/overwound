Shader "Elapsong/Glow"
{
    // Light that belongs to an alignment: the beam at the needle, the ring that runs outwards, and thin rays. Purely additive.
    Properties
    {
        [HDR] _Color ("Colour", Color) = (0.35, 2.0, 2.2, 1)
        _State ("Age, strength, rays, size", Vector) = (0, 0, 0, 2)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Studio.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _State;
            CBUFFER_END
            struct V { float4 cs : SV_POSITION; float2 p : TEXCOORD0; };
            V vert(float4 p : POSITION, float2 uv : TEXCOORD0) { V o; o.cs = TransformObjectToHClip(p.xyz); o.p = (uv - .5) * 2 * _State.w; return o; } // dial radii

            float Hash(float n) { return frac(sin(n * 78.233) * 43758.5453); }
            float4 frag(V i) : SV_Target
            {
                float t = _State.x, k = _State.y; float2 p = i.p; float r = length(p);
                float env = exp(-t * 2.6) * saturate(t * 24);
                // The needle lights up: a hot line from hub to scale with a soft veil that ends just past the bezel.
                float y = p.y - .16, up = saturate(y / .95);
                float w = .012 + .070 * up * (1 + t * .5);
                float beam = exp(-p.x * p.x / (w * w)) * smoothstep(0, .12, y) * (1 - smoothstep(.62, 1.12, y));
                float veil = exp(-p.x * p.x / (.05 + .10 * up)) * smoothstep(0, .5, y) * (1 - smoothstep(.45, 1.15, y));
                float2 tip = p - float2(0, .93); float star = .020 / (.020 + dot(tip * float2(.55, 1.6), tip * float2(.55, 1.6)));
                float b = (beam * 1.0 + veil * .16 + star * star * .8) * env;
                // A wave runs out over the reels, then stays for a moment as light in the scale channel.
                float R = min(.2 + 1.5 * (1 - exp(-t * 3.2)), .902), wave = 1 - step(.902, R), thick = lerp(.020, .012 + .03 * t, wave);
                float dr = r - R; float ring = exp(-dr * dr / (thick * thick)) + .16 * exp(-max(-dr, 0) * 7) * step(dr, 0) * exp(-t * 2);
                ring *= exp(-t * 2.4) * .42;
                // Rays for the rarest events.
                float an = atan2(p.y, p.x), rays = 0;
                for (int n = 0; n < 14; n++) { float d = abs(fmod(an - Hash(n) * TWO_PI + 3 * PI, TWO_PI) - PI); float th = .006 / max(r, .3); rays += exp(-d * d / (th * th)) * Hash(n + 31); }
                rays *= smoothstep(.95, 1.02, r) * exp(-(r - 1) * 3.2) * exp(-t * 3.5) * _State.z;
                float2 e = saturate((_State.w - abs(p)) / .25);
                float3 col = _Color.rgb * (b + ring + rays * 1.3) * k * e.x * e.y;
                return float4(max(col, 0) * _StudioTilt.z, 0);
            }
            ENDHLSL
        }
    }
}
