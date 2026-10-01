using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Teta.Collections;

/// <summary>
/// The rows a list shows. Switching lists swaps everything with one Reset; small changes
/// are applied as a few inserts, removes and moves so untouched rows keep their containers,
/// focus and scroll position.
/// </summary>
public sealed class RowCollection<T> : ObservableCollection<T> where T : class
{
    /// <summary>Replaces every row at once, with a single Reset notification.</summary>
    public void ReplaceAll(IEnumerable<T> rows)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var row in rows)
            Items.Add(row);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>Makes the rows equal to <paramref name="source"/> (by reference) with few changes.</summary>
    public void Sync(IReadOnlyList<T> source)
    {
        var keep = new HashSet<T>(source, ReferenceEqualityComparer.Instance);
        for (var i = Count - 1; i >= 0; i--)
            if (!keep.Contains(this[i]))
                RemoveAt(i);

        for (var i = 0; i < source.Count; i++)
        {
            if (i < Count && ReferenceEquals(this[i], source[i]))
                continue;
            var at = -1;
            for (var j = i + 1; j < Count; j++)
                if (ReferenceEquals(this[j], source[i]))
                {
                    at = j;
                    break;
                }
            if (at >= 0)
                Move(at, i);
            else
                Insert(i, source[i]);
        }
    }
}
