namespace LoanServicing.PaymentsService.Domain.Saga;

/// <summary>
/// The result of feeding a saga one input. An ignored input (duplicate, late, for another command) changes nothing
/// and asks for nothing, so redelivery is harmless. Equality compares the action list by value.
/// </summary>
public sealed class Transition : IEquatable<Transition>
{
    private static readonly Transition IgnoredInstance = new(false, []);

    public bool Changed { get; }

    public IReadOnlyList<SagaAction> Actions { get; }

    public Transition(bool changed, IEnumerable<SagaAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        Changed = changed;
        Actions = actions.ToList().AsReadOnly();
    }

    public static Transition Ignored() => IgnoredInstance;

    public static Transition Of(params SagaAction[] actions) => new(true, actions);

    public bool Equals(Transition? other) =>
        other is not null && Changed == other.Changed && Actions.SequenceEqual(other.Actions);

    public override bool Equals(object? obj) => Equals(obj as Transition);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Changed);
        foreach (var action in Actions)
        {
            hash.Add(action);
        }

        return hash.ToHashCode();
    }

    public override string ToString() => $"Transition {{ Changed = {Changed}, Actions = [{string.Join(", ", Actions)}] }}";
}
