namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>
/// Entry point. It is a namespaced class, not top-level statements, so that it does not clash with loan-service's
/// global <c>Program</c> where the system test has both applications in one process.
/// </summary>
public static class Program
{
    public static void Main(string[] args) => PaymentsServiceApplication.Build(args).Run();
}
