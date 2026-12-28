using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace LogixToolbox.Engine;

// Offline, opt-in organizer. Preview never copies project files. Copy never moves or
// modifies originals. ACD names are inferred only from filenames, NOT binary internals.
internal static class BackupOrganizer
{
    private static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase)
        { ".ACD", ".L5X", ".L5K" };
    private sealed record Item(string Source, string OriginalPath, string Plc, string Confidence,
        string Reason, string Date, string DateSource, string Hash, string RelativeDestination, long Bytes);
    private static string SafeName(string value)
    {
        var clean = Regex.Replace(value.Trim(), @"[^\p{L}\p{N} _.-]", "_").Trim(' ', '.');
        clean = Regex.Replace(clean, @"\s+", " ");
        if (string.IsNullOrWhiteSpace(clean) || clean is "." or "..")
            throw new InvalidOperationException("A valid site name is required.");
        return clean.Length <= 70 ? clean : clean[..70];
    }
    private static string SafePlc(string name)
    {
        var clean = Regex.Replace(name.Trim(), @"[^\p{L}\p{N}_-]", "_").Trim('_', '.', ' ');
        if (clean.Length > 65) clean = clean[..65];
        return clean.Length >= 3 ? clean : "Unknown";
    }
    private static string HashFile(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    private static (string name, string confidence, string reason) Identify(string file)
    {
        var ext = Path.GetExtension(file);
        if (ext.Equals(".L5X", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var reader = XmlReader.Create(file, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                    IgnoreWhitespace = true, IgnoreComments = true,
                    MaxCharactersInDocument = 200_000_000
                });
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element) continue;
                    if (reader.LocalName == "RSLogix5000Content")
                    {
                        var type = reader.GetAttribute("TargetType");
                        var name = reader.GetAttribute("TargetName");
                        if (type?.Equals("Controller", StringComparison.OrdinalIgnoreCase) == true &&
                            !string.IsNullOrWhiteSpace(name))
                        {
                            var sanitized = SafePlc(name);
                            if (sanitized != "Unknown")
                                return (sanitized, "High", "Controller TargetName in full L5X");
                        }
                    }
                    break;
                }
            }
            catch (XmlException) { }
            catch (InvalidOperationException) { }
        }
        // Filename-only estimates. Do not claim to know the identity inside an ACD.
        var stem = Path.GetFileNameWithoutExtension(file);
        stem = Regex.Replace(stem, @"(?i)(?:[ _.-]+(?:20\d{2}[-_.]?\d{2}[-_.]?\d{2}|\d{8}|v\d+|rev\d+|copy\d*|backup|final|old|new|latest))+$", "");
        var candidate = SafePlc(stem);
        if (candidate == "Unknown" ||
            Regex.IsMatch(candidate, @"(?i)^(?:backup|project|controller|program|untitled|copy|logix|test|plc|unknown)[_-]?\d*$"))
            return ("Unknown", "Unknown", "No trustworthy controller identity found");
        return (candidate, "Low", "Filename estimate only; confirm PLC identity");
    }
    private static (string date, string source) EstimateDate(string name, DateTime modified)
    {
        var match = Regex.Match(name, @"(?<!\d)(20\d{2})[-_.]?([01]\d)[-_.]?([0-3]\d)(?!\d)");
        if (match.Success && int.TryParse(match.Groups[1].Value, out var y) &&
            int.TryParse(match.Groups[2].Value, out var m) &&
            int.TryParse(match.Groups[3].Value, out var d))
        {
            try { return (new DateTime(y,m,d).ToString("yyyy-MM-dd"), "Filename (unverified)"); }
            catch (ArgumentOutOfRangeException) { }
        }
        return (modified.ToString("yyyy-MM-dd"), "Filesystem modified date (may reflect copying)");
    }
    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    internal static int Run(string action, string source, string destinationRoot, string site)
    {
        var copy = action == "organize-copy";
        if (action != "organize-preview" && !copy) throw new ArgumentException("Unknown organizer action.");
        source = Path.GetFullPath(source);
        destinationRoot = Path.GetFullPath(destinationRoot);
        var siteFolder = SafeName(site);
        if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "LPT1" }
            .Contains(siteFolder, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("This site name is reserved by Windows; choose another name.");
        if (!Directory.Exists(destinationRoot)) throw new DirectoryNotFoundException("Choose an existing output parent folder.");
        if (!Directory.Exists(source) && !File.Exists(source))
            throw new FileNotFoundException("Select a source folder, PLC file or ZIP backup.");
        var destSite = Path.Combine(destinationRoot, siteFolder);
        var sourceRoot = Directory.Exists(source) ? source : Path.GetDirectoryName(source)!;
        var sourceNormalized = Path.TrimEndingDirectorySeparator(sourceRoot) + Path.DirectorySeparatorChar;
        var destinationNormalized = Path.TrimEndingDirectorySeparator(destinationRoot) + Path.DirectorySeparatorChar;
        if (Directory.Exists(source) &&
            (destinationNormalized.StartsWith(sourceNormalized, StringComparison.OrdinalIgnoreCase) ||
             sourceNormalized.StartsWith(destinationNormalized, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Source and output folders must not contain one another. Choose a separate output location.");
        if (Directory.Exists(source) && File.Exists(Path.Combine(source, "_inventory.csv")))
            throw new InvalidOperationException("Select the original backup source, not an organizer output.");

        string? temp = null;
        try
        {
            string[] files;
            string displayRoot;
            if (Directory.Exists(source))
            {
                files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                    .Where(f => Supported.Contains(Path.GetExtension(f))).ToArray();
                displayRoot = source;
            }
            else if (Path.GetExtension(source).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                temp = Path.Combine(Path.GetTempPath(), "LogixToolbox-Archive-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                int count = 0;
                long total = 0;
                using var archive = ZipFile.OpenRead(source);
                foreach (var entry in archive.Entries)
                {
                    if (!Supported.Contains(Path.GetExtension(entry.Name))) continue;
                    if (++count > 10000) throw new InvalidOperationException("Archive has more than 10,000 PLC files.");
                    if (entry.Length > 2L * 1024 * 1024 * 1024 || (total += entry.Length) > 8L * 1024 * 1024 * 1024)
                        throw new InvalidOperationException("Archive exceeds the safe unpacking size limit.");
                    var rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    var full = Path.GetFullPath(Path.Combine(temp, rel));
                    if (!full.StartsWith(temp + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Unsafe ZIP path was rejected.");
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    entry.ExtractToFile(full, overwrite: false);
                }
                files = Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories).ToArray();
                displayRoot = temp;
            }
            else if (Supported.Contains(Path.GetExtension(source)))
            {
                files = [source];
                displayRoot = Path.GetDirectoryName(source)!;
            }
            else throw new InvalidOperationException("Use a folder, a .zip backup, or an .ACD/.L5X/.L5K file.");

            files = files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
            if (files.Length == 0) throw new InvalidOperationException("No ACD, L5X or L5K files found.");
            var items = new List<Item>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var original = Path.GetRelativePath(displayRoot, f);
                var (name, confidence, reason) = Identify(f);
                var (date, dateSource) = EstimateDate(Path.GetFileName(f), File.GetLastWriteTime(f));
                var hash = HashFile(f);
                var filename = SafeName(Path.GetFileNameWithoutExtension(f)) + Path.GetExtension(f).ToUpperInvariant();
                var folder = Path.Combine(name, date[..4], date);
                var rel = Path.Combine(folder, filename);
                // Preserve separate files even when they have the same name.
                if (!used.Add(rel))
                {
                    rel = Path.Combine(folder, SafeName(Path.GetFileNameWithoutExtension(f)) +
                        "_" + hash[..12] + Path.GetExtension(f).ToUpperInvariant());
                    var suffix = 1;
                    while (!used.Add(rel))
                        rel = Path.Combine(folder, SafeName(Path.GetFileNameWithoutExtension(f)) +
                            "_" + hash[..12] + "_" + suffix++ + Path.GetExtension(f).ToUpperInvariant());
                }
                items.Add(new Item(f, original, name, confidence, reason, date, dateSource,
                    hash, rel, new FileInfo(f).Length));
            }

            var reportDir = Path.Combine(destSite, "_Reports");
            Directory.CreateDirectory(reportDir);
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            var csvPath = Path.Combine(reportDir, "Inventory_" + stamp + ".csv");
            var mdPath = Path.Combine(reportDir, "Organization_" + stamp + ".txt");
            var lines = new List<string>
            {
                "Site,Source,PLC,Confidence,Identification Evidence,Proposed Date,Date Evidence,SHA256,Bytes,Proposed Relative Destination"
            };
            lines.AddRange(items.Select(x => string.Join(",", new[]
            {
                Csv(site), Csv(x.OriginalPath), Csv(x.Plc), Csv(x.Confidence), Csv(x.Reason),
                Csv(x.Date), Csv(x.DateSource), Csv(x.Hash), x.Bytes.ToString(),
                Csv(Path.Combine(siteFolder,x.RelativeDestination))
            })));
            File.WriteAllLines(csvPath, lines, new UTF8Encoding(false));
            var grouped = items.GroupBy(i => i.Plc).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
            var report = new StringBuilder();
            report.AppendLine("# PLC Backup Organization Proposal");
            report.AppendLine();
            report.AppendLine("- Site: **" + site + "**");
            report.AppendLine("- Mode: **" + (copy ? "COPY PERFORMED" : "PREVIEW ONLY — project files not copied") + "**");
            report.AppendLine("- Original source: `" + source + "`");
            report.AppendLine("- Proposed root: `" + destSite + "`");
            report.AppendLine("- Files: " + items.Count + "; possible PLC groups: " + items.Select(x=>x.Plc).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            report.AppendLine("- Unknown identity files: " + items.Count(x=>x.Plc=="Unknown"));
            report.AppendLine("- Hashes: SHA-256. Matching hashes mean identical bytes; differing hashes do not establish logic changes.");
            report.AppendLine();
            report.AppendLine("## Proposed structure");
            foreach (var group in grouped)
            {
                report.AppendLine("- **" + group.Key + "** (" + group.Count() + " files)");
                foreach (var item in group.OrderBy(x=>x.Date).ThenBy(x=>x.RelativeDestination))
                    report.AppendLine("  - `" + item.RelativeDestination.Replace('\\','/') + "` — " + item.Confidence + " identity; date: " + item.DateSource);
            }
            report.AppendLine();
            report.AppendLine("## What needs review");
            report.AppendLine("- All filename-based PLC identities are estimates, **not verified ACD controller names**.");
            report.AppendLine("- The Unknown folder contains files without a usable name; these require engineering assignment.");
            report.AppendLine("- Dates from filenames and filesystem metadata are **not guaranteed actual logic change dates**.");
            report.AppendLine("- PLCs with the same names at different sites can be distinguished by site folder.");
            report.AppendLine("- Inventory.csv is the authoritative file-by-file mapping, including hashes and source relative paths.");
            report.AppendLine("- No ACD conversion, Rockwell SDK, or logic comparison was performed.");
            report.AppendLine();
            report.AppendLine("## Copy results");
            if (copy)
            {
                int copied=0, already=0;
                foreach (var item in items)
                {
                    var dest = Path.GetFullPath(Path.Combine(destSite, item.RelativeDestination));
                    if (!dest.StartsWith(destSite + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Invalid destination path.");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    if (File.Exists(dest))
                    {
                        if (HashFile(dest) != item.Hash)
                            throw new IOException("Destination collision with different content: " + dest);
                        already++;
                        continue;
                    }
                    File.Copy(item.Source, dest, overwrite:false);
                    if (HashFile(dest) != item.Hash) throw new IOException("Copied file checksum mismatch: " + dest);
                    copied++;
                }
                report.AppendLine("- Copied and hash-verified: " + copied);
                report.AppendLine("- Already present, hash matched: " + already);
                Console.WriteLine("Copied: " + copied + "; already present: " + already);
            }
            else report.AppendLine("No project files copied. Select Copy proposed structure to make organized copies.");
            File.WriteAllText(mdPath, report.ToString(), new UTF8Encoding(false));
            Console.WriteLine("Site: " + siteFolder);
            Console.WriteLine("Files indexed: " + items.Count + "; groups: " +
                items.Select(x=>x.Plc).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Console.WriteLine("Unknown PLC files: " + items.Count(x=>x.Plc=="Unknown"));
            Console.WriteLine("Inventory CSV: " + csvPath);
            Console.WriteLine("Organization report: " + mdPath);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Organizer failed: " + ex.Message);
            return 1;
        }
        finally
        {
            if (temp is not null)
            {
                try { Directory.Delete(temp, recursive:true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
