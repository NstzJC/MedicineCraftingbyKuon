using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MedicineCraftingbyKuon
{
    internal static class PublishedItems
    {
        internal const string OldMaster = "PE_pharma_certificate_2026_11_07";
        internal const string OldMachine = "PE_pharma_certifier_2026_11_07";
        internal const string OldPoorFeature = "PE_forged_pharma_certificate_2026_11_07";
        internal const string Note = "handnote", Bottle = "mini_bottle";
        private static readonly Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [November2026Save.CraftedInjector] = MedicineCatalog.Immunivax,
            [OldMaster] = MedicineCatalog.CarmichealPlate, [OldMachine] = MedicineCatalog.Certifier,
            ["PE_book_2"] = Note, ["PE_book_3"] = Note, ["PE_book_4"] = Note, ["PE_oxymo_formula"] = Note,
            ["PE_raw_pe_antibiotic"] = Bottle, ["PE_raw_pe_salve"] = Bottle, ["PE_raw_synaprest"] = Bottle,
            ["PE_raw_pe_immunivax"] = Bottle, ["PE_raw_pe_oxymo"] = Bottle,
            ["PE_reducing_agent"] = Bottle, ["PE_caffeine_solution"] = Bottle,
            ["PE_stabilizer_solution"] = Bottle, ["PE_fanta_solution"] = Bottle, ["PE_fat_solution"] = Bottle
        };
        // Decode replaces every saved tag. Only the actual factory can attest which directory supplied this object.
        private static readonly ConditionalWeakTable<GameItem, string> created = new ConditionalWeakTable<GameItem, string>();
        private static readonly Dictionary<string, Func<GameItem>> factories = new Dictionary<string, Func<GameItem>>();
        private static WeakReference<ModItemDirectory> active;

        internal static void Register(ModItemDirectory directory)
        {
            active = new WeakReference<ModItemDirectory>(directory);
            foreach (var pair in aliases)
            {
                string old = pair.Key, target = pair.Value;
                if (!factories.TryGetValue(old, out var factory))
                    factories.Add(old, factory = () =>
                    {
                        var item = old == OldMachine ? CertificateMachine.Create() : old == OldMaster ?
                            ItemFactories.CreateCarmichealPlate() : DirectoryMaster.Create<GameItem>(target);
                        if (item != null) created.Add(item, old);
                        return item;
                    });
                if (!directory.Has(old)) directory.Add(old, factory);
            }
        }

        internal static bool IsOwned(GameItem item) =>
            created.TryGetValue(item, out var id) && id == item.identifier;

        internal static string Canonical(string id)
        {
            if (id == null || !aliases.TryGetValue(id, out var target) || active == null || !active.TryGetTarget(out var directory) ||
                !directory.factoryDictionary.TryGetValue(id, out var source) || source != factories[id]) return id;
            if (id == OldMaster || id == OldMachine)
            {
                Func<GameItem> own = id == OldMaster ? ItemFactories.CreateCarmichealPlate : CertificateMachine.Create;
                if (!directory.factoryDictionary.TryGetValue(target, out var current) || current != own) return id;
            }
            return target;
        }

        internal static bool IsAlias(string id) => id != null && aliases.ContainsKey(id);
        internal static bool IsNote(string id) => id != null && aliases.TryGetValue(id, out var target) && target == Note;
        internal static bool IsBottle(string id) => id != null && aliases.TryGetValue(id, out var target) && target == Bottle;

        internal static void ClearTag(GameItem item, string key)
        {
            item.state.dict.Remove(key);
            item.modifiedState.dict.Remove(key);
        }

        internal static void Rename(GameItem item, string target)
        {
            item.identifier = target;
            item.identifierName = TagSystem.StringToDisplayString(target);
        }

        internal static void MigrateFeature(GameItem item)
        {
            foreach (var feature in item.itemFeatures)
            {
                if (feature?.category != SaveKeys.FeatureCategory) continue;
                if (feature.identifier == OldPoorFeature) feature.identifier = SaveKeys.PoorFeature;
                if (feature.realCondition?.category == SaveKeys.FeatureCategory && feature.realCondition.identifier == OldPoorFeature)
                    feature.realCondition.identifier = SaveKeys.PoorFeature;
                if (feature.fakeCondition?.category == SaveKeys.FeatureCategory && feature.fakeCondition.identifier == OldPoorFeature)
                    feature.fakeCondition.identifier = SaveKeys.PoorFeature;
            }
        }
    }
}
