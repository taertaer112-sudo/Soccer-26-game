using System;
using System.IO;
using System.Linq;
using FC2026.Core;
using FC2026.World;
using NUnit.Framework;

namespace FC2026.Tests.EditMode
{
    public sealed class CareerCoreTests
    {
        private string tempSaveDir;

        [SetUp]
        public void SetUp()
        {
            tempSaveDir = Path.Combine(Path.GetTempPath(), "fml_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempSaveDir);
            CareerSaveSystem.SaveDirectoryOverride = tempSaveDir;
            CareerTransferSystem.Invalidate();
        }

        [TearDown]
        public void TearDown()
        {
            CareerSaveSystem.SaveDirectoryOverride = null;
            CareerTransferSystem.Invalidate();
            try
            {
                if (!string.IsNullOrEmpty(tempSaveDir) && Directory.Exists(tempSaveDir))
                    Directory.Delete(tempSaveDir, true);
            }
            catch
            {
            }
        }

        private static CareerSaveData CreateTestCareer(int slot = 1, int clubIndex = 0, int budget = 25000000)
        {
            var league = WorldDatabase.GetLeague(WorldDatabase.DefaultLeagueId) ?? WorldDatabase.GetLeagues()[0];
            var clubs = WorldDatabase.GetLeagueClubs(league.Id);
            var club = clubs[Math.Abs(clubIndex) % clubs.Length];
            var save = new CareerSaveData
            {
                saveSlot = slot,
                leagueId = league.Id,
                managedClubId = club.Id,
                season = 1,
                matchweek = 1,
                transferBudget = budget,
                formationId = CareerFormationSystem.DefaultFormation,
                tacticalStyle = CareerFormationSystem.DefaultTacticalStyle,
                manager = new ManagerProfileData
                {
                    managerName = "Test Coach",
                    nationality = "England",
                    reputation = 60,
                    tacticalKnowledge = 62,
                    coachingRating = 65
                }
            };
            CareerSaveSystem.Normalize(save);
            return save;
        }

        [Test]
        public void SaveLoadAndMultiSlotIndependenceWork()
        {
            var slot1 = CreateTestCareer(slot: 1, clubIndex: 0, budget: 18000000);
            var slot2 = CreateTestCareer(slot: 2, clubIndex: 1, budget: 42000000);

            Assert.That(CareerSaveSystem.SaveToSlot(1, slot1), Is.True);
            Assert.That(CareerSaveSystem.SaveToSlot(2, slot2), Is.True);

            var slots = CareerSaveSystem.ListSlots();
            Assert.That(slots.Length, Is.EqualTo(CareerSaveSystem.MaxSlots));
            Assert.That(slots[0].hasSave, Is.True);
            Assert.That(slots[1].hasSave, Is.True);
            Assert.That(slots[2].hasSave, Is.False);

            var loaded1 = CareerSaveSystem.LoadSlot(1);
            var loaded2 = CareerSaveSystem.LoadSlot(2);
            Assert.That(loaded1, Is.Not.Null);
            Assert.That(loaded2, Is.Not.Null);
            Assert.That(loaded1.managedClubId, Is.EqualTo(slot1.managedClubId));
            Assert.That(loaded2.managedClubId, Is.EqualTo(slot2.managedClubId));
            Assert.That(loaded1.transferBudget, Is.EqualTo(18000000));
            Assert.That(loaded2.transferBudget, Is.EqualTo(42000000));
            Assert.That(loaded1.managedClubId, Is.Not.EqualTo(loaded2.managedClubId));

            CareerSaveSystem.DeleteSlot(2);
            Assert.That(CareerSaveSystem.LoadSlot(2), Is.Null);
            Assert.That(CareerSaveSystem.LoadSlot(1), Is.Not.Null);
        }

        [Test]
        public void LegacyV7MigrationAndBackupRecoveryWork()
        {
            var league = WorldDatabase.GetLeague(WorldDatabase.DefaultLeagueId) ?? WorldDatabase.GetLeagues()[0];
            var club = WorldDatabase.GetLeagueClubs(league.Id)[0];
            var legacyJson =
                $"{{\"schemaVersion\":7,\"worldSeed\":2026,\"leagueId\":\"{league.Id}\",\"managedClubId\":\"{club.Id}\",\"season\":2,\"matchweek\":9,\"transferBudget\":12345678,\"formationId\":\"4-3-3\",\"tacticalStyle\":\"Attacking\"}}";

            var migrated = CareerSaveSystem.DeserializeAndMigrateJson(legacyJson, out var hasFuture);
            Assert.That(hasFuture, Is.False);
            Assert.That(migrated, Is.Not.Null);
            Assert.That(migrated.schemaVersion, Is.EqualTo(CareerSchema.Version));
            Assert.That(migrated.season, Is.EqualTo(2));
            Assert.That(migrated.matchweek, Is.EqualTo(9));
            Assert.That(migrated.transferBudget, Is.EqualTo(12345678));
            Assert.That(migrated.trainingPlan, Is.Not.Null);
            Assert.That(migrated.calendar, Is.Not.Null);
            Assert.That(migrated.manager, Is.Not.Null);
            Assert.That(migrated.playerStates.Length, Is.GreaterThan(0));

            // Save twice so .bak.json exists, then corrupt primary file and verify backup recovery.
            var save = CreateTestCareer(slot: 3, clubIndex: 2, budget: 31000000);
            Assert.That(CareerSaveSystem.SaveToSlot(3, save), Is.True);
            save.transferBudget = 32000000;
            Assert.That(CareerSaveSystem.SaveToSlot(3, save), Is.True);

            var primaryPath = Path.Combine(tempSaveDir, "slot_3.json");
            Assert.That(File.Exists(Path.Combine(tempSaveDir, "slot_3.bak.json")), Is.True);
            File.WriteAllText(primaryPath, "{CORRUPT_JSON");

            var recovered = CareerSaveSystem.LoadSlot(3);
            Assert.That(recovered, Is.Not.Null);
            Assert.That(recovered.managedClubId, Is.EqualTo(save.managedClubId));
            Assert.That(recovered.transferBudget, Is.EqualTo(31000000));
        }

        [Test]
        public void PlayerProgressionUpdatesLiveSquadAndRespectsPotential()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0);
            var squad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            var target = squad.OrderBy(p => p.Age).First();
            var baseOvr = target.Overall;
            var state = PlayerProgressionSystem.GetOrCreateState(save, target);
            var potential = state.potential;

