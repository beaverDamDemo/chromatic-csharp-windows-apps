using System.Data;

namespace ChromaticTables;

/// <summary>
/// Undo and redo for one sheet. Cell edits made in the grid are recorded automatically; paste, fill, replace,
/// inserts and deletes are recorded through this class. Rows are tracked through <see cref="RowRef"/> because
/// a deleted row that is restored is a new <see cref="DataRow"/> object.
/// </summary>
internal sealed class TableHistory
{
    private const int Limit = 500;
    private readonly DataTable table;
    private readonly Dictionary<DataRow, RowRef> refs = new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<TableChange> undo = new();
    private readonly Stack<TableChange> redo = new();
    private readonly Dictionary<(RowRef Row, string Column), object> pendingEdits = [];
    private Batch? batch;
    private bool replaying;

    public TableHistory(DataTable table)
    {
        this.table = table;
        table.ColumnChanging += (_, e) => RememberOldValue(e.Row, e.Column!.ColumnName, e.Row[e.Column]);
        table.RowChanged += (_, e) =>
        {
            if (e.Action == DataRowAction.Change && batch is null && !replaying) CommitPendingEdits(e.Row);
        };
    }

    /// <summary>Raised after anything is recorded, undone or redone.</summary>
    public event Action? Changed;

    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public string? UndoName => undo.Last?.Value.Name;
    public string? RedoName => redo.TryPeek(out TableChange? change) ? change.Name : null;

    /// <summary>True when the last undone or redone change added or removed columns.</summary>
    public bool LastChangeAffectedColumns { get; private set; }

    internal RowRef RefFor(DataRow row)
    {
        if (!refs.TryGetValue(row, out RowRef? reference))
            refs[row] = reference = new RowRef(row);
        return reference;
    }

    internal void Rebind(RowRef reference, DataRow newRow)
    {
        refs.Remove(reference.Row);
        SourcePositions.Of(table)?.MoveRow(reference.Row, newRow);
        reference.Row = newRow;
        refs[newRow] = reference;
    }

    /// <summary>Groups every change until disposal into one undo step.</summary>
    public IDisposable BeginBatch(string name)
    {
        if (batch is not null) throw new InvalidOperationException("A batch is already open.");
        return batch = new Batch(this, name);
    }

    public void DeleteRows(IReadOnlyCollection<DataRow> rows) => Run(new RowsChange(rows.Select(RefFor).ToList(), insert: false));

    /// <summary>Inserts empty rows at <paramref name="index"/> in the table.</summary>
    public IReadOnlyList<DataRow> InsertRows(int index, int count)
    {
        var created = new List<RowRef>();
        for (int i = 0; i < count; i++)
        {
            DataRow row = table.NewRow();
            foreach (DataColumn column in table.Columns) row[column] = "";
            created.Add(RefFor(row));
        }
        Run(new RowsChange(created, insert: true, Math.Clamp(index, 0, table.Rows.Count)));
        return created.Select(reference => reference.Row).ToArray();
    }

    /// <summary>Adds an empty column at <paramref name="ordinal"/> in the table (default: at the end).</summary>
    public DataColumn AddColumn(string name, int? ordinal = null)
    {
        var column = new DataColumn(name, typeof(string)) { DefaultValue = "" };
        Run(new ColumnChange(table, column, Math.Clamp(ordinal ?? table.Columns.Count, 0, table.Columns.Count)));
        return column;
    }

    /// <summary>Removes the named columns; undo puts them back in place with their values.</summary>
    public void DeleteColumns(IEnumerable<string> names) => Run(new RemoveColumnsChange(table, names.ToList()));

    public bool Undo()
    {
        if (undo.Last?.Value is not TableChange change) return false;
        undo.RemoveLast();
        Replay(() => change.Undo(this));
        redo.Push(change);
        LastChangeAffectedColumns = change.AffectsColumns;
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (!redo.TryPop(out TableChange? change)) return false;
        Replay(() => change.Redo(this));
        undo.AddLast(change);
        LastChangeAffectedColumns = change.AffectsColumns;
        Changed?.Invoke();
        return true;
    }

