using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LogixToolbox.Desktop;

// Stable reads only public stable releases. Beta reads only vX.Y.Z-beta.N
// prereleases. Never switch channels automatically.
internal static class ReleaseUpdater
{
    // Keep the original repo slug while a GitHub rename is pending. GitHub
    // redirects the old URL after renaming; accept the new asset path too.
    private const string Repository = "alexbooker77/ra-logix-designer-vcs-custom-tools";
    private const string RenamedRepository = "alexbooker77/control-logix-toolbox";
    private const string ChecksumName = "SHA256SUMS.txt";
    private const string SetupName = "ControlLogixToolbox-Setup-win-x64.exe";
    private const long MaximumInstallerSize = 250L * 1024 * 1024;
    private static readonly Uri ReleasesUri =
        new("https://api.github.com/repos/" + Repository + "/releases?per_page=100");

    public sealed record UpdateInfo(string Tag, Uri InstallerUrl, Uri ChecksumUrl);

    private static HttpClient CreateClient(bool checking = false)
    {
        var client = new HttpClient
        {
            Timeout = checking ? TimeSpan.FromSeconds(20) : TimeSpan.FromMinutes(8)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ControlLogixToolbox-Windows-Updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string InstalledTag => UpdateChannel.ReleaseTag;

    private static bool TryPreviewVersion(string tag, out Version core, out int sequence)
    {
        core = new Version(0, 0, 0);
        sequence = 0;
        var m = Regex.Match(tag, @"^v(\\d+)\\.(\\d+)\\.(\\d+)-preview\\.(\\d+)$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        if (!m.Success) return false;
        if (!Version.TryParse(m.Groups[1].Value + "." + m.Groups[2].Value + "." +
            m.Groups[3].Value, out var parsed) || parsed is null ||
            !int.TryParse(m.Groups[4].Value, out sequence)) return false;
        core = parsed;
        return true;
    }

    private static bool IsNewer(string candidateTag)
    {
        if (!TryPreviewVersion(candidateTag, out var candidate, out var candidateSeq))
            return false;
        if (!TryPreviewVersion(InstalledTag, out var installed, out var installedSeq))
            return true;
        var comparison = candidate.CompareTo(installed);
        return comparison > 0 || (comparison == 0 && candidateSeq > installedSeq);
    }

    private static UpdateInfo? ReadRelease(JsonElement root)
    {
        if (root.GetProperty("draft").GetBoolean() ||
            !root.GetProperty("prerelease").GetBoolean()) return null;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!IsNewer(tag)) return null;

        Uri? installer = null;
        Uri? checksum = null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString();
            var raw = asset.GetProperty("browser_download_url").GetString();
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com") continue;
            bool pathMatches = new[] { Repository, RenamedRepository }.Any(repo =>
                string.Equals(uri.AbsolutePath,
                    "/" + repo + "/releases/download/" + tag + "/" + name,
                    StringComparison.OrdinalIgnoreCase));
            if (!pathMatches) continue;
            if (name == SetupName) installer = uri;
            if (name == ChecksumName) checksum = uri;
        }
        return installer is not null && checksum is not null
            ? new UpdateInfo(tag, installer, checksum) : null;
    }

    public static async Task<UpdateInfo?> FindUpdateAsync(CancellationToken token = default)
    {
        using var client = CreateClient(checking: true);
        using var response = await client.GetAsync(ReleasesUri, token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        UpdateInfo? best = null;
        Version bestCore = new(0, 0, 0);
        int bestSeq = -1;
        foreach (var item in json.RootElement.EnumerateArray())
        {
            var update = ReadRelease(item);
            if (update is null || !TryPreviewVersion(update.Tag, out var core, out var sequence))
                continue;
            var cmp = core.CompareTo(bestCore);
            if (best is null || cmp > 0 || (cmp == 0 && sequence > bestSeq))
            {
                best = update;
                bestCore = core;
                bestSeq = sequence;
            }
        }
        return best;
    }

    public static async Task<string> DownloadVerifiedInstallerAsync(
        UpdateInfo update, CancellationToken token = default)
    {
        var directory = Path.Combine(Path.GetTempPath(), "LogixToolbox-" +
            "Update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, SetupName);
        try
        {
            using var client = CreateClient();
            var sums = await client.GetStringAsync(update.ChecksumUrl, token);
            string? expectedHash = null;
            foreach (var line in sums.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 &&
                    parts[1].TrimStart('*') == SetupName &&
                    parts[0].Length == 64 && parts[0].All(Uri.IsHexDigit))
                {
                    expectedHash = parts[0].ToLowerInvariant();
                    break;
                }
            }
            if (expectedHash is null)
                throw new InvalidOperationException("Installer SHA-256 checksum is missing or malformed.");

            using var response = await client.GetAsync(update.InstallerUrl,
                HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaximumInstallerSize)
                throw new InvalidOperationException("Installer exceeds the permitted maximum size.");

            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var output = new FileStream(destination,
                FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[128 * 1024];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, token)) != 0)
                {
                    total += read;
                    if (total > MaximumInstallerSize)
                        throw new InvalidOperationException("Installer exceeds the permitted maximum size.");
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                }
            }

            await using var verify = File.OpenRead(destination);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(verify, token))
                .ToLowerInvariant();
            if (!string.Equals(actual, expectedHash, StringComparison.Ordinal))
                throw new InvalidOperationException("Downloaded installer failed SHA-256 verification. No update was started.");
            return destination;
        }
        catch
        {
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    public static void LaunchInstaller(string verifiedInstallerPath)
    {
        var info = new ProcessStartInfo(verifiedInstallerPath)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(verifiedInstallerPath)!
        };
        if (Process.Start(info) is null)
            throw new InvalidOperationException("Windows could not launch the verified installer.");
    }
}
