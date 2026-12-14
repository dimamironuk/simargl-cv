#ifndef SIMARGL_SURFACE
#define SIMARGL_SURFACE
float _SIMARGL_Wetness, _SIMARGL_Snow;
float4 _SnowGrain, _LandscapeSnow, _LandscapeRain, _ParcelRows;
TEXTURE2D(_LandscapeSnowAlbedo);
TEXTURE2D(_LandscapeSnowNormal);
SAMPLER(sampler_Landscape_trilinear_repeat);

float LandHash(float2 x)
{
    float3 v = frac(x.xyx * float3(.1031,.1030,.0973));
    v += dot(v, v.yzx + 33.33);
    return frac((v.x + v.y) * v.z);
}

float LandNoise(float2 p)
{
    float2 u=frac(p), i=floor(p);
    u=u*u*(3-2*u);
    return lerp(lerp(LandHash(i),LandHash(i+float2(1,0)),u.x),
        lerp(LandHash(i+float2(0,1)),LandHash(i+1),u.x),u.y);
}

float4 _FieldGeometry, _FieldColor0, _FieldColor1, _FieldColor2, _FieldColor3, _GroundCover;
int _ParcelSeed;

float3 ParcelColor(float2 p)
{
    float2 xy=float2(dot(p,_ParcelRows.xy),dot(p,float2(-_ParcelRows.y,_ParcelRows.x)))/max(_FieldGeometry.xy,8);
    int row=(int)floor(xy.y);
    xy.x+=row*.363;
    int column=(int)floor(xy.x);
    uint key=(uint)(row*31337+column*1709+_ParcelSeed);
    key^=key>>16;key*=0x7feb352du;key^=key>>15;
    uint kind=key%4;
    float2 edge=(.5-abs(frac(xy)-.5))*_FieldGeometry.xy;
    float3 tint=kind==0?_FieldColor0.rgb:kind==1?_FieldColor1.rgb:kind==2?_FieldColor2.rgb:_FieldColor3.rgb;
    float3 field=tint*(kind==3?float3(.128,.098,.075):float3(.135,.159,.063));
    float rows=sin((xy.x+xy.y*.03)*135);
    float strip=1+.12*rows*saturate(1-length(p-_WorldSpaceCameraPos.xz)*.0009)+.21*(LandNoise(xy*8)-.5);
    return lerp(float3(.099,.141,.056),field*strip,smoothstep(.25,1.8,min(edge.x,edge.y)));
}

void LandSnow(inout SurfaceData s,float3 p,float up,float factor)
{
    UNITY_BRANCH if (_SIMARGL_Snow>.001 && factor>0 && up>_LandscapeSnow.x-.44)
    {
        float2 uv=(p.xz+p.y*float2(.31,.22))*.34;
        float farFade=smoothstep(22,68,length(p-_WorldSpaceCameraPos));
        float noise=.5;
        UNITY_BRANCH if(farFade<1)noise=lerp(LandNoise(uv*.6)*.7+LandNoise(uv*6)*.3,.5,farFade);
        float amount=smoothstep(0,.47,_SIMARGL_Snow*_SnowGrain.x*1.22 + noise*.68-.56)
            *smoothstep(_LandscapeSnow.x-.23,_LandscapeSnow.x+.45,up+noise*.2)*factor;
        float3 col=float3(.78,.84,.9), normal=float3(0,1,0);
        UNITY_BRANCH if (_LandscapeSnow.z>0 && amount>.001 && farFade<1)
        {
            col=SAMPLE_TEXTURE2D_LOD(_LandscapeSnowAlbedo,sampler_Landscape_trilinear_repeat,uv,_LandscapeSnow.w).rgb;
            normal=UnpackNormal(SAMPLE_TEXTURE2D_LOD(_LandscapeSnowNormal,sampler_Landscape_trilinear_repeat,uv,_LandscapeSnow.w)).xzy;
        }
        UNITY_BRANCH if(_LandscapeSnow.w<2 && farFade<.35 && amount>.01)
        {
            float3 micro=UnpackNormal(SAMPLE_TEXTURE2D_LOD(_LandscapeSnowNormal,sampler_Landscape_trilinear_repeat,uv*5.6+noise*.02,1)).xzy;
            normal=normalize(normal+float3(micro.x,0,micro.z)*_SnowGrain.w);
        }
        col=lerp(col,float3(.78,.81,.84),farFade);
        float brightness=lerp(.39,.77,_SnowGrain.y);
        col=clamp(col*brightness/max(.08,dot(col,float3(.21,.72,.07))),.18,.91);
        col*=lerp(float3(.92,.97,1),float3(1,.99,.95),saturate(noise+up*.14));
        col=lerp(col,float3(.21,.31,.37),_SnowGrain.z);
        s.baseColor=lerp(s.baseColor,col*(.83+.24*noise),amount);
        s.ambientOcclusion=lerp(s.ambientOcclusion,.97,amount*.8);
        s.normalWS=normalize(lerp(s.normalWS,normal,amount*(1-farFade)*_SnowGrain.w));
        s.perceptualSmoothness=lerp(s.perceptualSmoothness,saturate(_LandscapeSnow.y+.08*(1-_SnowGrain.y)+.09*(noise-.5)),amount);
        s.metallic*=1-amount;
    }
}
#endif
