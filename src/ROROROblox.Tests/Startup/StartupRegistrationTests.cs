using Microsoft.Win32;
using ROROROblox.App.Startup;

namespace ROROROblox.Tests.Startup;

/// <summary>
/// The run-on-login value. AltDeck owns one name, "AltDeck". The two names RoRoRo has used are a
/// real RoRoRo install's, so they are never read as ours and never removed.
/// These run against a scratch key, never the real Run key.
/// </summary>
public sealed class StartupRegistrationTests : IDisposable
{
    private readonly string _root = $@"Software\ROROROblox.Tests\{Guid.NewGuid():N}";
    private readonly string _keyPath;

    public StartupRegistrationTests() => _keyPath = _root + @"\Run";

    private StartupRegistration Subject() => new(_keyPath);

    private void Seed(string valueName)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_keyPath);
        key.SetValue(valueName, @"C:\some\path\App.exe");
    }

    private string[] ValueNames()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValueNames() ?? [];
    }

    [Fact]
    public void TheValueIsNamedAltDeck() => Assert.Equal("AltDeck", StartupRegistration.ValueName);

    [Fact]
    public void IsEnabled_OurValue_ReportsEnabled()
    {
        Seed(StartupRegistration.ValueName);

        Assert.True(Subject().IsEnabled());
    }

    [Fact]
    public void IsEnabled_NoValue_ReportsDisabled() => Assert.False(Subject().IsEnabled());

    [Theory]
    [InlineData("RORORO")]
    [InlineData("ROROROblox")]
    public void ARealRoRoRoInstall_IsNeitherReadNorRemoved(string theirs)
    {
        Seed(theirs);

        Assert.False(Subject().IsEnabled());
        Subject().Enable();
        Subject().Disable();

        Assert.Equal([theirs], ValueNames());
    }

    [Fact]
    public void EnableThenDisable_LeavesNothingOfOurs()
    {
        Seed("SomeOtherApp");

        Subject().Enable();
        Assert.Contains(StartupRegistration.ValueName, ValueNames());
        Subject().Disable();

        Assert.Equal(["SomeOtherApp"], ValueNames());
    }

    public void Dispose()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false); }
        catch (Exception) { /* best effort: a leaked scratch key must never fail a test run */ }
    }
}
