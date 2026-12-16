using SteamKit2;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CN_GreenLumaGUI.tools;

/// <summary>Checks a text edit with SteamKit's independent KeyValues parser before it reaches disk.</summary>
internal static class SteamVdfGuard
{
    internal readonly record struct LaunchOptionChange(string? Before, string? After);

    internal static string? FindActiveAccount(string loginUsers, long steamIdBase)
    {
        var users = Parse(loginUsers);
        if (!string.Equals(users.Name, "users", StringComparison.OrdinalIgnoreCase)) return null;
        var account = (users.Children ?? new List<KeyValue>())
            .Where(node => long.TryParse(node.Name, out var id) && id > steamIdBase)
            .OrderByDescending(node => ChildValue(node, "AutoLogin") == "1")
            .ThenByDescending(node => long.TryParse(ChildValue(node, "Timestamp"), out var time) ? time : 0)
            .FirstOrDefault();
        return account is null ? null : (long.Parse(account.Name!) - steamIdBase).ToString();
    }

    internal static void Validate(string original, string edited, IReadOnlyDictionary<long, LaunchOptionChange> changes)
    {
        var before = Parse(original);
        var after = Parse(edited);
        if (!string.Equals(before.Name, "UserLocalConfigStore", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(after.Name, "UserLocalConfigStore", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Steam localconfig.vdf has an unexpected root section.");
        foreach (var (id, change) in changes)
        {
            if (!string.Equals(GetLaunchOption(before, id), change.Before, StringComparison.Ordinal) ||
                !string.Equals(GetLaunchOption(after, id), change.After, StringComparison.Ordinal))
                throw new InvalidDataException("Steam VDF launch option differs from the planned change.");
        }

        var ids = changes.Keys.Select(id => id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var beforeSnapshot = Snapshot(before, Array.Empty<string>(), ids);
        var afterSnapshot = Snapshot(after, Array.Empty<string>(), ids);
        if (!Equal(beforeSnapshot, afterSnapshot))
            throw new InvalidDataException("Steam VDF contains changes outside the requested launch options.");
    }

    private static KeyValue Parse(string source)
    {
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(source));
            var root = new KeyValue();
            if (!root.ReadAsText(stream) || string.IsNullOrEmpty(root.Name))
                throw new InvalidDataException("SteamKit could not parse the Steam VDF.");
            return root;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException("SteamKit could not parse the Steam VDF.", ex);
        }
    }

    private static string? GetLaunchOption(KeyValue root, long id)
    {
        var node = root;
        foreach (var part in new[] { "Software", "Valve", "Steam", "apps", id.ToString(), "LaunchOptions" })
        {
            var matches = (node.Children ?? new List<KeyValue>())
                .Where(child => string.Equals(child.Name, part, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            if (matches.Length > 1)
                throw new InvalidDataException($"Ambiguous Steam VDF section: {part}");
            if (matches.Length == 0) return null;
            node = matches[0];
        }
        return node.Value;
    }

    private static string? ChildValue(KeyValue parent, string name)
    {
        var matches = (parent.Children ?? new List<KeyValue>())
            .Where(child => string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        if (matches.Length > 1) throw new InvalidDataException($"Ambiguous Steam VDF section: {name}");
        return matches.Length == 0 ? null : matches[0].Value;
    }

    private sealed record VdfSnapshot(string Name, string? Value, List<VdfSnapshot> Children);

    private static VdfSnapshot? Snapshot(KeyValue node, string[] parentPath, HashSet<string> ids)
    {
        var name = node.Name ?? throw new InvalidDataException("Steam VDF contains an unnamed entry.");
        var path = parentPath.Append(name).ToArray();
        if (IsTargetOption(path, ids)) return null;
        var children = (node.Children ?? new List<KeyValue>()).Select(child => Snapshot(child, path, ids))
            .Where(child => child is not null).Cast<VdfSnapshot>().ToList();
        if (children.Count == 0 && node.Value is null && IsEmptyManagedPath(path, ids))
            return null;
        return new VdfSnapshot(name, node.Value, children);
    }

    private static bool IsTargetOption(string[] path, HashSet<string> ids) =>
        path.Length == 7 && IsManagedPrefix(path) && ids.Contains(path[5]) &&
        path[6].Equals("LaunchOptions", StringComparison.OrdinalIgnoreCase);

    private static bool IsEmptyManagedPath(string[] path, HashSet<string> ids) =>
        path.Length is >= 2 and <= 6 && IsManagedPrefix(path) &&
        (path.Length < 6 || ids.Contains(path[5]));

    private static bool IsManagedPrefix(string[] path)
    {
        var prefix = new[] { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps" };
        for (var index = 0; index < Math.Min(path.Length, prefix.Length); index++)
            if (!path[index].Equals(prefix[index], StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static bool Equal(VdfSnapshot? left, VdfSnapshot? right)
    {
        if (left is null || right is null) return left is null && right is null;
        return left.Name == right.Name && left.Value == right.Value &&
            left.Children.Count == right.Children.Count &&
            left.Children.Zip(right.Children).All(pair => Equal(pair.First, pair.Second));
    }
}
