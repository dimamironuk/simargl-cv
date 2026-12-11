using UnityEngine;
using Zenject;

namespace Simargl.Dataset
{
    public sealed class DatasetInstaller : MonoInstaller
    {
        [SerializeField] private int seed = 42;
        [SerializeField] private SkyRandomizationStep.Settings sky;
        [SerializeField] private SunRandomizationStep.Settings sun;
        [SerializeField] private FogRandomizationStep.Settings fog;
        [SerializeField] private CameraRandomizationStep.Settings viewCamera;
        [SerializeField] private PostProcessingRandomizationStep.Settings postProcessing;
        [SerializeField] private DronePlacementStep.Settings drones;

        public override void InstallBindings()
        {
            Container.Bind<IRandomSource>().To<SeededRandomSource>().AsSingle().WithArguments(seed);

            Container.BindInstance(sky);
            Container.BindInstance(sun);
            Container.BindInstance(fog);
            Container.BindInstance(viewCamera);
            Container.BindInstance(postProcessing);
            Container.BindInstance(drones);

            Container.BindInterfacesTo<SkyRandomizationStep>().AsSingle();
            Container.BindInterfacesTo<SunRandomizationStep>().AsSingle();
            Container.BindInterfacesTo<FogRandomizationStep>().AsSingle();
            Container.BindInterfacesTo<CameraRandomizationStep>().AsSingle();
            Container.BindInterfacesTo<PostProcessingRandomizationStep>().AsSingle();
            Container.BindInterfacesTo<DronePlacementStep>().AsSingle();
        }
    }
}
