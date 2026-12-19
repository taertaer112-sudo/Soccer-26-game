using System;
using System.Collections.Generic;
using System.Linq;
using FC2026.World;

namespace FC2026.Core
{
    /// <summary>
    /// Multi-round transfer and contract negotiation engine for Football Manager Life.
    /// Factors in club strength, manager reputation, transfer fee vs asking valuation,
    /// weekly wage, contract years, bonuses, and release clause.
    /// </summary>
    public static class TransferNegotiationSystem
    {
        public const int MaxStoredNegotiations = 16;

        public static void Normalize(CareerSaveData save)
        {
            if (save == null)
                return;
            save.activeNegotiations ??= Array.Empty<TransferNegotiationData>();
        }

        public static TransferNegotiationData FindActiveForPlayer(CareerSaveData save, string playerId)
        {
            if (save?.activeNegotiations == null || string.IsNullOrEmpty(playerId))
                return null;

            foreach (var n in save.activeNegotiations)
            {
                if (n != null && n.playerId == playerId && n.status == "Active")
                    return n;
            }
            return null;
        }

        public static bool StartTransferNegotiation(
            CareerSaveData save,
            string playerId,
            out TransferNegotiationData negotiation,
            out string message)
        {
            negotiation = null;
            message = string.Empty;
            if (save == null)
            {
                message = "No active career.";
                return false;
            }

            var player = WorldDatabase.GetPlayer(playerId);
            if (player == null)
            {
                message = "Player not found.";
                return false;
            }

            if (CareerTransferSystem.ClubOf(save, playerId) == save.managedClubId)
                return StartRenewalNegotiation(save, playerId, out negotiation, out message);

            if (!TransferWindowSystem.CanSignPlayerNow(save, playerId, out message))
                return false;

            if (CareerTransferSystem.GetSquad(save, save.managedClubId).Length >= CareerTransferSystem.MaxSquadSize)
            {
                message = $"Your squad is full ({CareerTransferSystem.MaxSquadSize} players).";
                return false;
            }

            var existing = FindActiveForPlayer(save, playerId);
            if (existing != null)
            {
                negotiation = existing;
                message = "Resumed active negotiation with " + player.Name + ".";
                return true;
            }

            var effectivePlayer = CloneWithProgression(save, player);
            var isFree = CareerTransferSystem.IsFreeAgent(save, playerId);
            var askingFee = isFree ? 0 : CareerTransferSystem.PriceFor(save, playerId);
            var requestedWage = CareerTransferSystem.Wage(effectivePlayer);

            negotiation = new TransferNegotiationData
            {
                negotiationId = $"NEG-{save.season}-{save.matchweek}-{playerId}",
                playerId = playerId,
                sellingClubId = CareerTransferSystem.ClubOf(save, playerId),
                isRenewal = false,
                askingFee = askingFee,
                offeredFee = isFree ? 0 : (int)Math.Round(askingFee * 0.9 / 25000.0) * 25000,
                counterFee = askingFee,
                requestedWage = requestedWage,
                offeredWage = requestedWage,
                contractYears = 3,
                appearanceBonus = Math.Max(200, requestedWage / 10),
                goalBonus = effectivePlayer.Position == PlayerPosition.Forward ? Math.Max(500, requestedWage / 6) : 0,
                releaseClause = Math.Max(askingFee * 2, CareerTransferSystem.MarketValue(effectivePlayer) * 2),
                round = 1,
                maxRounds = 4,
                status = "Active",
                lastMessage = isFree
                    ? $"Free agent talks open with {effectivePlayer.Name}. Propose wage & contract terms."
                    : $"Initial asking fee {CareerTransferSystem.FormatMoney(askingFee)}, wage {CareerTransferSystem.FormatMoney(requestedWage)}/wk."
            };

            StoreNegotiation(save, negotiation);
            message = negotiation.lastMessage;
            return true;
        }

        public static bool StartRenewalNegotiation(
            CareerSaveData save,
            string playerId,
            out TransferNegotiationData negotiation,
            out string message)
        {
            negotiation = null;
            message = string.Empty;
            if (save == null)
            {
                message = "No active career.";
                return false;
            }

            var player = WorldDatabase.GetPlayer(playerId);
            if (player == null || CareerTransferSystem.ClubOf(save, playerId) != save.managedClubId)
            {
                message = "Player is not in your squad.";
                return false;
            }

            var existing = FindActiveForPlayer(save, playerId);
            if (existing != null)
            {
                negotiation = existing;
                message = "Resumed contract renewal talks with " + player.Name + ".";
                return true;
            }

            var effective = CloneWithProgression(save, player);
            var currentWage = CareerTransferSystem.WageForContract(save, effective);
            var requestedWage = Math.Max(currentWage, (int)Math.Round(CareerTransferSystem.Wage(effective) * 1.05 / 100.0) * 100);

            negotiation = new TransferNegotiationData
            {
                negotiationId = $"REN-{save.season}-{save.matchweek}-{playerId}",
                playerId = playerId,
                sellingClubId = save.managedClubId,
                isRenewal = true,
                askingFee = 0,
                offeredFee = 0,
                counterFee = 0,
                requestedWage = requestedWage,
                offeredWage = requestedWage,
                contractYears = 3,
                appearanceBonus = Math.Max(200, requestedWage / 10),
                goalBonus = effective.Position == PlayerPosition.Forward ? Math.Max(400, requestedWage / 6) : 0,
                releaseClause = CareerTransferSystem.MarketValue(effective) * 2,
                round = 1,
                maxRounds = 4,
                status = "Active",
                lastMessage = $"{effective.Name} seeks {CareerTransferSystem.FormatMoney(requestedWage)}/wk on renewal."
            };

            StoreNegotiation(save, negotiation);
            message = negotiation.lastMessage;
            return true;
        }

