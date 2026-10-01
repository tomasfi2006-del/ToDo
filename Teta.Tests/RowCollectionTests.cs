using System.Collections.Specialized;
using Teta.Collections;

namespace Teta.Tests;

public class RowCollectionTests
{
    private sealed record Row(string Name);

    private static RowCollection<Row> Rows(IEnumerable<Row> rows)
    {
        var collection = new RowCollection<Row>();
        foreach (var row in rows)
            collection.Add(row);
        return collection;
    }

    [Fact]
    public void ReplaceAll_raises_a_single_reset()
    {
        var rows = Rows([new("a"), new("b")]);
        var events = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => events.Add(e.Action);
        var fresh = new[] { new Row("c"), new Row("d"), new Row("e") };

        rows.ReplaceAll(fresh);

        Assert.Equal([NotifyCollectionChangedAction.Reset], events);
        Assert.Equal(fresh, rows);
    }

    [Fact]
    public void Sync_inserts_a_new_row_with_one_change()
    {
        Row a = new("a"), b = new("b"), c = new("c");
        var rows = Rows([a, c]);
        var events = new List<NotifyCollectionChangedEventArgs>();
        rows.CollectionChanged += (_, e) => events.Add(e);

        rows.Sync([a, b, c]);

        var change = Assert.Single(events);
        Assert.Equal(NotifyCollectionChangedAction.Add, change.Action);
        Assert.Equal(1, change.NewStartingIndex);
        Assert.Equal([a, b, c], rows);
    }

    [Fact]
    public void Sync_compares_by_reference()
    {
        Row first = new("same"), second = new("same");
        var rows = Rows([first]);

        rows.Sync([second]);

        Assert.Same(second, Assert.Single(rows));
    }

    [Fact]
    public void Sync_handles_any_mix_of_changes()
    {
        var random = new Random(1234);
        var pool = Enumerable.Range(0, 30).Select(i => new Row(i.ToString())).ToArray();
        for (var round = 0; round < 500; round++)
        {
            var before = pool.Where(_ => random.Next(3) > 0).OrderBy(_ => random.Next()).ToList();
            var after = pool.Where(_ => random.Next(3) > 0).OrderBy(_ => random.Next()).ToList();
            var rows = Rows(before);

            rows.Sync(after);

            Assert.Equal(after, rows);
        }
    }
}
