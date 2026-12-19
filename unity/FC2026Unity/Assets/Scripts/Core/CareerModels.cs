using System;

namespace FC2026.Core
{
    public static class CareerSchema
    {
        public const int Version = 8;
    }

    public enum CareerFixtureKind
    {
        League,
        Cup
    }

    /// <summary>
    /// The single fixture shown on the hub dashboard. A cup tie follows the
    /// league fixture of the same week, so it is surfaced only once the league
    /// result has been applied.
    /// </summary>
    public sealed class CareerNextFixture
    {
        public CareerFixtureKind Kind;
        public string OpponentClubId = string.Empty;
        public bool UserIsHome;
        public int Round;

        public bool IsValid => !string.IsNullOrEmpty(OpponentClubId);
    }

    [Serializable]
    public sealed class CareerClubStanding
    {
        public string clubId = string.Empty;
        public int played;
        public int wins;
        public int draws;
        public int losses;
        public int goalsFor;
        public int goalsAgainst;

        public int GoalDifference => goalsFor - goalsAgainst;
        public int Points => wins * 3 + draws;

        public void Reset()
        {
            played = wins = draws = losses = goalsFor = goalsAgainst = 0;
        }
    }

    /// <summary>
    /// One completed transfer. Only the most recent move per player is kept, so
    /// squads can be rebuilt by applying these moves to the generated world.
    /// An empty club id means the player is a free agent.
    /// </summary>
    [Serializable]
    public sealed class CareerPlayerMove
    {
        public string playerId = string.Empty;
        public string clubId = string.Empty;
        public int season;
        public int fee;
    }

    [Serializable]
    public sealed class CareerContract
    {
        public string playerId = string.Empty;
        public int expirySeason;
        public int weeklyWage;
        public int appearanceBonus;
        public int goalBonus;
        public int releaseClause;
    }

    [Serializable]
    public sealed class ManagerProfileData
    {
        public string managerName = "Head Coach";
        public string nationality = "England";
        public int reputation = 50;
        public int tacticalKnowledge = 52;
        public int coachingRating = 52;
        public int matchesManaged;
        public int trophiesWon;
    }

    [Serializable]
    public sealed class PlayerCareerState
    {
        public string playerId = string.Empty;
        public int age;
        public int level = 1;
        public int xp;
        public int potential = 75;
        public int form = 65;
        public int morale = 70;
        public int fitness = 92;
        public int fatigue = 8;
        public int deltaPace;
        public int deltaShooting;
        public int deltaPassing;
        public int deltaDefending;
        public int deltaPhysical;
        public int deltaDribbling;
        public int deltaAgility;
        public int deltaBalance;
        public int injuryWeeksRemaining;
        public string injuryName = string.Empty;
        public int yellowCards;
        public int suspensionMatchesRemaining;
        public int matchesPlayed;
        public int goals;
        public int assists;
        public int ratingSumTimes10;
        public int lastMatchRatingTimes10;
    }

    [Serializable]
    public sealed class TrainingPlanData
    {
        public string focus = "Technical";
        public string intensity = "Normal";
        public bool autoSelectFit = true;
        public string[] selectedPlayerIds = Array.Empty<string>();
        public string completedWeekKey = string.Empty;
        public int sessionsCompleted;
        public string lastSummary = string.Empty;
    }

    [Serializable]
    public sealed class ScoutAssignmentData
    {
        public string assignmentId = string.Empty;
        public string countryId = string.Empty;
        public string clubId = string.Empty;
        public int durationWeeks = 1;
        public int weeksRemaining = 1;
        public int cost;
        public int scoutLevel = 1;
        public int createdSeason = 1;
        public int createdWeek = 1;
        public bool completed;
    }

    [Serializable]
    public sealed class ScoutReportData
    {
        public string playerId = string.Empty;
        public string clubId = string.Empty;
        public string countryId = string.Empty;
        public int confidence = 55;
        public int estimatedMinOverall;
        public int estimatedMaxOverall;
        public int estimatedPotentialMin;
        public int estimatedPotentialMax;
        public int estimatedValue;
        public string recommendation = "Monitor";
        public int scoutedSeason = 1;
        public int scoutedWeek = 1;
    }

