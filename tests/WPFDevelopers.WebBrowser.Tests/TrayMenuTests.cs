using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed class TrayMenuTests
{
    [Fact]
    public void SnapshotPreservesHierarchyCheckStatesAndEffectiveEnabledState()
    {
        var check = new TrayMenuItem("Checked") { IsCheckable = true, IsChecked = true };
        var disabledChild = new TrayMenuItem("Child");
        var snapshot = TrayMenuSnapshot.Create([
            check, TrayMenuItem.Separator(),
            new TrayMenuItem("Disabled parent") { IsEnabled = false, Items = [disabledChild] }
        ], 0);
        Assert.Equal(4, snapshot.Entries.Count);
        Assert.Equal(14, snapshot.Entries[0].Flags);
        Assert.Equal(1, snapshot.Entries[1].Flags & 1);
        Assert.Equal(snapshot.Entries[2].Id, snapshot.Entries[3].ParentId);
        Assert.Equal(0, snapshot.Entries[3].Flags & 2);
        Assert.Same(check, Assert.Single(snapshot.Commands).Value);
    }

    [Fact]
    public void ReplacementIdsDoNotReuseOldQueuedCommands()
    {
        var old = TrayMenuSnapshot.Create([new TrayMenuItem("Old")], 0);
        var next = TrayMenuSnapshot.Create([new TrayMenuItem("New")], old.NextId);
        Assert.False(next.Commands.ContainsKey(old.Entries[0].Id));
        Assert.True(next.Entries[0].Id > old.Entries[0].Id);
    }

    [Fact]
    public void CyclesAndDuplicateItemsAreRejected()
    {
        var children = new List<TrayMenuItem>();
        var parent = new TrayMenuItem("Cycle") { Items = children };
        children.Add(parent);
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create([parent], 0));
        var duplicate = new TrayMenuItem("Duplicate");
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create([duplicate, duplicate], 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("bad\0suffix")]
    public void InvalidMenuTextIsRejected(string text) =>
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create([new TrayMenuItem(text)], 0));

    [Fact]
    public void InvalidCheckStatesAndSeparatorsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create([
            new TrayMenuItem("Not checkable") { IsChecked = true }
        ], 0));
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create([
            new TrayMenuItem("Not a leaf") { IsCheckable = true, Items = [new TrayMenuItem("Child")] }
        ], 0));
    }

    [Fact]
    public void ExcessiveDepthAndItemCountsAreRejected()
    {
        var root = new TrayMenuItem("Leaf");
        for (int i = 0; i < 17; i++)
            root = new TrayMenuItem("Parent") { Items = [root] };
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create([root], 0));
        Assert.Throws<ArgumentException>(() => TrayMenuSnapshot.Create(
            Enumerable.Range(0, 1025).Select(i => new TrayMenuItem(i.ToString())), 0));
    }

    [Fact]
    public void UnicodeLabelsAndEmptyMenusAreSupported()
    {
        var snapshot = TrayMenuSnapshot.Create([new TrayMenuItem("\u9000\u51fa \U0001f600")], 0);
        Assert.Equal("\u9000\u51fa \U0001f600", snapshot.Entries[0].Text);
        Assert.Empty(TrayMenuSnapshot.Create([], 0).Commands);
    }

    [Fact]
    public void InvalidOptionsAreRejectedBeforeLoadingNativeCode()
    {
        Assert.Throws<ArgumentException>(() => new TrayIcon(new TrayOptions { ToolTip = "bad\0tip" }));
        Assert.Throws<ArgumentException>(() => new TrayIcon(new TrayOptions { ToolTip = new string('x', 128) }));
        Assert.Throws<ArgumentException>(() => new TrayIcon(new TrayOptions { IconPath = "relative.ico" }));
    }
}
