using System;

namespace MedicineCraftingbyKuon
{
    internal static class DoseRules
    {
        internal static bool ReachesMinimum(double measured, double minimum) =>
            measured >= minimum && !double.IsInfinity(measured);

        internal static int? SavedActiveUL(int doseUL, double purity) =>
            purity >= 0 && purity <= 100
                ? (int)Math.Round(doseUL * purity / 100.0, MidpointRounding.AwayFromZero)
                : (int?)null;
    }
}
