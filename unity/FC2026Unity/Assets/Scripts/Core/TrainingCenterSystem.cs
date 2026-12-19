using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;

namespace FC2026.Core
{
    /// <summary>
    /// Weekly squad training center connected to the season calendar and player
    /// progression system. Supports seven focus types, three intensities,
    /// player selection, fatigue/fitness trade-offs, and overtraining injury risk.
    /// </summary>
    public static class TrainingCenterSystem
    {
        public static readonly string[] FocusTypes =
        {
            "Physical",
            "Technical",
            "Tactical",
            "Defensive",
            "Attacking",
            "Goalkeeper",
            "Recovery"
        };

        public static readonly string[] Intensities =
        {
            "Light",
            "Normal",
            "Intense"
        };

        public static void Normalize(CareerSaveData save)
        {
            if (save == null)
                return;

            save.trainingPlan ??= new TrainingPlanData();
            if (Array.IndexOf(FocusTypes, save.trainingPlan.focus) < 0)
                save.trainingPlan.focus = FocusTypes[1];
            if (Array.IndexOf(Intensities, save.trainingPlan.intensity) < 0)
                save.trainingPlan.intensity = Intensities[1];
            save.trainingPlan.selectedPlayerIds ??= Array.Empty<string>();
            save.trainingPlan.completedWeekKey ??= string.Empty;
            save.trainingPlan.lastSummary ??= string.Empty;
            save.trainingPlan.sessionsCompleted = Math.Max(0, save.trainingPlan.sessionsCompleted);
        }

        public static string CurrentWeekKey(CareerSaveData save)
        {
            return save == null ? string.Empty : $"S{save.season}-W{save.matchweek}";
        }

        public static bool CanTrainThisWeek(CareerSaveData save)
        {
            if (save == null)
                return false;
            Normalize(save);
            return save.trainingPlan.completedWeekKey != CurrentWeekKey(save);
        }

        public static void SetPlan(CareerSaveData save, string focus, string intensity, bool autoSelectFit,
            string[] selectedPlayerIds = null)
        {
            if (save == null)
                return;
            Normalize(save);
            if (Array.IndexOf(FocusTypes, focus) >= 0)
                save.trainingPlan.focus = focus;
            if (Array.IndexOf(Intensities, intensity) >= 0)
                save.trainingPlan.intensity = intensity;
            save.trainingPlan.autoSelectFit = autoSelectFit;
            if (selectedPlayerIds != null)
                save.trainingPlan.selectedPlayerIds = selectedPlayerIds.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray();
        }

