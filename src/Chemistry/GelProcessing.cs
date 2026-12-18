using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace MedicineCraftingbyKuon
{
    internal static class GelProcessing
    {
        internal const int RoeML = 50, SkinML = 20, StabilizerRatio = 2, MinTemperature = 140, MaxTemperature = 160;

        internal const int PercentPerTick = 5;
        private const string ProgressTag = "PE_GEL_MASH_BATCH_V1";

        internal static void LiquidChanged(GameItem bottle)
        {
            if (bottle?.state == null || !bottle.state.dict.TryGetValue(ProgressTag, out var progress)) return;
            if (!bottle.state.dict.TryGetValue(Liquids.CurrentPart(Liquids.GelMash), out var mash) ||
                mash.GetInt() / 2 != progress.GetLong())
                BottleReaction.ApplyProgress(bottle, ProgressTag, new ReactionStep(0, true));
        }

        internal static bool Separate(GameItem bottle)
        {
            if (!Entry.Enabled || bottle?.state == null || !bottle.IsTag("LIQUID_CONTAINER_TAG")) return false;
            int Read(string id) => bottle.state.dict.TryGetValue(Liquids.CurrentPart(id), out var t) ? t.GetInt() : 0;
            int mash = Read(Liquids.GelMash);
            if (mash < 2 || Read(Liquids.Stabilizer) < (long)mash * StabilizerRatio) return false;
            double temp = bottle.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
            if (!(temp >= MinTemperature && temp <= MaxTemperature)) return false;
            int gel = Read(Liquids.ActiveGel), impurity = Read(Liquids.Impurity);
            if (!ChemistryRegistry.HasLiquid(Liquids.GelMash) || !ChemistryRegistry.HasLiquid(Liquids.ActiveGel) ||
                !ChemistryRegistry.HasLiquid(Liquids.Stabilizer) || !ChemistryRegistry.HasLiquid(Liquids.Impurity)) return false;
            var step = ReactionRules.AdvanceBatch(mash / 2, (long)int.MaxValue - Math.Max(gel, impurity),
                PercentPerTick, BottleReaction.SavedProgress(bottle, ProgressTag));
            int half = step.Units;
            long output = ReactionYield.Produced(mash / 2, half, 1, ReactionYieldSettings.Percent(Liquids.ActiveGel));
            // Each pair frees two microlitres, one of which belongs to the impurity.
            int product = BottleReaction.ProductAfter(bottle, gel, half, output);
            BottleReaction.ApplyProgress(bottle, ProgressTag, step);
            if (half == 0) return false;
            // Leave an indivisible microlitre in the bottle for the next batch.
            bottle.ModifyTag(Liquids.CurrentPart(Liquids.GelMash), t => t.Enable().SetInt(mash - 2 * half), skipValidate: true);
            bottle.ModifyTag(Liquids.CurrentPart(Liquids.ActiveGel), t => t.Enable().SetInt(product), skipValidate: true);
            bottle.ModifyTag(Liquids.CurrentPart(Liquids.Impurity), t => t.Enable().SetInt(impurity + half));
            return true;
        }
    }

    internal static class GelBlender
    {
        internal static MethodInfo ProcessingLoop()
        {
            // 1.0.1 shares this loop between the button, insertion queue and early flush.
            var loop = AccessTools.DeclaredMethod(typeof(MachineBlender), "BlendContents",
                new[] { typeof(GameItem), typeof(GameGridInventory), typeof(GameSlotInventory), typeof(GameItem) });
            if (loop != null)
            {
                if (!loop.IsStatic || loop.ReturnType != typeof(bool))
                    throw new InvalidOperationException("Unexpected MachineBlender.BlendContents signature");
                return loop;
            }
            // 1.0.0 performs the same work inside the button delegate.
            var factory = AccessTools.Method(typeof(MachineBlender), nameof(MachineBlender.Blender));
            var blend = AccessTools.Method(typeof(ChemicalHelper), nameof(ChemicalHelper.BlendInto));
            return PatchProcessor.GetOriginalInstructions(factory).Where(i => i.opcode == OpCodes.Ldftn)
                .Select(i => i.operand).OfType<MethodInfo>().Distinct()
                .Single(action => PatchProcessor.GetOriginalInstructions(action).Any(i => i.Calls(blend)));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var native = AccessTools.Method(typeof(ChemicalHelper), nameof(ChemicalHelper.BlendInto));
            int tag = code.IndexOf(code.Single(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, "BLENDABLE_TAG")));
            int blend = code.IndexOf(code.Single(i => i.Calls(native)));
            if (tag + 2 >= blend || !code[tag + 1].Calls(AccessTools.Method(typeof(GameItem), nameof(GameItem.IsTag), new[] { typeof(string) })))
                throw new InvalidOperationException("Missing blender ingredient check");
            bool shared = original.Name == "BlendContents";
            if (shared)
            {
                // Jump to the native next-item branch on zero yield. Never clear an earlier success.
                var skip = code[tag + 2];
                if ((skip.opcode != OpCodes.Brfalse && skip.opcode != OpCodes.Brfalse_S) || !(skip.operand is Label next) ||
                    blend + 3 >= code.Count || !code[blend + 1].LoadsConstant(1) || !code[blend + 2].IsStloc() ||
                    !code[blend + 3].labels.Contains(next))
                    throw new InvalidOperationException("Unexpected BlendContents success branch");
                code.Insert(blend + 1, new CodeInstruction(OpCodes.Brfalse, next));
            }
            code[tag + 1].opcode = OpCodes.Call;
            code[tag + 1].operand = AccessTools.Method(typeof(GelBlender), nameof(CanBlend));
            code[blend].operand = shared
                ? AccessTools.Method(typeof(GelBlender), nameof(TryBlend))
                : AccessTools.Method(typeof(GelBlender), nameof(Blend));
            return code;
        }

        private static int YieldML(GameItem item) => item.identifier switch {
            "graft_tilapia_roe" => GelProcessing.RoeML, "tilapia_skin_graft" => GelProcessing.SkinML, _ => 0
        };

        private static bool CanBlend(GameItem item, string tag) => item.IsTag(tag) || Entry.Enabled && YieldML(item) > 0;

        private static void Blend(GameItem item, GameItem bottle, int loss) => TryBlend(item, bottle, loss);

        private static bool TryBlend(GameItem item, GameItem bottle, int loss)
        {
            int ml = YieldML(item);
            if (!Entry.Enabled || ml == 0) { ChemicalHelper.BlendInto(item, bottle, loss); return true; }
            if (item.unitCount <= 0 || !ChemistryRegistry.HasLiquid(Liquids.GelMash) || !ChemistryRegistry.CanReadContents(bottle)) return false;
            int perUnit = ml * 10 * (100 - Math.Max(0, Math.Min(100, loss)));
            if (perUnit == 0) return false;
            int count = Math.Min(item.unitCount, WaterHelper.GetFreeCapacity(bottle) / perUnit);
            if (count <= 0) return false;
            WaterHelper.AddLiquid(bottle, Liquids.GelMash, count * perUnit);
            if (count == item.unitCount) item.Destroy();
            else item.SetUnitCount(item.unitCount - count);
            return true;
        }
    }
}
