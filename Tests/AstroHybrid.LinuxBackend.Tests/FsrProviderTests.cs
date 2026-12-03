using System;
using System.IO;
using AstroHybrid.App.Avalonia.Services;

internal static class FsrProviderTests
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("astrohybrid-fsr-test-");
        try
        {
            var backend = new Backend(root.FullName);
            Check(backend, fsr3: false, fsr4: false);

            var fsr3 = Directory.CreateDirectory(Path.Combine(backend.HybridDirectory, "fsr3"));
            var fsr4 = Directory.CreateDirectory(Path.Combine(backend.HybridDirectory, "fsr4"));
            Check(backend, fsr3: false, fsr4: false);

            var loader = Path.Combine(fsr4.FullName, "libamd_fidelityfx_loader_vk.so");
            var provider = Path.Combine(fsr4.FullName, "libamd_fidelityfx_upscaler_vk.so");
            File.WriteAllText(loader, "");
            Check(backend, fsr3: false, fsr4: false);
            File.Delete(loader);
            File.WriteAllText(provider, "");
            Check(backend, fsr3: false, fsr4: false);

            File.WriteAllText(loader, "");
            Check(backend, fsr3: false, fsr4: true);
            File.WriteAllText(Path.Combine(fsr3.FullName, "libamd_fidelityfx_fsr3_vk.so"), "");
            Check(backend, fsr3: true, fsr4: true);
            File.Delete(provider);
            Check(backend, fsr3: true, fsr4: false);
        }
        finally
        {
            root.Delete(recursive: true);
        }
        Console.WriteLine("FSR provider layout and fallback checks passed.");
    }

    private static void Check(Backend backend, bool fsr3, bool fsr4)
    {
        if (backend.Fsr3ProviderReady != fsr3 || backend.InstalledFsr("fsr3") != (fsr3 ? "fsr3" : null))
            throw new InvalidOperationException($"Incorrect FSR 3.1 selection with provider installed={fsr3}.");
        if (backend.Fsr4ProviderReady != fsr4 || backend.InstalledFsr("fsr4") != (fsr4 ? "fsr4" : null))
            throw new InvalidOperationException($"Incorrect FSR 4.1.2 selection with provider installed={fsr4}.");
        if (backend.InstalledFsr(null) != null || backend.InstalledFsr("") != null || backend.InstalledFsr("invalid") != null)
            throw new InvalidOperationException("An unspecified or unknown FSR mode should defer to the game.");
    }
}
