using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    public static string AuditProfileRoot;
    private static void Snapshot(string stage, Harmony harmony, Assembly mod)
    {
        var targets = harmony.GetPatchedMethods().OrderBy(m => m.FullDescription()).ToArray();
        var fields = typeof(ModHook).GetFields(AccessTools.all)
            .Where(f => f.IsStatic && typeof(Delegate).IsAssignableFrom(f.FieldType));
        var subscriptions = fields.SelectMany(f => ((Delegate)f.GetValue(null))?.GetInvocationList()
            .Where(d => d.Method.DeclaringType.Assembly == mod).Select(d => f.Name + "=" + d.Method.DeclaringType.Name + "." + d.Method.Name)
            ?? Enumerable.Empty<string>()).OrderBy(s => s).ToArray();
        Console.WriteLine("STAGE\t" + WantedLocale + "\t" + stage + "\t" + targets.Length + "\t" + subscriptions.Length);
        Console.WriteLine("EVENTS\t" + stage + "\t" + string.Join(",", subscriptions));
        int expected = stage == "disabled" ? 0 : stage == "menu" || stage == "reenabled-menu" ? 2 :
            stage == "difficulty" ? 32 : stage == "inventory" ? 39 : 51;
        var payment = AccessTools.DeclaredMethod(typeof(ExchangeBarter), "FindPayment");
        if (payment != null && (stage == "inventory" || stage == "localized" || stage == "reenabled-session"))
        {
            Check(targets.Contains(payment), stage + " filters the actual payment as well as the barter preview");
            expected++;
        }
        Check(targets.Length == expected && subscriptions.Length == (stage == "disabled" ? 0 : 22) &&
            subscriptions.Distinct().Count() == subscriptions.Length,
            stage + " reached its expected owner and event counts");
        bool localized = stage == "localized" || stage == "reenabled-session";
        Check(targets.Any(m => m.DeclaringType == typeof(ExchangeBarter) && m.Name == nameof(ExchangeBarter.GetRequiredItems))
            == (stage == "inventory" || localized), stage + " installs the exchange rule when inventory becomes available");
        Check(targets.Any(m => m.DeclaringType == typeof(LabelerElement) && m.Name == "CreateOptionList") == localized &&
            targets.Any(m => m.DeclaringType == typeof(ChemicalProductHelper) && m.Name == "SetPurityFeature") == localized,
            stage + " only installs grade ownership and labeler price hooks after localization is ready");
        foreach (var target in targets)
        {
            var p = Harmony.GetPatchInfo(target);
            var hooks = p.Prefixes.Concat(p.Postfixes).Concat(p.Transpilers).Concat(p.Finalizers)
                .Where(h => h.owner == Owner).Select(h => h.PatchMethod.DeclaringType.Name + "." + h.PatchMethod.Name);
            Console.WriteLine(string.Join("\t", "TARGET", stage, target.DeclaringType.FullName, target.Name,
                string.Join(",", target.GetParameters().Select(a => a.ParameterType.ToString())),
                string.Join(",", hooks)));
        }
    }

    private static int AuditLifecycle(string language, Harmony harmony, Assembly mod, IMod entry, Action loadAssets)
    {
        Snapshot("menu", harmony, mod);
        Ready = false;
        var difficulty = AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied");
        Action enter = () => difficulty.Invoke(null, new object[] { "normal" });
        Action inventory = () => ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
        enter();
        Snapshot("difficulty", harmony, mod);
        inventory();
        Snapshot("inventory", harmony, mod);
        Ready = true;
        SelectLanguage(language);
        localeRetry?.Invoke();
        loadAssets();
        Snapshot("localized", harmony, mod);
        var complete = new HashSet<MethodBase>(harmony.GetPatchedMethods());
        entry.OnDisable();
        harmony.UnpatchAll(Owner);
        Snapshot("disabled", harmony, mod);
        harmony.PatchAll(mod);
        entry.OnEnable();
        Snapshot("reenabled-menu", harmony, mod);
        enter();
        inventory();
        loadAssets();
        Snapshot("reenabled-session", harmony, mod);
        Check(complete.SetEquals(harmony.GetPatchedMethods()), "Restored the same target signatures after re-enable");
        return 0;
    }
}
