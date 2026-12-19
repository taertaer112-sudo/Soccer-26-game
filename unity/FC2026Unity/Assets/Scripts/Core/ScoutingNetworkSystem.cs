using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;

namespace FC2026.Core
{
    /// <summary>
    /// Regional scouting missions, accuracy levels, shortlist management, and
    /// fog-of-war estimation on unscouted foreign players until reports complete.
    /// </summary>
    public static class ScoutingNetworkSystem
    {
        public const int MaxReports = 120;
        public const int MaxShortlist = 40;

        public static void Normalize(CareerSaveData save)
        {
            if (save == null)
                return;

            save.scoutNetworkLevel = Clamp(save.scoutNetworkLevel, 1, 5);
            save.scoutXp = Math.Max(0, save.scoutXp);
            save.scoutAssignments ??= Array.Empty<ScoutAssignmentData>();
            save.scoutReports ??= Array.Empty<ScoutReportData>();
            save.shortlistedPlayerIds ??= Array.Empty<string>();
        }

        public static int MaxActiveAssignments(CareerSaveData save)
        {
            var level = save == null ? 1 : Clamp(save.scoutNetworkLevel, 1, 5);
            return 2 + level;
        }

        public static int ActiveAssignmentCount(CareerSaveData save)
        {
            if (save?.scoutAssignments == null)
                return 0;
            var count = 0;
            foreach (var a in save.scoutAssignments)
            {
                if (a != null && !a.completed)
                    count++;
            }
            return count;
        }

        public static int CalculateMissionCost(string countryId, int durationWeeks)
        {
            var country = WorldDatabase.GetCountry(countryId);
            var strength = country != null ? country.Strength : 2;
            var weeks = Clamp(durationWeeks, 1, 4);
            return (120000 + strength * 55000) * weeks;
        }

        public static bool StartAssignment(
            CareerSaveData save,
            string countryId,
            string clubId,
            int durationWeeks,
            out string message)
        {
            message = string.Empty;
            if (save == null)
            {
                message = "No active career.";
                return false;
            }

            Normalize(save);
            var country = WorldDatabase.GetCountry(countryId);
            if (country == null)
            {
                message = "Select a valid country to scout.";
                return false;
            }

            if (ActiveAssignmentCount(save) >= MaxActiveAssignments(save))
            {
                message = $"Scouting network full ({MaxActiveAssignments(save)} active missions).";
                return false;
            }

            var weeks = Clamp(durationWeeks, 1, 4);
            var cost = CalculateMissionCost(countryId, weeks);
            if (cost > save.transferBudget)
            {
                message = $"Need {CareerTransferSystem.FormatMoney(cost)} to fund this scouting mission.";
                return false;
            }

            var resolvedClubId = string.Empty;
            if (!string.IsNullOrEmpty(clubId))
            {
                var club = WorldDatabase.GetClub(clubId);
                if (club != null && club.CountryId == countryId)
                    resolvedClubId = club.Id;
            }

            save.transferBudget -= cost;
            var id = $"SCT-{save.season}-{save.matchweek}-{save.scoutAssignments.Length + 1}-{countryId}";
            var list = new List<ScoutAssignmentData>(save.scoutAssignments)
            {
                new ScoutAssignmentData
                {
                    assignmentId = id,
                    countryId = countryId,
                    clubId = resolvedClubId,
                    durationWeeks = weeks,
                    weeksRemaining = weeks,
                    cost = cost,
                    scoutLevel = save.scoutNetworkLevel,
                    createdSeason = save.season,
                    createdWeek = save.matchweek,
                    completed = false
                }
            };
            save.scoutAssignments = list.ToArray();

            var targetLabel = string.IsNullOrEmpty(resolvedClubId)
                ? country.Name
                : WorldDatabase.GetClub(resolvedClubId)?.Name ?? country.Name;
            message = $"Scout dispatched to {targetLabel} ({weeks}w, {CareerTransferSystem.FormatMoney(cost)}).";
            return true;
        }

        public static int TickAssignmentsWeek(CareerSaveData save)
        {
            if (save == null)
                return 0;

            Normalize(save);
            var completedCount = 0;

            foreach (var assignment in save.scoutAssignments)
            {
                if (assignment == null || assignment.completed)
                    continue;

                assignment.weeksRemaining--;
                if (assignment.weeksRemaining <= 0)
                {
                    assignment.weeksRemaining = 0;
                    assignment.completed = true;
                    completedCount++;
                    GenerateReportsForAssignment(save, assignment);
                }
            }

            return completedCount;
        }

        public static ScoutReportData GetReport(CareerSaveData save, string playerId)
        {
            if (save?.scoutReports == null || string.IsNullOrEmpty(playerId))
                return null;

            for (var i = 0; i < save.scoutReports.Length; i++)
            {
                var report = save.scoutReports[i];
                if (report != null && report.playerId == playerId)
                    return report;
            }
            return null;
        }

        public static bool HasFullExactAccess(CareerSaveData save, string playerId)
        {
            if (save == null || string.IsNullOrEmpty(playerId))
                return true;

            var clubId = CareerTransferSystem.ClubOf(save, playerId);
            if (string.IsNullOrEmpty(clubId) || clubId == save.managedClubId)
                return true;

            var club = WorldDatabase.GetClub(clubId);
            if (club != null && club.LeagueId == save.leagueId)
                return true;

            var report = GetReport(save, playerId);
            return report != null && report.confidence >= 72;
        }

