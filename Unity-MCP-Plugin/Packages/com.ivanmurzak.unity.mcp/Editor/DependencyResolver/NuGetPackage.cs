/*
+------------------------------------------------------------------+
|  Author: Ivan Murzak (https://github.com/IvanMurzak)             |
|  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    |
|  Copyright (c) 2025 Ivan Murzak                                  |
|  Licensed under the Apache License, Version 2.0.                 |
|  See the LICENSE file in the project root for more information.   |
+------------------------------------------------------------------+
*/

#nullable enable

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// Represents a NuGet package dependency with its ID and version.
    /// </summary>
    readonly struct NuGetPackage
    {
        /// <summary>NuGet package ID (e.g., "System.Text.Json").</summary>
        public readonly string Id;

        /// <summary>Package version (e.g., "10.0.3").</summary>
        public readonly string Version;

        /// <summary>
        /// If true, the runtime plugin needs this package: its DLLs and everything they need reach game builds with the
        /// player opt-in (<see cref="NuGetBuildInclusion"/>). If false, its DLLs stay in the Editor unless another package
        /// brings them into builds.
        /// </summary>
        public readonly bool IncludeInBuild;

        public NuGetPackage(string id, string version, bool includeInBuild = false)
        {
            Id = id;
            Version = version;
            IncludeInBuild = includeInBuild;
        }

        /// <summary>
        /// The .nupkg download URL from NuGet v3 flat container API.
        /// </summary>
        public string DownloadUrl
        {
            get
            {
                var lowerId = Id.ToLowerInvariant();
                var lowerVersion = Version.ToLowerInvariant();
                return $"{NuGetConfig.NuGetBaseUrl}/{lowerId}/{lowerVersion}/{lowerId}.{lowerVersion}.nupkg";
            }
        }

        /// <summary>
        /// Cached .nupkg filename.
        /// </summary>
        public string CacheFileName => $"{Id}.{Version}.nupkg";

        public override string ToString() => $"{Id} {Version}";
    }

    /// <summary>A package earlier plugin versions installed and this one does not use (<see cref="NuGetConfig.RetiredPackages"/>).</summary>
    sealed class RetiredPackage
    {
        /// <param name="id">NuGet package id.</param>
        /// <param name="dll">Its DLL in <see cref="NuGetConfig.InstallPath"/>.</param>
        /// <param name="replacement">What has its types now.</param>
        /// <param name="harmlessSince">The first version that only forwards to the replacement, so it may stay.</param>
        public RetiredPackage(string id, string dll, string replacement, string harmlessSince)
        {
            Id = id;
            Dll = dll;
            Replacement = replacement;
            HarmlessSince = new System.Version(harmlessSince);
        }

        public string Id { get; }
        public string Dll { get; }
        public string Replacement { get; }
        public System.Version HarmlessSince { get; }
    }
}
