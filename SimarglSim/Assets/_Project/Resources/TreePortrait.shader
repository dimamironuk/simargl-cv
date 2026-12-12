Shader "Hidden/Simargl/TreePortrait" {
SubShader {
    Cull Off ZWrite On ZTest LEqual
    Pass {
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "UnityCG.cginc"
        sampler2D _Albedo;
        float4 _Tint, _Origin, _Extent;
        float _Cut;
        float4x4 _Local;
        struct Varying { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float shade : TEXCOORD1; };
        Varying vert(appdata_base input) {
            Varying o;
            float3 p = (mul(_Local,input.vertex).xyz - _Origin.xyz) / _Extent.xyz;
            o.pos = float4(2*p.xy, .5 + p.z*.95, 1);
            #if UNITY_UV_STARTS_AT_TOP
                o.pos.y *= -1;
            #endif
            #if defined(UNITY_REVERSED_Z)
                o.pos.z = 1-o.pos.z;
            #endif
            o.uv = input.texcoord.xy;
            o.shade = .68 + .42*p.y + .23*abs(dot(input.normal,float3(.5,.8,-.3)));
            return o;
        }
        half4 frag(Varying input) : SV_Target {
            half4 c = tex2D(_Albedo,input.uv)*_Tint;
            clip(c.a - _Cut);
            return half4(c.rgb*input.shade,1);
        }
        ENDCG
    }
}
}
