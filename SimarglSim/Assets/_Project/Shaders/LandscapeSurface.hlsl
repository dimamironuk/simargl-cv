#include "WeatherSurface.hlsl"
TEXTURE2D(_TerrainField);
TEXTURE2D(_GroundMoss);
TEXTURE2D(_GroundMossNormals);
SAMPLER(sampler_Field_linear_clamp);
float4 _LandscapeTerrain, _LandscapeDetail, _LandscapeExtent;

void TerrainLitShade(float2 uv, inout TerrainLitSurfaceData state)
{
    float2 metres=uv/max(_LandscapeExtent.xy,1e-6);
    float2 warp=float2(LandNoise(metres*.14),LandNoise(metres*.11+87));
    warp+=(float2(LandNoise(metres*.052+47),LandNoise(metres*.042+2))-.5)*4;
    float2 offset=warp*_LandscapeExtent.xy*_LandscapeTerrain.y;
    TerrainSplatBlend(uv,uv+offset,state);
    float distanceXZ=length(metres+_LandscapeDetail.zw-_WorldSpaceCameraPos.xz);
    float blend=smoothstep(_LandscapeTerrain.x*.7,_LandscapeTerrain.x*2.6,distanceXZ);
    TerrainLitSurfaceData large;
    InitializeTerrainLitSurfaceData(large);
    TerrainSplatBlend(uv,(uv+offset*2)*.41+float2(.043,.027),large);
    float weight=blend*.69;
    state.albedo=lerp(state.albedo,large.albedo,weight);
    state.ao=lerp(state.ao,large.ao,weight);
    state.smoothness=lerp(state.smoothness,large.smoothness,weight);
    state.normalData=lerp(state.normalData,large.normalData,weight);
}

