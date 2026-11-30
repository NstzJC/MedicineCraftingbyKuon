namespace MedicineCraftingbyKuon
{
    internal static partial class ItemFactories
    {
        static partial void RegisterLegacyFactories(ModItemDirectory directory);

        internal static void Register(ModItemDirectory directory)
        {
            if (!directory.Has(CertificationSupplies.ChipId)) directory.Add(CertificationSupplies.ChipId, CertificationSupplies.CreateChip);
            if (!directory.Has(Centrifuge.Id)) directory.Add(Centrifuge.Id, Centrifuge.Create);
            RegisterLegacyFactories(directory);
            if (!directory.Has(MedicineCatalog.CarmichealPlate))
            {
                directory.Add(MedicineCatalog.CarmichealPlate, () => CompanyPlates.Create(CompanyPlates.Carmicheal));
            }
            if (!directory.Has(CompanyPlates.PastelPlate))
                directory.Add(CompanyPlates.PastelPlate, () => CompanyPlates.Create(CompanyPlates.Pastel));
            if (!directory.Has(MedicineCatalog.Certifier))
            {
                directory.Add(MedicineCatalog.Certifier, CertificateMachine.Create);
            }
        }
    }
}
