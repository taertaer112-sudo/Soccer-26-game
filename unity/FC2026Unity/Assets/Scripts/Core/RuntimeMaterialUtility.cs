using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FC2026.Core
{
    /// <summary>
    /// Centralizes URP-first shader lookup, PBR material setup, and automatic
    /// scene/material repair so Android IL2CPP builds never fall back to Magenta.
    /// </summary>
    public static class RuntimeMaterialUtility
    {
        private static readonly string[] LitShaderCandidates =
        {
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Simple Lit",
            "Standard",
            "Mobile/Diffuse",
            "Legacy Shaders/Diffuse",
            "Sprites/Default",
            "Unlit/Color"
        };

        private static readonly string[] UnlitShaderCandidates =
        {
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Unlit",
            "Sprites/Default",
            "Unlit/Color",
            "Universal Render Pipeline/Lit",
            "Standard"
        };

        private static readonly string[] SimpleLitShaderCandidates =
        {
            "Universal Render Pipeline/Simple Lit",
            "Universal Render Pipeline/Lit",
            "Mobile/Diffuse",
            "Standard"
        };

        private static Shader cachedLitShader;
        private static Shader cachedSimpleLitShader;
        private static Shader cachedUnlitShader;
        private static bool loggedMissingLitWarning;
        private static bool loggedMissingUnlitWarning;

        public static bool IsUrpActive => GraphicsSettings.currentRenderPipeline != null;

        public static Shader FindLitShader()
        {
            if (cachedLitShader != null)
                return cachedLitShader;

            for (var i = 0; i < LitShaderCandidates.Length; i++)
            {
                var shader = Shader.Find(LitShaderCandidates[i]);
                if (shader == null || !shader.isSupported)
                    continue;

                cachedLitShader = shader;
                return cachedLitShader;
            }

            if (!loggedMissingLitWarning)
            {
                loggedMissingLitWarning = true;
                Debug.LogWarning("Football Manager Life: Could not locate a URP or Standard lit shader via Shader.Find; attempting built-in Default-Material fallback.");
            }

            return null;
        }

        public static Shader FindSimpleLitShader()
        {
            if (cachedSimpleLitShader != null)
                return cachedSimpleLitShader;

            for (var i = 0; i < SimpleLitShaderCandidates.Length; i++)
            {
                var shader = Shader.Find(SimpleLitShaderCandidates[i]);
                if (shader == null || !shader.isSupported)
                    continue;

                cachedSimpleLitShader = shader;
                return cachedSimpleLitShader;
            }

            return FindLitShader();
        }

        public static Shader FindUnlitShader()
        {
            if (cachedUnlitShader != null)
                return cachedUnlitShader;

            for (var i = 0; i < UnlitShaderCandidates.Length; i++)
            {
                var shader = Shader.Find(UnlitShaderCandidates[i]);
                if (shader == null || !shader.isSupported)
                    continue;

                cachedUnlitShader = shader;
                return cachedUnlitShader;
            }

            if (!loggedMissingUnlitWarning)
            {
                loggedMissingUnlitWarning = true;
                Debug.LogWarning("Football Manager Life: Could not locate a URP or unlit shader via Shader.Find; attempting built-in fallback.");
            }

            return null;
        }

        public static Shader FindSkyboxShader()
        {
            return Shader.Find("Skybox/Procedural");
        }

        public static void ClearShaderCache()
        {
            cachedLitShader = null;
            cachedSimpleLitShader = null;
            cachedUnlitShader = null;
        }

        public static Material CreateLitMaterial(
            Color color,
            float smoothness,
            Texture mainTexture = null,
            float metallic = 0f,
            Texture normalMap = null,
            float bumpScale = 1f)
        {
            var shader = FindLitShader();
            var material = shader != null ? new Material(shader) : CreateBuiltinFallbackMaterial();
            if (material == null)
                return null;

            ApplySurfaceSettings(material, color, smoothness, metallic, mainTexture, normalMap, bumpScale);
            return material;
        }

        public static Material CreateSimpleLitMaterial(Color color, float smoothness, Texture mainTexture = null)
        {
            var shader = FindSimpleLitShader();
            var material = shader != null ? new Material(shader) : CreateBuiltinFallbackMaterial();
            if (material == null)
                return null;

            ApplySurfaceSettings(material, color, smoothness, 0f, mainTexture, null, 1f);
            return material;
        }

        public static Material CreateUnlitMaterial(Color color, Texture mainTexture = null)
        {
            var shader = FindUnlitShader();
            var material = shader != null ? new Material(shader) : CreateBuiltinFallbackMaterial();
            if (material == null)
                return null;

            ApplyColor(material, color);
            if (mainTexture != null)
                AssignMainTexture(material, mainTexture);
            return material;
        }

        public static void ApplyColor(Material material, Color color)
        {
            if (material == null)
                return;

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }

        public static void AssignMainTexture(Material material, Texture texture, Vector2? tiling = null)
        {
            if (material == null || texture == null)
                return;

            material.mainTexture = texture;
            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);

            if (tiling.HasValue)
            {
                material.mainTextureScale = tiling.Value;
                if (material.HasProperty("_BaseMap"))
                    material.SetTextureScale("_BaseMap", tiling.Value);
            }
        }

        public static int UpgradeMaterialsUnder(Transform root)
        {
            if (root == null || !IsUrpActive)
                return 0;

            var urpLit = FindLitShader();
            var urpUnlit = FindUnlitShader();
            if (urpLit == null)
                return 0;

            var upgraded = 0;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null)
                    continue;
                var mats = r.sharedMaterials;
                var dirty = false;
                for (var m = 0; m < mats.Length; m++)
                {
                    if (TryUpgradeMaterialToUrp(mats[m], urpLit, urpUnlit))
                    {
                        upgraded++;
                        dirty = true;
                    }
                }
                if (dirty)
                    r.sharedMaterials = mats;
            }

            return upgraded;
        }

        public static bool TryUpgradeMaterialToUrp(Material material, Shader urpLit = null, Shader urpUnlit = null)
        {
            if (material == null || material.shader == null)
                return false;

            var sName = material.shader.name;
            if (sName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) ||
                sName.StartsWith("Skybox/", StringComparison.Ordinal))
            {
                return false;
            }

            var isErrorOrLegacy =
                sName == "Hidden/InternalErrorShader" ||
                sName == "Standard" ||
                sName.StartsWith("Legacy Shaders/", StringComparison.Ordinal) ||
                sName.StartsWith("Mobile/", StringComparison.Ordinal);

            var isUnlit =
                sName == "Unlit/Color" ||
                sName == "Unlit/Texture" ||
                sName == "Sprites/Default";

            if (!isErrorOrLegacy && !isUnlit)
                return false;

            var baseColor = material.HasProperty("_BaseColor")
                ? material.GetColor("_BaseColor")
                : material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
            var tex = material.HasProperty("_BaseMap")
                ? material.GetTexture("_BaseMap")
                : material.mainTexture;
            var smoothness = material.HasProperty("_Smoothness")
                ? material.GetFloat("_Smoothness")
                : material.HasProperty("_Glossiness") ? material.GetFloat("_Glossiness") : 0.25f;
            var metallic = material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0f;

            var targetShader = isUnlit ? (urpUnlit ?? urpLit ?? FindUnlitShader()) : (urpLit ?? FindLitShader());
            if (targetShader == null)
                return false;

            material.shader = targetShader;
            ApplySurfaceSettings(material, baseColor, smoothness, metallic, tex, null, 1f);
            return true;
        }

        private static void ApplySurfaceSettings(
            Material material,
            Color color,
            float smoothness,
            float metallic,
            Texture mainTexture,
            Texture normalMap,
            float bumpScale)
        {
            ApplyColor(material, color);

            var clampedSmoothness = Mathf.Clamp01(smoothness);
            if (material.HasProperty("_Glossiness"))
                material.SetFloat("_Glossiness", clampedSmoothness);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", clampedSmoothness);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            if (material.HasProperty("_EnvironmentReflections"))
                material.SetFloat("_EnvironmentReflections", 1f);
            if (material.HasProperty("_SpecularHighlights"))
                material.SetFloat("_SpecularHighlights", 1f);

            if (mainTexture != null)
                AssignMainTexture(material, mainTexture);

            if (normalMap != null && material.HasProperty("_BumpMap"))
            {
                material.EnableKeyword("_NORMALMAP");
                material.SetTexture("_BumpMap", normalMap);
                if (material.HasProperty("_BumpScale"))
                    material.SetFloat("_BumpScale", bumpScale);
            }
        }

        private static Material CreateBuiltinFallbackMaterial()
        {
            try
            {
                var builtinDefault = Resources.GetBuiltinResource<Material>("Default-Material.mat");
                if (builtinDefault != null)
                    return new Material(builtinDefault);
            }
            catch (Exception)
            {
            }

            var errorShader = Shader.Find("Hidden/InternalErrorShader");
            return errorShader != null ? new Material(errorShader) : null;
        }
    }
}
