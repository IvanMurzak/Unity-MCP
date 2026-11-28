/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using com.IvanMurzak.Unity.MCP.Editor.DependencyResolver;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.PackageManager;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// Build preprocessor that extracts and merges link.xml files from all packages.
    /// This ensures proper code stripping preservation during IL2CPP builds (Unity reads link.xml files from Assets/
    /// only): without it an IL2CPP player that includes Unity-MCP strips what it reaches by reflection (SignalR:
    /// TypeInitializationException in HubConnection; RQL and the engine members its values need). Unity-MCP's own link.xml files are merged only into builds
    /// that include it (<see cref="PlayerBuildOptIn"/>).
    /// </summary>
    public class LinkExtractor : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        const string FileName = "link.xml";
        const string MergedFolderName = "packages-merged-link";

        string MergedFolder => Path.Combine(Application.dataPath, MergedFolderName);
        string MergedLinkFilePath => Path.Combine(MergedFolder, FileName);

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            // A failed build skips OnPostprocessBuild: never let its merged file reach this one.
            DeleteMergedFolder();

            // Without the player opt-in the build has no Unity-MCP assembly to preserve. Merging our link.xml anyway
            // would make Unity keep the engine types it lists, and its own copies of the BCL assemblies (Microsoft.Extensions.*,
            // Microsoft.Bcl.* from the BCLExtensions of Unity 6.6 and newer), in a player that never uses them. The link.xml files of
            // other packages are still merged.
            CreateMergedLinkFromPackages(includeUnityMcp: PlayerBuildOptIn.IsIncludedIn(report));
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            CleanupTemporaryFiles();
        }

        void CreateMergedLinkFromPackages(bool includeUnityMcp)
        {
            var request = Client.List();

            // Wait for package manager request to complete
            while (!request.IsCompleted)
            {
                System.Threading.Thread.Sleep(10); // Prevent busy-wait CPU spinning
            }

            if (request.Status == StatusCode.Success)
            {
                var linkXmlFiles = CollectLinkXmlFiles(request.Result.Where(package => includeUnityMcp || !IsUnityMcpPackage(package.name)));
                if (linkXmlFiles.Count == 0)
                    return;

                MergeAndSaveLinkFiles(linkXmlFiles);
            }
            else if (request.Status >= StatusCode.Failure)
            {
                Debug.LogError($"[LinkExtractor] Failed to list packages: {request.Error.message}");
            }
        }

        /// <summary>The plugin and its extensions (<c>com.ivanmurzak.unity.mcp</c>, <c>com.ivanmurzak.unity.mcp.*</c>).</summary>
        internal static bool IsUnityMcpPackage(string packageName)
            => packageName == ServerBinaryUpdateWatcher.UnityMcpPackageName
               || packageName.StartsWith(ServerBinaryUpdateWatcher.UnityMcpPackageName + ".", System.StringComparison.Ordinal);

        List<string> CollectLinkXmlFiles(IEnumerable<UnityEditor.PackageManager.PackageInfo> packages)
        {
            var xmlPaths = new List<string>();

            foreach (var package in packages)
            {
                if (string.IsNullOrEmpty(package.resolvedPath))
                    continue;

                var packageLinkFiles = Directory.EnumerateFiles(
                    package.resolvedPath,
                    FileName,
                    SearchOption.AllDirectories
                );

                xmlPaths.AddRange(packageLinkFiles);
            }

            return xmlPaths;
        }

        void MergeAndSaveLinkFiles(List<string> xmlPaths)
        {
            var xmlDocuments = new List<XDocument>();

            // Load XML files with error handling
            foreach (var path in xmlPaths)
            {
                try
                {
                    var doc = XDocument.Load(path);
                    if (doc.Root?.Name.LocalName == "linker")
                    {
                        xmlDocuments.Add(doc);
                    }
                    else
                    {
                        Debug.LogWarning($"[LinkExtractor] Skipping invalid link.xml (no 'linker' root): {path}");
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[LinkExtractor] Failed to load {path}: {ex.Message}");
                }
            }

            if (xmlDocuments.Count == 0)
                return;

            var mergedXml = LinkXmlMerger.Merge(xmlDocuments);

            if (!Directory.Exists(MergedFolder))
                Directory.CreateDirectory(MergedFolder);

            mergedXml.Save(MergedLinkFilePath);

            Debug.Log($"[LinkExtractor] Merged {xmlDocuments.Count} link.xml files ({mergedXml.Root!.Elements().Count()} unique elements) to {MergedLinkFilePath}");
        }

        void CleanupTemporaryFiles()
        {
            DeleteMergedFolder();
            UnityEditor.AssetDatabase.Refresh();
        }

        void DeleteMergedFolder()
        {
            if (Directory.Exists(MergedFolder))
                Directory.Delete(MergedFolder, recursive: true);

            var metaFilePath = MergedFolder + ".meta";
            if (File.Exists(metaFilePath))
                File.Delete(metaFilePath);
        }
    }
}