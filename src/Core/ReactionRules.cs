using System;
using System.Collections.Generic;
using System.Linq;

namespace MedicineCraftingbyKuon
{
    internal readonly struct Reagent
    {
        internal readonly string Id, Part;
        internal readonly int Consumed;
        internal Reagent(string id, int consumed = 1) { Id = id; Part = Liquids.CurrentPart(id); Consumed = consumed; }
    }

    internal readonly struct ReactionSpec
    {
        internal readonly Drug Drug;
        internal readonly string ProductPart, ProgressTag;
        internal readonly IReadOnlyList<Reagent> Reagents;
        internal readonly int Yield, ConsumedPerUnit;
        internal ReactionSpec(Drug drug, int yield, string progressTag, params Reagent[] reagents)
        {
            Drug = drug;
            ProductPart = Liquids.CurrentPart(MedicineCatalog.For(drug).Ingredient);
            ProgressTag = progressTag;
            Reagents = Array.AsReadOnly(reagents);
            Yield = yield;
            ConsumedPerUnit = 0;
            foreach (var reagent in reagents) ConsumedPerUnit += reagent.Consumed;
        }
    }

    internal readonly struct ReactionInput
    {
        internal readonly int A, B, C, D, Product;
        internal readonly double Temperature;
        internal ReactionInput(int a, int b, int c, int d, int product, double temperature)
        { A = a; B = b; C = c; D = d; Product = product; Temperature = temperature; }
        internal int Amount(int index) => index switch { 0 => A, 1 => B, 2 => C, _ => D };
    }

    internal readonly struct BatchProgress
    {
        internal readonly bool Present;
        internal readonly int Initial;
        internal readonly long Remaining;
        internal readonly double Elapsed;
        internal BatchProgress(int initial, long remaining, double elapsed)
        { Present = true; Initial = initial; Remaining = remaining; Elapsed = elapsed; }
    }

    internal readonly struct ReactionStep
    {
        internal readonly int Units;
        internal readonly bool UpdateProgress;
        internal readonly BatchProgress Progress;
        internal int ReagentAfter(in ReactionSpec recipe, in ReactionInput input, int index) =>
            input.Amount(index) - Units * recipe.Reagents[index].Consumed;

        internal ReactionStep(int units, bool update = false, BatchProgress progress = default)
        { Units = units; UpdateProgress = update; Progress = progress; }
    }

    internal static class ReactionYield
    {
        internal const int Minimum = 10, Normal = 100, Maximum = 300;

        // Difference of cumulative amounts prevents a separate rounding loss every second.
        // The remaining reagents already persist across ticks, pours and saves.
        internal static long Produced(int available, int reacted, int yield, int percent)
        {
            long scaled = (long)yield * percent;
            return available * scaled / Normal - (available - reacted) * scaled / Normal;
        }
    }

    internal static class ReactionRules
    {
        private static readonly Dictionary<Drug, ReactionSpec> recipes = new Dictionary<Drug, ReactionSpec> {
            [Drug.Phagimycin] = new ReactionSpec(Drug.Phagimycin, 1, "PE_PHAGIMYCIN_REMAINING_UL_V1",
                new Reagent(Liquids.Nightmare), new Reagent(Liquids.Microbe, 0)),
            [Drug.Oxymo] = new ReactionSpec(Drug.Oxymo, 2, null, new Reagent(Liquids.Dream), new Reagent(Liquids.Acid)),
            [Drug.Naloxgone] = new ReactionSpec(Drug.Naloxgone, 2, "PE_NALOXGONE_BATCH_V1", new Reagent(Liquids.Dream), new Reagent(Liquids.Plant), new Reagent(Liquids.Base, 0)),
            [Drug.BlueBlood] = new ReactionSpec(Drug.BlueBlood, 2, "PE_BLUEBLOOD_BATCH_V1", new Reagent(Liquids.ActiveGel), new Reagent(Liquids.Antibiotic)),
            [Drug.Salve] = new ReactionSpec(Drug.Salve, 2, "PE_SALVE_BATCH_V1", new Reagent(Liquids.Antibiotic), new Reagent(Liquids.Plant, 2)),
            [Drug.Immunivax] = new ReactionSpec(Drug.Immunivax, 4, "PE_IMMUNIVAX_BATCH_V1",
                new Reagent(Liquids.Caffeine, 2), new Reagent(Liquids.Methylol), new Reagent(Liquids.Antibiotic)),
            [Drug.Synaprest] = new ReactionSpec(Drug.Synaprest, 2, "PE_SYNAPREST_BATCH_V1",
                new Reagent(Liquids.Fanta), new Reagent(Liquids.Immunivax), new Reagent(Liquids.Microbe), new Reagent(Liquids.Nightmare))
        };
        // Liquid-change observers reconcile saved batches only. Host callbacks determine reaction order.
        internal static readonly IReadOnlyList<ReactionSpec> TrackedRecipes = Array.AsReadOnly(
            recipes.Values.Where(recipe => recipe.ProgressTag != null).ToArray());
        internal static ReactionSpec For(Drug drug) => recipes[drug];
        internal static int BatchSeconds(int percent) => (100 + percent - 1) / percent;