    [Serializable]
    public sealed class TransferNegotiationData
    {
        public string negotiationId = string.Empty;
        public string playerId = string.Empty;
        public string sellingClubId = string.Empty;
        public bool isRenewal;
        public int askingFee;
        public int offeredFee;
        public int counterFee;
        public int requestedWage;
        public int offeredWage;
        public int contractYears = 3;
        public int appearanceBonus;
        public int goalBonus;
        public int releaseClause;
        public int round = 1;
        public int maxRounds = 4;
        public string status = "Active";
        public string lastMessage = string.Empty;
    }

    [Serializable]
    public sealed class ClubCalendarEventData
    {
        public string eventId = string.Empty;
        public int season = 1;
        public int matchweek = 1;
        public string title = string.Empty;
        public string detail = string.Empty;
        public string category = "Club";
    }

    [Serializable]
    public sealed class SeasonCalendarData
    {
        public int currentDayOfWeek = 1;
        public string lastWeeklyTickKey = string.Empty;
        public string lastTrainingKey = string.Empty;
        public string[] processedEventKeys = Array.Empty<string>();
        public ClubCalendarEventData[] inboxEvents = Array.Empty<ClubCalendarEventData>();
    }

    [Serializable]
    public sealed class CareerKitConfig
    {
        public int activeSlot;
        public int[] slotPresets = new int[4];
    }

    [Serializable]
    public sealed class CareerSlotSummary
    {
        public int slot;
        public bool hasSave;
        public int schemaVersion;
        public string leagueId = string.Empty;
        public string managedClubId = string.Empty;
        public string clubName = string.Empty;
        public string leagueName = string.Empty;
        public int season = 1;
        public int matchweek = 1;
        public int transferBudget;
        public string lastSavedUtc = string.Empty;
    }

    /// <summary>
    /// Data-only career snapshot for Football Manager Life (Schema v8).
    /// Keep this independent from Unity MonoBehaviours so career rules can be
    /// verified deterministically and safely migrated from schemas v1-v7.
    /// </summary>
    [Serializable]
    public sealed class CareerSaveData
    {
        public int schemaVersion = CareerSchema.Version;
        public int saveSlot = 1;
        public string lastSavedUtc = string.Empty;
        public int worldSeed = FC2026.World.WorldDatabase.DefaultWorldSeed;
        public string leagueId = string.Empty;
        public string managedClubId = string.Empty;
        public CareerClubStanding[] standings = Array.Empty<CareerClubStanding>();
        public int season = 1;
        public int matchweek = 1;
        public string formationId = "4-3-3";
        public string tacticalStyle = "Balanced";
        public int transferBudget = 15000000;
        public int played;
        public int wins;
        public int draws;
        public int losses;

        // National cup. Round 1 is the round of 16; 0 means the user is out or
        // the run is finished. Opponent ids double as the "round played" marker.
        public int cupRound = 1;
        public bool cupPending;
        public string[] cupOpponentIds = new string[4];
        public int[] cupUserGoals = new int[4];
        public int[] cupOpponentGoals = new int[4];
        public int[] cupUserPenalties = new int[4];
        public int[] cupOpponentPenalties = new int[4];
        public string cupChampionId = string.Empty;

        // Transfers and contracts. Moves are stored newest-last and compacted
        // to one entry per player; contracts only cover the managed squad.
        public CareerPlayerMove[] playerMoves = Array.Empty<CareerPlayerMove>();
        public CareerContract[] contracts = Array.Empty<CareerContract>();

        public string[] honours = Array.Empty<string>();
        public string lastSeasonSummary = string.Empty;

        // Recap of the most recent AI transfer window, shown on the hub.
        public string lastTransferSummary = string.Empty;

        // Football Manager Life v8 management state.
        public ManagerProfileData manager = new ManagerProfileData();
        public int weeklyWageExpense;
        public int totalWagesPaid;
        public int totalMatchRevenue;
        public string lastFinanceSummary = string.Empty;
        public PlayerCareerState[] playerStates = Array.Empty<PlayerCareerState>();
        public TrainingPlanData trainingPlan = new TrainingPlanData();
        public int scoutNetworkLevel = 1;
        public int scoutXp;
        public ScoutAssignmentData[] scoutAssignments = Array.Empty<ScoutAssignmentData>();
        public ScoutReportData[] scoutReports = Array.Empty<ScoutReportData>();
        public string[] shortlistedPlayerIds = Array.Empty<string>();
        public TransferNegotiationData[] activeNegotiations = Array.Empty<TransferNegotiationData>();
        public SeasonCalendarData calendar = new SeasonCalendarData();
        public CareerKitConfig kitConfig = new CareerKitConfig();
    }
}
