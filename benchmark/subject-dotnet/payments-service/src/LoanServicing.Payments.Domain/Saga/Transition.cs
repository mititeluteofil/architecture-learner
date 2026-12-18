namespace LoanServicing.Payments.Domain.Saga;

/// <summary>The result of handling one input: the saga afterwards, the effects to run, and whether anything changed.</summary>
public sealed record Transition
{
    public Transition(PaymentAllocationSaga saga, IReadOnlyList<SagaEffect> effects, bool changed)
    {
        Saga = saga;
        Effects = effects.ToArray();
        Changed = changed;
    }

    public PaymentAllocationSaga Saga { get; }

    public IReadOnlyList<SagaEffect> Effects { get; }

    public bool Changed { get; }

    internal static Transition Ignored(PaymentAllocationSaga saga) => new(saga, [], false);

    internal static Transition To(PaymentAllocationSaga saga, params SagaEffect[] effects) => new(saga, effects, true);
}
