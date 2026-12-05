using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;

namespace Harness;

/// dump <manifest.json> <map.json: url -> html file> <out.json>
/// Runs the real parser and chunker over the raw pages the indexer stored, the same way IndexRunner does.
public static class Dump
{
    public static int Run(string[] args)
    {
        var manifest = Manifest.Load(File.ReadAllText(args[1], Encoding.UTF8));
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(args[2], Encoding.UTF8))!;
        var all = new List<object>();
        var sectionsOut = new List<object>();
        var produced = new List<StandardsChunk>();
        foreach (var document in manifest.Documents)
        {
            var pages = new List<(string Url, bool List, bool Clauses)> { (document.Url, document.ListItemsAreRequirements, document.ClausesAreRequirements) };
            foreach (var page in document.Pages ?? []) pages.Add((page.Url, page.ListItemsAreRequirements, page.ClausesAreRequirements));
            var chunks = new List<StandardsChunk>();
            var sectionCount = 0;
            foreach (var (url, list, clauses) in pages)
            {
                var html = File.ReadAllText(map[url], Encoding.UTF8);
                var sections = PolicyHtmlParser.Parse(html, list, clauses);
                sectionCount += sections.Count;
                var pageChunks = Chunker.Chunk(document.Name, url, sections);
                chunks.AddRange(pageChunks);
                foreach (var s in sections)
                    sectionsOut.Add(new { document = document.Name, pageUrl = url, headingPath = s.HeadingPath, anchor = s.Anchor, bodyChars = s.Body.Length });
                foreach (var c in pageChunks)
                    all.Add(new { document = document.Name, type = document.Type, pageUrl = url, split = clauses ? "clauses" : list ? "list-items" : "heading", id = c.Id, title = c.Title, version = c.Version, body = c.Body, bodyChars = c.Body.Length });
            }
            produced.AddRange(chunks);
            Console.WriteLine($"{document.Name}: sections {sectionCount}, chunks {chunks.Count}, documentHash {IndexRunner.DocumentHash(chunks)[..16]}");
        }
        Console.WriteLine($"total chunks {produced.Count}");
        Console.WriteLine("snapshot " + StandardsSnapshot.ComputeId(produced.Select(c => (c.Id, c.Version))));
        File.WriteAllText(args[3], JsonSerializer.Serialize(new { chunks = all, sections = sectionsOut }, new JsonSerializerOptions { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), Encoding.UTF8);
        return 0;
    }
}
