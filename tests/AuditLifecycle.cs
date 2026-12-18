using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    public static string AuditProfileRoot;
    private static HashSet<(MethodBase Target, string Kind, MethodInfo Callback)> Snapshot(
        string stage, Harmony harmony, Assembly mod, HashSet<(FieldInfo, Delegate)> firstSubscriptions)
    {
        var targets = harmony.GetPatchedMethods().OrderBy(m => m.FullDescription()).ToArray();
        var fields = typeof(ModHook).GetFields(AccessTools.all)
            .Where(f => f.IsStatic && typeof(Delegate).IsAssignableFrom(f.FieldType));
        var bindings = fields.SelectMany(f => (((Delegate)f.GetValue(null))?.GetInvocationList() ?? Array.Empty<Delegate>())
            .Where(d => d.Method.Module.Assembly == mod).Select(d => (Field: f, Handler: d))).ToArray();
        var subscriptions = bindings.Select(b => b.Field.Name + "=" + b.Handler.Method.DeclaringType.Name + "." + b.Handler.Method.Name)
            .OrderBy(s => s).ToArray();
        Console.WriteLine("STAGE\t" + WantedLocale + "\t" + stage + "\t" + targets.Length + "\t" + subscriptions.Length);
        Console.WriteLine("EVENTS\t" + stage + "\t" + string.Join(",", subscriptions));
        var patches = new HashSet<(MethodBase Target, string Kind, MethodInfo Callback)>();
        if (stage == "disabled")
        {
            Check(targets.Length == 0 && bindings.Length == 0, "Disable clears all owned patches and ModHook subscriptions");
            return patches;
        }
        Check(bindings.Select(b => (b.Field, b.Handler.Method)).Distinct().Count() == bindings.Length,
            stage + " has no duplicate event callbacks");
        if (stage == "menu")
        {
            foreach (var required in new[] {
                "OnModItemDirectoryInit=ItemFactories.Register", "OnModAssetsLoaded=Entry.AssetsLoaded",
                "OnDifficultyApplied=Entry.DifficultyApplied", "OnNewGameStarted=Entry.NewGame",
                "OnGameLoadedNormal=SessionItems.RememberSavedFeatures", "OnGameLoadedLate=Entry.OnSessionReady",
                "OnModConfigApplied=MachineMotion.ConfigApplied", "OnModConfigApplied=MachineModuleSettings.Applied",
                "OnModConfigApplied=MedicinePuritySettings.Applied", "OnModConfigApplied=CertificationSettings.Applied",
                "OnModConfigApplied=ReactionYieldSettings.Applied" })
                Check(subscriptions.Contains(required), "Required subscription " + required);
            firstSubscriptions.UnionWith(bindings);
        }
        else Check(firstSubscriptions.SetEquals(bindings), stage + " preserves the full event and delegate set");

        foreach (var target in targets)
        {
            var p = Harmony.GetPatchInfo(target);
            var hooks = new List<string>();
            void Record(string kind, IEnumerable<Patch> entries)
            {
                foreach (var patch in entries.Where(h => h.owner == Owner))
                {
                    var method = patch.PatchMethod;
                    if (!patches.Add((target, kind, method)))
                        throw new Exception(stage + " duplicate " + kind + " " + method.FullDescription() + " on " + target.FullDescription());
                    hooks.Add(method.DeclaringType.Name + "." + method.Name);
                }
            }
            Record("Prefix", p.Prefixes);
            Record("Postfix", p.Postfixes);
            Record("Transpiler", p.Transpilers);
            Record("Finalizer", p.Finalizers);
            Console.WriteLine(string.Join("\t", "TARGET", stage, target.DeclaringType.FullName, target.Name,
                string.Join(",", target.GetParameters().Select(a => a.ParameterType.ToString())),
                string.Join(",", hooks)));
        }
        bool localized = stage == "localized" || stage == "reenabled-session";
        bool inventory = stage == "inventory" || localized;
        bool inGame = stage == "difficulty" || inventory;
        void Require(Type type, string name, string kind, bool expected)
        {
            Check(patches.Any(p => p.Target.DeclaringType == type && p.Target.Name == name && p.Kind == kind) == expected,
                stage + " " + type.Name + "." + name + " " + kind + " expected=" + expected);
        }
        Require(typeof(ModConfigWindow), "Open", "Postfix", true);
        Require(typeof(NetworkUpgrade), "InitUpgradeDict", "Postfix", true);
        Require(typeof(GameItem), "MayStack", "Postfix", inGame);
        Require(typeof(StoreClient), "IsClientRefusingItem", "Prefix", inGame);
        Require(typeof(ChemicalHelper), "HandleMicrobeHeat", "Prefix", inGame);
        Require(typeof(ChemicalHelper), "HandleMicrobeHeat", "Postfix", inGame);
        // A guard on a target must never hide a missing filter on the same method.
        void Exchange(string name, Type[] signature, string kind, string handler)
        {
            var target = AccessTools.DeclaredMethod(typeof(ExchangeBarter), name, signature);
            var callback = AccessTools.DeclaredMethod(mod.GetType(ModId + "." + handler, true), kind);
            Check(target != null && callback != null && patches.Contains((target, kind, callback)) == inventory,
                stage + " ExchangeBarter." + name + " " + handler + "." + kind + " expected=" + inventory);
        }
        Exchange("GetRequiredItems", Type.EmptyTypes, "Transpiler", "ImmunivaxBarter");
        Exchange("GetRequiredItems", Type.EmptyTypes, "Prefix", "ImmunivaxPreviewGuard");
        var flag = new[] { typeof(bool) };
        if (AccessTools.DeclaredMethod(typeof(ExchangeBarter), "FindPayment", flag) != null)
        {
            Exchange("FindPayment", flag, "Transpiler", "ImmunivaxBarter");
            Exchange("CanPay", flag, "Prefix", "ImmunivaxPaymentGuard");
            Exchange("TryAccept", flag, "Prefix", "ImmunivaxPaymentGuard");
        }
        else
        {
            Exchange("CanAccept", Type.EmptyTypes, "Prefix", "ImmunivaxPaymentGuard");
            Exchange("Accept", Type.EmptyTypes, "Prefix", "ImmunivaxPaymentGuard");
        }
        Require(typeof(ChemFinisherRecipe), "CanOutput", "Prefix", localized);
        Require(typeof(LabelerElement), "CreateOptionList", "Transpiler", localized);
        Require(typeof(ChemicalProductHelper), "SetPurityFeature", "Postfix", localized);
        return patches;
    }

    private static int AuditLifecycle(string language, Harmony harmony, Assembly mod, IMod entry, Action loadAssets)
    {
        var subscriptions = new HashSet<(FieldInfo, Delegate)>();
        var menu = Snapshot("menu", harmony, mod, subscriptions);
        entry.OnEnable();
        Check(menu.SetEquals(Snapshot("repeat-menu", harmony, mod, subscriptions)), "Repeated enable leaves menu hooks unchanged");
        Ready = false;
        var difficulty = AccessTools.Method(typeof(ModHook), "FireOnDifficultyApplied");
        Action enter = () => difficulty.Invoke(null, new object[] { "normal" });
        Action inventory = () => ((Action)AccessTools.Field(typeof(ModHook), "OnGameLoadedLate").GetValue(null))();
        enter();
        Snapshot("difficulty", harmony, mod, subscriptions);
        inventory();
        Snapshot("inventory", harmony, mod, subscriptions);
        Ready = true;
        SelectLanguage(language);
        localeRetry?.Invoke();
        loadAssets();
        var complete = Snapshot("localized", harmony, mod, subscriptions);
        entry.OnDisable();
        harmony.UnpatchAll(Owner);
        Snapshot("disabled", harmony, mod, subscriptions);
        harmony.PatchAll(mod);
        entry.OnEnable();
        Check(menu.SetEquals(Snapshot("reenabled-menu", harmony, mod, subscriptions)), "Re-enabled menu restores its original hooks");
        enter();
        inventory();
        loadAssets();
        Check(complete.SetEquals(Snapshot("reenabled-session", harmony, mod, subscriptions)),
            "Restored the same target signatures, hook kinds and callbacks after re-enable");
        return 0;
    }
}
