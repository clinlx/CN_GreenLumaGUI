using System;

namespace CN_GreenLumaGUI.tools;

internal static class SteamLaunchArguments
{
    internal static string Build(bool skipSteamUpdate, string? customArguments)
    {
        var standard = skipSteamUpdate
            ? "-noverifyfiles -nobootstrapupdate -skipinitialbootstrap -norepairfiles -overridepackageurl"
            : "-test";
        // The injector reads one INI line and one text-file line. Keep user input on that line.
        var custom = (customArguments ?? string.Empty)
            .Replace("\r\n", " ")
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\0', ' ')
            .Trim();
        return custom.Length == 0 ? standard : $"{standard} {custom}";
    }
}
