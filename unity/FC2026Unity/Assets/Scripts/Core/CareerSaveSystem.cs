using System;
using System.IO;
using System.Linq;
using FC2026.World;
using UnityEngine;

namespace FC2026.Core
{
    /// <summary>
    /// Local, offline-first multi-slot career persistence for Football Manager Life.
    /// Persists career slots under Application.persistentDataPath/CareerSaves with
    /// automatic .bak recovery and seamless v1-v7 PlayerPrefs migration into Slot 1.
    /// </summary>
    public static class CareerSaveSystem
    {
        public const int CurrentSchemaVersion = CareerSchema.Version;
        public const int MaxSlots = 5;

        private const string LegacySaveKey = "fc2026.career.save.v1";
        private const string LegacyBackupSaveKey = LegacySaveKey + ".backup";
        private const string ActiveSlotPrefKey = "fml.career.active_slot";
        private const string SaveFolderName = "CareerSaves";

        private static readonly string[] LegacyClubIds =
        {
            "kampala_city", "villa", "express", "bright_stars"
        };

        /// <summary>
        /// Optional directory override for isolated EditMode/unit testing without
        /// writing into the user's persistentDataPath or PlayerPrefs.
        /// </summary>
        public static string SaveDirectoryOverride { get; set; }

        public static string SaveDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(SaveDirectoryOverride))
                    return SaveDirectoryOverride;
                return Path.Combine(Application.persistentDataPath, SaveFolderName);
            }
        }

        public static int ActiveSlot
        {
            get
            {
                if (!string.IsNullOrEmpty(SaveDirectoryOverride))
                    return ClampSlot(ReadActiveSlotMarker());
                return ClampSlot(PlayerPrefs.GetInt(ActiveSlotPrefKey, ReadActiveSlotMarker()));
            }
            private set
            {
                var slot = ClampSlot(value);
                WriteActiveSlotMarker(slot);
                if (string.IsNullOrEmpty(SaveDirectoryOverride))
                {
                    PlayerPrefs.SetInt(ActiveSlotPrefKey, slot);
                    PlayerPrefs.Save();
                }
            }
        }

        public static void SetActiveSlot(int slot)
        {
            ActiveSlot = ClampSlot(slot);
        }

        public static bool Save(CareerSaveData data)
        {
            if (data == null)
                return false;
            var slot = data.saveSlot >= 1 && data.saveSlot <= MaxSlots ? data.saveSlot : ActiveSlot;
            return SaveToSlot(slot, data);
        }

        public static bool SaveToSlot(int slot, CareerSaveData data)
        {
            if (data == null)
                return false;

            slot = ClampSlot(slot);
            data.saveSlot = slot;
            data.lastSavedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm");

            Normalize(data);
            if (!IsValid(data))
                return false;

            try
            {
                Directory.CreateDirectory(SaveDirectory);
                var path = SlotFilePath(slot);
                var backupPath = SlotBackupFilePath(slot);
                if (File.Exists(path))
                {
                    var existing = File.ReadAllText(path);
                    if (!string.IsNullOrWhiteSpace(existing))
                        File.WriteAllText(backupPath, existing);
                }

                var json = JsonUtility.ToJson(data, false);
                File.WriteAllText(path, json);
                ActiveSlot = slot;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Football Manager Life career save failed (slot {slot}): {exception.Message}");
                return false;
            }
        }

        public static CareerSaveData Load()
        {
            return LoadSlot(ActiveSlot);
        }

        public static CareerSaveData LoadSlot(int slot)
        {
            slot = ClampSlot(slot);
            var path = SlotFilePath(slot);
            var backupPath = SlotBackupFilePath(slot);

            var data = ReadJsonFile(path, out var needsPersist, out var hasFutureSchema);
            if (hasFutureSchema)
            {
                Debug.LogWarning("Football Manager Life: career save was created by a newer game version.");
                return null;
            }

            if (data != null)
            {
                data.saveSlot = slot;
                ActiveSlot = slot;
                if (needsPersist && !SaveToSlot(slot, data))
                    Debug.LogWarning("Football Manager Life: career save migration could not be persisted.");
                return data;
            }

            // Try slot backup file if primary file was missing or corrupted.
            data = ReadJsonFile(backupPath, out _, out hasFutureSchema);
            if (hasFutureSchema)
            {
                Debug.LogWarning("Football Manager Life: career backup was created by a newer game version.");
                return null;
            }

            if (data != null)
            {
                Debug.LogWarning($"Football Manager Life: slot {slot} primary file was invalid; restoring backup.");
                data.saveSlot = slot;
                if (File.Exists(path))
                    File.Delete(path);
                if (!SaveToSlot(slot, data))
                    Debug.LogWarning("Football Manager Life: recovered career save could not be restored.");
                return data;
            }

            // Only migrate legacy PlayerPrefs into slot 1 when slot 1 has no disk files yet.
            if (slot == 1 && string.IsNullOrEmpty(SaveDirectoryOverride) && !File.Exists(path) && !File.Exists(backupPath))
            {
                var migrated = TryMigrateLegacyPlayerPrefs();
                if (migrated != null)
                {
                    migrated.saveSlot = 1;
                    SaveToSlot(1, migrated);
                    return migrated;
                }
            }

            return null;
        }

        public static void Delete()
        {
            DeleteSlot(ActiveSlot);
        }

        public static void DeleteSlot(int slot)
        {
            slot = ClampSlot(slot);
            try
            {
                var path = SlotFilePath(slot);
                var backup = SlotBackupFilePath(slot);
                if (File.Exists(path))
                    File.Delete(path);
                if (File.Exists(backup))
                    File.Delete(backup);

                if (slot == 1 && string.IsNullOrEmpty(SaveDirectoryOverride))
                {
                    PlayerPrefs.DeleteKey(LegacySaveKey);
                    PlayerPrefs.DeleteKey(LegacyBackupSaveKey);
                    PlayerPrefs.Save();
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Football Manager Life: failed to delete slot {slot}: {exception.Message}");
            }

            CareerTransferSystem.Invalidate();
        }

        public static CareerSlotSummary[] ListSlots()
        {
            // Ensure legacy save is migrated to slot 1 before listing.
            if (string.IsNullOrEmpty(SaveDirectoryOverride) &&
                !File.Exists(SlotFilePath(1)) &&
                !File.Exists(SlotBackupFilePath(1)) &&
                (PlayerPrefs.HasKey(LegacySaveKey) || PlayerPrefs.HasKey(LegacyBackupSaveKey)))
            {
                LoadSlot(1);
            }

            var summaries = new CareerSlotSummary[MaxSlots];
            for (var i = 0; i < MaxSlots; i++)
            {
                var slot = i + 1;
                var summary = new CareerSlotSummary { slot = slot };
                var data = ReadSummarySafe(slot);
                if (data != null)
                {
                    var club = WorldDatabase.GetClub(data.managedClubId);
                    var league = WorldDatabase.GetLeague(data.leagueId);
                    summary.hasSave = true;
                    summary.schemaVersion = data.schemaVersion;
                    summary.leagueId = data.leagueId;
                    summary.managedClubId = data.managedClubId;
                    summary.clubName = club != null ? club.Name : data.managedClubId;
                    summary.leagueName = league != null ? league.Name : data.leagueId;
                    summary.season = data.season;
                    summary.matchweek = data.matchweek;
                    summary.transferBudget = data.transferBudget;
                    summary.lastSavedUtc = data.lastSavedUtc ?? string.Empty;
                }
                summaries[i] = summary;
            }
            return summaries;
        }

        public static CareerSaveData DeserializeAndMigrateJson(string json, out bool hasFutureSchema)
        {
            hasFutureSchema = false;
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                var data = JsonUtility.FromJson<CareerSaveData>(json);
                if (data == null)
                    return null;
                if (data.schemaVersion > CurrentSchemaVersion)
                {
                    hasFutureSchema = true;
                    return null;
                }

                if (data.schemaVersion < CurrentSchemaVersion)
                    Migrate(data);
                else
                    Normalize(data);

                return IsValid(data) ? data : null;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Football Manager Life: JSON parse failed: {exception.Message}");
                return null;
            }
        }

        private static CareerSaveData TryMigrateLegacyPlayerPrefs()
        {
            var primaryJson = PlayerPrefs.HasKey(LegacySaveKey) ? PlayerPrefs.GetString(LegacySaveKey, string.Empty) : string.Empty;
            var migrated = DeserializeAndMigrateJson(primaryJson, out var hasFuture);
            if (hasFuture)
                return null;
            if (migrated != null)
            {
                CareerKitSystem.MigrateFromPlayerPrefs(migrated, migrated.managedClubId);
                return migrated;
            }

            var backupJson = PlayerPrefs.HasKey(LegacyBackupSaveKey) ? PlayerPrefs.GetString(LegacyBackupSaveKey, string.Empty) : string.Empty;
            migrated = DeserializeAndMigrateJson(backupJson, out hasFuture);
            if (hasFuture || migrated == null)
                return null;

            CareerKitSystem.MigrateFromPlayerPrefs(migrated, migrated.managedClubId);
            return migrated;
        }

        private static CareerSaveData ReadSummarySafe(int slot)
        {
            var data = ReadJsonFile(SlotFilePath(slot), out _, out _);
            if (data != null)
                return data;
            return ReadJsonFile(SlotBackupFilePath(slot), out _, out _);
        }

        private static CareerSaveData ReadJsonFile(string path, out bool needsPersist, out bool hasFutureSchema)
        {
            needsPersist = false;
            hasFutureSchema = false;
            if (!File.Exists(path))
                return null;

            try
            {
                var json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                    return null;

                var peek = JsonUtility.FromJson<CareerSaveData>(json);
                if (peek != null && peek.schemaVersion < CurrentSchemaVersion)
                    needsPersist = true;

                return DeserializeAndMigrateJson(json, out hasFutureSchema);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Football Manager Life career save \"{path}\" could not be loaded: {exception.Message}");
                return null;
            }
        }

        private static void Migrate(CareerSaveData data)
        {
            var previousVersion = data.schemaVersion;
            data.schemaVersion = CurrentSchemaVersion;
            data.worldSeed = data.worldSeed == 0 ? WorldDatabase.DefaultWorldSeed : data.worldSeed;

            if (previousVersion < 4)
            {
                var legacyIndex = Array.IndexOf(LegacyClubIds, data.managedClubId);
                data.leagueId = WorldDatabase.DefaultLeagueId;
                data.matchweek = 1;
                data.standings = Array.Empty<CareerClubStanding>();

                Normalize(data);

                var clubs = WorldDatabase.GetLeagueClubs(data.leagueId);
                if (clubs.Length > 0)
                    data.managedClubId = clubs[legacyIndex >= 0 && legacyIndex < clubs.Length ? legacyIndex : 0].Id;

                Normalize(data);
                return;
            }

            // v4-v7 migration: preserve standings, cup, transfers, contracts, honours,
            // and populate v8 manager, progression, training, scouting, calendar, and kits.
            if (string.IsNullOrEmpty(SaveDirectoryOverride))
                CareerKitSystem.MigrateFromPlayerPrefs(data, data.managedClubId);

            Normalize(data);
        }

        public static void Normalize(CareerSaveData data)
        {
            data.schemaVersion = CurrentSchemaVersion;
            data.saveSlot = ClampSlot(data.saveSlot <= 0 ? 1 : data.saveSlot);
            data.lastSavedUtc ??= string.Empty;
            data.worldSeed = data.worldSeed == 0 ? WorldDatabase.DefaultWorldSeed : data.worldSeed;
            data.season = Math.Max(1, data.season);
            data.transferBudget = Math.Max(0, data.transferBudget);
            data.played = Math.Max(0, data.played);
            data.wins = Math.Max(0, data.wins);
            data.draws = Math.Max(0, data.draws);
            data.losses = Math.Max(0, data.losses);
            data.formationId = CareerFormationSystem.NormalizeFormation(data.formationId);
            data.tacticalStyle = CareerFormationSystem.NormalizeTacticalStyle(data.tacticalStyle);

            data.manager ??= new ManagerProfileData();
            if (string.IsNullOrWhiteSpace(data.manager.managerName))
                data.manager.managerName = "Head Coach";
            if (string.IsNullOrWhiteSpace(data.manager.nationality))
                data.manager.nationality = "England";
            data.manager.reputation = Clamp(data.manager.reputation <= 0 ? 50 : data.manager.reputation, 1, 100);
            data.manager.tacticalKnowledge = Clamp(data.manager.tacticalKnowledge <= 0 ? 52 : data.manager.tacticalKnowledge, 1, 99);
            data.manager.coachingRating = Clamp(data.manager.coachingRating <= 0 ? 52 : data.manager.coachingRating, 1, 99);
            data.manager.matchesManaged = Math.Max(0, data.manager.matchesManaged);
            data.manager.trophiesWon = Math.Max(0, data.manager.trophiesWon);

            CareerLeagueSystem.EnsureStandings(data);
            CareerCupSystem.Normalize(data);
            PlayerProgressionSystem.Normalize(data);
            TrainingCenterSystem.Normalize(data);
            ScoutingNetworkSystem.Normalize(data);
            TransferNegotiationSystem.Normalize(data);
            SeasonCalendarSystem.Normalize(data);
            CareerKitSystem.Normalize(data);
            CareerTransferSystem.Normalize(data);
            PlayerProgressionSystem.EnsureManagedSquadStates(data);
        }

        private static bool StandingIsValid(CareerClubStanding standing, string leagueId)
        {
            var club = standing == null ? null : WorldDatabase.GetClub(standing.clubId);
            return standing != null
                && club != null
                && club.LeagueId == leagueId
                && standing.played >= 0
                && standing.wins >= 0
                && standing.draws >= 0
                && standing.losses >= 0
                && standing.goalsFor >= 0
                && standing.goalsAgainst >= 0
                && standing.wins + standing.draws + standing.losses == standing.played;
        }

        private static bool IsValid(CareerSaveData data)
        {
            if (data == null
                || data.schemaVersion != CurrentSchemaVersion
                || data.season < 1
                || data.matchweek < 1
                || data.matchweek > WorldDatabase.MatchweeksPerSeason
                || data.transferBudget < 0
                || data.played < 0
                || data.wins < 0
                || data.draws < 0
                || data.losses < 0
                || data.wins + data.draws + data.losses > data.played
                || string.IsNullOrEmpty(data.managedClubId)
                || !CareerFormationSystem.IsValidFormation(data.formationId)
                || !CareerFormationSystem.IsValidTacticalStyle(data.tacticalStyle)
                || data.standings == null
                || data.standings.Length != WorldDatabase.ClubsPerLeague
                || !CareerLeagueSystem.IsClubInLeague(data.leagueId, data.managedClubId)
                || data.standings.Any(item => !StandingIsValid(item, data.leagueId))
                || !CupDataIsValid(data)
                || !CareerTransferSystem.DataIsValid(data)
                || !PlayerProgressionSystem.DataIsValid(data))
            {
                return false;
            }

            return data.standings
                .Select(item => item.clubId)
                .Distinct(StringComparer.Ordinal)
                .Count() == data.standings.Length;
        }

        private static bool CupDataIsValid(CareerSaveData data)
        {
            if (data.cupRound < 0
                || data.cupRound > CareerCupSystem.Rounds
                || data.honours == null
                || data.honours.Length > CareerCupSystem.MaxHonours
                || data.cupOpponentIds == null
                || data.cupUserGoals == null
                || data.cupOpponentGoals == null
                || data.cupUserPenalties == null
                || data.cupOpponentPenalties == null
                || data.cupOpponentIds.Length != CareerCupSystem.Rounds
                || data.cupUserGoals.Length != CareerCupSystem.Rounds
                || data.cupOpponentGoals.Length != CareerCupSystem.Rounds
                || data.cupUserPenalties.Length != CareerCupSystem.Rounds
                || data.cupOpponentPenalties.Length != CareerCupSystem.Rounds)
            {
                return false;
            }

            for (var i = 0; i < CareerCupSystem.Rounds; i++)
            {
                if (data.cupUserGoals[i] < 0
                    || data.cupOpponentGoals[i] < 0
                    || data.cupUserPenalties[i] < 0
                    || data.cupOpponentPenalties[i] < 0)
                {
                    return false;
                }

                var opponentId = data.cupOpponentIds[i];
                if (string.IsNullOrEmpty(opponentId))
                    continue;
                if (!CareerLeagueSystem.IsClubInLeague(data.leagueId, opponentId))
                    return false;
            }

            if (!string.IsNullOrEmpty(data.cupChampionId) &&
                !CareerLeagueSystem.IsClubInLeague(data.leagueId, data.cupChampionId))
            {
                return false;
            }

            return true;
        }

        private static string SlotFilePath(int slot) => Path.Combine(SaveDirectory, $"slot_{ClampSlot(slot)}.json");
        private static string SlotBackupFilePath(int slot) => Path.Combine(SaveDirectory, $"slot_{ClampSlot(slot)}.bak.json");
        private static string ActiveSlotFilePath => Path.Combine(SaveDirectory, "active_slot.txt");

        private static int ReadActiveSlotMarker()
        {
            try
            {
                if (File.Exists(ActiveSlotFilePath) && int.TryParse(File.ReadAllText(ActiveSlotFilePath).Trim(), out var parsed))
                    return ClampSlot(parsed);
            }
            catch
            {
            }
            return 1;
        }

        private static void WriteActiveSlotMarker(int slot)
        {
            try
            {
                Directory.CreateDirectory(SaveDirectory);
                File.WriteAllText(ActiveSlotFilePath, ClampSlot(slot).ToString());
            }
            catch
            {
            }
        }

        private static int ClampSlot(int slot) => slot < 1 ? 1 : slot > MaxSlots ? MaxSlots : slot;
        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
