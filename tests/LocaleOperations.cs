using System;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

// Replace the scene's producers, keeping the game's real handle validity/version,
// completion, status and result accessors. Each language runs in fresh game Mono.
public static class LocaleOperations
{
    private sealed class Operation<T> : AsyncOperationBase<T>
    {
        protected override void Execute() { }
        public AsyncOperationHandle<T> For(bool ready, T result)
        {
            var type = typeof(AsyncOperationBase<T>);
            AccessTools.Field(type, "m_Status").SetValue(this, ready ? AsyncOperationStatus.Succeeded : AsyncOperationStatus.None);
            Result = result;
            return (AsyncOperationHandle<T>)AccessTools.Property(type, "Handle").GetValue(this);
        }
        public void Invalidate()
        {
            var version = AccessTools.Field(typeof(AsyncOperationBase<T>), "m_Version");
            version.SetValue(this, (int)version.GetValue(this) + 1);
        }
    }

    private static Operation<LocalizationSettings> initialization = new Operation<LocalizationSettings>();
    private static readonly Operation<StringTable> mechanic = new Operation<StringTable>();
    private static readonly Operation<StringTable> items = new Operation<StringTable>();
    private static readonly StringTable strings = MakeTable();
    public static bool TablesReady = true;

    private static StringTable MakeTable()
    {
        var result = (StringTable)FormatterServices.GetUninitializedObject(typeof(StringTable));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(result, new IntPtr(3));
        // 1.0.1 Liquid.InitLiquid queries optional mechanic keys before using its fallback.
        var shared = (SharedTableData)FormatterServices.GetUninitializedObject(typeof(SharedTableData));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(shared, new IntPtr(4));
        foreach (var name in new[] { "m_KeyDictionary", "m_Entries" })
        {
            var field = AccessTools.Field(typeof(SharedTableData), name);
            field.SetValue(shared, Activator.CreateInstance(field.FieldType));
        }
        AccessTools.Field(typeof(LocalizationTable), "m_SharedData").SetValue(result, shared);
        return result;
    }
    public static AsyncOperationHandle<LocalizationSettings> Initialization() =>
        initialization.For(WaterQualityChecks.Ready, null);
    public static object Table(TableReference reference) => reference.TableCollectionName switch
    {
        "Mechanic" => mechanic.For(true, strings),
        "Item" => items.For(TablesReady, strings),
        _ => throw new ArgumentException("Unexpected chemistry table: " + reference)
    };
    public static bool Replace()
    {
        var old = Initialization();
        initialization.Invalidate();
        initialization = new Operation<LocalizationSettings>();
        return !old.IsValid() && old.IsDone && Initialization().IsValid();
    }
}
