using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CN_GreenLumaGUI.tools;

/// <summary>Edits a Steam VDF value without serializing the rest of localconfig.vdf.</summary>
internal static class SteamVdfText
{
    internal static string? GetLaunchOptions(string text, long appId)
    {
        var app = FindApp(Parse(text), appId);
        return app is null ? null : Child(app, "LaunchOptions")?.Value;
    }

    internal static string SetLaunchOptions(string text, long appId, string? value)
    {
        // Reparse after each edit, so all offsets refer to the current text.
        var roots = Parse(text);
        var root = roots.FirstOrDefault(node => node.Key.Equals("UserLocalConfigStore", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("Steam localconfig.vdf has no UserLocalConfigStore section.");
        var parent = root;
        foreach (var name in new[] { "Software", "Valve", "Steam", "apps", appId.ToString() })
        {
            var next = Child(parent, name);
            if (next is null)
            {
                if (value is null) return text;
                return InsertObjectPath(text, parent, new[] { "Software", "Valve", "Steam", "apps", appId.ToString() }
                    .SkipWhile(part => !part.Equals(name, StringComparison.Ordinal)).ToArray(), value);
            }
            if (next.Children is null)
                throw new InvalidDataException($"Expected VDF object: {name}");
            parent = next;
        }

        var option = Child(parent, "LaunchOptions");
        if (option is null)
            return value is null ? text : InsertEntry(text, parent, $"\"LaunchOptions\"\t\"{Escape(value)}\"");
        if (option.Children is not null)
            throw new InvalidDataException("Expected VDF string: LaunchOptions");
        if (value is not null)
            return text.Remove(option.ValueStart, option.ValueEnd - option.ValueStart)
                .Insert(option.ValueStart, $"\"{Escape(value)}\"");

        var lineStart = text.LastIndexOf('\n', Math.Max(0, option.KeyStart - 1)) + 1;
        var lineEnd = text.IndexOf('\n', option.ValueEnd);
        if (lineEnd < 0) lineEnd = text.Length;
        // Remove the whole line only if the entry is alone on it.
        if (string.IsNullOrWhiteSpace(text[lineStart..option.KeyStart]) &&
            string.IsNullOrWhiteSpace(text[option.ValueEnd..lineEnd]))
            return text.Remove(lineStart, lineEnd < text.Length ? lineEnd + 1 - lineStart : lineEnd - lineStart);
        return text.Remove(option.KeyStart, option.ValueEnd - option.KeyStart);
    }

    private static Node? FindApp(List<Node> roots, long appId)
    {
        var node = roots.FirstOrDefault(item => item.Key.Equals("UserLocalConfigStore", StringComparison.OrdinalIgnoreCase));
        foreach (var name in new[] { "Software", "Valve", "Steam", "apps", appId.ToString() })
        {
            if (node is null) return null;
            node = Child(node, name);
        }
        return node;
    }

    private static Node? Child(Node parent, string key) =>
        parent.Children?.FirstOrDefault(node => node.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static string InsertObjectPath(string text, Node parent, string[] missing, string value)
    {
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var indent = GetIndent(text, parent.KeyStart);
        var entry = new StringBuilder();
        for (var i = 0; i < missing.Length; i++)
        {
            entry.Append('"').Append(missing[i]).Append('"').Append(newline)
                .Append(indent).Append(new string('\t', i + 1)).Append('{').Append(newline)
                .Append(indent).Append(new string('\t', i + 2));
        }
        entry.Append("\"LaunchOptions\"\t\"").Append(Escape(value)).Append('"').Append(newline);
        for (var i = missing.Length - 1; i >= 0; i--)
            entry.Append(indent).Append(new string('\t', i + 1)).Append('}').Append(newline);
        return InsertEntry(text, parent, entry.ToString().TrimEnd('\r', '\n'), newline, indent + "\t");
    }

    private static string InsertEntry(string text, Node parent, string entry, string? newline = null, string? indent = null)
    {
        newline ??= text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        indent ??= GetIndent(text, parent.KeyStart) + "\t";
        var lineStart = text.LastIndexOf('\n', Math.Max(0, parent.CloseStart - 1)) + 1;
        var hasOwnLine = string.IsNullOrWhiteSpace(text[lineStart..parent.CloseStart]);
        var position = hasOwnLine ? lineStart : parent.CloseStart;
        var prefix = hasOwnLine ? "" : newline;
        var suffix = hasOwnLine ? newline : newline + GetIndent(text, parent.KeyStart);
        return text.Insert(position, prefix + indent + entry + suffix);
    }

    private static string GetIndent(string text, int position)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, position - 1)) + 1;
        var end = start;
        while (end < position && (text[end] == ' ' || text[end] == '\t')) end++;
        return text[start..end];
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private sealed class Node(string key, int keyStart, int valueStart, int valueEnd, string? value, List<Node>? children, int closeStart)
    {
        internal string Key { get; } = key;
        internal int KeyStart { get; } = keyStart;
        internal int ValueStart { get; } = valueStart;
        internal int ValueEnd { get; } = valueEnd;
        internal string? Value { get; } = value;
        internal List<Node>? Children { get; } = children;
        internal int CloseStart { get; } = closeStart;
    }

    private readonly record struct Token(string Value, int Start, int End, char Kind);

    private static List<Node> Parse(string text)
    {
        var tokens = Tokenize(text);
        var index = 0;
        var result = ParseEntries(tokens, ref index, false, out _);
        if (index != tokens.Count) throw new InvalidDataException("Unexpected VDF closing brace.");
        if (result.Count != 1) throw new InvalidDataException("Steam localconfig.vdf must have one root section.");
        return result;
    }

    private static List<Node> ParseEntries(List<Token> tokens, ref int index, bool nested, out int closeStart)
    {
        var result = new List<Node>();
        closeStart = -1;
        while (index < tokens.Count)
        {
            var key = tokens[index++];
            if (key.Kind == '}')
            {
                if (!nested) throw new InvalidDataException("Unexpected VDF closing brace.");
                closeStart = key.Start;
                return result;
            }
            if (key.Kind == '{' || index >= tokens.Count)
                throw new InvalidDataException("Invalid VDF key/value pair.");
            var next = tokens[index++];
            if (next.Kind == '{')
            {
                var children = ParseEntries(tokens, ref index, true, out var end);
                result.Add(new Node(key.Value, key.Start, next.Start, next.End, null, children, end));
            }
            else if (next.Kind == '}')
                throw new InvalidDataException("Invalid VDF value.");
            else
                result.Add(new Node(key.Value, key.Start, next.Start, next.End, next.Value, null, -1));
            // KeyValues permits a platform condition after an entry.
            if (index < tokens.Count && tokens[index].Kind == 'w' &&
                tokens[index].Value.StartsWith('[') && tokens[index].Value.EndsWith(']'))
                index++;
        }
        if (nested) throw new InvalidDataException("Unclosed VDF section.");
        return result;
    }

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        for (var i = 0; i < text.Length;)
        {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                var end = text.IndexOf('\n', i + 2);
                i = end < 0 ? text.Length : end + 1;
                continue;
            }
            var start = i;
            if (text[i] is '{' or '}')
            {
                tokens.Add(new Token(text[i].ToString(), i, ++i, text[start]));
                continue;
            }
            if (text[i] == '"')
            {
                var value = new StringBuilder();
                i++;
                var closed = false;
                while (i < text.Length)
                {
                    var ch = text[i++];
                    if (ch == '"') { closed = true; break; }
                    if (ch == '\\' && i < text.Length && text[i] is '\\' or '"')
                        ch = text[i++];
                    value.Append(ch);
                }
                if (!closed) throw new InvalidDataException("Unclosed VDF string.");
                tokens.Add(new Token(value.ToString(), start, i, '"'));
                continue;
            }
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not '{' and not '}') i++;
            tokens.Add(new Token(text[start..i], start, i, 'w'));
        }
        return tokens;
    }
}
