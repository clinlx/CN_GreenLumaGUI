using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CN_GreenLumaGUI.tools;

public readonly record struct PatchLaunchOptions(bool Spacewar, bool Dlc, bool RealAppId = false)
{
    internal string[] Tokens =>
        (Spacewar, Dlc, RealAppId) switch
        {
            (true, true, true) => ["-onlinefix", "-realappid", "-dlc"],
            (true, true, false) => ["-onlinefix", "-dlc"],
            (true, false, true) => ["-onlinefix", "-realappid"],
            (true, false, false) => ["-onlinefix"],
            (false, true, _) => ["-dlc"],
            _ => []
        };
}

/// <summary>Manages only the FamilyPatch launch switches added by this application.</summary>
public static class SpacewarLaunchOptions
{
    private const long SteamIdBase = 76561197960265728L;
    private const string MarkerSuffix = ".cn-greenlumagui-spacewar.json";
    private static readonly Regex OnlineFix = new(@"(?<!\S)-onlinefix(?!\S)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Dlc = new(@"(?<!\S)-dlc(?!\S)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RealAppId = new(@"(?<!\S)-realappid(?!\S)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private sealed class ManagedOption
    {
        public ManagedOption() { }
        public string? Before { get; set; }
        public string? Applied { get; set; }
        public string? AddedTokens { get; set; }
    }

    private sealed class Marker
    {
        public Marker() { }
        public int Version { get; set; } = 3;
        public Dictionary<long, ManagedOption> Options { get; set; } = new();
    }

    public static void Apply(string steamExePath, IEnumerable<long> spacewarGameIds)
        => Apply(steamExePath, spacewarGameIds.ToDictionary(id => id, _ => new PatchLaunchOptions(true, false)));

    public static void Apply(string steamExePath, IReadOnlyDictionary<long, PatchLaunchOptions> options)
    {
        var steamDirectory = Path.GetDirectoryName(Path.GetFullPath(steamExePath))
            ?? throw new DirectoryNotFoundException("Steam directory not found.");
        var userdata = Path.Combine(steamDirectory, "userdata");
        var desired = options.Where(pair => pair.Key > 0 && pair.Value.Tokens.Length > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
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
            {
                try { ApplyToConfig(config, isActive ? desired : new Dictionary<long, PatchLaunchOptions>()); }
                catch (Exception ex) when (!isActive &&
                    ex is InvalidDataException or JsonException or IOException or UnauthorizedAccessException or DecoderFallbackException)
                {
                    // A changed or unreadable config must not block switching away from Patch mode.
                    // Keep the marker so cleanup can be retried after the file becomes readable.
                    OutAPI.PrintLog($"Deferred Spacewar launch option cleanup for {config}: {ex}");
                }
            }
        }
    }

    internal static void ApplyToConfig(string configFile, IReadOnlySet<long> desired)
        => ApplyToConfig(configFile, desired.ToDictionary(id => id, _ => new PatchLaunchOptions(true, false)));

    internal static void ApplyToConfig(string configFile, IReadOnlyDictionary<long, PatchLaunchOptions> desired)
    {
        var markerFile = configFile + MarkerSuffix;
        if (desired.Count == 0 && !File.Exists(markerFile)) return;

        var originalBytes = File.ReadAllBytes(configFile);
        var hasBom = originalBytes.Length >= 3 && originalBytes[0] == 0xEF && originalBytes[1] == 0xBB && originalBytes[2] == 0xBF;
        var encoding = new UTF8Encoding(hasBom, true);
        var config = encoding.GetString(originalBytes, hasBom ? 3 : 0, originalBytes.Length - (hasBom ? 3 : 0));
        var originalConfig = config;
        var managed = ReadMarker(markerFile, configFile, config);
        if (desired.Count == 0 && managed.Count == 0) return;
        var edits = new Dictionary<long, SteamVdfGuard.LaunchOptionChange>();
        bool markerChanged = false;
        foreach (var id in managed.Keys.Union(desired.Keys).ToArray())
        {
            var option = SteamVdfText.GetLaunchOptions(config, id);
            managed.TryGetValue(id, out var previous);
            var baseOption = previous is null ? option : RemoveManagedOption(option, previous);
            var tokens = desired.TryGetValue(id, out var flags) ? flags.Tokens : [];
            var added = tokens.Where(token => !HasToken(baseOption, token)).ToArray();
            var updatedOption = added.Length == 0 ? baseOption :
                string.IsNullOrWhiteSpace(baseOption) ? string.Join(' ', added) : baseOption!.TrimEnd() + " " + string.Join(' ', added);
            if (!string.Equals(option, updatedOption, StringComparison.Ordinal))
            {
                config = SteamVdfText.SetLaunchOptions(config, id, updatedOption);
                edits[id] = new SteamVdfGuard.LaunchOptionChange(option, updatedOption);
            }
            if (added.Length == 0)
                markerChanged |= managed.Remove(id);
            else
            {
                var addedTokens = string.Join(' ', added);
                if (previous?.Before != baseOption || previous?.Applied != updatedOption || previous?.AddedTokens != addedTokens)
                    markerChanged = true;
                managed[id] = new ManagedOption { Before = baseOption, Applied = updatedOption, AddedTokens = addedTokens };
            }
        }
        var changed = config != originalConfig;
        if (!changed && !markerChanged) return;
        if (changed)
        {
            try { SteamVdfGuard.Validate(originalConfig, config, edits); }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException(LocalizationService.GetString("FamilyPatch_SpacewarConfigValidationFailed"), ex);
            }
        }

        var temp = configFile + ".cn-greenlumagui.tmp";
        var backup = configFile + ".cn-greenlumagui.bak";
        var markerTemp = markerFile + ".tmp";
        var replaced = false;
        try
        {
            if (changed)
            {
                File.WriteAllText(temp, config, encoding);
                if (!File.ReadAllBytes(configFile).SequenceEqual(originalBytes))
                    throw new InvalidDataException(LocalizationService.GetString("FamilyPatch_SpacewarConfigValidationFailed"));
                File.Replace(temp, configFile, backup, true);
                replaced = true;
            }
            if (managed.Count == 0)
            {
                if (File.Exists(markerFile)) File.Delete(markerFile);
            }
            else
            {
                File.WriteAllText(markerTemp, JsonSerializer.Serialize(new Marker { Options = managed }));
                File.Move(markerTemp, markerFile, true);
            }
        }
        catch
        {
            if (replaced) File.Copy(backup, configFile, true);
            throw;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            if (File.Exists(markerTemp)) File.Delete(markerTemp);
        }
    }

    private static Dictionary<long, ManagedOption> ReadMarker(string markerFile, string configFile, string config)
    {
        if (!File.Exists(markerFile)) return new();
        using var document = JsonDocument.Parse(File.ReadAllText(markerFile));
        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            var marker = JsonSerializer.Deserialize<Marker>(document.RootElement.GetRawText())
                ?? throw new InvalidDataException("Invalid Spacewar launch option record.");
            if (marker.Version is not (2 or 3) || marker.Options is null)
                throw new InvalidDataException("Unsupported Spacewar launch option record.");
            if (marker.Version == 2)
                foreach (var option in marker.Options.Values)
                    option.AddedTokens ??= "-onlinefix";
            return marker.Options;
        }
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Invalid Spacewar launch option record.");

        // Older releases stored only app IDs. Recover provenance from the last backup
        // where possible; never guess which -onlinefix belongs to the user.
        var legacyIds = JsonSerializer.Deserialize<HashSet<long>>(document.RootElement.GetRawText()) ?? new();
        var backupFile = configFile + ".cn-greenlumagui.bak";
        string? backup = File.Exists(backupFile) ? File.ReadAllText(backupFile) : null;
        var result = new Dictionary<long, ManagedOption>();
        foreach (var id in legacyIds)
        {
            string? before = null;
            string? applied = null;
            if (backup is not null)
            {
                try
                {
                    before = SteamVdfText.GetLaunchOptions(backup, id);
                    if (!OnlineFix.IsMatch(before ?? ""))
                    {
                        var candidate = string.IsNullOrWhiteSpace(before) ? "-onlinefix" : before.TrimEnd() + " -onlinefix";
                        if (ContainsManagedOption(SteamVdfText.GetLaunchOptions(config, id), candidate))
                            applied = candidate;
                    }
                }
                catch (InvalidDataException) { /* The old backup cannot establish ownership. */ }
            }
            result[id] = new ManagedOption { Before = before, Applied = applied, AddedTokens = "-onlinefix" };
        }
        return result;
    }

