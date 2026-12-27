Shader "Overwound/Machined"
{
    // Every solid part: turned and brushed metal, anodised plate, paint, enamel, wood.
    Properties
    {
        _BaseColor ("Colour", Color) = (0.8, 0.65, 0.42, 1)
        _Metallic ("Metallic", Range(0,1)) = 1
        _Roughness ("Roughness", Range(0.03,1)) = 0.28
        [KeywordEnum(None, Turned, Brushed)] _Grain ("Grain", Float) = 0
        _Spread ("Highlight stretch across the grain", Range(0,1)) = 0.35
        _GrainScale ("Grain scale", Float) = 1
        _GrainDepth ("Grain contrast", Range(0,1)) = 0.35
        _Bump ("Orange peel or crackle", Range(0,1)) = 0
        _BumpScale ("Bump scale", Float) = 8
        [NoScaleOffset] _Streaks ("Streaks", 2D) = "gray" {}
        [Toggle(_WOOD)] _Wood ("Wood", Float) = 0
        [NoScaleOffset] _WoodAlbedo ("Wood albedo", 2D) = "white" {}
        [NoScaleOffset] _WoodDetail ("Wood detail", 2D) = "gray" {}
        _WoodST ("Wood scale and offset", Vector) = (0.06,0.08,0.25,0.5)
        [HDR] _Emission ("Emission", Color) = (0,0,0,0)
        _Lift ("Brightness", Float) = 1
        _Anchor ("Reflections fixed to the dial", Float) = 0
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
            #pragma multi_compile_instancing
            #pragma multi_compile_local_fragment _GRAIN_NONE _GRAIN_TURNED _GRAIN_BRUSHED
            #pragma multi_compile_local_fragment _ _WOOD
            #include "Surface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _WoodST; float4 _Emission;
                float _Metallic, _Roughness, _Spread, _GrainScale, _GrainDepth, _Bump, _BumpScale, _Lift, _Anchor;
            CBUFFER_END
            TEXTURE2D(_Streaks); SAMPLER(sampler_Streaks);
            TEXTURE2D(_WoodAlbedo); SAMPLER(sampler_WoodAlbedo);
            TEXTURE2D(_WoodDetail); SAMPLER(sampler_WoodDetail);

            struct A { float4 pos : POSITION; float3 n : NORMAL; float4 col : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 os : TEXCOORD2; float4 col : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.ws = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n); o.os = i.pos.xyz; o.col = i.col;
                return o;
            }

            // Two rotated copies of the blotch channel make an even, non-directional texture.
            float Pebble(float2 x) { return SAMPLE_TEXTURE2D(_Streaks, sampler_Streaks, x * .31).b + SAMPLE_TEXTURE2D(_Streaks, sampler_Streaks, float2(x.y, -x.x) * .43).b; }

            float4 frag(V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Surf s = (Surf)0;
                s.ws = i.ws; s.geomN = normalize(i.n); s.N = s.geomN; s.ao = i.col.r;
                s.base = _BaseColor.rgb; s.metallic = _Metallic; s.rough = _Roughness; s.grain = _GrainDepth;
                s.anchor = _Anchor; float3 g = 0;

            #if defined(_WOOD)
                float2 wuv = i.ws.xy * _WoodST.xy + _WoodST.zw;
                float3 det = SAMPLE_TEXTURE2D(_WoodDetail, sampler_WoodDetail, wuv).rgb;
                s.base *= SAMPLE_TEXTURE2D(_WoodAlbedo, sampler_WoodAlbedo, wuv).rgb;
                s.N = normalize(s.N + float3((det.r - .5) * -.30, (det.g - .5) * .30, 0));
                s.rough = saturate(_Roughness + (det.b - .5) * .5);
                s.across = float3(1, 0, 0); s.spread = 0.10; s.grain = 0;
            #elif defined(_GRAIN_TURNED)
                // Grooves circle the part's own axis, so the highlight fans along the radius and stands still while the part turns.
                s.across = float3(normalize(TransformObjectToWorldDir(float3(i.os.xy, 0), false).xy + 1e-5), 0); s.spread = _Spread;
                g = TurnedGrain(_Streaks, sampler_Streaks, i.os.xy, _GrainScale);
            #elif defined(_GRAIN_BRUSHED)
                s.across = normalize(TransformObjectToWorldDir(float3(0, 1, 0))); s.spread = _Spread;
                g = SAMPLE_TEXTURE2D(_Streaks, sampler_Streaks, i.os.xy * float2(.10, 1) * _GrainScale).rgb - .5;
            #endif
                s.groove = g.r * .8 + g.g * .6;
                s.rough = saturate(s.rough + g.b * .12);
                s.base *= 1 + s.groove * _GrainDepth * .7;
                s.spread *= lerp(.25, 1, smoothstep(.75, .98, abs(s.geomN.z))); // faces keep their grooves, bevels are polished

                if (_Bump > 0)
                {
                    float2 q = i.os.xy * _BumpScale, e = float2(.02, 0);
                    float h0 = Pebble(q); s.N = normalize(s.N + float3(Pebble(q + e.xy) - h0, Pebble(q + e.yx) - h0, 0) * _Bump * -9);
                }
                s.emission = _Emission.rgb * lerp(1, i.col.g, _Emission.a);
                float3 col = LightSurface(s, KeyShadow(i.ws, s.geomN, i.cs.xy)) * _Lift * _StudioTilt.z;
                // An edge that turns within a pixel or two would sparkle along its length, so its light is limited before antialiasing.
                col = min(col, lerp(24, .60, saturate(length(fwidth(s.geomN)) * 2.5 - .25)));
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
