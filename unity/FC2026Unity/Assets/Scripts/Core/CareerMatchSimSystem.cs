using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;

namespace FC2026.Core
{
    public sealed class MatchSimPlayerState
    {
        public WorldPlayer Player;
        public bool IsStarter;
        public bool OnPitch;
        public bool SubbedOut;
        public bool SentOff;
        public bool Injured;
        public string InjuryName = string.Empty;
        public int InjuryWeeks;
        public int MinutesPlayed;
        public int Goals;
        public int Assists;
        public int YellowCards;
        public bool RedCard;
        public float Stamina = 100f;
        public float Rating = 6.5f;
    }

    public sealed class MatchSimEvent
    {
        public int Minute;
        public string Kind = "Info"; // Goal, Save, Chance, Card, Injury, Sub, Whistle
        public bool IsUserTeam;
        public string Text = string.Empty;
    }

    /// <summary>
    /// Administrative 2D minute-by-minute match simulator independent from 3D gameplay.
    /// Supports 0.25x..8x speed multipliers, pause/resume, live tactical switches,
    /// up to 5 live substitutions, cards, injuries, match stats, and player ratings.
    /// </summary>
    public sealed class CareerAdminMatchSession
    {
        public const int MaxSubstitutions = 5;
        public static readonly float[] SpeedOptions = { 0.25f, 1f, 2f, 4f, 8f };

        public string UserClubId { get; }
        public string OpponentClubId { get; }
        public string UserClubName { get; }
        public string OpponentClubName { get; }
        public string CompetitionName { get; }
        public bool UserIsHome { get; }

        public int CurrentMinute { get; private set; }
        public bool IsPaused { get; set; }
        public bool IsFinished { get; private set; }
        public bool Committed { get; private set; }
        public float SpeedMultiplier { get; set; } = 1f;

        public string UserFormation { get; private set; }
        public string UserTactic { get; private set; }

        public int UserGoals { get; private set; }
        public int OpponentGoals { get; private set; }
        public int UserShots { get; private set; }
        public int OpponentShots { get; private set; }
        public int UserShotsOnTarget { get; private set; }
        public int OpponentShotsOnTarget { get; private set; }
        public int UserDangerousAttacks { get; private set; }
        public int OpponentDangerousAttacks { get; private set; }
        public int UserPossessionTicks { get; private set; } = 1;
        public int OpponentPossessionTicks { get; private set; } = 1;
        public int SubstitutionsUsed { get; private set; }

        public List<MatchSimPlayerState> UserPlayers { get; } = new();
        public List<MatchSimPlayerState> OpponentPlayers { get; } = new();
        public List<MatchSimEvent> Events { get; } = new();

        private readonly int userBaseStrength;
        private readonly int opponentBaseStrength;
        private readonly uint matchSeed;
        private float accumulator;

        public int UserPossessionPercent
        {
            get
            {
                var total = UserPossessionTicks + OpponentPossessionTicks;
                return total <= 0 ? 50 : (int)Math.Round(UserPossessionTicks * 100.0 / total);
            }
        }

        private CareerAdminMatchSession(
            CareerSaveData save,
            CareerNextFixture next,
            WorldClub userClub,
            WorldClub oppClub)
        {
            UserClubId = userClub.Id;
            OpponentClubId = oppClub.Id;
            UserClubName = userClub.Name;
            OpponentClubName = oppClub.Name;
            UserIsHome = next.UserIsHome;
            CompetitionName = next.Kind == CareerFixtureKind.Cup
                ? CareerCupSystem.CompetitionName(save)
                : CareerLeagueSystem.GetLeagueName(save);

            UserFormation = CareerFormationSystem.NormalizeFormation(save.formationId);
            UserTactic = CareerFormationSystem.NormalizeTacticalStyle(save.tacticalStyle);

            userBaseStrength = CareerLeagueSystem.ComputeClubEffectiveStrength(save, UserClubId);
            opponentBaseStrength = CareerLeagueSystem.ComputeClubEffectiveStrength(save, OpponentClubId);
            matchSeed = unchecked((uint)(save.worldSeed * 48611 ^ save.season * 19381 ^ save.matchweek * 7919 ^ (int)WorldHash.Combine(OpponentClubId)));

            BuildMatchSquad(save, UserClubId, UserPlayers, true);
            BuildMatchSquad(save, OpponentClubId, OpponentPlayers, false);

            Events.Add(new MatchSimEvent
            {
                Minute = 0,
                Kind = "Whistle",
                IsUserTeam = true,
                Text = $"Kick-off! {UserClubName} vs {OpponentClubName} ({CompetitionName})."
            });
        }

