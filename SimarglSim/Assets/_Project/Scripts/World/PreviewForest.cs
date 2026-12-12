using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Simargl.World
{
    // The landscape preview uses one stationary camera. Rebuild the visible lists
    // only when its projection, its pose or the terrain changes.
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
        }

        private readonly List<Batch> batches = new List<Batch>();
        private readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        private readonly List<RenderTexture> runtimeMaps = new List<RenderTexture>();
        private readonly Camera view;
        private readonly Terrain terrain;
        private readonly TreeInstance[] trees;
        private readonly Species[] species;
        private readonly float originalDistance;
        private Matrix4x4 last;
        private Material snow, baker;
        private Mesh quad;
        private int quality;
        internal void SetQuality(int value) { quality = value; last = Matrix4x4.zero; }
        private readonly Plane[] planes = new Plane[6];

        internal PreviewForest(Terrain terrain, Camera view, bool winter)
        {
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
                if (winter)
                {
                    var shader = Resources.Load<Shader>("SnowCanopy");
                    if (shader && shader.isSupported) snow = new Material(shader);
                }
                for (int i = 0; i < prototypes.Length; i++)
                {
                    var root = prototypes[i].prefab;
                    var group = root.GetComponent<LODGroup>();
                    if (!group || group.lodCount == 0) throw new InvalidOperationException(root.name + ": no LOD");
                    var def = species[i] = new Species { Size = group.size, Lods = group.GetLODs(), Parts = new Part[group.lodCount][] };
                    for (int level = 0; level < def.Lods.Length; level++)
                    {
                        var parts = new List<Part>();
                        foreach (var renderer in def.Lods[level].renderers)
                        {
                            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                            var mats = renderer.sharedMaterials;
                            for (int m = 0; m < mesh.subMeshCount; m++)
                            {
                                var mat = GetCopy(mats[Mathf.Min(m, mats.Length-1)]);
                                var near = new Batch { Mesh=mesh, Index=m, Material=mat, Shadows=renderer.shadowCastingMode != ShadowCastingMode.Off };
                                var far = new Batch { Mesh=mesh, Index=m, Material=mat };
                                batches.Add(near);
                                batches.Add(far);
                                parts.Add(new Part { Local = root.transform.worldToLocalMatrix * renderer.localToWorldMatrix, Near=near, Far=far });
                            }
                        }
                        def.Parts[level] = parts.ToArray();
                    }
                    if (baker) Bake(def, root);
                }
                terrain.treeDistance = 0;
            }
            catch { Dispose(); throw; }
        }

        // Bake each species from its own meshes, including seasonal
        // albedo and leaf cutouts. Only the fixed landscape views use these cards.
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
            var bounds = def.Lods[0].renderers[0].bounds;
            foreach (var r in def.Lods[0].renderers) bounds.Encapsulate(r.bounds);
            bounds.center -= root.transform.position;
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
                foreach (var part in def.Parts[Mathf.Min(2,def.Parts.Length-1)])
                {
                    var source = part.Near.Material;
                    block.SetMatrix("_Local", part.Local);
                    block.SetTexture("_Albedo",source.mainTexture ? source.mainTexture : Texture2D.whiteTexture);
                    block.SetColor("_Tint",source.GetColor("_BaseColor"));
                    block.SetFloat("_Cut",source.IsKeywordEnabled("_ALPHATEST_ON") ? source.GetFloat("_AlphaCutoff") : 0);
                    cmd.DrawMesh(part.Near.Mesh,Matrix4x4.identity,baker,part.Near.Index,0,block);
                }
                Graphics.ExecuteCommandBuffer(cmd);
            }
            var material = new Material(def.Parts[0][0].Near.Material.shader) { enableInstancing=true };
            def.Portrait = new Batch { Mesh=quad, Material=material };
            batches.Add(def.Portrait);
            material.SetTexture("_BaseColorMap",map);
            material.SetFloat("_Smoothness",.08f);
            material.SetFloat("_AlphaCutoffEnable",1);
            material.SetFloat("_AlphaCutoff",.61f);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(material);
        }

        private Material GetCopy(Material original)
        {
            if (copies.TryGetValue(original, out var existing)) return existing;
            var mat = new Material(original) { enableInstancing = true };
            copies.Add(original, mat);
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

        private void Collect()
        {
            foreach (var batch in batches) batch.Count = 0;
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            var origin = terrain.GetPosition();
            var size = terrain.terrainData.size;
            var eye = view.transform.position;
            float scale = QualitySettings.lodBias * .5f / Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
            foreach (var tree in trees)
            {
                var pos = origin + Vector3.Scale(tree.position, size);
                var def = species[tree.prototypeIndex];
                float height = def.Size * tree.heightScale;
                float radius = def.Size * Mathf.Max(tree.heightScale, tree.widthScale);
                var center = pos + Vector3.up * (height * .45f);
                float distance = Vector3.Distance(center,eye);
                // Include a border of offscreen trees that can cast shadows into the view.
                float margin = distance < 110 ? 30f : 0f;
                if (distance > originalDistance || !GeometryUtility.TestPlanesAABB(planes,
                        new Bounds(center, Vector3.one * (radius * 1.5f + margin)))) continue;
                float screen = height * scale / Mathf.Max(1f, distance);
                if (quality != 2 && def.Portrait != null && screen < (quality == 1 ? .215f : .086f))
                {
                    var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(center - eye,Vector3.up));
                    var dims = new Vector3(tree.widthScale,tree.heightScale,tree.widthScale);
                    def.Portrait.Push(Matrix4x4.TRS(pos + facing * Vector3.Scale(def.Bounds.center,dims),
                        facing, Vector3.Scale(def.Bounds.size,dims)));
                    continue;
                }
                if (quality == 1) screen *= .36f;
                int level = 0;
                while (level+1 < def.Lods.Length && screen < def.Lods[level].screenRelativeTransitionHeight) level++;
                var matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0,tree.rotation * Mathf.Rad2Deg,0),
                    new Vector3(tree.widthScale,tree.heightScale,tree.widthScale));
                foreach (var part in def.Parts[level])
                    (distance < 110 ? part.Near : part.Far).Push(matrix * part.Local);
            }
        }

        internal void Draw()
        {
            if (!terrain || !view) return;
            var vp = view.projectionMatrix * view.worldToCameraMatrix;
            if (vp != last) { Collect(); last = vp; }
            foreach (var batch in batches)
                for (int i = 0; i < batch.Count; i += 1023)
                    Graphics.DrawMeshInstanced(batch.Mesh, batch.Index, batch.Material, batch.Pages[i/1023],
                        Mathf.Min(batch.Count - i, 1023), null, batch.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                        true, terrain.gameObject.layer, view, LightProbeUsage.Off);
        }

        public void Dispose()
        {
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
