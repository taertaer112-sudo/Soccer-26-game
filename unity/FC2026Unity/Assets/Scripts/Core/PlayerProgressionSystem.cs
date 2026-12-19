using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;

namespace FC2026.Core
{
    /// <summary>
    /// Deterministic progression, form, morale, fitness, fatigue, injury, and
    /// suspension tracking for players in Football Manager Life. Overrides are
    /// applied on top of deterministic WorldDatabase templates so all modules
    /// (Squad UI, 3D match, Admin match sim, Transfers, WorldSimulation) share
    /// the exact same live player state.
    /// </summary>
    public static class PlayerProgressionSystem
    {
        public const int MaxStoredPlayerStates = 512;

        private static readonly string[] MinorInjuries =
        {
            "Hamstring Tightness", "Ankle Sprain", "Calf Strain", "Groin Pull", "Knee Bruise"
        };

        public static int ComputePotential(WorldPlayer player)
        {
            if (player == null)
                return 70;

            var age = Math.Max(16, player.Age);
            var roll = WorldHash.Index(player.Id + "|potential", 18);
            int headroom;
            if (age <= 20)
                headroom = 6 + roll % 13;
            else if (age <= 23)
                headroom = 4 + roll % 9;
            else if (age <= 26)
                headroom = 2 + roll % 5;
            else if (age <= 29)
                headroom = roll % 3;
            else
                headroom = 0;

            return Clamp(player.Overall + headroom, player.Overall, 96);
        }

        public static PlayerCareerState TryGetState(CareerSaveData save, string playerId)
        {
            if (save?.playerStates == null || string.IsNullOrEmpty(playerId))
                return null;

            for (var i = 0; i < save.playerStates.Length; i++)
            {
                var state = save.playerStates[i];
                if (state != null && state.playerId == playerId)
                    return state;
            }
            return null;
        }

