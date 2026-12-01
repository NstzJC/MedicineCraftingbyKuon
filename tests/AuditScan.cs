using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using HarmonyLib;

public static partial class WaterQualityChecks
{
    private static int VerifyScannerHost()
    {
        var source = typeof(ModLoader).Assembly;
        string expected = Path.Combine(GameDataFolder, "Managed", "Assembly-CSharp.dll");
        Check(string.Equals(Path.GetFullPath(source.Location), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase),
            "Scanner executed directly from the installed Assembly-CSharp.dll");
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(expected))
            Console.WriteLine("Scanner SHA256 " + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant());
        Console.WriteLine("Scanner MVID " + source.ManifestModule.ModuleVersionId);
        Check(!Harmony.GetAllPatchedMethods().Any(), "No Harmony patches installed in the scanner process");
        return 0;
    }
}
