using UnityEngine;
using FC2026.Core;

namespace FC2026.Gameplay
{
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public sealed class BallController : MonoBehaviour
    {
        private const float GroundY = 0.115f;
        private const float MaxOutfieldControlHeight = 1.9f;
        private const float MaxGoalkeeperControlHeight = 2.65f;
        private const float MaxSpeed = 38f;
        private const float DribbleDistance = 0.72f;
        private const float ReclaimDelay = 0.24f;

        [SerializeField] private float magnusCoefficient = 0.026f;
        [SerializeField] private float rollingFriction = 0.85f;

        private Rigidbody body;
        private SphereCollider sphere;
        private TrailRenderer trail;
        private FootballPlayerController owner;
        private FootballPlayerController restartSecondTouchPlayer;
        private FootballPlayerController collisionTarget;
        private Collider[] collisionTargetColliders;
        private bool collisionsIgnored;
        private float collisionRestoreAt;
        private float cooldownUntil;
        private float lastTouchTime = -99f;

        public static BallController Instance { get; private set; }

        public Rigidbody Body => body;
        public Transform LastKicker { get; private set; }
        public FootballPlayerController Owner => owner;
        public bool IsDirectThrowInDelivery { get; private set; }
        public bool IsIndirectFreeKickDelivery { get; private set; }
        public bool IsDirectFreeKickDelivery { get; private set; }
        public bool IsDirectGoalKickDelivery { get; private set; }
        public bool IsDirectCornerDelivery { get; private set; }
        public bool IsDirectKickoffDelivery { get; private set; }
        public FootballPlayerController IntendedReceiver { get; private set; }
        public Vector3 Position => transform.position;
        public Vector3 Velocity => body != null ? body.linearVelocity : Vector3.zero;
        public float Speed => body != null ? body.linearVelocity.magnitude : 0f;
        public float WorldRadius => sphere != null ? Mathf.Max(sphere.bounds.extents.x, sphere.bounds.extents.z) : 0.11f;
        public float LastTouchTime => lastTouchTime;
        public float PossessionCooldownUntil => cooldownUntil;
        public bool IsFree => owner == null && Time.time >= cooldownUntil;
        public bool IsOwnedBy(FootballPlayerController player) => owner == player;
        // Goalkeepers can claim higher balls than outfield players, while lofted balls stay uncontested.
        public bool CanBeControlledBy(FootballPlayerController player) => player != null &&
            transform.position.y <= (player.IsGoalkeeper ? MaxGoalkeeperControlHeight : MaxOutfieldControlHeight);

        private void Awake()
        {
            Instance = this;
            body = GetComponent<Rigidbody>();
            body.mass = 0.43f;
            body.linearDamping = 0.12f;
            body.angularDamping = 0.35f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            sphere = GetComponent<SphereCollider>();
            EnsureTrail();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision != null && collision.collider != null && collision.collider.name == "Goal Post")
                MatchAudioManager.Instance?.PlayGoalpostHit();

            var player = collision.collider.GetComponentInParent<FootballPlayerController>();
            if (player == null)
                return;

            if (CheckRestartDoubleTouch(player))
                return;

            var match = MatchManager3D.Instance;
            match?.RegisterKickoffTouch(player);
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            if (match != null && match.CheckOffsideContact(player))
                return;

            // Deflections count as a touch, so throw-ins and corners go to the right team.
            LastKicker = player.transform;
            lastTouchTime = Time.time;
        }

        private bool CheckRestartDoubleTouch(FootballPlayerController player)
        {
            if (restartSecondTouchPlayer == null)
                return false;

            var taker = restartSecondTouchPlayer;
            restartSecondTouchPlayer = null;
            if (player != taker || MatchManager3D.Instance == null)
                return false;

            return MatchManager3D.Instance.HandleRestartDoubleTouch(taker);
        }

        private void FixedUpdate()
        {
            if (body == null)
                return;

            // While the ball is carried, its collider must stay ignored so the
            // carrier's own capsule cannot knock it loose during sharp turns.
            if (collisionsIgnored && owner == null && Time.time >= collisionRestoreAt)
                RestoreCollisions();

            if (owner != null)
            {
                UpdateDribble();
                return;
            }

            UpdateFreeBall();
        }

