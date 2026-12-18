namespace LoanServicing.PaymentsDomain.Saga;

/// <summary>The next state and what to do for it.</summary>
public sealed record Transition
{
    public Transition(SagaState next, params SagaEffect[] effects)
    {
        ArgumentNullException.ThrowIfNull(next);
        Next = next;
        Effects = Array.AsReadOnly((SagaEffect[])effects.Clone());
    }

    public SagaState Next { get; }

    public IReadOnlyList<SagaEffect> Effects { get; }

    public bool IsIgnored => Effects.Any(effect => effect is SagaEffect.Ignored);
}
