using System;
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
            Debug.Log($"RandomizationPipeline received {steps.Count} steps.");
        }

        public void Randomize()
        {
            if (_steps == null || _steps.Count == 0)
            {
                throw new InvalidOperationException(
                    "No randomization steps. Add DatasetInstaller to SceneContext Mono Installers.");
            }

            foreach (var step in _steps)
            {
                step.Randomize();
            }
        }
    }
}