using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;

namespace FC2026.Core
{
    /// <summary>
    /// Idempotent season calendar and weekly financial/scouting/medical event loop.
    /// Guarantees weekly wages, matchday revenue, scouting progress, and injury recovery
    /// are processed at most once per unique matchweek key.
    /// </summary>
    public static class SeasonCalendarSystem
    {
        public const int MaxProcessedKeys = 160;
        public const int MaxInboxEvents = 40;

        public static void Normalize(CareerSaveData save)
        {
            if (save == null)
                return;

            save.calendar ??= new SeasonCalendarData();
            save.calendar.currentDayOfWeek = Clamp(save.calendar.currentDayOfWeek, 1, 7);
            save.calendar.lastWeeklyTickKey ??= string.Empty;
            save.calendar.lastTrainingKey ??= string.Empty;
            save.calendar.processedEventKeys ??= Array.Empty<string>();
            save.calendar.inboxEvents ??= Array.Empty<ClubCalendarEventData>();
            save.lastFinanceSummary ??= string.Empty;
        }

        public static bool HasProcessedEvent(CareerSaveData save, string eventKey)
        {
            if (save?.calendar?.processedEventKeys == null || string.IsNullOrEmpty(eventKey))
                return false;
            return Array.IndexOf(save.calendar.processedEventKeys, eventKey) >= 0;
        }

        public static string GetDateLabel(CareerSaveData save)
        {
            if (save == null)
                return "Season 1 • Week 1";

            var week = Clamp(save.matchweek, 1, WorldDatabase.MatchweeksPerSeason);
            var monthIndex = (week - 1) * 10 / WorldDatabase.MatchweeksPerSeason;
            var months = new[] { "AUG", "SEP", "OCT", "NOV", "DEC", "JAN", "FEB", "MAR", "APR", "MAY" };
            var month = months[Clamp(monthIndex, 0, months.Length - 1)];
            var day = 1 + ((week - 1) * 7) % 28;
            return $"S{save.season} • {month} {day:00} (W{week}/{WorldDatabase.MatchweeksPerSeason})";
        }

        public static ClubCalendarEventData[] GetUpcomingSchedule(CareerSaveData save)
        {
            if (save == null)
                return Array.Empty<ClubCalendarEventData>();

            var items = new List<ClubCalendarEventData>(5);
            var week = save.matchweek;

            items.Add(new ClubCalendarEventData
            {
                eventId = "UP-TRAIN",
                season = save.season,
                matchweek = week,
                title = TrainingCenterSystem.CanTrainThisWeek(save)
                    ? $"Training Slot Available ({save.trainingPlan?.focus ?? "Technical"})"
                    : "Weekly Training Completed",
                detail = save.trainingPlan?.lastSummary ?? "Prepare players before matchday.",
                category = "Training"
            });

            var next = CareerLeagueSystem.GetNextFixture(save);
            if (next.IsValid)
            {
                var opp = WorldDatabase.GetClub(next.OpponentClubId);
                var comp = next.Kind == CareerFixtureKind.Cup
                    ? CareerCupSystem.CompetitionName(save)
                    : CareerLeagueSystem.GetLeagueName(save);
                items.Add(new ClubCalendarEventData
                {
                    eventId = "UP-MATCH",
                    season = save.season,
                    matchweek = week,
                    title = $"{comp}: {(next.UserIsHome ? "vs" : "at")} {opp?.Name ?? next.OpponentClubId}",
                    detail = next.UserIsHome ? "Home Fixture" : "Away Fixture",
                    category = "Match"
                });
            }

            if (week == 5 || week == 18)
            {
                items.Add(new ClubCalendarEventData
                {
                    eventId = "UP-DEADLINE",
                    season = save.season,
                    matchweek = week,
                    title = "Transfer Window Deadline Week",
                    detail = "Final week to finalize club-to-club signings before window closes.",
                    category = "Transfer"
                });
            }
            else if (week == 13)
            {
                items.Add(new ClubCalendarEventData
                {
                    eventId = "UP-WINTER",
                    season = save.season,
                    matchweek = week,
                    title = "Winter Transfer Window Opens Next Week",
                    detail = "Review scouting reports and shortlist targets ahead of Week 14.",
                    category = "Transfer"
                });
            }

            var cupRound = CareerCupSystem.RoundForWeek(week);
            if (cupRound > 0 && save.cupRound == cupRound)
            {
                items.Add(new ClubCalendarEventData
                {
                    eventId = "UP-CUP",
                    season = save.season,
                    matchweek = week,
                    title = $"{CareerCupSystem.CompetitionName(save)} {CareerCupSystem.RoundName(cupRound)}",
                    detail = "Follows this week's league match.",
                    category = "Match"
                });
            }

            var wageBill = CareerTransferSystem.WageBill(save);
            items.Add(new ClubCalendarEventData
            {
                eventId = "UP-FINANCE",
                season = save.season,
                matchweek = week,
                title = $"Weekly Payroll Due: {CareerTransferSystem.FormatMoney(wageBill)}",
                detail = $"Current Transfer & Club Budget: {CareerTransferSystem.FormatMoney(save.transferBudget)}",
                category = "Finance"
            });

            return items.ToArray();
        }

