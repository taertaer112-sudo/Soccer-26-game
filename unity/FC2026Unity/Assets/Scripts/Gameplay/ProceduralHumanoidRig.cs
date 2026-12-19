using System.Collections.Generic;
using FC2026.Core;
using UnityEngine;

namespace FC2026.Gameplay
{
    public sealed class ProceduralHumanoidRig : MonoBehaviour
    {
        private readonly List<UnityEngine.Object> runtimeAssets = new();

        private static Texture2D skinGrainTexture;
        private static Texture2D kitWeaveTexture;
        private static readonly Dictionary<int, Texture2D> NumberTextureCache = new();
        private int faceVariantIndex;
        private bool useOwnerFace;
        private MeshRenderer selectionRingRenderer;

        public Transform VisualRoot { get; private set; }
        public Transform Hips { get; private set; }
        public Transform Spine { get; private set; }
        public Transform Chest { get; private set; }
        public Transform Neck { get; private set; }
        public Transform Head { get; private set; }
        public Transform LeftUpperArm { get; private set; }
        public Transform LeftLowerArm { get; private set; }
        public Transform LeftHand { get; private set; }
        public Transform RightUpperArm { get; private set; }
        public Transform RightLowerArm { get; private set; }
        public Transform RightHand { get; private set; }
        public Transform LeftUpperLeg { get; private set; }
        public Transform LeftLowerLeg { get; private set; }
        public Transform LeftFoot { get; private set; }
        public Transform RightUpperLeg { get; private set; }
        public Transform RightLowerLeg { get; private set; }
        public Transform RightFoot { get; private set; }

        public SkinnedMeshRenderer CharacterRenderer { get; private set; }
        public Animator HumanoidAnimator { get; private set; }
        public Avatar HumanoidAvatar { get; private set; }

        public float HeightScale { get; private set; } = 1f;
        public float WidthScale { get; private set; } = 1f;
        public bool IsGoalkeeper { get; private set; }
        public bool IsReady => VisualRoot != null && CharacterRenderer != null;

