using System.IO.Compression;
using System.Xml.Linq;
using SkyCD.Native.Sqlite2.Build.Exceptions;

namespace SkyCD.Native.Sqlite2.Build;

internal static class PackageVerifier
{
    internal static void Run(string package, string? expectedVersion = null)
    {
        using var archive = ZipFile.OpenRead(package);
        var entries = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
        if (expectedVersion is not null)
        {
            using var metadata = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open();
            if (XDocument.Load(metadata).Descendants().Single(e => e.Name.LocalName == "version").Value != expectedVersion)
                throw new BuildToolException("package version does not match the published release");
        }
        if (entries.Any(e => e.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || e.Contains("sqlite-source", StringComparison.OrdinalIgnoreCase) || e.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            throw new BuildToolException("package contains a source archive or code");
        if (entries.Contains("lib/net8.0/SkyCD.Native.Sqlite2.dll"))
        {
            using var nuspec = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open();
            var metadata = XDocument.Load(nuspec);
            var description = metadata.Descendants().Single(e => e.Name.LocalName == "description").Value;
            var license = metadata.Descendants().Single(e => e.Name.LocalName == "license");
            if ((string?)license.Attribute("type") != "file" || license.Value != "PACKAGE-LICENSE.txt" || !entries.Contains(license.Value))
                throw new BuildToolException("package license file is missing or incorrectly declared");
            var packageLicense = ReadText(archive, license.Value);
            foreach (var notice in new[] { "licenses/LICENSE", "licenses/NOTICE.txt", "licenses/MinGW-Public-Domain.txt", "licenses/Zig-MIT.txt" })
                if (!entries.Contains(notice) || !packageLicense.Contains(ReadText(archive, notice).Trim(), StringComparison.Ordinal))
                    throw new BuildToolException($"package license file omits {notice}");
            foreach (var assembly in entries.Where(e => e.StartsWith("lib/net", StringComparison.Ordinal) && e.EndsWith("/SkyCD.Native.Sqlite2.dll", StringComparison.Ordinal)))
                if (!description.Contains(assembly.Split('/')[1][3..], StringComparison.Ordinal)) throw new BuildToolException("package description omits a supported .NET version");
            if (!description.Contains("Windows ARM64", StringComparison.Ordinal)) throw new BuildToolException("package description omits Windows ARM64");
            if (!description.Contains("Linux ARM64", StringComparison.Ordinal)) throw new BuildToolException("package description omits Linux ARM64");
            foreach (var rid in new[] { "win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64" })
                if (!entries.Any(e => e.StartsWith($"runtimes/{rid}/native/", StringComparison.Ordinal))) throw new BuildToolException($"missing runtime {rid}");
            foreach (var name in new[] { "buildTransitive/SkyCD.Native.Sqlite2.targets", "licenses/NOTICE.txt" })
                if (!entries.Contains(name)) throw new BuildToolException($"missing package entry {name}");
        }
        else if (!entries.Contains("tools/net10.0/any/SkyCD.Native.Sqlite2.Build.dll")) throw new BuildToolException("unexpected package type");
        if (!entries.Contains("README.md")) throw new BuildToolException("package README is missing");
        Console.WriteLine($"Verified {Path.GetFileName(package)}; no source ZIP is included.");
    }

    private static string ReadText(ZipArchive archive, string entry)
    {
        using var reader = new StreamReader(archive.GetEntry(entry)!.Open());
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