void GetSurfaceAndBuiltinData(inout FragInputs input,float3 V,inout PositionInputs posInput,out SurfaceData s,out BuiltinData b)
{
    float3 p=GetAbsolutePositionWS(input.positionRWS);
    float d=length(p-_WorldSpaceCameraPos);
    float2 uv=input.texCoord0.xy;
    #ifdef ENABLE_TERRAIN_PERPIXEL_NORMAL
        uv*=_TerrainHeightmapRecipSize.zw;
    #endif
    #if defined(_MASKMAP)
    UNITY_BRANCH if(d<_LandscapeDetail.x && _LayerHasMask0>0)
    {
        float2 stepUV=-V.xz/max(.32,abs(V.y))*_LandscapeDetail.y*_LandscapeExtent.xy/10;
        float2 parallax=uv;
        float depth=0;
        [loop] for(int k=0;k<10;k++)
        {
            float h=SAMPLE_TEXTURE2D_LOD(_Mask0,sampler_Splat0,parallax*_Splat0_ST.xy+_Splat0_ST.zw,0).b;
            if(depth>=1-h)break;
            parallax+=stepUV;
            depth+=.1;
        }
        float2 offset=(parallax-uv)*(1-smoothstep(_LandscapeDetail.x*.55,_LandscapeDetail.x,d));
        #ifdef ENABLE_TERRAIN_PERPIXEL_NORMAL
            offset/=_TerrainHeightmapRecipSize.zw;
        #endif
        input.texCoord0.xy+=offset;
    }
    #endif
    LandscapeBase(input,V,posInput,s,b);
    float3 n=normalize(s.geomNormalWS);
    float macro=LandNoise(p.xz*.016)*.65+LandNoise(p.xz*.073)*.35;
    float fade=smoothstep(_LandscapeTerrain.x,_LandscapeTerrain.x*3,d);
    float2 broad=mul(float2x2(.27,.17,-.17,.27),uv*_Splat0_ST.xy);
    float3 wide=SAMPLE_TEXTURE2D(_Splat0,sampler_Splat0,broad).rgb*_DiffuseRemapScale0.rgb;
    float3 ratio=clamp(wide/max(.035,dot(wide,float3(.21,.72,.07))),.35,1.8);
    s.baseColor*=lerp(1,ratio,fade*_LandscapeTerrain.y*.42)*(1+_LandscapeTerrain.y*(macro-.5));
    float steep=1-smoothstep(_LandscapeTerrain.w-.12,_LandscapeTerrain.w+.12,n.y);
    UNITY_BRANCH if(steep>.001)
    {
        float3 weight=pow(abs(n),4);
        weight/=max(.001,weight.x+weight.y+weight.z);
        float3 projX=SAMPLE_TEXTURE2D_LOD(_Splat0,sampler_Splat0,p.zy*.24,log2(max(1,d*.4))).rgb;
        float3 projZ=SAMPLE_TEXTURE2D_LOD(_Splat0,sampler_Splat0,p.xy*.24,log2(max(1,d*.4))).rgb;
        s.baseColor=lerp(s.baseColor,s.baseColor*weight.y+(projX*weight.x+projZ*weight.z)*_DiffuseRemapScale0.rgb,steep);
    }
    #if defined(_NORMALMAP)
        float3 detail=UnpackNormal(SAMPLE_TEXTURE2D(_Normal0,sampler_Splat0,p.xz*1.37));
        s.normalWS=normalize(s.normalWS+float3(detail.x,0,detail.y)*(1-steep)*_LandscapeTerrain.z*(1-smoothstep(3,24,d)));
    #endif
    float2 terrainField=SAMPLE_TEXTURE2D(_TerrainField,sampler_Field_linear_clamp,uv).rg;
    s.baseColor*=1-.43*terrainField.x;
    s.ambientOcclusion*=1-.48*terrainField.x;
    UNITY_BRANCH if(_FieldGeometry.z>0 && _ParcelRows.z==0)
    {
        float mix=(_FieldGeometry.z*smoothstep(.64,.98,n.y))*(1-.62*terrainField.x);
        float luminance=clamp(dot(s.baseColor,float3(1.2,2.5,.5)),.36,1.15);
        float amount=(.48+.52*smoothstep(3,44,d))*(.85+.24*macro);
        s.baseColor=lerp(s.baseColor,_GroundCover.rgb*luminance,amount*mix);
    }
    UNITY_BRANCH if(_FieldGeometry.w>0 && d<110)
    {
        float2 mossUV=p.xz/2.6;
        float lod=log2(max(1,d*.44));
        float3 moss=SAMPLE_TEXTURE2D_LOD(_GroundMoss,sampler_Splat0,mossUV,lod).rgb;
        float3 detail=SAMPLE_TEXTURE2D_LOD(_GroundMossNormals,sampler_Splat0,mossUV,lod).rgb;
        float coverage=smoothstep(.38,.69,LandNoise(p.xz*.37)*.52+macro*.27+terrainField.x*.27)*(1-smoothstep(65,110,d));
        s.baseColor=lerp(s.baseColor,moss*float3(1.04,.84,.75),coverage*.83);
        s.normalWS=normalize(s.normalWS+float3(detail.r-.22,0,detail.g-.22)*coverage*.33);
    }
    float damp=_SIMARGL_Wetness*(.66+.34*macro);
    float low=1-smoothstep(.12,.85,(p.y-_LandscapeExtent.z)*_LandscapeExtent.w);
    float pool=smoothstep(.3,.96,_SIMARGL_Wetness)*smoothstep(.982,.999,n.y)*_LandscapeRain.x
        *smoothstep(.43,.78,LandNoise(p.xz*.29)*.53+low*.21+terrainField.y*.26);
    s.baseColor*=1-.27*damp-.12*pool;
    s.perceptualSmoothness=lerp(lerp(s.perceptualSmoothness,.71,damp),.975,pool);
    s.normalWS=normalize(lerp(s.normalWS,n,pool*.93));
    UNITY_BRANCH if(d<_LandscapeRain.y && pool>.01 && _LandscapeRain.z>0)
    {
        float2 r=frac(p.xz*3)-.5;
        float t=frac(_Time.y*1.7+LandHash(floor(p.xz*3)));
        float ring=exp(-1700*pow(abs(length(r)-t*.48),2))*(1-t);
        s.normalWS=normalize(s.normalWS+float3(r.x,0,r.y)*ring*pool*.65);
    }
    UNITY_BRANCH if(_ParcelRows.z>0)
    {
        float2 xy=p.xz-_LandscapeDetail.zw;
        s.baseColor=lerp(s.baseColor,ParcelColor(xy),.32+.52*smoothstep(10,140,d));
        float across=dot(xy,_ParcelRows.xy);
        float ripple=across/_ParcelRows.z;
        float wave=sin(ripple*6.283)*saturate(1-fwidth(ripple)*2.5);
        float tracks=dot(xy,float2(-_ParcelRows.y,_ParcelRows.x))/18.5;
        float band=abs(frac(tracks)-.5);
        float wheels=1-smoothstep(.008,.012+fwidth(tracks),abs(band-.049));
        s.baseColor*=(1+.102*wave+.048*sin(tracks*6.28))*(1-.22*wheels);
        s.normalWS=normalize(s.normalWS+float3(_ParcelRows.x,0,_ParcelRows.y)*wave*.096);
    }
    LandSnow(s,p,n.y,1);
    b.bakeDiffuseLighting=max(b.bakeDiffuseLighting,float3(1250,1410,1540)*s.baseColor*_SIMARGL_Snow);
}