        public static string GetDisplayOverall(CareerSaveData save, WorldPlayer player)
        {
            if (player == null)
                return "-";
            if (HasFullExactAccess(save, player.Id))
                return player.Overall.ToString();

            var report = GetReport(save, player.Id);
            if (report != null)
                return report.estimatedMinOverall == report.estimatedMaxOverall
                    ? report.estimatedMinOverall.ToString()
                    : $"{report.estimatedMinOverall}-{report.estimatedMaxOverall}";

            // Unscouted foreign fog-of-war estimate.
            var bandOffset = WorldHash.Index(player.Id + "|fog", 5);
            var min = Clamp(player.Overall - 6 - bandOffset, 40, 92);
            var max = Clamp(min + 10, min + 4, 99);
            return $"{min}-{max}?";
        }

        public static bool IsShortlisted(CareerSaveData save, string playerId)
        {
            if (save?.shortlistedPlayerIds == null || string.IsNullOrEmpty(playerId))
                return false;
            return Array.IndexOf(save.shortlistedPlayerIds, playerId) >= 0;
        }

        public static bool ToggleShortlist(CareerSaveData save, string playerId, out bool added)
        {
            added = false;
            if (save == null || string.IsNullOrEmpty(playerId))
                return false;

            Normalize(save);
            var list = new List<string>(save.shortlistedPlayerIds);
            if (list.Remove(playerId))
            {
                save.shortlistedPlayerIds = list.ToArray();
                return true;
            }

            if (list.Count >= MaxShortlist)
                list.RemoveAt(0);
            list.Add(playerId);
            save.shortlistedPlayerIds = list.ToArray();
            added = true;
            return true;
        }

        private static void GenerateReportsForAssignment(CareerSaveData save, ScoutAssignmentData assignment)
        {
            var league = WorldDatabase.GetLeagueForCountry(assignment.countryId);
            if (league == null)
                return;

            var clubs = string.IsNullOrEmpty(assignment.clubId)
                ? WorldDatabase.GetLeagueClubs(league.Id)
                    .OrderByDescending(c => c.Strength)
                    .Take(3)
                    .ToArray()
                : new[] { WorldDatabase.GetClub(assignment.clubId) }.Where(c => c != null).ToArray();

            var confidence = Clamp(48 + assignment.scoutLevel * 8 + assignment.durationWeeks * 7, 50, 96);
            var spread = confidence >= 85 ? 0 : confidence >= 72 ? 1 : confidence >= 60 ? 3 : 5;

            var reportsByPlayer = new Dictionary<string, ScoutReportData>(StringComparer.Ordinal);
            if (save.scoutReports != null)
            {
                foreach (var r in save.scoutReports)
                {
                    if (r != null && !string.IsNullOrEmpty(r.playerId))
                        reportsByPlayer[r.playerId] = r;
                }
            }

            foreach (var club in clubs)
            {
                var squad = CareerTransferSystem.GetSquad(save, club.Id)
                    .OrderByDescending(p => p.Overall)
                    .Take(string.IsNullOrEmpty(assignment.clubId) ? 3 : 8);

                foreach (var player in squad)
                {
                    var potential = PlayerProgressionSystem.ComputePotential(player);
                    var noise = WorldHash.Index(player.Id + "|" + assignment.assignmentId, spread * 2 + 1) - spread;
                    var minOvr = Clamp(player.Overall - spread + noise / 2, 40, 99);
                    var maxOvr = Clamp(Math.Max(minOvr, player.Overall + spread + noise / 2), minOvr, 99);
                    var potMin = Clamp(potential - spread, minOvr, 99);
                    var potMax = Clamp(Math.Max(potMin, potential + spread), potMin, 99);

                    reportsByPlayer[player.Id] = new ScoutReportData
                    {
                        playerId = player.Id,
                        clubId = club.Id,
                        countryId = club.CountryId,
                        confidence = confidence,
                        estimatedMinOverall = minOvr,
                        estimatedMaxOverall = maxOvr,
                        estimatedPotentialMin = potMin,
                        estimatedPotentialMax = potMax,
                        estimatedValue = CareerTransferSystem.PriceFor(save, player.Id),
                        recommendation = Recommend(player.Overall, potential, player.Age),
                        scoutedSeason = save.season,
                        scoutedWeek = save.matchweek
                    };
                }
            }

            save.scoutReports = reportsByPlayer.Values
                .OrderByDescending(r => r.scoutedSeason)
                .ThenByDescending(r => r.scoutedWeek)
                .ThenByDescending(r => r.estimatedMaxOverall)
                .Take(MaxReports)
                .ToArray();

            save.scoutXp += 35 + assignment.durationWeeks * 25;
            while (save.scoutNetworkLevel < 5 && save.scoutXp >= save.scoutNetworkLevel * 120)
            {
                save.scoutXp -= save.scoutNetworkLevel * 120;
                save.scoutNetworkLevel++;
            }
        }

        private static string Recommend(int ovr, int potential, int age)
        {
            if (ovr >= 78 || (age <= 22 && potential >= 82))
                return "Priority Target";
            if (ovr >= 70 || potential >= 76)
                return "Strong Fit";
            if (ovr >= 62)
                return "Squad Depth";
            return "Monitor";
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
