using System.Collections.Generic;
using UnityEngine;

namespace FC2026.Gameplay
{
    /// <summary>
    /// Generates an anatomical multi-submesh skinned humanoid mesh in T-Pose
    /// with smooth bone weights for Unity SkinnedMeshRenderer and Humanoid Avatar.
    /// </summary>
    public static class ProceduralHumanoidMeshBuilder
    {
        // Bone indices matching the 17-bone skeleton array passed to BuildSkinnedHumanoidMesh
        public const int BoneHips = 0;
        public const int BoneSpine = 1;
        public const int BoneChest = 2;
        public const int BoneNeck = 3;
        public const int BoneHead = 4;
        public const int BoneLeftUpperArm = 5;
        public const int BoneLeftLowerArm = 6;
        public const int BoneLeftHand = 7;
        public const int BoneRightUpperArm = 8;
        public const int BoneRightLowerArm = 9;
        public const int BoneRightHand = 10;
        public const int BoneLeftUpperLeg = 11;
        public const int BoneLeftLowerLeg = 12;
        public const int BoneLeftFoot = 13;
        public const int BoneRightUpperLeg = 14;
        public const int BoneRightLowerLeg = 15;
        public const int BoneRightFoot = 16;

        // Submeshes: 0=Shirt, 1=Shorts, 2=Skin, 3=Socks, 4=Boots, 5=Hair, 6=Trim/Gloves
        public const int SubShirt = 0;
        public const int SubShorts = 1;
        public const int SubSkin = 2;
        public const int SubSocks = 3;
        public const int SubBoots = 4;
        public const int SubHair = 5;
        public const int SubTrim = 6;
        public const int SubmeshCount = 7;

        private sealed class MeshBuilderData
        {
            public readonly List<Vector3> Vertices = new(2400);
            public readonly List<Vector2> Uvs = new(2400);
            public readonly List<BoneWeight> Weights = new(2400);
            public readonly List<int>[] SubTris = new List<int>[SubmeshCount];

            public MeshBuilderData()
            {
                for (var i = 0; i < SubmeshCount; i++)
                    SubTris[i] = new List<int>(900);
            }
        }

