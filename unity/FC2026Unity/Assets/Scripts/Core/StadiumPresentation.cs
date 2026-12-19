using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FC2026.Core
{
    public sealed class CrowdWaveAnimator : MonoBehaviour
    {
        private Vector3 baseLocalPos;
        private float excitementTimer;
        private float phaseOffset;

        public void Configure(float phase)
        {
            baseLocalPos = transform.localPosition;
            phaseOffset = phase;
        }

        public void TriggerRoar(float duration = 2.8f)
        {
            excitementTimer = Mathf.Max(excitementTimer, duration);
        }

        private void Update()
        {
            if (excitementTimer <= 0f)
            {
                if (transform.localPosition != baseLocalPos)
                    transform.localPosition = baseLocalPos;
                return;
            }

            excitementTimer = Mathf.Max(0f, excitementTimer - Time.deltaTime);
            var pulse = Mathf.Abs(Mathf.Sin(Time.time * 9.5f + phaseOffset)) * 0.14f;
            transform.localPosition = baseLocalPos + new Vector3(0f, pulse, 0f);
        }
    }

    public sealed class RuntimeAssetOwner : MonoBehaviour
    {
        private readonly List<Object> ownedAssets = new();

        public void Track(Object asset)
        {
            if (asset != null && !ownedAssets.Contains(asset))
                ownedAssets.Add(asset);
        }

        public void DisposeNow()
        {
            for (var i = ownedAssets.Count - 1; i >= 0; i--)
            {
                var asset = ownedAssets[i];
                if (asset == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(asset);
                else
                    DestroyImmediate(asset);
            }
            ownedAssets.Clear();
        }

        private void OnDestroy()
        {
            DisposeNow();
        }
    }

    public static class StadiumPresentation
    {
        private static readonly List<CrowdWaveAnimator> CrowdAnimators = new();
        private static Texture2D cachedGrassAlbedo;
        private static Texture2D cachedGrassNormal;
        private static Texture2D cachedBallTexture;
        private static Texture2D cachedAdBoardTexture;

        public static void TriggerCrowdCelebration(float duration = 2.8f)
        {
            for (var i = CrowdAnimators.Count - 1; i >= 0; i--)
            {
                var anim = CrowdAnimators[i];
                if (anim == null)
                {
                    CrowdAnimators.RemoveAt(i);
                    continue;
                }
                anim.TriggerRoar(duration);
            }
        }

        public static void ApplyAtmosphere(Transform root = null)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0017f;
            RenderSettings.fogColor = new Color(0.28f, 0.37f, 0.49f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.56f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.29f, 0.35f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.11f, 0.14f, 0.16f);
            RenderSettings.reflectionIntensity = 0.75f;

            var skyShader = RuntimeMaterialUtility.FindSkyboxShader();
            if (skyShader != null)
            {
                var sky = new Material(skyShader) { name = "FML Dusk Stadium Sky" };
                sky.SetFloat("_SunSize", 0.032f);
                sky.SetFloat("_SunSizeConvergence", 7f);
                sky.SetFloat("_AtmosphereThickness", 1.18f);
                sky.SetColor("_SkyTint", new Color(0.38f, 0.54f, 0.78f));
                sky.SetColor("_GroundColor", new Color(0.10f, 0.13f, 0.18f));
                sky.SetFloat("_Exposure", 1.12f);
                RenderSettings.skybox = sky;
                if (root != null)
                {
                    var owner = root.GetComponent<RuntimeAssetOwner>() ?? root.gameObject.AddComponent<RuntimeAssetOwner>();
                    owner.Track(sky);
                }
            }

            if (root != null)
                ConfigurePostProcessingVolume(root);
        }

        public static void ConfigurePostProcessingVolume(Transform root)
        {
            if (root == null || !MatchGraphicsQuality.ShouldEnablePostProcessing())
                return;

            var existing = root.Find("Stadium PostProcessing Volume");
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                return;
            }

            var volumeObj = new GameObject("Stadium PostProcessing Volume");
            volumeObj.transform.SetParent(root, false);
            var volume = volumeObj.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "FML_Match_PostProfile";

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.38f);
            bloom.scatter.Override(0.55f);
            bloom.highQualityFiltering.Override(false);

            var tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var colorAdjust = profile.Add<ColorAdjustments>(true);
            colorAdjust.contrast.Override(9f);
            colorAdjust.saturation.Override(7f);
            colorAdjust.postExposure.Override(0.08f);

            volume.sharedProfile = profile;
            var owner = volumeObj.AddComponent<RuntimeAssetOwner>();
            owner.Track(profile);
            owner.Track(bloom);
            owner.Track(tonemapping);
            owner.Track(colorAdjust);
        }

        public static Material CreateGrassMaterial()
        {
            if (cachedGrassAlbedo == null)
            {
                const int albedoSize = 512;
                var albedo = new Texture2D(albedoSize, albedoSize, TextureFormat.RGB24, true, false)
                {
                    name = "FML Pitch Grass Albedo",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 4
                };

                var dark = new Color(0.06f, 0.30f, 0.10f);
                var light = new Color(0.10f, 0.42f, 0.15f);
                var bladeHighlight = new Color(0.14f, 0.49f, 0.19f);
                var wear = new Color(0.13f, 0.31f, 0.12f);

                var pixels = new Color[albedoSize * albedoSize];
                for (var y = 0; y < albedoSize; y++)
                {
                    // Mowed turf bands across pitch length
                    var band = ((y / 32) & 1) == 0 ? 0f : 1f;
                    var bandEdge = Mathf.SmoothStep(0f, 1f, Mathf.Abs(((y % 32) / 32f) - 0.5f) * 2f);
                    var stripe = Mathf.Lerp(band, 0.5f, (1f - bandEdge) * 0.12f);

                    for (var x = 0; x < albedoSize; x++)
                    {
                        var broadNoise = Mathf.PerlinNoise(x * 0.045f + 2.3f, y * 0.045f + 5.1f);
                        var bladeGrain = Mathf.PerlinNoise(x * 0.42f + 11.7f, y * 0.42f + 19.3f);
                        var micro = Mathf.Abs(Mathf.Sin(x * 1.37f + y * 2.13f)) * 0.03f;

                        var color = Color.Lerp(dark, light, stripe * 0.62f + broadNoise * 0.28f);
                        color = Color.Lerp(color, bladeHighlight, Mathf.Clamp01((bladeGrain - 0.52f) * 1.4f) * 0.32f + micro);
                        if (broadNoise < 0.22f)
                            color = Color.Lerp(color, wear, (0.22f - broadNoise) * 1.7f);

                        pixels[y * albedoSize + x] = color;
                    }
                }
                albedo.SetPixels(pixels);
                albedo.Apply(true, true);
                cachedGrassAlbedo = albedo;
            }

            if (cachedGrassNormal == null)
            {
                // Linear tangent-space normal map for turf blade depth under stadium lights
                const int normalSize = 256;
                var normalMap = new Texture2D(normalSize, normalSize, TextureFormat.RGBA32, true, true)
                {
                    name = "FML Pitch Grass Normal",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 2
                };
                var normalPixels = new Color[normalSize * normalSize];
                for (var y = 0; y < normalSize; y++)
                {
                    for (var x = 0; x < normalSize; x++)
                    {
                        var hL = Mathf.PerlinNoise((x - 1) * 0.48f, y * 0.48f);
                        var hR = Mathf.PerlinNoise((x + 1) * 0.48f, y * 0.48f);
                        var hD = Mathf.PerlinNoise(x * 0.48f, (y - 1) * 0.48f);
                        var hU = Mathf.PerlinNoise(x * 0.48f, (y + 1) * 0.48f);
                        var nx = (hL - hR) * 1.25f;
                        var ny = (hD - hU) * 1.25f;
                        var n = new Vector3(nx, ny, 1f).normalized;
                        normalPixels[y * normalSize + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                    }
                }
                normalMap.SetPixels(normalPixels);
                normalMap.Apply(true, true);
                cachedGrassNormal = normalMap;
            }

            var material = RuntimeMaterialUtility.CreateLitMaterial(Color.white, 0.18f, cachedGrassAlbedo, 0f, cachedGrassNormal, 0.45f);
            if (material != null)
            {
                material.name = "FML Grass";
                RuntimeMaterialUtility.AssignMainTexture(material, cachedGrassAlbedo, new Vector2(6f, 9f));
                if (material.HasProperty("_BumpMap"))
                    material.SetTextureScale("_BumpMap", new Vector2(18f, 27f));
            }
            return material;
        }

        public static Material CreateTechnicalApronMaterial()
        {
            return RuntimeMaterialUtility.CreateLitMaterial(new Color(0.055f, 0.16f, 0.085f), 0.14f);
        }

        public static Material CreateCrowdMaterial(Color primary, Color secondary)
        {
            const int width = 256;
            const int height = 128;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, true)
            {
                name = "FML Crowd Seats",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            var seats = new Color(0.045f, 0.06f, 0.09f);
            var palette = new[]
            {
                primary, secondary,
                new Color(0.75f, 0.55f, 0.40f), new Color(0.92f, 0.92f, 0.9f),
                new Color(0.16f, 0.18f, 0.24f), new Color(0.85f, 0.68f, 0.18f)
            };

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var hash = Mathf.Abs(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f) % 1f;
                    var color = Color.Lerp(seats, new Color(0.09f, 0.11f, 0.15f), hash * 0.45f);
                    var inSeatBlock = x % 5 != 0 && y % 4 != 0;
                    if (inSeatBlock && hash > 0.36f)
                        color = palette[Mathf.FloorToInt(hash * palette.Length) % palette.Length];
                    texture.SetPixel(x, y, color);
                }
            }

            texture.Apply(true, true);

            var material = RuntimeMaterialUtility.CreateSimpleLitMaterial(Color.white, 0.12f, texture);
            if (material != null)
            {
                material.name = "FML Crowd";
                RuntimeMaterialUtility.AssignMainTexture(material, texture, new Vector2(9f, 2f));
            }
            return material;
        }

        public static Material CreateBallMaterial()
        {
            if (cachedBallTexture == null)
            {
                const int width = 256;
                const int height = 128;
                var texture = new Texture2D(width, height, TextureFormat.RGB24, true)
                {
                    name = "FML Match Ball",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear
                };

                var white = new Color(0.97f, 0.98f, 1f);
                var panel = new Color(0.07f, 0.09f, 0.13f);
                var accent = new Color(0.14f, 0.56f, 0.88f);
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var seam = Mathf.Abs(Mathf.Sin(x * 0.16f) * Mathf.Cos(y * 0.1f));
                        var color = Color.Lerp(white, new Color(0.84f, 0.88f, 0.93f), seam * 0.16f);
                        var row = y / 32;
                        var centerX = (x + (row % 2) * 32) % 64;
                        var centerY = y % 32;
                        var dx = centerX - 32f;
                        var dy = (centerY - 16f) * 0.9f;
                        var angle = Mathf.Atan2(dy, dx);
                        var radius = 10f + Mathf.Cos(angle * 5f) * 1.4f;
                        var distSq = dx * dx + dy * dy;
                        if (distSq < radius * radius)
                            color = distSq < (radius - 2.2f) * (radius - 2.2f) ? panel : accent;
                        texture.SetPixel(x, y, color);
                    }
                }

                texture.Apply(true, true);
                cachedBallTexture = texture;
            }

            var material = RuntimeMaterialUtility.CreateLitMaterial(Color.white, 0.42f, cachedBallTexture);
            if (material != null)
                material.name = "FML Match Ball";
            return material;
        }

        public static Material CreateAdBoardMaterial(Color accent)
        {
            if (cachedAdBoardTexture == null)
            {
                const int width = 256;
                const int height = 64;
                var texture = new Texture2D(width, height, TextureFormat.RGB24, true)
                {
                    name = "FML LED Boards",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear
                };

                var background = new Color(0.015f, 0.03f, 0.05f);
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var block = (x / 32) % 3;
                        var color = background;
                        if (y > 8 && y < height - 8)
                        {
                            color = block == 0 ? accent : block == 1 ? new Color(0.92f, 0.95f, 1f) : new Color(0.1f, 0.16f, 0.24f);
                            if (x % 32 < 4 || x % 32 > 27)
                                color = background;
                        }
                        texture.SetPixel(x, y, color);
                    }
                }

                texture.Apply(true, true);
                cachedAdBoardTexture = texture;
            }

            var material = RuntimeMaterialUtility.CreateLitMaterial(Color.white, 0.45f, cachedAdBoardTexture);
            if (material != null)
            {
                material.name = "FML LED Boards";
                RuntimeMaterialUtility.AssignMainTexture(material, cachedAdBoardTexture, new Vector2(12f, 1f));
                EnableEmission(material, accent * 0.48f);
            }
            return material;
        }

        public static Material CreateMetalMaterial()
        {
            return RuntimeMaterialUtility.CreateLitMaterial(new Color(0.24f, 0.27f, 0.32f), 0.62f, null, 0.55f);
        }

        public static Material CreateFloodlightMaterial()
        {
            var material = RuntimeMaterialUtility.CreateLitMaterial(new Color(0.96f, 0.98f, 1f), 0.25f);
            if (material != null)
                EnableEmission(material, new Color(0.92f, 0.96f, 1f) * 1.85f);
            return material;
        }

        public static void CreateFloodlightTowers(Transform parent, Material metal, Material glow)
        {
            CreateDetailedFloodlightTowers(parent, metal, glow);
        }

        public static void CreateDetailedFloodlightTowers(Transform parent, Material metal, Material glow)
        {
            for (var i = 0; i < 4; i++)
            {
                var x = i % 2 == 0 ? -44f : 44f;
                var z = i < 2 ? -67f : 67f;

                var tower = new GameObject($"Floodlight Tower {i + 1}");
                tower.transform.SetParent(parent, false);
                tower.transform.position = new Vector3(x, 0f, z);

                // Concrete footing pedestal
                CreateBox(tower.transform, "Footing", new Vector3(0f, 0.8f, 0f), new Vector3(1.8f, 1.6f, 1.8f), metal);

                // Dual steel truss columns + cross-ties
                CreateBox(tower.transform, "Column Left", new Vector3(-0.42f, 13.5f, 0f), new Vector3(0.32f, 26f, 0.34f), metal);
                CreateBox(tower.transform, "Column Right", new Vector3(0.42f, 13.5f, 0f), new Vector3(0.32f, 26f, 0.34f), metal);
                for (var h = 5f; h <= 24f; h += 4.75f)
                    CreateBox(tower.transform, $"Truss Tie {h:0}", new Vector3(0f, h, 0f), new Vector3(1.1f, 0.22f, 0.36f), metal);

                // Aimed floodlight head frame with individual lamp cells
                var head = new GameObject("Floodlight Head");
                head.transform.SetParent(tower.transform, false);
                head.transform.localPosition = new Vector3(0f, 26.8f, 0f);
                head.transform.LookAt(new Vector3(0f, 6f, 0f));

                CreateBox(head.transform, "Housing", Vector3.zero, new Vector3(6.8f, 2.7f, 0.55f), metal);
                for (var row = 0; row < 2; row++)
                for (var col = 0; col < 4; col++)
                {
                    var lx = Mathf.Lerp(-2.3f, 2.3f, col / 3f);
                    var ly = row == 0 ? -0.58f : 0.58f;
                    CreateBox(head.transform, $"Lamp_{row}_{col}", new Vector3(lx, ly, 0.28f), new Vector3(1.22f, 0.82f, 0.16f), glow);
                }
            }
        }

        public static void CreateStadiumStandWithCrowd(
            Transform parent,
            string name,
            Vector3 center,
            Vector3 size,
            Color teamPrimary,
            Color teamSecondary,
            Material concreteMaterial,
            Material seatMaterial,
            Material steelMaterial,
            Material roofMaterial)
        {
            var standRoot = new GameObject(name);
            standRoot.transform.SetParent(parent, false);
            standRoot.transform.position = center;

            var horizontal = size.x > size.z;
            var span = horizontal ? size.x : size.z;
            var depth = horizontal ? size.z : size.x;
            var inward = horizontal
                ? new Vector3(0f, 0f, -Mathf.Sign(center.z))
                : new Vector3(-Mathf.Sign(center.x), 0f, 0f);
            var along = horizontal ? Vector3.right : Vector3.forward;

            // Stepped 3-deck concrete bowl + rear facade wall
            const int tiers = 5;
            var tierDepth = depth / (tiers + 0.5f);
            for (var t = 0; t < tiers; t++)
            {
                var stepRise = 1.6f + t * 2.15f;
                var stepOffset = inward * (depth * 0.44f - t * tierDepth * 0.92f);
                var deckPos = stepOffset + Vector3.up * (stepRise * 0.5f);
                var deckScale = horizontal
                    ? new Vector3(span * 0.96f, stepRise, tierDepth * 1.15f)
                    : new Vector3(tierDepth * 1.15f, stepRise, span * 0.96f);
                CreateBox(standRoot.transform, $"Tier Deck {t + 1}", deckPos, deckScale, concreteMaterial);
            }

            // Rear stadium outer structural wall
            var rearWallPos = -inward * (depth * 0.52f) + Vector3.up * 6.5f;
            var rearWallScale = horizontal
                ? new Vector3(span * 0.98f, 13f, 0.9f)
                : new Vector3(0.9f, 13f, span * 0.98f);
            CreateBox(standRoot.transform, "Rear Wall", rearWallPos, rearWallScale, concreteMaterial);

            // Pitchside concrete retaining wall
            var frontWallPos = inward * (depth * 0.50f) + Vector3.up * 0.75f;
            var frontWallScale = horizontal
                ? new Vector3(span * 0.96f, 1.5f, 0.45f)
                : new Vector3(0.45f, 1.5f, span * 0.96f);
            CreateBox(standRoot.transform, "Front Wall", frontWallPos, frontWallScale, seatMaterial);

            // Sloped roof canopy + structural trusses & rear columns
            var roofHeight = 15.8f;
            var roofCenter = -inward * (depth * 0.08f) + Vector3.up * roofHeight;
            var roofScale = horizontal
                ? new Vector3(span * 1.02f, 0.55f, depth * 1.04f)
                : new Vector3(depth * 1.04f, 0.55f, span * 1.02f);
            var roofTilt = horizontal
                ? Quaternion.Euler(-Mathf.Sign(center.z) * 5f, 0f, 0f)
                : Quaternion.Euler(0f, 0f, Mathf.Sign(center.x) * 5f);
            var canopy = CreateBox(standRoot.transform, "Canopy Roof", roofCenter, roofScale, roofMaterial);
            canopy.transform.localRotation = roofTilt;

            var trussCount = 6;
            for (var i = 0; i < trussCount; i++)
            {
                var alongDist = Mathf.Lerp(-span * 0.42f, span * 0.42f, i / (float)(trussCount - 1));
                var colPos = along * alongDist - inward * (depth * 0.46f) + Vector3.up * (roofHeight * 0.5f);
                CreateBox(standRoot.transform, $"Roof Column {i + 1}", colPos, new Vector3(0.55f, roofHeight, 0.55f), steelMaterial);

                var ribPos = along * alongDist - inward * (depth * 0.08f) + Vector3.up * (roofHeight - 0.35f);
                var ribScale = horizontal ? new Vector3(0.35f, 0.42f, depth * 1.0f) : new Vector3(depth * 1.0f, 0.42f, 0.35f);
                var rib = CreateBox(standRoot.transform, $"Roof Truss {i + 1}", ribPos, ribScale, steelMaterial);
                rib.transform.localRotation = roofTilt;
            }

            // Batched 3D spectators across the seating tiers (single multi-submesh Mesh per stand)
            CreateBatched3DSpectators(standRoot.transform, name + " 3D Crowd", span, depth, tiers, tierDepth, inward, along, teamPrimary, teamSecondary);
        }

        private static void CreateBatched3DSpectators(
            Transform parent,
            string meshObjectName,
            float span,
            float depth,
            int tiers,
            float tierDepth,
            Vector3 inward,
            Vector3 along,
            Color primaryColor,
            Color secondaryColor)
        {
            var substep = MatchGraphicsQuality.CrowdDensitySubstep();
            var seatSpacing = 1.35f * substep;
            var verts = new List<Vector3>(4096);
            var norms = new List<Vector3>(4096);
            var primaryTris = new List<int>(2048);
            var secondaryTris = new List<int>(1024);
            var neutralTris = new List<int>(1024);
            var skinTris = new List<int>(2048);

            var forward = inward.normalized;
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var halfSpan = span * 0.45f;

            for (var t = 0; t < tiers; t++)
            {
                var baseY = 1.6f + t * 2.15f;
                var rowCenter = inward * (depth * 0.44f - t * tierDepth * 0.92f);

                // Two spectator rows per deck tier
                for (var subRow = 0; subRow < 2; subRow++)
                {
                    var y = baseY + subRow * 0.42f;
                    var rowOffset = rowCenter + inward * (0.35f - subRow * (tierDepth * 0.38f));
                    for (var s = -halfSpan; s <= halfSpan; s += seatSpacing)
                    {
                        var hash = Mathf.Abs(Mathf.Sin((s + 37f) * 12.9898f + (t * 7 + subRow) * 78.233f) * 43758.5453f) % 1f;
                        // Leave realistic stadium stair aisles and slight attendance gaps
                        if (Mathf.Abs(s % 16f) < 1.2f || hash < 0.14f)
                            continue;

                        var seatPos = rowOffset + along * (s + (hash - 0.5f) * 0.25f) + Vector3.up * y;
                        var heightScale = 0.88f + hash * 0.22f;

                        List<int> jacketTris;
                        if (hash > 0.46f)
                            jacketTris = primaryTris;
                        else if (hash > 0.28f)
                            jacketTris = secondaryTris;
                        else
                            jacketTris = neutralTris;

                        // 3D Torso prism
                        AppendBoxToMesh(verts, norms, jacketTris,
                            seatPos + Vector3.up * (0.42f * heightScale),
                            new Vector3(0.46f, 0.54f * heightScale, 0.26f),
                            right, Vector3.up, forward);

                        // 3D Shoulders/arms silhouette
                        AppendBoxToMesh(verts, norms, jacketTris,
                            seatPos + Vector3.up * (0.56f * heightScale),
                            new Vector3(0.62f, 0.22f * heightScale, 0.24f),
                            right, Vector3.up, forward);

                        // 3D Head
                        AppendBoxToMesh(verts, norms, skinTris,
                            seatPos + Vector3.up * (0.86f * heightScale),
                            new Vector3(0.24f, 0.26f, 0.24f),
                            right, Vector3.up, forward);
                    }
                }
            }

            if (verts.Count == 0)
                return;

            var mesh = new Mesh { name = meshObjectName + " Mesh" };
            if (verts.Count > 60000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.subMeshCount = 4;
            mesh.SetTriangles(primaryTris, 0);
            mesh.SetTriangles(secondaryTris, 1);
            mesh.SetTriangles(neutralTris, 2);
            mesh.SetTriangles(skinTris, 3);
            mesh.RecalculateBounds();

            var crowdObj = new GameObject(meshObjectName);
            crowdObj.transform.SetParent(parent, false);
            crowdObj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = crowdObj.AddComponent<MeshRenderer>();
            var crowdMats = new[]
            {
                RuntimeMaterialUtility.CreateSimpleLitMaterial(primaryColor, 0.14f),
                RuntimeMaterialUtility.CreateSimpleLitMaterial(secondaryColor, 0.14f),
                RuntimeMaterialUtility.CreateSimpleLitMaterial(new Color(0.16f, 0.19f, 0.25f), 0.12f),
                RuntimeMaterialUtility.CreateSimpleLitMaterial(new Color(0.76f, 0.57f, 0.44f), 0.18f)
            };
            renderer.sharedMaterials = crowdMats;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var assetOwner = crowdObj.AddComponent<RuntimeAssetOwner>();
            assetOwner.Track(mesh);
            for (var m = 0; m < crowdMats.Length; m++)
                assetOwner.Track(crowdMats[m]);

            CrowdAnimators.RemoveAll(a => a == null);
            var anim = crowdObj.AddComponent<CrowdWaveAnimator>();
            anim.Configure(parent.position.x * 0.11f + parent.position.z * 0.07f);
            CrowdAnimators.Add(anim);
        }

        public static void CreateDugoutsAndCornerFlags(Transform parent, Material metalMat, Material accentMat, Color homeColor, Color awayColor)
        {
            var homeSeatMat = RuntimeMaterialUtility.CreateLitMaterial(homeColor, 0.35f);
            var awaySeatMat = RuntimeMaterialUtility.CreateLitMaterial(awayColor, 0.35f);
            var flagWhite = RuntimeMaterialUtility.CreateLitMaterial(new Color(0.95f, 0.96f, 0.98f), 0.25f);
            if (parent != null)
            {
                var owner = parent.GetComponent<RuntimeAssetOwner>() ?? parent.gameObject.AddComponent<RuntimeAssetOwner>();
                owner.Track(homeSeatMat);
                owner.Track(awaySeatMat);
                owner.Track(flagWhite);
            }

            // Two technical dugouts on west touchline
            CreateDugout(parent, "Home Dugout", new Vector3(-39.2f, 0f, -12f), metalMat, homeSeatMat);
            CreateDugout(parent, "Away Dugout", new Vector3(-39.2f, 0f, 12f), metalMat, awaySeatMat);

            // Four corner flags
            var corners = new[]
            {
                new Vector3(-34f, 0f, -52.5f),
                new Vector3(34f, 0f, -52.5f),
                new Vector3(-34f, 0f, 52.5f),
                new Vector3(34f, 0f, 52.5f)
            };

            for (var i = 0; i < corners.Length; i++)
            {
                var cornerRoot = new GameObject($"Corner Flag {i + 1}");
                cornerRoot.transform.SetParent(parent, false);
                cornerRoot.transform.position = corners[i];

                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Pole";
                pole.transform.SetParent(cornerRoot.transform, false);
                pole.transform.localPosition = new Vector3(0f, 0.72f, 0f);
                pole.transform.localScale = new Vector3(0.045f, 0.72f, 0.045f);
                pole.GetComponent<Renderer>().sharedMaterial = flagWhite;
                var poleCollider = pole.GetComponent<Collider>();
                if (poleCollider != null)
                {
                    if (Application.isPlaying)
                        Object.Destroy(poleCollider);
                    else
                        Object.DestroyImmediate(poleCollider);
                }

                var cloth = CreateBox(cornerRoot.transform, "Flag Cloth", new Vector3(0.16f, 1.32f, 0f), new Vector3(0.32f, 0.22f, 0.02f), accentMat);
                cloth.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void CreateDugout(Transform parent, string name, Vector3 position, Material frameMat, Material seatMat)
        {
            var dugout = new GameObject(name);
            dugout.transform.SetParent(parent, false);
            dugout.transform.position = position;

            CreateBox(dugout.transform, "Base", new Vector3(0f, 0.08f, 0f), new Vector3(2.1f, 0.16f, 8.2f), frameMat);
            CreateBox(dugout.transform, "Back Panel", new Vector3(-0.95f, 1.15f, 0f), new Vector3(0.12f, 2.1f, 8.2f), frameMat);
            CreateBox(dugout.transform, "Shelter Roof", new Vector3(0.05f, 2.22f, 0f), new Vector3(2.2f, 0.12f, 8.3f), frameMat);
            for (var s = -3.2f; s <= 3.2f; s += 1.05f)
                CreateBox(dugout.transform, $"Seat {s:0.0}", new Vector3(-0.35f, 0.56f, s), new Vector3(0.52f, 0.58f, 0.62f), seatMat);
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            var boxCollider = box.GetComponent<Collider>();
            if (boxCollider != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(boxCollider);
                else
                    Object.DestroyImmediate(boxCollider);
            }
            return box;
        }

        private static void AppendBoxToMesh(
            List<Vector3> verts,
            List<Vector3> norms,
            List<int> tris,
            Vector3 center,
            Vector3 size,
            Vector3 axisX,
            Vector3 axisY,
            Vector3 axisZ)
        {
            var hx = axisX * (size.x * 0.5f);
            var hy = axisY * (size.y * 0.5f);
            var hz = axisZ * (size.z * 0.5f);

            var p000 = center - hx - hy - hz;
            var p100 = center + hx - hy - hz;
            var p110 = center + hx + hy - hz;
            var p010 = center - hx + hy - hz;
            var p001 = center - hx - hy + hz;
            var p101 = center + hx - hy + hz;
            var p111 = center + hx + hy + hz;
            var p011 = center - hx + hy + hz;

            // Front (+Z), Top (+Y), Left (-X), Right (+X), Back (-Z) — skip bottom face (seated) to save 20% tris
            AppendQuad(verts, norms, tris, p001, p101, p111, p011, axisZ);
            AppendQuad(verts, norms, tris, p011, p111, p110, p010, axisY);
            AppendQuad(verts, norms, tris, p000, p001, p011, p010, -axisX);
            AppendQuad(verts, norms, tris, p101, p100, p110, p111, axisX);
            AppendQuad(verts, norms, tris, p100, p000, p010, p110, -axisZ);
        }

        private static void AppendQuad(
            List<Vector3> verts,
            List<Vector3> norms,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 normal)
        {
            var start = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            verts.Add(d);
            norms.Add(normal);
            norms.Add(normal);
            norms.Add(normal);
            norms.Add(normal);
            tris.Add(start);
            tris.Add(start + 1);
            tris.Add(start + 2);
            tris.Add(start);
            tris.Add(start + 2);
            tris.Add(start + 3);
        }

        private static void EnableEmission(Material material, Color color)
        {
            if (material == null || !material.HasProperty("_EmissionColor"))
                return;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
    }
}
