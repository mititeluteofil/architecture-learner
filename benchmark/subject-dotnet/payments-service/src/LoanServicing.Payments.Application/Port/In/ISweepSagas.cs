namespace LoanServicing.Payments.Application.Port.In;

/// <summary>The saga sweeper's job: acts on sagas whose deadline passed (resend, or give up).</summary>
public interface ISweepSagas
{
    /// <summary>Returns how many sagas were acted on.</summary>
    int Sweep();
}