        public static bool SubmitOffer(
            CareerSaveData save,
            string negotiationId,
            int offeredFee,
            int offeredWage,
            int contractYears,
            int appearanceBonus,
            int goalBonus,
            int releaseClause,
            out string message)
        {
            message = string.Empty;
            if (save == null || string.IsNullOrEmpty(negotiationId))
            {
                message = "Invalid negotiation.";
                return false;
            }

            Normalize(save);
            var neg = save.activeNegotiations.FirstOrDefault(n => n != null && n.negotiationId == negotiationId);
            if (neg == null || neg.status != "Active")
            {
                message = "This negotiation is no longer active.";
                return false;
            }

            var player = WorldDatabase.GetPlayer(neg.playerId);
            var club = CareerLeagueSystem.GetManagedClub(save);
            if (player == null || club == null)
            {
                neg.status = "Collapsed";
                message = "Negotiation target no longer available.";
                return false;
            }

            offeredFee = Math.Max(0, offeredFee);
            offeredWage = Math.Max(500, offeredWage);
            contractYears = Clamp(contractYears, 1, 5);
            appearanceBonus = Math.Max(0, appearanceBonus);
            goalBonus = Math.Max(0, goalBonus);
            releaseClause = Math.Max(0, releaseClause);

            neg.offeredFee = offeredFee;
            neg.offeredWage = offeredWage;
            neg.contractYears = contractYears;
            neg.appearanceBonus = appearanceBonus;
            neg.goalBonus = goalBonus;
            neg.releaseClause = releaseClause;

            if (!neg.isRenewal && !TransferWindowSystem.CanSignPlayerNow(save, neg.playerId, out message))
                return false;

            if (!neg.isRenewal && offeredFee > save.transferBudget)
            {
                message = $"Offer exceeds transfer budget ({CareerTransferSystem.FormatMoney(save.transferBudget)}).";
                return false;
            }

            var currentWageBill = CareerTransferSystem.WageBill(save);
            var existingContractWage = neg.isRenewal ? CareerTransferSystem.WageForContract(save, player) : 0;
            var projectedBill = currentWageBill - existingContractWage + offeredWage;
            if (projectedBill > CareerTransferSystem.WageBudget(club))
            {
                message = "Offered wage exceeds club weekly wage ceiling.";
                return false;
            }

            var managerRep = save.manager != null ? save.manager.reputation : 50;
            var clubStrength = CareerLeagueSystem.ComputeClubEffectiveStrength(save, club.Id);
            var repBonus = (managerRep - 50) * 0.0025f + (clubStrength - 60) * 0.002f;

            // Evaluate transfer fee satisfaction.
            var feeTarget = Math.Max(1, neg.askingFee);
            var feeRatio = neg.askingFee == 0 ? 1.1f : (float)offeredFee / feeTarget + repBonus * 0.5f;

            // Bonuses soften base wage demands slightly.
            var bonusEquivalent = appearanceBonus * 0.5f + goalBonus * 0.25f;
            var effectiveWage = offeredWage + bonusEquivalent;
            var wageRatio = (float)effectiveWage / Math.Max(500, neg.requestedWage) + repBonus;

            // Very low opening offer collapses negotiations on later rounds.
            if (neg.round >= neg.maxRounds && (feeRatio < 0.93f || wageRatio < 0.92f))
            {
                neg.status = "Collapsed";
                neg.lastMessage = $"{player.Name}'s camp walked away after reaching the final round without agreement.";
                message = neg.lastMessage;
                return false;
            }

            if ((neg.askingFee > 0 && offeredFee < neg.askingFee * 0.55f) || offeredWage < neg.requestedWage * 0.6f)
            {
                neg.round++;
                if (neg.round > neg.maxRounds)
                {
                    neg.status = "Collapsed";
                    neg.lastMessage = "Negotiations collapsed due to unacceptable financial terms.";
                    message = neg.lastMessage;
                    return false;
                }

                neg.counterFee = neg.askingFee == 0 ? 0 : Math.Max(offeredFee + 25000, (int)Math.Round(neg.askingFee * 0.96 / 25000.0) * 25000);
                neg.requestedWage = Math.Max(offeredWage + 200, neg.requestedWage);
                neg.lastMessage = $"Offer rejected outright. Counter: Fee {CareerTransferSystem.FormatMoney(neg.counterFee)}, Wage {CareerTransferSystem.FormatMoney(neg.requestedWage)}/wk.";
                message = neg.lastMessage;
                return false;
            }

            if (feeRatio >= 0.96f && wageRatio >= 0.95f)
            {
                if (!FinalizeDeal(save, neg, player, out message))
                    return false;
                neg.status = "Accepted";
                neg.lastMessage = message;
                return true;
            }

            // Counter-offer path.
            neg.round++;
            if (neg.askingFee > 0)
            {
                var midpointFee = (int)Math.Round(((offeredFee + Math.Max(offeredFee, neg.counterFee)) * 0.52) / 25000.0) * 25000;
                neg.counterFee = Math.Max(offeredFee, Math.Min(neg.askingFee, midpointFee));
            }
            var midpointWage = (int)Math.Round(((offeredWage + neg.requestedWage) * 0.52) / 100.0) * 100;
            neg.requestedWage = Math.Max(offeredWage, midpointWage);

            neg.lastMessage = $"Counter-offer (Round {neg.round}/{neg.maxRounds}): Fee {CareerTransferSystem.FormatMoney(neg.counterFee)}, Wage {CareerTransferSystem.FormatMoney(neg.requestedWage)}/wk.";
            message = neg.lastMessage;
            return false;
        }

