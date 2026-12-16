using CN_GreenLumaGUI.tools;
using Xunit;

namespace CN_GreenLumaGUI.Tests;

public class SteamLaunchArgumentsTests
{
    [Fact]
    public void AppendsCustomArgumentsToTheExistingSteamArguments()
    {
        Assert.Equal(
            "-noverifyfiles -nobootstrapupdate -skipinitialbootstrap -norepairfiles -overridepackageurl -language english -silent",
            SteamLaunchArguments.Build(true, "-language english -silent"));
        Assert.Equal("-test", SteamLaunchArguments.Build(false, null));
    }

    [Fact]
    public void KeepsCustomArgumentsOnOneInjectorConfigLine()
    {
        Assert.Equal("-test -language english -silent",
            SteamLaunchArguments.Build(false, " -language english\r\n-silent\0 "));
    }
}
