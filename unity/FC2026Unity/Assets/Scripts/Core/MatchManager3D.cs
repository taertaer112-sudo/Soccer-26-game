using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using FC2026.Gameplay;
using FC2026.World;

namespace FC2026.Core
{
    public sealed class MatchManager3D : MonoBehaviour
    {
        private const float PitchWidth = PitchBoundary.PitchWidth;
        private const float PitchLength = PitchBoundary.PitchLength;
        private const float GoalWidth = PitchBoundary.GoalWidth;
        private const float GoalHeight = PitchBoundary.GoalHeight;

        private readonly List<(Transform transform, Vector3 start)> playerStarts = new();
        private readonly HashSet<FootballPlayerController> offsideCandidates = new();
        private int offsideTeamDirection;
        private int offsideExemptionDirection;
        private FootballPlayerController throwInTaker;
        private FootballPlayerController indirectFreeKickTaker;
        private FootballPlayerController directFreeKickTaker;
        private FootballPlayerController goalKickTaker;
        private FootballPlayerController cornerRestartTaker;
        private FootballPlayerController kickoffTaker;

        private const float HalfDurationSeconds = 90f;

        private BallController ball;
        private Vector3 previousBallPosition;
        private bool hasPreviousBallPosition;
        private FootballPlayerController userPlayer;
        private BroadcastCameraController broadcastCamera;
        private int homeScore;
        private int awayScore;
        private bool resetting;
        private bool paused;
        private bool confirmRestart;
        private bool confirmAbandon;
        private bool live;
        private bool halfTimePending;
        private int half;
        private float halfElapsed;
        private float autoSwitchTimer;
        private float homePossession;
        private float awayPossession;
        private int homeShots;
        private int awayShots;
        private int homeShotsOnTarget;
        private int awayShotsOnTarget;
        private int homeTacklesWon;
        private int awayTacklesWon;
        private GUIStyle scoreStyle;
        private GUIStyle helpStyle;
        private GUIStyle goalStyle;
        private float goalBannerUntil;
        private string goalBanner = string.Empty;
        private GUIStyle buttonStyle;
        private GUIStyle primaryButtonStyle;
        private GUIStyle flowButtonStyle;
        private GUIStyle panelStyle;
        private GUIStyle labelSmallStyle;
        private Texture2D joystickDisc;
        private Texture2D modalBackdrop;
        private float matchElapsed;
        private float nextCommentaryAt = 8f;
        private string commentary = "The referee gets us underway!";
        private bool matchFinished;
        private bool penaltyPending;
        private bool advantagePending;
        private bool freeKickPending;
        private FootballPlayerController freeKickTaker;
        private FootballPlayerController penaltyTaker;
        private bool cornerPrepActive;
        private int cornerPrepDirection;
        private Vector3 cornerPrepSpot;
        private FootballPlayerController cornerTaker;
        private float cornerShapeHoldUntil;
        private bool resultSaved;
        private GUIStyle commentaryStyle;
        private GUIStyle fullTimeStyle;
        private GUIStyle teamNameStyle;
        private GUIStyle clockStyle;
        private GUIStyle brandStyle;
        private GUIStyle scoreboardStyle;
        private GUIStyle statStyle;
        private GUIStyle pauseIconStyle;
        private GUIStyle pauseCloseStyle;
        private GUIStyle actionPrimaryStyle;
        private GUIStyle actionSecondaryStyle;
        private GUIStyle actionChargePrimaryStyle;
        private GUIStyle actionChargeSecondaryStyle;
        private int styleScreenWidth = -1;
        private int styleScreenHeight = -1;

        private Vector3[] homeFormation;
        private string formationId = "4-3-3";
        private string homeTeamName = "HOME";
        private string awayTeamName = "AWAY";
        private WorldClub homeClub;
        private WorldClub awayClub;
        private CareerSaveData careerSave;
        private CareerNextFixture nextFixture;
        private bool cupTie;
        private MatchTacticPreset selectedTactic = MatchTacticPreset.Balanced;
        private MatchTacticPreset opponentBaseTactic = MatchTacticPreset.Balanced;
        private MatchTacticPreset opponentTactic = MatchTacticPreset.Balanced;
        private float nextOpponentTacticCheck;
        private MatchDifficultyPreset selectedDifficulty = MatchDifficultyPreset.Standard;
        private MatchDifficultyPreset selectedTeammateDifficulty = MatchDifficultyPreset.Standard;
        private bool cupShootoutPending;
        private CareerShootout cupShootout;
        private string matchLabel = "LEAGUE";

        public static MatchManager3D Instance { get; private set; }
        public static bool IsLive => Instance != null && Instance.live;
        public bool Live => live;
        public int GetGoalDifferenceForTeam(int teamId) =>
            teamId == 1 ? homeScore - awayScore : awayScore - homeScore;
        public float RemainingMatchFraction =>
            Mathf.Clamp01(1f - matchElapsed / (HalfDurationSeconds * 2f));
        public bool IsPenaltyTaker(FootballPlayerController controller) =>
            penaltyPending && penaltyTaker == controller && ball != null && ball.IsOwnedBy(controller);

        public bool IsFreeKickTaker(FootballPlayerController controller) =>
            freeKickPending && freeKickTaker == controller && ball != null && ball.IsOwnedBy(controller);

        public bool ShouldHoldForSetPiece(FootballPlayerController player)
        {
            if (player == null || ball == null)
                return false;

            if (kickoffTaker != null && ball.IsOwnedBy(kickoffTaker))
                return player != kickoffTaker;

            var penaltySetup = penaltyPending && penaltyTaker != null &&
                               ball.IsOwnedBy(penaltyTaker) && player != penaltyTaker;
            var freeKickSetup = freeKickPending && freeKickTaker != null &&
                                ball.IsOwnedBy(freeKickTaker) && player != freeKickTaker;
            var goalKickSetup = goalKickTaker != null && ball.IsOwnedBy(goalKickTaker) &&
                                player.TeamDirection != goalKickTaker.TeamDirection &&
                                IsInsideGoalKickPenaltyArea(player, goalKickTaker.TeamDirection);
            var throwSetup = throwInTaker != null && ball.IsOwnedBy(throwInTaker) &&
                             player.TeamDirection != throwInTaker.TeamDirection &&
                             FlatDistance(player.transform.position, throwInTaker.transform.position) <= 2.5f;
            return penaltySetup || freeKickSetup || goalKickSetup || throwSetup;
        }

        public static bool IsCornerPrep => Instance != null && Instance.cornerPrepActive;
        public bool IsThrowInTaker(FootballPlayerController player) => throwInTaker == player;
        public bool IsIndirectFreeKickTaker(FootballPlayerController player) => indirectFreeKickTaker == player;
        public bool IsDirectFreeKickTaker(FootballPlayerController player) => directFreeKickTaker == player;
        public bool IsGoalKickTaker(FootballPlayerController player) => goalKickTaker == player;
        public bool IsCornerRestartTaker(FootballPlayerController player) => cornerRestartTaker == player;
        public bool IsKickoffTaker(FootballPlayerController player) => kickoffTaker == player;

        public void CompleteKickoff(FootballPlayerController taker)
        {
            if (kickoffTaker == taker)
                kickoffTaker = null;
        }

        public void RegisterKickoffTouch(FootballPlayerController player)
        {
            if (kickoffTaker != null && player != kickoffTaker)
                kickoffTaker = null;
        }
        public bool HasOffsideRestartExemption(FootballPlayerController player) =>
            player != null && offsideExemptionDirection == player.TeamDirection;

        public void CompleteThrowIn(FootballPlayerController taker)
        {
            if (throwInTaker == taker)
                throwInTaker = null;
        }

        public void CompleteIndirectFreeKick(FootballPlayerController taker)
        {
            if (indirectFreeKickTaker == taker)
                indirectFreeKickTaker = null;
        }

        public void CompletePenalty(FootballPlayerController taker)
        {
            if (penaltyTaker == taker)
            {
                penaltyTaker = null;
                penaltyPending = false;
            }
        }

        public void CompleteDirectFreeKick(FootballPlayerController taker)
        {
            if (directFreeKickTaker == taker)
                directFreeKickTaker = null;
        }

        public void CompleteGoalKick(FootballPlayerController taker)
        {
            if (goalKickTaker == taker)
                goalKickTaker = null;
        }

        public void CompleteCornerRestart(FootballPlayerController taker)
        {
            if (cornerRestartTaker == taker)
                cornerRestartTaker = null;
        }
        public int CornerPrepDirection => cornerPrepDirection;
        public Vector3 CornerPrepSpot => cornerPrepSpot;
        public FootballPlayerController CornerPrepTaker => cornerTaker;
        public bool CornerPlayersPositioning => cornerPrepActive ||
            (cornerTaker != null && ball != null &&
             (ball.IsOwnedBy(cornerTaker) ||
              (Time.time < cornerShapeHoldUntil && ball.LastKicker == cornerTaker.transform)));


        private void Awake()
        {
            Instance = this;
            MatchGraphicsQuality.ApplyCurrentSettings();
            MatchAudioManager.EnsureOn(transform);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.orientation = ScreenOrientation.AutoRotation;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;

            var career = CareerSaveSystem.Load();
            careerSave = career;
            formationId = career != null ? career.formationId : "4-3-3";
            homeFormation = CareerFormationSystem.GetPositions(career != null ? career.formationId : null,
                career != null ? career.tacticalStyle : null);
            ResolveTeamNames(career);

            BuildWorld();
            CreateJoystickTexture();
            StartCoroutine(StartMatch());
        }

        private void OnDestroy()
        {
            if (paused)
                Time.timeScale = 1f;

            // This joystick texture belongs only to the current match instance.
            if (joystickDisc != null)
                Destroy(joystickDisc);

            var assetOwner = GetComponent<RuntimeAssetOwner>();
            if (assetOwner != null)
                assetOwner.DisposeNow();

            if (Instance == this)
                Instance = null;
        }

        private void OnApplicationPause(bool isPaused)
        {
            // Keep active matches paused after a phone call or app switch.
            if (isPaused && live)
                PauseMatch();
        }

        private void ResolveTeamNames(CareerSaveData career)
        {
            if (career == null)
                return;

            nextFixture = CareerLeagueSystem.GetNextFixture(career);
            cupTie = nextFixture.Kind == CareerFixtureKind.Cup;
            matchLabel = cupTie ? CareerCupSystem.ShortRoundName(nextFixture.Round) : "LEAGUE";

            homeClub = WorldDatabase.GetClub(career.managedClubId);
            awayClub = WorldDatabase.GetClub(nextFixture.OpponentClubId);
            homeTeamName = homeClub != null ? homeClub.Name : "HOME";
            awayTeamName = awayClub != null ? awayClub.Name : "AWAY";
        }

        private IEnumerator StartMatch()
        {
            yield return new WaitForSeconds(1.1f);
            yield return StartCoroutine(BeginKickoff(1, 0.7f));
        }

        private void Update()
        {
            if (matchFinished)
                return;

            if (cornerPrepActive && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                ConfirmCornerPreparation();

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
            {
                if (paused)
                    ResumeMatch();
                else if (live)
                    PauseMatch();
            }

            if (Input.GetKeyDown(KeyCode.K) && broadcastCamera != null)
                broadcastCamera.CycleCameraMode();

            if (paused)
                return;

            if (!cornerPrepActive && float.IsPositiveInfinity(cornerShapeHoldUntil) &&
                cornerTaker != null && ball != null && ball.LastKicker == cornerTaker.transform)
                cornerShapeHoldUntil = Time.time + 4.2f;

            if (Input.GetKeyDown(KeyCode.Alpha1))
                ApplyHomeTactic(MatchTacticPreset.Balanced);
            else if (Input.GetKeyDown(KeyCode.Alpha2))
                ApplyHomeTactic(MatchTacticPreset.HighPress);
            else if (Input.GetKeyDown(KeyCode.Alpha3))
                ApplyHomeTactic(MatchTacticPreset.CounterAttack);
            else if (Input.GetKeyDown(KeyCode.Alpha4))
                ApplyCpuDifficulty(MatchDifficultyPreset.Easy);
            else if (Input.GetKeyDown(KeyCode.Alpha5))
                ApplyCpuDifficulty(MatchDifficultyPreset.Standard);
            else if (Input.GetKeyDown(KeyCode.Alpha6))
                ApplyCpuDifficulty(MatchDifficultyPreset.Hard);
            else if (Input.GetKeyDown(KeyCode.Alpha7))
                ApplyTeammateCpuDifficulty(MatchDifficultyPreset.Easy);
            else if (Input.GetKeyDown(KeyCode.Alpha8))
                ApplyTeammateCpuDifficulty(MatchDifficultyPreset.Standard);
            else if (Input.GetKeyDown(KeyCode.Alpha9))
                ApplyTeammateCpuDifficulty(MatchDifficultyPreset.Hard);

            if (userPlayer == null || !userPlayer.IsUserControlled)
                FindUserPlayer();

            if (halfTimePending || !live)
                return;

            // The clock and possession start with the first kick.
            if (kickoffTaker != null && ball != null && ball.IsOwnedBy(kickoffTaker))
                return;

            halfElapsed += Time.deltaTime;
            matchElapsed += Time.deltaTime;
            if (matchElapsed >= nextOpponentTacticCheck)
            {
                UpdateOpponentTactic();
                nextOpponentTacticCheck = matchElapsed + 4f;
            }
            TrackPossession();

            if (halfElapsed >= HalfDurationSeconds)
            {
                EndHalf();
                return;
            }

            if (matchElapsed >= nextCommentaryAt)
            {
                UpdateCommentary();
                nextCommentaryAt = matchElapsed + Random.Range(12f, 21f);
            }

            UpdateAutoSwitch();

            if (ball == null)
                return;

            // A penalty ends when the taker strikes the ball; rebounds then play normally.
            if (penaltyPending && penaltyTaker != null && !ball.IsOwnedBy(penaltyTaker))
            {
                penaltyPending = false;
                penaltyTaker = null;
            }
            if (freeKickPending && freeKickTaker != null && !ball.IsOwnedBy(freeKickTaker))
            {
                freeKickPending = false;
                freeKickTaker = null;
            }

            var position = ball.transform.position;
            var previousPosition = hasPreviousBallPosition ? previousBallPosition : position;
            if (Mathf.Abs(position.x) > PitchWidth * 0.5f + ball.WorldRadius ||
                Mathf.Abs(position.z) > PitchLength * 0.5f + ball.WorldRadius || position.y < -2f)
            {
                HandleOutOfPlay(position, previousPosition);
            }
            previousBallPosition = ball.transform.position;
            hasPreviousBallPosition = true;
        }

        private void PauseMatch()
        {
            if (!live || paused)
                return;

            paused = true;
            live = false;
            Time.timeScale = 0f;
            MatchAudioManager.Instance?.SetPaused(true);
        }

        private void ResumeMatch()
        {
            if (!paused)
                return;

            paused = false;
            live = true;
            Time.timeScale = 1f;
            confirmRestart = false;
            confirmAbandon = false;
            MatchAudioManager.Instance?.SetPaused(false);
        }

        private void RestartMatch()
        {
            if (half > 0)
                SwitchSides();

            paused = false;
            Time.timeScale = 1f;
            live = false;
            homeScore = 0;
            awayScore = 0;
            homePossession = 0f;
            awayPossession = 0f;
            homeShots = awayShots = 0;
            homeShotsOnTarget = awayShotsOnTarget = 0;
            homeTacklesWon = awayTacklesWon = 0;
            half = 0;
            halfElapsed = 0f;
            matchElapsed = 0f;
            nextCommentaryAt = 8f;
            autoSwitchTimer = 0f;
            matchFinished = false;
            resultSaved = false;
            halfTimePending = false;
            cupShootoutPending = false;
            resetting = false;
            confirmRestart = false;
            confirmAbandon = false;
            goalBanner = string.Empty;
            goalBannerUntil = 0f;
            commentary = "The referee gets us underway!";
            nextOpponentTacticCheck = 0f;
            ApplyOpponentTactic(opponentBaseTactic);
            userPlayer?.ClearQueuedActions();
            StartCoroutine(BeginKickoff(1, 0.45f));
        }

        private void AbandonMatch()
        {
            ResumeMatch();
            CompleteCareerMatch(false);
        }

        private void FindUserPlayer()
        {
            foreach (var controller in FootballPlayerController.All)
            {
                if (controller == null || !controller.IsUserControlled)
                    continue;
                userPlayer = controller;
                broadcastCamera?.SetControlledPlayer(userPlayer.transform);
                return;
            }
        }

        private void TrackPossession()
        {
            var owner = ball != null ? ball.Owner : null;
            if (owner == null)
                return;

            if (owner.TeamId == 1) homePossession += Time.deltaTime;
            else awayPossession += Time.deltaTime;
        }

        public void RecordShot(int teamId, bool onTarget)
        {
            if (teamId == 1)
            {
                homeShots++;
                if (onTarget) homeShotsOnTarget++;
            }
            else
            {
                awayShots++;
                if (onTarget) awayShotsOnTarget++;
            }
        }

        public void RecordTackleWon(int teamId)
        {
            if (teamId == 1) homeTacklesWon++;
            else awayTacklesWon++;
        }

        public void RegisterPassForOffside(FootballPlayerController passer)
        {
            offsideCandidates.Clear();
            offsideTeamDirection = 0;
            if (passer == null)
                return;

            if (offsideExemptionDirection == passer.TeamDirection)
            {
                offsideExemptionDirection = 0;
                return;
            }

            var attackDirection = passer.TeamDirection;
            var lastDefender = float.NegativeInfinity;
            var secondLastDefender = float.NegativeInfinity;
            foreach (var candidate in FootballPlayerController.All)
            {
                if (candidate == null || candidate.TeamDirection == attackDirection)
                    continue;

                var goalSidePosition = candidate.transform.position.z * attackDirection;
                if (goalSidePosition > lastDefender)
                {
                    secondLastDefender = lastDefender;
                    lastDefender = goalSidePosition;
                }
                else if (goalSidePosition > secondLastDefender)
                {
                    secondLastDefender = goalSidePosition;
                }
            }

            if (secondLastDefender == float.NegativeInfinity)
                return;

            var ballPosition = ball != null ? ball.Position : passer.transform.position;
            var offsideLine = Mathf.Max(ballPosition.z * attackDirection, secondLastDefender);
            foreach (var candidate in FootballPlayerController.All)
            {
                if (candidate == null || candidate == passer || candidate.TeamDirection != attackDirection)
                    continue;

                var goalSidePosition = candidate.transform.position.z * attackDirection;
                if (goalSidePosition > 0f && goalSidePosition > offsideLine)
                    offsideCandidates.Add(candidate);
            }

            if (offsideCandidates.Count > 0)
                offsideTeamDirection = attackDirection;
        }

        public bool CheckOffsideContact(FootballPlayerController player, bool playerHasControl = false)
        {
            if (player == null || !live || resetting)
                return false;

            var isOffside = player.TeamDirection == offsideTeamDirection &&
                            offsideCandidates.Contains(player);
            if (isOffside || playerHasControl)
            {
                offsideCandidates.Clear();
                offsideTeamDirection = 0;
            }
            offsideExemptionDirection = 0;

            if (!isOffside)
                return false;

            var spot = new Vector3(
                Mathf.Clamp(player.transform.position.x, -PitchWidth * 0.5f + 1f, PitchWidth * 0.5f - 1f),
                0.14f,
                Mathf.Clamp(player.transform.position.z, -PitchLength * 0.5f + 1f, PitchLength * 0.5f - 1f));
            commentary = "Offside. The defending team will restart play.";
            StartCoroutine(RestartPlay(spot, -player.TeamDirection, false, 0.9f, "OFFSIDE"));
            return true;
        }

        private void UpdateAutoSwitch()
        {
            if (userPlayer == null || ball == null)
                return;

            autoSwitchTimer = Mathf.Max(0f, autoSwitchTimer - Time.deltaTime);
            if (autoSwitchTimer > 0f)
                return;

            var owner = ball.Owner;
            if (owner == null || owner.TeamDirection == userPlayer.TeamDirection)
                return;

            var ballPosition = ball.Position;
            var userDistance = FlatDistance(userPlayer.transform.position, ballPosition);
            var best = FootballPlayerController.FindNearestTo(ballPosition, userPlayer.TeamDirection, true);
            if (best == null || best == userPlayer)
                return;

            var bestDistance = FlatDistance(best.transform.position, ballPosition);
            if (bestDistance > userDistance - 5f)
                return;

            var switched = userPlayer.SwitchToNearestTeammate();
            if (switched != null && switched != userPlayer)
            {
                userPlayer = switched;
                broadcastCamera?.SetControlledPlayer(switched.transform);
                autoSwitchTimer = 0.9f;
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void EndHalf()
        {
            if (half == 0)
            {
                halfTimePending = true;
                live = false;
                commentary = "Half time. The players head in for the break.";
                MatchAudioManager.Instance?.PlayWhistle(false);
                return;
            }

            FinishMatch();
        }

        private void ApplyHomeTactic(MatchTacticPreset preset)
        {
            selectedTactic = preset;
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player.TeamId != 1)
                    continue;

                var ai = player.GetComponent<SimpleFootballAI>();
                if (ai != null)
                    ai.SetTacticPreset(preset);
            }
        }

        private void ApplyOpponentTactic(MatchTacticPreset preset)
        {
            var changed = opponentTactic != preset;
            opponentTactic = preset;
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player.TeamId != -1)
                    continue;

                var ai = player.GetComponent<SimpleFootballAI>();
                if (ai != null)
                    ai.SetTacticPreset(preset);
            }

