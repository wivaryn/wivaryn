namespace WPFDevelopers.WebBrowser;

internal sealed class TrayMenuSnapshot
{
    internal readonly record struct Entry(int Id, int ParentId, int Flags, string Text);

    internal List<Entry> Entries { get; } = [];
    internal Dictionary<int, TrayMenuItem> Commands { get; } = [];
    internal int NextId { get; private set; }

    internal static TrayMenuSnapshot Create(IEnumerable<TrayMenuItem> items, int nextId)
    {
        ArgumentNullException.ThrowIfNull(items);
        var result = new TrayMenuSnapshot { NextId = nextId };
        var seen = new HashSet<TrayMenuItem>(ReferenceEqualityComparer.Instance);
        result.Add(items, 0, true, 0, seen);
        return result;
    }

    private void Add(IEnumerable<TrayMenuItem> items, int parent, bool parentEnabled, int depth,
        HashSet<TrayMenuItem> seen)
    {
        if (depth > 16)
            throw new ArgumentException("Tray menus support at most 16 submenu levels.");
        foreach (var item in items)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (!seen.Add(item))
                throw new ArgumentException("A menu item cannot appear more than once or contain itself.");
            if (Entries.Count >= 1024 || NextId == int.MaxValue)
                throw new ArgumentException("The menu is too large or its command identifiers are exhausted.");
            if (item.Items is null || item.Text is null || item.Text.Contains('\0'))
                throw new ArgumentException("Menu text and children must be non-null; text cannot contain null characters.");
            if (item.IsSeparator && (item.Items.Count != 0 || item.IsCheckable || item.IsChecked))
                throw new ArgumentException("Separators cannot contain children or check states.");
            if (!item.IsSeparator && string.IsNullOrWhiteSpace(item.Text))
                throw new ArgumentException("Menu items require non-empty text.");
            if (item.IsChecked && !item.IsCheckable || item.IsCheckable && item.Items.Count != 0)
                throw new ArgumentException("Only checkable leaf items may have a check state.");

            var id = ++NextId;
            bool enabled = parentEnabled && item.IsEnabled;
            int flags = (item.IsSeparator ? 1 : 0) | (enabled ? 2 : 0) |
                (item.IsCheckable ? 4 : 0) | (item.IsChecked ? 8 : 0);
            Entries.Add(new Entry(id, parent, flags, item.Text));
            if (!item.IsSeparator && item.Items.Count == 0 && enabled)
                Commands.Add(id, item);
            if (item.Items.Count != 0)
                Add(item.Items, id, enabled, depth + 1, seen);
        }
    }
}
