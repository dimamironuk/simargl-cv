Shader "Hidden/Simargl/SnowCanopy" {
Properties { _MainTex ("Albedo", 2D) = "white" {} _Cover ("Coverage", Float) = 1 }
SubShader {
    Cull Off ZWrite Off ZTest Always
    Pass {
        CGPROGRAM
        #pragma vertex vert_img
        #pragma fragment frag
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float _Cover;
        half4 frag(v2f_img i) : SV_Target {
            half4 col = tex2D(_MainTex, i.uv);
            float2 p = i.uv*6.283185;
            float noise = sin(p.x*7 + cos(p.y*5)) * sin(p.y*9) + .4*sin(p.x*39+p.y*43);
            float light = dot(col.rgb, float3(.21,.72,.07));
            float mask = smoothstep(-.55,.58,light*2.7 + noise*.38 + .14);
            col.rgb = lerp(col.rgb*.42, float3(.77,.85,.94)*(.85+.10*noise), mask*_Cover);
            return col;
        }
        ENDCG
    }
}
}
