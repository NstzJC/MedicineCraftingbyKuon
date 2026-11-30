namespace MedicineCraftingbyKuon
{
    // Other mods can keep querying the public entry points with the former product ID.
    internal static class PublicRecipeIds
    {
        internal static string Canonical(string id) => id == "PE_immunivax" ? MedicineCatalog.Immunivax : id;
    }
}
