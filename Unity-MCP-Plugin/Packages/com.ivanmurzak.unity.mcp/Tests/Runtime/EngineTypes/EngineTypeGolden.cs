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
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>
    /// What agents read, byte for byte: schema and type texts, what arguments became, results and errors of the matrix and the
    /// plugin's own tools/list, one line per text (the bare type and tools/list) or a hash per
    /// cell (the other shapes) in Tests/Goldens~/&lt;Unity version&gt;-&lt;editor|runtime&gt;.tsv. Opt-in, for
    /// changes that must not alter a text (some texts depend on the graphics device and the installed packages):
    /// UNITY_MCP_GOLDEN=check compares (run with -testFilter EngineType: other fixtures leave objects
    /// in the scene), =record writes the files, =record-full writes them
    /// with every text in full, to see what a hash hides: record both sides into two folders and diff (record with UNITY_MCP_ENGINE_TYPES_FULL=1: all shapes). EditMode has the
    /// Editor's file, PlayMode the runtime one. UNITY_MCP_GOLDEN_DIR is another folder (the only one a player has).
    /// </summary>
    public static class EngineTypeGolden
    {
        // Longer texts than this are cut and end with the hash of the whole.
        const int MaxLength = 600;

        static readonly Dictionary<string, Dictionary<string, string>> Goldens = new Dictionary<string, Dictionary<string, string>>();
        static readonly Dictionary<string, HashSet<string>> Seen = new Dictionary<string, HashSet<string>>();
        static readonly Dictionary<string, SortedDictionary<string, string>> Recorded = new Dictionary<string, SortedDictionary<string, string>>();

        static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

        static readonly bool Recording = Env("UNITY_MCP_GOLDEN") is "record" or "record-full";
        static readonly bool InFull = Env("UNITY_MCP_GOLDEN") == "record-full";
        static readonly bool Checking = Env("UNITY_MCP_GOLDEN") == "check";

        /// <summary>Texts are recorded or compared in this run.</summary>
        public static bool On => Recording || Checking;

        static string? Folder => Env("UNITY_MCP_GOLDEN_DIR") ?? (Application.isEditor ? Path.GetFullPath("Packages/com.ivanmurzak.unity.mcp/Tests/Goldens~") : null);

        static string FileOf(string folder, string name) => Path.Combine(folder, Application.unityVersion + "-" + name + ".tsv");

        /// <summary>
        /// Ids, handles and what differs per run or machine, masked; the argument preamble, which never changes, is §.
        /// </summary>
        public static string Normal(string text)
        {
            text = text.Replace("\r\n", "\n");
            text = Regex.Replace(text, "Argument types — give these arguments as RQL values[^\n]*:", "§");
            text = Regex.Replace(text, "(?<=\\w)#-?[0-9]+", "#ID");
            text = Regex.Replace(text, "(?<=\\w)@[0-9]+", "@N");
            text = Regex.Replace(text, "(?i)((?:instanceID|\\w+EntityId|entityId|randomSeed|sceneCullingMask|m_Ptr|nativePtr\\w*|handle)\"?[:=] ?[\"']?)-?[0-9][0-9:]*", "$1ID");
            // Unity gives uninitialized memory: an Animator without an avatar, the colors a particle gradient does not use.
            text = Regex.Replace(text, "(?<=bodyRotation:\")[^\"]*", "MEMORY");
            text = Regex.Replace(text, "colorMax:\"[^\"]*\",colorMin:\"[^\"]*\",color:\"[^\"]*\",gradient:", "MEMORY,gradient:");
            text = Regex.Replace(text, "(color(?:Max|Min)?\\\\*\":\\\\*\")[^\"\\\\]*", "$1MEMORY"); // the same as a map key (JSON)
            text = Regex.Replace(text, "(?m)^-?[0-9]+(?=\\|EngineTypeMatrix)", "ID"); // the InstanceID column
            text = Regex.Replace(text, "isDone:(?:true|false),progress:[0-9.]+", "isDone:…");
            text = Regex.Replace(text, "InitTestScene[0-9a-f-]+", "InitTestScene");
            return text.Replace(Application.unityVersion, "UNITY").Replace(UnityMcpPlugin.Version, "PLUGIN");
        }

        static string Hash(string text)
        {
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(6).Select(b => b.ToString("x2")));
        }

        static string Line(string text, bool brief)
        {
            var line = Normal(text);
            if (!InFull && brief) return Hash(line);
            if (!InFull && line.Length > MaxLength) line = line.Substring(0, MaxLength) + "…" + line.Length + " " + Hash(line);
            return line.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t").Replace("\r", "\\r");
        }

        /// <summary>Compare a text with its golden (or record it); a difference is added to <paramref name="found"/>.</summary>
        public static void Check(string name, string key, string text, List<string> found, bool brief = false)
        {
            if (!On) return;
            key = key.Replace("\t", "\\t").Replace("\n", "\\n");
            var line = Line(text, brief);
            if (Recording)
            {
                if (!Recorded.TryGetValue(name, out var recorded)) Recorded[name] = recorded = new SortedDictionary<string, string>(StringComparer.Ordinal);
                recorded[key] = line;
                return;
            }
            if (!Goldens.TryGetValue(name, out var goldens)) Goldens[name] = goldens = Read(name);
            if (goldens.Count == 0) throw new InvalidOperationException("no goldens in " + Folder + " for " + Application.unityVersion + "-" + name + ": record them first (UNITY_MCP_GOLDEN=record, UNITY_MCP_ENGINE_TYPES_FULL=1)");
            if (!Seen.TryGetValue(name, out var seen)) Seen[name] = seen = new HashSet<string>(StringComparer.Ordinal);
            seen.Add(key);
            goldens.TryGetValue(key, out var golden);
            if (golden != line) found.Add($"golden: {key}\n  was {golden ?? "(none)"}\n  now {line}");
        }

        static Dictionary<string, string> Read(string name) =>
            Folder is { } folder && File.Exists(FileOf(folder, name))
                ? File.ReadAllLines(FileOf(folder, name)).Select(l => l.Split('\t')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1], StringComparer.Ordinal)
                : new Dictionary<string, string>();

        /// <summary>
        /// A line of an exploratory run (UNITY_MCP_ENGINE_TYPES_OUT: a file), written at once: a direction when it starts, then what
        /// it found, so the last line names a cell that hangs or crashes.
        /// </summary>
        public static void Outcome(string cell, List<string>? found, long ms = 0)
        {
            if (Env("UNITY_MCP_ENGINE_TYPES_OUT") is { } file)
                File.AppendAllText(file, cell + "\t" + (found == null ? "started" : ms + "\t" + string.Join(" ;; ", found.Select(f => f.Replace("\n", "\\n").Replace("\t", "\\t")))) + "\n");
        }

        // "Type: shape|what": the type.
        static string TypeOf(string key) => key.Substring(0, Math.Max(0, key.IndexOf(": ", StringComparison.Ordinal)));

        /// <summary>Goldens of the types that ran which nothing produced (full product): a direction that is not run any more.</summary>
        public static IReadOnlyList<string> NotProduced(string name)
        {
            if (!Checking || !EngineTypeMatrix.Full || !Seen.TryGetValue(name, out var seen) || !Goldens.TryGetValue(name, out var goldens)) return Array.Empty<string>();
            var types = new HashSet<string>(seen.Select(TypeOf), StringComparer.Ordinal);
            return goldens.Keys.Where(k => TypeOf(k).Length > 0 && types.Contains(TypeOf(k)) && !seen.Contains(k)).ToList();
        }

        public static void Save(string name)
        {
            if (Recording && Folder is { } folder && Recorded.TryGetValue(name, out var recorded))
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(FileOf(folder, name), string.Concat(recorded.Select(r => r.Key + "\t" + r.Value + "\n")), new UTF8Encoding(false));
            }
            Recorded.Remove(name);
            Seen.Remove(name);
            Goldens.Remove(name);
        }
    }
}
