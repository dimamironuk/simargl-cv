using System.IO;
using Simargl.Flight;
using Simargl.World;
using UnityEditor;
using UnityEngine;

namespace Simargl.Editor
{
    [CustomEditor(typeof(LandscapePreview))]
    internal sealed class MeadowInspector : UnityEditor.Editor
    {
        private UnityEditor.Editor catalogEditor;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var catalog = ((LandscapePreview)target).Catalog;
            if (!catalog) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Моделі · каталог та профілі польоту", EditorStyles.boldLabel);
            CreateCachedEditor(catalog, null, ref catalogEditor);
            catalogEditor.OnInspectorGUI();
        }

        private void OnDisable()
        {
            if (catalogEditor) DestroyImmediate(catalogEditor);
        }
    }

    [CustomPropertyDrawer(typeof(SpawnableModelEntry))]
    internal sealed class MeadowEntryDrawer : PropertyDrawer
    {
        private static readonly string[] Fields =
        {
            "Enabled", "Shape", "ClassId", "LabelName", "Prefab",
            "TargetSizeRangeMeters", "SpeedRangeMs", "AltitudeRangeMeters",
            "FlightBehavior", "Archetype", "FlightProfile", "SpawnWeight"
        };

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            int lines = property.isExpanded ? Fields.Length + 2 : 1;
            return lines * (EditorGUIUtility.singleLineHeight + 3f);
        }

        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label)
        {
            rect.height = EditorGUIUtility.singleLineHeight;
            var name = property.FindPropertyRelative("LabelName").stringValue;
            var id = property.FindPropertyRelative("ClassId").intValue;
            property.isExpanded = EditorGUI.Foldout(rect, property.isExpanded, $"{id}   {name}", true);
            if (!property.isExpanded) return;

            bool isCustom = property.FindPropertyRelative("Shape").enumValueIndex == (int)MeadowPrimitive.Custom;
            foreach (string field in Fields)
            {
                rect.y += rect.height + 3f;
                var p = property.FindPropertyRelative(field);
                bool disabled = field == "Prefab" && !isCustom;
                using (new EditorGUI.DisabledScope(disabled))
                {
                    EditorGUI.BeginChangeCheck();
                    EditorGUI.PropertyField(rect, p);
                    if (EditorGUI.EndChangeCheck() && field == "Shape")
                    {
                        var shape = p.enumNames[p.enumValueIndex];
                        property.FindPropertyRelative("Prefab").objectReferenceValue =
                            shape == "Custom" ? null : AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Models/" + shape + ".prefab");
                    }
                }
            }

            rect.y += rect.height + 3f;
            var profileProp = property.FindPropertyRelative("FlightProfile");
            using (new EditorGUI.DisabledScope(profileProp.objectReferenceValue != null))
            {
                if (GUI.Button(rect, "Створити FlightProfile для цієї моделі"))
                {
                    CreateProfileForEntry(property, profileProp);
                }
            }
        }

        private static void CreateProfileForEntry(SerializedProperty entryProp, SerializedProperty profileProp)
        {
            const string folder = "Assets/_Project/Profiles/Flight";
            Directory.CreateDirectory(folder);
            string label = entryProp.FindPropertyRelative("LabelName").stringValue;
            if (string.IsNullOrWhiteSpace(label)) label = "Model_" + entryProp.FindPropertyRelative("ClassId").intValue;
            foreach (char invalid in Path.GetInvalidFileNameChars()) label = label.Replace(invalid, '_');
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + label + "_FlightProfile.asset");

            var archetype = (FlightArchetype)entryProp.FindPropertyRelative("Archetype").enumValueIndex;
            var preset = FlightProfileData.Preset(archetype);
            var asset = ScriptableObject.CreateInstance<FlightProfile>();
            asset.archetype = preset.Archetype;
            asset.allowedPatterns = preset.AllowedPatterns;
            asset.speedRangeMs = preset.SpeedRangeMs;
            asset.altitudeRangeMeters = preset.AltitudeRangeMeters;
            asset.minAglMeters = preset.MinAglMeters;
            asset.maxBankDegrees = preset.MaxBankDegrees;
            asset.maxTurnRateDegPerSec = preset.MaxTurnRateDegPerSec;
            asset.trimPitchDegrees = preset.TrimPitchDegrees;
            asset.maxClimbPitchDegrees = preset.MaxClimbPitchDegrees;
            asset.maxDivePitchDegrees = preset.MaxDivePitchDegrees;
            asset.diveAngleRangeDegrees = preset.DiveAngleRangeDegrees;
            asset.bankSmoothing = preset.BankSmoothing;
            asset.pitchSmoothing = preset.PitchSmoothing;
            asset.multirotorDrag = preset.MultirotorDrag;
            asset.weaveAmplitudeMeters = preset.WeaveAmplitudeMeters;
            asset.weaveFrequencyHz = preset.WeaveFrequencyHz;
            asset.orbitRadiusMeters = preset.OrbitRadiusMeters;
            asset.windSensitivity = preset.WindSensitivity;
            asset.turbulencePositionMeters = preset.TurbulencePositionMeters;
            asset.turbulenceRotationDegrees = preset.TurbulenceRotationDegrees;
            asset.turbulenceFrequencyHz = preset.TurbulenceFrequencyHz;
            asset.terrainLookaheadSeconds = preset.TerrainLookaheadSeconds;
            asset.terrainFollowWeight = preset.TerrainFollowWeight;
            asset.propellerRpm = preset.PropellerRpm;

            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            profileProp.objectReferenceValue = asset;
            entryProp.serializedObject.ApplyModifiedProperties();
            EditorGUIUtility.PingObject(asset);
        }
    }
}
