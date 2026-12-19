using FC2026.World;

namespace FC2026.Core
{
    /// <summary>
    /// Controls seasonal transfer windows linked to the league calendar.
    /// Pre-season/opening window: Matchweeks 1..5.
    /// Mid-season winter window: Matchweeks 14..18.
    /// Free agents and contract renewals remain accessible at all times.
    /// </summary>
    public static class TransferWindowSystem
    {
        public static bool IsTransferWindowOpen(CareerSaveData save)
        {
            if (save == null)
                return false;

            var week = save.matchweek;
            return (week >= 1 && week <= 5) || (week >= 14 && week <= 18);
        }

        public static string GetWindowStatusLabel(CareerSaveData save)
        {
            if (save == null)
                return "CLOSED";

            var week = save.matchweek;
            if (week >= 1 && week <= 5)
                return $"SUMMER WINDOW OPEN (W{week}/5)";
            if (week >= 14 && week <= 18)
                return $"WINTER WINDOW OPEN (W{week - 13}/5)";
            if (week < 14)
                return $"WINDOW CLOSED (Opens W14)";
            return "WINDOW CLOSED (Opens Next Season)";
        }

        public static bool CanSignPlayerNow(CareerSaveData save, string playerId, out string reason)
        {
            reason = string.Empty;
            if (save == null)
            {
                reason = "No active career.";
                return false;
            }

            if (CareerTransferSystem.IsFreeAgent(save, playerId))
                return true;

            if (!IsTransferWindowOpen(save))
            {
                reason = $"Transfer window is closed ({GetWindowStatusLabel(save)}). Free agents remain available.";
                return false;
            }

            return true;
        }
    }
}
