Shader "Hidden/Simargl/ShapeStudio"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Generated landscape", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4x4 _ToLocal;
            float3 _Center;
            float4 _Perspective;
            float4 _Paint;
            float3 _Sun;
            int _Shape;

            float distanceToSurface(float3 p)
            {
                if (_Shape == 0)
                {
                    float3 d = abs(p) - 0.415;
                    return length(max(d,0)) + min(max(d.x,max(d.y,d.z)),0) - 0.075;
                }
                if (_Shape == 1) return length(p) - 0.60;
                if (_Shape == 2)
                {
                    float2 d = float2(length(p.xz),abs(p.y)) - float2(0.46,0.49);
                    return length(max(d,0)) + min(max(d.x,d.y),0) - 0.06;
                }
                if (_Shape == 3)
                {
                    p.y -= clamp(p.y,-0.365,0.365);
                    return length(p) - 0.39;
                }
                return length(float2(length(p.xz)-0.49,p.y)) - 0.20;
            }

            float3 surfaceNormal(float3 p)
            {
                const float2 e = float2(0.001,0);
                return normalize(float3(
                    distanceToSurface(p+e.xyy) - distanceToSurface(p-e.xyy),
                    distanceToSurface(p+e.yxy) - distanceToSurface(p-e.yxy),
                    distanceToSurface(p+e.yyx) - distanceToSurface(p-e.yyx)));
            }

            float3 solid(float2 uv, float3 backdrop)
            {
                float3 direction = normalize(float3((uv-0.5)*_Perspective.xy,1));
                float depth = dot(direction,_Center);
                float3 nearest = direction*depth - _Center;
                if (dot(nearest,nearest) > 0.72) return backdrop;

                float3 ray = mul((float3x3)_ToLocal,direction);
                float3 p = mul((float3x3)_ToLocal,nearest) - ray;
                float tolerance = depth * _Perspective.y * _Perspective.w * 0.13;
                float travel = 0;
                [loop] for (int step = 0; step < 56; step++)
                {
                    float gap = distanceToSurface(p);
                    if (gap < tolerance) break;
                    travel += gap;
                    if (travel > 2) return backdrop;
                    p += ray*gap;
                }
                if (distanceToSurface(p) > tolerance) return backdrop;

                float3 n = mul(surfaceNormal(p),(float3x3)_ToLocal);
                float3 key = normalize(_Sun);
                float3 fill = normalize(float3(0.90,0.10,-0.42));
                float3 eye = -direction;
                float diffuse = saturate(dot(n,key));
                float highlight = pow(saturate(dot(n,normalize(key+eye))),36);
                float sheen = pow(1-saturate(dot(n,eye)),3);
                float ao = saturate(distanceToSurface(p + mul((float3x3)_ToLocal,n)*0.24)/0.24);
                float3 paint = _Paint.rgb * (0.52 + 0.59*diffuse + 0.16*saturate(dot(n,fill)) + n.y*0.12);
                float3 ambient = lerp(float3(.61,.68,.48),float3(.78,.88,1),n.y*.5+.5);
                paint += ambient * (0.07 + 0.16*sheen + 0.04*saturate(-n.y));
                paint += 0.30*highlight + 0.15*pow(saturate(dot(n,normalize(float3(0.58,0.74,0.32)))),6);
                return paint * lerp(0.61,1,ao);
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 d = _Perspective.zw * 0.25;
                float3 a = solid(i.uv-d,-1.0);
                float3 b = solid(i.uv+d,-1.0);
                float coverage = step(0,a.r)+step(0,b.r);
                clip(coverage-.5);
                float3 rgb = saturate((max(0,a)+max(0,b))/coverage);
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = GammaToLinearSpace(rgb);
                #endif
                return float4(rgb,coverage*.5);
            }
            ENDCG
        }
    }
}
