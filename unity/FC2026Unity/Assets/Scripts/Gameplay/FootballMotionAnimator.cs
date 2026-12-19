using UnityEngine;

namespace FC2026.Gameplay
{
    public enum PlayerAnimationState
    {
        Idle,
        Run,
        Sprint,
        Pass,
        Shoot,
        Tackle,
        Celebrate,
        Header,
        Dive,
        ThrowIn,
        OffBalance
    }

    [RequireComponent(typeof(Rigidbody), typeof(ProceduralHumanoidRig))]
    public sealed class FootballMotionAnimator : MonoBehaviour
    {
        private const float KickDuration = 0.48f;
        private const float TackleDuration = 0.72f;
        private const float CelebrationDuration = 2.6f;
        private const float DiveDuration = 0.82f;
        private const float HeaderDuration = 0.56f;
        private const float OffBalanceDuration = 0.48f;
        private const float ThrowInDuration = 0.9f;

        private Rigidbody body;
        private ProceduralHumanoidRig rig;
        private FootballPlayerController playerController;
        private float turnLean;
        private float locomotionPhase;
        private float kickTimer;
        private float tackleTimer;
        private float celebrationTimer;
        private float diveTimer;
        private float headerTimer;
        private float offBalanceTimer;
        private float throwInTimer;
        private float offBalanceSide = 1f;
        private float kickIntensity = 1f;
        private float diveSide = 1f;
        private float cadence = 1f;
        private float strideScale = 1f;
        private float forwardLean = 1f;
        private int celebrationStyle;
        private bool kickWithLeftFoot;
        private bool kickIsPass;
        private bool goalkeeper;

        public PlayerAnimationState CurrentState { get; private set; } = PlayerAnimationState.Idle;
        public bool IsCelebrating => celebrationTimer > 0f;
        public bool IsDiving => diveTimer > 0f;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            rig = GetComponent<ProceduralHumanoidRig>();
            playerController = GetComponent<FootballPlayerController>();
        }

        public void Configure(bool isGoalkeeper, float styleSeed = 0.5f)
        {
            goalkeeper = isGoalkeeper;
            var seed = Mathf.Repeat(styleSeed, 1f);
            cadence = Mathf.Lerp(0.92f, 1.12f, seed);
            strideScale = Mathf.Lerp(0.92f, 1.12f, 1f - seed * 0.55f);
            forwardLean = Mathf.Lerp(0.84f, 1.16f, seed);
            celebrationStyle = Mathf.FloorToInt(seed * 4f) % 4;
        }

        private void LateUpdate()
        {
            if (rig == null)
                rig = GetComponent<ProceduralHumanoidRig>();
            if (body == null)
                body = GetComponent<Rigidbody>();
            if (playerController == null)
                playerController = GetComponent<FootballPlayerController>();

            if (rig == null || !rig.IsReady || body == null)
                return;

            rig.SetSelectedIndicator(playerController != null && playerController.IsUserControlled);

            kickTimer = Mathf.Max(0f, kickTimer - Time.deltaTime);
            tackleTimer = Mathf.Max(0f, tackleTimer - Time.deltaTime);
            celebrationTimer = Mathf.Max(0f, celebrationTimer - Time.deltaTime);
            diveTimer = Mathf.Max(0f, diveTimer - Time.deltaTime);
            headerTimer = Mathf.Max(0f, headerTimer - Time.deltaTime);
            offBalanceTimer = Mathf.Max(0f, offBalanceTimer - Time.deltaTime);
            throwInTimer = Mathf.Max(0f, throwInTimer - Time.deltaTime);

            var horizontalVelocity = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            var speed = horizontalVelocity.magnitude;
            var speed01 = Mathf.Clamp01(speed / 9.5f);
            var localVelocity = transform.InverseTransformDirection(horizontalVelocity);
            turnLean = Mathf.Clamp(localVelocity.x / Mathf.Max(3.5f, speed), -1f, 1f);
            locomotionPhase += Time.deltaTime * Mathf.Lerp(2.2f, 10.6f, speed01) * cadence;

            ApplyBasePose(speed01);

            if (celebrationTimer > 0f)
            {
                CurrentState = PlayerAnimationState.Celebrate;
                ApplyCelebration();
            }
            else if (diveTimer > 0f)
            {
                CurrentState = PlayerAnimationState.Dive;
                ApplyGoalkeeperDive();
            }
            else if (throwInTimer > 0f)
            {
                CurrentState = PlayerAnimationState.ThrowIn;
                ApplyThrowIn();
            }
            else if (tackleTimer > 0f)
            {
                CurrentState = PlayerAnimationState.Tackle;
                ApplyTackle();
            }
            else if (headerTimer > 0f)
            {
                CurrentState = PlayerAnimationState.Header;
                ApplyHeader();
            }
            else if (offBalanceTimer > 0f)
            {
                CurrentState = PlayerAnimationState.OffBalance;
                ApplyOffBalance();
            }
            else if (kickTimer > 0f)
            {
                CurrentState = kickIsPass ? PlayerAnimationState.Pass : PlayerAnimationState.Shoot;
                ApplyKick();
            }
            else
            {
                CurrentState = speed01 < 0.035f
                    ? PlayerAnimationState.Idle
                    : speed01 >= 0.58f
                        ? PlayerAnimationState.Sprint
                        : PlayerAnimationState.Run;
                ApplyLocomotion(speed01, turnLean, playerController != null && playerController.HasBall);
            }
        }

