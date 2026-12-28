using System.Runtime.InteropServices;

namespace Hearth.Core;

// The Microsoft Store version can't let browsers see its files and registry keys, so the extension can't reach it.
// It counts apps only, hides everything about websites, and keeps its history in the package's own folder.
public static partial class Edition
{
    const string StorePackage = "MohammadSiam.HearthScreenTime_";

    // The package's family name, or null for the plain .exe version.
    public static string? Family { get; } = ReadFamily();

    // The tests draw the Store version's pages without its package.
    public static bool IsStore { get; } = Family?.StartsWith(StorePackage, StringComparison.OrdinalIgnoreCase) == true
        || Environment.GetEnvironmentVariable("HEARTH_TEST_STORE") == "1";

    // Windows never backs this folder up, and removes it with the app.
    public static string? DataFolder(string localAppData) =>
        Family?.StartsWith(StorePackage, StringComparison.OrdinalIgnoreCase) == true ? Path.Combine(localAppData, "Packages", Family, "LocalCache", "Hearth") : null;

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int GetCurrentPackageFamilyName(ref uint length, char* name);

    static unsafe string? ReadFamily()
    {
        if (!OperatingSystem.IsWindows()) return null;
        uint length = 256;
        var name = stackalloc char[(int)length];
        return GetCurrentPackageFamilyName(ref length, name) == 0 ? new string(name) : null;
    }
}
