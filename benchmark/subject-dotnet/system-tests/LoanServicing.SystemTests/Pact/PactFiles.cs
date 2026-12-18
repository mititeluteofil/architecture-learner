using System.Text.Json.Nodes;
using FluentAssertions;
using PactNet;

namespace LoanServicing.SystemTests.Pact;

/// <summary>
/// Consumer tests write their pacts to <c>bin/.../pacts</c>; each interaction is then compared, as JSON, with the one
/// committed in <c>contracts/pact</c>. The committed files are never written to.
/// </summary>
internal static class PactFiles
{
    private static readonly string OutputDir = Path.Combine(AppContext.BaseDirectory, "pacts");
    private static readonly HashSet<string> Cleaned = [];

    public static PactConfig Config() => new() { PactDir = OutputDir };

    /// <summary>Removes a stale generated pact once per run, so the file only holds this run's interactions.</summary>
    public static void Fresh(string fileName)
    {
        lock (Cleaned)
        {
            if (Cleaned.Add(fileName))
            {
                Directory.CreateDirectory(OutputDir);
                File.Delete(Path.Combine(OutputDir, GeneratedName(fileName)));
            }
        }
    }

    /// <summary>The generated interaction with this description equals the committed one.</summary>
    public static void AssertMatchesCommitted(string fileName, string description)
    {
        var generated = Find(Path.Combine(OutputDir, GeneratedName(fileName)), description);
        var committed = Find(RepoRoot.Path("contracts", "pact", fileName), description);
        JsonNode.DeepEquals(generated, committed).Should().BeTrue(
            "the interaction '{0}' must equal the committed pact.\nGenerated: {1}\nCommitted: {2}", description,
            generated.ToJsonString(), committed.ToJsonString());
    }

    // Pact names its file <consumer>-<provider>.json; the committed message pacts carry a "-messages" suffix.
    private static string GeneratedName(string committedName) => committedName.Replace("-messages.json", ".json");

    private static JsonNode Find(string path, string description) =>
        JsonNode.Parse(File.ReadAllText(path))!["interactions"]!.AsArray()
            .First(i => i!["description"]!.ToString() == description)!;
}
