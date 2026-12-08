using Xunit;

namespace WPFDevelopers.WebBrowser.Tests;

public sealed class CoreContractTests
{
    [Fact]
    public void DefaultContextMenuIsEnabledByDefaultAndCanBeDisabled()
    {
        Assert.True(new BrowserOptions().EnableDefaultContextMenu);
        Assert.False(new BrowserOptions { EnableDefaultContextMenu = false }.EnableDefaultContextMenu);
    }

    [Fact]
    public void CoreHasNoUiFrameworkDependencies()
    {
        var references = typeof(BrowserView).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(references, reference =>
            reference.Name!.StartsWith("Avalonia", StringComparison.Ordinal) ||
            reference.Name.StartsWith("PresentationFramework", StringComparison.Ordinal) ||
            reference.Name.StartsWith("System.Windows.Forms", StringComparison.Ordinal));
    }

    [Fact]
    public void EmbeddedHostRequiresAParentBeforeLoadingNativeCode() =>
        Assert.Throws<ArgumentException>(() => BrowserView.CreateEmbedded(0));

    [Fact]
    public void CustomTitleBarIsOptInAndRejectedForEmbeddedHosts()
    {
        Assert.False(new BrowserOptions().UseCustomTitleBar);
        Assert.Throws<ArgumentException>(() => BrowserView.CreateEmbedded(1,
            new BrowserOptions { UseCustomTitleBar = true }));
    }

    [Fact]
    public void StartupCenteringIsOptInAndRejectedForEmbeddedHosts()
    {
        Assert.False(new BrowserOptions().CenterOnCursorScreen);
        Assert.Throws<ArgumentException>(() => BrowserView.CreateEmbedded(1,
            new BrowserOptions { CenterOnCursorScreen = true }));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-1, 100)]
    public void InvalidDimensionsAreRejectedBeforeLoadingNativeCode(int width, int height) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BrowserView(new BrowserOptions { Width = width, Height = height }));

    [Fact]
    public void InvalidTitleIsRejectedBeforeLoadingNativeCode() =>
        Assert.Throws<ArgumentException>(() => new BrowserView(new BrowserOptions { Title = "" }));

    [Theory]
    [InlineData("title\0suffix", "data")]
    [InlineData("title", "data\0suffix")]
    public void NullTerminatedOptionsAreRejected(string title, string directory) =>
        Assert.Throws<ArgumentException>(() => new BrowserView(new BrowserOptions
        {
            Title = title,
            UserDataDirectory = directory
        }));
}
