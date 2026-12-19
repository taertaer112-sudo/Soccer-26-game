using System;
using System.Collections.Generic;
using FC2026.Core;
using FC2026.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace FC2026.Tests.EditMode
{
    public sealed class GraphicsUpgradeTests
    {
        private readonly List<UnityEngine.Object> createdObjects = new();
        private MobileQualityTier previousTier;
        private bool previousMuted;
        private int previousCameraMode;

        [SetUp]
        public void SetUp()
        {
            previousTier = MatchGraphicsQuality.ActiveTier;
            previousMuted = MatchAudioManager.IsMuted;
            previousCameraMode = PlayerPrefs.GetInt("fml.camera.mode", 0);
        }

        [TearDown]
        public void TearDown()
        {
            MatchGraphicsQuality.SetTier(previousTier, true);
            MatchAudioManager.SetMuted(previousMuted);
            PlayerPrefs.SetInt("fml.camera.mode", previousCameraMode);
            PlayerPrefs.Save();

            for (var i = createdObjects.Count - 1; i >= 0; i--)
            {
                var obj = createdObjects[i];
                if (obj != null)
                    UnityEngine.Object.DestroyImmediate(obj);
            }
            createdObjects.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                createdObjects.Add(obj);
            return obj;
        }

        [Test]
        public void MobileQualityPresetsConfigureFrameRateAndPostProcessing()
        {
            MatchGraphicsQuality.SetTier(MobileQualityTier.Low, false);
            Assert.That(MatchGraphicsQuality.ActiveTier, Is.EqualTo(MobileQualityTier.Low));
            Assert.That(MatchGraphicsQuality.TargetFrameRateFor(MobileQualityTier.Low), Is.EqualTo(30));
            Assert.That(MatchGraphicsQuality.ShouldEnablePostProcessing(), Is.False);
            Assert.That(MatchGraphicsQuality.CrowdDensitySubstep(), Is.EqualTo(2));

            MatchGraphicsQuality.SetTier(MobileQualityTier.Balanced, false);
            Assert.That(MatchGraphicsQuality.ActiveTier, Is.EqualTo(MobileQualityTier.Balanced));
            Assert.That(MatchGraphicsQuality.ShouldEnablePostProcessing(), Is.True);
            Assert.That(MatchGraphicsQuality.CrowdDensitySubstep(), Is.EqualTo(1));

            MatchGraphicsQuality.SetTier(MobileQualityTier.High60, false);
            Assert.That(MatchGraphicsQuality.ActiveTier, Is.EqualTo(MobileQualityTier.High60));
            Assert.That(MatchGraphicsQuality.TargetFrameRateFor(MobileQualityTier.High60), Is.EqualTo(60));
            Assert.That(MatchGraphicsQuality.ShouldEnablePostProcessing(), Is.True);
        }

        [Test]
        public void RuntimeMaterialUtilityCreatesValidNonMagentaMaterials()
        {
            RuntimeMaterialUtility.ClearShaderCache();
            var lit = Track(RuntimeMaterialUtility.CreateLitMaterial(new Color(0.15f, 0.45f, 0.85f), 0.35f));
            var simpleLit = Track(RuntimeMaterialUtility.CreateSimpleLitMaterial(new Color(0.8f, 0.25f, 0.2f), 0.22f));
            var unlit = Track(RuntimeMaterialUtility.CreateUnlitMaterial(Color.white));

            Assert.That(lit, Is.Not.Null);
            Assert.That(simpleLit, Is.Not.Null);
            Assert.That(unlit, Is.Not.Null);
            Assert.That(lit.shader, Is.Not.Null);
            Assert.That(simpleLit.shader, Is.Not.Null);
            Assert.That(unlit.shader, Is.Not.Null);
            Assert.That(lit.shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"));
            Assert.That(unlit.shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"));
        }

        [Test]
        public void ProceduralHumanoidRigBuildsSkinnedMeshAndHumanoidAvatarWithoutPrimitives()
        {
            var playerObj = Track(new GameObject("TestPlayer"));
            playerObj.transform.position = new Vector3(14.5f, 0f, -26.2f);
            playerObj.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
            playerObj.AddComponent<Rigidbody>();
            playerObj.AddComponent<CapsuleCollider>();
            var rig = playerObj.AddComponent<ProceduralHumanoidRig>();
            var motion = playerObj.AddComponent<FootballMotionAnimator>();

            var shirt = Track(RuntimeMaterialUtility.CreateLitMaterial(new Color(0.78f, 0.12f, 0.16f), 0.24f));
            var shorts = Track(RuntimeMaterialUtility.CreateLitMaterial(Color.white, 0.22f));
            var skin = Track(RuntimeMaterialUtility.CreateLitMaterial(new Color(0.75f, 0.56f, 0.42f), 0.28f));
            var hair = Track(RuntimeMaterialUtility.CreateLitMaterial(new Color(0.12f, 0.08f, 0.05f), 0.42f));
            var socks = Track(RuntimeMaterialUtility.CreateLitMaterial(new Color(0.78f, 0.12f, 0.16f), 0.20f));
            var boots = Track(RuntimeMaterialUtility.CreateLitMaterial(new Color(0.08f, 0.09f, 0.12f), 0.55f));

            rig.Build(shirt, shorts, skin, hair, socks, boots, 1.02f, 1.0f, false, false, 1, 1, 0, 10);

            Assert.That(rig.IsReady, Is.True);
            Assert.That(rig.CharacterRenderer, Is.Not.Null);
            var mesh = rig.CharacterRenderer.sharedMesh;
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.subMeshCount, Is.EqualTo(7));
            Assert.That(mesh.vertexCount, Is.GreaterThan(400));
            Assert.That(rig.CharacterRenderer.bones.Length, Is.EqualTo(17));

            // Regression check: all bone-generated vertices must reside in VisualRoot local space even when spawned away from origin
            Assert.That(Mathf.Abs(mesh.bounds.center.x), Is.LessThan(0.25f));
            Assert.That(Mathf.Abs(mesh.bounds.center.z), Is.LessThan(0.25f));
            Assert.That(mesh.bounds.size.x, Is.LessThan(2.2f));
            Assert.That(mesh.bounds.size.y, Is.InRange(1.4f, 2.3f));
            Assert.That(mesh.bounds.size.z, Is.LessThan(1.0f));

            Assert.That(rig.HumanoidAnimator, Is.Not.Null);
            Assert.That(rig.HumanoidAvatar, Is.Not.Null);
            Assert.That(rig.HumanoidAvatar.isValid, Is.True);
            Assert.That(rig.HumanoidAvatar.isHuman, Is.True);

            // Confirm no legacy primitive body parts exist
            Assert.That(playerObj.transform.Find("Visual Rig/3D Body"), Is.Null);
            Assert.That(playerObj.transform.Find("Visual Rig/Shorts"), Is.Null);
            Assert.That(playerObj.transform.Find("Visual Rig/Head"), Is.Null);
            Assert.That(playerObj.transform.Find("Visual Rig/Chest/Back Number"), Is.Null);
            Assert.That(rig.Chest.Find("Back Number"), Is.Not.Null);

            motion.Configure(false, 0.5f);
            motion.TriggerCelebration(0);
            Assert.That(motion.IsCelebrating, Is.True);
            Assert.That(Enum.IsDefined(typeof(PlayerAnimationState), PlayerAnimationState.Sprint), Is.True);
            Assert.That(Enum.IsDefined(typeof(PlayerAnimationState), PlayerAnimationState.Pass), Is.True);
            Assert.That(Enum.IsDefined(typeof(PlayerAnimationState), PlayerAnimationState.Shoot), Is.True);
            Assert.That(Enum.IsDefined(typeof(PlayerAnimationState), PlayerAnimationState.Tackle), Is.True);
            Assert.That(Enum.IsDefined(typeof(PlayerAnimationState), PlayerAnimationState.Celebrate), Is.True);
        }

        [Test]
        public void BroadcastCameraControllerCyclesAllThreeModes()
        {
            var camObj = Track(new GameObject("TestMatchCamera"));
            camObj.AddComponent<Camera>();
            var controller = camObj.AddComponent<BroadcastCameraController>();

            controller.SetCameraMode(MatchCameraMode.Broadcast, false);
            Assert.That(controller.CurrentMode, Is.EqualTo(MatchCameraMode.Broadcast));
            Assert.That(controller.CurrentModeLabel, Is.EqualTo("BROADCAST"));

            var next1 = controller.CycleCameraMode();
            Assert.That(next1, Is.EqualTo(MatchCameraMode.Tactical));
            Assert.That(controller.CurrentModeLabel, Is.EqualTo("TACTICAL"));

            var next2 = controller.CycleCameraMode();
            Assert.That(next2, Is.EqualTo(MatchCameraMode.Touchline));
            Assert.That(controller.CurrentModeLabel, Is.EqualTo("TOUCHLINE"));

            var next3 = controller.CycleCameraMode();
            Assert.That(next3, Is.EqualTo(MatchCameraMode.Broadcast));
        }

        [Test]
        public void MatchAudioManagerGeneratesProceduralClipsAndTogglesMute()
        {
            var audioRoot = Track(new GameObject("AudioTestRoot"));
            var manager = MatchAudioManager.EnsureOn(audioRoot.transform);

            Assert.That(manager, Is.Not.Null);
            Assert.That(manager.HasGeneratedClips, Is.True);

            manager.StartCrowdAmbience();
            manager.PlayWhistle(false);
            manager.PlayKick(false, 0.7f);
            manager.PlayKick(true, 1.0f);
            manager.PlayTackle();
            manager.PlayGoalpostHit();
            manager.PlayGoalCelebration();

            var wasMuted = MatchAudioManager.IsMuted;
            var toggled = MatchAudioManager.ToggleMute();
            Assert.That(toggled, Is.EqualTo(!wasMuted));
            Assert.That(MatchAudioManager.IsMuted, Is.EqualTo(toggled));
        }

        [Test]
        public void StadiumPresentationBuildsGrassStandCrowdAndFloodlights()
        {
            var stadiumRoot = Track(new GameObject("StadiumTestRoot"));
            var grassMat = Track(StadiumPresentation.CreateGrassMaterial());
            Assert.That(grassMat, Is.Not.Null);
            Assert.That(grassMat.mainTexture, Is.Not.Null);

            var concrete = Track(RuntimeMaterialUtility.CreateSimpleLitMaterial(new Color(0.18f, 0.21f, 0.26f), 0.14f));
            var seat = Track(StadiumPresentation.CreateCrowdMaterial(Color.red, Color.white));
            var metal = Track(StadiumPresentation.CreateMetalMaterial());
            var glow = Track(StadiumPresentation.CreateFloodlightMaterial());

            StadiumPresentation.CreateStadiumStandWithCrowd(
                stadiumRoot.transform,
                "Test North Stand",
                new Vector3(0f, 0f, 67f),
                new Vector3(82f, 12f, 16f),
                Color.red,
                Color.white,
                concrete,
                seat,
                metal,
                concrete);

            var crowdObj = stadiumRoot.transform.Find("Test North Stand/Test North Stand 3D Crowd");
            Assert.That(crowdObj, Is.Not.Null);
            var crowdMesh = crowdObj.GetComponent<MeshFilter>()?.sharedMesh;
            Assert.That(crowdMesh, Is.Not.Null);
            Assert.That(crowdMesh.subMeshCount, Is.EqualTo(4));
            Assert.That(crowdMesh.vertexCount, Is.GreaterThan(100));
            Assert.That(crowdObj.GetComponent<CrowdWaveAnimator>(), Is.Not.Null);

            StadiumPresentation.CreateDetailedFloodlightTowers(stadiumRoot.transform, metal, glow);
            for (var i = 1; i <= 4; i++)
                Assert.That(stadiumRoot.transform.Find($"Floodlight Tower {i}"), Is.Not.Null);
        }
    }
}
