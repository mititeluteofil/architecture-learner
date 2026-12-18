using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using static LoanServicing.PaymentsApplication.Port.Out.ILoanViews;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>The <c>loan_view</c> table (ADR-0022): a cache fed by loan events, never a source of decisions.</summary>
public sealed class JdbcLoanViews : ILoanViews
{
    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public JdbcLoanViews(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    public LoanView? Find(LoanId loanId)
    {
        ArgumentNullException.ThrowIfNull(loanId);
        List<LoanView> found = _jdbc.Query(
            "SELECT loan_id, currency, state FROM loan_view WHERE loan_id = @id",
            p => p.Set("id", loanId.Value),
            rs => new LoanView(
                new LoanId(Rows.Get<Guid>(rs, "loan_id")),
                Currency.GetInstance(Rows.Text(rs, "currency").Trim()),
                Rows.Text(rs, "state")));
        return found.Count == 0 ? null : found[0];
    }

    public bool Upsert(LoanId loanId, Currency? currency, string state)
    {
        ArgumentNullException.ThrowIfNull(loanId);
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        if (currency is not null)
        {
            return _jdbc.Update(
                """
                INSERT INTO loan_view (loan_id, currency, state, updated_at) VALUES (@id, @currency, @state, @now)
                ON CONFLICT (loan_id) DO UPDATE SET currency = EXCLUDED.currency, state = EXCLUDED.state,
                    updated_at = EXCLUDED.updated_at
                """,
                p => p.Set("id", loanId.Value).Set("currency", currency.CurrencyCode).Set("state", state).Set("now", now)) == 1;
        }

        return _jdbc.Update(
            "UPDATE loan_view SET state = @state, updated_at = @now WHERE loan_id = @id",
            p => p.Set("id", loanId.Value).Set("state", state).Set("now", now)) == 1;
    }
}
