/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// Repairs a Unity project's <c>.gitattributes</c> when the project folder is nested inside a
    /// git repository instead of being the repository root (issue #1066).
    ///
    /// Git only allows <c>[attr]name ...</c> macro definitions in the top-level
    /// <c>.gitattributes</c>. The widely used Unity template defines its <c>lfs</c>,
    /// <c>unity-json</c> and <c>unity-yaml</c> macros that way, so a copy of the template inside a
    /// nested project folder makes every git command print "not allowed" warnings and silently
    /// disables every rule that uses those macros.
    ///
    /// The repair is deliberately narrow: it never creates the file, it leaves the file untouched
    /// when the project is the git root (or is not in a repository at all, where the macros are
    /// legal), and when the project is nested it only rewrites a file that actually contains macro
    /// definitions — expanding each macro use inline and dropping the definition lines, which
    /// preserves the template's intent at any depth. Pure BCL so the engine-free test suite can
    /// compile it directly.
    /// </summary>
    internal static class GitAttributesRepair
    {
        /// <summary>
        /// Rewrites <c>&lt;projectRoot&gt;/.gitattributes</c> in place when the project is nested in a
        /// git repository and the file contains <c>[attr]</c> macro definitions. Returns true when
        /// the file was rewritten.
        /// </summary>
        public static bool RepairProjectGitAttributes(string projectRoot)
        {
            if (string.IsNullOrEmpty(projectRoot) || !IsNestedInGitRepository(projectRoot))
                return false;

            var file = Path.Combine(projectRoot, ".gitattributes");
            if (!File.Exists(file))
                return false;

            var content = File.ReadAllText(file);
            var repaired = ExpandMacroDefinitions(content);
            if (repaired == null)
                return false;

            File.WriteAllText(file, repaired);
            return true;
        }

        /// <summary>
        /// True when an ancestor of <paramref name="projectRoot"/> is a git repository root but the
        /// project folder itself is not. A <c>.git</c> entry may be a directory (normal clone) or a
        /// file (worktree / submodule), so both count.
        /// </summary>
        internal static bool IsNestedInGitRepository(string projectRoot)
        {
            var directory = new DirectoryInfo(Path.GetFullPath(projectRoot));
            if (HasGitEntry(directory))
                return false;

            for (var ancestor = directory.Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                if (HasGitEntry(ancestor))
                    return true;
            }
            return false;
        }

        static bool HasGitEntry(DirectoryInfo directory)
        {
            var gitEntry = Path.Combine(directory.FullName, ".git");
            return Directory.Exists(gitEntry) || File.Exists(gitEntry);
        }

        /// <summary>
        /// Returns the content with every <c>[attr]name attrs...</c> definition removed and each use
        /// of <c>name</c> replaced by the attributes it stood for, or null when the content defines
        /// no macros (nothing to repair). Line endings follow the original file.
        /// </summary>
        internal static string? ExpandMacroDefinitions(string content)
        {
            var newline = content.Contains("\r\n") ? "\r\n" : "\n";
            var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

            var macros = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                if (TryParseMacroDefinition(line, out var name, out var attributes))
                    macros[name] = attributes;
            }
            if (macros.Count == 0)
                return null;

            var builder = new StringBuilder();
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (TryParseMacroDefinition(line, out _, out _))
                    continue;
                var expandedLine = ExpandMacroUses(line, macros);
                if (expandedLine == null)
                    return null; // cyclic macro definitions: leave the file untouched
                builder.Append(expandedLine);
                if (i < lines.Length - 1)
                    builder.Append(newline);
            }
            return builder.ToString();
        }

        static bool TryParseMacroDefinition(string line, out string name, out string[] attributes)
        {
            name = string.Empty;
            attributes = Array.Empty<string>();

            var trimmed = line.TrimStart();
            if (!trimmed.StartsWith("[attr]", StringComparison.Ordinal))
                return false;

            var tokens = SplitTokens(trimmed.Substring("[attr]".Length));
            if (tokens.Length == 0)
                return false;

            name = tokens[0];
            attributes = new string[tokens.Length - 1];
            Array.Copy(tokens, 1, attributes, 0, attributes.Length);
            return true;
        }

        // Returns the line with macro uses expanded, the line unchanged when it uses no macro,
        // or null when expansion hits a macro cycle (the caller then leaves the file untouched
        // rather than writing dangling macro references).
        static string? ExpandMacroUses(string line, Dictionary<string, string[]> macros)
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0 || trimmed[0] == '#')
                return line;

            // The first token is the path pattern; only the attribute tokens after it can be
            // macro uses. A quoted pattern may contain spaces (and escaped quotes) and is kept
            // verbatim. Rebuild the line keeping the original spacing before the first
            // attribute token, so aligned templates stay aligned.
            var patternEnd = IndexOfPatternEnd(line);
            if (patternEnd < 0)
                return line;

            var rest = line.Substring(patternEnd);
            var tokens = SplitTokens(rest);
            var expanded = new List<string>();
            var changed = false;
            foreach (var token in tokens)
            {
                if (!ExpandToken(token, macros, new HashSet<string>(StringComparer.Ordinal),
                        expanded, ref changed))
                    return null;
            }
            if (!changed)
                return line;
            if (expanded.Count == 0)
                return line.Substring(0, patternEnd);

            var separatorEnd = 0;
            while (separatorEnd < rest.Length && char.IsWhiteSpace(rest[separatorEnd]))
                separatorEnd++;
            return line.Substring(0, patternEnd) + rest.Substring(0, separatorEnd) +
                   string.Join(" ", expanded);
        }

        // Expands one attribute token into <paramref name="expanded"/>. A set macro is replaced
        // by its attributes, recursively (a macro may reference another macro), with cycle
        // detection. An unset (-name) or unspecified (!name) macro is dropped: git expands a
        // macro only when it is set, so -lfs leaves filter/diff/merge/text unspecified rather
        // than inverting them to -filter -diff -merge text. Returns false on a macro cycle.
        static bool ExpandToken(string token, Dictionary<string, string[]> macros,
            HashSet<string> visiting, List<string> expanded, ref bool changed)
        {
            if (macros.TryGetValue(token, out var attributes))
            {
                if (!visiting.Add(token))
                    return false;
                changed = true;
                foreach (var attribute in attributes)
                {
                    if (!ExpandToken(attribute, macros, visiting, expanded, ref changed))
                        return false;
                }
                visiting.Remove(token);
                return true;
            }
            if (token.Length > 1 && (token[0] == '-' || token[0] == '!') &&
                macros.ContainsKey(token.Substring(1)))
            {
                changed = true;
                return true;
            }
            expanded.Add(token);
            return true;
        }

        // Index just past the path pattern, or -1 when the line has no attribute tokens.
        // Handles a C-style quoted pattern ("Assets/Some Folder/*.png", with \" escapes)
        // and backslash-escaped characters in an unquoted pattern.
        static int IndexOfPatternEnd(string line)
        {
            var i = 0;
            while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
                i++;
            if (i < line.Length && line[i] == '"')
            {
                i++;
                while (i < line.Length && line[i] != '"')
                {
                    if (line[i] == '\\' && i + 1 < line.Length)
                        i++;
                    i++;
                }
                if (i >= line.Length)
                    return -1; // unterminated quote: leave the line alone
                i++; // past the closing quote
                return i < line.Length && (line[i] == ' ' || line[i] == '\t') ? i : -1;
            }
            for (; i < line.Length; i++)
            {
                if (line[i] == '\\' && i + 1 < line.Length)
                    i++;
                else if (line[i] == ' ' || line[i] == '\t')
                    return i;
            }
            return -1;
        }

        static string[] SplitTokens(string text)
            => text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