        private void ApplyBasePose(float speed01)
        {
            var breath = Mathf.Sin(Time.time * 2.1f) * 0.008f;
            var bob = speed01 > 0.05f ? Mathf.Abs(Mathf.Sin(locomotionPhase * 2f)) * 0.035f * speed01 : breath;

            rig.VisualRoot.localPosition = new Vector3(0f, bob, 0f);
            rig.VisualRoot.localRotation = Quaternion.identity;
            rig.Hips.localRotation = Quaternion.identity;
            rig.Spine.localRotation = Quaternion.identity;
            rig.Chest.localRotation = Quaternion.identity;
            if (rig.Neck != null)
                rig.Neck.localRotation = Quaternion.identity;
            rig.Head.localRotation = Quaternion.identity;

            SetLeftArm(0f, 6f, 12f);
            SetRightArm(0f, 6f, 12f);

            rig.LeftUpperLeg.localRotation = Quaternion.identity;
            rig.LeftLowerLeg.localRotation = Quaternion.identity;
            rig.RightUpperLeg.localRotation = Quaternion.identity;
            rig.RightLowerLeg.localRotation = Quaternion.identity;
            rig.LeftFoot.localRotation = Quaternion.identity;
            rig.RightFoot.localRotation = Quaternion.identity;
        }

        private void ApplyLocomotion(float speed01, float lateralLean, bool carryingBall)
        {
            if (speed01 < 0.035f)
            {
                var idleSway = Mathf.Sin(Time.time * 1.35f + locomotionPhase) * 1.6f;
                rig.Hips.localRotation = Quaternion.Euler(0f, idleSway * 0.35f, idleSway);
                rig.Chest.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.6f) * 1.4f, 0f, -idleSway * 0.3f);
                SetLeftArm(Mathf.Sin(Time.time * 1.4f) * 2f, 5f, 14f);
                SetRightArm(-Mathf.Sin(Time.time * 1.4f) * 2f, 5f, 14f);

