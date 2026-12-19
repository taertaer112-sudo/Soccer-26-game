using FC2026.Core;
using UnityEngine;

namespace FC2026.Gameplay
{
    public static class FootballVisualFactory
    {
        public static FootballMotionAnimator EnsureAnimatedRig(
            GameObject player,
            bool goalkeeper,
            float styleSeed,
            bool useOwnerFace = false,
            int skinTone = -1,
            int hairColor = -1,
            int faceVariant = -1,
            Material shirtOverride = null,
            Material shortsOverride = null,
            int shirtNumber = -1)
        {
            var existingMotion = player.GetComponent<FootballMotionAnimator>();
            var existingRig = player.GetComponent<ProceduralHumanoidRig>();
            if (existingMotion != null && existingRig != null && existingRig.IsReady)
            {
                existingMotion.Configure(goalkeeper, styleSeed);
                return existingMotion;
            }

            var controller = player.GetComponent<FootballPlayerController>();
            var capsule = player.GetComponent<CapsuleCollider>();
            var heightScale = capsule != null ? Mathf.Clamp(capsule.height / 1.82f, 0.88f, 1.18f) : 1f;
            var widthScale = capsule != null ? Mathf.Clamp(capsule.radius / 0.31f, 0.82f, 1.18f) : 1f;

            var shirt = shirtOverride ?? controller?.ShirtMaterial ?? CreateMaterial(new Color(0.85f, 0.86f, 0.9f), 0.32f);
            var shorts = shortsOverride ?? controller?.ShortsMaterial ?? CreateMaterial(new Color(0.08f, 0.1f, 0.18f), 0.28f);
            var resolvedNumber = shirtNumber > 0 ? shirtNumber : (controller != null ? controller.ShirtNumber : -1);
            var skin = CreateMaterial(new Color(0.64f, 0.42f, 0.28f), 0.34f);
            var hair = CreateMaterial(new Color(0.035f, 0.025f, 0.02f), 0.45f);
            var socks = goalkeeper ? shirt : shorts;
            var bootsColor = styleSeed > 0.72f
                ? new Color(0.90f, 0.32f, 0.08f)
                : styleSeed > 0.38f
                    ? new Color(0.94f, 0.95f, 0.98f)
                    : new Color(0.04f, 0.05f, 0.08f);
            var boots = CreateMaterial(bootsColor, 0.58f);

            var rig = existingRig ?? player.AddComponent<ProceduralHumanoidRig>();
            if (!rig.IsReady)
            {
                rig.Build(
                    shirt,
                    shorts,
                    skin,
                    hair,
                    socks,
                    boots,
                    heightScale,
                    widthScale,
                    goalkeeper,
                    useOwnerFace,
                    skinTone,
                    hairColor,
                    faceVariant,
                    resolvedNumber);
            }

            var motion = existingMotion ?? player.AddComponent<FootballMotionAnimator>();
            motion.Configure(goalkeeper, styleSeed);
            return motion;
        }

        public static FootballMotionAnimator EnsureGeneratedPlayerRig(GameObject player, bool goalkeeper, float styleSeed,
            int skinTone = -1, int hairColor = -1, int faceVariant = -1)
        {
            return EnsureAnimatedRig(player, goalkeeper, styleSeed, true, skinTone, hairColor, faceVariant);
        }

        private static Material CreateMaterial(Color color, float smoothness)
        {
            return RuntimeMaterialUtility.CreateLitMaterial(color, smoothness);
        }
    }
}
