using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FC2026.Core
{
    public enum MobileQualityTier
    {
        Low = 0,
        Balanced = 1,
        High60 = 2
    }

    /// <summary>
    /// Controls URP mobile rendering presets (Mobile Low / Mobile Balanced / High 60 FPS),
    /// runtime frame rate targets (30 FPS stable baseline on mid-range, 60 FPS on flagship),
    /// and URP camera post-processing / antialiasing options.
    /// </summary>
    public static class MatchGraphicsQuality
    {
        private const string TierPrefKey = "fml.graphics.tier";
        private static MobileQualityTier? cachedTier;
        private static UniversalRenderPipelineAsset runtimeLowAsset;
        private static UniversalRenderPipelineAsset runtimeBalancedAsset;

        public static MobileQualityTier ActiveTier
        {
            get
            {
                if (!cachedTier.HasValue)
                {
                    var defaultTier = RecommendDefaultTier();
                    var saved = PlayerPrefs.GetInt(TierPrefKey, (int)defaultTier);
                    cachedTier = (MobileQualityTier)Mathf.Clamp(saved, 0, 2);
                }
                return cachedTier.Value;
            }
        }

        public static string ActiveTierLabel => ActiveTier switch
        {
            MobileQualityTier.Low => "MOBILE LOW (30 FPS)",
            MobileQualityTier.Balanced => "MOBILE BALANCED",
            _ => "HIGH PERFORMANCE (60 FPS)"
        };

        public static MobileQualityTier RecommendDefaultTier()
        {
            if (Application.isMobilePlatform)
            {
                var ramMb = SystemInfo.systemMemorySize;
                var cores = SystemInfo.processorCount;
                if (ramMb > 0 && ramMb < 3200)
                    return MobileQualityTier.Low;
                if (ramMb >= 5800 && cores >= 8)
                    return MobileQualityTier.Balanced;
                return MobileQualityTier.Balanced;
            }
            return MobileQualityTier.High60;
        }

        public static int TargetFrameRateFor(MobileQualityTier tier) => tier switch
        {
            MobileQualityTier.Low => 30,
            MobileQualityTier.Balanced => Application.isMobilePlatform && SystemInfo.systemMemorySize < 5800 ? 30 : 60,
            _ => 60
        };

        public static void SetTier(MobileQualityTier tier, bool persist = true)
        {
            cachedTier = tier;
            if (persist)
            {
                PlayerPrefs.SetInt(TierPrefKey, (int)tier);
                PlayerPrefs.Save();
            }
            ApplyCurrentSettings();
        }

        public static MobileQualityTier CycleTier()
        {
            var next = (MobileQualityTier)(((int)ActiveTier + 1) % 3);
            SetTier(next, true);
            return next;
        }

        public static void ApplyCurrentSettings()
        {
            var tier = ActiveTier;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = TargetFrameRateFor(tier);

            var targetQualityIndex = ResolveQualityLevelIndex(tier);
            if (QualitySettings.names.Length > 0 && targetQualityIndex >= 0 && targetQualityIndex < QualitySettings.names.Length)
                QualitySettings.SetQualityLevel(targetQualityIndex, true);

            EnsureUrpPipelineForTier(tier);
            ApplyQualityHints(tier);
        }

        public static void ConfigureMatchCamera(Camera cam)
        {
            if (cam == null)
                return;

            var tier = ActiveTier;
            var urpData = cam.GetUniversalAdditionalCameraData();
            if (urpData == null)
                urpData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();

            urpData.renderShadows = true;
            urpData.requiresColorOption = CameraOverrideOption.Off;
            urpData.requiresDepthOption = CameraOverrideOption.Off;
            urpData.renderPostProcessing = tier != MobileQualityTier.Low;
            urpData.antialiasing = tier == MobileQualityTier.Low
                ? AntialiasingMode.None
                : AntialiasingMode.FastApproximateAntialiasing;

            cam.allowHDR = tier != MobileQualityTier.Low;
            cam.allowMSAA = tier != MobileQualityTier.Low;
        }

        public static bool ShouldEnablePostProcessing() => ActiveTier != MobileQualityTier.Low;

        public static int CrowdDensitySubstep() => ActiveTier == MobileQualityTier.Low ? 2 : 1;

        private static int ResolveQualityLevelIndex(MobileQualityTier tier)
        {
            var names = QualitySettings.names;
            if (names == null || names.Length == 0)
                return 0;

            var desired = tier == MobileQualityTier.Low ? "Mobile Low" : "Mobile Balanced";
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i] == desired)
                    return i;
            }

            if (tier == MobileQualityTier.Low)
            {
                for (var i = 0; i < names.Length; i++)
                {
                    if (names[i].Contains("Low") || names[i].Contains("Performant"))
                        return i;
                }
                return 0;
            }
            return Mathf.Min(names.Length - 1, 1);
        }

        private static void EnsureUrpPipelineForTier(MobileQualityTier tier)
        {
            var isLow = tier == MobileQualityTier.Low;
            var resourceAsset = Resources.Load<UniversalRenderPipelineAsset>(
                isLow ? "URP/URP-MobileLow" : "URP/URP-MobileBalanced");
            if (resourceAsset != null)
            {
                GraphicsSettings.defaultRenderPipeline = resourceAsset;
                QualitySettings.renderPipeline = resourceAsset;
                ConfigureUrpAssetParameters(resourceAsset, tier);
                return;
            }

            // Keep pre-assigned Quality/Graphics URP asset if Editor configured it.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset activeUrp)
            {
                ConfigureUrpAssetParameters(activeUrp, tier);
                return;
            }

            // Editor fallback when scenes/tests run before UrpProjectConfigurator generates assets.
            var asset = GetOrCreateRuntimeAsset(isLow);
            if (asset != null)
            {
                GraphicsSettings.defaultRenderPipeline = asset;
                QualitySettings.renderPipeline = asset;
                ConfigureUrpAssetParameters(asset, tier);
            }
        }

        private static UniversalRenderPipelineAsset GetOrCreateRuntimeAsset(bool lowTier)
        {
            if (lowTier && runtimeLowAsset != null)
                return runtimeLowAsset;
            if (!lowTier && runtimeBalancedAsset != null)
                return runtimeBalancedAsset;

#if UNITY_EDITOR
            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            rendererData.name = lowTier ? "RuntimeMobileLowRenderer" : "RuntimeMobileBalancedRenderer";
            var asset = UniversalRenderPipelineAsset.Create(rendererData);
            if (asset == null)
                return null;

            asset.name = lowTier ? "Runtime_URP_MobileLow" : "Runtime_URP_MobileBalanced";
            ConfigureUrpAssetParameters(asset, lowTier ? MobileQualityTier.Low : MobileQualityTier.Balanced);
            if (lowTier)
                runtimeLowAsset = asset;
            else
                runtimeBalancedAsset = asset;
            return asset;
#else
            return GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
#endif
        }

        public static void ConfigureUrpAssetParameters(UniversalRenderPipelineAsset asset, MobileQualityTier tier)
        {
            if (asset == null)
                return;

            if (tier == MobileQualityTier.Low)
            {
                asset.renderScale = 0.78f;
                asset.msaaSampleCount = 1;
                asset.supportsHDR = false;
                asset.mainLightShadowmapResolution = 1024;
                asset.shadowDistance = 54f;
                asset.shadowCascadeCount = 1;
                asset.maxAdditionalLightsCount = 2;
                asset.supportsCameraOpaqueTexture = false;
                asset.supportsCameraDepthTexture = false;
            }
            else if (tier == MobileQualityTier.Balanced)
            {
                asset.renderScale = Application.isMobilePlatform ? 0.92f : 1.0f;
                asset.msaaSampleCount = 2;
                asset.supportsHDR = true;
                asset.mainLightShadowmapResolution = 2048;
                asset.shadowDistance = 78f;
                asset.shadowCascadeCount = 2;
                asset.maxAdditionalLightsCount = 4;
                asset.supportsCameraOpaqueTexture = false;
                asset.supportsCameraDepthTexture = false;
            }
            else
            {
                asset.renderScale = 1.0f;
                asset.msaaSampleCount = 2;
                asset.supportsHDR = true;
                asset.mainLightShadowmapResolution = 2048;
                asset.shadowDistance = 90f;
                asset.shadowCascadeCount = 2;
                asset.maxAdditionalLightsCount = 4;
                asset.supportsCameraOpaqueTexture = false;
                asset.supportsCameraDepthTexture = false;
            }
        }

        private static void ApplyQualityHints(MobileQualityTier tier)
        {
            if (tier == MobileQualityTier.Low)
            {
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.shadowResolution = ShadowResolution.Low;
                QualitySettings.shadowDistance = 54f;
                QualitySettings.antiAliasing = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                QualitySettings.lodBias = 0.85f;
                QualitySettings.softParticles = false;
                QualitySettings.realtimeReflectionProbes = false;
            }
            else
            {
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.Medium;
                QualitySettings.shadowDistance = tier == MobileQualityTier.High60 ? 90f : 78f;
                QualitySettings.antiAliasing = 2;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                QualitySettings.lodBias = 1.15f;
                QualitySettings.softParticles = false;
                QualitySettings.realtimeReflectionProbes = false;
            }
        }
    }
}
