using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Linq;
using System.Text.RegularExpressions;

namespace CN_GreenLumaGUI.tools;

/// <summary>Installs the two files from InsaneFamilyPatch 1.2.1 beside steam.exe.</summary>
public static class FamilyPatchManager
{
    public const string Version = "1.2.1";
    private const string MarkerName = ".cn-greenlumagui-family-patch.json";
    private const string BackupSuffix = ".cn-greenlumagui.backup";
    private static readonly Regex OverrideDllName = new(
        @"^InsaneFamily(?:Patch)?(?:[._ -]?v?(?<version>\d+(?:\.\d+){1,3}))?\.dll$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Dictionary<string, string> ExpectedHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["InsaneFamily.dll"] = "0E137AC0F8B4245B3E2C4495DA717ACC33FD8B9A65AEC8729D8F05DC5EFA19D8",
        ["xinput1_4.dll"] = "4DCD3F1AF0B07C89DA7D4116D895716ABDFEF1D3564014B83D626D05B6673E47",
    };

    private sealed class InstalledFile
    {
        public string Hash { get; set; } = "";
        public bool HadOriginal { get; set; }
    }

    private sealed class Installation
    {
        public string Version { get; set; } = "";
        public Dictionary<string, InstalledFile> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static void Apply(string steamExePath, bool enabled)
    {
        if (!File.Exists(steamExePath) || !string.Equals(Path.GetFileName(steamExePath), "steam.exe", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("Steam executable was not found.", steamExePath);
        var steamDirectory = Path.GetDirectoryName(Path.GetFullPath(steamExePath))!;
        if (enabled && Is32BitExecutable(steamExePath))
            throw new InvalidOperationException(LocalizationService.GetString("FamilyPatch_Requires64Bit"));

        var payloads = enabled ? LoadPayloads(GLFileTools.GreenLumaOverrideDir)
            : new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        ApplyToDirectory(steamDirectory, enabled, payloads);
    }

    internal static Dictionary<string, byte[]> LoadPayloads(string overrideDirectory)
    {
        var payloads = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var overrideDll = FindOverrideDll(overrideDirectory);
        foreach (var (name, expectedHash) in ExpectedHashes)
        {
            if (name == "InsaneFamily.dll" && overrideDll is not null)
            {
                payloads[name] = File.ReadAllBytes(overrideDll);
                OutAPI.PrintLog($"Family patch DLL override: {Path.GetFileName(overrideDll)}");
                continue;
            }
            var resourceName = $"CN_GreenLumaGUI.DLLInjector.{name}.b64";
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Missing embedded resource: {resourceName}");
            using var reader = new StreamReader(stream);
            var bytes = Convert.FromBase64String(reader.ReadToEnd());
            if (!string.Equals(Hash(bytes), expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Invalid embedded family patch file: {name}");
            payloads[name] = bytes;
        }
        return payloads;
    }

    internal static string? FindOverrideDll(string overrideDirectory)
    {
        if (!Directory.Exists(overrideDirectory)) return null;
        return Directory.EnumerateFiles(overrideDirectory)
            .Select(path => (Path: path, Match: OverrideDllName.Match(Path.GetFileName(path))))
            .Where(candidate => candidate.Match.Success)
            .Select(candidate => (candidate.Path,
                Version: System.Version.TryParse(candidate.Match.Groups["version"].Value, out var version) ? version : null))
            .OrderByDescending(candidate => candidate.Version is not null)
            .ThenByDescending(candidate => candidate.Version)
            .ThenBy(candidate => Path.GetFileName(candidate.Path), StringComparer.OrdinalIgnoreCase)
            .Select(candidate => candidate.Path)
            .FirstOrDefault();
    }

    /// <summary>Checks both deployed files, including changes or quarantine after installation.</summary>
    public static string[] FindMissingOrChangedFiles(string steamExePath)
        => FindMissingOrChangedFiles(steamExePath, GLFileTools.GreenLumaOverrideDir);

    internal static string[] FindMissingOrChangedFiles(string steamExePath, string overrideDirectory)
    {
        var steamDirectory = Path.GetDirectoryName(Path.GetFullPath(steamExePath))
            ?? throw new DirectoryNotFoundException("Steam directory not found.");
        var expectedHashes = new Dictionary<string, string>(ExpectedHashes, StringComparer.OrdinalIgnoreCase);
        var overrideDll = FindOverrideDll(overrideDirectory);
        if (overrideDll is not null)
            expectedHashes["InsaneFamily.dll"] = Hash(File.ReadAllBytes(overrideDll));
        return expectedHashes
            .Where(entry => !MatchesExpectedHash(Path.Combine(steamDirectory, entry.Key), entry.Value))
            .Select(entry => entry.Key)
            .ToArray();
    }

    private static bool MatchesExpectedHash(string path, string expectedHash)
    {
        try
        {
            return File.Exists(path) && string.Equals(Hash(File.ReadAllBytes(path)), expectedHash, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool Is32BitExecutable(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 64) return false;
        stream.Position = 0x3C;
        var peOffset = reader.ReadInt32();
        if (peOffset < 0 || peOffset > stream.Length - 6) return false;
        stream.Position = peOffset;
        if (reader.ReadUInt32() != 0x00004550) return false;
        return reader.ReadUInt16() == 0x014C;
    }

    // Also used by tests with disposable directories and fixture bytes.
    internal static void ApplyToDirectory(string directory, bool enabled, IReadOnlyDictionary<string, byte[]> payloads)
    {
        var markerPath = Path.Combine(directory, MarkerName);
        Installation installation;
        if (File.Exists(markerPath))
        {
            installation = JsonSerializer.Deserialize<Installation>(File.ReadAllText(markerPath))
                ?? throw new InvalidDataException("Invalid family patch installation record.");
        }
        else
        {
            installation = new Installation();
        }

        if (enabled)
        {
            foreach (var (name, bytes) in payloads)
            {
                if (Path.GetFileName(name) != name)
                    throw new InvalidDataException("Invalid family patch file name.");
                var target = Path.Combine(directory, name);
                var backup = target + BackupSuffix;
                var newHash = Hash(bytes);
                if (installation.Files.TryGetValue(name, out var installed))
                {
                    if (installed.HadOriginal && !File.Exists(backup))
                        throw new IOException($"Family patch backup is missing: {backup}");
                    // Security software may have removed an app-owned DLL since the last launch.
                    if (!File.Exists(target))
                    {
                        File.WriteAllBytes(target, bytes);
                        installed.Hash = newHash;
                        continue;
                    }
                    if (!string.Equals(Hash(File.ReadAllBytes(target)), installed.Hash, StringComparison.OrdinalIgnoreCase))
                        throw new IOException($"Family patch file changed outside this application: {target}");
                    if (!string.Equals(installed.Hash, newHash, StringComparison.OrdinalIgnoreCase))
                    {
                        File.WriteAllBytes(target, bytes);
                        installed.Hash = newHash;
                    }
                    continue;
                }

                // An identical file placed by the user is not owned or removed by this application.
                if (File.Exists(target) && string.Equals(Hash(File.ReadAllBytes(target)), newHash, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (File.Exists(backup))
                    throw new IOException($"Existing family patch backup would be overwritten: {backup}");
                var hadOriginal = File.Exists(target);
                if (hadOriginal)
                    File.Copy(target, backup);
                File.WriteAllBytes(target, bytes);
                installation.Files[name] = new InstalledFile { Hash = newHash, HadOriginal = hadOriginal };
            }
            installation.Version = Version;
            if (installation.Files.Count > 0)
                File.WriteAllText(markerPath, JsonSerializer.Serialize(installation));
        }
        else
        {
            foreach (var (name, installed) in installation.Files)
            {
                var target = Path.Combine(directory, name);
                var backup = target + BackupSuffix;
                // A quarantined app-owned DLL is already absent; still restore any original file.
                if (File.Exists(target) && !string.Equals(Hash(File.ReadAllBytes(target)), installed.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Family patch file changed outside this application: {target}");
                if (installed.HadOriginal && !File.Exists(backup))
                    throw new IOException($"Family patch backup is missing: {backup}");
            }
            foreach (var (name, installed) in installation.Files)
            {
                var target = Path.Combine(directory, name);
                var backup = target + BackupSuffix;
                File.Delete(target);
                if (installed.HadOriginal)
                    File.Move(backup, target);
            }
            if (File.Exists(markerPath))
                File.Delete(markerPath);
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
