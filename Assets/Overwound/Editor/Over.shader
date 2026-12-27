Shader "Hidden/Overwound/Over"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    SubShader { Pass { Blend One OneMinusSrcAlpha ZTest Always ZWrite Off Cull Off
        HLSLPROGRAM
        #pragma vertex vert_img
        #pragma fragment frag
        #include "UnityCG.cginc"
        sampler2D _MainTex; float4 frag(v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
        ENDHLSL } }
}
