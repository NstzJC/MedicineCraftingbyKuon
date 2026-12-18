using System.Linq;
using MedicineCraftingbyKuon;

internal static partial class Program
{
    private static void ReactionInvariants()
    {
        var tracked = ReactionRules.TrackedRecipes;
        Check(tracked.Select(r => r.ProgressTag).Distinct().Count() == tracked.Count,
            "No two reactions may overwrite the same checkpoint");
        foreach (var medicine in MedicineCatalog.Recipes)
        {
            var recipe = ReactionRules.For(medicine.Drug);
            Check(tracked.Count(r => r.Drug == medicine.Drug) == (recipe.ProgressTag == null ? 0 : 1),
                medicine.Drug + " liquid-change observer coverage");
            foreach (int size in new[] { 1, 3, 101, 2039 })
            foreach (int rate in new[] { 10, 37, 100, 177, 300 })
                CheckConversion(recipe, size, rate);
        }
    }

    private static void CheckConversion(ReactionSpec recipe, int size, int rate)
    {
        // Synthetic settings let every recipe start even with a single unit.
        var tuning = new ReactionTuning(50, 60, 55, 13, 20, 100, 1, 100);
        var parts = new int[4];
        for (int i = 0; i < recipe.Reagents.Count; i++)
        {
            int cost = recipe.Reagents[i].Consumed;
            parts[i] = cost == 0 ? 2000 : size * cost;
        }
        int product = 0;
        ReactionInput Read(double temperature) =>
            new ReactionInput(parts[0], parts[1], parts[2], parts[3], product, temperature);
        var progress = default(BatchProgress);
        string scenario = $"{recipe.Drug} size={size} rate={rate}%";
        for (int tick = 1; tick <= 100; tick++)
        {
            var input = Read(50);
            int available = ReactionRules.Available(recipe, input);
            if (available == 0) break;
            var step = ReactionRules.Step(recipe, tuning, input, progress);
            Check(step.Units >= 0 && step.Units <= available, scenario + " quantity at tick " + tick);
            product += (int)ReactionYield.Produced(available, step.Units, recipe.Yield, rate);
            for (int i = 0; i < recipe.Reagents.Count; i++)
                parts[i] = step.ReagentAfter(recipe, input, i);
            progress = step.Progress;
            Check(!ReactionRules.LiquidChanged(recipe, Read(50), progress).UpdateProgress,
                scenario + " repeat notification at tick " + tick);
            if (!progress.Present || recipe.Drug == Drug.Synaprest) continue;
            var paused = ReactionRules.Step(recipe, tuning, Read(49), progress);
            Check(paused.Units == 0 && !paused.UpdateProgress, scenario + " cold pause at tick " + tick);
        }
        Check(!progress.Present && product == size * recipe.Yield * rate / 100, scenario + " complete batch yield");
        for (int i = 0; i < recipe.Reagents.Count; i++)
            Check(parts[i] == (recipe.Reagents[i].Consumed == 0 ? 2000 : 0), scenario + " reagent " + i);
    }
}