            for (var i = 0; i < 8; i++)
                PlayerProgressionSystem.AddXp(save, target, 300, "Technical");

            Assert.That(state.level, Is.GreaterThan(1));
            CareerTransferSystem.Invalidate();
            var refreshed = CareerTransferSystem.GetSquad(save, save.managedClubId).First(p => p.Id == target.Id);
            Assert.That(refreshed.Overall, Is.GreaterThanOrEqualTo(baseOvr));
            Assert.That(refreshed.Overall, Is.LessThanOrEqualTo(potential));
        }

        [Test]
        public void TrainingCenterGrantsXpAndEnforcesWeeklyLockAndInjuries()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0);
            var squad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            var injuredPlayer = squad[0];
            var healthyPlayer = squad[1];

            var injState = PlayerProgressionSystem.GetOrCreateState(save, injuredPlayer);
            injState.injuryWeeksRemaining = 2;
            injState.injuryName = "Ankle Sprain";
            var injXpBefore = injState.xp;
            var injLevelBefore = injState.level;

            var healthyState = PlayerProgressionSystem.GetOrCreateState(save, healthyPlayer);
            var healthyFatigueBefore = healthyState.fatigue;

            TrainingCenterSystem.SetPlan(save, "Attacking", "Intense", true);
            Assert.That(TrainingCenterSystem.CanTrainThisWeek(save), Is.True);

            var ok = TrainingCenterSystem.RunSession(save, out var summary);
            Assert.That(ok, Is.True, summary);
            Assert.That(TrainingCenterSystem.CanTrainThisWeek(save), Is.False);
            Assert.That(injState.xp, Is.EqualTo(injXpBefore));
            Assert.That(injState.level, Is.EqualTo(injLevelBefore));
            Assert.That(healthyState.xp > 0 || healthyState.level > 1, Is.True);
            Assert.That(healthyState.fatigue, Is.GreaterThanOrEqualTo(healthyFatigueBefore));

            var secondRun = TrainingCenterSystem.RunSession(save, out _);
            Assert.That(secondRun, Is.False);
        }

        [Test]
        public void ScoutingNetworkRevealsForeignPlayersAndManagesShortlist()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0, budget: 30000000);
            var managedLeague = CareerLeagueSystem.GetManagedLeague(save);
            var foreignCountry = WorldDatabase.GetCountries()
                .First(c => c.Id != managedLeague.CountryId && WorldDatabase.GetLeagueForCountry(c.Id) != null);
            var foreignLeague = WorldDatabase.GetLeagueForCountry(foreignCountry.Id);
            var foreignClub = WorldDatabase.GetLeagueClubs(foreignLeague.Id)[0];
            var foreignPlayer = CareerTransferSystem.GetSquad(save, foreignClub.Id).OrderByDescending(p => p.Overall).First();

            // Foreign player is masked with "?" range before scouting.
            var fogDisplay = ScoutingNetworkSystem.GetDisplayOverall(save, foreignPlayer);
            Assert.That(fogDisplay.EndsWith("?"), Is.True);

            var budgetBefore = save.transferBudget;
            var dispatched = ScoutingNetworkSystem.StartAssignment(save, foreignCountry.Id, foreignClub.Id, 2, out var msg);
            Assert.That(dispatched, Is.True, msg);
            Assert.That(save.transferBudget, Is.LessThan(budgetBefore));
            Assert.That(ScoutingNetworkSystem.ActiveAssignmentCount(save), Is.EqualTo(1));

            ScoutingNetworkSystem.TickAssignmentsWeek(save);
            Assert.That(ScoutingNetworkSystem.ActiveAssignmentCount(save), Is.EqualTo(1));
            var completed = ScoutingNetworkSystem.TickAssignmentsWeek(save);
            Assert.That(completed, Is.EqualTo(1));
            Assert.That(ScoutingNetworkSystem.ActiveAssignmentCount(save), Is.EqualTo(0));
            Assert.That(ScoutingNetworkSystem.GetReport(save, foreignPlayer.Id), Is.Not.Null);
            Assert.That(ScoutingNetworkSystem.GetDisplayOverall(save, foreignPlayer).EndsWith("?"), Is.False);

            Assert.That(ScoutingNetworkSystem.ToggleShortlist(save, foreignPlayer.Id, out var added), Is.True);
            Assert.That(added, Is.True);
            Assert.That(ScoutingNetworkSystem.IsShortlisted(save, foreignPlayer.Id), Is.True);
        }

        [Test]
        public void TransferWindowAndNegotiationEngineWorkWithGuards()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0, budget: 80000000);
            var rivalClub = WorldDatabase.GetLeagueClubs(save.leagueId)[1];
            var target = CareerTransferSystem.GetSquad(save, rivalClub.Id)
                .OrderBy(p => p.Overall)
                .First();

            // Window closed on matchweek 8 for club-to-club signings.
            save.matchweek = 8;
            Assert.That(TransferWindowSystem.IsTransferWindowOpen(save), Is.False);
            Assert.That(TransferWindowSystem.CanSignPlayerNow(save, target.Id, out _), Is.False);
            Assert.That(CareerTransferSystem.SignPlayer(save, target.Id, out _), Is.False);

            // Re-open window on matchweek 2 and negotiate multi-round transfer.
            save.matchweek = 2;
            Assert.That(TransferWindowSystem.IsTransferWindowOpen(save), Is.True);

            var started = TransferNegotiationSystem.StartTransferNegotiation(save, target.Id, out var neg, out var msg);
            Assert.That(started, Is.True, msg);
            Assert.That(neg, Is.Not.Null);

            // Low opening bid should return a counter-offer rather than collapsing or signing.
            var lowAgreed = TransferNegotiationSystem.SubmitOffer(
                save, neg.negotiationId, (int)(neg.askingFee * 0.72f), (int)(neg.requestedWage * 0.85f), 3, 200, 0, neg.releaseClause, out _);
            Assert.That(lowAgreed, Is.False);
            Assert.That(neg.status, Is.EqualTo("Active"));
            Assert.That(neg.round, Is.EqualTo(2));

            // Matching counter terms completes transfer + contract + wage bill update.
            var accepted = TransferNegotiationSystem.SubmitOffer(
                save, neg.negotiationId, neg.counterFee, neg.requestedWage, 4, 400, 200, neg.releaseClause, out msg);
            Assert.That(accepted, Is.True, msg);
            Assert.That(neg.status, Is.EqualTo("Accepted"));
            Assert.That(CareerTransferSystem.ClubOf(save, target.Id), Is.EqualTo(save.managedClubId));
            Assert.That(CareerTransferSystem.FindContract(save, target.Id), Is.Not.Null);
            Assert.That(save.weeklyWageExpense, Is.GreaterThan(0));

            // Squad size floor guard prevents selling below MinimumSquadSize.
            var ownSquad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            foreach (var p in ownSquad.Where(x => x.Position != PlayerPosition.Goalkeeper))
            {
                if (CareerTransferSystem.GetSquad(save, save.managedClubId).Length <= CareerTransferSystem.MinimumSquadSize)
                    break;
                CareerTransferSystem.ReleasePlayer(save, p.Id, out _);
            }
            var finalCount = CareerTransferSystem.GetSquad(save, save.managedClubId).Length;
            Assert.That(finalCount, Is.GreaterThanOrEqualTo(CareerTransferSystem.MinimumSquadSize));
            var nonGk = CareerTransferSystem.GetSquad(save, save.managedClubId).First(p => p.Position != PlayerPosition.Goalkeeper);
            if (finalCount <= CareerTransferSystem.MinimumSquadSize)
                Assert.That(CareerTransferSystem.ReleasePlayer(save, nonGk.Id, out _), Is.False);
        }

        [Test]
        public void AdminMatchSimulatorSupportsSpeedSubsTacticsAndCommit()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0);
            var session = CareerAdminMatchSession.Create(save);
            Assert.That(session, Is.Not.Null);

            session.SpeedMultiplier = 8f;
            session.Update(5.0f);
            Assert.That(session.CurrentMinute, Is.GreaterThan(20));

            session.SetUserTactics("4-4-2", "Attacking");
            Assert.That(session.UserFormation, Is.EqualTo("4-4-2"));
            Assert.That(session.UserTactic, Is.EqualTo("Attacking"));

            var starter = session.UserPlayers.First(p => p.OnPitch && p.Player.Position != PlayerPosition.Goalkeeper);
            var bench = session.UserPlayers.First(p => !p.OnPitch && !p.SubbedOut && !p.Injured);
            var subOk = session.MakeSubstitution(starter.Player.Id, bench.Player.Id, out var subMsg);
            Assert.That(subOk, Is.True, subMsg);
            Assert.That(session.SubstitutionsUsed, Is.EqualTo(1));
            Assert.That(starter.OnPitch, Is.False);
            Assert.That(bench.OnPitch, Is.True);

            session.SkipToFullTime();
            Assert.That(session.IsFinished, Is.True);
            Assert.That(session.CurrentMinute, Is.EqualTo(90));

            var weekBefore = save.matchweek;
            Assert.That(session.CommitToCareer(save), Is.True);
            Assert.That(session.Committed, Is.True);
            Assert.That(save.played, Is.EqualTo(1));
            Assert.That(save.matchweek, Is.EqualTo(weekBefore + 1));

            // Re-committing the same session must be blocked.
            Assert.That(session.CommitToCareer(save), Is.False);
        }

        [Test]
        public void DynamicClubStrengthRespondsToRosterChangesAndDrivesSimulation()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0, budget: 120000000);
            var clubId = save.managedClubId;
            var baseStrength = CareerLeagueSystem.ComputeClubEffectiveStrength(save, clubId);

            // Injuring top 3 players should reduce effective club strength.
            var topThree = CareerTransferSystem.GetSquad(save, clubId).OrderByDescending(p => p.Overall).Take(3).ToArray();
            foreach (var star in topThree)
            {
                var st = PlayerProgressionSystem.GetOrCreateState(save, star);
                st.injuryWeeksRemaining = 3;
                st.injuryName = "Hamstring Strain";
            }
            var injuredStrength = CareerLeagueSystem.ComputeClubEffectiveStrength(save, clubId);
            Assert.That(injuredStrength, Is.LessThanOrEqualTo(baseStrength));

            // Clear injuries and verify dynamic simulation favors materially stronger side.
            foreach (var star in topThree)
                PlayerProgressionSystem.GetOrCreateState(save, star).injuryWeeksRemaining = 0;

            var clubs = WorldDatabase.GetLeagueClubs(save.leagueId);
            var home = clubs[0];
            var away = clubs[1];
            var strongHomeWins = 0;
            for (var seed = 1; seed <= 30; seed++)
            {
                var r = WorldSimulation.SimulateWithStrength(home, away, 88, 52, seed);
                if (r.HomeGoals > r.AwayGoals)
                    strongHomeWins++;
            }
            Assert.That(strongHomeWins, Is.GreaterThan(18));
        }

        [Test]
        public void SeasonCalendarWeeklyTransitionIsIdempotentAndUpdatesFinances()
        {
            var save = CreateTestCareer(slot: 1, clubIndex: 0, budget: 10000000);
            var startBudget = save.transferBudget;

            var firstRun = SeasonCalendarSystem.ProcessWeekTransition(save, 1, 2, 0, true);
            Assert.That(firstRun, Is.True);
            var afterFirstBudget = save.transferBudget;
            var wagesAfterFirst = save.totalWagesPaid;
            var revAfterFirst = save.totalMatchRevenue;
            Assert.That(wagesAfterFirst, Is.GreaterThan(0));
            Assert.That(revAfterFirst, Is.GreaterThan(0));

            // Repeating same week must be ignored.
            var duplicateRun = SeasonCalendarSystem.ProcessWeekTransition(save, 1, 2, 0, true);
            Assert.That(duplicateRun, Is.False);
            Assert.That(save.transferBudget, Is.EqualTo(afterFirstBudget));
            Assert.That(save.totalWagesPaid, Is.EqualTo(wagesAfterFirst));
            Assert.That(save.totalMatchRevenue, Is.EqualTo(revAfterFirst));
            Assert.That(startBudget, Is.Not.EqualTo(afterFirstBudget));
        }
    }
}