            if (!changed || !live)
                return;

            commentary = preset switch
            {
                MatchTacticPreset.HighPress => "The visitors push higher to win the ball.",
                MatchTacticPreset.CounterAttack => "The visitors look to break quickly.",
                _ => "The visitors return to a balanced shape."
            };
            nextCommentaryAt = matchElapsed + 14f;
        }

        private void UpdateOpponentTactic()
        {
            var goalDifference = awayScore - homeScore;
            var timeRemaining = RemainingMatchFraction;
            var tactic = opponentBaseTactic;

            if (goalDifference < 0 && (timeRemaining <= 0.42f || goalDifference <= -2))
                tactic = MatchTacticPreset.HighPress;
            else if (goalDifference > 0 && (timeRemaining <= 0.2f || goalDifference >= 2))
                tactic = MatchTacticPreset.CounterAttack;

            ApplyOpponentTactic(tactic);
        }

        private MatchTacticPreset ResolveOpponentBaseTactic()
        {
            if (awayClub == null)
                return MatchTacticPreset.Balanced;

            var identityHash = 0;
            var identity = !string.IsNullOrEmpty(awayClub.Id)
                ? awayClub.Id
                : awayClub.Name ?? string.Empty;
            for (var i = 0; i < identity.Length; i++)
                identityHash = (identityHash * 31 + identity[i]) % 3;

            var styleIndex = (Mathf.Max(0, awayClub.Strength) + identityHash) % 3;
            return (MatchTacticPreset)styleIndex;
        }

        private void ApplyCpuDifficulty(MatchDifficultyPreset preset)
        {
            selectedDifficulty = preset;
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player.TeamId == 1)
                    continue;

