#define ApplyVertexModification BaseVertexModification
#define GetSurfaceAndBuiltinData BaseSurfaceAndBuiltinData
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
#undef ApplyVertexModification
#undef GetSurfaceAndBuiltinData

float _SIMARGL_WindSpeed;
float4 _SIMARGL_WindDirection;
#include "WeatherSurface.hlsl"
float4 _LandscapeGust;
float _LandscapeVariation, _LandscapeGrassRange;
float _SIMARGL_Skylight;
TEXTURE2D(_GroundMoss);
TEXTURE2D(_GroundMossNormals);
float4 _SIMARGL_Palette;

void ApplyVertexModification(AttributesMesh input, float3 normalWS, inout float3 positionRWS, float3 timeParameters)
{
    #if defined(TREE_CARD) || defined(LANDSCAPE_RIM) || defined(LANDSCAPE_ROCK)
        return;
    #endif
    float3 p = GetAbsolutePositionWS(positionRWS);
    float h = max(0,p.y-GetAbsolutePositionWS(TransformObjectToWorld(float3(0,0,0))).y);
    float intensity = saturate(_SIMARGL_WindSpeed * .14);
    float3 origin=GetAbsolutePositionWS(TransformObjectToWorld(float3(0,0,0)));
    float phase=LandHash(floor(origin.xz*4))*6.283;
    float wave=sin(dot(p.xz,float2(.23,.17))-timeParameters.x*1.87+phase);
    float ripple=sin(dot(p.xz,float2(1.28,-.74))+timeParameters.x*4.5+phase);
    float gust=sin(dot(origin.xz,float2(.07,.08))-timeParameters.x*_LandscapeGust.y);
    float bend=min(.29,h*.021)*smoothstep(.15,4,h);
    #if defined(MEADOW_BLADES)
        float2 spread=p.xz-origin.xz;
        positionRWS.xz+=spread*.37;
        bend=h*saturate(h*4)*.33;
        float fade=1-smoothstep(.71,1,length(p-_WorldSpaceCameraPos)/max(1,_LandscapeGrassRange));
        positionRWS.y-=h*(1-fade);
    #elif defined(LOW_SHRUB)
        bend=.068*h*saturate(h*3);
    #elif defined(WOODY_STEM)
        bend*=.065*smoothstep(1.5,4.5,h);
    #endif
    float2 direction = _SIMARGL_WindDirection.xz;
    direction = dot(direction,direction) > .001 ? normalize(direction) : float2(.82,.58);
    positionRWS.xz += direction*bend*intensity*_LandscapeGust.w*(.54+.75*wave+_LandscapeGust.z*ripple+_LandscapeGust.x*gust);
}

void GetSurfaceAndBuiltinData(FragInputs input,float3 V,inout PositionInputs posInput,out SurfaceData s,out BuiltinData b)
{
    BaseSurfaceAndBuiltinData(input,V,posInput,s,b);
    float3 p = GetAbsolutePositionWS(input.positionRWS);
    #if defined(LANDSCAPE_RIM)
        s.baseColor=ParcelColor(p.xz-GetAbsolutePositionWS(TransformObjectToWorld(float3(0,0,0))).xz);
        return;
    #endif
    float patchiness = sin(p.x*1.23+p.z*.8)*sin(p.z*.57-p.x*.59);
    float up = s.normalWS.y + patchiness*.13;
    float3 origin=GetAbsolutePositionWS(TransformObjectToWorld(float3(0,0,0)));
    float hue=(LandHash(floor(origin.xz*2))-.5)*_LandscapeVariation;
    float cover=1;
    #if defined(TREE_CARD)
        up=max(up,.48+patchiness*.27);
        cover=.58;
        s.normalWS=normalize(s.normalWS+float3(0,.65,0));
    #elif defined(MEADOW_BLADES)
        float tip=saturate(input.texCoord0.y);
        float meadow=LandNoise(p.xz*.34);
        s.baseColor*=lerp(float3(.14,.15,.09),float3(.65,.59,.45),tip)*(.56+.46*meadow);
        s.normalWS=normalize(s.normalWS+float3(0,.45,0));
        up=max(up,input.texCoord0.y*.7);
    #endif
    #if defined(LANDSCAPE_ROCK)
        float damp=LandNoise(p.xz*1.6);
        s.baseColor*=.83+.29*damp;
        s.perceptualSmoothness=min(.28,s.perceptualSmoothness);
        UNITY_BRANCH if(_FieldGeometry.w>0 && length(p-_WorldSpaceCameraPos)<38)
        {
            float2 uv=(p.xz+p.y*float2(.44,.25))*.76;
            float mask=smoothstep(.4,.76,damp*.46+LandNoise(uv*9)*.26+.25*saturate(s.normalWS.y)+.13*_SIMARGL_Wetness);
            float3 moss=SAMPLE_TEXTURE2D_LOD(_GroundMoss,sampler_Landscape_trilinear_repeat,uv,1).rgb;
            float2 grain=SAMPLE_TEXTURE2D_LOD(_GroundMossNormals,sampler_Landscape_trilinear_repeat,uv,1).rg-.22;
            s.normalWS=normalize(s.normalWS+float3(grain.x,0,grain.y)*mask*.4);
            s.baseColor=lerp(s.baseColor,moss*float3(.79,.69,.55),mask*.73);
        }
    #elif defined(WOODY_STEM)
        hue=0;
        cover=.74;
    #endif
    #if !defined(WOODY_STEM) && !defined(LANDSCAPE_ROCK)
        float lum=dot(s.baseColor,float3(.2126,.7152,.0722));
        float green=saturate((s.baseColor.g-max(s.baseColor.r,s.baseColor.b))*4);
        s.baseColor=lerp(s.baseColor,lum.xxx,.11+.26*green)*float3(1,.92,.91);
    #endif
    s.baseColor*=float3(.95+hue,.97+hue*.63,1-hue*.34)*(1-.18*_SIMARGL_Wetness);
    s.perceptualSmoothness=min(.52,s.perceptualSmoothness+.16*_SIMARGL_Wetness);
    #if !defined(TREE_CARD)
        LandSnow(s,p,up,cover);
    #endif
    float hemisphere = .51 + .32*s.normalWS.y + .04*patchiness;
    float3 bounce = s.baseColor * float3(.87,.96,1) * _SIMARGL_Skylight * hemisphere;
    b.bakeDiffuseLighting = max(b.bakeDiffuseLighting,bounce);
}
