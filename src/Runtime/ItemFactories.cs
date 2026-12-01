namespace MedicineCraftingbyKuon
{
    internal static partial class ItemFactories
    {
        static partial void RegisterLegacyFactories(ModItemDirectory directory);

        internal static void Register(ModItemDirectory directory)
        {
            if (!directory.Has(MedicineCatalog.Chip)) directory.Add(MedicineCatalog.Chip, CertificationSupplies.CreateChip);
            if (!directory.Has(MedicineCatalog.Centrifuge)) directory.Add(MedicineCatalog.Centrifuge, Centrifuge.Create);
            if (!directory.Has(MedicineCatalog.CarmichealPlate))
            {
                directory.Add(MedicineCatalog.CarmichealPlate, CreateCarmichealPlate);
            }
            if (!directory.Has(MedicineCatalog.PastelPlate))
                directory.Add(MedicineCatalog.PastelPlate, () => CompanyPlates.Create(MedicineCatalog.Pastel));
            if (!directory.Has(MedicineCatalog.Certifier))
            {
                directory.Add(MedicineCatalog.Certifier, CertificateMachine.Create);
            }
            RegisterLegacyFactories(directory);
        }

        internal static GameItem CreateCarmichealPlate() => CompanyPlates.Create(MedicineCatalog.Carmicheal);
    }
}
