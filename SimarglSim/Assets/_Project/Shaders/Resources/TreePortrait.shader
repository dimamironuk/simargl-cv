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
        float _Cut, _SIMARGL_Snow;
        float4x4 _Local;
        struct Varying { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float shade : TEXCOORD1; float up : TEXCOORD2; };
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
            o.up = normalize(mul((float3x3)_Local,input.normal)).y;
            o.shade = .68 + .42*p.y + .23*abs(dot(input.normal,float3(.5,.8,-.3)));
            return o;
        }
        half4 frag(Varying input) : SV_Target {
            half4 c = tex2D(_Albedo,input.uv)*_Tint;
            clip(c.a - _Cut);
            float coat = _SIMARGL_Snow * smoothstep(.04,.75,input.up);
            float3 albedo = lerp(c.rgb,float3(.62,.7,.82),coat);
            return half4(albedo*input.shade,1);
        }
        ENDCG
    }
}
}
