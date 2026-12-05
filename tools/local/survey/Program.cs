using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Gatehouse.Hub;

// Reads every file of a folder with the reader of the hub and says, one line a file, which
// program wrote the file and whether the hub would read it. Nothing is written but that line.
var kind = args[0];
var folder = args[1];
var pattern = kind == "word" ? "*.docx" : "*.pdf";
var paths = File.Exists(folder) ? new List<string> { folder } : Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal).ToList();
foreach (var path in paths)
{
    byte[] bytes;
    try { bytes = File.ReadAllBytes(path); }
    catch (Exception e) { Console.WriteLine($"{Path.GetFileName(path)}\t?\tUNREADABLE\t0\t{e.GetType().Name}\t0"); continue; }

    var by = kind == "word" ? WordApplication(bytes) : PdfProducer(bytes);
    var watch = Stopwatch.StartNew();
    var (text, notRead) = await DocumentText.WithinAsync(
        () => kind == "word" ? DocumentText.OfWord(bytes, 50_000_000) : DocumentText.OfPdf(bytes, 50_000_000),
        TimeSpan.FromSeconds(20), CancellationToken.None);
    watch.Stop();
    var words = text is null ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    if (args.Length > 2 && text is not null) { Directory.CreateDirectory(args[2]); File.WriteAllText(Path.Combine(args[2], Path.GetFileName(path) + ".txt"), text); }
    Console.WriteLine(string.Join('\t', Path.GetFileName(path), by.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '), text is null ? "NOT READ" : (words == 0 ? "NO TEXT" : "READ"),
        text?.Length ?? 0, (notRead ?? "").Replace('\t', ' '), watch.ElapsedMilliseconds, bytes.Length, Process.GetCurrentProcess().PeakWorkingSet64 / (1024 * 1024)));
}

static string WordApplication(byte[] bytes)
{
    try
    {
        using var archive = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read);
        var entry = archive.Entries.FirstOrDefault(e => e.FullName.Equals("docProps/app.xml", StringComparison.OrdinalIgnoreCase));
        if (entry is null) { return "(no app.xml)"; }
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        var xml = reader.ReadToEnd();
        var app = Regex.Match(xml, @"<(?:\w+:)?Application>([^<]*)</").Groups[1].Value;
        var version = Regex.Match(xml, @"<(?:\w+:)?AppVersion>([^<]*)</").Groups[1].Value;
        return (app.Length == 0 ? "(no application)" : app) + " " + version;
    }
    catch (Exception e) { return "(not a zip: " + e.GetType().Name + ")"; }
}

static string PdfProducer(byte[] bytes)
{
    // What the file says in plain bytes of who wrote it. A file that packs this says nothing here.
    var latin = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 64 * 1024 * 1024));
    string Clean(string s) => Regex.Replace(s.Replace("\0", "").Replace("þÿ", ""), @"[^\x20-\x7e]", "").Trim();
    var found = new List<string>();
    foreach (var key in new[] { "Creator", "Producer" })
    {
        var m = Regex.Match(latin, "/" + key + @"\s*\(((?:[^()\\]|\\.){0,200})\)");
        if (m.Success) { found.Add(key + "=" + Clean(m.Groups[1].Value)); continue; }
        m = Regex.Match(latin, "/" + key + @"\s*<([0-9A-Fa-f\s]{4,400})>");
        if (m.Success)
        {
            var hex = Regex.Replace(m.Groups[1].Value, @"\s", "");
            var raw = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(2 * i, 2), 16)).ToArray();
            var s = raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF ? Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2) : Encoding.Latin1.GetString(raw);
            found.Add(key + "=" + Clean(s)); continue;
        }
        m = Regex.Match(latin, key == "Producer" ? @"<pdf:Producer>([^<]{0,200})<" : @"<xmp:CreatorTool>([^<]{0,200})<");
        if (m.Success) { found.Add(key + "=" + Clean(m.Groups[1].Value)); }
    }
    return found.Count == 0 ? "(not said in plain bytes)" : string.Join("; ", found);
}