                var ball = BallController.Instance;
                if (ball != null)
                {
                    var localBall = transform.InverseTransformPoint(ball.Position);
                    var gazeYaw = Mathf.Clamp(Mathf.Atan2(localBall.x, Mathf.Max(0.1f, localBall.z)) * Mathf.Rad2Deg, -28f, 28f);
                    rig.Head.localRotation = Quaternion.Euler(0f, gazeYaw * 0.35f, 0f);
                }
                return;
            }

            var cycle = Mathf.Sin(locomotionPhase);
            var opposite = Mathf.Sin(locomotionPhase + Mathf.PI);
            var sprint = Mathf.InverseLerp(0.45f, 1f, speed01);
            var stride = (Mathf.Lerp(16f, 46f, speed01) + sprint * 8f) * strideScale;
            var armSwing = Mathf.Lerp(14f, 42f, speed01) * (carryingBall ? 0.78f : 1f);
            var knee = Mathf.Max(0f, -cycle) * Mathf.Lerp(10f, 44f, speed01);
            var otherKnee = Mathf.Max(0f, -opposite) * Mathf.Lerp(10f, 44f, speed01);
            var turnAngle = lateralLean * Mathf.Lerp(3f, 13f, speed01);
            var armSpread = carryingBall ? 13f : 6f;

            rig.VisualRoot.localRotation = Quaternion.Euler(sprint * 3.2f, 0f, -turnAngle * 0.32f);
            rig.LeftUpperLeg.localRotation = Quaternion.Euler(cycle * stride, 0f, 0f);
            rig.RightUpperLeg.localRotation = Quaternion.Euler(opposite * stride, 0f, 0f);
            rig.LeftLowerLeg.localRotation = Quaternion.Euler(knee, 0f, 0f);
            rig.RightLowerLeg.localRotation = Quaternion.Euler(otherKnee, 0f, 0f);

            var leftFootFlex = Mathf.Lerp(-8f, 18f, Mathf.Max(0f, cycle)) - Mathf.Max(0f, -cycle) * 7f;
            var rightFootFlex = Mathf.Lerp(-8f, 18f, Mathf.Max(0f, opposite)) - Mathf.Max(0f, -opposite) * 7f;
            rig.LeftFoot.localRotation = Quaternion.Euler(leftFootFlex, 0f, -turnAngle * 0.08f);
            rig.RightFoot.localRotation = Quaternion.Euler(rightFootFlex, 0f, -turnAngle * 0.08f);

            SetLeftArm(opposite * armSwing, armSpread, 24f + Mathf.Abs(cycle) * 28f + sprint * 22f);
            SetRightArm(cycle * armSwing, armSpread, 24f + Mathf.Abs(opposite) * 28f + sprint * 22f);

            rig.Hips.localRotation = Quaternion.Euler(0f, cycle * 4.5f * speed01, -turnAngle * 0.24f);
            rig.Chest.localRotation = Quaternion.Euler(Mathf.Lerp(3f, 13f, speed01) * forwardLean, -cycle * 4f,
                -turnAngle * (carryingBall ? 0.9f : 0.72f));
            rig.Head.localRotation = Quaternion.Euler(-Mathf.Lerp(1f, 6f, speed01), cycle * 1.5f, -turnAngle * 0.28f);
        }

        private void ApplyHeader()
        {
            var progress = 1f - headerTimer / HeaderDuration;
            var contact = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);
            rig.VisualRoot.localPosition = new Vector3(0f, contact * 0.34f, 0f);
            rig.Hips.localRotation = Quaternion.Euler(-3f * contact, 0f, 0f);
            rig.Spine.localRotation = Quaternion.Euler(-15f * contact, 0f, 0f);
            rig.Chest.localRotation = Quaternion.Euler(-10f * contact, 0f, 0f);
            rig.Head.localRotation = Quaternion.Euler(18f * contact, 0f, 0f);
            SetLeftArm(-14f * contact, 18f * contact, 32f);
            SetRightArm(-14f * contact, 18f * contact, 32f);
        }

        private void ApplyOffBalance()
        {
            var progress = 1f - offBalanceTimer / OffBalanceDuration;
            var sway = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);
            rig.VisualRoot.localRotation = Quaternion.Euler(-5f * sway, 0f, -offBalanceSide * 11f * sway);
            rig.Hips.localRotation = Quaternion.Euler(2f * sway, 0f, offBalanceSide * 8f * sway);
            rig.Spine.localRotation = Quaternion.Euler(-7f * sway, 0f, -offBalanceSide * 6f * sway);
            SetLeftArm(-10f * sway, 24f * sway, 24f);
            SetRightArm(-10f * sway, 24f * sway, 24f);
            rig.LeftUpperLeg.localRotation = Quaternion.Euler(12f * sway, 0f, -4f * sway);
            rig.RightUpperLeg.localRotation = Quaternion.Euler(-7f * sway, 0f, 4f * sway);
        }

        private void ApplyKick()
        {
            var t = 1f - kickTimer / KickDuration;
            var windup = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.38f));
            var strike = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.32f) / 0.42f));
            var recovery = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.72f) / 0.28f));
            var angle = Mathf.Lerp(0f, 38f * kickIntensity, windup);
            angle = Mathf.Lerp(angle, -72f * kickIntensity, strike);
            angle = Mathf.Lerp(angle, -6f, recovery);

            var kickingUpper = kickWithLeftFoot ? rig.LeftUpperLeg : rig.RightUpperLeg;
            var kickingLower = kickWithLeftFoot ? rig.LeftLowerLeg : rig.RightLowerLeg;
            var supportUpper = kickWithLeftFoot ? rig.RightUpperLeg : rig.LeftUpperLeg;
            var kickingFoot = kickWithLeftFoot ? rig.LeftFoot : rig.RightFoot;

            kickingUpper.localRotation = Quaternion.Euler(angle, 0f, 0f);
            kickingLower.localRotation = Quaternion.Euler(Mathf.Lerp(35f, -12f, strike), 0f, 0f);
            kickingFoot.localRotation = Quaternion.Euler(Mathf.Lerp(8f, 20f, strike), 0f, 0f);
            supportUpper.localRotation = Quaternion.Euler(9f, 0f, 0f);
            rig.Chest.localRotation = Quaternion.Euler(-12f * kickIntensity, kickWithLeftFoot ? -16f : 16f, kickWithLeftFoot ? 7f : -7f);

            SetLeftArm(kickWithLeftFoot ? 20f : -26f, 24f, 30f);
            SetRightArm(kickWithLeftFoot ? -26f : 20f, 24f, 30f);
        }

        private void ApplyThrowIn()
        {
            var progress = 1f - throwInTimer / ThrowInDuration;
            var release = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);
            rig.Chest.localRotation = Quaternion.Euler(-8f * release, 0f, 0f);
            SetLeftArm(-134f, 14f, 36f - 28f * release);
            SetRightArm(-134f, 14f, 36f - 28f * release);
            rig.VisualRoot.localPosition = new Vector3(0f, 0.025f * release, 0f);
        }

        private void ApplyTackle()
        {
            var t = 1f - tackleTimer / TackleDuration;
            var extension = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
            rig.VisualRoot.localPosition = new Vector3(0f, -0.24f * extension, 0.15f * extension);
            rig.Chest.localRotation = Quaternion.Euler(28f * extension, 0f, 0f);
            rig.RightUpperLeg.localRotation = Quaternion.Euler(-74f * extension, 0f, 0f);
            rig.RightLowerLeg.localRotation = Quaternion.Euler(14f * extension, 0f, 0f);
            rig.LeftUpperLeg.localRotation = Quaternion.Euler(24f * extension, 0f, 0f);
            SetLeftArm(-18f, 42f * extension, 28f);
            SetRightArm(22f, 42f * extension, 28f);
        }

        private void ApplyCelebration()
        {
            var elapsed = CelebrationDuration - celebrationTimer;
            var pulse = Mathf.Sin(elapsed * 5.2f);
            rig.VisualRoot.localPosition = new Vector3(0f, Mathf.Max(0f, pulse) * 0.09f, 0f);

            switch (celebrationStyle)
            {
                case 0: // Arms wide airplane celebration
                    SetLeftArm(0f, 88f, 12f);
                    SetRightArm(0f, 88f, 12f);
                    rig.Chest.localRotation = Quaternion.Euler(-8f, 0f, 0f);
                    break;
                case 1: // Double fist pump
                    SetLeftArm(-42f, 65f, 84f + pulse * 10f);
                    SetRightArm(-42f, 65f, 84f + pulse * 10f);
                    break;
                case 2: // Finger point to the sky
                    SetRightArm(-125f, 12f, 14f);
                    SetLeftArm(8f, 32f, 20f);
                    break;
                default: // Knee slide celebration
                    rig.VisualRoot.localPosition = new Vector3(0f, -0.34f, elapsed * 0.06f);
                    rig.Chest.localRotation = Quaternion.Euler(-15f, 0f, 0f);
                    rig.LeftUpperLeg.localRotation = Quaternion.Euler(-58f, 0f, 0f);
                    rig.RightUpperLeg.localRotation = Quaternion.Euler(-58f, 0f, 0f);
                    rig.LeftLowerLeg.localRotation = Quaternion.Euler(76f, 0f, 0f);
                    rig.RightLowerLeg.localRotation = Quaternion.Euler(76f, 0f, 0f);
                    SetLeftArm(0f, 78f, 20f);
                    SetRightArm(0f, 78f, 20f);
                    break;
            }
        }

        private void ApplyGoalkeeperDive()
        {
            var t = 1f - diveTimer / DiveDuration;
            var arc = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
            rig.VisualRoot.localPosition = new Vector3(diveSide * arc * 0.48f, arc * 0.22f, 0f);
            rig.VisualRoot.localRotation = Quaternion.Euler(0f, 0f, -diveSide * arc * 72f);
            SetLeftArm(-92f, 44f, 14f);
            SetRightArm(-92f, 44f, 14f);
            rig.LeftUpperLeg.localRotation = Quaternion.Euler(-18f, 0f, 12f);
            rig.RightUpperLeg.localRotation = Quaternion.Euler(18f, 0f, -12f);
        }

        // Helper mapping chest-relative pitch/spread & elbow flexion onto our T-Pose Humanoid arm bones.
        private void SetLeftArm(float pitchDeg, float spreadOutDeg, float elbowFlexDeg)
        {
            if (rig.LeftUpperArm != null)
                rig.LeftUpperArm.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f) * Quaternion.Euler(0f, 0f, 76f - spreadOutDeg);
            if (rig.LeftLowerArm != null)
                rig.LeftLowerArm.localRotation = Quaternion.Euler(0f, Mathf.Clamp(elbowFlexDeg, 0f, 135f), 0f);
        }

        private void SetRightArm(float pitchDeg, float spreadOutDeg, float elbowFlexDeg)
        {
            if (rig.RightUpperArm != null)
                rig.RightUpperArm.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f) * Quaternion.Euler(0f, 0f, -76f + spreadOutDeg);
            if (rig.RightLowerArm != null)
                rig.RightLowerArm.localRotation = Quaternion.Euler(0f, -Mathf.Clamp(elbowFlexDeg, 0f, 135f), 0f);
        }

        public void TriggerOffBalance(float duration, float side)
        {
            offBalanceTimer = Mathf.Max(offBalanceTimer, Mathf.Clamp(duration, 0.12f, OffBalanceDuration));
            offBalanceSide = side == 0f ? 1f : Mathf.Sign(side);
        }

        public void TriggerPass(bool leftFoot = false)
        {
            kickIsPass = true;
            TriggerKick(0.62f, leftFoot);
        }

        public void TriggerShot(bool leftFoot = false)
        {
            kickIsPass = false;
            TriggerKick(1f, leftFoot);
        }

        public void TriggerThrowIn()
        {
            kickTimer = 0f;
            headerTimer = 0f;
            throwInTimer = ThrowInDuration;
        }

        public void TriggerHeader()
        {
            kickTimer = 0f;
            headerTimer = HeaderDuration;
        }

        public void TriggerKick(float intensity = 1f, bool leftFoot = false)
        {
            kickIntensity = Mathf.Clamp(intensity, 0.45f, 1.15f);
            kickWithLeftFoot = leftFoot;
            kickTimer = KickDuration;
        }

        public void TriggerTackle()
        {
            if (!goalkeeper)
                tackleTimer = TackleDuration;
        }

        public void TriggerCelebration(int style = -1)
        {
            if (style >= 0)
                celebrationStyle = style % 4;
            celebrationTimer = CelebrationDuration;
        }

        public void TriggerGoalkeeperDive(float side)
        {
            if (!goalkeeper)
                return;
            diveSide = side == 0f ? 1f : Mathf.Sign(side);
            diveTimer = DiveDuration;
        }
    }
}
