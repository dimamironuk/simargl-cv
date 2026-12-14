using System;
using System.IO;
using UnityEngine;

namespace Simargl.World
{
    public static class DatasetPaths
    {
        public static string RootPath => Resolve(Application.dataPath);

        internal static string Resolve(string dataPath)
        {
            var project = Directory.GetParent(Path.GetFullPath(dataPath))
                ?? throw new ArgumentException(nameof(dataPath));
            var parent = project.Parent;
            bool inRepository = parent != null &&
                (project.Name.Equals("SimarglSim", StringComparison.OrdinalIgnoreCase) ||
                 Directory.Exists(Path.Combine(parent.FullName, "SimarglSim")));
            return Path.Combine(inRepository ? parent.FullName : project.FullName, "GeneratedDatasets");
        }
    }
}