        internal static int Available(in ReactionSpec spec, in ReactionInput input)
        {
            int available = int.MaxValue;
            for (int i = 0; i < spec.Reagents.Count; i++)
            {
                int consumed = spec.Reagents[i].Consumed;
                if (consumed > 0) available = Math.Min(available, input.Amount(i) / consumed);
            }
            return available;
        }

        internal static ReactionStep LiquidChanged(in ReactionSpec spec, in ReactionInput input, in BatchProgress previous)
        {
            if (!previous.Present) return default;
            if (spec.Drug == Drug.Phagimycin)
            {
                int extract = input.A, microbes = input.B;
                int left = microbes > 0 ? Math.Min(previous.Initial, extract) : 0;
                return left != previous.Initial || left <= 0 ? Pending(0, left) : default;
            }
            return new ReactionStep(0, previous.Remaining != Available(spec, input));
        }

        private static ReactionStep Pending(int units, int left) =>
            new ReactionStep(units, true, left > 0 ? new BatchProgress(left, 0, 0) : default);

        internal static ReactionStep Step(in ReactionSpec spec, in ReactionTuning tuning, in ReactionInput input, in BatchProgress previous)
        {
            int available = Available(spec, input);
            long room = ((long)int.MaxValue - input.Product) / spec.Yield;
            bool hot = spec.Drug == Drug.Synaprest ||
                input.Temperature >= tuning.MinTemperature && input.Temperature <= tuning.MaxTemperature;
            if (spec.Drug == Drug.Naloxgone && input.C < tuning.StartUL) return LiquidChanged(spec, input, previous);
            if (spec.Drug == Drug.Phagimycin)
            {
                int extract = input.A, microbes = input.B;
                int pending = microbes >= tuning.StartUL && extract >= tuning.StartUL ? extract : Math.Min(extract, previous.Initial);
                if (pending <= 0 || microbes <= 0) return LiquidChanged(spec, input, previous);
                if (!hot) return default;
                long rate = Math.Max(1L, (long)microbes * tuning.CatalystPermille / 1000);
                int units = (int)Math.Min(pending, Math.Min(rate, room));
                return units > 0 ? Pending(units, pending - units) : default;
            }
            if (spec.Drug == Drug.Oxymo)
            {
                if (!hot || available <= 0) return default;
                double rate = (input.Temperature >= tuning.FastTemperature ? tuning.FastPercent : tuning.PercentPerTick) / 100.0;
                int pairs = Math.Min(available, Math.Max(tuning.MinimumStepUL, (int)Math.Round(available * rate)));
                return pairs <= room ? new ReactionStep(pairs) : default;
            }
            // An empty methylol supply invalidates an Immunivax batch even outside its reaction temperature.
            bool noMethylol = spec.Drug == Drug.Immunivax && input.B <= 0;
            if (available <= 0 && (spec.Drug == Drug.Salve || noMethylol || hot)) return LiquidChanged(spec, input, previous);
            if (!hot) return default;
            return AdvanceBatch(available, room, tuning.PercentPerTick, previous);
        }

        // Round the cumulative conversion so even a one-unit batch finishes on the last tick.
        internal static ReactionStep AdvanceBatch(int available, long room, int percent, in BatchProgress previous)
        {
            bool resume = previous.Present && previous.Remaining == available && previous.Initial >= available &&
                previous.Elapsed >= 0 && previous.Elapsed < 100;
            int initial = resume ? previous.Initial : available;
            int next = Math.Min(100, (resume ? (int)previous.Elapsed : 0) + percent);
            int remaining = initial - (int)((long)initial * next / 100);
            int reacted = available - remaining;
            if (reacted < 0 || reacted > room) return default;
            return new ReactionStep(reacted, true, remaining == 0 ? default : new BatchProgress(initial, remaining, next));
        }
    }
}