        public static bool ProcessWeekTransition(
            CareerSaveData save,
            int completedWeek,
            int userGoals,
            int opponentGoals,
            bool userWasHome)
        {
            if (save == null)
                return false;

            Normalize(save);
            var eventKey = $"WK-S{save.season}-W{completedWeek}";
            if (HasProcessedEvent(save, eventKey))
                return false;

            MarkEventProcessed(save, eventKey);
            save.calendar.lastWeeklyTickKey = eventKey;

            // 1. Matchday revenue & weekly wages.
            var club = CareerLeagueSystem.GetManagedClub(save);
            var capacity = club != null ? Math.Max(4000, club.Capacity) : 12000;
            var gateIncome = userWasHome ? capacity * 12 : capacity * 3;
            var resultBonus = userGoals > opponentGoals ? 140000 : userGoals == opponentGoals ? 55000 : 20000;
            var revenue = gateIncome + resultBonus;

            var wages = CareerTransferSystem.WageBill(save);
            save.weeklyWageExpense = wages;
            save.totalWagesPaid += wages;
            save.totalMatchRevenue += revenue;

            var netDelta = revenue - wages;
            save.transferBudget = Math.Max(0, save.transferBudget + netDelta);
            var netSign = netDelta >= 0 ? "+" : "-";
            save.lastFinanceSummary = $"W{completedWeek}: Rev {CareerTransferSystem.FormatMoney(revenue)} | Wages {CareerTransferSystem.FormatMoney(wages)} (Net {netSign}{CareerTransferSystem.FormatMoney(Math.Abs(netDelta))})";

            AddInboxEvent(
                save,
                completedWeek,
                "Weekly Financial Statement",
                save.lastFinanceSummary,
                "Finance");

            // 2. Tick scouting network missions.
            var scoutedDone = ScoutingNetworkSystem.TickAssignmentsWeek(save);
            if (scoutedDone > 0)
            {
                AddInboxEvent(
                    save,
                    completedWeek,
                    "Scouting Report Ready",
                    $"{scoutedDone} scouting assignment(s) completed. Check Scouting Network.",
                    "Scouting");
            }

            // 3. Tick medical recovery & weekly rest.
            PlayerProgressionSystem.TickWeeklyRecovery(save);

            // 4. Manager experience & reputation update.
            if (save.manager != null)
            {
                save.manager.matchesManaged++;
                if (userGoals > opponentGoals)
                    save.manager.reputation = Clamp(save.manager.reputation + 1, 1, 100);
                else if (userGoals < opponentGoals && opponentGoals - userGoals >= 3)
                    save.manager.reputation = Clamp(save.manager.reputation - 1, 1, 100);
            }

            // 5. Window milestone notifications for upcoming week.
            var nextWeek = completedWeek + 1;
            if (nextWeek == 6)
                AddInboxEvent(save, completedWeek, "Transfer Window Closed", "Summer window closed until Week 14.", "Transfer");
            else if (nextWeek == 14)
                AddInboxEvent(save, completedWeek, "Winter Window Open", "Mid-season transfer window is now open (W14-W18).", "Transfer");
            else if (nextWeek == 19)
                AddInboxEvent(save, completedWeek, "Winter Window Closed", "Mid-season window closed until next season.", "Transfer");

            return true;
        }

        public static void AddInboxEvent(CareerSaveData save, int week, string title, string detail, string category)
        {
            if (save == null)
                return;
            Normalize(save);

            var list = new List<ClubCalendarEventData>(save.calendar.inboxEvents.Length + 1)
            {
                new ClubCalendarEventData
                {
                    eventId = $"EVT-{save.season}-{week}-{save.calendar.inboxEvents.Length + 1}",
                    season = save.season,
                    matchweek = week,
                    title = title ?? string.Empty,
                    detail = detail ?? string.Empty,
                    category = category ?? "Club"
                }
            };
            list.AddRange(save.calendar.inboxEvents.Take(MaxInboxEvents - 1));
            save.calendar.inboxEvents = list.ToArray();
        }

        private static void MarkEventProcessed(CareerSaveData save, string eventKey)
        {
            var keys = new List<string>(save.calendar.processedEventKeys ?? Array.Empty<string>())
            {
                eventKey
            };
            while (keys.Count > MaxProcessedKeys)
                keys.RemoveAt(0);
            save.calendar.processedEventKeys = keys.ToArray();
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
