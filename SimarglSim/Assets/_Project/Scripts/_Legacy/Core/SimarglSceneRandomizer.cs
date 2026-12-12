using System;
using UnityEngine.Perception.Randomization.Randomizers;
using Object = UnityEngine.Object;

namespace Simargl.Dataset
{
    [Serializable]
    [AddRandomizerMenu("SIMARGL/Scene Randomizer")]
    public sealed class SimarglSceneRandomizer : Randomizer
    {
        private RandomizationPipeline _pipeline;

        protected override void OnScenarioStart()
        {
            _pipeline = Object.FindObjectOfType<RandomizationPipeline>();

            if (_pipeline == null)
            {
                throw new InvalidOperationException("RandomizationPipeline is missing in the scene.");
            }
        }

        protected override void OnIterationStart()
        {
            _pipeline.Randomize();
        }
    }
}
