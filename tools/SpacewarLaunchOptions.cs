using Gameloop.Vdf;
using Gameloop.Vdf.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CN_GreenLumaGUI.tools;

/// <summary>Manages only the -onlinefix launch options added by this application.</summary>
public static class SpacewarLaunchOptions
{
    private const long SteamIdBase = 76561197960265728L;
    private const string MarkerSuffix = ".cn-greenlumagui-spacewar.json";
    private static readonly Regex OnlineFix = new(@"(?<!\S)-onlinefix(?!\S)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static void Apply(string steamExePath, IEnumerable<long> spacewarGameIds)
    {
        var steamDirectory = Path.GetDirectoryName(Path.GetFullPath(steamExePath))
            ?? throw new DirectoryNotFoundException("Steam directory not found.");
        var userdata = Path.Combine(steamDirectory, "userdata");
        var desired = spacewarGameIds.Where(id => id > 0).ToHashSet();
        string? activeAccount = desired.Count > 0 ? FindActiveAccount(steamDirectory) : null;
        if (desired.Count > 0 && activeAccount is null)
            throw new InvalidOperationException(LocalizationService.GetString("FamilyPatch_NoActiveAccount"));

        if (!Directory.Exists(userdata))
        {
            if (desired.Count > 0)
                throw new DirectoryNotFoundException(userdata);
            return;
        }

        // Clear options previously managed for another logged-in account, too.
        foreach (var accountDirectory in Directory.EnumerateDirectories(userdata))
        {
            var config = Path.Combine(accountDirectory, "config", "localconfig.vdf");
            if (!File.Exists(config)) continue;
            var isActive = string.Equals(Path.GetFileName(accountDirectory), activeAccount, StringComparison.Ordinal);
            if (isActive || File.Exists(config + MarkerSuffix))
                ApplyToConfig(config, isActive ? desired : new HashSet<long>());
        }
    }

    internal static void ApplyToConfig(string configFile, IReadOnlySet<long> desired)
    {
        var markerFile = configFile + MarkerSuffix;
        var managed = File.Exists(markerFile)
            ? JsonSerializer.Deserialize<HashSet<long>>(File.ReadAllText(markerFile)) ?? new HashSet<long>()
            : new HashSet<long>();
        if (desired.Count == 0 && managed.Count == 0) return;

        var document = VdfConvert.Deserialize(File.ReadAllText(configFile));
        if (document?.Value is not VObject root)
            throw new InvalidDataException($"Invalid Steam localconfig.vdf: {configFile}");
        var apps = GetApps(root, desired.Count > 0)
            ?? throw new InvalidDataException($"Steam apps section missing: {configFile}");
        bool changed = false;
        bool markerChanged = false;
        foreach (var id in managed.Except(desired).ToArray())
        {
            if (GetObject(apps, id.ToString(), false) is { } app && GetValue(app, "LaunchOptions") is { } option)
            {
                var result = OnlineFix.Replace(option, "", 1).Trim();
                result = Regex.Replace(result, @"\s{2,}", " ");
                SetValue(app, "LaunchOptions", result);
                changed = true;
            }
            markerChanged |= managed.Remove(id);
        }
        foreach (var id in desired)
        {
            var app = GetObject(apps, id.ToString(), true)!;
            var option = GetValue(app, "LaunchOptions") ?? "";
            if (OnlineFix.IsMatch(option)) continue; // User's existing option is not ours.
            SetValue(app, "LaunchOptions", string.IsNullOrWhiteSpace(option) ? "-onlinefix" : option.TrimEnd() + " -onlinefix");
            markerChanged |= managed.Add(id);
            changed = true;
        }
        if (!changed && !markerChanged) return;

        var temp = configFile + ".cn-greenlumagui.tmp";
        var backup = configFile + ".cn-greenlumagui.bak";
        try
        {
            if (changed)
            {
                File.WriteAllText(temp, VdfConvert.Serialize(document));
                File.Replace(temp, configFile, backup, true);
            }
            if (managed.Count == 0)
            {
                if (File.Exists(markerFile)) File.Delete(markerFile);
            }
            else
            {
                File.WriteAllText(markerFile, JsonSerializer.Serialize(managed));
            }
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static string? FindActiveAccount(string steamDirectory)
    {
        var file = Path.Combine(steamDirectory, "config", "loginusers.vdf");
        if (!File.Exists(file)) return null;
        var document = VdfConvert.Deserialize(File.ReadAllText(file));
        if (document?.Value is not VObject users) return null;
        var account = ((IDictionary<string, VToken>)users)
            .Where(pair => pair.Value is VObject && long.TryParse(pair.Key, out _))
            .Select(pair => (pair.Key, Data: (VObject)pair.Value))
            .OrderByDescending(pair => GetValue(pair.Data, "AutoLogin") == "1")
            .ThenByDescending(pair => long.TryParse(GetValue(pair.Data, "timestamp"), out var time) ? time : 0)
            .FirstOrDefault();
        if (!long.TryParse(account.Key, out var steamId) || steamId <= SteamIdBase) return null;
        return (steamId - SteamIdBase).ToString();
    }

    private static VObject? GetApps(VObject root, bool create)
    {
        var node = GetObject(root, "Software", create);
        node = node is null ? null : GetObject(node, "Valve", create);
        node = node is null ? null : GetObject(node, "Steam", create);
        return node is null ? null : GetObject(node, "apps", create);
    }

    private static VObject? GetObject(VObject parent, string key, bool create)
    {
        var actual = ((IDictionary<string, VToken>)parent).FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));
        if (actual.Key is not null)
            return actual.Value as VObject ?? throw new InvalidDataException($"Expected VDF object: {key}");
        if (!create) return null;
        var result = new VObject();
        parent.Add(key, result);
        return result;
    }

    private static string? GetValue(VObject parent, string key)
    {
        var actual = ((IDictionary<string, VToken>)parent).FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));
        return actual.Key is null ? null : actual.Value?.ToString();
    }

    private static void SetValue(VObject parent, string key, string value)
    {
        var actual = ((IDictionary<string, VToken>)parent).FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));
        if (actual.Key is not null) parent.Remove(actual.Key);
        if (!string.IsNullOrEmpty(value)) parent.Add(key, new VValue(value));
    }
}
