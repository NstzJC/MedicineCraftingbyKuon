namespace MedicineCraftingbyKuon
{
    internal static class MedicineItemAdapter
    {
        internal static string Field(GameItem item, string key) =>
            item.state.IsTag(key) ? item.state.dict[key].GetString() : null;
        internal static void Set(GameItem item, string key, string value)
        {
            if (string.IsNullOrEmpty(value)) item.DisableTag(key, skipValidate: true);
            else item.ModifyTag(key, t => t.Enable().SetString(value), skipValidate: true);
        }

        // A loose vanilla pill has no credentials, including before the factory/load callback.
        internal static string Credential(GameItem item, string key) =>
            key == SaveKeys.Isotope && !CertificationRules.CanCarryIsotope(item.identifier) ? null :
                CertificationRules.Credential(item.identifier, item.state.IsTag(SaveKeys.Origin), Field(item, key));
        internal static bool HasCredential(GameItem item, string key) => !string.IsNullOrEmpty(Credential(item, key));
        internal static DrugSnapshot ReadCredentials(GameItem item)
        {
            if (item?.state == null) return default;
            return new DrugSnapshot(item.identifier, true, item.state.IsTag(SaveKeys.Origin),
                Field(item, SaveKeys.Stamp), Field(item, SaveKeys.Isotope), Field(item, SaveKeys.Network));
        }

        // Vanilla TagSystem.Clone copies the dictionary but shares its mutable TagState values.
        internal static TagSystem CopyTags(TagSystem source)
        {
            var copy = new TagSystem();
            foreach (var pair in source.dict) copy.dict.Add(pair.Key, pair.Value.Clone());
            return copy;
        }
    }
}