    private void Run(TableChange change)
    {
        Replay(() => change.Redo(this));
        if (batch is not null) batch.Structure.Add(change);
        else Push(change);
    }

    private void Replay(Action action)
    {
        bool wasReplaying = replaying;
        replaying = true;
        try { action(); }
        finally { replaying = wasReplaying; }
    }

    private void Push(TableChange change)
    {
        undo.AddLast(change);
        if (undo.Count > Limit) undo.RemoveFirst();
        redo.Clear();
        Changed?.Invoke();
    }

    private void RememberOldValue(DataRow row, string column, object value)
    {
        if (replaying || row.RowState == DataRowState.Detached) return;
        var key = (RefFor(row), column);
        Dictionary<(RowRef, string), object> target = batch?.OldValues ?? pendingEdits;
        // Keep the value from before the first change; a cancelled grid edit restores exactly this value.
        target.TryAdd(key, value);
    }

    private void CommitPendingEdits(DataRow row)
    {
        RowRef reference = RefFor(row);
        var edits = new List<CellEdit>();
        foreach (var key in pendingEdits.Keys.Where(key => key.Row == reference).ToArray())
        {
            object old = pendingEdits[key];
            pendingEdits.Remove(key);
            object current = row[key.Column];
            if (!SameValue(old, current)) edits.Add(new CellEdit(reference, key.Column, old, current));
        }
        if (edits.Count > 0) Push(new CellEditsChange("Edit cell", edits));
    }

    private static bool SameValue(object left, object right) =>
        Equals(left, right) || (Convert.ToString(left) ?? "") == (Convert.ToString(right) ?? "");

    private sealed class Batch(TableHistory history, string name) : IDisposable
    {
        public Dictionary<(RowRef, string), object> OldValues { get; } = [];
        public List<TableChange> Structure { get; } = [];

        public void Dispose()
        {
            history.batch = null;
            var edits = OldValues
                .Where(item => item.Key.Item1.Row.RowState != DataRowState.Detached &&
                               item.Key.Item1.Row.Table.Columns.Contains(item.Key.Item2))
                .Select(item => new CellEdit(item.Key.Item1, item.Key.Item2, item.Value, item.Key.Item1.Row[item.Key.Item2]))
                .Where(edit => !SameValue(edit.Old, edit.New)).ToList();
            var parts = new List<TableChange>(Structure);
            if (edits.Count > 0) parts.Add(new CellEditsChange(name, edits));
            if (parts.Count == 1) history.Push(parts[0]);
            else if (parts.Count > 1) history.Push(new CompositeChange(name, parts));
        }
    }
}

internal sealed class RowRef(DataRow row)
{
    public DataRow Row { get; set; } = row;
}

internal sealed record CellEdit(RowRef Row, string Column, object Old, object New);

internal abstract class TableChange
{
    public abstract string Name { get; }
    public virtual bool AffectsColumns => false;
    public abstract void Undo(TableHistory history);
    public abstract void Redo(TableHistory history);
}

internal sealed class CellEditsChange(string name, IReadOnlyList<CellEdit> edits) : TableChange
{
    public override string Name => name;
    public IReadOnlyList<CellEdit> Edits => edits;
    public override void Undo(TableHistory history) { foreach (CellEdit edit in edits.Reverse()) edit.Row.Row[edit.Column] = edit.Old; }
    public override void Redo(TableHistory history) { foreach (CellEdit edit in edits) edit.Row.Row[edit.Column] = edit.New; }
}

internal sealed class CompositeChange(string name, IReadOnlyList<TableChange> parts) : TableChange
{
    public override string Name => name;
    public override bool AffectsColumns => parts.Any(part => part.AffectsColumns);
    public override void Undo(TableHistory history) { foreach (TableChange part in parts.Reverse()) part.Undo(history); }
    public override void Redo(TableHistory history) { foreach (TableChange part in parts) part.Redo(history); }
}

