namespace LoanServicing.Payments.Adapter.Messaging.Tests;

/// <summary>Finds the repository's <c>contracts</c> directory from the test's output folder.</summary>
internal static class Contracts
{
    public static string Directory { get; } = Locate();

    private static string Locate()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"),
            "contracts");
    }
}