        private void UpdateDribble()
        {
            if (owner == null)
            {
                ReleasePossession(false);
                return;
            }

            var match = MatchManager3D.Instance;
            if (match != null && match.IsKickoffTaker(owner))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = Vector3.up * GroundY;
                return;
            }
            if (match != null && match.IsThrowInTaker(owner))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = owner.transform.position + Vector3.up * 1.85f;
                return;
            }

            // Keep the ball glued to the ball carrier's leading foot. The spring
            // lets it roll slightly ahead when sprinting instead of teleporting.
            var target = owner.transform.position + owner.transform.forward * DribbleDistance;
            target.y = GroundY;
            var toTarget = target - transform.position;
            toTarget.y = 0f;
            var ownerVelocity = owner.Body != null ? owner.Body.linearVelocity : Vector3.zero;
            var touchControl = Mathf.Clamp01(
                owner.DribblingStat * 0.5f + owner.AgilityStat * 0.3f + owner.BalanceStat * 0.2f +
                (owner.PlayStyles.Has(PlayerPlayStyle.Technical) ? 0.06f : 0f));
            var springResponse = Mathf.Lerp(6.5f, 9.5f, touchControl);
            var desired = new Vector3(ownerVelocity.x, 0f, ownerVelocity.z) + toTarget * springResponse;
            var maxDribbleSpeed = Mathf.Max(
                Mathf.Lerp(8f, 10f, touchControl),
                new Vector2(ownerVelocity.x, ownerVelocity.z).magnitude + Mathf.Lerp(1.8f, 2.8f, touchControl));
            if (desired.sqrMagnitude > maxDribbleSpeed * maxDribbleSpeed)
                desired = desired.normalized * maxDribbleSpeed;

            var currentHorizontal = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            var turnResponse = (ownerVelocity.magnitude > 7f ? 22f : 32f) *
                               Mathf.Lerp(0.78f, 1.12f, touchControl);
            var controlledHorizontal = Vector3.MoveTowards(
                currentHorizontal, desired, turnResponse * Time.fixedDeltaTime);
            var vertical = Mathf.Min(body.linearVelocity.y, 0f);
            body.linearVelocity = new Vector3(controlledHorizontal.x, vertical, controlledHorizontal.z);

            var travel = controlledHorizontal;
            body.angularVelocity = travel.sqrMagnitude > 0.04f
                ? Vector3.Cross(Vector3.up, travel) * (3.2f / 0.11f) * 0.35f
                : Vector3.zero;

            if (trail != null)
                trail.emitting = false;
        }

        private void UpdateFreeBall()
        {
            var velocity = body.linearVelocity;
            var spin = body.angularVelocity;

            if (velocity.sqrMagnitude > MaxSpeed * MaxSpeed)
                velocity = velocity.normalized * MaxSpeed;

            var grounded = transform.position.y <= GroundY + 0.07f && velocity.y <= 0.6f;
            if (grounded)
            {
                var horizontal = new Vector3(velocity.x, 0f, velocity.z);
                var speed = horizontal.magnitude;
                if (speed > 0.02f)
                {
                    var drop = (rollingFriction + speed * 0.06f) * Time.fixedDeltaTime;
                    horizontal = Vector3.MoveTowards(horizontal, Vector3.zero, drop);
                }

                // A rolling ball curves gently, like a real ground pass with spin.
                if (Mathf.Abs(spin.y) > 0.4f && speed > 1.2f)
                {
                    var side = Vector3.Cross(Vector3.up, horizontal).normalized;
                    horizontal += side * (spin.y * 0.055f * Time.fixedDeltaTime);
                }

                velocity = new Vector3(horizontal.x, velocity.y, horizontal.z);
                body.angularVelocity = new Vector3(spin.x, spin.y * 0.985f, spin.z);
            }
            else
            {
                var magnus = Vector3.Cross(spin, velocity) * magnusCoefficient;
                velocity += magnus * Time.fixedDeltaTime;
            }

            if (transform.position.y < -0.5f)
            {
                ResetBall(new Vector3(transform.position.x, GroundY, transform.position.z));
                return;
            }

            body.linearVelocity = velocity;

            if (trail != null)
                trail.emitting = velocity.magnitude > 8.5f;
        }

        public void ThrowIn(Vector3 direction, float power, float lift, Transform thrower)
        {
            var player = thrower != null ? thrower.GetComponent<FootballPlayerController>() : null;
            var side = player != null ? Mathf.Sign(player.transform.position.x) : 0f;
            var origin = player != null
                ? player.transform.position + Vector3.up * 1.72f - Vector3.right * (side * 0.25f)
                : transform.position + Vector3.up * 1.5f;
            transform.position = origin;
            if (body != null)
                body.position = origin;

            // Even a run down the line needs a small inward component.
            if (player != null)
                direction.x = -side * Mathf.Max(0.05f, -side * direction.x);
            Kick(direction, power, lift, thrower);
            IsDirectThrowInDelivery = true;
        }

        public void Claim(FootballPlayerController player)
        {
            if (!CanBeControlledBy(player) || owner == player)
                return;

            var match = MatchManager3D.Instance;
            if (match != null &&
                (!MatchManager3D.IsLive || match.CheckOffsideContact(player)))
                return;

            if (CheckRestartDoubleTouch(player))
                return;

            match?.RegisterKickoffTouch(player);
            if (owner != null)
                ReleasePossession(false);

            IntendedReceiver = null;
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            if (TryApplyHeavyFirstTouch(player))
            {
                // A goalkeeper parry is a save, so the previous offside phase remains active.
                // An outfield miscontrol is a deliberate attempt to play the ball and resets it.
                if (!player.IsGoalkeeper && match != null)
                    match.CheckOffsideContact(player, true);
                return;
            }

            if (match != null && match.CheckOffsideContact(player, true))
                return;

            owner = player;
            LastKicker = player.transform;
            lastTouchTime = Time.time;
            cooldownUntil = Time.time + 0.1f;
            IgnoreCollisionsWith(player, 0.4f);
        }

        private bool TryApplyHeavyFirstTouch(FootballPlayerController player)
        {
            var incoming = body.linearVelocity;
            var horizontal = new Vector3(incoming.x, 0f, incoming.z);
            var horizontalSpeed = horizontal.magnitude;
            if (horizontalSpeed < 8f || transform.position.y > 0.65f || incoming.y > 3.2f)
                return false;

            if (player.IsGoalkeeper)
            {
                // Fast, low shots are harder to hold cleanly. Strong keepers
                // catch more often and direct spills away from the center.
                var catchChance = Mathf.Lerp(0.42f, 0.82f, player.DefendingStat) *
                                  Mathf.InverseLerp(24f, 12f, horizontalSpeed);
                if (Random.value >= catchChance)
                {
                    var side = Mathf.Abs(incoming.x) > 0.4f
                        ? -Mathf.Sign(incoming.x)
                        : Random.value < 0.5f ? -1f : 1f;
                    var parryDirection = (Vector3.right * (side * 0.72f) +
                                          Vector3.forward * (player.TeamDirection * 0.7f)).normalized;
                    var keeperSkill = Mathf.Clamp01(player.DefendingStat);
                    var parrySpeed = horizontalSpeed * Mathf.Lerp(0.58f, 0.42f, keeperSkill);
                    body.linearVelocity = parryDirection * parrySpeed +
                                          Vector3.up * Mathf.Lerp(2f, 3.8f, keeperSkill);
                    body.angularVelocity *= 0.65f;
                    LastKicker = player.transform;
                    lastTouchTime = Time.time;
                    cooldownUntil = Time.time + 0.26f;
                    return true;
                }

                return false;
            }

            var controlSkill = Mathf.Clamp01(player.DribblingStat * 0.65f +
                                             player.PassingStat * 0.2f +
                                             player.BalanceStat * 0.15f);
            var nearestOpponent = float.PositiveInfinity;
            foreach (var candidate in FootballPlayerController.All)
            {
                if (candidate == null || candidate == player || candidate.TeamId == player.TeamId)
                    continue;

                var separation = candidate.transform.position - player.transform.position;
                separation.y = 0f;
                nearestOpponent = Mathf.Min(nearestOpponent, separation.magnitude);
            }

            var pressure = float.IsPositiveInfinity(nearestOpponent)
                ? 0f
                : 1f - Mathf.InverseLerp(1.25f, 5.5f, nearestOpponent);
            var speedSeverity = Mathf.InverseLerp(8f, 20f, horizontalSpeed);
            var miscontrolChance = (1f - controlSkill) * 0.2f +
                                   pressure * speedSeverity * Mathf.Lerp(0.36f, 0.12f, controlSkill);
            if (Random.value >= miscontrolChance)
                return false;

            var incomingDirection = horizontal.normalized;
            var facing = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
            var deflection = Mathf.Lerp(0.4f, 0.08f, controlSkill);
            var looseDirection = Vector3.Slerp(incomingDirection, facing, deflection).normalized;
            var retainedSpeed = horizontalSpeed * Mathf.Lerp(0.74f, 0.48f, controlSkill);
            body.linearVelocity = looseDirection * retainedSpeed + Vector3.up * incoming.y;
            body.angularVelocity *= 0.82f;

            LastKicker = player.transform;
            lastTouchTime = Time.time;
            cooldownUntil = Time.time + 0.14f;
            return true;
        }

        public void SetIntendedReceiver(FootballPlayerController receiver)
        {
            IntendedReceiver = receiver != null && receiver != owner ? receiver : null;
        }

        public void ForcePossession(FootballPlayerController player)
        {
            if (player == null)
                return;

            if (owner != null)
                ReleasePossession(false);

            IntendedReceiver = null;
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            restartSecondTouchPlayer = null;
            owner = player;
            LastKicker = player.transform;
            lastTouchTime = Time.time;
            cooldownUntil = Time.time + 0.1f;
            IgnoreCollisionsWith(player, 0.4f);
        }

        public void Steal(FootballPlayerController player)
        {
            if (player == null)
                return;

            var match = MatchManager3D.Instance;
            if (match != null &&
                (!MatchManager3D.IsLive || match.CheckOffsideContact(player, true)))
                return;

            if (CheckRestartDoubleTouch(player))
                return;

            match?.RegisterKickoffTouch(player);
            IntendedReceiver = null;
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            LastKicker = player.transform;
            lastTouchTime = Time.time;
            owner = player;
            cooldownUntil = Time.time + 0.1f;
            IgnoreCollisionsWith(player, 0.4f);
            var nudge = player.transform.forward * 1.2f;
            nudge.y = 0f;
            body.linearVelocity = nudge;
        }

        public void ReleasePossession(bool touched = true)
        {
            if (owner != null)
            {
                if (touched)
                    lastTouchTime = Time.time;
                LastKicker = owner.transform;
            }

            owner = null;
            IntendedReceiver = null;
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            cooldownUntil = Time.time + ReclaimDelay;
            RestoreCollisions();
        }

        public void Kick(Vector3 direction, float power, float lift = 0.08f, Transform kicker = null, float curve = 0f)
        {
            var flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 0.001f)
                flat = transform.forward;
            flat.Normalize();

            var kickerController = kicker != null ? kicker.GetComponent<FootballPlayerController>() : null;
            var match = MatchManager3D.Instance;
            var isIndirectFreeKick = kickerController != null && match != null &&
                                     match.IsIndirectFreeKickTaker(kickerController);
            var isDirectFreeKick = kickerController != null && match != null &&
                                   match.IsDirectFreeKickTaker(kickerController);
            var isGoalKick = kickerController != null && match != null &&
                             match.IsGoalKickTaker(kickerController);
            var isCornerRestart = kickerController != null && match != null &&
                                  match.IsCornerRestartTaker(kickerController);
            var isThrowIn = kickerController != null && match != null &&
                            match.IsThrowInTaker(kickerController);
            var isPenalty = kickerController != null && match != null &&
                            match.IsPenaltyTaker(kickerController);
            var isKickoff = kickerController != null && match != null &&
                            match.IsKickoffTaker(kickerController);
            IntendedReceiver = null;
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            if (kickerController != null)
                ReleasePossession(false);
            else
                owner = null;

            IsIndirectFreeKickDelivery = isIndirectFreeKick;
            IsDirectFreeKickDelivery = isDirectFreeKick;
            IsDirectGoalKickDelivery = isGoalKick;
            IsDirectCornerDelivery = isCornerRestart;
            IsDirectKickoffDelivery = isKickoff;
            restartSecondTouchPlayer = (isIndirectFreeKick || isDirectFreeKick || isGoalKick ||
                                        isCornerRestart || isThrowIn || isPenalty || isKickoff)
                ? kickerController
                : null;
            if (isIndirectFreeKick)
                match.CompleteIndirectFreeKick(kickerController);
            if (isDirectFreeKick)
                match.CompleteDirectFreeKick(kickerController);
            if (isGoalKick)
                match.CompleteGoalKick(kickerController);
            if (isCornerRestart)
                match.CompleteCornerRestart(kickerController);
            if (isThrowIn)
                match.CompleteThrowIn(kickerController);
            if (isPenalty)
                match.CompletePenalty(kickerController);
            if (isKickoff)
                match.CompleteKickoff(kickerController);

            if (kickerController != null)
                match?.RegisterPassForOffside(kickerController);

            LastKicker = kicker;
            lastTouchTime = Time.time;
            cooldownUntil = Time.time + ReclaimDelay;

            var speed = Mathf.Clamp(power, 2.5f, MaxSpeed);
            var lift01 = Mathf.Clamp(lift, -0.35f, 0.92f);
            var verticalSpeed = speed * lift01;
            var horizontalSpeed = Mathf.Sqrt(Mathf.Max(0.04f, speed * speed - verticalSpeed * verticalSpeed));

            body.linearVelocity = flat * horizontalSpeed + Vector3.up * verticalSpeed;
            body.angularVelocity = Vector3.up * Mathf.Clamp(curve, -14f, 14f);

            if (kickerController != null)
                IgnoreCollisionsWith(kickerController, 0.22f);
        }

        public void ResetBall(Vector3 position)
        {
            owner = null;
            IntendedReceiver = null;
            IsDirectThrowInDelivery = false;
            IsIndirectFreeKickDelivery = false;
            IsDirectFreeKickDelivery = false;
            IsDirectGoalKickDelivery = false;
            IsDirectCornerDelivery = false;
            IsDirectKickoffDelivery = false;
            restartSecondTouchPlayer = null;
            LastKicker = null;
            cooldownUntil = 0f;
            lastTouchTime = -99f;
            RestoreCollisions();
            transform.position = position;
            transform.rotation = Quaternion.identity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            if (trail != null)
            {
                trail.Clear();
                trail.emitting = false;
            }
        }

        private void IgnoreCollisionsWith(FootballPlayerController player, float duration)
        {
            RestoreCollisions();
            collisionTarget = player;
            collisionTargetColliders = player.GetComponentsInChildren<Collider>(true);
            foreach (var candidate in collisionTargetColliders)
            {
                if (candidate != null && candidate != sphere)
                    Physics.IgnoreCollision(candidate, sphere, true);
            }

            collisionsIgnored = true;
            collisionRestoreAt = Time.time + duration;
        }

        private void RestoreCollisions()
        {
            if (!collisionsIgnored)
                return;

            if (collisionTargetColliders != null)
            {
                foreach (var candidate in collisionTargetColliders)
                {
                    if (candidate != null && sphere != null)
                        Physics.IgnoreCollision(candidate, sphere, false);
                }
            }

            collisionsIgnored = false;
            collisionTarget = null;
            collisionTargetColliders = null;
        }

        private void EnsureTrail()
        {
            trail = GetComponent<TrailRenderer>();
            if (trail == null)
                trail = gameObject.AddComponent<TrailRenderer>();

            trail.time = 0.32f;
            trail.startWidth = 0.075f;
            trail.endWidth = 0f;
            trail.numCapVertices = 2;
            trail.emitting = false;
            trail.startColor = new Color(1f, 1f, 1f, 0.5f);
            trail.endColor = new Color(1f, 1f, 1f, 0f);

            var trailMaterial = RuntimeMaterialUtility.CreateUnlitMaterial(Color.white);
            if (trailMaterial != null)
                trail.material = trailMaterial;
        }
    }
}
