using System.Text.Json.Nodes;

namespace LoanServicing.PaymentsBootstrap.Tests.Contract;

/// <summary>Reads the shared Pact files in <c>contracts/pact</c> the way a consumer does: the example side of a body.</summary>
internal static class PactFiles
{
    internal static string Path(string file) =>
        System.IO.Path.Combine(AppContext.BaseDirectory, "contracts", "pact", file);

    private static JsonNode Interaction(string file, string description) =>
        JsonNode.Parse(File.ReadAllText(Path(file)))!["interactions"]!.AsArray()
            .First(i => i!["description"]!.GetValue<string>() == description)!;

    /// <summary>The example message body of a message interaction, as the consumer sees it.</summary>
    internal static JsonObject ExampleMessage(string file, string description) =>
        (JsonObject)Interaction(file, description)["contents"]!["content"]!.DeepClone();

    internal static string Topic(string file, string description) =>
        Interaction(file, description)["metadata"]!["topic"]!.GetValue<string>();
}