        public static CareerAdminMatchSession Create(CareerSaveData save)
        {
            if (save == null)
                return null;

            var next = CareerLeagueSystem.GetNextFixture(save);
            if (!next.IsValid)
                return null;

            var userClub = CareerLeagueSystem.GetManagedClub(save);
            var oppClub = WorldDatabase.GetClub(next.OpponentClubId);
            if (userClub == null || oppClub == null)
                return null;

            return new CareerAdminMatchSession(save, next, userClub, oppClub);
        }

        public void SetUserTactics(string formation, string tactic)
        {
            if (IsFinished)
                return;

            var normForm = CareerFormationSystem.NormalizeFormation(formation);
            var normTac = CareerFormationSystem.NormalizeTacticalStyle(tactic);
            if (normForm == UserFormation && normTac == UserTactic)
                return;

            UserFormation = normForm;
            UserTactic = normTac;
            Events.Insert(0, new MatchSimEvent
            {
                Minute = CurrentMinute,
                Kind = "Sub",
                IsUserTeam = true,
                Text = $"{CurrentMinute:00}' Tactical shift: {UserFormation} ({UserTactic})."
            });
        }

        public bool MakeSubstitution(string outPlayerId, string inPlayerId, out string message)
        {
            message = string.Empty;
            if (IsFinished)
            {
                message = "Match already finished.";
                return false;
            }
            if (SubstitutionsUsed >= MaxSubstitutions)
            {
                message = $"All {MaxSubstitutions} substitutions used.";
                return false;
            }

            var outState = UserPlayers.FirstOrDefault(p => p.Player.Id == outPlayerId && p.OnPitch && !p.SentOff);
            var inState = UserPlayers.FirstOrDefault(p => p.Player.Id == inPlayerId && !p.OnPitch && !p.SubbedOut && !p.SentOff && !p.Injured);
            if (outState == null || inState == null)
            {
                message = "Select an active pitch player and an available substitute.";
                return false;
            }

            outState.OnPitch = false;
            outState.SubbedOut = true;
            inState.OnPitch = true;
            SubstitutionsUsed++;

            message = $"Sub ({SubstitutionsUsed}/{MaxSubstitutions}): {inState.Player.Name} replaces {outState.Player.Name}.";
            Events.Insert(0, new MatchSimEvent
            {
                Minute = CurrentMinute,
                Kind = "Sub",
                IsUserTeam = true,
                Text = $"{CurrentMinute:00}' {message}"
            });
            return true;
        }

        public void Update(float deltaTime)
        {
            if (IsPaused || IsFinished)
                return;

            // 1x = ~2.0 minutes per real second (~45s full match), 8x = ~16 minutes/sec (~5.5s).
            accumulator += deltaTime * 2.0f * SpeedMultiplier;
            while (accumulator >= 1f && !IsFinished)
            {
                accumulator -= 1f;
                StepMinute();
            }
        }

        public void SkipToFullTime()
        {
            while (!IsFinished)
                StepMinute();
        }

