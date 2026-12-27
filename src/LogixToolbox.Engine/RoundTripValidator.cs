using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using L5xploderLib;
using L5xploderLib.Services;

namespace LogixToolbox.Engine;

/// <summary>
/// Offline L5X source -> exploded folder -> rebuilt L5X comparison.
/// No controller downloads, SDK calls, or ACD verification are performed.
/// </summary>
internal static class RoundTripValidator
{
    private static readonly string[] ComponentNames =
    [
        "Controller", "Module", "Task", "Program", "Routine", "Rung",
        "Tag", "DataType", "AddOnInstructionDefinition", "Parameter",
        "Trend", "MotionGroup", "Axis", "EquipmentPhase"
    ];

    internal static int Run(string originalPath, string explodedFolder, string reportPath, string? existingRebuiltL5x = null)
    {
        originalPath = Path.GetFullPath(originalPath);
        explodedFolder = Path.GetFullPath(explodedFolder);
        reportPath = Path.GetFullPath(reportPath);
        if (existingRebuiltL5x is not null) existingRebuiltL5x = Path.GetFullPath(existingRebuiltL5x);

        if (!File.Exists(originalPath) ||
            !Path.GetExtension(originalPath).Equals(".L5X", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose an existing original .L5X file.");
        if (!Directory.Exists(explodedFolder) ||
            !File.Exists(Path.Combine(explodedFolder, "RSLogix5000Content", "export-options.yaml")))
            throw new InvalidOperationException("Choose a recognized exploded L5X project folder.");
        if (existingRebuiltL5x is not null && (!File.Exists(existingRebuiltL5x) ||
            !Path.GetExtension(existingRebuiltL5x).Equals(".L5X", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The newly rebuilt L5X does not exist.");
        if (!reportPath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The validation report must be a .txt file.");
        if (File.Exists(reportPath) || Directory.Exists(reportPath))
            throw new InvalidOperationException("The validation report already exists; choose a new filename.");
        if (!Directory.Exists(Path.GetDirectoryName(reportPath)))
            throw new DirectoryNotFoundException("The report destination folder does not exist.");

        var report = new StringBuilder();
        report.AppendLine("LOGIX TOOLBOX — L5X ROUND-TRIP VALIDATION");
        report.AppendLine("=======================================");
        report.AppendLine("Generated (UTC): " + DateTimeOffset.UtcNow.ToString("u"));
        report.AppendLine("Original L5X: " + originalPath);
        report.AppendLine("Exploded project: " + explodedFolder);
        report.AppendLine("Original SHA-256: " + Sha256(originalPath));
        report.AppendLine();

        // File manifest identifies exactly which exploded files were present at validation time.
        var files = Directory.GetFiles(explodedFolder, "*", SearchOption.AllDirectories)
            .OrderBy(p => Path.GetRelativePath(explodedFolder, p), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        report.AppendLine("EXPLODED FILE MANIFEST (" + files.Length + " files)");
        foreach (var file in files)
            report.AppendLine(Sha256(file) + "  " + Path.GetRelativePath(explodedFolder, file));
        report.AppendLine();

        var tempFolder = Path.Combine(Path.GetTempPath(), "LogixToolbox-Validation-" + Guid.NewGuid().ToString("N"));
        var rebuiltPath = existingRebuiltL5x ?? Path.Combine(tempFolder, "roundtrip.L5X");
        if (existingRebuiltL5x is null) Directory.CreateDirectory(tempFolder);
        try
        {
            if (existingRebuiltL5x is null)
            {
                report.AppendLine("CHECK: Rebuild L5X from exploded folder...");
                var persistence = PersistenceServiceFactory.Create(
                    explodedDir: explodedFolder,
                    options: L5xSerializationOptions.LoadFromFile(Paths.GetOptionsFilePath(explodedFolder))
                             ?? L5xSerializationOptions.DefaultOptions);
                L5xImploder.Implode(rebuiltPath, L5xDefaultConfig.DefaultConfig, persistence);
            }
            else
            {
                report.AppendLine("CHECK: Compare the already rebuilt output L5X (no second rebuild).");
                report.AppendLine("Rebuilt output: " + rebuiltPath);
            }

            if (!File.Exists(rebuiltPath) || new FileInfo(rebuiltPath).Length == 0)
                throw new InvalidOperationException("The exploded project did not reconstruct to a nonempty L5X.");

            report.AppendLine(existingRebuiltL5x is null ? "Temporary rebuild: PASS" : "Rebuilt output exists: PASS");
            report.AppendLine("Rebuilt SHA-256: " + Sha256(rebuiltPath));
            report.AppendLine();

            var original = ReadXml(originalPath);
            var rebuilt = ReadXml(rebuiltPath);
            if (original.Root is null || rebuilt.Root is null)
                throw new InvalidOperationException("One of the L5X documents has no XML root element.");
            if (original.Root.Name.LocalName != "RSLogix5000Content" ||
                rebuilt.Root.Name.LocalName != "RSLogix5000Content")
                throw new InvalidOperationException("Expected RSLogix5000Content XML root in both L5X documents.");

            report.AppendLine("PROJECT IDENTITY");
            foreach (var attribute in new[] { "TargetName", "TargetType", "SoftwareRevision", "SchemaRevision" })
                report.AppendLine(attribute + ": source=" +
                    (original.Root.Attribute(attribute)?.Value ?? "(not exported)") +
                    " | rebuilt=" + (rebuilt.Root.Attribute(attribute)?.Value ?? "(not exported)"));
            report.AppendLine();

            report.AppendLine("COMPONENT COUNTS (source / rebuilt)");
            var countsMatch = true;
            foreach (var elementName in ComponentNames)
            {
                var a = original.Descendants().Count(e => e.Name.LocalName == elementName);
                var b = rebuilt.Descendants().Count(e => e.Name.LocalName == elementName);
                if (a == 0 && b == 0) continue;
                if (a != b) countsMatch = false;
                report.AppendLine(elementName + ": " + a + " / " + b +
                    (a == b ? " [MATCH]" : " [DIFFERENT]"));
            }
            report.AppendLine();

            var differences = new List<string>();
            var totalDifferences = Compare(original.Root, rebuilt.Root, "/RSLogix5000Content", differences, 120);
            var identical = totalDifferences == 0 && countsMatch;
            report.AppendLine("SEMANTIC XML COMPARISON");
            report.AppendLine("XML comparison: " + (identical ? "MATCH" : "DIFFERENCES FOUND"));
            report.AppendLine("Differences: " + totalDifferences +
                (totalDifferences > differences.Count ? " (first " + differences.Count + " shown)" : ""));
            report.AppendLine("Attribute order, XML indentation and the export timestamp are ignored.");
            report.AppendLine("All other exported attributes, values and child ordering are checked.");
            foreach (var difference in differences) report.AppendLine("  - " + difference);
            report.AppendLine();

            var possiblyProtected = original.Descendants().Any(e =>
                e.Name.LocalName.Contains("Encoded", StringComparison.OrdinalIgnoreCase) ||
                e.Name.LocalName.Contains("Encrypted", StringComparison.OrdinalIgnoreCase) ||
                e.Name.LocalName.Contains("Signature", StringComparison.OrdinalIgnoreCase));
            report.AppendLine("LIMITATIONS AND REQUIRED REVIEWS");
            report.AppendLine(possiblyProtected
                ? "REVIEW: Encoded, encrypted or signed content was detected; internal protected logic cannot be independently verified."
                : "REVIEW: Source-protected logic and omitted proprietary content cannot be guaranteed detectable from an L5X export.");
            report.AppendLine("NOT RUN: Studio 5000 project import/Verify Project.");
            report.AppendLine("NOT RUN: Reconstructed ACD comparison, firmware compatibility or controller download.");
            report.AppendLine("NOT RUN: Functional equivalence / runtime or process safety tests.");
            report.AppendLine("Legacy dependency-bypass exports may have AOI ordering issues even if structural comparison passes.");
            report.AppendLine();

            report.AppendLine("RESULT: " + (identical
                ? "PASS — exported L5X structure matches after round-trip. Studio 5000/ACD checks are still REQUIRED."
                : "FAIL — exported L5X structure differs. Do not treat the rebuilt project as equivalent."));

            File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
            Console.WriteLine("Validation result: " + (identical ? "L5X round-trip MATCH (not ACD verified)" : "L5X differences found"));
            Console.WriteLine("Differences: " + totalDifferences);
            Console.WriteLine("Validation report: " + reportPath);
            return identical ? 0 : 3;
        }
        catch (Exception ex)
        {
            report.AppendLine();
            report.AppendLine("RESULT: FAILED — could not complete the round-trip validation.");
            report.AppendLine("Stage error: " + ex.GetType().Name + ": " + ex.Message);
            File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
            Console.Error.WriteLine("Validation failed: " + ex.Message);
            Console.Error.WriteLine("Validation report: " + reportPath);
            return 1;
        }
        finally
        {
            if (existingRebuiltL5x is null)
            {
                try { Directory.Delete(tempFolder, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static XDocument ReadXml(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = false,
            IgnoreWhitespace = true
        });
        return XDocument.Load(reader, LoadOptions.None);
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    // Keep the comparison strict, except for metadata that changes naturally on export.
    private static bool IgnoreAttribute(XAttribute a) =>
        a.Name.LocalName == "ExportDate";

    private static int Compare(XElement a, XElement b, string path,
        List<string> detail, int maxDetail)
    {
        int count = 0;
        void Difference(string text)
        {
            count++;
            if (detail.Count < maxDetail) detail.Add(path + " — " + text);
        }
        if (a.Name != b.Name)
        {
            Difference("element changed from " + a.Name + " to " + b.Name);
            return count;
        }

        var aa = a.Attributes().Where(x => !IgnoreAttribute(x))
            .ToDictionary(x => x.Name, x => x.Value);
        var ba = b.Attributes().Where(x => !IgnoreAttribute(x))
            .ToDictionary(x => x.Name, x => x.Value);
        foreach (var key in aa.Keys.Union(ba.Keys).OrderBy(x => x.ToString(), StringComparer.Ordinal))
        {
            aa.TryGetValue(key, out var left);
            ba.TryGetValue(key, out var right);
            if (left != right) Difference("attribute " + key.LocalName + " differs");
        }

        var textA = string.Concat(a.Nodes().OfType<XText>().Select(n => n.Value));
        var textB = string.Concat(b.Nodes().OfType<XText>().Select(n => n.Value));
        if (!string.Equals(textA, textB, StringComparison.Ordinal))
            Difference("text/logic content differs");

        var commentsA = a.Nodes().OfType<XComment>().Select(n => n.Value).ToArray();
        var commentsB = b.Nodes().OfType<XComment>().Select(n => n.Value).ToArray();
        if (!commentsA.SequenceEqual(commentsB, StringComparer.Ordinal))
            Difference("XML comments or documentation differ");

        var instructionsA = a.Nodes().OfType<XProcessingInstruction>()
            .Select(n => n.Target + ":" + n.Data).ToArray();
        var instructionsB = b.Nodes().OfType<XProcessingInstruction>()
            .Select(n => n.Target + ":" + n.Data).ToArray();
        if (!instructionsA.SequenceEqual(instructionsB, StringComparer.Ordinal))
            Difference("XML processing instructions differ");

        var childrenA = a.Elements().ToArray();
        var childrenB = b.Elements().ToArray();
        if (childrenA.Length != childrenB.Length)
            Difference("child element count " + childrenA.Length + " vs " + childrenB.Length);
        for (int i = 0; i < Math.Min(childrenA.Length, childrenB.Length); i++)
        {
            var name = childrenA[i].Name.LocalName;
            var identity = childrenA[i].Attribute("Name")?.Value ??
                           childrenA[i].Attribute("Number")?.Value ?? i.ToString();
            var childPath = path + "/" + name + "[" + identity + "]";
            count += Compare(childrenA[i], childrenB[i], childPath, detail, maxDetail);
        }
        return count;
    }
}
