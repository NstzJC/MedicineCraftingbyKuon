namespace MedicineCraftingbyKuon
{
    internal static partial class ItemFactories
    {
        static partial void RegisterLegacyFactories(ModItemDirectory directory);

        internal static void Register(ModItemDirectory directory)
        {
            if (!directory.Has(MedicineCatalog.Chip)) directory.Add(MedicineCatalog.Chip, CertificationSupplies.CreateChip);
            if (!directory.Has(MedicineCatalog.Centrifuge)) directory.Add(MedicineCatalog.Centrifuge, Centrifuge.Create);
            foreach (var issuer in MedicineCatalog.Issuers)
            {
                if (directory.Has(issuer.Plate)) continue;
                // The published November alias checks the identity of the Carmicheal factory.
                directory.Add(issuer.Plate, issuer.Id == MedicineCatalog.Carmicheal
                    ? CreateCarmichealPlate : () => CompanyPlates.Create(issuer.Id));
            }
            if (!directory.Has(MedicineCatalog.Certifier))
            {
                directory.Add(MedicineCatalog.Certifier, CertificateMachine.Create);
            }
            RegisterLegacyFactories(directory);
        }

        internal static GameItem CreateCarmichealPlate() => CompanyPlates.Create(MedicineCatalog.Carmicheal);
    }
}
