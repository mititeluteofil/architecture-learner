using System.Text;

namespace LoanServicing.LoanDomain.Model;

/// <summary>Java's List.copyOf / List.equals / List.hashCode / List.toString for the lists held by value objects.</summary>
internal static class ValueList
{
    internal static IReadOnlyList<T> Copy<T>(IEnumerable<T> items)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(items);
        var copy = new List<T>(items);
        foreach (T item in copy)
        {
            if (item is null)
            {
                throw new ArgumentNullException(nameof(items), "List elements must not be null");
            }
        }

        return Array.AsReadOnly(copy.ToArray());
    }

    internal static bool SameElements<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
        where T : class
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            if (!left[i].Equals(right[i]))
            {
                return false;
            }
        }

        return true;
    }

    internal static int Hash<T>(IReadOnlyList<T> items)
        where T : class
    {
        int hash = 1;
        foreach (T item in items)
        {
            hash = unchecked((31 * hash) + item.GetHashCode());
        }

        return hash;
    }

    internal static string Text<T>(IReadOnlyList<T> items)
        where T : class
    {
        var text = new StringBuilder("[");
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0)
            {
                text.Append(", ");
            }

            text.Append(items[i].ToString());
        }

        return text.Append(']').ToString();
    }
}
