using System;
using System.IO;
using Simargl.World;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    internal sealed class HudSpriteImporter : AssetPostprocessor
    {
        private const string Folder = "Assets/_Project/Resources/UI";

        private static bool IsIcon(string path)
        {
            return path.StartsWith(Folder + "/", StringComparison.Ordinal) &&
                   path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        }

        private void OnPreprocessTexture()
        {
            if (!IsIcon(assetPath)) return;
            var settings = (TextureImporter)assetImporter;

            settings.textureType = TextureImporterType.Sprite;
            settings.spriteImportMode = SpriteImportMode.Single;
            settings.alphaSource = TextureImporterAlphaSource.FromInput;
            settings.alphaIsTransparency = true;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            bool sliced = name == "Frame" || name == "Panel" || name == "Button";
            settings.spriteBorder = sliced ? new Vector4(12,12,12,12) : Vector4.zero;
            settings.mipmapEnabled = !sliced && name != "Solid";
            settings.sRGBTexture = true;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.filterMode = FilterMode.Bilinear;
            settings.mipMapBias = -.45f;
            settings.textureCompression = TextureImporterCompression.Uncompressed;
            var sprite = new TextureImporterSettings();
            settings.ReadTextureSettings(sprite);
            sprite.spriteMeshType = SpriteMeshType.FullRect;
            settings.SetTextureSettings(sprite);
        }

        private void OnPostprocessTexture(Texture2D texture)
        {
            if (IsIcon(assetPath)) texture.filterMode = FilterMode.Bilinear;
        }

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            EditorApplication.delayCall += RefreshIcons;
        }

        [MenuItem("SIMARGL/Rebuild UI Sprites")]
        private static void Rebuild()
        {
            if (!Directory.Exists(Folder))
            {
                Debug.LogError("Missing UI folder " + Folder);
                return;
            }

            int count = 0;
            foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\','/');
                if (!IsIcon(path)) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                if (AssetDatabase.LoadAssetAtPath<Sprite>(path)) count++;
                else Debug.LogError("Failed to import UI sprite " + path);
            }
            RefreshIcons();
            Debug.Log($"SIMARGL UI sprites imported: {count}");
        }

        private static void RefreshIcons()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (var glyph in UnityEngine.Object.FindObjectsOfType<LandscapeGlyph>(true))
                glyph.RefreshSprite();
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }
}
