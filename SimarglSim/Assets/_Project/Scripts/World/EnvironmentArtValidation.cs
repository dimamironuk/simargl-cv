using System;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Simargl.World
{
    [RequireComponent(typeof(ForestTerrainGenerator),typeof(EnvironmentWeatherController))]
    public sealed class EnvironmentArtValidation : MonoBehaviour
    {
        public Camera Viewer;
        public LandscapeLibrary Library;
        public BiomeProfile[] Profiles;
        public GameObject[] Samples;
        public int Index;
        public int Seed=2057898704;
        public LandscapeQuality Quality;
        public WeatherPreset Weather=WeatherPreset.PartlyCloudy;
        public int Sample=-1;
        public float Distance=5;
        public bool Panorama;
        public bool Busy {get;private set;}
        public string Failure {get;private set;}
        public double BuildTime {get;private set;}
        private PreviewForest forest;
        private GameObject specimen;
        private ForestTerrainGenerator world;
        private bool ready;
        public Terrain Terrain=>world?world.ActiveTerrain:null;

        private void Start()
        {
            world=GetComponent<ForestTerrainGenerator>();
            world.Library=Library;
            Render();
        }

        [ContextMenu("Apply art settings")]
        public void Render()
        {
            if(!Application.isPlaying||!isActiveAndEnabled||Busy)return;
            Busy=true;
            double start=Time.realtimeSinceStartupAsDouble;
            try
            {
                Failure=ArtCamera.Error(Viewer);
                if(Failure!=null){Debug.LogWarning(Failure,this);return;}
                if(Index<0||Profiles==null||Index>=Profiles.Length||!Profiles[Index])throw new InvalidOperationException("Select an assigned art profile");
                var b=Profiles[Index];
                if(!world)throw new InvalidOperationException("Art validation world is not initialized");
                ready=false;
                ReleasePreview();
                world.SetGraphics(GraphicsQualityProfile.Load((int)Quality));
                var t=world.Generate(Seed,b.VisualSeason,b);
                if(!t||!t.terrainData)throw new InvalidOperationException("Art validation terrain is unavailable");
                var env=GetComponent<EnvironmentWeatherController>();
                env.Apply(b.VisualSeason,Weather,Viewer,null,world);
                var c=world.ClearingCenters.Count>0?world.ClearingCenters[0]:new Vector2(500,160);
                if(Sample>=0 && Samples!=null && Sample<Samples.Length && Samples[Sample])
                {
                    var model=Samples[Sample];
                    var bounds=PlantGeometry.Measure(model);
                    var p=Point(c.x,c.y,0);
                    specimen=Instantiate(model,p-Vector3.up*bounds.min.y,Quaternion.identity);
                    var height=Mathf.Min(1.65f,.26f+bounds.size.y*.65f);
                    Viewer.transform.position=p+new Vector3(0,height,-Mathf.Max(.3f,Distance));
                    Viewer.transform.LookAt(p+Vector3.up*Mathf.Min(1.9f,bounds.size.y*.42f));
                }
                else if(Panorama)Pose(500,160,48,12,0);
                else Pose(c.x,c.y,1.75f,0,0);
                if(t.terrainData.treeInstanceCount>0 && SystemInfo.supportsInstancing)
                {
                    forest=new PreviewForest(t,Viewer,b.VisualSeason,Library,world.ActivePropRules,b.Atmosphere,b.Vegetation.DistanceScale,b.Seasonal,b.Composition);
                    forest.SetQuality((int)Quality);
                }
                ready=true;
            }
            catch(Exception e)
            {
                ready=false;Failure=e.Message;Debug.LogException(e,this);
                try{ReleasePreview();}catch(Exception cleanup){Debug.LogException(cleanup,this);}
            }
            finally{Busy=false;BuildTime=(Time.realtimeSinceStartupAsDouble-start)*1000;}
        }

        private Vector3 Point(float x,float z,float height)
        {
            var p=Terrain.GetPosition()+new Vector3(x,0,z);
            p.y+=Terrain.SampleHeight(p)+height;return p;
        }

        public void Pose(float x,float z,float height,float pitch,float yaw)=>Viewer.transform.SetPositionAndRotation(Point(x,z,height),Quaternion.Euler(pitch,yaw,0));

        private void LateUpdate()
        {
            if(!ready||!Viewer||!Viewer.isActiveAndEnabled||!world||!Terrain||!Terrain.terrainData||Busy)return;
            forest?.Draw(Viewer);world.DrawBiomeDetails(Viewer);
        }

        private void ReleasePreview()
        {
            var previous=forest;forest=null;
            try{previous?.Dispose();}
            finally
            {
                if(specimen){specimen.SetActive(false);Destroy(specimen);}
                specimen=null;
            }
        }

        private void OnDisable()
        {
            ready=false;
            ReleasePreview();
        }

        private void OnDestroy()=>ReleasePreview();
    }

    internal static class ArtCamera
    {
        internal static string Error(Camera camera)
        {
            if(!camera)return "Камера перегляду відсутня або знищена.";
            if(!camera.gameObject.scene.isLoaded)return "Сцену камери ще не завантажено.";
            if(!camera.gameObject.activeInHierarchy)return "Об’єкт камери або його батьківський об’єкт вимкнено.";
            if(!camera.enabled)return "Компонент Camera вимкнено.";
            if(!camera.TryGetComponent<HDAdditionalCameraData>(out _))return "Камера не має HD Additional Camera Data.";
            if(camera.targetTexture)return "Камера перегляду зайнята виводом у RenderTexture.";
            return null;
        }
    }
}
