namespace WPFDevelopers.WebBrowser;

/// <summary>A menu definition. Apply changes by calling TrayIcon.SetMenu again.</summary>
public sealed class TrayMenuItem
{
    public TrayMenuItem(string text) => Text = text;

    private TrayMenuItem() => IsSeparator = true;

    public string Text { get; } = string.Empty;
    public bool IsSeparator { get; }
    public bool IsEnabled { get; init; } = true;
    public bool IsCheckable { get; init; }
    public bool IsChecked { get; init; }
    public IReadOnlyList<TrayMenuItem> Items { get; init; } = [];
    public event EventHandler? Click;

    public static TrayMenuItem Separator() => new();

    internal void InvokeClick() => Click?.Invoke(this, EventArgs.Empty);
}
