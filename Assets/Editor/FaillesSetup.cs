using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace FaillesAR.Editor
{
    public static class FaillesSetup
    {
        private const string Arena = "Assets/Scenes/Arena.unity";

        [MenuItem("Failles AR/Configurer le projet iOS")]
        public static void Configure()
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Arena, true) };
            PlayerSettings.productName = "Failles AR";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.hayoudel.faillesar");
            PlayerSettings.iOS.cameraUsageDescription = "Failles AR utilise la caméra pour placer les créatures dans la pièce.";
            PlayerSettings.iOS.targetOSVersionString = "16.0";
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
            PreserveRuntimeShaders();
            AssetDatabase.SaveAssets();
            Debug.Log("Failles AR : scène et paramètres iOS configurés.");
        }

        private static void PreserveRuntimeShaders()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets.Length == 0) return;
            var settings = new SerializedObject(assets[0]);
            var shaders = settings.FindProperty("m_AlwaysIncludedShaders");
            if (shaders == null || !shaders.isArray) return;
            foreach (string name in new[] { "Standard", "Unlit/Color" })
            {
                var shader = Shader.Find(name);
                if (shader == null) continue;
                bool included = false;
                for (int i = 0; i < shaders.arraySize; i++)
                    if (shaders.GetArrayElementAtIndex(i).objectReferenceValue == shader) included = true;
                if (included) continue;
                int index = shaders.arraySize;
                shaders.InsertArrayElementAtIndex(index);
                shaders.GetArrayElementAtIndex(index).objectReferenceValue = shader;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Failles AR/Exporter le projet Xcode")]
        public static void Export()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS)
            {
                EditorUtility.DisplayDialog("Failles AR", "Active iOS dans File > Build Profiles avant l’export.", "OK");
                return;
            }

            string folder = EditorUtility.SaveFolderPanel("Choisir un dossier Xcode vide", "", "FaillesAR-iOS");
            if (string.IsNullOrEmpty(folder)) return;
            if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length > 0)
            {
                EditorUtility.DisplayDialog("Failles AR", "Choisis un dossier vide pour cet export.", "OK");
                return;
            }

            Configure();
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Arena },
                target = BuildTarget.iOS,
                locationPathName = folder,
                options = BuildOptions.None
            };
            if (BuildPipeline.BuildPlayer(options).summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Export iOS échoué. Consulte la Console Unity.");
        }
    }
}
