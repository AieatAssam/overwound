Shader "Overwound/Meter"
{
    // A backlit needle meter: printed card, needle with its shadow, and glass.
    Properties
    {
        [NoScaleOffset] _Face ("Printed face", 2D) = "white" {}
        _Value ("Needle", Range(-0.05,1.05)) = 0.92
        _Glow ("Backlight", Float) = 1
        _Aspect ("Aspect", Float) = 1.7778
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
                float _Value, _Glow, _Aspect;
            CBUFFER_END
            TEXTURE2D(_Face); SAMPLER(sampler_Face);
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vert(float4 p : POSITION, float2 uv : TEXCOORD0) { V o; o.ws = TransformObjectToWorld(p.xyz); o.cs = TransformWorldToHClip(o.ws); o.uv = uv; return o; }

            float Needle(float2 q, float a, float w0, float w1)
            {
                float2 d = float2(sin(a), cos(a)); float t = clamp(dot(q, d), 0, 1.02);
                return length(q - d * t) - lerp(w0, w1, t);
            }
            float4 frag(V i) : SV_Target
            {
                float2 p = float2((i.uv.x - .5) * _Aspect, i.uv.y);       // height units, origin at the bottom middle
                float2 q2 = abs(float2(p.x, p.y - .5)) - float2(_Aspect, 1) * .5 + .05;
                float d = length(max(q2, 0)) + min(max(q2.x, q2.y), 0) - .05;
                float px = length(fwidth(p)) * .7;
                float3 card = float3(1.0, .66, .32) * .74;
                float3 print = SAMPLE_TEXTURE2D(_Face, sampler_Face, i.uv).rgb;
                // Two small lamps sit in the lower corners, so the card is brightest there and falls off towards the top.
                float l = exp(-dot(p - float2(-.62, .02), p - float2(-.62, .02)) * 1.3) + exp(-dot(p - float2(.62, .02), p - float2(.62, .02)) * 1.3);
                float3 back = card * (.62 + .95 * l) * _Glow;
                float2 piv = p - float2(0, -.16);
                float a = radians(lerp(-47, 47, _Value));
                float shade = smoothstep(-.012, .03, Needle(piv + float2(-.022, .030), a, .008, .004));
                float n = saturate(.5 - Needle(piv, a, .0085, .0040) / px);
                float3 col = back * print * lerp(.55, 1, shade);
                col = lerp(col, float3(.035, .018, .012), n);
                // Black boss that hides the pivot.
                float boss = length(p - float2(0, -.16)) - .30;
                col = lerp(col * lerp(.55, 1, smoothstep(0, .06, boss)), float3(.020, .018, .017) + .03 * smoothstep(-.02, 0, boss), saturate(.5 - boss / px));
                col *= lerp(.35, 1, smoothstep(0, .16, -d)) * lerp(.62, 1, smoothstep(0, .22, 1 - p.y));
                // Glass: a soft diagonal window reflection.
                float g = smoothstep(.02, .0, abs(p.x * .55 + p.y - .72 - _StudioTilt.x * .2) - .16) * .055 + .012;
                col += g * float3(1, .95, .88);
                return float4(col * _StudioTilt.z, saturate(.5 - d / px));
            }
            ENDHLSL
        }
    }
}