        public void Build(
            Material shirt,
            Material shorts,
            Material skin,
            Material hair,
            Material socks,
            Material boots,
            float heightScale,
            float widthScale,
            bool goalkeeper,
            bool ownerLikeness = false,
            int skinTone = -1,
            int hairColor = -1,
            int faceVariant = -1,
            int shirtNumber = -1)
        {
            HeightScale = Mathf.Clamp(heightScale, 0.88f, 1.18f);
            WidthScale = Mathf.Clamp(widthScale, 0.82f, 1.18f);
            IsGoalkeeper = goalkeeper;
            faceVariantIndex = faceVariant >= 0
                ? faceVariant % 3
                : (GetInstanceID() & int.MaxValue) % 3;
            useOwnerFace = ownerLikeness;

            TrackRuntimeAsset(skin);
            TrackRuntimeAsset(hair);
            TrackRuntimeAsset(boots);

            var detailedShirt = CreateTexturedMaterial(shirt, GetKitWeaveTexture(), 0.28f);
            var detailedShorts = CreateTexturedMaterial(shorts, GetKitWeaveTexture(), 0.24f);
            var detailedSkin = CreateTexturedMaterial(skin, GetSkinGrainTexture(), 0.30f);
            var detailedSocks = CreateTexturedMaterial(socks, GetKitWeaveTexture(), 0.22f);
            var detailedHair = CreateTexturedMaterial(hair, GetSkinGrainTexture(), 0.42f);
            var detailedBoots = CreateTexturedMaterial(boots, GetKitWeaveTexture(), 0.56f);
            var trimColor = goalkeeper
                ? new Color(0.95f, 0.96f, 0.98f)
                : detailedShorts != null && detailedShorts.HasProperty("_BaseColor")
                    ? detailedShorts.GetColor("_BaseColor")
                    : new Color(0.94f, 0.95f, 0.98f);
            var trimMaterial = TrackRuntimeAsset(RuntimeMaterialUtility.CreateLitMaterial(trimColor, 0.38f));

            if (detailedHair != null && hairColor >= 0)
                RuntimeMaterialUtility.ApplyColor(detailedHair, HairColorFor(hairColor));
            if (detailedSkin != null)
            {
                var skinCol = useOwnerFace
                    ? new Color(0.64f, 0.42f, 0.30f)
                    : SkinColorFor(skinTone >= 0 ? skinTone : faceVariantIndex);
                RuntimeMaterialUtility.ApplyColor(detailedSkin, skinCol);
            }

            // Construct 17-bone T-Pose Humanoid skeleton aligned with Unity HumanTrait bone names
            VisualRoot = CreateBone("Visual Rig", transform, Vector3.zero);
            Hips = CreateBone("Hips", VisualRoot, new Vector3(0f, 0.94f * HeightScale, 0f));
            Spine = CreateBone("Spine", Hips, new Vector3(0f, 0.14f * HeightScale, 0f));
            Chest = CreateBone("Chest", Spine, new Vector3(0f, 0.22f * HeightScale, 0f));
            Neck = CreateBone("Neck", Chest, new Vector3(0f, 0.22f * HeightScale, 0f));
            Head = CreateBone("Head", Neck, new Vector3(0f, 0.11f * HeightScale, 0f));

            LeftUpperArm = CreateBone("LeftUpperArm", Chest, new Vector3(-0.20f * WidthScale, 0.17f * HeightScale, 0f));
            LeftLowerArm = CreateBone("LeftLowerArm", LeftUpperArm, new Vector3(-0.26f * HeightScale, 0f, 0f));
            LeftHand = CreateBone("LeftHand", LeftLowerArm, new Vector3(-0.25f * HeightScale, 0f, 0f));

            RightUpperArm = CreateBone("RightUpperArm", Chest, new Vector3(0.20f * WidthScale, 0.17f * HeightScale, 0f));
            RightLowerArm = CreateBone("RightLowerArm", RightUpperArm, new Vector3(0.26f * HeightScale, 0f, 0f));
            RightHand = CreateBone("RightHand", RightLowerArm, new Vector3(0.25f * HeightScale, 0f, 0f));

            LeftUpperLeg = CreateBone("LeftUpperLeg", Hips, new Vector3(-0.105f * WidthScale, -0.05f * HeightScale, 0f));
            LeftLowerLeg = CreateBone("LeftLowerLeg", LeftUpperLeg, new Vector3(0f, -0.42f * HeightScale, 0f));
            LeftFoot = CreateBone("LeftFoot", LeftLowerLeg, new Vector3(0f, -0.40f * HeightScale, 0f));

            RightUpperLeg = CreateBone("RightUpperLeg", Hips, new Vector3(0.105f * WidthScale, -0.05f * HeightScale, 0f));
            RightLowerLeg = CreateBone("RightLowerLeg", RightUpperLeg, new Vector3(0f, -0.42f * HeightScale, 0f));
            RightFoot = CreateBone("RightFoot", RightLowerLeg, new Vector3(0f, -0.40f * HeightScale, 0f));

            var bones = new[]
            {
                Hips, Spine, Chest, Neck, Head,
                LeftUpperArm, LeftLowerArm, LeftHand,
                RightUpperArm, RightLowerArm, RightHand,
                LeftUpperLeg, LeftLowerLeg, LeftFoot,
                RightUpperLeg, RightLowerLeg, RightFoot
            };

            var skinnedMesh = TrackRuntimeAsset(ProceduralHumanoidMeshBuilder.BuildSkinnedHumanoidMesh(
                VisualRoot,
                bones,
                HeightScale,
                WidthScale,
                goalkeeper,
                faceVariantIndex));

            CharacterRenderer = VisualRoot.gameObject.AddComponent<SkinnedMeshRenderer>();
            CharacterRenderer.sharedMesh = skinnedMesh;
            CharacterRenderer.bones = bones;
            CharacterRenderer.rootBone = Hips;
            CharacterRenderer.updateWhenOffscreen = false;
            CharacterRenderer.localBounds = new Bounds(
                new Vector3(0f, 0.95f * HeightScale, 0f),
                new Vector3(1.35f, 2.15f * HeightScale, 1.35f));
            CharacterRenderer.sharedMaterials = new[]
            {
                detailedShirt,
                detailedShorts,
                detailedSkin,
                detailedSocks,
                detailedBoots,
                detailedHair,
                trimMaterial
            };

            // Build genuine Unity Humanoid Avatar + Animator
            BuildHumanoidAnimator(bones);

            // Attach sculpted photographic face overlay & back squad number
            CreateTexturedFace();
            if (shirtNumber > 0)
                CreateBackShirtNumber(shirtNumber);

            CreateSelectionRing();
        }

        public void SetSelectedIndicator(bool active)
        {
            if (selectionRingRenderer != null)
                selectionRingRenderer.enabled = active;
        }

