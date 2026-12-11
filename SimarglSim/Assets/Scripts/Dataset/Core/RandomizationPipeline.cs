using System.Collections.Generic;
using UnityEngine;
using Zenject;

namespace Simargl.Dataset
{
    public sealed class RandomizationPipeline : MonoBehaviour
    {
        private List<IRandomizationStep> _steps;

        [Inject]
        public void Construct(List<IRandomizationStep> steps)
        {
            _steps = steps;
        }

        public void Randomize()
        {
            foreach (var step in _steps)
            {
                step.Randomize();
            }
        }
    }
}