/// <summary>Removes rows, or (when <c>insert</c>) adds them; undo does the opposite and keeps their values and positions.</summary>
internal sealed class RowsChange : TableChange
{
    private readonly List<RowRef> rows;
    private readonly bool insert;
    private List<(RowRef Row, int Index, object?[] Values)> saved = [];
    // Rows made with NewRow and never added can be added as they are. A row that was removed from the table
    // has lost its data, so restoring it needs a new DataRow.
    private bool rowsAreFresh;

    public RowsChange(List<RowRef> rows, bool insert, int insertIndex = 0)
    {
        this.rows = rows;
        this.insert = insert;
        rowsAreFresh = insert;
        if (insert)
            saved = rows.Select((row, offset) => (row, insertIndex + offset, row.Row.ItemArray)).ToList();
    }

    public override string Name => insert ? (rows.Count == 1 ? "Insert row" : "Insert rows") : (rows.Count == 1 ? "Delete row" : "Delete rows");
    public override void Undo(TableHistory history) { if (insert) Remove(); else Restore(history); }
    public override void Redo(TableHistory history) { if (insert) Restore(history); else Remove(); }

    private void Remove()
    {
        DataTable table = rows[0].Row.Table;
        saved = rows.Select(row => (row, table.Rows.IndexOf(row.Row), row.Row.ItemArray))
            .Where(item => item.Item2 >= 0).OrderBy(item => item.Item2).ToList();
        foreach (var item in Enumerable.Reverse(saved)) table.Rows.Remove(item.Row.Row);
    }

    private void Restore(TableHistory history)
    {
        foreach (var (reference, index, values) in saved)
        {
            DataTable table = reference.Row.Table;
            DataRow row = rowsAreFresh ? reference.Row : table.NewRow();
            if (!rowsAreFresh)
            {
                history.Rebind(reference, row);
                // The table may have more or fewer columns than when the row was saved.
                for (int i = 0; i < Math.Min(values.Length, table.Columns.Count); i++) row[i] = values[i];
            }
            table.Rows.InsertAt(row, Math.Min(index, table.Rows.Count));
        }
        rowsAreFresh = false;
    }
}

internal sealed class ColumnChange(DataTable table, DataColumn column, int ordinal) : TableChange
{
    public override string Name => "Add column";
    public override bool AffectsColumns => true;
    public override void Undo(TableHistory history) => table.Columns.Remove(column);
    public override void Redo(TableHistory history)
    {
        table.Columns.Add(column);
        column.SetOrdinal(Math.Min(ordinal, table.Columns.Count - 1));
    }
}

internal sealed class RemoveColumnsChange(DataTable table, IReadOnlyList<string> names) : TableChange
{
    // The same DataColumn objects are put back, so anything keyed by them (such as source positions) still works.
    private List<(DataColumn Column, int Ordinal, List<(RowRef Row, object Value)> Values)> saved = [];

    public override string Name => names.Count == 1 ? "Delete column" : "Delete columns";
    public override bool AffectsColumns => true;

    public override void Redo(TableHistory history)
    {
        saved = names.Where(table.Columns.Contains).Select(name => table.Columns[name]!).OrderBy(column => column.Ordinal)
            .Select(column => (column, column.Ordinal, table.Rows.Cast<DataRow>()
                // Empty cells need no restoring; a re-added column starts empty.
                .Where(row => row[column] is not DBNull && !(row[column] is string { Length: 0 }))
                .Select(row => (history.RefFor(row), row[column])).ToList()))
            .ToList();
        foreach (var item in Enumerable.Reverse(saved)) table.Columns.Remove(item.Column);
    }

    public override void Undo(TableHistory history)
    {
        foreach (var (column, ordinal, values) in saved)
        {
            table.Columns.Add(column);
            column.SetOrdinal(Math.Min(ordinal, table.Columns.Count - 1));
            foreach (var (reference, value) in values)
                if (ReferenceEquals(reference.Row.Table, table) && reference.Row.RowState != DataRowState.Detached)
                    reference.Row[column] = value;
        }
    }
}