        public void StepMinute()
        {
            if (IsFinished)
                return;

            CurrentMinute++;
            var rng = new DeterministicRandom(unchecked(matchSeed ^ (uint)CurrentMinute * 2654435761u));

            // Track minutes and stamina burn for pitch players.
            var staminaDrain = UserTactic == "Attacking" ? 0.58f : UserTactic == "Defensive" ? 0.42f : 0.48f;
            foreach (var p in UserPlayers)
            {
                if (!p.OnPitch || p.SentOff)
                    continue;
                p.MinutesPlayed++;
                p.Stamina = Math.Max(22f, p.Stamina - staminaDrain);
            }
            foreach (var p in OpponentPlayers)
            {
                if (!p.OnPitch || p.SentOff)
                    continue;
                p.MinutesPlayed++;
                p.Stamina = Math.Max(22f, p.Stamina - 0.48f);
            }

            var userEffective = LiveTeamStrength(UserPlayers, userBaseStrength, UserTactic, UserIsHome);
            var oppEffective = LiveTeamStrength(OpponentPlayers, opponentBaseStrength, "Balanced", !UserIsHome);
            var diff = userEffective - oppEffective;

            var userPossChance = Clamp01(0.50f + diff * 0.012f + (UserTactic == "Attacking" ? 0.03f : UserTactic == "Defensive" ? -0.04f : 0f));
            var userHasBall = rng.Value01 < userPossChance;
            if (userHasBall) UserPossessionTicks++;
            else OpponentPossessionTicks++;

            // Attacking chance generation (~22% chance per minute of meaningful action).
            var tempoBoost = UserTactic == "Attacking" ? 0.03f : UserTactic == "Defensive" ? -0.02f : 0f;
            if (rng.Value01 < 0.22f + tempoBoost)
            {
                ResolveAttack(userHasBall, diff, rng);
            }

            // Discipline check (~2.2% per minute).
            if (rng.Value01 < 0.022f)
            {
                ResolveCard(rng.Value01 < 0.5f, rng);
            }

            // Minor injury check (~0.55% per minute).
            if (rng.Value01 < 0.0055f)
            {
                ResolveInjury(rng.Value01 < 0.5f, rng);
            }

            if (CurrentMinute == 45)
            {
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = 45,
                    Kind = "Whistle",
                    IsUserTeam = true,
                    Text = $"45' Half-Time: {UserClubName} {UserGoals} - {OpponentGoals} {OpponentClubName}"
                });
            }
            else if (CurrentMinute >= 90)
            {
                IsFinished = true;
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = 90,
                    Kind = "Whistle",
                    IsUserTeam = true,
                    Text = $"90' Full-Time! {UserClubName} {UserGoals} - {OpponentGoals} {OpponentClubName}"
                });
            }
        }

        public bool CommitToCareer(CareerSaveData save)
        {
            if (save == null || !IsFinished || Committed)
                return false;

            Committed = true;
            var teamWon = UserGoals > OpponentGoals;
            var teamDrew = UserGoals == OpponentGoals;

            // Decrement existing suspensions for any user player who sat out this match.
            var squad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            foreach (var p in squad)
            {
                var st = PlayerProgressionSystem.TryGetState(save, p.Id);
                if (st != null && st.suspensionMatchesRemaining > 0)
                    st.suspensionMatchesRemaining = Math.Max(0, st.suspensionMatchesRemaining - 1);
            }

            foreach (var mp in UserPlayers)
            {
                if (mp.MinutesPlayed <= 0)
                    continue;

                var baseTemplate = WorldDatabase.GetPlayer(mp.Player.Id) ?? mp.Player;
                var finalRating = mp.Rating + (teamWon ? 0.3f : teamDrew ? 0.0f : -0.25f);
                PlayerProgressionSystem.RecordMatchAppearance(
                    save,
                    baseTemplate,
                    mp.MinutesPlayed,
                    mp.Goals,
                    mp.Assists,
                    finalRating,
                    mp.YellowCards,
                    mp.RedCard,
                    teamWon,
                    teamDrew,
                    mp.InjuryName,
                    mp.InjuryWeeks);
            }

            save.formationId = UserFormation;
            save.tacticalStyle = UserTactic;
            return CareerLeagueSystem.CompleteNextFixture(save, UserGoals, OpponentGoals, true);
        }

        private void ResolveAttack(bool userAttacking, float diff, DeterministicRandom rng)
        {
            var attackers = userAttacking ? UserPlayers : OpponentPlayers;
            var defenders = userAttacking ? OpponentPlayers : UserPlayers;

            if (userAttacking) UserDangerousAttacks++;
            else OpponentDangerousAttacks++;

            var shooter = PickAttacker(attackers, rng);
            var assister = PickAssister(attackers, shooter, rng);
            var keeper = defenders.FirstOrDefault(p => p.OnPitch && p.Player.Position == PlayerPosition.Goalkeeper);

            if (shooter == null)
                return;

            var shotChance = Clamp01(0.55f + (userAttacking ? diff : -diff) * 0.008f, 0.25f, 0.85f);
            if (rng.Value01 >= shotChance)
                return;

            if (userAttacking) UserShots++;
            else OpponentShots++;

            var accuracy = Clamp01(0.42f + (shooter.Player.Shooting - 65) * 0.006f, 0.25f, 0.78f);
            if (rng.Value01 >= accuracy)
            {
                shooter.Rating = ClampRating(shooter.Rating + 0.05f);
                return;
            }

            if (userAttacking) UserShotsOnTarget++;
            else OpponentShotsOnTarget++;

            var keeperSkill = keeper != null ? keeper.Player.Overall : 64;
            var goalChance = Clamp01(0.28f + (shooter.Player.Shooting - keeperSkill) * 0.007f + (userAttacking && UserTactic == "Attacking" ? 0.04f : 0f), 0.14f, 0.54f);

            if (rng.Value01 < goalChance)
            {
                if (userAttacking) UserGoals++;
                else OpponentGoals++;

                shooter.Goals++;
                shooter.Rating = ClampRating(shooter.Rating + 1.1f);
                if (assister != null)
                {
                    assister.Assists++;
                    assister.Rating = ClampRating(assister.Rating + 0.65f);
                }
                if (keeper != null)
                    keeper.Rating = ClampRating(keeper.Rating - 0.25f);

                var teamName = userAttacking ? UserClubName : OpponentClubName;
                var assistText = assister != null ? $" (Assist: {assister.Player.Name})" : string.Empty;
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = CurrentMinute,
                    Kind = "Goal",
                    IsUserTeam = userAttacking,
                    Text = $"{CurrentMinute:00}' GOAL! {teamName} - {shooter.Player.Name}{assistText}"
                });
            }
            else
            {
                if (keeper != null)
                    keeper.Rating = ClampRating(keeper.Rating + 0.35f);
                shooter.Rating = ClampRating(shooter.Rating + 0.15f);
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = CurrentMinute,
                    Kind = "Save",
                    IsUserTeam = !userAttacking,
                    Text = $"{CurrentMinute:00}' Big save denies {shooter.Player.Name}!"
                });
            }
        }

        private void ResolveCard(bool userTeam, DeterministicRandom rng)
        {
            var pool = (userTeam ? UserPlayers : OpponentPlayers)
                .Where(p => p.OnPitch && !p.SentOff && p.Player.Position != PlayerPosition.Goalkeeper)
                .ToArray();
            if (pool.Length == 0)
                return;

            var target = pool[rng.Range(0, pool.Length)];
            var straightRed = rng.Value01 < 0.06f;
            if (straightRed || target.YellowCards >= 1)
            {
                target.RedCard = true;
                target.SentOff = true;
                target.OnPitch = false;
                target.Rating = ClampRating(target.Rating - 1.3f);
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = CurrentMinute,
                    Kind = "Card",
                    IsUserTeam = userTeam,
                    Text = $"{CurrentMinute:00}' RED CARD! {target.Player.Name} sent off!"
                });
            }
            else
            {
                target.YellowCards++;
                target.Rating = ClampRating(target.Rating - 0.2f);
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = CurrentMinute,
                    Kind = "Card",
                    IsUserTeam = userTeam,
                    Text = $"{CurrentMinute:00}' Yellow card for {target.Player.Name}."
                });
            }
        }

        private void ResolveInjury(bool userTeam, DeterministicRandom rng)
        {
            var pool = (userTeam ? UserPlayers : OpponentPlayers)
                .Where(p => p.OnPitch && !p.SentOff && !p.Injured)
                .ToArray();
            if (pool.Length == 0)
                return;

            var target = pool[rng.Range(0, pool.Length)];
            var injuries = new[] { "Hamstring Strain", "Ankle Knock", "Calf Tightness" };
            target.Injured = true;
            target.InjuryWeeks = 1 + rng.Range(0, 3);
            target.InjuryName = injuries[rng.Range(0, injuries.Length)];
            target.OnPitch = false;
            target.SubbedOut = true;

            Events.Insert(0, new MatchSimEvent
            {
                Minute = CurrentMinute,
                Kind = "Injury",
                IsUserTeam = userTeam,
                Text = $"{CurrentMinute:00}' Injury: {target.Player.Name} ({target.InjuryName}, {target.InjuryWeeks}w)."
            });

            // Auto-replace if bench has an available sub.
            var bench = (userTeam ? UserPlayers : OpponentPlayers)
                .FirstOrDefault(p => !p.OnPitch && !p.SubbedOut && !p.SentOff && !p.Injured);
            if (bench != null && (!userTeam || SubstitutionsUsed < MaxSubstitutions))
            {
                bench.OnPitch = true;
                if (userTeam) SubstitutionsUsed++;
                Events.Insert(0, new MatchSimEvent
                {
                    Minute = CurrentMinute,
                    Kind = "Sub",
                    IsUserTeam = userTeam,
                    Text = $"{CurrentMinute:00}' {bench.Player.Name} comes on for injured {target.Player.Name}."
                });
            }
        }

        private static void BuildMatchSquad(CareerSaveData save, string clubId, List<MatchSimPlayerState> output, bool isUserClub)
        {
            var squad = CareerTransferSystem.GetSquad(save, clubId);
            var available = squad
                .Where(p => p != null && (!isUserClub || PlayerProgressionSystem.IsAvailableForSelection(save, p.Id)))
                .ToArray();

            if (available.Length < 11)
                available = squad;

            var keepers = available.Where(p => p.Position == PlayerPosition.Goalkeeper).OrderByDescending(p => p.Overall).ToList();
            var outfield = available.Where(p => p.Position != PlayerPosition.Goalkeeper).OrderByDescending(p => p.Overall).ToList();

            var starters = new HashSet<string>(StringComparer.Ordinal);
            if (keepers.Count > 0)
            {
                starters.Add(keepers[0].Id);
                output.Add(CreateEntry(save, keepers[0], true));
            }

            foreach (var p in outfield)
            {
                if (starters.Count >= 11)
                    break;
                if (starters.Add(p.Id))
                    output.Add(CreateEntry(save, p, true));
            }

            foreach (var p in available)
            {
                if (starters.Contains(p.Id))
                    continue;
                output.Add(CreateEntry(save, p, false));
                if (output.Count >= 18)
                    break;
            }
        }

        private static MatchSimPlayerState CreateEntry(CareerSaveData save, WorldPlayer p, bool starter)
        {
            var state = PlayerProgressionSystem.TryGetState(save, p.Id);
            return new MatchSimPlayerState
            {
                Player = p,
                IsStarter = starter,
                OnPitch = starter,
                Stamina = state != null ? Math.Max(45f, state.fitness) : 92f,
                Rating = 6.5f
            };
        }

        private static float LiveTeamStrength(List<MatchSimPlayerState> players, int baseStrength, string tactic, bool isHome)
        {
            var onPitch = players.Where(p => p.OnPitch && !p.SentOff).ToArray();
            var sentOffCount = players.Count(p => p.SentOff);
            var avgStamina = onPitch.Length > 0 ? onPitch.Average(p => p.Stamina) : 75f;

            var tacticalMod = tactic == "Attacking" ? 1.5f : tactic == "Defensive" ? -0.5f : 0.4f;
            var homeMod = isHome ? 2.2f : 0f;
            var staminaMod = (avgStamina - 75f) * 0.08f;
            var redPenalty = sentOffCount * 5.5f;

            return baseStrength + tacticalMod + homeMod + staminaMod - redPenalty;
        }

        private static MatchSimPlayerState PickAttacker(List<MatchSimPlayerState> players, DeterministicRandom rng)
        {
            var candidates = players.Where(p => p.OnPitch && !p.SentOff && p.Player.Position != PlayerPosition.Goalkeeper).ToArray();
            if (candidates.Length == 0)
                return null;

            var forwards = candidates.Where(p => p.Player.Position == PlayerPosition.Forward).ToArray();
            var mids = candidates.Where(p => p.Player.Position == PlayerPosition.Midfielder).ToArray();

            var roll = rng.Value01;
            if (forwards.Length > 0 && roll < 0.62f)
                return forwards[rng.Range(0, forwards.Length)];
            if (mids.Length > 0 && roll < 0.90f)
                return mids[rng.Range(0, mids.Length)];
            return candidates[rng.Range(0, candidates.Length)];
        }

        private static MatchSimPlayerState PickAssister(List<MatchSimPlayerState> players, MatchSimPlayerState shooter, DeterministicRandom rng)
        {
            if (shooter == null || rng.Value01 > 0.72f)
                return null;
            var candidates = players
                .Where(p => p.OnPitch && !p.SentOff && p.Player.Id != shooter.Player.Id && p.Player.Position != PlayerPosition.Goalkeeper)
                .ToArray();
            return candidates.Length == 0 ? null : candidates[rng.Range(0, candidates.Length)];
        }

        private static float Clamp01(float value, float min = 0f, float max = 1f) => value < min ? min : value > max ? max : value;
        private static float ClampRating(float value) => value < 4.5f ? 4.5f : value > 10.0f ? 10.0f : value;
    }
}