        private void BuildHumanoidAnimator(Transform[] bones)
        {
            var skeletonBones = new SkeletonBone[bones.Length + 1];
            skeletonBones[0] = new SkeletonBone
            {
                name = VisualRoot.name,
                position = VisualRoot.localPosition,
                rotation = VisualRoot.localRotation,
                scale = VisualRoot.localScale
            };
            for (var i = 0; i < bones.Length; i++)
            {
                skeletonBones[i + 1] = new SkeletonBone
                {
                    name = bones[i].name,
                    position = bones[i].localPosition,
                    rotation = bones[i].localRotation,
                    scale = bones[i].localScale
                };
            }

            var humanBones = new HumanBone[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                humanBones[i] = new HumanBone
                {
                    humanName = bones[i].name,
                    boneName = bones[i].name,
                    limit = new HumanLimit { useDefaultValues = true }
                };
            }

            var description = new HumanDescription
            {
                human = humanBones,
                skeleton = skeletonBones,
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false
            };

            HumanoidAvatar = TrackRuntimeAsset(AvatarBuilder.BuildHumanAvatar(VisualRoot.gameObject, description));
            if (HumanoidAvatar != null)
                HumanoidAvatar.name = gameObject.name + "_HumanoidAvatar";

            HumanoidAnimator = VisualRoot.gameObject.AddComponent<Animator>();
            HumanoidAnimator.avatar = HumanoidAvatar;
            HumanoidAnimator.applyRootMotion = false;
            HumanoidAnimator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        private void OnDestroy()
        {
            foreach (var asset in runtimeAssets)
            {
                if (asset == null)
                    continue;
                if (Application.isPlaying)
                    Object.Destroy(asset);
                else
                    Object.DestroyImmediate(asset);
            }

            runtimeAssets.Clear();
        }

        private T TrackRuntimeAsset<T>(T asset) where T : UnityEngine.Object
        {
            if (asset != null && !runtimeAssets.Contains(asset))
                runtimeAssets.Add(asset);

            return asset;
        }

        private void CreateTexturedFace()
        {
            var resourcePath = useOwnerFace ? "PlayerFaces/owner_face" : "PlayerFaces/face_0" + (faceVariantIndex + 1);
            var faceTexture = Resources.Load<Texture2D>(resourcePath);
            if (faceTexture == null)
                return;

            const int rings = 10;
            const int sides = 24;
            const float faceRadiusX = 0.088f;
            const float faceRadiusY = 0.106f;
            var faceCenterY = 0.105f * HeightScale;
            var vertices = new Vector3[1 + rings * sides];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[sides * 3 + (rings - 1) * sides * 6];
            vertices[0] = new Vector3(0f, faceCenterY, 0.132f);
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (var ring = 1; ring <= rings; ring++)
            {
                var radius = ring / (float)rings;
                for (var side = 0; side < sides; side++)
                {
                    var angle = side * Mathf.PI * 2f / sides;
                    var x = Mathf.Cos(angle) * faceRadiusX * radius;
                    var y = Mathf.Sin(angle) * faceRadiusY * radius;
                    var ellipsoid = Mathf.Max(0.05f, 1f - x * x / (0.11f * 0.11f) - y * y / (0.132f * 0.132f));
                    var index = 1 + (ring - 1) * sides + side;
                    vertices[index] = new Vector3(x, faceCenterY + y, 0.122f * Mathf.Sqrt(ellipsoid) + 0.012f);
                    uvs[index] = new Vector2(0.5f + x / (2f * faceRadiusX), 0.5f + y / (2f * faceRadiusY));
                }
            }

            var triangle = 0;
            for (var side = 0; side < sides; side++)
            {
                triangles[triangle++] = 0;
                triangles[triangle++] = 1 + side;
                triangles[triangle++] = 1 + (side + 1) % sides;
            }

            for (var ring = 1; ring < rings; ring++)
            for (var side = 0; side < sides; side++)
            {
                var next = (side + 1) % sides;
                var inner = 1 + (ring - 1) * sides;
                var outer = 1 + ring * sides;
                triangles[triangle++] = inner + side;
                triangles[triangle++] = outer + side;
                triangles[triangle++] = outer + next;
                triangles[triangle++] = inner + side;
                triangles[triangle++] = outer + next;
                triangles[triangle++] = inner + next;
            }

            var mesh = TrackRuntimeAsset(new Mesh { name = "Textured Player Face" });
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var faceMaterial = TrackRuntimeAsset(RuntimeMaterialUtility.CreateLitMaterial(Color.white, 0.22f, faceTexture));
            if (faceMaterial == null)
                return;
            var face = new GameObject("Photographic Face Texture");
            face.transform.SetParent(Head, false);
            face.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = face.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = faceMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void CreateBackShirtNumber(int number)
        {
            var clamped = Mathf.Clamp(number, 1, 99);
            var tex = GetOrCreateNumberTexture(clamped);
            var mat = TrackRuntimeAsset(RuntimeMaterialUtility.CreateUnlitMaterial(Color.white, tex));
            if (mat == null)
                return;

            // Slight curved quad on upper-back of chest
            var mesh = TrackRuntimeAsset(new Mesh { name = $"ShirtNumber_{clamped}" });
            var zBack = -0.136f * WidthScale;
            var halfW = 0.095f * WidthScale;
            var halfH = 0.105f * HeightScale;
            var yCenter = 0.02f * HeightScale;
            mesh.vertices = new[]
            {
                new Vector3(halfW, yCenter - halfH, zBack),
                new Vector3(-halfW, yCenter - halfH, zBack),
                new Vector3(-halfW, yCenter + halfH, zBack),
                new Vector3(halfW, yCenter + halfH, zBack)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();

            var numberObj = new GameObject("Back Number");
            numberObj.transform.SetParent(Chest, false);
            numberObj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = numberObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void CreateSelectionRing()
        {
            const int segs = 24;
            const float innerR = 0.44f;
            const float outerR = 0.56f;
            var verts = new Vector3[segs * 2];
            var tris = new int[segs * 6];
            for (var i = 0; i < segs; i++)
            {
                var ang = i * Mathf.PI * 2f / segs;
                var cos = Mathf.Cos(ang);
                var sin = Mathf.Sin(ang);
                verts[i * 2] = new Vector3(cos * innerR, 0.028f, sin * innerR);
                verts[i * 2 + 1] = new Vector3(cos * outerR, 0.028f, sin * outerR);
                var next = (i + 1) % segs;
                var t = i * 6;
                tris[t] = i * 2;
                tris[t + 1] = next * 2 + 1;
                tris[t + 2] = i * 2 + 1;
                tris[t + 3] = i * 2;
                tris[t + 4] = next * 2;
                tris[t + 5] = next * 2 + 1;
            }

            var ringMesh = TrackRuntimeAsset(new Mesh { name = "Player Selection Ring" });
            ringMesh.vertices = verts;
            ringMesh.triangles = tris;
            ringMesh.RecalculateNormals();

            var ringMat = TrackRuntimeAsset(RuntimeMaterialUtility.CreateUnlitMaterial(new Color(0.24f, 0.90f, 1f, 0.95f)));
            var ringObj = new GameObject("Selection Ring");
            ringObj.transform.SetParent(transform, false);
            ringObj.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            selectionRingRenderer = ringObj.AddComponent<MeshRenderer>();
            selectionRingRenderer.sharedMaterial = ringMat;
            selectionRingRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            selectionRingRenderer.receiveShadows = false;
            selectionRingRenderer.enabled = false;
        }

        private static Texture2D GetOrCreateNumberTexture(int number)
        {
            if (NumberTextureCache.TryGetValue(number, out var cached) && cached != null)
                return cached;

            const int w = 64;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = $"Number_{number}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var clear = new Color32(255, 255, 255, 0);
            var pixels = new Color32[w * h];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = clear;

            var text = number.ToString();
            var ink = new Color32(248, 250, 255, 245);
            if (text.Length == 1)
            {
                DrawDigit(pixels, w, h, text[0] - '0', 18, 12, 28, 40, ink);
            }
            else
            {
                DrawDigit(pixels, w, h, text[0] - '0', 6, 12, 23, 40, ink);
                DrawDigit(pixels, w, h, text[1] - '0', 35, 12, 23, 40, ink);
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            NumberTextureCache[number] = tex;
            return tex;
        }

        private static void DrawDigit(Color32[] pixels, int texW, int texH, int digit, int ox, int oy, int dw, int dh, Color32 color)
        {
            // 7-segment bitmasks: a(top), b(tr), c(br), d(bot), e(bl), f(tl), g(mid)
            var masks = new[] { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
            var mask = masks[Mathf.Clamp(digit, 0, 9)];
            var thick = Mathf.Max(3, dw / 4);
            var midY = oy + dh / 2;

            if ((mask & 0x01) != 0) FillRect(pixels, texW, texH, ox, oy + dh - thick, dw, thick, color); // top
            if ((mask & 0x08) != 0) FillRect(pixels, texW, texH, ox, oy, dw, thick, color); // bottom
            if ((mask & 0x40) != 0) FillRect(pixels, texW, texH, ox, midY - thick / 2, dw, thick, color); // mid
            if ((mask & 0x02) != 0) FillRect(pixels, texW, texH, ox + dw - thick, midY, thick, dh / 2, color); // tr
            if ((mask & 0x04) != 0) FillRect(pixels, texW, texH, ox + dw - thick, oy, thick, dh / 2, color); // br
            if ((mask & 0x20) != 0) FillRect(pixels, texW, texH, ox, midY, thick, dh / 2, color); // tl
            if ((mask & 0x10) != 0) FillRect(pixels, texW, texH, ox, oy, thick, dh / 2, color); // bl
        }

        private static void FillRect(Color32[] pixels, int texW, int texH, int rx, int ry, int rw, int rh, Color32 color)
        {
            var xEnd = Mathf.Min(texW, rx + rw);
            var yEnd = Mathf.Min(texH, ry + rh);
            for (var y = Mathf.Max(0, ry); y < yEnd; y++)
            for (var x = Mathf.Max(0, rx); x < xEnd; x++)
                pixels[y * texW + x] = color;
        }

        private static Color SkinColorFor(int skinTone)
        {
            switch (Mathf.Clamp(skinTone, 0, 4))
            {
                case 0: return new Color(0.86f, 0.68f, 0.55f);
                case 1: return new Color(0.76f, 0.56f, 0.42f);
                case 2: return new Color(0.64f, 0.44f, 0.31f);
                case 3: return new Color(0.45f, 0.29f, 0.20f);
                default: return new Color(0.32f, 0.20f, 0.14f);
            }
        }

        private static Color HairColorFor(int hairColor)
        {
            switch (Mathf.Clamp(hairColor, 0, 3))
            {
                case 0: return new Color(0.035f, 0.025f, 0.02f);
                case 1: return new Color(0.13f, 0.08f, 0.05f);
                case 2: return new Color(0.26f, 0.16f, 0.08f);
                default: return new Color(0.62f, 0.48f, 0.24f);
            }
        }

        private Material CreateTexturedMaterial(Material source, Texture2D detailTexture, float smoothness)
        {
            var material = source != null
                ? TrackRuntimeAsset(new Material(source))
                : TrackRuntimeAsset(RuntimeMaterialUtility.CreateLitMaterial(Color.white, smoothness));
            if (material == null)
                return null;
            RuntimeMaterialUtility.AssignMainTexture(material, detailTexture, new Vector2(2f, 2f));
            return material;
        }

        private static Texture2D GetSkinGrainTexture()
        {
            if (skinGrainTexture != null)
                return skinGrainTexture;

            skinGrainTexture = CreateFineTexture("Subtle Skin Grain", 64, (x, y) =>
            {
                var smallPores = Mathf.Sin(x * Mathf.PI * 2f / 8f) * Mathf.Sin(y * Mathf.PI * 2f / 8f);
                var broadVariation = Mathf.Sin(x * Mathf.PI * 14f / 64f) * Mathf.Sin(y * Mathf.PI * 22f / 64f);
                var value = 0.975f + smallPores * 0.012f + broadVariation * 0.01f;
                return new Color(value, value, value, 1f);
            });
            return skinGrainTexture;
        }

        private static Texture2D GetKitWeaveTexture()
        {
            if (kitWeaveTexture != null)
                return kitWeaveTexture;

            kitWeaveTexture = CreateFineTexture("Fine Kit Weave", 32, (x, y) =>
            {
                var thread = ((x + y) & 1) == 0 ? 0.96f : 1f;
                var seam = x % 8 == 0 || y % 8 == 0 ? 0.94f : 1f;
                var value = thread * seam;
                return new Color(value, value, value, 1f);
            });
            return kitWeaveTexture;
        }

        private static Texture2D CreateFineTexture(string name, int size, System.Func<int, int, Color> pixel)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var colors = new Color[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                colors[y * size + x] = pixel(x, y);
            texture.SetPixels(colors);
            texture.Apply(true, true);
            return texture;
        }

        private static Transform CreateBone(string name, Transform parent, Vector3 localPosition)
        {
            var bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.localPosition = localPosition;
            bone.localRotation = Quaternion.identity;
            bone.localScale = Vector3.one;
            return bone;
        }
    }
}