        public static bool RunSession(CareerSaveData save, out string summary)
        {
            summary = string.Empty;
            if (save == null)
            {
                summary = "No active career.";
                return false;
            }

            Normalize(save);
            var weekKey = CurrentWeekKey(save);
            if (save.trainingPlan.completedWeekKey == weekKey)
            {
                summary = "Weekly training session already completed for this matchweek.";
                return false;
            }

            PlayerProgressionSystem.EnsureManagedSquadStates(save);
            var squad = CareerTransferSystem.GetSquad(save, save.managedClubId);
            if (squad.Length == 0)
            {
                summary = "No squad players available for training.";
                return false;
            }

            var focus = save.trainingPlan.focus;
            var intensity = save.trainingPlan.intensity;
            var isRecovery = focus == "Recovery";
            var selectedSet = new HashSet<string>(save.trainingPlan.selectedPlayerIds ?? Array.Empty<string>(), StringComparer.Ordinal);

            var participants = new List<WorldPlayer>(squad.Length);
            var skippedInjured = 0;
            foreach (var p in squad)
            {
                if (!save.trainingPlan.autoSelectFit && selectedSet.Count > 0 && !selectedSet.Contains(p.Id))
                    continue;
                if (PlayerProgressionSystem.IsInjured(save, p.Id) && !isRecovery)
                {
                    skippedInjured++;
                    continue;
                }
                if (focus == "Goalkeeper" && p.Position != PlayerPosition.Goalkeeper && !save.trainingPlan.autoSelectFit && selectedSet.Count == 0)
                    continue;
                participants.Add(p);
            }

            if (participants.Count == 0)
            {
                summary = "No eligible fit players selected for this session.";
                return false;
            }

            var baseXp = intensity switch
            {
                "Light" => 20,
                "Intense" => 56,
                _ => 36
            };
            var fatigueDelta = intensity switch
            {
                "Light" => 5,
                "Intense" => 21,
                _ => 11
            };
            var fitnessDelta = intensity switch
            {
                "Light" => -2,
                "Intense" => -10,
                _ => -5
            };

            if (isRecovery)
            {
                baseXp = 8;
                fatigueDelta = -22;
                fitnessDelta = 15;
            }

            var levelUps = 0;
            var overtrainedCount = 0;
            var trainingInjuries = 0;

            foreach (var p in participants)
            {
                var baseTemplate = WorldDatabase.GetPlayer(p.Id) ?? p;
                var state = PlayerProgressionSystem.GetOrCreateState(save, baseTemplate);
                if (state == null)
                    continue;

                var roleMatchBonus = RoleMatchesFocus(p.Position, focus) ? 1.25f : 0.9f;
                var effectiveXp = Math.Max(4, (int)Math.Round(baseXp * roleMatchBonus));

                if (!isRecovery && intensity == "Intense" && (state.fatigue >= 62 || state.fitness <= 58))
                {
                    overtrainedCount++;
                    state.form = Clamp(state.form - 6, 20, 99);
                    state.morale = Clamp(state.morale - 5, 20, 99);
                    state.fatigue = Clamp(state.fatigue + fatigueDelta + 8, 0, 100);
                    state.fitness = Clamp(state.fitness + fitnessDelta - 6, 15, 100);

                    var risk = WorldHash.Index(p.Id + "|overtrain|" + weekKey, 100);
                    if (risk < 28 && state.injuryWeeksRemaining == 0)
                    {
                        state.injuryWeeksRemaining = 1 + risk % 2;
                        state.injuryName = "Training Muscle Strain";
                        trainingInjuries++;
                    }
                    continue;
                }

                state.fatigue = Clamp(state.fatigue + fatigueDelta, 0, 100);
                state.fitness = Clamp(state.fitness + fitnessDelta, 20, 100);
                if (isRecovery)
                    state.morale = Clamp(state.morale + 4, 20, 99);
                else if (focus == "Tactical")
                    state.form = Clamp(state.form + 2, 20, 99);

                levelUps += PlayerProgressionSystem.AddXp(save, baseTemplate, effectiveXp, focus);
            }

            save.trainingPlan.completedWeekKey = weekKey;
            save.trainingPlan.sessionsCompleted++;

            if (save.manager != null)
                save.manager.coachingRating = Clamp(save.manager.coachingRating + (levelUps > 0 ? 1 : 0), 30, 99);

            CareerTransferSystem.Invalidate();

            summary = $"{focus} ({intensity}): {participants.Count} trained"
                      + (levelUps > 0 ? $", {levelUps} level-up(s)" : string.Empty)
                      + (overtrainedCount > 0 ? $", {overtrainedCount} overtrained" : string.Empty)
                      + (trainingInjuries > 0 ? $", {trainingInjuries} injured" : string.Empty)
                      + (skippedInjured > 0 ? $", {skippedInjured} injured rested" : string.Empty) + ".";
            save.trainingPlan.lastSummary = summary;
            return true;
        }

        private static bool RoleMatchesFocus(PlayerPosition pos, string focus)
        {
            return focus switch
            {
                "Goalkeeper" => pos == PlayerPosition.Goalkeeper,
                "Defensive" => pos == PlayerPosition.Defender || pos == PlayerPosition.Goalkeeper,
                "Attacking" => pos == PlayerPosition.Forward || pos == PlayerPosition.Midfielder,
                "Technical" => pos == PlayerPosition.Midfielder || pos == PlayerPosition.Forward,
                "Tactical" => pos != PlayerPosition.Goalkeeper,
                _ => true
            };
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
