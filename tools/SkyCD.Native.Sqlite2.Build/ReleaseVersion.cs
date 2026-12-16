using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SkyCD.Native.Sqlite2.Build;

internal static class ReleaseVersion
{
    internal static string Next(IEnumerable<string> releases, string sqliteVersion)
    {
        if (!Regex.IsMatch(sqliteVersion, @"^\d+\.\d+\.\d+$") ||
            !int.TryParse(sqliteVersion.Replace(".", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var revision) || revision <= 0)
            throw new BuildToolException("SQLite version cannot be represented as an integer revision");
        var patches = releases.Where(version => !PublicationPolicy.IsPreview(version.Trim().TrimStart('v'))).Select(version => Regex.Match(version.Trim(), @"^v?0\.1\.(\d+)(?:\.\d+|-[0-9A-Za-z.\-]+)?$"))
            .Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
        var patch = patches.Length == 0 ? 0 : checked(patches.Max() + 1);
        return $"0.1.{patch}.{revision}";
    }

    internal static async Task Run(string root, string output, string eventName = "workflow_dispatch")
    {
        if (!PublicationPolicy.IsVersioned(eventName))
        {
            var run = Environment.GetEnvironmentVariable("GITHUB_RUN_ID");
            var attempt = Environment.GetEnvironmentVariable("GITHUB_RUN_ATTEMPT");
            var preview = run is null || attempt is null
                ? PublicationPolicy.PreviewVersion
                : $"{PublicationPolicy.PreviewVersion}.{run}.{attempt}";
            await File.AppendAllTextAsync(output, $"value={preview}\n");
            Console.WriteLine($"Preview package version: {preview}");
            return;
        }
        using var definition = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "native-source.json")));
        var source = definition.RootElement;
        var submodule = Path.Combine(root, source.GetProperty("path").GetString()!);
        var sqliteVersion = File.ReadAllText(Path.Combine(submodule, "VERSION")).Trim();
        if (sqliteVersion != source.GetProperty("version").GetString() ||
            await ProcessRunner.Run("git", ["-C", submodule, "rev-parse", "HEAD"], true) != source.GetProperty("commit").GetString())
            throw new BuildToolException("SQLite submodule does not match its pinned release metadata");
        var tags = await ProcessRunner.Run("git", ["tag", "--list", "v0.1.*"], true);
        var releases = tags.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        // A release can reach the registry before its Git tag is created.
        using var http = new HttpClient();
        using var response = await http.GetAsync("https://api.nuget.org/v3-flatcontainer/skycd.native.sqlite2/index.json");
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            response.EnsureSuccessStatusCode();
            using var index = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            releases.AddRange(index.RootElement.GetProperty("versions").EnumerateArray().Select(entry => entry.GetString()!));
        }
        var version = Next(releases, sqliteVersion);
        await File.AppendAllTextAsync(output, $"value={version}\n");
        Console.WriteLine($"Package version: {version}");
    }
}
