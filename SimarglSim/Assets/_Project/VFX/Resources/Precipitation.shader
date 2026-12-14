Shader "SIMARGL/Precipitation"
{
    Properties
    {
        _Snow ("Snow", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="ForwardOnly" }
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Snow;
            CBUFFER_END
            struct Input { float3 p : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 p : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            Varyings Vert(Input v)
            {
                Varyings o;
                o.p=TransformObjectToHClip(v.p);
                o.uv=v.uv*2-1;
                o.color=v.color;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float radius=length(i.uv);
                float edge=sin(6*atan2(i.uv.x,i.uv.y+.001))*.10;
                float flake=1-smoothstep(.30,.98,radius+edge);
                float drop=pow(saturate(1-dot(i.uv,i.uv)),1.15);
                float fade=saturate((i.p.w-.22)*1.7)*saturate((41-i.p.w)*.07);
                float a=lerp(drop,flake,_Snow)*i.color.a*fade;
                return float4(lerp(float3(.7,.79,.89),float3(.95,.975,1),_Snow)*.97,a);
            }
            ENDHLSL
        }
    }
}