                var ai = player.GetComponent<SimpleFootballAI>();
                if (ai != null)
                    ai.SetDifficultyPreset(preset);
            }
        }

        private void ApplyTeammateCpuDifficulty(MatchDifficultyPreset preset)
        {
            selectedTeammateDifficulty = preset;
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player.TeamId != 1 || player.IsUserControlled)
                    continue;

                var ai = player.GetComponent<SimpleFootballAI>();
                if (ai != null)
                    ai.SetDifficultyPreset(preset);
            }
        }

        public void BeginSecondHalf()
        {
            if (!halfTimePending)
                return;

            halfTimePending = false;
            half = 1;
            halfElapsed = 0f;
            commentary = "The second half is under way.";
            SwitchSides();
            StartCoroutine(BeginKickoff(1, 1.05f));
        }

        private void FinishMatch()
        {
            matchFinished = true;
            live = false;
            halfTimePending = false;
            commentary = "Full time! The referee brings the match to an end.";
            goalBannerUntil = 0f;
            MatchAudioManager.Instance?.PlayWhistle(true);

            if (!cupTie || homeScore != awayScore || careerSave == null)
                return;

            var tie = CareerCupSystem.GetUserTie(careerSave);
            if (tie == null)
                return;

            cupShootout = CareerCupSystem.SimulateShootout(careerSave, tie, tie.Round);
            cupShootoutPending = true;
            commentary = cupShootout.UserWon
                ? $"Penalties! {homeTeamName} win the shootout {cupShootout.UserScore}-{cupShootout.OpponentScore}."
                : $"Penalties! {awayTeamName} win the shootout {cupShootout.OpponentScore}-{cupShootout.UserScore}.";
        }

        private void SwitchSides()
        {
            foreach (var controller in FootballPlayerController.All)
            {
                if (controller == null)
                    continue;
                controller.FlipSides();
                var ai = controller.GetComponent<SimpleFootballAI>();
                if (ai != null)
                    ai.FlipSides();
            }

            for (var i = 0; i < playerStarts.Count; i++)
            {
                var entry = playerStarts[i];
                playerStarts[i] = (entry.transform, new Vector3(-entry.start.x, entry.start.y, -entry.start.z));
            }

            userPlayer?.ClearQueuedActions();
        }

        private IEnumerator BeginKickoff(int kickoffTeamDirection, float delay)
        {
            advantagePending = false;
            freeKickPending = false;
            freeKickTaker = null;
            offsideCandidates.Clear();
            offsideTeamDirection = 0;
            offsideExemptionDirection = 0;
            kickoffTaker = null;
            live = false;
            resetting = true;

            if (ball != null)
            {
                ball.ResetBall(new Vector3(0f, 0.14f, 0f));
                previousBallPosition = ball.transform.position;
                hasPreviousBallPosition = true;
            }

            cornerTaker = null;
            cornerShapeHoldUntil = 0f;
            // Select from the original formation so the previous play cannot affect the choice.
            var bestProgress = float.NegativeInfinity;
            foreach (var entry in playerStarts)
            {
                if (entry.transform == null) continue;
                var player = entry.transform.GetComponent<FootballPlayerController>();
                if (player == null || player.TeamDirection != kickoffTeamDirection || player.IsGoalkeeper)
                    continue;
                var progress = entry.start.z * kickoffTeamDirection;
                if (progress <= bestProgress) continue;
                bestProgress = progress;
                kickoffTaker = player;
            }

            foreach (var entry in playerStarts)
            {
                if (entry.transform == null) continue;
                var player = entry.transform.GetComponent<FootballPlayerController>();
                if (player == null) continue;
                var direction = player.TeamDirection;
                var start = entry.start;
                if (player == kickoffTaker)
                    start = new Vector3(0f, start.y, -direction * 0.9f);
                else
                {
                    var depth = Mathf.Max(4f, -direction * start.z);
                    if (direction != kickoffTeamDirection && start.x * start.x + depth * depth < 9.6f * 9.6f)
                        depth = player.Role == PlayerRole.Forward ? 9.6f : 13f;
                    start.z = -direction * depth;
                }
                player.ClearQueuedActions();
                player.Body.linearVelocity = Vector3.zero;
                player.Body.angularVelocity = Vector3.zero;
                entry.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.forward * direction));
            }

            yield return new WaitForSeconds(delay);
            resetting = false;
            if (ball != null && kickoffTaker != null)
            {
                if (userPlayer != null && userPlayer.TeamId == kickoffTaker.TeamId)
                    SetControlledPlayer(kickoffTaker);
                ball.ForcePossession(kickoffTaker);
            }

            goalBanner = "KICK OFF";
            goalBannerUntil = Time.time + 1.1f;
            live = true;
            MatchAudioManager.Instance?.StartCrowdAmbience();
            MatchAudioManager.Instance?.PlayWhistle(false);
        }

        private void HandleOutOfPlay(Vector3 position, Vector3 previousPosition)
        {
            if (resetting)
                return;

            var lastDirection = LastTouchDirection();
            var exit = PitchBoundary.Classify(previousPosition.x, previousPosition.y, previousPosition.z,
                position.x, position.y, position.z, ball.WorldRadius, out var crossing);
            if (exit == PitchExit.Touchline)
            {
                var awarded = lastDirection == 0 ? 1 : -lastDirection;
                var crossingZ = crossing;
                var spot = new Vector3(
                    Mathf.Sign(position.x) * (PitchWidth * 0.5f - 0.5f),
                    0.14f,
                    Mathf.Clamp(crossingZ, -PitchLength * 0.5f + 0.5f, PitchLength * 0.5f - 0.5f));
                StartCoroutine(RestartPlay(spot, awarded, false, 1.05f, "THROW-IN"));
                return;
            }

            if (exit == PitchExit.Goal)
            {
                ResolveGoal(position.z < 0f);
                return;
            }

            if (exit == PitchExit.GoalLine)
            {
                var crossingX = crossing;
                var side = Mathf.Sign(position.z) >= 0f ? 1 : -1;
                var defendingDirection = -side;
                if (lastDirection == defendingDirection)
                {
                    var awarded = -defendingDirection;
                    var cornerX = Mathf.Sign(crossingX == 0f ? position.x : crossingX) *
                                  (PitchWidth * 0.5f - 0.5f);
                    var spot = new Vector3(cornerX, 0.14f, side * (PitchLength * 0.5f - 0.5f));
                    StartCoroutine(RestartPlay(spot, awarded, false, 1.3f, "CORNER"));
                }
                else
                {
                    var spot = new Vector3(0f, 0.14f, side * (PitchLength * 0.5f - 5.5f));
                    StartCoroutine(RestartPlay(spot, defendingDirection, true, 1.1f, "GOAL KICK"));
                }
                return;
            }

            if (position.y < -2f)
                StartCoroutine(RestartPlay(new Vector3(0f, 0.14f, 0f), 1, false, 0.8f, "RESTART"));
        }

        private void ResolveGoal(bool homeGoal)
        {
            var scorer = ball.LastKicker;
            var scorerController = scorer != null ? scorer.GetComponent<FootballPlayerController>() : null;
            var scoringDirection = homeGoal ? -1 : 1;
            var isGoalKick = ball.IsDirectGoalKickDelivery;
            if ((isGoalKick || ball.IsDirectCornerDelivery) && scorerController != null &&
                scorerController.TeamDirection != scoringDirection)
            {
                HandleGoalKickOrCornerOwnGoal(homeGoal, scorerController, isGoalKick);
                return;
            }

            if (ball.IsDirectKickoffDelivery && scorerController != null &&
                scorerController.TeamDirection != scoringDirection)
            {
                HandleKickoffOwnGoal(homeGoal, scorerController);
                return;
            }

            if (ball.IsDirectFreeKickDelivery && scorerController != null &&
                scorerController.TeamDirection != scoringDirection)
            {
                HandleDirectFreeKickOwnGoal(homeGoal, scorerController);
                return;
            }

            var isThrowIn = ball.IsDirectThrowInDelivery;
            if ((isThrowIn || ball.IsIndirectFreeKickDelivery) && scorerController != null)
            {
                HandleDirectRestartGoal(homeGoal, scorerController, isThrowIn);
                return;
            }
            if (scorerController != null && scorerController.TeamDirection == scoringDirection)
            {
                // Only celebrate when the last touch belongs to the team awarded the goal.
                scorer.GetComponent<FootballMotionAnimator>()?.TriggerCelebration();
                broadcastCamera?.FocusCelebration(scorer);
            }

            RegisterGoal(homeGoal);
        }

        public bool AwardFoul(int fouledTeamDirection, Vector3 foulPosition)
        {
            if (!live || resetting || matchFinished || advantagePending)
                return false;

            var awardedDirection = fouledTeamDirection >= 0 ? 1 : -1;
            var spot = new Vector3(
                Mathf.Clamp(foulPosition.x, -PitchWidth * 0.5f + 1f, PitchWidth * 0.5f - 1f),
                0.14f,
                Mathf.Clamp(foulPosition.z, -PitchLength * 0.5f + 1f, PitchLength * 0.5f - 1f));
            var attackingProgress = spot.z * awardedDirection;
            var inPenaltyArea = Mathf.Abs(spot.x) <= 20.16f && attackingProgress >= 36f;
            var label = inPenaltyArea ? "PENALTY" : "FREE KICK";

            if (inPenaltyArea)
                spot = new Vector3(0f, 0.14f, awardedDirection * 41.5f);

            advantagePending = true;
            commentary = "Advantage. Play on.";
            MatchAudioManager.Instance?.PlayWhistle(false);
            StartCoroutine(ResolveFoulAdvantage(spot, awardedDirection, label));
            return true;
        }

        private IEnumerator ResolveFoulAdvantage(Vector3 spot, int awardedDirection, string label)
        {
            var advantageEnd = Time.time + 1.25f;
            while (Time.time < advantageEnd)
            {
                if (paused)
                {
                    yield return null;
                    continue;
                }

                if (matchFinished || resetting || !live)
                {
                    advantagePending = false;
                    yield break;
                }

                var currentOwner = ball != null ? ball.Owner : null;
                var currentLastKicker = ball != null && ball.LastKicker != null
                    ? ball.LastKicker.GetComponent<FootballPlayerController>()
                    : null;
                var opponentHasBall = currentOwner != null &&
                                      currentOwner.TeamDirection != awardedDirection;
                var opponentLastTouchedLooseBall = currentOwner == null &&
                    currentLastKicker != null && currentLastKicker.TeamDirection != awardedDirection;
                if (opponentHasBall || opponentLastTouchedLooseBall)
                    break;

                yield return null;
            }

            if (!advantagePending)
                yield break;

            advantagePending = false;
            if (matchFinished || resetting || !live)
                yield break;

            var owner = ball != null ? ball.Owner : null;
            var lastKicker = ball != null && ball.LastKicker != null
                ? ball.LastKicker.GetComponent<FootballPlayerController>()
                : null;
            var advantageRetained = owner != null && owner.TeamDirection == awardedDirection ||
                                    owner == null && lastKicker != null &&
                                    lastKicker.TeamDirection == awardedDirection;

            if (advantageRetained)
            {
                commentary = "Advantage played. Play continues.";
                yield break;
            }

            commentary = "The referee brings play back for a foul.";
            StartCoroutine(RestartPlay(spot, awardedDirection, false, 0.8f, label));
        }

        private static bool IsInsideGoalKickPenaltyArea(
            FootballPlayerController player, int goalKickTeamDirection)
        {
            if (player == null)
                return false;

            var position = player.transform.position;
            var distanceFromGoal = position.z * -goalKickTeamDirection;
            return Mathf.Abs(position.x) <= 20.2f &&
                   distanceFromGoal >= PitchLength * 0.5f - 16.5f &&
                   distanceFromGoal <= PitchLength * 0.5f;
        }

        private void StageGoalKickOpponents(int awardedDirection)
        {
            var outsidePenaltyAreaZ = -awardedDirection * (PitchLength * 0.5f - 16.5f - 0.65f);
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player.TeamDirection == awardedDirection ||
                    !IsInsideGoalKickPenaltyArea(player, awardedDirection))
                    continue;

                var position = player.transform.position;
                position.z = outsidePenaltyAreaZ;
                player.transform.position = position;
                if (player.Body != null)
                {
                    player.Body.linearVelocity = Vector3.zero;
                    player.Body.angularVelocity = Vector3.zero;
                }
            }
        }

        private void PrepareThrowIn(
            Vector3 spot, int awardedDirection, FootballPlayerController taker)
        {
            var side = Mathf.Sign(spot.x);
            if (side == 0f)
                side = 1f;

            var throwPoint = new Vector3(side * PitchWidth * 0.5f, 0f, spot.z);
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player == taker || player.TeamDirection == awardedDirection)
                    continue;

                var offset = player.transform.position - throwPoint;
                offset.y = 0f;
                if (offset.sqrMagnitude >= 2f * 2f)
                    continue;

                var direction = offset.sqrMagnitude < 0.01f
                    ? new Vector3(-side, 0f, 0f)
                    : offset.normalized;
                if (direction.x * side > 0f)
                    direction.x *= -1f;

                var position = throwPoint + direction * 2.15f;
                position.x = Mathf.Clamp(position.x, -PitchWidth * 0.5f + 0.05f, PitchWidth * 0.5f - 0.05f);
                position.z = Mathf.Clamp(position.z, -PitchLength * 0.5f + 0.05f, PitchLength * 0.5f - 0.05f);
                var distance = Vector2.Distance(
                    new Vector2(position.x, position.z), new Vector2(throwPoint.x, throwPoint.z));
                if (distance < 2.01f)
                {
                    position = throwPoint + new Vector3(-side * 2.15f, 0f, 0f);
                    position.z = Mathf.Clamp(position.z, -PitchLength * 0.5f + 0.05f,
                        PitchLength * 0.5f - 0.05f);
                }

                position.y = player.transform.position.y;
                player.transform.position = position;
                if (player.Body != null)
                {
                    player.Body.linearVelocity = Vector3.zero;
                    player.Body.angularVelocity = Vector3.zero;
                }
            }
        }

        private void PrepareFreeKickWall(Vector3 spot, int awardedDirection, FootballPlayerController taker)
        {
            if (taker == null)
                return;

            freeKickPending = true;
            freeKickTaker = taker;

            var goal = new Vector3(0f, 0f, awardedDirection * PitchLength * 0.5f);
            var towardGoal = goal - new Vector3(spot.x, 0f, spot.z);
            towardGoal.y = 0f;
            if (towardGoal.sqrMagnitude < 0.01f)
                towardGoal = new Vector3(0f, 0f, awardedDirection);
            towardGoal.Normalize();

            var distanceToGoal = Vector3.Distance(new Vector3(spot.x, 0f, spot.z), goal);
            var setWall = spot.z * awardedDirection >= 0f && distanceToGoal <= 32f;
            var wallPlayers = new HashSet<FootballPlayerController>();
            if (setWall)
            {
                var wallCount = distanceToGoal < 18f ? 5 : distanceToGoal < 25f ? 4 : 3;
                var wallCenter = new Vector3(spot.x, 0f, spot.z) + towardGoal * 9.5f;
                var wallSide = new Vector3(-towardGoal.z, 0f, towardGoal.x);
                var candidates = FootballPlayerController.All
                    .Where(player => player != null && player != taker &&
                                     player.TeamDirection != awardedDirection && !player.IsGoalkeeper)
                    .OrderBy(player => FlatDistance(player.transform.position, wallCenter))
                    .Take(wallCount)
                    .ToList();

                for (var i = 0; i < candidates.Count; i++)
                {
                    var player = candidates[i];
                    wallPlayers.Add(player);
                    var lateralOffset = (i - (candidates.Count - 1) * 0.5f) * 0.95f;
                    var position = wallCenter + wallSide * lateralOffset;
                    position.x = Mathf.Clamp(position.x, -PitchWidth * 0.5f + 1f, PitchWidth * 0.5f - 1f);
                    position.z = Mathf.Clamp(position.z, -PitchLength * 0.5f + 1f, PitchLength * 0.5f - 1f);
                    var wallDistance = Vector2.Distance(
                        new Vector2(position.x, position.z), new Vector2(spot.x, spot.z));
                    if (wallDistance < 9.5f)
                    {
                        position += towardGoal * (9.7f - wallDistance);
                        position.x = Mathf.Clamp(position.x, -PitchWidth * 0.5f + 1f, PitchWidth * 0.5f - 1f);
                        position.z = Mathf.Clamp(position.z, -PitchLength * 0.5f + 1f, PitchLength * 0.5f - 1f);
                    }
                    position.y = player.transform.position.y;
                    player.transform.position = position;
                    player.transform.rotation = Quaternion.LookRotation(-towardGoal, Vector3.up);
                    if (player.Body != null)
                    {
                        player.Body.linearVelocity = Vector3.zero;
                        player.Body.angularVelocity = Vector3.zero;
                    }
                }
            }

            // Move any nearby player outside the free-kick radius while preserving their side of the play.
            foreach (var player in FootballPlayerController.All)
            {
                if (player == null || player == taker || player.TeamDirection == awardedDirection ||
                    wallPlayers.Contains(player))
                    continue;

                var offset = player.transform.position - spot;
                offset.y = 0f;
                if (offset.sqrMagnitude >= 9.5f * 9.5f)
                    continue;

                if (offset.sqrMagnitude < 0.01f)
                    offset = -towardGoal;
                var position = spot + offset.normalized * 9.6f;
                position.x = Mathf.Clamp(position.x, -PitchWidth * 0.5f + 1f, PitchWidth * 0.5f - 1f);
                position.z = Mathf.Clamp(position.z, -PitchLength * 0.5f + 1f, PitchLength * 0.5f - 1f);
                var stagedDistance = Vector2.Distance(
                    new Vector2(position.x, position.z), new Vector2(spot.x, spot.z));
                if (stagedDistance < 9.5f)
                {
                    var safeDirection = new Vector3(-Mathf.Sign(spot.x), 0f, -Mathf.Sign(spot.z));
                    if (safeDirection.sqrMagnitude < 0.01f)
                        safeDirection = -towardGoal;
                    position = spot + safeDirection.normalized * 9.6f;
                    position.x = Mathf.Clamp(position.x, -PitchWidth * 0.5f + 1f, PitchWidth * 0.5f - 1f);
                    position.z = Mathf.Clamp(position.z, -PitchLength * 0.5f + 1f, PitchLength * 0.5f - 1f);
                }
                position.y = player.transform.position.y;
                player.transform.position = position;
                if (player.Body != null)
                {
                    player.Body.linearVelocity = Vector3.zero;
                    player.Body.angularVelocity = Vector3.zero;
                }
            }
        }

        private IEnumerator RestartPlay(Vector3 spot, int awardedDirection, bool useGoalkeeper, float delay, string label)
        {
            advantagePending = false;
            freeKickPending = false;
            freeKickTaker = null;
            offsideCandidates.Clear();
            offsideTeamDirection = 0;
            offsideExemptionDirection = label == "THROW-IN" || label == "CORNER" || label == "GOAL KICK"
                ? awardedDirection
                : 0;
            resetting = true;
            live = false;
            cornerPrepActive = false;
            cornerTaker = null;
            cornerShapeHoldUntil = 0f;
            penaltyPending = label == "PENALTY";
            penaltyTaker = null;
            throwInTaker = null;
            indirectFreeKickTaker = null;
            directFreeKickTaker = null;
            goalKickTaker = null;
            cornerRestartTaker = null;

            if (ball != null)
            {
                ball.ResetBall(spot);
                previousBallPosition = ball.transform.position;
                hasPreviousBallPosition = true;
            }

            yield return null;

            var userTakesRestart = userPlayer != null &&
                                   userPlayer.TeamDirection == awardedDirection &&
                                   (label == "THROW-IN" || label == "PENALTY" || label == "FREE KICK" ||
                                    label == "OFFSIDE" || label == "INDIRECT FREE KICK");
            var taker = useGoalkeeper
                ? FindGoalkeeper(awardedDirection)
                : userTakesRestart
                    ? userPlayer
                    : label == "PENALTY" || label == "FREE KICK"
                        ? FindBestFinishingTaker(awardedDirection) ??
                          FootballPlayerController.FindNearestTo(spot, awardedDirection, true)
                        : FootballPlayerController.FindNearestTo(spot, awardedDirection, true);
            if (label == "THROW-IN")
                throwInTaker = taker;
            if (label == "OFFSIDE" || label == "INDIRECT FREE KICK")
                indirectFreeKickTaker = taker;
            if (label == "FREE KICK")
                directFreeKickTaker = taker;
            if (label == "GOAL KICK")
                goalKickTaker = taker;
            if (label == "CORNER")
                cornerRestartTaker = taker;

            if (taker != null && ball != null)
            {
                var standPosition = label == "THROW-IN"
                    ? new Vector3(
                        Mathf.Sign(spot.x) * PitchWidth * 0.5f,
                        taker.transform.position.y,
                        spot.z)
                    : spot - new Vector3(0f, 0f, awardedDirection * 0.8f);
                standPosition.y = taker.transform.position.y;
                taker.transform.position = standPosition;
                var facing = label == "THROW-IN"
                    ? new Vector3(-Mathf.Sign(spot.x), 0f, 0f)
                    : new Vector3(0f, 0f, awardedDirection);
                taker.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
                if (taker.Body != null)
                {
                    taker.Body.linearVelocity = Vector3.zero;
                    taker.Body.angularVelocity = Vector3.zero;
                }
                if (label == "GOAL KICK")
                    StageGoalKickOpponents(awardedDirection);
                if (label == "THROW-IN")
                    PrepareThrowIn(spot, awardedDirection, taker);
                ball.ForcePossession(taker);
                if (label == "FREE KICK")
                    PrepareFreeKickWall(spot, awardedDirection, taker);

                if (label == "PENALTY")
                {
                    penaltyTaker = taker;
                    var goalkeeper = FindGoalkeeper(-awardedDirection);
                    if (goalkeeper != null)
                    {
                        goalkeeper.transform.position = new Vector3(
                            0f, goalkeeper.transform.position.y, awardedDirection * (PitchLength * 0.5f - 0.1f));
                        goalkeeper.transform.rotation = Quaternion.LookRotation(
                            new Vector3(0f, 0f, -awardedDirection), Vector3.up);
                        if (goalkeeper.Body != null)
                        {
                            goalkeeper.Body.linearVelocity = Vector3.zero;
                            goalkeeper.Body.angularVelocity = Vector3.zero;
                        }
                    }

                    // Keep every other player behind the mark and outside the box until the kick.
                    var stagedPlayerIndex = 0;
                    foreach (var player in FootballPlayerController.All)
                    {
                        if (player == null || player == taker || player == goalkeeper)
                            continue;

                        var row = stagedPlayerIndex / 10;
                        var column = stagedPlayerIndex % 10;
                        var x = (column - 4.5f) * 5.2f;
                        var behindSpot = 10.5f + row * 3.5f;
                        player.transform.position = new Vector3(
                            x, player.transform.position.y, spot.z - awardedDirection * behindSpot);
                        player.transform.rotation = Quaternion.LookRotation(
                            new Vector3(0f, 0f, awardedDirection), Vector3.up);
                        if (player.Body != null)
                        {
                            player.Body.linearVelocity = Vector3.zero;
                            player.Body.angularVelocity = Vector3.zero;
                        }
                        stagedPlayerIndex++;
                    }
                }
            }

            goalBanner = label;
            goalBannerUntil = Time.time + delay;
            commentary = label switch
            {
                "CORNER" => "A corner kick is awarded. Bodies pile into the box.",
                "GOAL KICK" => "The goalkeeper will restart play from the back.",
                "FREE KICK" => "A free kick is awarded after a foul.",
                "PENALTY" => "A penalty kick is awarded.",
                "THROW-IN" => "A throw-in restarts the game down the touchline.",
                "OFFSIDE" => "An offside offence is given. The other team takes an indirect free kick.",
                "INDIRECT FREE KICK" => "A restart taker touched the ball twice. Indirect free kick.",
                _ => "Play restarts."
            };

            if (label == "CORNER" && taker != null && userPlayer != null && taker.TeamId == userPlayer.TeamId)
            {
                BeginCornerPreparation(spot, awardedDirection, taker);
                yield return new WaitUntil(() => !cornerPrepActive || matchFinished);
            }
            else
            {
                yield return new WaitForSeconds(delay);
            }

            resetting = false;
            if (!matchFinished)
                live = true;
        }

        private void BeginCornerPreparation(Vector3 spot, int awardedDirection, FootballPlayerController taker)
        {
            cornerPrepActive = true;
            cornerPrepDirection = awardedDirection;
            cornerPrepSpot = spot;
            cornerTaker = taker;
            goalBanner = "CORNER SETUP";
            goalBannerUntil = float.PositiveInfinity;
            commentary = "Move into space before delivering the corner.";

            var runnerTarget = new Vector3(0f, 0f, awardedDirection * 39f);
            FootballPlayerController runner = null;
            var bestDistance = float.MaxValue;
            foreach (var candidate in FootballPlayerController.All)
            {
                if (candidate == null || candidate == taker || candidate.IsGoalkeeper ||
                    candidate.TeamDirection != awardedDirection)
                    continue;

                var position = candidate.transform.position;
                var distance = Vector2.Distance(
                    new Vector2(position.x, position.z), new Vector2(runnerTarget.x, runnerTarget.z));
                if (candidate.Role == PlayerRole.Forward)
                    distance -= 3f;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    runner = candidate;
                }
            }

            if (runner != null)
                SetControlledPlayer(runner);
        }

        private void ConfirmCornerPreparation()
        {
            if (!cornerPrepActive)
                return;

            cornerPrepActive = false;
            cornerShapeHoldUntil = float.PositiveInfinity;
            if (cornerTaker != null)
                SetControlledPlayer(cornerTaker);
            goalBanner = "CORNER";
            goalBannerUntil = Time.time + 1.15f;
            commentary = "Corner set. Deliver into the box or play short.";
        }

        private void SetControlledPlayer(FootballPlayerController selected)
        {
            if (selected == null)
                return;
            if (userPlayer != null && userPlayer != selected)
            {
                userPlayer.SetUserControlled(false);
                var previousAI = userPlayer.GetComponent<SimpleFootballAI>();
                if (previousAI != null) previousAI.enabled = true;
            }

            var selectedAI = selected.GetComponent<SimpleFootballAI>();
            if (selectedAI != null) selectedAI.enabled = false;
            selected.SetUserControlled(true);
            userPlayer = selected;
            broadcastCamera?.SetControlledPlayer(selected.transform);
        }

        private int LastTouchDirection()
        {
            if (ball == null)
                return 0;
            if (ball.Owner != null)
                return ball.Owner.TeamDirection;

            var last = ball.LastKicker;
            var controller = last != null ? last.GetComponent<FootballPlayerController>() : null;
            return controller != null ? controller.TeamDirection : 0;
        }

        private static FootballPlayerController FindBestFinishingTaker(int teamDirection)
        {
            FootballPlayerController best = null;
            var bestRating = float.MinValue;
            foreach (var controller in FootballPlayerController.All)
            {
                if (controller == null || controller.IsGoalkeeper || controller.TeamDirection != teamDirection)
                    continue;

                var rating = controller.ShootingStat * 0.9f + controller.Stamina01 * 0.1f;
                if (rating > bestRating)
                {
                    best = controller;
                    bestRating = rating;
                }
            }

            return best;
        }

        private static FootballPlayerController FindGoalkeeper(int teamDirection)
        {
            foreach (var controller in FootballPlayerController.All)
            {
                if (controller != null && controller.IsGoalkeeper && controller.TeamDirection == teamDirection)
                    return controller;
            }
            return null;
        }

        private void BuildWorld()
        {
            CreateLighting();
            CreatePitch();
            CreateStadiumShell();
            CreateGoals();
            CreateBall();
            CreateTeams();
            CreateBroadcastCamera();
            RuntimeMaterialUtility.UpgradeMaterialsUnder(transform);
        }

        private void CreateLighting()
        {
            StadiumPresentation.ApplyAtmosphere(transform);
            RenderSettings.ambientLight = new Color(0.36f, 0.42f, 0.50f);

            var sun = new GameObject("Stadium Floodlight Sun");
            sun.transform.SetParent(transform);
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.38f;
            light.color = new Color(1f, 0.96f, 0.90f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.74f;
            light.shadowBias = 0.04f;
            light.shadowNormalBias = 0.35f;
            sun.transform.rotation = Quaternion.Euler(48f, -36f, 0f);
            RenderSettings.sun = light;

            for (var i = 0; i < 4; i++)
            {
                var flood = new GameObject($"Floodlight {i + 1}");
                flood.transform.SetParent(transform);
                var spot = flood.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.range = 135f;
                spot.intensity = 1800f;
                spot.spotAngle = 78f;
                spot.color = new Color(0.91f, 0.96f, 1f);
                spot.shadows = LightShadows.None;
                var x = i % 2 == 0 ? -42f : 42f;
                var z = i < 2 ? -54f : 54f;
                flood.transform.position = new Vector3(x, 26f, z);
                flood.transform.LookAt(Vector3.zero);
            }

            var metal = TrackRuntimeAsset(StadiumPresentation.CreateMetalMaterial());
            var glow = TrackRuntimeAsset(StadiumPresentation.CreateFloodlightMaterial());
            StadiumPresentation.CreateDetailedFloodlightTowers(transform, metal, glow);
        }

        private void CreatePitch()
        {
            // Outer stadium apron so pitch margins extend seamlessly to the stands
            var apron = GameObject.CreatePrimitive(PrimitiveType.Plane);
            apron.name = "Stadium Apron";
            apron.transform.SetParent(transform);
            apron.transform.position = new Vector3(0f, -0.02f, 0f);
            apron.transform.localScale = new Vector3(10.8f, 1f, 13.8f);
            apron.GetComponent<Renderer>().sharedMaterial = TrackRuntimeAsset(StadiumPresentation.CreateTechnicalApronMaterial());
            Destroy(apron.GetComponent<Collider>());

            var grass = TrackRuntimeAsset(StadiumPresentation.CreateGrassMaterial());
            var line = CreateMaterial(new Color(0.96f, 0.98f, 1f), 0.18f);

            var pitch = GameObject.CreatePrimitive(PrimitiveType.Plane);
            pitch.name = "3D Pitch";
            pitch.transform.SetParent(transform);
            pitch.transform.localScale = new Vector3(PitchWidth / 10f, 1f, PitchLength / 10f);
            pitch.GetComponent<Renderer>().sharedMaterial = grass;

            const float lineY = 0.012f;
            const float lineH = 0.008f;
            CreateLine(new Vector3(0, lineY, -PitchLength / 2f), new Vector3(PitchWidth, lineH, 0.12f), line);
            CreateLine(new Vector3(0, lineY, PitchLength / 2f), new Vector3(PitchWidth, lineH, 0.12f), line);
            CreateLine(new Vector3(-PitchWidth / 2f, lineY, 0), new Vector3(0.12f, lineH, PitchLength), line);
            CreateLine(new Vector3(PitchWidth / 2f, lineY, 0), new Vector3(0.12f, lineH, PitchLength), line);
            CreateLine(new Vector3(0, lineY, 0), new Vector3(PitchWidth, lineH, 0.12f), line);

            CreatePenaltyBox(-1, line);
            CreatePenaltyBox(1, line);
            CreatePitchDetails(line);
        }

        private void CreatePenaltyBox(int side, Material line)
        {
            var goalZ = side * PitchLength / 2f;
            var boxDepth = 16.5f;
            var boxWidth = 40.32f;
            var insideZ = goalZ - side * boxDepth;
            const float lineY = 0.012f;
            const float lineH = 0.008f;
            CreateLine(new Vector3(0, lineY, insideZ), new Vector3(boxWidth, lineH, 0.12f), line);
            CreateLine(new Vector3(-boxWidth / 2f, lineY, goalZ - side * boxDepth / 2f), new Vector3(0.12f, lineH, boxDepth), line);
            CreateLine(new Vector3(boxWidth / 2f, lineY, goalZ - side * boxDepth / 2f), new Vector3(0.12f, lineH, boxDepth), line);
        }

        private void CreatePitchDetails(Material line)
        {
            var sixYardDepth = 5.5f;
            var sixYardWidth = 18.32f;
            const float lineY = 0.012f;
            const float lineH = 0.008f;
            const float arcY = 0.016f;

            for (var side = -1; side <= 1; side += 2)
            {
                var goalZ = side * PitchLength / 2f;
                var insideZ = goalZ - side * sixYardDepth;

                CreateLine(new Vector3(0f, lineY, insideZ), new Vector3(sixYardWidth, lineH, 0.11f), line);
                CreateLine(new Vector3(-sixYardWidth / 2f, lineY, goalZ - side * sixYardDepth / 2f), new Vector3(0.11f, lineH, sixYardDepth), line);
                CreateLine(new Vector3(sixYardWidth / 2f, lineY, goalZ - side * sixYardDepth / 2f), new Vector3(0.11f, lineH, sixYardDepth), line);

                var penaltyZ = side * (PitchLength / 2f - 11f);
                CreatePitchSpot("Penalty Spot", new Vector3(0f, 0.015f, penaltyZ), line);

                if (side < 0)
                    CreatePitchCurve("South Penalty Arc", new Vector3(0f, arcY, penaltyZ), 9.15f, 36.9f, 143.1f, 36, line);
                else
                    CreatePitchCurve("North Penalty Arc", new Vector3(0f, arcY, penaltyZ), 9.15f, 216.9f, 323.1f, 36, line);
            }

            CreatePitchCurve("Centre Circle", new Vector3(0f, arcY, 0f), 9.15f, 0f, 360f, 64, line);
            CreatePitchSpot("Centre Spot", new Vector3(0f, 0.015f, 0f), line);

            var cornerRadius = 1f;
            CreatePitchCurve("South West Corner Arc", new Vector3(-PitchWidth / 2f, arcY, -PitchLength / 2f), cornerRadius, 0f, 90f, 12, line);
            CreatePitchCurve("South East Corner Arc", new Vector3(PitchWidth / 2f, arcY, -PitchLength / 2f), cornerRadius, 90f, 180f, 12, line);
            CreatePitchCurve("North East Corner Arc", new Vector3(PitchWidth / 2f, arcY, PitchLength / 2f), cornerRadius, 180f, 270f, 12, line);
            CreatePitchCurve("North West Corner Arc", new Vector3(-PitchWidth / 2f, arcY, PitchLength / 2f), cornerRadius, 270f, 360f, 12, line);
        }

        private void CreatePitchSpot(string name, Vector3 position, Material material)
        {
            var spot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spot.name = name;
            spot.transform.SetParent(transform);
            spot.transform.position = position;
            spot.transform.localScale = new Vector3(0.32f, 0.008f, 0.32f);
            spot.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(spot.GetComponent<Collider>());
        }

        private void CreatePitchCurve(string name, Vector3 center, float radius, float startDegrees, float endDegrees, int segments, Material material)
        {
            var curve = new GameObject(name);
            curve.transform.SetParent(transform);

            var renderer = curve.AddComponent<LineRenderer>();
            renderer.useWorldSpace = true;
            renderer.loop = false;
            renderer.positionCount = segments + 1;
            renderer.startWidth = 0.11f;
            renderer.endWidth = 0.11f;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.numCapVertices = 2;
            renderer.numCornerVertices = 2;

            for (var i = 0; i <= segments; i++)
            {
                var angle = Mathf.Lerp(startDegrees, endDegrees, i / (float)segments) * Mathf.Deg2Rad;
                renderer.SetPosition(i, new Vector3(
                    center.x + Mathf.Cos(angle) * radius,
                    center.y,
                    center.z + Mathf.Sin(angle) * radius));
            }
        }

        private void CreateGoalNet(int side, float goalZ, Material material)
        {
            const float depth = 2.5f;
            const int acrossCount = 8;
            const int depthCount = 4;
            const int heightCount = 4;

            var backZ = goalZ + side * depth;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            for (var i = 0; i <= acrossCount; i++)
            {
                var x = Mathf.Lerp(-GoalWidth / 2f, GoalWidth / 2f, i / (float)acrossCount);
                AddNetSegment(vertices, triangles, new Vector3(x, 0.05f, backZ), new Vector3(x, GoalHeight, backZ));
            }

            for (var i = 0; i <= heightCount; i++)
            {
                var y = Mathf.Lerp(0.05f, GoalHeight, i / (float)heightCount);
                AddNetSegment(vertices, triangles, new Vector3(-GoalWidth / 2f, y, backZ), new Vector3(GoalWidth / 2f, y, backZ));
            }

            for (var edge = -1; edge <= 1; edge += 2)
            {
                var x = edge * GoalWidth / 2f;
                for (var i = 0; i <= depthCount; i++)
                {
                    var z = Mathf.Lerp(goalZ, backZ, i / (float)depthCount);
                    AddNetSegment(vertices, triangles, new Vector3(x, 0.05f, z), new Vector3(x, GoalHeight, z));
                }

                for (var i = 0; i <= heightCount; i++)
                {
                    var y = Mathf.Lerp(0.05f, GoalHeight, i / (float)heightCount);
                    AddNetSegment(vertices, triangles, new Vector3(x, y, goalZ), new Vector3(x, y, backZ));
                }
            }

            for (var i = 0; i <= acrossCount; i++)
            {
                var x = Mathf.Lerp(-GoalWidth / 2f, GoalWidth / 2f, i / (float)acrossCount);
                AddNetSegment(vertices, triangles, new Vector3(x, GoalHeight, goalZ), new Vector3(x, GoalHeight, backZ));
            }

            for (var i = 0; i <= depthCount; i++)
            {
                var z = Mathf.Lerp(goalZ, backZ, i / (float)depthCount);
                AddNetSegment(vertices, triangles, new Vector3(-GoalWidth / 2f, GoalHeight, z), new Vector3(GoalWidth / 2f, GoalHeight, z));
            }

            var mesh = new Mesh { name = "Goal Net Mesh" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            var net = new GameObject("Goal Net");
            net.transform.SetParent(transform);
            var filter = net.AddComponent<MeshFilter>();
            var renderer = net.AddComponent<MeshRenderer>();
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            net.AddComponent<RuntimeAssetOwner>().Track(mesh);
        }

        private static void AddNetSegment(List<Vector3> vertices, List<int> triangles, Vector3 start, Vector3 end)
        {
            var direction = (end - start).normalized;
            var side = Vector3.Cross(direction, Vector3.up);
            if (side.sqrMagnitude < 0.001f)
                side = Vector3.Cross(direction, Vector3.forward);
            side = side.normalized * 0.018f;

            var first = vertices.Count;
            vertices.Add(start - side);
            vertices.Add(start + side);
            vertices.Add(end + side);
            vertices.Add(end - side);
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        private void CreateLine(Vector3 position, Vector3 scale, Material material)
        {
            var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
            line.name = "Pitch Line";
            line.transform.SetParent(transform);
            line.transform.position = position;
            line.transform.localScale = scale;
            line.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(line.GetComponent<Collider>());
        }

        private void CreateStadiumShell()
        {
            var concrete = CreateMaterial(new Color(0.11f, 0.13f, 0.17f), 0.35f);
            var seatBase = CreateMaterial(new Color(0.055f, 0.075f, 0.11f), 0.42f);
            var steel = TrackRuntimeAsset(StadiumPresentation.CreateMetalMaterial());
            var canopy = CreateMaterial(new Color(0.04f, 0.055f, 0.085f), 0.58f);

            var homePrim = homeClub != null ? ToColor(homeClub.PrimaryColor) : new Color(0.14f, 0.38f, 0.78f);
            var homeSec = homeClub != null ? ToColor(homeClub.SecondaryColor) : new Color(0.94f, 0.95f, 0.98f);
            var awayPrim = awayClub != null ? ToColor(awayClub.PrimaryColor) : new Color(0.76f, 0.45f, 0.10f);
            var awaySec = awayClub != null ? ToColor(awayClub.SecondaryColor) : new Color(0.95f, 0.93f, 0.86f);

            StadiumPresentation.CreateStadiumStandWithCrowd(
                transform, "West Stand", new Vector3(-48f, 0f, 0f), new Vector3(18f, 12f, 114f),
                homePrim, homeSec, concrete, seatBase, steel, canopy);
            StadiumPresentation.CreateStadiumStandWithCrowd(
                transform, "East Stand", new Vector3(48f, 0f, 0f), new Vector3(18f, 12f, 114f),
                awayPrim, awaySec, concrete, seatBase, steel, canopy);
            StadiumPresentation.CreateStadiumStandWithCrowd(
                transform, "North Stand", new Vector3(0f, 0f, 67f), new Vector3(74f, 12f, 18f),
                homePrim, homeSec, concrete, seatBase, steel, canopy);
            StadiumPresentation.CreateStadiumStandWithCrowd(
                transform, "South Stand", new Vector3(0f, 0f, -67f), new Vector3(74f, 12f, 18f),
                awayPrim, awaySec, concrete, seatBase, steel, canopy);

            var fascia = TrackRuntimeAsset(StadiumPresentation.CreateAdBoardMaterial(new Color(0.12f, 0.68f, 0.9f)));
            CreateStadiumBlock("West LED Fascia", new Vector3(-37.2f, 0.85f, 0f), new Vector3(0.35f, 0.8f, 104f), fascia);
            CreateStadiumBlock("East LED Fascia", new Vector3(37.2f, 0.85f, 0f), new Vector3(0.35f, 0.8f, 104f), fascia);
            CreateStadiumBlock("North LED Fascia", new Vector3(0f, 0.85f, 54.4f), new Vector3(68f, 0.8f, 0.35f), fascia);
            CreateStadiumBlock("South LED Fascia", new Vector3(0f, 0.85f, -54.4f), new Vector3(68f, 0.8f, 0.35f), fascia);

            var flagAccent = CreateMaterial(new Color(0.96f, 0.42f, 0.14f), 0.35f);
            StadiumPresentation.CreateDugoutsAndCornerFlags(transform, steel, flagAccent, homePrim, awayPrim);
        }

        private void CreateStadiumBlock(string name, Vector3 position, Vector3 scale, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(transform);
            block.transform.position = position;
            block.transform.localScale = scale;
            block.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(block.GetComponent<Collider>());
        }

        private void CreateGoals()
        {
            var white = CreateMaterial(new Color(0.97f, 0.98f, 1f), 0.48f);
            CreateGoal(-1, white);
            CreateGoal(1, white);
        }

        private void CreateGoal(int side, Material material)
        {
            var z = side * PitchLength / 2f;
            var left = -GoalWidth / 2f - 0.06f;
            var right = GoalWidth / 2f + 0.06f;

            // Cylindrical goalposts and crossbar with physics colliders
            CreateCylindricalPost(new Vector3(left, GoalHeight / 2f, z), Quaternion.identity, new Vector3(0.12f, GoalHeight * 0.5f, 0.12f), material, true);
            CreateCylindricalPost(new Vector3(right, GoalHeight / 2f, z), Quaternion.identity, new Vector3(0.12f, GoalHeight * 0.5f, 0.12f), material, true);
            CreateCylindricalPost(new Vector3(0f, GoalHeight + 0.06f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.12f, (GoalWidth + 0.24f) * 0.5f, 0.12f), material, true);

            // Back ground frame & rear stanchions
            var backZ = z + side * 2.5f;
            CreateCylindricalPost(new Vector3(0f, 0.04f, backZ), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.08f, GoalWidth * 0.5f, 0.08f), material, false);
            CreateCylindricalPost(new Vector3(left, 0.04f, z + side * 1.25f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.08f, 1.25f, 0.08f), material, false);
            CreateCylindricalPost(new Vector3(right, 0.04f, z + side * 1.25f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.08f, 1.25f, 0.08f), material, false);
            CreateCylindricalPost(new Vector3(left, GoalHeight * 0.5f, backZ), Quaternion.identity, new Vector3(0.07f, GoalHeight * 0.5f, 0.07f), material, false);
            CreateCylindricalPost(new Vector3(right, GoalHeight * 0.5f, backZ), Quaternion.identity, new Vector3(0.07f, GoalHeight * 0.5f, 0.07f), material, false);

            CreateGoalNet(side, z, material);
        }

        private void CreateCylindricalPost(Vector3 position, Quaternion rotation, Vector3 scale, Material material, bool keepCollider)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = keepCollider ? "Goal Post" : "Goal Frame";
            post.transform.SetParent(transform);
            post.transform.SetPositionAndRotation(position, rotation);
            post.transform.localScale = scale;
            post.GetComponent<Renderer>().sharedMaterial = material;
            if (!keepCollider)
                Destroy(post.GetComponent<Collider>());
        }

        private void CreateBall()
        {
            var ballObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ballObject.name = "FC2026 Match Ball";
            ballObject.transform.SetParent(transform);
            ballObject.transform.position = new Vector3(0f, 0.14f, 0f);
            ballObject.transform.localScale = Vector3.one * 0.22f;
            ballObject.GetComponent<Renderer>().sharedMaterial = TrackRuntimeAsset(StadiumPresentation.CreateBallMaterial());
            ballObject.AddComponent<Rigidbody>();
            ball = ballObject.AddComponent<BallController>();
            previousBallPosition = ballObject.transform.position;
            hasPreviousBallPosition = true;
        }

        private void CreateTeams()
        {
            var homePrimary = homeClub != null ? ToColor(homeClub.PrimaryColor) : new Color(0.96f, 0.96f, 0.99f);
            var homeSecondary = homeClub != null ? ToColor(homeClub.SecondaryColor) : new Color(0.08f, 0.1f, 0.18f);
            var awayPrimary = awayClub != null ? ToColor(awayClub.PrimaryColor) : new Color(0.07f, 0.28f, 0.72f);
            var awaySecondary = awayClub != null ? ToColor(awayClub.SecondaryColor) : new Color(0.03f, 0.08f, 0.2f);
            if (homeClub != null && careerSave != null && homeClub.Id == careerSave.managedClubId)
            {
                var activeKitSlot = CareerKitSystem.GetActiveMatchSlot(careerSave, homeClub.Id);
                homePrimary = CareerKitSystem.GetPrimary(careerSave, homeClub.Id, activeKitSlot, homePrimary);
                homeSecondary = CareerKitSystem.GetSecondary(careerSave, homeClub.Id, activeKitSlot, homeSecondary);
            }
            if (homeClub != null && awayClub != null && ColorDistance(awayPrimary, homePrimary) < 0.4f)
            {
                awayPrimary = ColorDistance(awaySecondary, homePrimary) >= 0.4f
                    ? ToColor(awayClub.SecondaryColor)
                    : homePrimary.grayscale > 0.5f
                        ? new Color(0.07f, 0.12f, 0.26f)
                        : new Color(0.96f, 0.96f, 0.99f);
            }

            var homeShirt = CreateMaterial(homePrimary, 0.3f);
            var awayShirt = CreateMaterial(awayPrimary, 0.32f);
            var homeKeeperColor = homeClub != null ? ToColor(homeClub.GoalkeeperColor) : new Color(0.95f, 0.65f, 0.08f);
            if (homeClub != null && careerSave != null && homeClub.Id == careerSave.managedClubId)
                homeKeeperColor = CareerKitSystem.GetPrimary(careerSave, homeClub.Id, 3, homeKeeperColor);
            var homeKeeper = CreateMaterial(homeKeeperColor, 0.3f);
            var awayKeeper = CreateMaterial(awayClub != null ? ToColor(awayClub.GoalkeeperColor) : new Color(0.88f, 0.17f, 0.22f), 0.3f);
            var homeShorts = CreateMaterial(homeSecondary, 0.35f);
            var awayShorts = CreateMaterial(awaySecondary, 0.35f);

            var homeLineup = BuildLineup(
                CareerTransferSystem.GetSquad(careerSave, homeClub != null ? homeClub.Id : string.Empty), true);
            var awayLineup = BuildLineup(
                CareerTransferSystem.GetSquad(careerSave, awayClub != null ? awayClub.Id : string.Empty), false);

            for (var i = 0; i < homeFormation.Length; i++)
            {
                var player = homeLineup[i];
                var role = RoleForIndex(i, formationId);
                var isUser = i == 9;
                var playerName = player != null ? player.Name : $"Home Player {i + 1}";
                var profile = BuildMatchProfile(player, i, playerName);
                var created = CreatePlayer(
                    playerName,
                    homeFormation[i],
                    role == PlayerRole.Goalkeeper ? homeKeeper : homeShirt,
                    homeShorts,
                    isUser,
                    1,
                    role,
                    profile,
                    i + 1);
                if (isUser)
                    userPlayer = created.GetComponent<FootballPlayerController>();
            }

            for (var i = 0; i < homeFormation.Length; i++)
            {
                var player = awayLineup[i];
                var mirrored = new Vector3(-homeFormation[i].x, 0f, -homeFormation[i].z);
                var role = RoleForIndex(i, formationId);
                var playerName = player != null ? player.Name : $"Away Player {i + 1}";
                var profile = BuildMatchProfile(player, i + 11, playerName);
                CreatePlayer(
                    playerName,
                    mirrored,
                    role == PlayerRole.Goalkeeper ? awayKeeper : awayShirt,
                    awayShorts,
                    false,
                    -1,
                    role,
                    profile,
                    i + 1);
            }

            opponentBaseTactic = ResolveOpponentBaseTactic();
            opponentTactic = MatchTacticPreset.Balanced;
            ApplyOpponentTactic(opponentBaseTactic);
        }

        private static PlayerMatchProfile BuildMatchProfile(WorldPlayer player, int index, string playerName)
        {
            // Keep career ratings and generated appearance data together in one named profile.
            return new PlayerMatchProfile(
                heightScale: HeightScaleFor(player, index),
                widthScale: WidthScaleFor(player, index),
                shooting: ShootingFor(player),
                passing: PassingFor(player),
                defending: DefendingFor(player),
                pace: SpeedFor(player),
                physical: PhysicalFor(player),
                balance: BalanceFor(player),
                agility: AgilityFor(player),
                dribbling: DribblingFor(player),
                skinTone: player != null ? player.SkinTone : WorldHash.Index(playerName, 3),
                hairColor: player != null ? player.HairColor : WorldHash.Index(playerName, 4),
                faceVariant: player != null ? player.FaceVariant : -1,
                leftFooted: player != null && player.LeftFooted);
        }

        private WorldPlayer[] BuildLineup(WorldPlayer[] squad, bool filterUnavailable = false)
        {
            var lineup = new WorldPlayer[homeFormation.Length];
            if (squad == null || squad.Length == 0)
                return lineup;

            var pool = squad;
            if (filterUnavailable && careerSave != null)
            {
                var fit = squad.Where(item => item != null && PlayerProgressionSystem.IsAvailableForSelection(careerSave, item.Id)).ToArray();
                if (fit.Length >= 11)
                    pool = fit;
            }

            var keepers = pool.Where(item => item != null && item.Position == PlayerPosition.Goalkeeper)
                .OrderByDescending(item => item.Overall).ToArray();
            var defenders = pool.Where(item => item != null && item.Position == PlayerPosition.Defender)
                .OrderByDescending(item => item.Overall).ToArray();
            var midfielders = pool.Where(item => item != null && item.Position == PlayerPosition.Midfielder)
                .OrderByDescending(item => item.Overall).ToArray();
            var forwards = pool.Where(item => item != null && item.Position == PlayerPosition.Forward)
                .OrderByDescending(item => item.Overall).ToArray();

            var keeperIndex = 0;
            var defenderIndex = 0;
            var midfielderIndex = 0;
            var forwardIndex = 0;
            for (var i = 0; i < lineup.Length; i++)
            {
                var role = RoleForIndex(i, formationId);
                lineup[i] = role switch
                {
                    PlayerRole.Goalkeeper => NextPlayer(keepers, ref keeperIndex),
                    PlayerRole.Defender => NextPlayer(defenders, ref defenderIndex),
                    PlayerRole.Midfielder => NextPlayer(midfielders, ref midfielderIndex),
                    _ => NextPlayer(forwards, ref forwardIndex)
                };
            }
            return lineup;
        }

        private static WorldPlayer NextPlayer(WorldPlayer[] players, ref int index)
        {
            if (players.Length == 0)
                return null;
            var player = players[Mathf.Min(index, players.Length - 1)];
            index++;
            return player;
        }

        private static PlayerRole RoleForIndex(int index, string formation)
        {
            if (index == 0)
                return PlayerRole.Goalkeeper;

            return formation switch
            {
                "4-2-3-1" => index <= 4 ? PlayerRole.Defender : index <= 9 ? PlayerRole.Midfielder : PlayerRole.Forward,
                "4-4-2" => index <= 4 ? PlayerRole.Defender : index <= 8 ? PlayerRole.Midfielder : PlayerRole.Forward,
                "3-5-2" => index <= 3 ? PlayerRole.Defender : index <= 8 ? PlayerRole.Midfielder : PlayerRole.Forward,
                _ => index <= 4 ? PlayerRole.Defender : index <= 7 ? PlayerRole.Midfielder : PlayerRole.Forward
            };
        }

        private static float Attribute01(int value)
        {
            return Mathf.Clamp01((value - 40f) / 54f);
        }

        private static float ShootingFor(WorldPlayer player)
        {
            return player == null ? 0.6f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Shooting));
        }

        private static float PassingFor(WorldPlayer player)
        {
            return player == null ? 0.6f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Passing));
        }

        private static float DefendingFor(WorldPlayer player)
        {
            return player == null ? 0.6f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Defending));
        }

        private static float PhysicalFor(WorldPlayer player)
        {
            return player == null ? 0.5f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Physical));
        }

        private static float SpeedFor(WorldPlayer player)
        {
            return player == null ? 0.96f : 0.88f + Attribute01(player.Pace) * 0.26f;
        }

        private static float BalanceFor(WorldPlayer player)
        {
            return player == null ? 0.6f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Balance));
        }

        private static float AgilityFor(WorldPlayer player)
        {
            return player == null ? 0.6f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Agility));
        }

        private static float DribblingFor(WorldPlayer player)
        {
            return player == null ? 0.6f : Mathf.Lerp(0.32f, 0.95f, Attribute01(player.Dribbling));
        }

        private static float HeightScaleFor(WorldPlayer player, int index)
        {
            if (player != null)
                return Mathf.Clamp(player.HeightCm / 182f, 0.88f, 1.18f);
            return 0.95f + ((index * 7) % 11) * 0.012f;
        }

        private static float WidthScaleFor(WorldPlayer player, int index)
        {
            if (player != null)
                return Mathf.Clamp(0.9f + Attribute01(player.Physical) * 0.24f, 0.82f, 1.18f);
            return index is 2 or 3 or 9 ? 1.07f : 0.96f;
        }

        private static Color ToColor(WorldColor color)
        {
            return new Color(color.R, color.G, color.B);
        }

        private static float ColorDistance(Color left, Color right)
        {
            var red = left.r - right.r;
            var green = left.g - right.g;
            var blue = left.b - right.b;
            return Mathf.Sqrt(red * red + green * green + blue * blue);
        }

        private static Color SkinColorFor(int skinTone)
        {
            switch (Mathf.Clamp(skinTone, 0, 4))
            {
                case 0:
                    return new Color(0.86f, 0.68f, 0.55f);
                case 1:
                    return new Color(0.76f, 0.56f, 0.42f);
                case 2:
                    return new Color(0.64f, 0.44f, 0.31f);
                case 3:
                    return new Color(0.45f, 0.29f, 0.20f);
                default:
                    return new Color(0.32f, 0.20f, 0.14f);
            }
        }

        private static Color HairColorFor(int hairColor)
        {
            switch (Mathf.Clamp(hairColor, 0, 3))
            {
                case 0:
                    return new Color(0.035f, 0.025f, 0.02f);
                case 1:
                    return new Color(0.13f, 0.08f, 0.05f);
                case 2:
                    return new Color(0.26f, 0.16f, 0.08f);
                default:
                    return new Color(0.62f, 0.48f, 0.24f);
            }
        }

        private GameObject CreatePlayer(string name, Vector3 start, Material shirt, Material shorts,
            bool user, int attackDirection, PlayerRole role, PlayerMatchProfile profile, int shirtNumber = -1)
        {
            var player = new GameObject(name);
            player.transform.SetParent(transform);
            player.transform.position = start;

            var rigidbody = player.AddComponent<Rigidbody>();
            rigidbody.mass = 78f;
            rigidbody.linearDamping = 4.2f;
            rigidbody.angularDamping = 8f;
            rigidbody.constraints = RigidbodyConstraints.FreezeRotation;
            rigidbody.interpolation = RigidbodyInterpolation.Interpolate;

            var capsule = player.AddComponent<CapsuleCollider>();
            capsule.height = 1.82f * profile.HeightScale;
            capsule.radius = 0.31f * profile.WidthScale;
            capsule.center = new Vector3(0, capsule.height / 2f, 0);

            var controller = player.AddComponent<FootballPlayerController>();
            controller.Configure(role, start, attackDirection, profile);
            controller.SetAppearance(shirt, shorts, shirtNumber);
            controller.SetUserControlled(user);

            var styleSeed = (WorldHash.Combine(name) & 0xFFFFFFu) / 16777216f;
            FootballVisualFactory.EnsureAnimatedRig(
                player,
                role == PlayerRole.Goalkeeper,
                styleSeed,
                false,
                profile.SkinTone,
                profile.HairColor,
                profile.FaceVariant,
                shirt,
                shorts,
                shirtNumber);

            var ai = player.AddComponent<SimpleFootballAI>();
            ai.Configure(start, attackDirection, role, role == PlayerRole.Goalkeeper ? 0.9f : profile.Pace);
            ai.SetDifficultyPreset(controller.TeamId == 1
                ? selectedTeammateDifficulty
                : selectedDifficulty);
            ai.enabled = !user;

            playerStarts.Add((player.transform, start));
            return player;
        }

        private void CreateBroadcastCamera()
        {
            var previousHubCamera = transform.Find("Career Hub Camera");
            if (previousHubCamera != null)
                previousHubCamera.gameObject.SetActive(false);

            var cameraObject = new GameObject("Broadcast Camera");
            cameraObject.transform.SetParent(transform);
            cameraObject.transform.position = new Vector3(0f, 27f, -31f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = true;
            camera.depth = 1f;
            cameraObject.AddComponent<AudioListener>();
            broadcastCamera = cameraObject.AddComponent<BroadcastCameraController>();
            broadcastCamera.Configure(ball.transform, userPlayer != null ? userPlayer.transform : null);
        }

        private Material CreateMaterial(Color color, float smoothness)
        {
            return TrackRuntimeAsset(RuntimeMaterialUtility.CreateLitMaterial(color, smoothness));
        }

        private T TrackRuntimeAsset<T>(T asset) where T : Object
        {
            if (asset != null)
            {
                var owner = GetComponent<RuntimeAssetOwner>() ?? gameObject.AddComponent<RuntimeAssetOwner>();
                owner.Track(asset);
            }
            return asset;
        }

        public bool HandleRestartDoubleTouch(FootballPlayerController taker)
        {
            if (taker == null || resetting || matchFinished || !live)
                return false;

            var spot = ball != null ? ball.Position : taker.transform.position;
            spot.y = 0.14f;
            StartCoroutine(RestartPlay(spot, -taker.TeamDirection, false, 0.9f, "INDIRECT FREE KICK"));
            return true;
        }

        public bool HandleGoalKickOrCornerOwnGoal(
            bool homeGoal, FootballPlayerController kicker, bool isGoalKick) =>
            HandleDirectRestartOwnGoal(homeGoal, kicker, isGoalKick ? "goal kick" : "corner kick");

        public bool HandleDirectFreeKickOwnGoal(bool homeGoal, FootballPlayerController kicker) =>
            HandleDirectRestartOwnGoal(homeGoal, kicker, "direct free kick");

        public bool HandleKickoffOwnGoal(bool homeGoal, FootballPlayerController kicker) =>
            HandleDirectRestartOwnGoal(homeGoal, kicker, "kickoff");

        private bool HandleDirectRestartOwnGoal(
            bool homeGoal, FootballPlayerController kicker, string restartName)
        {
            if (kicker == null || resetting || matchFinished || !live)
                return false;

            var goalDirection = homeGoal ? -1 : 1;
            var awardedDirection = -kicker.TeamDirection;
            var side = Mathf.Sign(ball != null ? ball.Position.x : 0f);
            if (side == 0f)
                side = 1f;
            var spot = new Vector3(
                side * (PitchWidth * 0.5f - 0.5f),
                0.14f,
                goalDirection * (PitchLength * 0.5f - 0.5f));
            commentary = $"A {restartName} went straight into the kicker's own goal. Corner.";
            StartCoroutine(RestartPlay(spot, awardedDirection, false, 1.3f, "CORNER"));
            return true;
        }

        public bool HandleDirectRestartGoal(bool homeGoal, FootballPlayerController kicker, bool isThrowIn)
        {
            if (kicker == null || resetting || matchFinished || !live)
                return false;

            var goalDirection = homeGoal ? -1 : 1;
            var awardedDirection = -kicker.TeamDirection;
            var restartName = isThrowIn ? "throw-in" : "indirect free kick";
            if (kicker.TeamDirection == goalDirection)
            {
                // Neither restart can score directly into the opponents' goal.
                var spot = new Vector3(0f, 0.14f, goalDirection * (PitchLength * 0.5f - 5.5f));
                commentary = $"A {restartName} went straight into the goal. Goal kick.";
                StartCoroutine(RestartPlay(spot, awardedDirection, true, 1.1f, "GOAL KICK"));
            }
            else
            {
                // Either restart entering the kicker's own goal gives the opponents a corner.
                var side = Mathf.Sign(ball != null ? ball.Position.x : 0f);
                if (side == 0f)
                    side = 1f;
                var spot = new Vector3(
                    side * (PitchWidth * 0.5f - 0.5f),
                    0.14f,
                    goalDirection * (PitchLength * 0.5f - 0.5f));
                commentary = $"A {restartName} went straight into the kicker's own goal. Corner.";
                StartCoroutine(RestartPlay(spot, awardedDirection, false, 1.3f, "CORNER"));
            }

            return true;
        }

        public void RegisterGoal(bool homeGoal)
        {
            if (resetting || matchFinished || !live)
                return;

            offsideCandidates.Clear();
            offsideTeamDirection = 0;
            offsideExemptionDirection = 0;
            var goalSide = homeGoal ? -1 : 1;
            var scoringTeamId = 1;
            foreach (var controller in FootballPlayerController.All)
            {
                if (controller != null && controller.TeamDirection == goalSide)
                {
                    scoringTeamId = controller.TeamId;
                    break;
                }
            }

            if (scoringTeamId == 1) homeScore++;
            else awayScore++;

            var scoringName = scoringTeamId == 1 ? homeTeamName : awayTeamName;
            goalBanner = $"GOAL — {scoringName.ToUpperInvariant()}";
            commentary = $"GOAL for {scoringName}! The crowd erupts!";
            nextCommentaryAt = matchElapsed + 14f;
            goalBannerUntil = Time.time + 2.4f;
            MatchAudioManager.Instance?.PlayGoalCelebration();
            StartCoroutine(ResetAfterGoal(homeGoal));
        }

        private IEnumerator ResetAfterGoal(bool homeGoal)
        {
            resetting = true;
            live = false;
            if (ball != null)
            {
                ball.Body.linearVelocity = Vector3.zero;
                ball.Body.angularVelocity = Vector3.zero;
            }

            yield return new WaitForSeconds(1.5f);
            yield return StartCoroutine(BeginKickoff(homeGoal ? 1 : -1, 0.9f));
            resetting = false;
        }

        private void OnGUI()
        {
            if (styleScreenWidth != Screen.width || styleScreenHeight != Screen.height)
            {
                styleScreenWidth = Screen.width;
                styleScreenHeight = Screen.height;
                scoreStyle = helpStyle = goalStyle = null;
                buttonStyle = primaryButtonStyle = flowButtonStyle = panelStyle = null;
                labelSmallStyle = commentaryStyle = fullTimeStyle = null;
                teamNameStyle = clockStyle = brandStyle = scoreboardStyle = statStyle = null;
                pauseIconStyle = pauseCloseStyle = actionPrimaryStyle = actionSecondaryStyle = null;
                actionChargePrimaryStyle = actionChargeSecondaryStyle = null;
            }

            scoreStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(30f, 18, 34), HubTheme.TextColor, TextAnchor.MiddleCenter, true);
            helpStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(52f, 13, 24), HubTheme.SecondaryTextColor, TextAnchor.UpperLeft, true, true);
            goalStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(12f, 38, 82), HubTheme.GoldTextColor, TextAnchor.MiddleCenter, true);

            var hudButtonFontSize = Mathf.Clamp(
                Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.105f, 62f, 88f) / 6f), 10, 16);
            buttonStyle ??= HubTheme.SecondaryButton(hudButtonFontSize);
            primaryButtonStyle ??= HubTheme.PrimaryButton(hudButtonFontSize);
            flowButtonStyle ??= HubTheme.PrimaryButton(HubTheme.ResponsiveFontSize(36f, 14, 22));
            panelStyle ??= HubTheme.Panel();
            labelSmallStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(65f, 11, 18), HubTheme.SecondaryTextColor, TextAnchor.MiddleCenter, true);
            labelSmallStyle.clipping = TextClipping.Ellipsis;
            teamNameStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(56f, 11, 17), HubTheme.TextColor, TextAnchor.MiddleCenter, true);
            teamNameStyle.clipping = TextClipping.Clip;
            clockStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(62f, 10, 16), HubTheme.SecondaryTextColor, TextAnchor.MiddleCenter, true);
            clockStyle.clipping = TextClipping.Ellipsis;
            brandStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(64f, 10, 16), HubTheme.AccentTextColor, TextAnchor.MiddleCenter, true);
            scoreboardStyle ??= HubTheme.Card();
            statStyle ??= HubTheme.Label(
                HubTheme.ResponsiveFontSize(90f, 9, 13), HubTheme.SecondaryTextColor, TextAnchor.MiddleCenter, true);
            statStyle.clipping = TextClipping.Ellipsis;
            pauseIconStyle ??= HubTheme.CircleButton(HubTheme.ResponsiveFontSize(46f, 13, 20));
            pauseCloseStyle ??= HubTheme.CircleButton(HubTheme.ResponsiveFontSize(52f, 12, 18));

            var safeArea = Screen.safeArea;
            var safeTop = Screen.height - safeArea.yMax;
            var boardWidth = Mathf.Min(Mathf.Clamp(safeArea.width * 0.62f, 320f, 720f),
                Mathf.Max(0f, safeArea.width - 24f));
            var boardHeight = Mathf.Clamp(safeArea.height * 0.115f, 78f, 102f);
            var boardRect = new Rect(
                safeArea.xMin + (safeArea.width - boardWidth) * 0.5f, safeTop + 8f, boardWidth, boardHeight);
            GUI.Box(boardRect, GUIContent.none, scoreboardStyle);

            var boardPad = Mathf.Clamp(boardWidth * 0.02f, 8f, 14f);
            var crestSize = Mathf.Clamp(boardHeight * 0.34f, 22f, 34f);
            var crestY = boardRect.y + boardPad;
            var crestFont = HubTheme.ResponsiveFontSize(78f, 7, 12);
            HubTheme.Crest(new Rect(boardRect.x + boardPad, crestY, crestSize, crestSize),
                ClubPrimary32(homeClub), ClubSecondary32(homeClub),
                CrestInitials(homeClub, homeTeamName), crestFont);
            var awayCrestX = boardRect.xMax - boardPad - crestSize;
            HubTheme.Crest(new Rect(awayCrestX, crestY, crestSize, crestSize),
                ClubPrimary32(awayClub), ClubSecondary32(awayClub),
                CrestInitials(awayClub, awayTeamName), crestFont);

            var nameWidth = Mathf.Clamp(boardWidth * 0.27f, 60f, 168f);
            GUI.Label(new Rect(boardRect.x + boardPad + crestSize + 6f, crestY, nameWidth, crestSize),
                homeTeamName.ToUpperInvariant(), teamNameStyle);
            GUI.Label(new Rect(awayCrestX - 6f - nameWidth, crestY, nameWidth, crestSize),
                awayTeamName.ToUpperInvariant(), teamNameStyle);
            GUI.Label(new Rect(boardRect.x + boardWidth * 0.3f, crestY - 3f, boardWidth * 0.4f, crestSize + 6f),
                $"{homeScore}  —  {awayScore}", scoreStyle);

            var totalPossession = homePossession + awayPossession;
            var homePossessionPercent = totalPossession > 0.5f ? Mathf.RoundToInt(homePossession / totalPossession * 100f) : 50;
            var minute = CurrentMinute();
            GUI.Label(new Rect(boardRect.x + boardPad, boardRect.yMax - boardPad - 18f,
                    boardRect.width - boardPad * 2f, 18f),
                $"{matchLabel}   •   {(half == 0 ? "1ST HALF" : "2ND HALF")}  {minute:00}'   •   POSSESSION {homePossessionPercent}% - {100 - homePossessionPercent}%",
                clockStyle);

            DrawStaminaMeter(boardRect);

            if ((live || cornerPrepActive) && !halfTimePending && !matchFinished)
            {
                if (live)
                {
                    var pauseSize = Mathf.Clamp(safeArea.height * 0.08f, 42f, 56f);
                    var pauseRect = new Rect(safeArea.xMax - pauseSize - 12f, safeTop + 12f, pauseSize, pauseSize);
                    if (GUI.Button(pauseRect, "II", pauseIconStyle))
                        PauseMatch();

                    if (broadcastCamera != null)
                    {
                        var camW = Mathf.Clamp(safeArea.width * 0.14f, 88f, 128f);
                        var camRect = new Rect(pauseRect.x - camW - 8f, pauseRect.y + (pauseSize - 34f) * 0.5f, camW, 34f);
                        if (GUI.Button(camRect, $"CAM: {broadcastCamera.CurrentModeLabel}", buttonStyle))
                            broadcastCamera.CycleCameraMode();

                        var audioW = 68f;
                        var audioRect = new Rect(camRect.x - audioW - 6f, camRect.y, audioW, 34f);
                        if (GUI.Button(audioRect, MatchAudioManager.IsMuted ? "MUTE" : "SFX", buttonStyle))
                            MatchAudioManager.ToggleMute();
                    }
                }
                if (Application.isMobilePlatform)
                    DrawMobileControls();
            }
            else if (Application.isMobilePlatform)
            {
                userPlayer?.SetMobileMove(Vector2.zero, false);
            }

            if (!Application.isMobilePlatform)
            {
                var desktopSafeArea = Screen.safeArea;
                var safeBottom = Screen.height - desktopSafeArea.yMin;
                GUI.Label(new Rect(desktopSafeArea.xMin + 18f, safeBottom - 48f,
                    Mathf.Max(0f, desktopSafeArea.width - 36f), 36f),
                    "WASD / arrows: move   •   Shift: sprint   •   Space: shoot   •   E: pass/hold lob   •   R: lob   •   Q: through ball   •   F: cross   •   G: teammate run / E+G: pass & follow   •   Corner: Enter to deliver   •   Hold Z: avoid, hold V: shield   •   X: tackle   •   C: call pressure   •   V: shield   •   B: low shot   •   Tab: switch   •   K: camera   •   P / Esc: pause",
                    helpStyle);
            }

            if (cornerPrepActive)
                GUI.Label(new Rect(0, Screen.height * 0.33f, Screen.width, 100f),
                    "CORNER SETUP  •  MOVE YOUR ATTACKER, THEN DELIVER", goalStyle);
            else if (Time.time < goalBannerUntil)
                GUI.Label(new Rect(0, Screen.height * 0.33f, Screen.width, 100f), goalBanner, goalStyle);

            // On landscape phones the touch controls occupy the lower half of the
            // display, so omit the non-essential commentary strip when space is tight.
            if (!Application.isMobilePlatform || safeArea.height > 480f)
            {
                commentaryStyle ??= HubTheme.Label(
                    HubTheme.ResponsiveFontSize(48f, 14, 24), HubTheme.TextColor, TextAnchor.MiddleCenter, true, true);
                var commentaryY = Mathf.Max(boardRect.yMax + 32f, safeTop + 120f);
                var commentaryRect = new Rect(safeArea.xMin + safeArea.width * 0.12f, commentaryY,
                    safeArea.width * 0.76f, 42f);
                GUI.Box(commentaryRect, string.Empty, panelStyle);
                GUI.Label(commentaryRect, commentary, commentaryStyle);
            }

            if (paused || halfTimePending || matchFinished)
            {
                modalBackdrop ??= HubTheme.SolidTexture(new Color(0.02f, 0.035f, 0.05f, 0.72f));
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), modalBackdrop);
            }

            if (paused)
            {
                fullTimeStyle ??= CreatePanelStyle();
                var confirm = confirmRestart || confirmAbandon;
                var compactPauseLayout = Screen.height < 480f;
                var pausePanelHeight = compactPauseLayout
                    ? Mathf.Min(Screen.height * 0.92f, 520f)
                    : Mathf.Min(Mathf.Max(Screen.height * 0.86f, 420f), 520f);
                var panel = HubTheme.CenteredPanel(
                    Mathf.Min(Screen.width * 0.86f, 520f),
                    pausePanelHeight,
                    12f);
                GUI.Box(panel, string.Empty, panelStyle);
                GUI.Label(new Rect(panel.x + 56f, panel.y + 12f, panel.width - 112f, 20f), "FOOTBALL MANAGER LIFE",
                    brandStyle);

                var title = confirmRestart ? "RESTART MATCH?" : confirmAbandon ? "LEAVE MATCH?" : "MATCH PAUSED";
                GUI.Label(new Rect(panel.x + 12f, panel.y + 32f, panel.width - 24f, 40f), title, fullTimeStyle);

                DrawModalScore(new Rect(panel.x + 16f, panel.y + 74f, panel.width - 32f, 70f), 44f);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 146f, panel.width - 24f, 20f),
                    $"{homeTeamName}  {homeScore}  —  {awayScore}  {awayTeamName}", labelSmallStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 166f, panel.width - 24f, 18f),
                    $"{CurrentMinute():00}'  •  {(half == 0 ? "1ST HALF" : "2ND HALF")}", clockStyle);

                if (!confirm)
                {
                    var closeSize = Mathf.Clamp(panel.width * 0.1f, 32f, 42f);
                    if (GUI.Button(new Rect(panel.xMax - closeSize - 12f, panel.y + 12f, closeSize, closeSize),
                        "X", pauseCloseStyle))
                        ResumeMatch();
                }

                var buttonX = panel.x + panel.width * 0.14f;
                var buttonWidth = panel.width * 0.72f;
                const float buttonGap = 5f;
                var buttonHeight = compactPauseLayout
                    ? Mathf.Clamp((panel.height - 222f) / 5f, 22f, 36f)
                    : Mathf.Clamp((panel.height - 236f) / 7f, 28f, 38f);
                var buttonY = panel.y + (compactPauseLayout ? 188f : 194f);

                if (confirm)
                {
                    var prompt = confirmRestart
                        ? "The score and match clock will reset."
                        : "Leave without recording this match in your career?";
                    GUI.Label(new Rect(panel.x + 18f, buttonY, panel.width - 36f, 30f), prompt, labelSmallStyle);
                    buttonY += 34f;
                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        confirmRestart ? "RESTART MATCH" : "LEAVE MATCH", flowButtonStyle))
                    {
                        if (confirmRestart) RestartMatch();
                        else AbandonMatch();
                    }
                    buttonY += buttonHeight + buttonGap;
                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        confirmRestart ? "CANCEL" : "KEEP PLAYING", buttonStyle))
                    {
                        confirmRestart = false;
                        confirmAbandon = false;
                    }
                }
                else if (compactPauseLayout)
                {
                    var halfButtonWidth = (buttonWidth - buttonGap) * 0.5f;
                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        "RESUME MATCH", flowButtonStyle))
                        ResumeMatch();
                    buttonY += buttonHeight + buttonGap;

                    var nextTactic = (MatchTacticPreset)(((int)selectedTactic + 1) % 3);
                    var tacticName = selectedTactic switch
                    {
                        MatchTacticPreset.Balanced => "BALANCED",
                        MatchTacticPreset.HighPress => "HIGH PRESS",
                        _ => "COUNTER ATTACK"
                    };
                    if (GUI.Button(new Rect(buttonX, buttonY, halfButtonWidth, buttonHeight),
                        $"TACTIC: {tacticName}", buttonStyle))
                        ApplyHomeTactic(nextTactic);

                    var nextDifficulty = (MatchDifficultyPreset)(((int)selectedDifficulty + 1) % 3);
                    var difficultyName = selectedDifficulty switch
                    {
                        MatchDifficultyPreset.Easy => "EASY",
                        MatchDifficultyPreset.Standard => "STANDARD",
                        _ => "HARD"
                    };
                    if (GUI.Button(new Rect(buttonX + halfButtonWidth + buttonGap, buttonY,
                        halfButtonWidth, buttonHeight), $"CPU: {difficultyName}", buttonStyle))
                        ApplyCpuDifficulty(nextDifficulty);
                    buttonY += buttonHeight + buttonGap;

                    if (GUI.Button(new Rect(buttonX, buttonY, halfButtonWidth, buttonHeight),
                        $"GFX: {MatchGraphicsQuality.ActiveTier}", buttonStyle))
                    {
                        MatchGraphicsQuality.CycleTier();
                        broadcastCamera?.RefreshQualitySettings();
                        StadiumPresentation.ConfigurePostProcessingVolume(transform);
                    }
                    if (GUI.Button(new Rect(buttonX + halfButtonWidth + buttonGap, buttonY,
                        halfButtonWidth, buttonHeight),
                        broadcastCamera != null ? $"CAM: {broadcastCamera.CurrentModeLabel}" : "CAM: BROADCAST", buttonStyle))
                        broadcastCamera?.CycleCameraMode();
                    buttonY += buttonHeight + buttonGap;

                    var nextTeammateDifficulty = (MatchDifficultyPreset)(((int)selectedTeammateDifficulty + 1) % 3);
                    var teammateDifficultyName = selectedTeammateDifficulty switch
                    {
                        MatchDifficultyPreset.Easy => "EASY",
                        MatchDifficultyPreset.Standard => "STANDARD",
                        _ => "HARD"
                    };
                    if (GUI.Button(new Rect(buttonX, buttonY, halfButtonWidth, buttonHeight),
                        $"TEAM AI: {teammateDifficultyName}", buttonStyle))
                        ApplyTeammateCpuDifficulty(nextTeammateDifficulty);
                    if (GUI.Button(new Rect(buttonX + halfButtonWidth + buttonGap, buttonY,
                        halfButtonWidth, buttonHeight),
                        MatchAudioManager.IsMuted ? "AUDIO: MUTED" : "AUDIO: ON", buttonStyle))
                        MatchAudioManager.ToggleMute();
                    buttonY += buttonHeight + buttonGap;

                    if (GUI.Button(new Rect(buttonX, buttonY, halfButtonWidth, buttonHeight),
                        "RESTART", buttonStyle))
                        confirmRestart = true;
                    if (GUI.Button(new Rect(buttonX + halfButtonWidth + buttonGap, buttonY,
                        halfButtonWidth, buttonHeight), "RETURN TO CAREER", buttonStyle))
                        confirmAbandon = true;
                }
                else
                {
                    var halfButtonWidth = (buttonWidth - buttonGap) * 0.5f;
                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        "RESUME MATCH", flowButtonStyle))
                        ResumeMatch();
                    buttonY += buttonHeight + buttonGap;

                    var nextTactic = (MatchTacticPreset)(((int)selectedTactic + 1) % 3);
                    var tacticName = selectedTactic switch
                    {
                        MatchTacticPreset.Balanced => "BALANCED",
                        MatchTacticPreset.HighPress => "HIGH PRESS",
                        _ => "COUNTER ATTACK"
                    };
                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        $"TEAM TACTIC: {tacticName}", buttonStyle))
                        ApplyHomeTactic(nextTactic);
                    buttonY += buttonHeight + buttonGap;

                    var nextDifficulty = (MatchDifficultyPreset)(((int)selectedDifficulty + 1) % 3);
                    var difficultyName = selectedDifficulty switch
                    {
                        MatchDifficultyPreset.Easy => "EASY",
                        MatchDifficultyPreset.Standard => "STANDARD",
                        _ => "HARD"
                    };
                    if (GUI.Button(new Rect(buttonX, buttonY, halfButtonWidth, buttonHeight),
                        $"CPU: {difficultyName}", buttonStyle))
                        ApplyCpuDifficulty(nextDifficulty);

                    var nextTeammateDifficulty = (MatchDifficultyPreset)(((int)selectedTeammateDifficulty + 1) % 3);
                    var teammateDifficultyName = selectedTeammateDifficulty switch
                    {
                        MatchDifficultyPreset.Easy => "EASY",
                        MatchDifficultyPreset.Standard => "STANDARD",
                        _ => "HARD"
                    };
                    if (GUI.Button(new Rect(buttonX + halfButtonWidth + buttonGap, buttonY,
                        halfButtonWidth, buttonHeight), $"TEAM AI: {teammateDifficultyName}", buttonStyle))
                        ApplyTeammateCpuDifficulty(nextTeammateDifficulty);
                    buttonY += buttonHeight + buttonGap;

                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        $"GRAPHICS: {MatchGraphicsQuality.ActiveTierLabel}", buttonStyle))
                    {
                        MatchGraphicsQuality.CycleTier();
                        broadcastCamera?.RefreshQualitySettings();
                        StadiumPresentation.ConfigurePostProcessingVolume(transform);
                    }
                    buttonY += buttonHeight + buttonGap;

                    if (GUI.Button(new Rect(buttonX, buttonY, halfButtonWidth, buttonHeight),
                        broadcastCamera != null ? $"CAM: {broadcastCamera.CurrentModeLabel}" : "CAM: BROADCAST", buttonStyle))
                        broadcastCamera?.CycleCameraMode();
                    if (GUI.Button(new Rect(buttonX + halfButtonWidth + buttonGap, buttonY,
                        halfButtonWidth, buttonHeight),
                        MatchAudioManager.IsMuted ? "AUDIO: MUTED" : "AUDIO: ON", buttonStyle))
                        MatchAudioManager.ToggleMute();
                    buttonY += buttonHeight + buttonGap;

                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        "RESTART MATCH", buttonStyle))
                        confirmRestart = true;
                    buttonY += buttonHeight + buttonGap;
                    if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, buttonHeight),
                        "RETURN TO CAREER", buttonStyle))
                        confirmAbandon = true;
                }
            }

            if (halfTimePending)
            {
                fullTimeStyle ??= CreatePanelStyle();
                var panel = HubTheme.CenteredPanel(
                    Mathf.Min(Screen.width * 0.68f, 620f),
                    Mathf.Min(Mathf.Max(Screen.height * 0.5f, 408f), 440f),
                    12f);
                GUI.Box(panel, string.Empty, panelStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 10f, panel.width - 24f, 20f), "FOOTBALL MANAGER LIFE",
                    brandStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 30f, panel.width - 24f, 42f), "HALF TIME",
                    fullTimeStyle);
                DrawModalScore(new Rect(panel.x + 16f, panel.y + 76f, panel.width - 32f, 64f), 40f);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 144f, panel.width - 24f, 20f),
                    $"{homeTeamName}  {homeScore}  —  {awayScore}  {awayTeamName}", labelSmallStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 164f, panel.width - 24f, 18f),
                    $"{CurrentMinute():00}'", clockStyle);
                DrawMatchStats(panel, panel.y + 184f);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 272f, panel.width - 24f, 16f),
                    "SECOND-HALF TEAM TACTICS", brandStyle);
                var tacticGap = 6f;
                var tacticWidth = (panel.width - 36f - tacticGap * 2f) / 3f;
                var tacticY = panel.y + 290f;
                var tacticHeight = 32f;
                if (GUI.Button(new Rect(panel.x + 18f, tacticY, tacticWidth, tacticHeight),
                    selectedTactic == MatchTacticPreset.Balanced ? "BALANCED ✓" : "BALANCED", buttonStyle))
                    ApplyHomeTactic(MatchTacticPreset.Balanced);
                if (GUI.Button(new Rect(panel.x + 18f + tacticWidth + tacticGap, tacticY, tacticWidth, tacticHeight),
                    selectedTactic == MatchTacticPreset.HighPress ? "HIGH PRESS ✓" : "HIGH PRESS", buttonStyle))
                    ApplyHomeTactic(MatchTacticPreset.HighPress);
                if (GUI.Button(new Rect(panel.x + 18f + (tacticWidth + tacticGap) * 2f, tacticY, tacticWidth, tacticHeight),
                    selectedTactic == MatchTacticPreset.CounterAttack ? "COUNTER ✓" : "COUNTER", buttonStyle))
                    ApplyHomeTactic(MatchTacticPreset.CounterAttack);
                if (GUI.Button(new Rect(panel.x + panel.width * 0.16f, panel.yMax - 72f,
                    panel.width * 0.68f, 52f), "START SECOND HALF", flowButtonStyle))
                    BeginSecondHalf();
            }

            if (matchFinished)
            {
                fullTimeStyle ??= CreatePanelStyle();
                var panel = HubTheme.CenteredPanel(
                    Mathf.Min(Screen.width * 0.7f, 680f),
                    Mathf.Min(Mathf.Max(Screen.height * 0.36f, cupShootoutPending ? 396f : 368f),
                        cupShootoutPending ? 412f : 384f),
                    12f);
                GUI.Box(panel, string.Empty, panelStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 12f, panel.width - 24f, 20f), "FOOTBALL MANAGER LIFE",
                    brandStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 32f, panel.width - 24f, 42f),
                    cupShootoutPending ? "PENALTIES" : "FULL TIME", fullTimeStyle);
                DrawModalScore(new Rect(panel.x + 16f, panel.y + 78f, panel.width - 32f, 64f), 40f);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 146f, panel.width - 24f, 20f),
                    $"{homeTeamName}  {homeScore}  —  {awayScore}  {awayTeamName}", labelSmallStyle);
                GUI.Label(new Rect(panel.x + 12f, panel.y + 166f, panel.width - 24f, 18f),
                    $"{CurrentMinute():00}'", clockStyle);
                if (cupShootoutPending)
                    GUI.Label(new Rect(panel.x + 12f, panel.y + 186f, panel.width - 24f, 30f),
                        $"SHOOTOUT  {cupShootout.UserScore} — {cupShootout.OpponentScore}  •  {(cupShootout.UserWon ? homeTeamName + " ADVANCE" : awayTeamName + " ADVANCE")}",
                        labelSmallStyle);
                DrawMatchStats(panel, panel.y + (cupShootoutPending ? 218f : 194f));
                if (GUI.Button(new Rect(panel.x + panel.width * 0.15f, panel.yMax - 72f,
                    panel.width * 0.7f, 52f), "SAVE RESULT & RETURN TO CAREER", flowButtonStyle))
                    CompleteCareerMatch();
            }
        }

        private int CurrentMinute()
        {
            return Mathf.Clamp(half * 45 + Mathf.FloorToInt(halfElapsed / HalfDurationSeconds * 45f), 0, 90);
        }

        private void DrawMatchStats(Rect panel, float top)
        {
            GUI.Label(new Rect(panel.x + 12f, top, panel.width - 24f, 18f), "MATCH STATS", brandStyle);

            var possessionTotal = homePossession + awayPossession;
            var homePossessionPercent = possessionTotal > 0.01f
                ? Mathf.RoundToInt(homePossession / possessionTotal * 100f)
                : 50;
            var awayPossessionPercent = 100 - homePossessionPercent;
            var contentX = panel.x + 18f;
            var contentWidth = panel.width - 36f;
            var sideWidth = contentWidth * 0.25f;
            var metricWidth = contentWidth - sideWidth * 2f;
            var rowY = top + 18f;
            DrawMatchStatRow(contentX, rowY, sideWidth, metricWidth,
                $"{homePossessionPercent}%", "POSSESSION", $"{awayPossessionPercent}%");
            DrawMatchStatRow(contentX, rowY + 16f, sideWidth, metricWidth,
                homeShots.ToString(), "SHOTS", awayShots.ToString());
            DrawMatchStatRow(contentX, rowY + 32f, sideWidth, metricWidth,
                homeShotsOnTarget.ToString(), "ON TARGET", awayShotsOnTarget.ToString());
            DrawMatchStatRow(contentX, rowY + 48f, sideWidth, metricWidth,
                homeTacklesWon.ToString(), "TACKLES WON", awayTacklesWon.ToString());
        }

        private void DrawMatchStatRow(float x, float y, float sideWidth, float metricWidth,
            string homeValue, string metric, string awayValue)
        {
            GUI.Label(new Rect(x, y, sideWidth, 14f), homeValue, statStyle);
            GUI.Label(new Rect(x + sideWidth, y, metricWidth, 14f), metric, statStyle);
            GUI.Label(new Rect(x + sideWidth + metricWidth, y, sideWidth, 14f), awayValue, statStyle);
        }

        private void DrawModalScore(Rect area, float crestSize)
        {
            var mid = area.x + area.width * 0.5f;
            var crestY = area.y + (area.height - crestSize) * 0.5f;
            var crestFont = HubTheme.ResponsiveFontSize(78f, 7, 12);
            HubTheme.Crest(new Rect(mid - area.width * 0.27f - crestSize * 0.5f, crestY, crestSize, crestSize),
                ClubPrimary32(homeClub), ClubSecondary32(homeClub), CrestInitials(homeClub, homeTeamName),
                crestFont);
            HubTheme.Crest(new Rect(mid + area.width * 0.27f - crestSize * 0.5f, crestY, crestSize, crestSize),
                ClubPrimary32(awayClub), ClubSecondary32(awayClub), CrestInitials(awayClub, awayTeamName),
                crestFont);
            GUI.Label(new Rect(area.x, area.y, area.width, area.height), $"{homeScore}  —  {awayScore}",
                scoreStyle);
        }

        private static string CrestInitials(WorldClub club, string teamName)
        {
            if (club != null && !string.IsNullOrEmpty(club.ShortName))
                return club.ShortName;
            if (string.IsNullOrEmpty(teamName))
                return "?";
            return teamName.Substring(0, teamName.Length < 3 ? teamName.Length : 3).ToUpperInvariant();
        }

        private static Color32 ClubPrimary32(WorldClub club)
        {
            return club == null ? new Color32(0x2A, 0x4A, 0x66, 0xFF) : ToColor32(club.PrimaryColor);
        }

        private static Color32 ClubSecondary32(WorldClub club)
        {
            return club == null ? new Color32(0x0F, 0x22, 0x33, 0xFF) : ToColor32(club.SecondaryColor);
        }

        private static Color32 ToColor32(WorldColor color)
        {
            return new Color32(
                (byte)Mathf.Clamp(color.R * 255f, 0f, 255f),
                (byte)Mathf.Clamp(color.G * 255f, 0f, 255f),
                (byte)Mathf.Clamp(color.B * 255f, 0f, 255f),
                0xFF);
        }

        // Show the selected player's energy so sprinting and fatigue are visible during play.
        private void DrawStaminaMeter(Rect boardRect)
        {
            if (userPlayer == null)
                return;

            var stamina = Mathf.Clamp01(userPlayer.Stamina01);
            var width = Mathf.Clamp(boardRect.width * 0.52f, 160f, 340f);
            var rect = new Rect(boardRect.x + (boardRect.width - width) * 0.5f, boardRect.yMax + 7f, width, 16f);
            var labelWidth = Mathf.Clamp(width * 0.3f, 52f, 84f);
            GUI.Label(new Rect(rect.x, rect.y - 1f, labelWidth, rect.height),
                $"STA  {Mathf.RoundToInt(stamina * 100f)}%", labelSmallStyle);
            var bar = new Rect(rect.x + labelWidth + 4f, rect.y + 4f, rect.width - labelWidth - 8f, 8f);
            var fill = stamina < 0.25f
                ? new Color32(0xEC, 0x40, 0x38, 0xFF)
                : stamina < 0.55f
                    ? new Color32(0xFA, 0xB8, 0x33, 0xFF)
                    : new Color32(0x40, 0xDB, 0x94, 0xFF);
            HubTheme.Bar(bar, stamina, fill);
        }

        private static GUIStyle CreatePanelStyle()
        {
            return HubTheme.Label(
                HubTheme.ResponsiveFontSize(16f, 28, 54), HubTheme.TextColor, TextAnchor.MiddleCenter, true, true);
        }

        private void UpdateCommentary()
        {
            var lines = new List<string>();
            var minute = CurrentMinute();
            var owner = ball != null ? ball.Owner : null;

            if (owner == null)
            {
                lines.Add(ball != null && ball.Speed > 9f
                    ? "The ball breaks loose and both sides race to the second ball."
                    : "Both teams close in as possession hangs in the balance.");
            }
            else if (owner.IsGoalkeeper)
            {
                var team = owner.TeamId == 1 ? homeTeamName : awayTeamName;
                lines.Add($"{team}'s goalkeeper settles the ball and looks upfield.");
                lines.Add($"{team} can reset their shape from the back.");
            }
            else
            {
                var team = owner.TeamId == 1 ? homeTeamName : awayTeamName;
                var progress = Mathf.Clamp01(
                    owner.transform.position.z * owner.TeamDirection / (PitchLength * 0.5f));
                var nearestOpponent = float.PositiveInfinity;

                foreach (var candidate in FootballPlayerController.All)
                {
                    if (candidate == null || candidate.TeamId == owner.TeamId)
                        continue;

                    var separation = candidate.transform.position - owner.transform.position;
                    separation.y = 0f;
                    nearestOpponent = Mathf.Min(nearestOpponent, separation.magnitude);
                }

                var trailing = owner.TeamId == 1 ? homeScore < awayScore : awayScore < homeScore;
                if (minute >= 75 && trailing)
                    lines.Add($"{team} push forward in search of an equaliser.");
                if (progress >= 0.68f)
                    lines.Add($"{team} work the ball into the attacking third.");
                if (nearestOpponent < 3.2f)
                    lines.Add("The nearest defender closes quickly; the ball carrier has little time.");
                else if (progress < 0.32f)
                    lines.Add($"{team} build patiently from the back.");

                var totalPossession = homePossession + awayPossession;
                if (totalPossession > 12f)
                {
                    var homeShare = homePossession / totalPossession;
                    if (homeShare > 0.62f)
                        lines.Add($"{homeTeamName} have controlled much of the possession so far.");
                    else if (homeShare < 0.38f)
                        lines.Add($"{awayTeamName} have controlled much of the possession so far.");
                }

                if (lines.Count == 0)
                    lines.Add($"{team} keep the ball moving through midfield.");
            }

            if (minute >= 85 && homeScore == awayScore)
                lines.Add("The match is finely balanced as the final minutes tick away.");

            commentary = lines[Random.Range(0, lines.Count)];
        }

        private void CompleteCareerMatch(bool saveResult = true)
        {
            if (resultSaved) return;
            resultSaved = true;
            var save = saveResult ? CareerSaveSystem.Load() : null;
            if (save != null)
            {
                // The managed club always plays the left/home side of this scene,
                // so homeScore belongs to the user regardless of the fixture venue.
                if (!CareerLeagueSystem.CompleteNextFixture(save, homeScore, awayScore))
                    Debug.LogWarning("Football Manager Life: could not apply this match to the career.");
                else if (!CareerSaveSystem.Save(save))
                    Debug.LogWarning("Football Manager Life: match finished, but career result could not be saved.");
            }
            // The hub and match manager share this root. Preserve it and remove only generated children.
            for (var i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);

            var hasActiveCamera = false;
            foreach (var candidateCamera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (candidateCamera == null)
                    continue;
                if (candidateCamera.transform.IsChildOf(transform))
                {
                    candidateCamera.gameObject.SetActive(false);
                    continue;
                }
                hasActiveCamera = true;
            }

            if (!hasActiveCamera)
            {
                var hubCameraObject = new GameObject("Career Hub Camera");
                hubCameraObject.transform.SetParent(transform);
                hubCameraObject.transform.position = new Vector3(0f, 1.8f, -7f);
                hubCameraObject.transform.rotation = Quaternion.Euler(3f, 0f, 0f);
                var hubCamera = hubCameraObject.AddComponent<Camera>();
                hubCamera.clearFlags = CameraClearFlags.SolidColor;
                hubCamera.backgroundColor = new Color(0.015f, 0.04f, 0.07f);
                hubCamera.fieldOfView = 60f;
                hubCamera.nearClipPlane = 0.1f;
                hubCamera.farClipPlane = 120f;
                hubCameraObject.AddComponent<AudioListener>();
            }

            var hub = GetComponent<CareerHubManager>();
            if (hub != null)
            {
                hub.RefreshCareer(saveResult);
                hub.enabled = true;
            }

            // Remove this match component so the career hub can create a fresh manager
            // next time. Merely disabling it leaves a stale component that blocks rematches.
            Destroy(this);
        }

        private void DrawMobileControls()
        {
            if (userPlayer == null)
                return;

            var move = Vector2.zero;
            var safeArea = Screen.safeArea;
            var safeLeft = safeArea.xMin;
            var safeRight = safeArea.xMax;
            var safeTop = Screen.height - safeArea.yMax;
            var safeBottom = Screen.height - safeArea.yMin;
            var radius = Mathf.Clamp(Screen.height * 0.115f, 64f, 94f);
            var joyCenter = new Vector2(safeLeft + radius + 28f, safeBottom - radius - 30f);
            var stickOffset = Vector2.zero;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                var point = new Vector2(touch.position.x, Screen.height - touch.position.y);
                var delta = point - joyCenter;
                if (point.x < safeLeft + safeArea.width * 0.44f && delta.sqrMagnitude <= radius * radius * 2.6f)
                {
                    stickOffset = Vector2.ClampMagnitude(delta, radius);
                    move = stickOffset / radius;
                    break;
                }
            }

            DrawJoystick(joyCenter, radius, stickOffset);

            var right = safeRight - 24f;
            var bottom = safeBottom - 24f;