        public static PlayerCareerState GetOrCreateState(CareerSaveData save, WorldPlayer basePlayer)
        {
            if (save == null || basePlayer == null || string.IsNullOrEmpty(basePlayer.Id))
                return null;

            var existing = TryGetState(save, basePlayer.Id);
            if (existing != null)
            {
                if (existing.age <= 0)
                    existing.age = basePlayer.Age;
                if (existing.potential < basePlayer.Overall)
                    existing.potential = ComputePotential(basePlayer);
                return existing;
            }

            var created = new PlayerCareerState
            {
                playerId = basePlayer.Id,
                age = basePlayer.Age,
                level = 1,
                xp = 0,
                potential = ComputePotential(basePlayer),
                form = 65,
                morale = 70,
                fitness = 92,
                fatigue = 8
            };

            var current = save.playerStates ?? Array.Empty<PlayerCareerState>();
            if (current.Length >= MaxStoredPlayerStates)
                return created;

            var next = new PlayerCareerState[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[current.Length] = created;
            save.playerStates = next;
            return created;
        }

        public static void EnsureManagedSquadStates(CareerSaveData save)
        {
            if (save == null || string.IsNullOrEmpty(save.managedClubId))
                return;

            var origin = WorldDatabase.GetSquad(save.managedClubId);
            foreach (var p in origin)
            {
                if (p != null && CareerTransferSystem.ClubOf(save, p.Id) == save.managedClubId)
                    GetOrCreateState(save, p);
            }

            if (save.playerMoves != null)
            {
                foreach (var move in save.playerMoves)
                {
                    if (move == null || move.clubId != save.managedClubId || string.IsNullOrEmpty(move.playerId))
                        continue;
                    var p = WorldDatabase.GetPlayer(move.playerId);
                    if (p != null)
                        GetOrCreateState(save, p);
                }
            }
        }

        public static void ApplyToPlayer(CareerSaveData save, WorldPlayer target)
        {
            if (save == null || target == null)
                return;

            var state = TryGetState(save, target.Id);
            if (state == null)
                return;

            if (state.age > 0)
                target.Age = state.age;

            target.Pace = Clamp(target.Pace + state.deltaPace, 35, 99);
            target.Shooting = Clamp(target.Shooting + state.deltaShooting, 35, 99);
            target.Passing = Clamp(target.Passing + state.deltaPassing, 35, 99);
            target.Defending = Clamp(target.Defending + state.deltaDefending, 35, 99);
            target.Physical = Clamp(target.Physical + state.deltaPhysical, 35, 99);
            target.Dribbling = Clamp(target.Dribbling + state.deltaDribbling, 35, 99);
            target.Agility = Clamp(target.Agility + state.deltaAgility, 35, 99);
            target.Balance = Clamp(target.Balance + state.deltaBalance, 35, 99);
            target.Overall = ComputeOverallFromAttributes(target);
        }

        public static int ComputeOverallFromAttributes(WorldPlayer player)
        {
            if (player == null)
                return 60;

            float score = player.Position switch
            {
                PlayerPosition.Goalkeeper =>
                    player.Defending * 0.40f + player.Agility * 0.25f + player.Physical * 0.20f + player.Passing * 0.15f,
                PlayerPosition.Defender =>
                    player.Defending * 0.42f + player.Physical * 0.24f + player.Pace * 0.18f + player.Passing * 0.16f,
                PlayerPosition.Midfielder =>
                    player.Passing * 0.34f + player.Dribbling * 0.24f + player.Pace * 0.16f + player.Shooting * 0.14f + player.Defending * 0.12f,
                _ =>
                    player.Shooting * 0.36f + player.Pace * 0.24f + player.Dribbling * 0.22f + player.Physical * 0.10f + player.Passing * 0.08f
            };

            return Clamp((int)Math.Round(score), 40, 99);
        }

        public static int XpForNextLevel(int level)
        {
            return 100 + Math.Max(1, level) * 45;
        }

        public static bool IsInjured(CareerSaveData save, string playerId)
        {
            var state = TryGetState(save, playerId);
            return state != null && state.injuryWeeksRemaining > 0;
        }

        public static bool IsSuspended(CareerSaveData save, string playerId)
        {
            var state = TryGetState(save, playerId);
            return state != null && state.suspensionMatchesRemaining > 0;
        }

        public static bool IsAvailableForSelection(CareerSaveData save, string playerId)
        {
            return !IsInjured(save, playerId) && !IsSuspended(save, playerId);
        }

        public static int AddXp(CareerSaveData save, WorldPlayer basePlayer, int xpAmount, string focusBias = "Balanced")
        {
            if (save == null || basePlayer == null || xpAmount <= 0)
                return 0;

            var state = GetOrCreateState(save, basePlayer);
            if (state == null)
                return 0;

            // Age curve affects XP speed: young prospects learn faster, veterans slower.
            var age = state.age > 0 ? state.age : basePlayer.Age;
            var multiplier = age <= 21 ? 1.25f : age <= 25 ? 1.05f : age <= 29 ? 0.90f : 0.65f;
            var gained = Math.Max(1, (int)Math.Round(xpAmount * multiplier));
            state.xp += gained;

            var levelsGained = 0;
            while (state.xp >= XpForNextLevel(state.level))
            {
                state.xp -= XpForNextLevel(state.level);
                state.level++;
                levelsGained++;
                ApplyLevelUpGrowth(basePlayer, state, focusBias);
            }

            return levelsGained;
        }

        private static void ApplyLevelUpGrowth(WorldPlayer basePlayer, PlayerCareerState state, string focusBias)
        {
            var projected = CloneAndApply(basePlayer, state);
            if (projected.Overall >= state.potential)
                return;

            var age = state.age > 0 ? state.age : basePlayer.Age;
            if (age >= 32 && WorldHash.Index(basePlayer.Id + "|vet|" + state.level, 100) >= 35)
                return;

            switch (focusBias)
            {
                case "Physical":
                    state.deltaPace = ClampDelta(state.deltaPace + 1);
                    state.deltaPhysical = ClampDelta(state.deltaPhysical + 2);
                    break;
                case "Technical":
                    state.deltaDribbling = ClampDelta(state.deltaDribbling + 2);
                    state.deltaPassing = ClampDelta(state.deltaPassing + 1);
                    break;
                case "Tactical":
                    state.deltaPassing = ClampDelta(state.deltaPassing + 2);
                    state.deltaBalance = ClampDelta(state.deltaBalance + 1);
                    break;
                case "Defensive":
                    state.deltaDefending = ClampDelta(state.deltaDefending + 2);
                    state.deltaPhysical = ClampDelta(state.deltaPhysical + 1);
                    break;
                case "Attacking":
                    state.deltaShooting = ClampDelta(state.deltaShooting + 2);
                    state.deltaDribbling = ClampDelta(state.deltaDribbling + 1);
                    break;
                case "Goalkeeper":
                    state.deltaDefending = ClampDelta(state.deltaDefending + 2);
                    state.deltaAgility = ClampDelta(state.deltaAgility + 2);
                    break;
                default:
                    ApplyPositionGrowth(basePlayer.Position, state);
                    break;
            }
        }

        private static void ApplyPositionGrowth(PlayerPosition position, PlayerCareerState state)
        {
            switch (position)
            {
                case PlayerPosition.Goalkeeper:
                    state.deltaDefending = ClampDelta(state.deltaDefending + 1);
                    state.deltaAgility = ClampDelta(state.deltaAgility + 1);
                    state.deltaPhysical = ClampDelta(state.deltaPhysical + 1);
                    break;
                case PlayerPosition.Defender:
                    state.deltaDefending = ClampDelta(state.deltaDefending + 2);
                    state.deltaPhysical = ClampDelta(state.deltaPhysical + 1);
                    state.deltaPassing = ClampDelta(state.deltaPassing + 1);
                    break;
                case PlayerPosition.Midfielder:
                    state.deltaPassing = ClampDelta(state.deltaPassing + 2);
                    state.deltaDribbling = ClampDelta(state.deltaDribbling + 1);
                    state.deltaAgility = ClampDelta(state.deltaAgility + 1);
                    break;
                default:
                    state.deltaShooting = ClampDelta(state.deltaShooting + 2);
                    state.deltaPace = ClampDelta(state.deltaPace + 1);
                    state.deltaDribbling = ClampDelta(state.deltaDribbling + 1);
                    break;
            }
        }

        public static void RecordMatchAppearance(
            CareerSaveData save,
            WorldPlayer basePlayer,
            int minutesPlayed,
            int goals,
            int assists,
            float matchRating,
            int yellowCards,
            bool redCard,
            bool teamWon,
            bool teamDrew,
            string injuryName,
            int injuryWeeks)
        {
            if (save == null || basePlayer == null)
                return;

            var state = GetOrCreateState(save, basePlayer);
            if (state == null)
                return;

            // Consume active suspension if player sat out (0 minutes), otherwise record appearance.
            if (minutesPlayed <= 0)
                return;

            state.matchesPlayed++;
            state.goals += Math.Max(0, goals);
            state.assists += Math.Max(0, assists);

            var clampedRating = Math.Max(4.5f, Math.Min(10.0f, matchRating));
            var ratingTimes10 = (int)Math.Round(clampedRating * 10f);
            state.lastMatchRatingTimes10 = ratingTimes10;
            state.ratingSumTimes10 += ratingTimes10;

            var targetForm = Clamp(ratingTimes10, 35, 98);
            state.form = Clamp((int)Math.Round(state.form * 0.65f + targetForm * 0.35f), 25, 99);

            var moraleDelta = teamWon ? 4 : teamDrew ? 1 : -3;
            if (clampedRating >= 7.6f) moraleDelta += 3;
            else if (clampedRating < 5.8f) moraleDelta -= 3;
            if (redCard) moraleDelta -= 6;
            state.morale = Clamp(state.morale + moraleDelta, 20, 99);

            var load = Math.Max(4, (int)Math.Round(minutesPlayed / 4.2f));
            state.fatigue = Clamp(state.fatigue + load, 0, 100);
            state.fitness = Clamp(state.fitness - Math.Max(3, load - 3), 25, 100);

            if (yellowCards > 0)
            {
                state.yellowCards += yellowCards;
                if (state.yellowCards >= 5)
                {
                    state.yellowCards -= 5;
                    state.suspensionMatchesRemaining = Math.Max(state.suspensionMatchesRemaining, 1);
                }
            }

            if (redCard)
                state.suspensionMatchesRemaining = Math.Max(state.suspensionMatchesRemaining, 1);

            if (injuryWeeks > 0)
            {
                state.injuryWeeksRemaining = Math.Max(state.injuryWeeksRemaining, injuryWeeks);
                state.injuryName = string.IsNullOrEmpty(injuryName)
                    ? MinorInjuries[WorldHash.Index(basePlayer.Id + "|" + save.matchweek, MinorInjuries.Length)]
                    : injuryName;
            }

            var xpGain = 14 + minutesPlayed / 3 + goals * 18 + assists * 12 + (clampedRating >= 7.5f ? 15 : 0);
            AddXp(save, basePlayer, xpGain);
        }

        public static void ApplyDefault3DMatchEffects(CareerSaveData save, int userGoals, int opponentGoals)
        {
            if (save == null)
                return;

            EnsureManagedSquadStates(save);
            var squad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            var teamWon = userGoals > opponentGoals;
            var teamDrew = userGoals == opponentGoals;
            var baseRating = teamWon ? 7.1f : teamDrew ? 6.6f : 6.1f;

            // Decrement any active suspensions for players who sat out this match before applying new load.
            for (var i = 0; i < squad.Length; i++)
            {
                var st = TryGetState(save, squad[i].Id);
                if (st != null && st.suspensionMatchesRemaining > 0)
                    st.suspensionMatchesRemaining = Math.Max(0, st.suspensionMatchesRemaining - 1);
            }

            var playedCount = 0;
            for (var i = 0; i < squad.Length && playedCount < 11; i++)
            {
                var p = squad[i];
                if (!IsAvailableForSelection(save, p.Id))
                    continue;

                var baseTemplate = WorldDatabase.GetPlayer(p.Id) ?? p;
                var variance = (WorldHash.Index(p.Id + "|3d|" + save.season + "|" + save.matchweek, 14) - 6) * 0.1f;
                RecordMatchAppearance(
                    save,
                    baseTemplate,
                    90,
                    playedCount == 9 && userGoals > 0 ? 1 : 0,
                    playedCount == 7 && userGoals > 1 ? 1 : 0,
                    baseRating + variance,
                    0,
                    false,
                    teamWon,
                    teamDrew,
                    string.Empty,
                    0);
                playedCount++;
            }
        }

        public static void TickWeeklyRecovery(CareerSaveData save)
        {
            if (save?.playerStates == null)
                return;

            foreach (var state in save.playerStates)
            {
                if (state == null)
                    continue;

                if (state.injuryWeeksRemaining > 0)
                {
                    state.injuryWeeksRemaining--;
                    if (state.injuryWeeksRemaining <= 0)
                    {
                        state.injuryWeeksRemaining = 0;
                        state.injuryName = string.Empty;
                        state.fitness = Clamp(state.fitness + 15, 65, 92);
                        state.fatigue = Clamp(state.fatigue - 20, 0, 100);
                    }
                }

                state.fatigue = Clamp(state.fatigue - 18, 0, 100);
                state.fitness = Clamp(state.fitness + 12, 35, 100);

                if (state.morale < 68)
                    state.morale++;
                else if (state.morale > 84)
                    state.morale--;
            }

            CareerTransferSystem.Invalidate();
        }

        public static void ProcessSeasonRollover(CareerSaveData save)
        {
            if (save == null)
                return;

            EnsureManagedSquadStates(save);
            if (save.playerStates == null)
                return;

            foreach (var state in save.playerStates)
            {
                if (state == null)
                    continue;

                var basePlayer = WorldDatabase.GetPlayer(state.playerId);
                if (state.age <= 0 && basePlayer != null)
                    state.age = basePlayer.Age;

                state.age++;
                state.yellowCards = 0;
                state.suspensionMatchesRemaining = 0;
                state.fatigue = 5;
                state.fitness = 95;
                state.matchesPlayed = 0;
                state.goals = 0;
                state.assists = 0;
                state.ratingSumTimes10 = 0;

                if (state.age <= 22 && basePlayer != null)
                {
                    AddXp(save, basePlayer, 90);
                }
                else if (state.age >= 31)
                {
                    state.deltaPace = ClampDelta(state.deltaPace - 1);
                    if (state.age >= 33)
                        state.deltaPhysical = ClampDelta(state.deltaPhysical - 1);
                }
            }

            CareerTransferSystem.Invalidate();
        }

        public static void Normalize(CareerSaveData save)
        {
            if (save == null)
                return;

            if (save.playerStates == null)
            {
                save.playerStates = Array.Empty<PlayerCareerState>();
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var cleaned = new List<PlayerCareerState>(Math.Min(save.playerStates.Length, MaxStoredPlayerStates));
            foreach (var state in save.playerStates)
            {
                if (state == null || string.IsNullOrEmpty(state.playerId) || !seen.Add(state.playerId))
                    continue;
                if (WorldDatabase.GetPlayer(state.playerId) == null)
                    continue;

                state.level = Math.Max(1, state.level);
                state.xp = Math.Max(0, state.xp);
                state.potential = Clamp(state.potential, 45, 98);
                state.form = Clamp(state.form, 15, 99);
                state.morale = Clamp(state.morale, 15, 99);
                state.fitness = Clamp(state.fitness, 15, 100);
                state.fatigue = Clamp(state.fatigue, 0, 100);
                state.injuryWeeksRemaining = Math.Max(0, state.injuryWeeksRemaining);
                state.injuryName ??= string.Empty;
                if (state.injuryWeeksRemaining == 0)
                    state.injuryName = string.Empty;
                state.yellowCards = Math.Max(0, state.yellowCards);
                state.suspensionMatchesRemaining = Math.Max(0, state.suspensionMatchesRemaining);
                state.deltaPace = ClampDelta(state.deltaPace);
                state.deltaShooting = ClampDelta(state.deltaShooting);
                state.deltaPassing = ClampDelta(state.deltaPassing);
                state.deltaDefending = ClampDelta(state.deltaDefending);
                state.deltaPhysical = ClampDelta(state.deltaPhysical);
                state.deltaDribbling = ClampDelta(state.deltaDribbling);
                state.deltaAgility = ClampDelta(state.deltaAgility);
                state.deltaBalance = ClampDelta(state.deltaBalance);
                cleaned.Add(state);

                if (cleaned.Count >= MaxStoredPlayerStates)
                    break;
            }

            save.playerStates = cleaned.ToArray();
        }

        public static bool DataIsValid(CareerSaveData save)
        {
            if (save?.playerStates == null)
                return false;
            if (save.playerStates.Length > MaxStoredPlayerStates)
                return false;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var state in save.playerStates)
            {
                if (state == null || string.IsNullOrEmpty(state.playerId) || !seen.Add(state.playerId))
                    return false;
                if (state.level < 1 || state.xp < 0 || state.injuryWeeksRemaining < 0 || state.suspensionMatchesRemaining < 0)
                    return false;
            }
            return true;
        }

        public static float AverageRating(PlayerCareerState state)
        {
            if (state == null || state.matchesPlayed <= 0 || state.ratingSumTimes10 <= 0)
                return 0f;
            return state.ratingSumTimes10 / (state.matchesPlayed * 10f);
        }

        private static WorldPlayer CloneAndApply(WorldPlayer basePlayer, PlayerCareerState state)
        {
            var copy = new WorldPlayer
            {
                Id = basePlayer.Id,
                ClubId = basePlayer.ClubId,
                Name = basePlayer.Name,
                Position = basePlayer.Position,
                Age = state.age > 0 ? state.age : basePlayer.Age,
                Pace = Clamp(basePlayer.Pace + state.deltaPace, 35, 99),
                Shooting = Clamp(basePlayer.Shooting + state.deltaShooting, 35, 99),
                Passing = Clamp(basePlayer.Passing + state.deltaPassing, 35, 99),
                Defending = Clamp(basePlayer.Defending + state.deltaDefending, 35, 99),
                Physical = Clamp(basePlayer.Physical + state.deltaPhysical, 35, 99),
                Dribbling = Clamp(basePlayer.Dribbling + state.deltaDribbling, 35, 99),
                Agility = Clamp(basePlayer.Agility + state.deltaAgility, 35, 99),
                Balance = Clamp(basePlayer.Balance + state.deltaBalance, 35, 99)
            };
            copy.Overall = ComputeOverallFromAttributes(copy);
            return copy;
        }

        private static int ClampDelta(int value) => Clamp(value, -15, 25);
        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
