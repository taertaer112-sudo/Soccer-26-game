using System.Collections.Generic;
using FC2026.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FC2026.EditorTools
{
    /// <summary>
    /// Creates and binds URP pipeline assets for Mobile Low and Mobile Balanced
    /// tiers in Unity 6000.3.24f1, preventing Magenta materials in Editor and APK builds.
    /// </summary>
    public static class UrpProjectConfigurator
    {
        private const string SettingsFolder = "Assets/Resources/URP";
        private const string RendererAssetPath = SettingsFolder + "/URP-MobileRenderer.asset";
        private const string LowAssetPath = SettingsFolder + "/URP-MobileLow.asset";
        private const string BalancedAssetPath = SettingsFolder + "/URP-MobileBalanced.asset";
        private const string StampKey = "FML.UrpConfigurator.Stamp.v2";

        [InitializeOnLoadMethod]
        private static void ScheduleAutoConfigure()
        {
            EditorApplication.delayCall += () =>
            {
                var hasAssets =
                    AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(LowAssetPath) != null &&
                    AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(BalancedAssetPath) != null;

                if (hasAssets &&
                    GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset &&
                    (Application.isBatchMode || EditorPrefs.GetString(StampKey, string.Empty) == Application.dataPath))
                {
                    return;
                }

                ConfigureUrpForAndroid(false);
                if (!Application.isBatchMode)
                    EditorPrefs.SetString(StampKey, Application.dataPath);
            };
        }

        [MenuItem("Football Manager Life/Configure URP Mobile Pipeline", false, 2)]
        public static void ConfigureUrpMenu()
        {
            ConfigureUrpForAndroid(true);
        }

        public static void ConfigureUrpForAndroid(bool verbose)
        {
            EnsureSettingsFolder();

            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                rendererData.name = "URP-MobileRenderer";
                AssetDatabase.CreateAsset(rendererData, RendererAssetPath);
            }

            var lowAsset = EnsureUrpAsset(LowAssetPath, "URP-MobileLow", rendererData, MobileQualityTier.Low);
            var balancedAsset = EnsureUrpAsset(BalancedAssetPath, "URP-MobileBalanced", rendererData, MobileQualityTier.Balanced);

            if (balancedAsset != null)
            {
                GraphicsSettings.defaultRenderPipeline = balancedAsset;
                BindQualityLevels(lowAsset, balancedAsset);
            }

            EditorUtility.SetDirty(rendererData);
            if (lowAsset != null) EditorUtility.SetDirty(lowAsset);
            if (balancedAsset != null) EditorUtility.SetDirty(balancedAsset);
            AssetDatabase.SaveAssets();

            if (verbose)
                Debug.Log("Football Manager Life: URP Mobile Low and Mobile Balanced pipeline assets configured and bound.");
        }

        private static UniversalRenderPipelineAsset EnsureUrpAsset(
            string path,
            string assetName,
            UniversalRendererData rendererData,
            MobileQualityTier tier)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create(rendererData);
                asset.name = assetName;
                AssetDatabase.CreateAsset(asset, path);
            }

            MatchGraphicsQuality.ConfigureUrpAssetParameters(asset, tier);
            return asset;
        }

        private static void BindQualityLevels(UniversalRenderPipelineAsset lowAsset, UniversalRenderPipelineAsset balancedAsset)
        {
            var count = QualitySettings.names.Length;
            if (count == 0)
                return;

            var original = Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, count - 1);
            for (var i = 0; i < count; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                var qName = QualitySettings.names[i];
                var isLow = i == 0 || qName.Contains("Low") || qName.Contains("Very Low") || qName.Contains("Performant");
                QualitySettings.renderPipeline = isLow && lowAsset != null ? lowAsset : balancedAsset;
            }
            QualitySettings.SetQualityLevel(original, false);
        }

        private static void EnsureSettingsFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(SettingsFolder))
                AssetDatabase.CreateFolder("Assets/Resources", "URP");
        }
    }
}
