using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Simargl.World
{
    public sealed partial class ForestTerrainGenerator
    {
        [Header("Biome Profiles")]
        public bool IncludeCatalogLandscapes=true;
        public List<BiomeProfile> Biomes = new List<BiomeProfile>();
        public BiomeSelectionMode BiomeSelection = BiomeSelectionMode.WeightedRandom;
        public BiomeProfile ForcedBiome;
        public bool CreateProceduralFallbacks = false;
        [Min(0)] public int MaxBiomeProps = 30000;
        public BiomeProfile ActiveBiome { get; private set; }
        internal GraphicsQualityProfile GraphicsProfile => graphicsProfile ? graphicsProfile : (graphicsProfile=GraphicsQualityProfile.Load(0));
        private GraphicsQualityProfile graphicsProfile;

        internal void SetGraphics(GraphicsQualityProfile profile)
        {
            graphicsProfile=profile;
            if(!_activeTerrain)return;
            if(_activeTerrain.TryGetComponent<LandscapeSurface>(out var surface))surface.Apply(profile);
            if(_activeTerrain.TryGetComponent<BiomeDetailRenderer>(out var details))details.DistanceLimit=profile.GrassDistance;
        }

        private BiomeDefaults defaults;
        private readonly List<Vector2> clearings = new List<Vector2>();
        private readonly List<BiomePropRule> activePropRules = new List<BiomePropRule>();
        private readonly List<TerrainLayerRule> activeLayerRules = new List<TerrainLayerRule>();
        private readonly List<Vector4> layerMaskMin = new List<Vector4>();
        private readonly List<Vector4> layerMaskMax = new List<Vector4>();
        private readonly List<Vector4> layerDiffuse = new List<Vector4>();
        private readonly List<float> layerSmoothness = new List<float>();
        private float[,,] baseSplat;
        private float previousSnow = -1, previousWetness=-1;
        private int snowIndex = -1, puddleIndex=-1;
        private float biomeDetailDistance;
        private readonly List<BiomeDetailRule> activeDetailRules=new List<BiomeDetailRule>();
        internal void DrawBiomeDetails(Camera camera)
        {
            if(_activeTerrain && _activeTerrain.TryGetComponent<BiomeDetailRenderer>(out var renderer))renderer.Draw(camera);
            if(_activeTerrain && _activeTerrain.TryGetComponent<UnderstoryRenderer>(out var under))under.Draw(camera);
        }
        public IReadOnlyList<Vector2> ClearingCenters => clearings;
        internal IReadOnlyList<BiomePropRule> ActivePropRules => activePropRules;

        public List<BiomeProfile> AvailableBiomes()
        {
            if(!defaults)defaults=Resources.Load<BiomeDefaults>(BiomeDefaults.ResourceKey);
            var selected=Biomes?.Where(b=>b).Distinct().ToList()??new List<BiomeProfile>();
            if(defaults && defaults.Profiles!=null && (selected.Count==0 || IncludeCatalogLandscapes && selected.Any(defaults.Profiles.Contains)))
                foreach(var b in defaults.Profiles)if(b && !selected.Contains(b))selected.Add(b);
            return selected;
        }

        private BiomeProfile ChooseBiome(int seed, BiomeProfile requested)
        {
            if (requested) return requested;
            if (BiomeSelection == BiomeSelectionMode.Forced)
            {
                if (!ForcedBiome) throw new InvalidOperationException("Assign ForcedBiome in ForestTerrainGenerator.");
                return ForcedBiome;
            }
            var available = AvailableBiomes();
            double total = available.Sum(b => (double)Mathf.Max(0,b.SelectionWeight));
            if (total <= 0) return available.Count > 0 ? available[0] : null;
            double pick = new System.Random(seed).NextDouble() * total;
            foreach (var biome in available)
            {
                pick -= Mathf.Max(0,biome.SelectionWeight);
                if (pick < 0) return biome;
            }
            return available[available.Count-1];
        }

        public Terrain GenerateBiome(BiomeProfile biome)
        {
            return Generate(FreshSeed(), biome ? biome.VisualSeason : Season.Summer, biome);
        }

        public WeatherPreset ResolveWeather(WeatherPreset requested) => ActiveBiome && ActiveBiome.Atmosphere != null ? ActiveBiome.Atmosphere.Resolve(requested) : requested;
        public WeatherPreset RandomWeather(System.Random rng) => ActiveBiome && ActiveBiome.Atmosphere != null ? ActiveBiome.Atmosphere.RandomWeather(rng) : (WeatherPreset)rng.Next(Enum.GetValues(typeof(WeatherPreset)).Length);

        private void ResetBiomeState()
        {
            ActiveBiome = null;
            clearings.Clear(); activePropRules.Clear(); activeLayerRules.Clear(); activeDetailRules.Clear();
            layerMaskMin.Clear(); layerMaskMax.Clear(); layerDiffuse.Clear(); layerSmoothness.Clear();
            baseSplat = null; previousSnow = -1; previousWetness=-1; snowIndex = -1; puddleIndex=-1; biomeDetailDistance = 0;
        }

        private void BuildBiomeHeights(TerrainData data, int resolution, System.Random rng)
        {
            var shape = ActiveBiome.TerrainShape ?? new TerrainShapeSettings();
            var heights = new float[resolution,resolution];
            float ox = NextFloat(rng)*5000, oz = NextFloat(rng)*5000;
            int octaves = Mathf.Clamp(shape.Octaves,1,10);
            var curve = shape.HeightRemapCurve;
            var settings=ActiveBiome.Composition;
            var arrangement=new LandscapeComposition(settings,LastSeed);
            for (int z=0;z<resolution;z++)
            for (int x=0;x<resolution;x++)
            {
                float u=x/(float)(resolution-1), v=z/(float)(resolution-1);
                float f=Mathf.Max(.01f,shape.NoiseScale), a=1, sum=0, weights=0;
                for (int i=0;i<octaves;i++)
                {
                    sum += a*Mathf.PerlinNoise(ox+u*f,oz+v*f); weights += a;
                    f *= Mathf.Max(1,shape.Lacunarity); a *= Mathf.Clamp01(shape.Persistence);
                }
                float h=Mathf.Clamp01(sum/Mathf.Max(.001f,weights));
                if(settings.RidgeAmplitude>0)h=Mathf.Lerp(h,arrangement.Ridges(u,v),Mathf.Clamp01(settings.RidgeAmplitude));
                heights[z,x]=Mathf.Clamp01((curve == null ? h : curve.Evaluate(h))*Mathf.Max(0,shape.HeightMultiplier));
            }
            float radius = Mathf.Min(shape.ClearingRadius,Mathf.Min(data.size.x,data.size.z)*.24f);
            if(settings.ClearingRadiusOverride>0)radius=settings.ClearingRadiusOverride;
            for(int n=0;n<Mathf.Clamp(shape.ClearingCount,0,64) && radius>0;n++)
            {
                float cx=Mathf.Lerp(radius,data.size.x-radius,NextFloat(rng)), cz=Mathf.Lerp(radius,data.size.z-radius,NextFloat(rng));
                if (clearings.Any(c=>Vector2.Distance(c,new Vector2(cx,cz))<radius*2)) continue;
                clearings.Add(new Vector2(cx,cz));
                int ix=Mathf.RoundToInt(cx/data.size.x*(resolution-1)), iz=Mathf.RoundToInt(cz/data.size.z*(resolution-1));
                float h=heights[iz,ix];
                int rx=Mathf.CeilToInt(radius/data.size.x*(resolution-1)), rz=Mathf.CeilToInt(radius/data.size.z*(resolution-1));
                for(int z=Mathf.Max(0,iz-rz);z<=Mathf.Min(resolution-1,iz+rz);z++)
                for(int x=Mathf.Max(0,ix-rx);x<=Mathf.Min(resolution-1,ix+rx);x++)
                {
                    float d=Vector2.Distance(new Vector2(x*data.size.x/(resolution-1),z*data.size.z/(resolution-1)),new Vector2(cx,cz));
                    float blend=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(radius*.62f,radius,d));
                    heights[z,x]=Mathf.Lerp(heights[z,x],h,blend);
                }
            }
            LandscapeWater.Basin(ActiveBiome.Water,data.size,heights);
            data.SetHeights(0,0,heights);
        }

        private bool IsClearing(Vector2 p)
        {
            float radius=Mathf.Min(ActiveBiome.TerrainShape?.ClearingRadius ?? 0,Mathf.Min(_activeData.size.x,_activeData.size.z)*.24f);
            if(ActiveBiome.Composition.ClearingRadiusOverride>0)radius=ActiveBiome.Composition.ClearingRadiusOverride;
            foreach(var c in clearings) if ((c-p).sqrMagnitude<radius*radius) return true;
            return false;
        }

        private static float RangeWeight(float value,Vector2 range,float edge,float max)
        {
            float lo=Mathf.Clamp(Mathf.Min(range.x,range.y),0,max), hi=Mathf.Clamp(Mathf.Max(range.x,range.y),0,max);
            float a=lo<=0 ? 1 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo-edge,lo+edge,value));
            float b=hi>=max ? 1 : 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(hi-edge,hi+edge,value));
            return a*b;
        }

        private void RegisterBiomeLayer(TerrainLayerRule rule, TerrainLayer layer)
        {
            _activeRuntimeLayers.Add(layer); activeLayerRules.Add(rule);
            layerMaskMin.Add(layer.maskMapRemapMin); layerMaskMax.Add(layer.maskMapRemapMax);
            layerDiffuse.Add(layer.diffuseRemapMax); layerSmoothness.Add(layer.smoothness);
            if (rule.SnowLayer && snowIndex<0) snowIndex=activeLayerRules.Count-1;
            if(rule.PuddleLayer && puddleIndex<0)puddleIndex=activeLayerRules.Count-1;
        }

        private void BuildBiomeLayers(TerrainData data, System.Random rng)
        {
            var config=ActiveBiome.Composition;
            var layout=new LandscapeComposition(config,LastSeed);
            foreach (var rule in ActiveBiome.TerrainLayers ?? new List<TerrainLayerRule>())
            {
                if (rule == null || !rule.Enabled || !rule.Layer) continue;
                if(rule.SnowLayer && !ActiveBiome.Snow.Enabled)continue;
                if(activeLayerRules.Count==8){Debug.LogWarning("HDRP supports up to eight layers. Ignoring extra layers.",ActiveBiome);break;}
                var layer=Instantiate(rule.Layer);
                layer.name=rule.Layer.name;
                int current=activeLayerRules.Count;
                var tint=config.Fields && config.CropColors!=null && current<config.CropColors.Length?config.CropColors[current]:rule.Tint;
                layer.diffuseRemapMax=Vector4.Scale(layer.diffuseRemapMax,new Vector4(tint.r,tint.g,tint.b,1));
                layer.tileSize=new Vector2(Mathf.Max(.01f,rule.TileSize.x),Mathf.Max(.01f,rule.TileSize.y));
                RegisterBiomeLayer(rule,layer);
            }
            if (activeLayerRules.Count==0 && CreateProceduralFallbacks)
            {
                var layer=new TerrainLayer { name="Biome fallback", diffuseTexture=CreateBiomeFallbackTexture(), tileSize=Vector2.one*4 };
                RegisterBiomeLayer(new TerrainLayerRule(),layer);
            }
            if (activeLayerRules.Count==0) throw new InvalidOperationException(ActiveBiome.name+": assign at least one enabled TerrainLayer or enable CreateProceduralFallbacks.");
            data.terrainLayers=_activeRuntimeLayers.ToArray();
            int res=data.alphamapResolution, count=activeLayerRules.Count;
            baseSplat=new float[res,res,count];
            float ox=NextFloat(rng)*5000, oz=NextFloat(rng)*5000;
            for(int z=0;z<res;z++)
            for(int x=0;x<res;x++)
            {
                float u=(x+.5f)/res,v=(z+.5f)/res;
                float h=data.GetInterpolatedHeight(u,v)/data.size.y, slope=data.GetSteepness(u,v),sum=0;
                var point=new Vector2(u*data.size.x,v*data.size.z);
                if(config.Fields && count>=4)
                {
                    int crop=layout.Parcel(point,out float margin);
                    float verge=1-Mathf.SmoothStep(0,1,margin/2.1f);
                    baseSplat[z,x,crop]=1-verge;
                    baseSplat[z,x,0]+=verge;
                    continue;
                }
                float woodland=ActiveBiome.Vegetation.Enabled && ActiveBiome.Props.Count>0 ? layout.Density(point):0;
                int fallback=0; float nearest=float.PositiveInfinity;
                for(int i=0;i<count;i++)
                {
                    var r=activeLayerRules[i];
                    float dh=Mathf.Max(0,Mathf.Max(Mathf.Min(r.HeightRange.x,r.HeightRange.y)-h,h-Mathf.Max(r.HeightRange.x,r.HeightRange.y)));
                    float ds=Mathf.Max(0,Mathf.Max(Mathf.Min(r.SlopeRange.x,r.SlopeRange.y)-slope,slope-Mathf.Max(r.SlopeRange.x,r.SlopeRange.y)))/90;
                    if(dh+ds<nearest && r.BlendStrength>0){nearest=dh+ds;fallback=i;}
                    float n=Mathf.PerlinNoise(ox+u*r.NoiseScale+i*31.7f,oz+v*r.NoiseScale+i*17.3f);
                    n=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.23f,.77f,n*.68f+.32f*Mathf.PerlinNoise(ox+u*r.NoiseScale*4.3f,oz+v*r.NoiseScale*4.3f)));
                    float w=RangeWeight(h,r.HeightRange,.045f,1)*RangeWeight(slope,r.SlopeRange,5,90)*Mathf.Lerp(.025f,2.15f,n*n)*Mathf.Max(0,r.BlendStrength);
                    w*=Mathf.Lerp(1,woodland,r.WoodlandAffinity>0?r.WoodlandAffinity:0);
                    w*=Mathf.Lerp(1,1-woodland,Mathf.Max(0,-r.WoodlandAffinity));
                    if(r.AutumnLitter)w*=LastSeason==Season.Autumn?4:.14f;
                    baseSplat[z,x,i]=w;sum+=w;
                }
                if(sum<.00001f) baseSplat[z,x,fallback]=1;
                else for(int i=0;i<count;i++) baseSplat[z,x,i]/=sum;
            }
            data.SetAlphamaps(0,0,baseSplat);
        }

        private Texture2D CreateBiomeFallbackTexture()
        {
            const string key="BiomeFallback";
            if (!_generatedTextures.TryGetValue(key,out var texture) || !texture)
            {
                texture=CreateProceduralTexture(0,LastSeason);_generatedTextures[key]=texture;
            }
            return texture;
        }

        private struct PlacedProp { public Vector2 Position; public float Spacing; }

        private void BuildBiomeProps(TerrainData data,System.Random rng)
        {
            var rules=new List<BiomePropRule>();
            var sizes=new List<Bounds>();
            var layout=new LandscapeComposition(ActiveBiome.Composition,LastSeed);
            var config=ActiveBiome.Composition;
            foreach(var rule in ActiveBiome.Props??new List<BiomePropRule>())
            {
                if(rule==null || !rule.Enabled || rule.SpawnWeight<=0 || rule.DensityPer100m2<=0 || rule.LocalAbundance<=0)continue;
                var model=rule.Model(LastSeason);
                if(!model || !model.GetComponentInChildren<MeshRenderer>(true) || !IsValidTerrainTree(model))continue;
                var root=PlantGeometry.Root(model);
                if(LastSeason==Season.Winter && rule.Plant.Deciduous && !rule.Plant.Winter && !PlantGeometry.HasFramework(root,rule.Plant))continue;
                var bounds=PlantGeometry.Measure(root);
                if(bounds.size.y<.01f)continue;
                rules.Add(rule);
                sizes.Add(bounds);
            }
            if(rules.Count==0 || MaxBiomeProps<=0){LastTreeCount=0;return;}
            var prototypes=new List<TreePrototype>();
            foreach(var r in rules)
            {
                var prefab=PlantGeometry.Root(r.Model(LastSeason));
                prototypes.Add(new TreePrototype{prefab=prefab,bendFactor=0});activePropRules.Add(r);
            }
            data.treePrototypes=prototypes.ToArray();data.RefreshPrototypes();
            float area=data.size.x*data.size.z/100f;
            float Weight(BiomePropRule r)=>r.DensityPer100m2*r.SpawnWeight*r.LocalAbundance*config.Density;
            double total=rules.Sum(r=>(double)Weight(r));
            if(total<=0 || config.ForestCoverage<=0){LastTreeCount=0;return;}
            float maxSpacing=rules.Max(r=>Mathf.Max(0,r.MinSpacing));
            float cell=Mathf.Max(14,maxSpacing);
            var grid=new Dictionary<Vector2Int,List<PlacedProp>>();
            var trees=new List<TreeInstance>();
            int[] remaining=rules.Select(r=>Mathf.RoundToInt((float)Math.Min(MaxBiomeProps*Weight(r)/total,area*Weight(r)))).ToArray();
            int[] attempts=new int[rules.Count];
            int[] limits=remaining.Select(n=>Math.Max(20,n*12)).ToArray();
            while(trees.Count<MaxBiomeProps)
            {
                int pending=0;for(int i=0;i<rules.Count;i++) if(attempts[i]<limits[i] && remaining[i]>0)pending+=remaining[i];
                if(pending<=0)break;
                int pick=rng.Next(pending), index=0;
                for(;index<rules.Count;index++)if(attempts[index]<limits[index]&&remaining[index]>0){pick-=remaining[index];if(pick<0)break;}
                if(index>=rules.Count)break;
                attempts[index]++;
                var rule=rules[index];float u=NextFloat(rng),v=NextFloat(rng);
                var p=new Vector2(u*data.size.x,v*data.size.z);
                if(IsClearing(p)||LandscapeWater.Submerged(ActiveBiome.Water,data,u,v)||data.GetSteepness(u,v)>rule.MaxSlopeAngle)continue;
                float fill=layout.Density(p);
                if(config.Fields){layout.Parcel(p,out float edge);if(edge>3.6f)continue;}
                if(fill<=0 || NextFloat(rng)>Mathf.Lerp(1,fill,ActiveBiome.Vegetation.Clustering))continue;
                float normalizedHeight=data.GetInterpolatedHeight(u,v)/data.size.y;
                if(normalizedHeight>config.Treeline)continue;
                var plant=rule.Plant;
                var target=plant.HeightMetres;
                float scale=target.y>0 ? Mathf.Lerp(target.x,target.y,NextFloat(rng))/sizes[index].size.y :
                    Mathf.Max(.01f,Mathf.Lerp(rule.ScaleRange.x,rule.ScaleRange.y,NextFloat(rng)));
                if(target.y>0 && NextFloat(rng)<plant.JuvenileChance)scale*=Mathf.Lerp(.24f,.51f,NextFloat(rng));
                float width=scale*plant.CrownWidth*Mathf.Lerp(.87f,1.1f,NextFloat(rng));
                float crown=Mathf.Max(sizes[index].size.x,sizes[index].size.z)*width;
                float spacing=Mathf.Clamp(Mathf.Max(rule.MinSpacing,crown*config.CrownSpacing),0,cell);
                var key=new Vector2Int(Mathf.FloorToInt(p.x/cell),Mathf.FloorToInt(p.y/cell));
                bool blocked=false;
                for(int dz=-1;dz<=1&&!blocked;dz++)for(int dx=-1;dx<=1&&!blocked;dx++)
                    if(grid.TryGetValue(key+new Vector2Int(dx,dz),out var neighbors))foreach(var other in neighbors)
                    {float d=(spacing+other.Spacing)*.5f;if((p-other.Position).sqrMagnitude<d*d){blocked=true;break;}}
                if(blocked)continue;
                if(!grid.TryGetValue(key,out var list))grid.Add(key,list=new List<PlacedProp>());
                list.Add(new PlacedProp{Position=p,Spacing=spacing});
                trees.Add(new TreeInstance{position=new Vector3(u,normalizedHeight,v),prototypeIndex=index,widthScale=width,heightScale=scale,rotation=NextFloat(rng)*Mathf.PI*2,color=Color.white,lightmapColor=Color.white});
                remaining[index]--;
            }
            data.SetTreeInstances(trees.ToArray(),true);LastTreeCount=trees.Count;
        }

        private void BuildBiomeDetails(TerrainData data,System.Random rng)
        {
            var rules=(ActiveBiome.Details ?? new List<BiomeDetailRule>()).Where(r=>r!=null && r.Enabled && r.Model && r.Model.GetComponentInChildren<MeshRenderer>(true) && r.DetailDensity>0 && r.DetailDistance>0).ToList();
            if(rules.Count==0)return;
            int res=Mathf.Clamp(Mathf.RoundToInt(detailRes/16f)*16,64,1024);
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);data.SetDetailResolution(res,16);
            var layout=new LandscapeComposition(ActiveBiome.Composition,LastSeed);
            var prototypes=new List<DetailPrototype>();
            foreach(var r in rules)
            {
                float lo=Mathf.Max(.01f,Mathf.Min(r.ScaleRange.x,r.ScaleRange.y)),hi=Mathf.Max(lo,Mathf.Max(r.ScaleRange.x,r.ScaleRange.y));
                if(r.HeightMetres.y>0)
                {
                    float height=Mathf.Max(.01f,PlantGeometry.Measure(r.Model).size.y);
                    lo=Mathf.Max(.01f,r.HeightMetres.x/height);hi=Mathf.Max(lo,r.HeightMetres.y/height);
                }
                prototypes.Add(new DetailPrototype{prototype=r.Model,usePrototypeMesh=true,useInstancing=true,renderMode=DetailRenderMode.VertexLit,healthyColor=r.HealthyColor,dryColor=r.DryColor,minWidth=lo,maxWidth=hi,minHeight=lo,maxHeight=hi,noiseSpread=.5f});
                biomeDetailDistance=Mathf.Max(biomeDetailDistance,r.DetailDistance);
            }
            data.detailPrototypes=prototypes.ToArray();activeDetailRules.AddRange(rules);
            for(int i=0;i<rules.Count;i++)
            {
                var r=rules[i];var map=new int[res,res];float ox=NextFloat(rng)*5000,oz=NextFloat(rng)*5000;
                for(int z=0;z<res;z++)for(int x=0;x<res;x++)
                {
                    float u=(x+.5f)/res,v=(z+.5f)/res;
                    if(LandscapeWater.Submerged(ActiveBiome.Water,data,u,v)||data.GetSteepness(u,v)>r.MaxSlopeAngle)continue;
                    float patch=Mathf.PerlinNoise(ox+u*35,oz+v*35);
                    var p=new Vector2(u*data.size.x,v*data.size.z);
                    float amount=r.Abundance;
                    if(LastSeason==Season.Winter)amount*=ActiveBiome.Seasonal.WinterGrass;
                    if(r.Habitat==DetailHabitat.Shore)
                    {
                        if(!ActiveBiome.Water.Profile)continue;
                        float edge=LandscapeWater.Radius(ActiveBiome.Water,data.size,u,v);
                        amount*=1-Mathf.SmoothStep(0,1,Mathf.Abs(edge-.9f)/.2f);
                    }
                    else if(ActiveBiome.Composition.Fields)
                    {
                        int crop=layout.Parcel(p,out float edge);
                        if(r.Habitat==DetailHabitat.Margin?edge>2:r.Habitat==DetailHabitat.Crop?crop!=1:r.Habitat==DetailHabitat.Stubble?crop!=2:false)continue;
                    }
                    else if(activePropRules.Count>0)
                    {
                        float canopy=IsClearing(p)?0:layout.Density(p);
                        amount*=r.Habitat==DetailHabitat.Shade?canopy:1-canopy*ActiveBiome.Composition.UnderstoryReduction;
                    }
                    map[z,x]=Mathf.Clamp(Mathf.RoundToInt(r.DetailDensity*patch*amount*ActiveBiome.Vegetation.DetailMultiplier),0,data.maxDetailScatterPerRes);
                }
                data.SetDetailLayer(0,0,i,map);
            }
        }

        private void ApplyBiomeSurface(float wetness,float snow)
        {
            if (_activeTerrain && _activeTerrain.TryGetComponent<LandscapeSurface>(out var surface) && surface.Ready)
                return;
            for(int i=0;i<_activeRuntimeLayers.Count;i++)
            {
                var layer=_activeRuntimeLayers[i]; if(!layer)continue;
                float wet=Mathf.Clamp01(1-(1-wetness)*(1-activeLayerRules[i].SurfaceWetness));
                var lo=layerMaskMin[i];var hi=layerMaskMax[i];var tint=layerDiffuse[i];
                lo.w=Mathf.Lerp(lo.w,.72f,wet);hi.w=Mathf.Lerp(hi.w,.96f,wet);
                float brightness=1-.25f*wet;
                tint.x*=brightness;tint.y*=brightness;tint.z*=brightness;
                layer.smoothness=Mathf.Lerp(layerSmoothness[i],.92f,wet);layer.maskMapRemapMin=lo;layer.maskMapRemapMax=hi;layer.diffuseRemapMax=tint;
            }
            snow=Mathf.Clamp01(snow);
            if(baseSplat!=null && ((snowIndex>=0 && Mathf.Abs(previousSnow-snow)>.001f) || (puddleIndex>=0 && Mathf.Abs(previousWetness-wetness)>.001f)))
            {
                var splat=(float[,,])baseSplat.Clone();int res=splat.GetLength(0);
                for(int z=0;z<res;z++)for(int x=0;x<res;x++)
                {
                    float slope=_activeData.GetSteepness((x+.5f)/res,(z+.5f)/res);
                    float cover=snowIndex>=0?snow*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(25,65,slope))):0;
                    float puddles=puddleIndex>=0?Mathf.InverseLerp(.35f,.9f,wetness)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1,8,slope)))*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.68f,Mathf.PerlinNoise(x*.043f+(LastSeed&1023),z*.043f+51)))*(1-cover):0;
                    for(int i=0;i<splat.GetLength(2);i++)splat[z,x,i]*=1-cover-puddles;
                    if(snowIndex>=0)splat[z,x,snowIndex]+=cover;
                    if(puddleIndex>=0)splat[z,x,puddleIndex]+=puddles;
                }
                _activeData.SetAlphamaps(0,0,splat);previousSnow=snow;previousWetness=wetness;
            }
            if(_activeTerrain)_activeTerrain.Flush();
        }
    }
}

