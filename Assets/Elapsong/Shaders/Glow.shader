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
            Blend One One ZWrite Off ZTest Always Cull Off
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
                // Beam: spreads slightly as it climbs out of the hub past the bezel.
                float y = p.y - .16, up = saturate(y / 1.9);
                float w = .018 + .16 * up * (1 + t * .5);
                float beam = exp(-p.x * p.x / (w * w)) * smoothstep(0, .12, y) * pow(saturate(1.12 - up), 1.6);
                float shafts = 0;
                for (int s = 0; s < 5; s++) { float a = (Hash(s + 3) - .5) * .5; float x = p.x - y * a; float ww = .008 + .03 * up; shafts += exp(-x * x / (ww * ww)) * (.35 + .65 * Hash(s + 11)); }
                float b = (beam * 1.1 + shafts * .35 * smoothstep(.1, .5, y) * saturate(1.1 - up)) * env;
                // Shock ring.
                float R = .2 + 1.75 * (1 - exp(-t * 2.4)), thick = .010 + .05 * t;
                float dr = r - R; float ring = exp(-dr * dr / (thick * thick)) + .30 * exp(-max(-dr, 0) * 9) * step(dr, 0);
                ring *= exp(-t * 3.0) * .55;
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
