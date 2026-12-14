using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Simargl.World
{


    internal sealed class PreviewForest : IDisposable
    {
        private sealed class Batch
        {
            public Mesh Mesh;
            public Material Material;
            public int Index;
            public bool Shadows;
            public readonly List<Matrix4x4[]> Pages = new List<Matrix4x4[]>();
            public int Count;
            public void Push(Matrix4x4 matrix)
            {
                if (Count / 1023 == Pages.Count) Pages.Add(new Matrix4x4[1023]);
                Pages[Count / 1023][Count % 1023] = matrix;
                Count++;
            }
        }

        private struct Part
        {
            public Matrix4x4 Local;
            public Batch Near, Far;
        }

        private sealed class Species
        {
            public LOD[] Lods;
            public Part[][] Parts;
            public float Size;
            public Batch Portrait;
            public Bounds Bounds;
            public float BillboardDistance;
        }

        private readonly List<Batch> batches = new List<Batch>();
        private readonly Dictionary<(Material,Color,bool,float,Texture2D),Material> copies = new Dictionary<(Material,Color,bool,float,Texture2D),Material>();
        private readonly List<RenderTexture> runtimeMaps = new List<RenderTexture>();
        private readonly Camera view;
        private readonly Terrain terrain;
        private readonly TreeInstance[] trees;
        private readonly Species[] species;
        private readonly float originalDistance;
        private Matrix4x4 last;
        private Material snow, baker;
        private Mesh quad;
        private GraphicsQualityProfile quality;
        private readonly float range,interior;
        internal void SetQuality(int value) { quality = GraphicsQualityProfile.Load(value); last = Matrix4x4.zero; }
        private readonly Plane[] planes = new Plane[6];

        private readonly Color leafTint;
        private readonly Season season;
        private readonly SeasonalSettings calendar;
        private readonly LandscapeLibrary library;
        private readonly Shader vegetation;
        internal PreviewForest(Terrain terrain, Camera view, Season season, LandscapeLibrary library, IReadOnlyList<BiomePropRule> rules = null, BiomeAtmosphereSettings atmosphere = null, float distanceScale=1, SeasonalSettings calendar=null,LandscapeCompositionSettings composition=null)
        {
            this.library = library;
            this.season=season;
            this.calendar=calendar??new SeasonalSettings();
            range=distanceScale;
            interior=composition?.InteriorVisibility??0;
            vegetation = Resources.Load<Shader>("Vegetation");
            leafTint = season == Season.Autumn ? new Color(1.15f,.82f,.49f) :
                season == Season.Spring ? new Color(.95f,1.04f,.86f) : season == Season.Winter ? new Color(.79f,.78f,.75f) : new Color(.92f,.94f,.9f);
            if (atmosphere != null) leafTint = atmosphere.VegetationTint;
            this.terrain = terrain;
            this.view = view;
            originalDistance = terrain.treeDistance;
            var data = terrain.terrainData;
            var prototypes = data.treePrototypes;
            trees = data.treeInstances;
            species = new Species[prototypes.Length];
            try
            {
                var portrait = Resources.Load<Shader>("TreePortrait");
                if (portrait && portrait.isSupported) baker = new Material(portrait);
                if (season == Season.Winter && !vegetation)
                {
                    var shader = Resources.Load<Shader>("SnowCanopy");
                    if (shader && shader.isSupported) snow = new Material(shader);
                }
                for (int i = 0; i < prototypes.Length; i++)
                {
                    var root = prototypes[i].prefab;
                    var group = root.GetComponent<LODGroup>();
                    var rule=rules!=null && i<rules.Count ? rules[i] : null;
                    var plant=rule?.Plant??new PlantSeason();
                    var lods=group && group.lodCount>0 ? group.GetLODs() : new[]{new LOD(0,root.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray())};
                    var all=lods.SelectMany(l=>l.renderers).Where(r=>r && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh).ToArray();
                    if(all.Length==0)throw new InvalidOperationException(root.name+": no static mesh");
                    var bounds=PlantGeometry.Measure(root);
                    var def = species[i] = new Species { Size = Mathf.Max(.1f,bounds.size.y), Bounds=bounds, Lods = lods, Parts = new Part[lods.Length][], BillboardDistance=rule!=null ? rule.BillboardDistance : -1 };
                    for (int level = 0; level < def.Lods.Length; level++)
                    {
                        var parts = new List<Part>();
                        foreach (var renderer in def.Lods[level].renderers)
                        {
                            if(!renderer || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)continue;
                            var mesh = filter.sharedMesh;
                            var mats = renderer.sharedMaterials;if(mats.Length==0)continue;
                            for (int m = 0; m < mesh.subMeshCount; m++)
                            {
                                var source = mats[Mathf.Min(m,mats.Length-1)];if(!source)continue;
                                bool leaf=plant.IsFoliage(source);
                                if(leaf && plant.Deciduous && season==Season.Winter && !plant.Winter)continue;
                                if(leaf && plant.Deciduous && season==Season.Autumn && plant.Foliage.Length>1 && i%4==1 && source==plant.Foliage[0] && this.calendar.AutumnLeafFall*plant.AutumnLoss>.17f)continue;
                                if(leaf && season!=Season.Spring && source.name.IndexOf("Flower",StringComparison.OrdinalIgnoreCase)>=0)continue;
                                var mat=GetCopy(source,plant,leaf);
                                var near = new Batch { Mesh=mesh, Index=m, Material=mat, Shadows=(rule==null || rule.CastShadows) && renderer.shadowCastingMode != ShadowCastingMode.Off };
                                var far = new Batch { Mesh=mesh, Index=m, Material=mat };
                                batches.Add(near);
                                batches.Add(far);
                                parts.Add(new Part { Local = root.transform.worldToLocalMatrix * renderer.localToWorldMatrix, Near=near, Far=far });
                            }
                        }
                        def.Parts[level] = parts.ToArray();
                    }
                    for(int level=1;level<def.Parts.Length;level++)
                        if(def.Parts[level].Length==0)def.Parts[level]=def.Parts[level-1];
                    if (baker && def.BillboardDistance!=0 && def.Parts[0].Length>0) Bake(def, root);
                }
                terrain.treeDistance = 0;
            }
            catch { Dispose(); throw; }
        }


        private void Bake(Species def, GameObject root)
        {
            if (!quad)
            {
                quad = new Mesh { name="Distant tree" };
                quad.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(-.5f,.5f), new Vector3(.5f,.5f), new Vector3(.5f,-.5f) };
                quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                quad.triangles = new[] { 0,1,2,0,2,3 };
                Vector3 normal = new Vector3(0,.8f,-.6f);
                quad.normals = new[] { normal,normal,normal,normal };
                quad.RecalculateTangents();
            }
            var bounds=def.Bounds;
            bounds.Expand(.05f);
            def.Bounds = bounds;
            var map = new RenderTexture(256,256,16,RenderTextureFormat.ARGB32) {
                useMipMap=true, autoGenerateMips=true, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear };
            runtimeMaps.Add(map);
            using (var cmd = new CommandBuffer { name="Landscape tree portraits" })
            {
                cmd.SetRenderTarget(map);
                cmd.ClearRenderTarget(true,true,Color.clear);
                var block = new MaterialPropertyBlock();
                block.SetVector("_Origin",bounds.center);
                block.SetVector("_Extent",bounds.size);
                foreach (var part in def.Parts[Mathf.Min(1,def.Parts.Length-1)])
                {
                    var source = part.Near.Material;
                    block.SetMatrix("_Local", part.Local);
                    block.SetTexture("_Albedo",source.mainTexture ? source.mainTexture : Texture2D.whiteTexture);
                    block.SetColor("_Tint",source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.HasProperty("_Color") ? source.color : Color.white);
                    block.SetFloat("_Cut",source.IsKeywordEnabled("_ALPHATEST_ON") ? source.GetFloat("_AlphaCutoff") : 0);
                    cmd.DrawMesh(part.Near.Mesh,Matrix4x4.identity,baker,part.Near.Index,0,block);
                }
                Graphics.ExecuteCommandBuffer(cmd);
            }
            var material = new Material(Shader.Find("HDRP/Lit")) { enableInstancing=true };
            def.Portrait = new Batch { Mesh=quad, Material=material };
            batches.Add(def.Portrait);
            material.SetTexture("_BaseColorMap",map);
            material.SetFloat("_Smoothness",.08f);
            material.SetFloat("_AlphaCutoffEnable",1);
            material.SetFloat("_AlphaCutoff",season==Season.Winter?.28f:.42f);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(material);
            ApplyVegetation(material);
            if (material.shader == vegetation) material.EnableKeyword("TREE_CARD");
        }

        private void ApplyVegetation(Material mat)
        {
            if (!vegetation || !vegetation.isSupported) return;
            var keywords = mat.shaderKeywords;
            mat.shader = vegetation;
            mat.shaderKeywords = keywords;
            mat.enableInstancing = true;
            if (mat.IsKeywordEnabled("_ALPHATEST_ON"))
            {
                mat.renderQueue = (int)RenderQueue.AlphaTest;
                mat.SetFloat("_ZTestGBuffer",(float)CompareFunction.LessEqual);
                mat.SetFloat("_ZTestDepthEqualForOpaque",(float)CompareFunction.LessEqual);
            }
        }

        private Material GetCopy(Material original,PlantSeason plant,bool leaf)
        {
            bool fall=season==Season.Autumn && plant.Deciduous;
            var tint=leaf?(plant.Kind==PlantKind.Other?leafTint:fall?plant.AutumnTint:plant.SummerTint):Color.white;
            if(leaf && fall)tint=new Color(Mathf.Lerp(1,tint.r,.55f),Mathf.Lerp(1.06f,tint.g,.43f),Mathf.Lerp(.7f,tint.b,.7f),1);
            float loss=leaf && fall?calendar.AutumnLeafFall*plant.AutumnLoss:0;
            var key=(original,tint,leaf,loss,plant.BarkNormal);
            if(copies.TryGetValue(key,out var existing))return existing;
            var mat=new Material(original){enableInstancing=true};
            copies.Add(key,mat);
            if (original.shader.name == "HDRP/Lit")
            {
                mat.SetFloat("_Smoothness",leaf ? .23f : .15f);
                mat.SetFloat("_AORemapMin",.3f);
                if(mat.GetTexture("_MaskMap"))
                {
                    mat.SetFloat("_SmoothnessRemapMax",Mathf.Min(mat.GetFloat("_SmoothnessRemapMax"),leaf?.46f:.36f));
                    mat.SetFloat("_MetallicRemapMax",0);
                }
                if (leaf)
                {
                    mat.SetFloat("_DoubleSidedEnable",1);
                    mat.SetFloat("_DoubleSidedNormalMode",1);
                    mat.SetColor("_BaseColor",original.GetColor("_BaseColor")*tint);
                    if(loss>0)
                    {
                        float cutoff=Mathf.Lerp(mat.GetFloat("_AlphaCutoff"),.94f,loss);
                        mat.SetFloat("_AlphaCutoff",cutoff);
                        mat.SetFloat("_AlphaCutoffShadow",cutoff);
                    }
                    if (library && library.foliage)
                    {
                        mat.SetFloat("_MaterialID",0);
                        mat.SetFloat("_TransmissionEnable",1);
                        mat.SetFloat("_SubsurfaceMask",.32f);
                        mat.SetFloat("_Thickness",.28f);
                        mat.SetFloat("_TransmissionMask",.52f);
#if UNITY_EDITOR
                        using (var profile = new UnityEditor.SerializedObject(library.foliage))
                        {
                            int hash = profile.FindProperty("profile.hash").intValue;
                            mat.SetFloat("_DiffusionProfileHash",Unity.Mathematics.math.asfloat(hash));
                        }
#else
                        UnityEngine.Rendering.HighDefinition.HDMaterial.SetDiffusionProfile(mat,library.foliage);
#endif
                    }
                }
                if(!leaf && plant.BarkNormal)mat.SetTexture("_NormalMap",plant.BarkNormal);
                UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(mat);
                ApplyVegetation(mat);
                if(!leaf && mat.shader==vegetation)mat.EnableKeyword("WOODY_STEM");
            }
            if (snow && original.mainTexture)
            {
                bool bark = original.mainTexture.name.ToLowerInvariant().Contains("bark");
                var map = new RenderTexture(1024,1024,0,RenderTextureFormat.ARGB32)
                {
                    useMipMap=true, autoGenerateMips=true, wrapMode=original.mainTexture.wrapMode,
                    filterMode=FilterMode.Trilinear
                };
                runtimeMaps.Add(map);
                snow.SetFloat("_Cover", bark ? .16f : .94f);
                var old = RenderTexture.active;
                try { Graphics.Blit(original.mainTexture, map, snow); }
                finally { RenderTexture.active = old; }
                mat.SetTexture("_BaseColorMap",map);
                mat.SetColor("_BaseColor", Color.white);
            }
            return mat;
        }

        private void Collect(Camera view)
        {
            foreach (var batch in batches) batch.Count = 0;
            GeometryUtility.CalculateFrustumPlanes(view.nonJitteredProjectionMatrix*view.worldToCameraMatrix, planes);
            var origin = terrain.GetPosition();
            var size = terrain.terrainData.size;
            var eye = view.transform.position;
            float scale = quality.LodBias * .5f / Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
            float maxRange=Mathf.Min(originalDistance,quality.TreeDistance*range);
            float clearance=eye.y-origin.y-terrain.SampleHeight(eye);
            bool inside=interior>0 && clearance<20 && quality.Mode!=LandscapeQuality.Reference;
            if(inside)
            {
                float depth=interior*(quality.Mode==LandscapeQuality.Performance?.76f:quality.Mode==LandscapeQuality.Ultra?1.92f:1);
                maxRange=Mathf.Min(maxRange,Mathf.Lerp(depth,maxRange,Mathf.SmoothStep(0,1,Mathf.InverseLerp(5,20,clearance))));
            }
            foreach (var tree in trees)
            {
                var pos = origin + Vector3.Scale(tree.position, size);
                var def = species[tree.prototypeIndex];
                pos.y-=def.Bounds.min.y*tree.heightScale+.065f;
                float height = def.Size * tree.heightScale;
                float radius = def.Size * Mathf.Max(tree.heightScale, tree.widthScale);
                var center = pos + Vector3.up * (height * .45f);
                float distance = Vector3.Distance(center,eye);

                bool meadow = view != this.view;
                float margin = distance < 65 ? 20f : 0f;
                if(distance>maxRange+radius)continue;
                if (distance > originalDistance || !GeometryUtility.TestPlanesAABB(planes,
                        new Bounds(center, Vector3.one * (radius * 1.5f + margin)))) continue;
                float screen = Mathf.Min(inside && quality.Mode==LandscapeQuality.Balanced?6:12,height) * scale / Mathf.Max(1f, distance);
                float cut=quality.MeshDistance*range;
                if(inside && quality.Mode==LandscapeQuality.Balanced)cut*=.69f;
                if(def.BillboardDistance>0)cut=Mathf.Min(cut,def.BillboardDistance);
                cut*=1-.16f*Mathf.Repeat(tree.rotation*5.7f,1);
                if (def.Portrait != null && distance>=cut)
                {
                    var horizontal=Vector3.ProjectOnPlane(center-eye,Vector3.up);
                    var facing = horizontal.sqrMagnitude>.001f ? Quaternion.LookRotation(horizontal) : Quaternion.identity;
                    var dims = new Vector3(tree.widthScale,tree.heightScale,tree.widthScale);
                    def.Portrait.Push(Matrix4x4.TRS(pos + facing * Vector3.Scale(def.Bounds.center,dims),
                        facing, Vector3.Scale(def.Bounds.size,dims)));
                    continue;
                }
                int level = 0;
                while (level+1 < def.Lods.Length && screen < def.Lods[level].screenRelativeTransitionHeight) level++;
                var matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0,tree.rotation * Mathf.Rad2Deg,0),
                    new Vector3(tree.widthScale,tree.heightScale,tree.widthScale));
                foreach (var part in def.Parts[level])
                    (distance < (meadow ? Mathf.Min(72,quality.ShadowDistance) : quality.ShadowDistance) ? part.Near : part.Far).Push(matrix * part.Local);
            }
        }

        internal void Draw(Camera observer = null)
        {
            if (!observer) observer = view;
            if (disposed || !terrain || !terrain.terrainData || !observer) return;
            var vp = observer.nonJitteredProjectionMatrix * observer.worldToCameraMatrix;
            if (vp != last) { Collect(observer); last = vp; }
            foreach (var batch in batches)
                for (int i = 0; i < batch.Count; i += 1023)
                    Graphics.DrawMeshInstanced(batch.Mesh, batch.Index, batch.Material, batch.Pages[i/1023],
                        Mathf.Min(batch.Count - i, 1023), null, batch.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                        true, terrain.gameObject.layer, observer, LightProbeUsage.Off);
        }

        private bool disposed;
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            if (terrain) terrain.treeDistance = originalDistance;
            foreach (var mat in copies.Values) UnityEngine.Object.Destroy(mat);
            foreach (var map in runtimeMaps) { map.Release(); UnityEngine.Object.Destroy(map); }
            foreach (var def in species)
                if (def?.Portrait != null) UnityEngine.Object.Destroy(def.Portrait.Material);
            if (baker) UnityEngine.Object.Destroy(baker);
            if (quad) UnityEngine.Object.Destroy(quad);
            if (snow) UnityEngine.Object.Destroy(snow);
            copies.Clear();
            runtimeMaps.Clear();
            batches.Clear();
        }
    }
}