    private static string? RemoveManagedOption(string? current, ManagedOption managed)
    {
        var applied = managed.Applied;
        var addedTokens = managed.AddedTokens;
        if (current is null || string.IsNullOrEmpty(applied) || string.IsNullOrEmpty(addedTokens) ||
            !applied.EndsWith(addedTokens, StringComparison.OrdinalIgnoreCase) ||
            !ContainsManagedOption(current, applied))
            return current;
        if (current == applied) return managed.Before;

        var match = current.IndexOf(applied, StringComparison.Ordinal);
        if (current.IndexOf(applied, match + applied.Length, StringComparison.Ordinal) >= 0)
            return current;
        var tokenStart = match + applied.Length - addedTokens.Length;
        var start = tokenStart;
        var end = match + applied.Length;
        if (start > 0 && char.IsWhiteSpace(current[start - 1])) start--;
        else if (end < current.Length && char.IsWhiteSpace(current[end])) end++;
        var remaining = current.Remove(start, end - start);
        return string.IsNullOrWhiteSpace(remaining) ? managed.Before : remaining;
    }

    private static bool ContainsManagedOption(string? current, string applied)
    {
        if (current is null) return false;
        var index = current.IndexOf(applied, StringComparison.Ordinal);
        while (index >= 0)
        {
            var startsAtBoundary = index == 0 || char.IsWhiteSpace(current[index - 1]);
            var end = index + applied.Length;
            if (startsAtBoundary && (end == current.Length || char.IsWhiteSpace(current[end]))) return true;
            index = current.IndexOf(applied, index + 1, StringComparison.Ordinal);
        }
        return false;
    }

    private static bool HasToken(string? option, string token) => token switch
    {
        "-onlinefix" => OnlineFix.IsMatch(option ?? ""),
        "-realappid" => RealAppId.IsMatch(option ?? ""),
        "-dlc" => Dlc.IsMatch(option ?? ""),
        _ => false
    };

    private static string? FindActiveAccount(string steamDirectory)
    {
        var file = Path.Combine(steamDirectory, "config", "loginusers.vdf");
        if (!File.Exists(file)) return null;
        return SteamVdfGuard.FindActiveAccount(File.ReadAllText(file), SteamIdBase);
    }
}