var preferredActionSize = Mathf.Clamp(Screen.height * 0.105f, 62f, 88f);
            var availableControlHeight = Mathf.Max(0f, safeBottom - 24f - safeTop - 18f);
            var actionSize = Mathf.Clamp(
                Mathf.Min(preferredActionSize, availableControlHeight / 6.5f), 42f, 88f);
            var gap = actionSize * 0.1f;
            var actionFont = Mathf.Clamp(Mathf.RoundToInt(actionSize * 0.16f), 8, 15);
            actionPrimaryStyle ??= HubTheme.CircleButton(actionFont, true);
            actionSecondaryStyle ??= HubTheme.CircleButton(actionFont);
            var chargeFont = Mathf.Max(8, actionFont - 2);
            actionChargePrimaryStyle ??= HubTheme.CircleButton(chargeFont, true);
            actionChargeSecondaryStyle ??= HubTheme.CircleButton(chargeFont);
            Rect ActionRect(int column, int row) => new Rect(
                right - actionSize - column * (actionSize + gap),
                bottom - actionSize - row * (actionSize + gap), actionSize, actionSize);

            if (cornerPrepActive)
            {
                userPlayer.SetMobileMove(move, false);
                var avoiding = GUI.RepeatButton(ActionRect(1, 0), "AVOID", actionSecondaryStyle);
                userPlayer.SetMobileCornerAvoidanceHeld(avoiding);
                var shielding = GUI.RepeatButton(ActionRect(0, 1), "SHIELD", actionSecondaryStyle);
                userPlayer.SetMobileCornerShieldHeld(shielding);
                if (GUI.Button(ActionRect(0, 0), "DELIVER", actionPrimaryStyle))
                    ConfirmCornerPreparation();
                GUI.color = Color.white;
                return;
            }

            var shotCharging = userPlayer.ShotCharge01 > 0.04f;
            var shotHeld = GUI.RepeatButton(
                ActionRect(0, 0),
                shotCharging ? $"SHOOT {Mathf.RoundToInt(userPlayer.ShotCharge01 * 100f)}%" : "SHOOT",
                shotCharging ? actionChargePrimaryStyle : actionPrimaryStyle);
            userPlayer.SetMobileShotHeld(shotHeld);
            var passCharging = userPlayer.PassHold01 > 0.03f;
            var passHeld = GUI.RepeatButton(
                ActionRect(1, 0),
                passCharging ? $"LOB {Mathf.RoundToInt(userPlayer.PassHold01 * 100f)}%" : "PASS/LOB",
                passCharging ? actionChargeSecondaryStyle : actionSecondaryStyle);
            userPlayer.SetMobilePassHeld(passHeld);
            if (GUI.Button(ActionRect(0, 1), "TACKLE", actionSecondaryStyle))
                userPlayer.QueueTackle();

            var defending = BallController.Instance != null &&
                            BallController.Instance.Owner != null &&
                            BallController.Instance.Owner.TeamId != userPlayer.TeamId;
            if (defending)
            {
                var pressHeld = GUI.RepeatButton(ActionRect(1, 1), "PRESS", actionSecondaryStyle);
                userPlayer.SetMobileSecondManPressHeld(pressHeld);
            }
            else
            {
                userPlayer.SetMobileSecondManPressHeld(false);
                if (GUI.Button(ActionRect(1, 1), "THROUGH", actionSecondaryStyle))
                    userPlayer.QueueThroughBall();
            }
            var sprint = GUI.RepeatButton(ActionRect(0, 2), "SPRINT", actionSecondaryStyle);
            if (GUI.Button(ActionRect(1, 2), "SWITCH", actionSecondaryStyle))
                userPlayer.SwitchToNearestTeammate();
            var crossAvailable = userPlayer.HasBall &&
                                 Mathf.Abs(userPlayer.transform.position.x) >= 14f &&
                                 userPlayer.transform.position.z * userPlayer.TeamDirection >= 8f;
            if (crossAvailable)
            {
                var crossHeld = GUI.RepeatButton(
                    ActionRect(0, 3),
                    userPlayer.CrossHold01 > 0.03f
                        ? $"CROSS {Mathf.RoundToInt(userPlayer.CrossHold01 * 100f)}%"
                        : "CROSS",
                    actionSecondaryStyle);
                userPlayer.SetMobileCrossHeld(crossHeld);
            }
            else
            {
                userPlayer.SetMobileCrossHeld(false);
                if (GUI.Button(ActionRect(0, 3), "CHIP", actionSecondaryStyle))
                    userPlayer.QueueChipShot();
            }
            if (GUI.Button(ActionRect(1, 3), "FINESSE", actionSecondaryStyle))
                userPlayer.QueueFinesseShot();

            if (userPlayer.HasBall)
            {
                var shieldHeld = GUI.RepeatButton(ActionRect(0, 4), "SHIELD", actionSecondaryStyle);
                userPlayer.SetMobileShieldHeld(shieldHeld);
                if (GUI.Button(ActionRect(1, 4), "LOW", actionSecondaryStyle))
                    userPlayer.QueueLowDrivenShot();
            }
            else
            {
                userPlayer.SetMobileShieldHeld(false);
            }

            var teamInPossession = BallController.Instance != null &&
                                   BallController.Instance.Owner != null &&
                                   BallController.Instance.Owner.TeamId == userPlayer.TeamId;
            if (defending)
            {
                userPlayer.SetMobileDinkHeld(false);
                var jockeyHeld = GUI.RepeatButton(ActionRect(0, 5), "JOCKEY", actionSecondaryStyle);
                userPlayer.SetMobileJockeyHeld(jockeyHeld);
            }
            else
            {
                userPlayer.SetMobileJockeyHeld(false);
                if (teamInPossession && userPlayer.HasBall)
                {
                    var dinkHeld = GUI.RepeatButton(
                        ActionRect(0, 5),
                        userPlayer.DinkHold01 > 0.03f ? $"DINK {Mathf.RoundToInt(userPlayer.DinkHold01 * 100f)}%" : "DINK",
                        actionSecondaryStyle);
                    userPlayer.SetMobileDinkHeld(dinkHeld);
                }
                else
                {
                    userPlayer.SetMobileDinkHeld(false);
                    if (teamInPossession && GUI.Button(ActionRect(0, 5), "RUN", actionSecondaryStyle))
                        SimpleFootballAI.TriggerCurvedRun(userPlayer);
                }
            }
            if (teamInPossession && userPlayer.HasBall &&
                GUI.Button(ActionRect(1, 5), userPlayer.PassFollowArmed ? "FOLLOW ✓" : "FOLLOW",
                    actionSecondaryStyle))
                userPlayer.TogglePassFollowArm();

            // Keep the analogue stick live while another finger taps an action.
            userPlayer.SetMobileMove(move, sprint);

            GUI.color = Color.white;
        }

        private void DrawJoystick(Vector2 center, float radius, Vector2 offset)
        {
            if (joystickDisc == null)
                CreateJoystickTexture();
            GUI.color = new Color(0.03f, 0.08f, 0.13f, 0.45f);
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f),
                joystickDisc);
            GUI.color = new Color(0.31f, 0.86f, 0.97f, 0.9f);
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f),
                HubTheme.RingTexture());
            var knobRadius = radius * 0.37f;
            var knobCenter = center + offset;
            GUI.color = new Color(0.9f, 0.97f, 1f, 0.92f);
            GUI.DrawTexture(new Rect(knobCenter.x - knobRadius, knobCenter.y - knobRadius,
                knobRadius * 2f, knobRadius * 2f), joystickDisc);
            GUI.color = Color.white;
        }

        private void CreateJoystickTexture()
        {
            if (joystickDisc != null)
                return;
            const int size = 64;
            joystickDisc = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "FC 2026 Virtual Joystick Disc",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear
            };
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var distance = Vector2.Distance(new Vector2(x, y), new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f));
                var alpha = Mathf.Clamp01((size * 0.48f - distance) / 2f);
                joystickDisc.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            joystickDisc.Apply(false, true);
        }
    }
}