        public static void CancelNegotiation(CareerSaveData save, string negotiationId)
        {
            if (save?.activeNegotiations == null)
                return;
            save.activeNegotiations = save.activeNegotiations
                .Where(n => n != null && n.negotiationId != negotiationId)
                .ToArray();
        }

        private static bool FinalizeDeal(CareerSaveData save, TransferNegotiationData neg, WorldPlayer player, out string message)
        {
            if (neg.isRenewal)
            {
                var newExpiry = Math.Max(save.season, CareerTransferSystem.ContractExpiry(save, neg.playerId)) + neg.contractYears;
                CareerTransferSystem.SetContractDetails(
                    save,
                    neg.playerId,
                    newExpiry,
                    neg.offeredWage,
                    neg.appearanceBonus,
                    neg.goalBonus,
                    neg.releaseClause);
                CareerTransferSystem.Invalidate();
                CareerTransferSystem.UpdateWeeklyWageExpense(save);
                message = $"{player.Name} agreed renewal until S{newExpiry} ({CareerTransferSystem.FormatMoney(neg.offeredWage)}/wk).";
                return true;
            }

            if (neg.offeredFee > save.transferBudget)
            {
                message = "Insufficient transfer budget to finalize.";
                return false;
            }

            save.transferBudget -= neg.offeredFee;
            CareerTransferSystem.ApplySignedNegotiation(
                save,
                neg.playerId,
                neg.offeredFee,
                save.season + neg.contractYears,
                neg.offeredWage,
                neg.appearanceBonus,
                neg.goalBonus,
                neg.releaseClause);

            if (save.manager != null)
                save.manager.reputation = Clamp(save.manager.reputation + 1, 1, 100);

            message = neg.offeredFee > 0
                ? $"Deal agreed! {player.Name} signed for {CareerTransferSystem.FormatMoney(neg.offeredFee)} ({CareerTransferSystem.FormatMoney(neg.offeredWage)}/wk)."
                : $"Deal agreed! {player.Name} joined on a free ({CareerTransferSystem.FormatMoney(neg.offeredWage)}/wk).";
            return true;
        }

        private static void StoreNegotiation(CareerSaveData save, TransferNegotiationData negotiation)
        {
            var list = new List<TransferNegotiationData>(save.activeNegotiations ?? Array.Empty<TransferNegotiationData>());
            list.RemoveAll(n => n == null || n.playerId == negotiation.playerId);
            list.Add(negotiation);
            while (list.Count > MaxStoredNegotiations)
                list.RemoveAt(0);
            save.activeNegotiations = list.ToArray();
        }

        private static WorldPlayer CloneWithProgression(CareerSaveData save, WorldPlayer source)
        {
            var copy = new WorldPlayer
            {
                Id = source.Id,
                ClubId = source.ClubId,
                Name = source.Name,
                Position = source.Position,
                Age = source.Age,
                Overall = source.Overall,
                Pace = source.Pace,
                Shooting = source.Shooting,
                Passing = source.Passing,
                Defending = source.Defending,
                Physical = source.Physical,
                Balance = source.Balance,
                Agility = source.Agility,
                Dribbling = source.Dribbling
            };
            PlayerProgressionSystem.ApplyToPlayer(save, copy);
            return copy;
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