        public static Mesh BuildSkinnedHumanoidMesh(
            Transform visualRoot,
            Transform[] bones,
            float heightScale,
            float widthScale,
            bool goalkeeper,
            int hairStyleVariant)
        {
            var data = new MeshBuilderData();
            var h = heightScale;
            var w = widthScale;

            // 1. Torso & Jersey (SubShirt + SubTrim collar)
            BuildTorso(data, h, w);

            // 2. Pelvis & Tailored Shorts (SubShorts + SubTrim side band)
            BuildShortsPelvis(data, h, w);
            BuildShortsLeg(data, visualRoot, bones[BoneLeftUpperLeg], BoneHips, BoneLeftUpperLeg, h, w, -1f);
            BuildShortsLeg(data, visualRoot, bones[BoneRightUpperLeg], BoneHips, BoneRightUpperLeg, h, w, 1f);

            // 3. Neck, Sculpted Cranium/Jaw/Nose/Ears & Contoured Hair
            BuildNeck(data, visualRoot, bones[BoneNeck], BoneChest, BoneHead, h, w);
            BuildSculptedHead(data, visualRoot, bones[BoneHead], h, w);
            BuildSculptedHair(data, visualRoot, bones[BoneHead], hairStyleVariant);

            // 4. T-Pose Arms (Sleeves -> Forearms -> Hands / Goalkeeper Gloves)
            BuildArm(data, visualRoot, bones, true, h, w, goalkeeper);
            BuildArm(data, visualRoot, bones, false, h, w, goalkeeper);

            // 5. Legs (Thigh Skin -> Knee -> Calf Socks -> Anatomical Boots)
            BuildLegAndBoot(data, visualRoot, bones, true, h, w);
            BuildLegAndBoot(data, visualRoot, bones, false, h, w);

            var mesh = new Mesh { name = goalkeeper ? "FML_Humanoid_GK_Mesh" : "FML_Humanoid_Player_Mesh" };
            mesh.SetVertices(data.Vertices);
            mesh.SetUVs(0, data.Uvs);
            mesh.boneWeights = data.Weights.ToArray();

            var bindposes = new Matrix4x4[bones.Length];
            var rootLocalToWorld = visualRoot.localToWorldMatrix;
            for (var i = 0; i < bones.Length; i++)
                bindposes[i] = bones[i].worldToLocalMatrix * rootLocalToWorld;
            mesh.bindposes = bindposes;

            mesh.subMeshCount = SubmeshCount;
            for (var s = 0; s < SubmeshCount; s++)
                mesh.SetTriangles(data.SubTris[s], s);

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildTorso(MeshBuilderData data, float h, float w)
        {
            // Y coordinates in VisualRoot space: hips=0.94h, spine=1.08h, chest=1.30h, shoulders=1.47h
            var ys = new[] { 0.90f * h, 1.00f * h, 1.11f * h, 1.24f * h, 1.37f * h, 1.46f * h, 1.50f * h };
            var rx = new[] { 0.175f * w, 0.165f * w, 0.178f * w, 0.205f * w, 0.228f * w, 0.215f * w, 0.115f * w };
            var rz = new[] { 0.115f * w, 0.110f * w, 0.118f * w, 0.132f * w, 0.138f * w, 0.120f * w, 0.085f * w };
            var b0 = new[] { BoneHips, BoneSpine, BoneSpine, BoneChest, BoneChest, BoneChest, BoneNeck };
            var b1 = new[] { BoneSpine, BoneHips, BoneChest, BoneSpine, BoneChest, BoneNeck, BoneChest };
            var w0 = new[] { 0.72f, 0.65f, 0.62f, 0.78f, 1.0f, 0.85f, 0.70f };

            const int sides = 18;
            var ringStart = new int[ys.Length];

            for (var r = 0; r < ys.Length; r++)
            {
                ringStart[r] = data.Vertices.Count;
                for (var s = 0; s < sides; s++)
                {
                    var ang = s * Mathf.PI * 2f / sides;
                    var cos = Mathf.Cos(ang);
                    var sin = Mathf.Sin(ang);
                    // Subtle chest pec contour on upper-front & back lats
                    var pecBoost = (r == 3 || r == 4) && sin > 0.15f ? 0.012f * w * sin : 0f;
                    var collarDip = r == ys.Length - 1 && sin > 0.35f ? -0.032f * h * sin : 0f;
                    var pos = new Vector3(cos * rx[r], ys[r] + collarDip, sin * (rz[r] + pecBoost));

                    data.Vertices.Add(pos);
                    data.Uvs.Add(new Vector2(s / (float)sides, r / (float)(ys.Length - 1)));
                    data.Weights.Add(MakeWeight2(b0[r], w0[r], b1[r], 1f - w0[r]));
                }
            }

            for (var r = 0; r < ys.Length - 1; r++)
            {
                var sub = r == ys.Length - 2 ? SubTrim : SubShirt;
                ConnectRings(data.SubTris[sub], ringStart[r], ringStart[r + 1], sides);
            }

            CapRing(data, ringStart[0], sides, new Vector3(0f, ys[0], 0f), MakeWeight(BoneHips, 1f), SubShirt, true);
            CapRing(data, ringStart[ys.Length - 1], sides, new Vector3(0f, ys[ys.Length - 1], 0f), MakeWeight(BoneNeck, 1f), SubTrim, false);
        }

        private static void BuildShortsPelvis(MeshBuilderData data, float h, float w)
        {
            var ys = new[] { 0.78f * h, 0.86f * h, 0.94f * h };
            var rx = new[] { 0.185f * w, 0.192f * w, 0.182f * w };
            var rz = new[] { 0.125f * w, 0.130f * w, 0.122f * w };
            const int sides = 16;
            var ringStart = new int[ys.Length];

            for (var r = 0; r < ys.Length; r++)
            {
                ringStart[r] = data.Vertices.Count;
                for (var s = 0; s < sides; s++)
                {
                    var ang = s * Mathf.PI * 2f / sides;
                    data.Vertices.Add(new Vector3(Mathf.Cos(ang) * rx[r], ys[r], Mathf.Sin(ang) * rz[r]));
                    data.Uvs.Add(new Vector2(s / (float)sides, r / (float)(ys.Length - 1)));
                    data.Weights.Add(MakeWeight(BoneHips, 1f));
                }
            }

            for (var r = 0; r < ys.Length - 1; r++)
                ConnectRings(data.SubTris[SubShorts], ringStart[r], ringStart[r + 1], sides);
            CapRing(data, ringStart[0], sides, new Vector3(0f, ys[0], 0f), MakeWeight(BoneHips, 1f), SubShorts, true);
            CapRing(data, ringStart[ys.Length - 1], sides, new Vector3(0f, ys[ys.Length - 1], 0f), MakeWeight(BoneHips, 1f), SubShorts, false);
        }

        private static Vector3 BoneLocal(Transform visualRoot, Transform bone)
        {
            return visualRoot != null ? visualRoot.InverseTransformPoint(bone.position) : bone.position;
        }

        private static void BuildShortsLeg(MeshBuilderData data, Transform visualRoot, Transform legBone, int hipsIdx, int legIdx, float h, float w, float sideSign)
        {
            var legLocal = BoneLocal(visualRoot, legBone);
            var top = legLocal + new Vector3(sideSign * 0.01f * w, 0.04f * h, 0f);
            var mid = legLocal + new Vector3(0f, -0.09f * h, 0f);
            var cuff = legLocal + new Vector3(0f, -0.20f * h, 0f);

            var centers = new[] { cuff, mid, top };
            var rx = new[] { 0.102f * w, 0.106f * w, 0.112f * w };
            var rz = new[] { 0.106f * w, 0.110f * w, 0.115f * w };
            var weights = new[]
            {
                MakeWeight(legIdx, 1f),
                MakeWeight2(legIdx, 0.85f, hipsIdx, 0.15f),
                MakeWeight2(legIdx, 0.55f, hipsIdx, 0.45f)
            };

            const int sides = 12;
            var rings = new int[centers.Length];
            for (var r = 0; r < centers.Length; r++)
            {
                rings[r] = data.Vertices.Count;
                for (var s = 0; s < sides; s++)
                {
                    var ang = s * Mathf.PI * 2f / sides;
                    data.Vertices.Add(centers[r] + new Vector3(Mathf.Cos(ang) * rx[r], 0f, Mathf.Sin(ang) * rz[r]));
                    data.Uvs.Add(new Vector2(s / (float)sides, r / 2f));
                    data.Weights.Add(weights[r]);
                }
            }

            ConnectRings(data.SubTris[SubShorts], rings[0], rings[1], sides);
            ConnectRings(data.SubTris[SubShorts], rings[1], rings[2], sides);
        }

        private static void BuildNeck(MeshBuilderData data, Transform visualRoot, Transform neckBone, int chestIdx, int headIdx, float h, float w)
        {
            var neckLocal = BoneLocal(visualRoot, neckBone);
            var baseCenter = neckLocal + new Vector3(0f, -0.03f * h, 0f);
            var midCenter = neckLocal + new Vector3(0f, 0.045f * h, 0.005f);
            var topCenter = neckLocal + new Vector3(0f, 0.11f * h, 0.008f);

            var centers = new[] { baseCenter, midCenter, topCenter };
            var radii = new[] { 0.068f * w, 0.056f * w, 0.054f * w };
            var weights = new[]
            {
                MakeWeight2(BoneNeck, 0.65f, chestIdx, 0.35f),
                MakeWeight(BoneNeck, 1f),
                MakeWeight2(BoneNeck, 0.45f, headIdx, 0.55f)
            };

            const int sides = 12;
            var rings = new int[3];
            for (var r = 0; r < 3; r++)
            {
                rings[r] = data.Vertices.Count;
                for (var s = 0; s < sides; s++)
                {
                    var ang = s * Mathf.PI * 2f / sides;
                    data.Vertices.Add(centers[r] + new Vector3(Mathf.Cos(ang) * radii[r], 0f, Mathf.Sin(ang) * radii[r]));
                    data.Uvs.Add(new Vector2(s / (float)sides, r / 2f));
                    data.Weights.Add(weights[r]);
                }
            }

            ConnectRings(data.SubTris[SubSkin], rings[0], rings[1], sides);
            ConnectRings(data.SubTris[SubSkin], rings[1], rings[2], sides);
        }

        private static void BuildSculptedHead(MeshBuilderData data, Transform visualRoot, Transform headBone, float h, float w)
        {
            // Anatomical cranium + chin/jawline + nose projection + ears (all weighted to BoneHead)
            var origin = BoneLocal(visualRoot, headBone) + new Vector3(0f, 0.11f * h, 0.01f);
            var weight = MakeWeight(BoneHead, 1f);
            const int latSteps = 8;
            const int lonSteps = 18;
            var rx = 0.105f * Mathf.Lerp(1f, w, 0.35f);
            var ry = 0.132f * Mathf.Lerp(1f, h, 0.35f);
            var rz = 0.118f * Mathf.Lerp(1f, w, 0.35f);

            var rings = new int[latSteps + 1];
            for (var lat = 0; lat <= latSteps; lat++)
            {
                var v = lat / (float)latSteps;
                var phi = Mathf.Lerp(-Mathf.PI * 0.48f, Mathf.PI * 0.48f, v);
                var sinPhi = Mathf.Sin(phi);
                var cosPhi = Mathf.Cos(phi);

                // Taper lower jaw slightly narrower, broader cheekbones/temples
                var jawTaper = sinPhi < 0f ? Mathf.Lerp(1f, 0.72f, -sinPhi) : Mathf.Lerp(1f, 0.92f, sinPhi);
                rings[lat] = data.Vertices.Count;
                for (var lon = 0; lon < lonSteps; lon++)
                {
                    var ang = lon * Mathf.PI * 2f / lonSteps;
                    var cos = Mathf.Cos(ang);
                    var sin = Mathf.Sin(ang);

                    var noseOut = (lat == 3 || lat == 4) && sin > 0.88f ? 0.022f : 0f;
                    var chinFwd = lat == 1 && sin > 0.55f ? 0.014f : 0f;
                    var browOut = lat == 5 && sin > 0.65f ? 0.008f : 0f;
                    var earOut = (lat == 3 || lat == 4) && Mathf.Abs(cos) > 0.94f && sin > -0.25f && sin < 0.2f ? 0.016f : 0f;

                    var px = cos * (rx * cosPhi * jawTaper + earOut);
                    var py = sinPhi * ry;
                    var pz = sin * (rz * cosPhi * jawTaper + noseOut + chinFwd + browOut);

                    data.Vertices.Add(origin + new Vector3(px, py, pz));
                    data.Uvs.Add(new Vector2(lon / (float)lonSteps, v));
                    data.Weights.Add(weight);
                }
            }

            for (var lat = 0; lat < latSteps; lat++)
                ConnectRings(data.SubTris[SubSkin], rings[lat], rings[lat + 1], lonSteps);

            CapRing(data, rings[0], lonSteps, origin + new Vector3(0f, -ry, 0.01f), weight, SubSkin, true);
            CapRing(data, rings[latSteps], lonSteps, origin + new Vector3(0f, ry, 0f), weight, SubSkin, false);
        }

        private static void BuildSculptedHair(MeshBuilderData data, Transform visualRoot, Transform headBone, int hairVariant)
        {
            var origin = BoneLocal(visualRoot, headBone) + new Vector3(0f, 0.135f, -0.012f);
            var weight = MakeWeight(BoneHead, 1f);
            const int ringsCount = 4;
            const int sides = 16;
            var heightBoost = hairVariant == 2 ? 0.022f : hairVariant == 1 ? 0.010f : 0.004f;
            var ringStart = new int[ringsCount];

            for (var r = 0; r < ringsCount; r++)
            {
                var t = r / (float)(ringsCount - 1);
                var phi = Mathf.Lerp(0.02f, Mathf.PI * 0.45f, t);
                var cosPhi = Mathf.Cos(phi);
                var sinPhi = Mathf.Sin(phi);
                ringStart[r] = data.Vertices.Count;

                for (var s = 0; s < sides; s++)
                {
                    var ang = s * Mathf.PI * 2f / sides;
                    var cos = Mathf.Cos(ang);
                    var sin = Mathf.Sin(ang);
                    // Keep face front clear by raising hairline in front (+Z)
                    var frontLift = sin > 0.3f && r == 0 ? 0.042f * sin : 0f;
                    var backDrop = sin < -0.3f && r == 0 ? -0.048f * (-sin) : 0f;
                    var pos = origin + new Vector3(
                        cos * 0.112f * cosPhi,
                        sinPhi * (0.115f + heightBoost) + frontLift + backDrop,
                        sin * 0.124f * cosPhi);
                    data.Vertices.Add(pos);
                    data.Uvs.Add(new Vector2(s / (float)sides, t));
                    data.Weights.Add(weight);
                }
            }

            for (var r = 0; r < ringsCount - 1; r++)
                ConnectRings(data.SubTris[SubHair], ringStart[r], ringStart[r + 1], sides);
            CapRing(data, ringStart[ringsCount - 1], sides, origin + new Vector3(0f, 0.118f + heightBoost, 0f), weight, SubHair, false);
        }

        private static void BuildArm(MeshBuilderData data, Transform visualRoot, Transform[] bones, bool isLeft, float h, float w, bool goalkeeper)
        {
            var upperIdx = isLeft ? BoneLeftUpperArm : BoneRightUpperArm;
            var lowerIdx = isLeft ? BoneLeftLowerArm : BoneRightLowerArm;
            var handIdx = isLeft ? BoneLeftHand : BoneRightHand;

            var shoulderPos = BoneLocal(visualRoot, bones[upperIdx]);
            var elbowPos = BoneLocal(visualRoot, bones[lowerIdx]);
            var wristPos = BoneLocal(visualRoot, bones[handIdx]);
            var dirX = isLeft ? -1f : 1f;

            // Sleeve extends 72% down upper arm (deltoid -> mid bicep)
            var sleeveCenters = new[]
            {
                shoulderPos - new Vector3(dirX * 0.03f * w, 0f, 0f),
                Vector3.Lerp(shoulderPos, elbowPos, 0.35f),
                Vector3.Lerp(shoulderPos, elbowPos, 0.72f)
            };
            var sleeveRadii = new[] { 0.078f * w, 0.068f * w, 0.064f * w };
            var sleeveWeights = new[]
            {
                MakeWeight2(upperIdx, 0.65f, BoneChest, 0.35f),
                MakeWeight(upperIdx, 1f),
                MakeWeight(upperIdx, 1f)
            };

            const int sides = 10;
            var sleeveRings = new int[3];
            for (var r = 0; r < 3; r++)
            {
                sleeveRings[r] = AddRingAlongX(data, sleeveCenters[r], sleeveRadii[r], sleeveRadii[r] * 0.96f, sides, dirX, sleeveWeights[r], r / 2f);
            }
            ConnectRingsDirected(data.SubTris[SubShirt], sleeveRings[0], sleeveRings[1], sides, !isLeft);
            ConnectRingsDirected(data.SubTris[SubShirt], sleeveRings[1], sleeveRings[2], sides, !isLeft);

            // Bare Arm (lower bicep -> elbow -> forearm -> wrist)
            var armCenters = new[]
            {
                Vector3.Lerp(shoulderPos, elbowPos, 0.68f),
                elbowPos,
                Vector3.Lerp(elbowPos, wristPos, 0.45f),
                wristPos
            };
            var armRadii = new[] { 0.056f * w, 0.052f * w, 0.048f * w, 0.036f * w };
            var armWeights = new[]
            {
                MakeWeight(upperIdx, 1f),
                MakeWeight2(upperIdx, 0.5f, lowerIdx, 0.5f),
                MakeWeight(lowerIdx, 1f),
                MakeWeight2(lowerIdx, 0.7f, handIdx, 0.3f)
            };

            var armRings = new int[armCenters.Length];
            for (var r = 0; r < armCenters.Length; r++)
                armRings[r] = AddRingAlongX(data, armCenters[r], armRadii[r], armRadii[r] * 0.92f, sides, dirX, armWeights[r], r / 3f);

            for (var r = 0; r < armCenters.Length - 1; r++)
                ConnectRingsDirected(data.SubTris[SubSkin], armRings[r], armRings[r + 1], sides, !isLeft);

            // Hand or Padded Goalkeeper Glove
            var handSubmesh = goalkeeper ? SubTrim : SubSkin;
            var palmScale = goalkeeper ? 1.42f : 1f;
            var handTip = wristPos + new Vector3(dirX * 0.16f * palmScale, 0f, 0f);
            var palmMid = wristPos + new Vector3(dirX * 0.08f * palmScale, 0f, 0.01f);
            var hw = MakeWeight(handIdx, 1f);

            var r0 = AddRingAlongX(data, wristPos, 0.042f * palmScale, 0.026f * palmScale, sides, dirX, MakeWeight2(handIdx, 0.75f, lowerIdx, 0.25f), 0f);
            var r1 = AddRingAlongX(data, palmMid, 0.052f * palmScale, 0.024f * palmScale, sides, dirX, hw, 0.5f);
            var r2 = AddRingAlongX(data, handTip, 0.036f * palmScale, 0.018f * palmScale, sides, dirX, hw, 1f);

            ConnectRingsDirected(data.SubTris[handSubmesh], r0, r1, sides, !isLeft);
            ConnectRingsDirected(data.SubTris[handSubmesh], r1, r2, sides, !isLeft);
            CapRing(data, r2, sides, handTip + new Vector3(dirX * 0.012f, 0f, 0f), hw, handSubmesh, !isLeft);
        }

        private static void BuildLegAndBoot(MeshBuilderData data, Transform visualRoot, Transform[] bones, bool isLeft, float h, float w)
        {
            var upperIdx = isLeft ? BoneLeftUpperLeg : BoneRightUpperLeg;
            var lowerIdx = isLeft ? BoneLeftLowerLeg : BoneRightLowerLeg;
            var footIdx = isLeft ? BoneLeftFoot : BoneRightFoot;

            var hipPos = BoneLocal(visualRoot, bones[upperIdx]);
            var kneePos = BoneLocal(visualRoot, bones[lowerIdx]);
            var anklePos = BoneLocal(visualRoot, bones[footIdx]);

            const int sides = 12;

            // Thigh skin (under shorts down to knee)
            var thighStart = Vector3.Lerp(hipPos, kneePos, 0.35f);
            var thighMid = Vector3.Lerp(hipPos, kneePos, 0.72f);
            var t0 = AddRingAlongY(data, thighStart, 0.088f * w, 0.090f * w, sides, MakeWeight(upperIdx, 1f), 0f);
            var t1 = AddRingAlongY(data, thighMid, 0.076f * w, 0.078f * w, sides, MakeWeight(upperIdx, 1f), 0.5f);
            var t2 = AddRingAlongY(data, kneePos, 0.066f * w, 0.068f * w, sides, MakeWeight2(upperIdx, 0.5f, lowerIdx, 0.5f), 1f);
            ConnectRings(data.SubTris[SubSkin], t2, t1, sides);
            ConnectRings(data.SubTris[SubSkin], t1, t0, sides);

            // Calf Socks (knee -> shin bulge -> ankle)
            var shinTop = kneePos + new Vector3(0f, -0.04f * h, 0f);
            var calfBulge = Vector3.Lerp(kneePos, anklePos, 0.36f) + new Vector3(0f, 0f, -0.012f * w);
            var lowerShin = Vector3.Lerp(kneePos, anklePos, 0.74f);
            var sockAnkle = anklePos + new Vector3(0f, 0.02f * h, 0f);

            var s0 = AddRingAlongY(data, shinTop, 0.068f * w, 0.070f * w, sides, MakeWeight2(lowerIdx, 0.75f, upperIdx, 0.25f), 0f);
            var s1 = AddRingAlongY(data, calfBulge, 0.072f * w, 0.078f * w, sides, MakeWeight(lowerIdx, 1f), 0.35f);
            var s2 = AddRingAlongY(data, lowerShin, 0.056f * w, 0.060f * w, sides, MakeWeight(lowerIdx, 1f), 0.75f);
            var s3 = AddRingAlongY(data, sockAnkle, 0.048f * w, 0.052f * w, sides, MakeWeight2(lowerIdx, 0.6f, footIdx, 0.4f), 1f);

            ConnectRings(data.SubTris[SubSocks], s3, s2, sides);
            ConnectRings(data.SubTris[SubSocks], s2, s1, sides);
            ConnectRings(data.SubTris[SubSocks], s1, s0, sides);

            // Sculpted Football Boot (heel -> instep -> toe box) along Z
            var fw = MakeWeight(footIdx, 1f);
            var soleY = Mathf.Max(0.015f, anklePos.y - 0.065f * h);
            var heelCenter = new Vector3(anklePos.x, soleY + 0.045f, anklePos.z - 0.045f);
            var archCenter = new Vector3(anklePos.x, soleY + 0.038f, anklePos.z + 0.065f);
            var toeBallCenter = new Vector3(anklePos.x, soleY + 0.030f, anklePos.z + 0.165f);
            var toeTipCenter = new Vector3(anklePos.x, soleY + 0.022f, anklePos.z + 0.215f);

            var b0 = AddRingAlongZ(data, heelCenter, 0.048f * w, 0.052f, sides, fw, 0f);
            var b1 = AddRingAlongZ(data, archCenter, 0.052f * w, 0.046f, sides, fw, 0.35f);
            var b2 = AddRingAlongZ(data, toeBallCenter, 0.055f * w, 0.034f, sides, fw, 0.75f);
            var b3 = AddRingAlongZ(data, toeTipCenter, 0.036f * w, 0.020f, sides, fw, 1f);

            ConnectRings(data.SubTris[SubBoots], b1, b0, sides);
            ConnectRings(data.SubTris[SubBoots], b2, b1, sides);
            ConnectRings(data.SubTris[SubBoots], b3, b2, sides);
            CapRing(data, b0, sides, heelCenter + new Vector3(0f, 0f, -0.015f), fw, SubBoots, false);
            CapRing(data, b3, sides, toeTipCenter + new Vector3(0f, 0f, 0.015f), fw, SubBoots, true);
        }

        private static int AddRingAlongY(MeshBuilderData data, Vector3 center, float rx, float rz, int sides, BoneWeight weight, float uvY)
        {
            var start = data.Vertices.Count;
            for (var s = 0; s < sides; s++)
            {
                var ang = s * Mathf.PI * 2f / sides;
                data.Vertices.Add(center + new Vector3(Mathf.Cos(ang) * rx, 0f, Mathf.Sin(ang) * rz));
                data.Uvs.Add(new Vector2(s / (float)sides, uvY));
                data.Weights.Add(weight);
            }
            return start;
        }

        private static int AddRingAlongZ(MeshBuilderData data, Vector3 center, float rx, float ry, int sides, BoneWeight weight, float uvY)
        {
            var start = data.Vertices.Count;
            for (var s = 0; s < sides; s++)
            {
                var ang = s * Mathf.PI * 2f / sides;
                data.Vertices.Add(center + new Vector3(Mathf.Cos(ang) * rx, Mathf.Sin(ang) * ry, 0f));
                data.Uvs.Add(new Vector2(s / (float)sides, uvY));
                data.Weights.Add(weight);
            }
            return start;
        }

        private static int AddRingAlongX(MeshBuilderData data, Vector3 center, float ry, float rz, int sides, float dirX, BoneWeight weight, float uvY)
        {
            var start = data.Vertices.Count;
            for (var s = 0; s < sides; s++)
            {
                var ang = s * Mathf.PI * 2f / sides;
                data.Vertices.Add(center + new Vector3(0f, Mathf.Cos(ang) * ry, Mathf.Sin(ang) * rz * dirX));
                data.Uvs.Add(new Vector2(s / (float)sides, uvY));
                data.Weights.Add(weight);
            }
            return start;
        }

        private static void ConnectRingsDirected(List<int> tris, int ringA, int ringB, int sides, bool reverseWinding)
        {
            if (reverseWinding)
                ConnectRings(tris, ringB, ringA, sides);
            else
                ConnectRings(tris, ringA, ringB, sides);
        }

        private static void ConnectRings(List<int> tris, int lowerRing, int upperRing, int sides)
        {
            for (var s = 0; s < sides; s++)
            {
                var next = (s + 1) % sides;
                var l0 = lowerRing + s;
                var l1 = lowerRing + next;
                var u0 = upperRing + s;
                var u1 = upperRing + next;
                tris.Add(l0);
                tris.Add(u0);
                tris.Add(u1);
                tris.Add(l0);
                tris.Add(u1);
                tris.Add(l1);
            }
        }

        private static void CapRing(MeshBuilderData data, int ringStart, int sides, Vector3 capCenter, BoneWeight weight, int submesh, bool flipWinding)
        {
            var centerIdx = data.Vertices.Count;
            data.Vertices.Add(capCenter);
            data.Uvs.Add(new Vector2(0.5f, flipWinding ? 0f : 1f));
            data.Weights.Add(weight);

            var tris = data.SubTris[submesh];
            for (var s = 0; s < sides; s++)
            {
                var next = (s + 1) % sides;
                if (flipWinding)
                {
                    tris.Add(centerIdx);
                    tris.Add(ringStart + s);
                    tris.Add(ringStart + next);
                }
                else
                {
                    tris.Add(centerIdx);
                    tris.Add(ringStart + next);
                    tris.Add(ringStart + s);
                }
            }
        }

        private static BoneWeight MakeWeight(int bone0, float weight0)
        {
            return new BoneWeight { boneIndex0 = bone0, weight0 = weight0 };
        }

        private static BoneWeight MakeWeight2(int bone0, float weight0, int bone1, float weight1)
        {
            return new BoneWeight
            {
                boneIndex0 = bone0,
                weight0 = weight0,
                boneIndex1 = bone1,
                weight1 = weight1
            };
        }
    }
}
