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
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.PackageManager;

using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// Utility class for handling package operations that may trigger domain reloads.
    /// </summary>
    public static class PackageUtils
    {
        private static PackageOperations? _operations;
        private static PackageOperations Operations => _operations ??= new PackageOperations("MCP_PackageOperations");

        /// <summary>
        /// The packages installed in this project, by name. Offline: only their local state is needed.
        /// Throws when Package Manager cannot list them.
        /// </summary>
        internal static Task<Dictionary<string, PackageInfo>> ListInstalledAsync()
        {
            var completion = new TaskCompletionSource<Dictionary<string, PackageInfo>>();
            var request = Client.List(offlineMode: true);
            EditorApplication.update += OnUpdate;
            return completion.Task;

            void OnUpdate()
            {
                if (!request.IsCompleted)
                    return;

                EditorApplication.update -= OnUpdate;
                if (request.Status == StatusCode.Success)
                    completion.SetResult(request.Result.ToDictionary(package => package.name));
                else
                    completion.SetException(new System.InvalidOperationException(request.Error?.message ?? "Failed to list packages."));
            }
        }

        /// <summary>
        /// Adds packages ("id@version") in one atomic request and reports how it ended, which
        /// <see cref="Client.Resolve"/> cannot. Throws with Package Manager's error on failure.
        /// </summary>
        internal static Task AddPackagesAsync(string[] packages)
        {
            var completion = new TaskCompletionSource<bool>();
            var request = Client.AddAndRemove(packagesToAdd: packages);
            EditorApplication.update += OnUpdate;
            return completion.Task;

            void OnUpdate()
            {
                if (!request.IsCompleted)
                    return;

                EditorApplication.update -= OnUpdate;
                if (request.Status == StatusCode.Success)
                    completion.SetResult(true);
                else
                    completion.SetException(new System.InvalidOperationException(request.Error?.message ?? "Failed to add packages."));
            }
        }

        public static void Init()
        {
            TakeOverNotificationsOfOlderVersion();
            // Continue the operations that a domain reload interrupted
            Operations.Resume();
        }

        /// <summary>
        /// Adds or removes a package and answers <paramref name="requestId"/> when it is done, also across a domain reload.
        /// </summary>
        /// <param name="operationType"><see cref="PackageOperations.Add"/> or <see cref="PackageOperations.Remove"/></param>
        internal static void Run(string requestId, string packageId, string operationType)
            => Enqueue(new PackageOperations.Operation { requestId = requestId, package = packageId, type = operationType });

        private static void Enqueue(PackageOperations.Operation operation)
        {
            Operations.Enqueue(operation);
            Operations.Resume();
        }

        /// <summary>
        /// Answers a request after an operation that may cause a domain reload: after the reload, or shortly after this call
        /// when none follows. Call it when the operation has ended. Survives domain reloads.
        /// </summary>
        /// <param name="requestId">The request ID to track</param>
        /// <param name="packageIdentifier">The package identifier that was operated on</param>
        /// <param name="operationType">The type of operation performed (Add, Remove)</param>
        /// <param name="expectedResult">Whether the operation succeeded</param>
        public static void SchedulePostDomainReloadNotification(string requestId, string packageIdentifier, string operationType, bool expectedResult)
            => Enqueue(new PackageOperations.Operation
            {
                requestId = requestId,
                package = packageIdentifier,
                type = operationType,
                step = PackageOperations.Step.Completed,
                error = expectedResult ? string.Empty : $"[Error] Package {operationType} failed: {packageIdentifier}"
            });

        /// <summary>Continues the pending operations now instead of on the next editor update.</summary>
        public static void ProcessPendingNotifications() => Operations.Update();

        /// <summary>
        /// Versions up to 2.3.0 stored their answers in another format. One is waiting when package-add has just replaced such
        /// a version of this plugin with this one.
        /// </summary>
        private static void TakeOverNotificationsOfOlderVersion()
        {
            const string keysKey = "MCP_PendingPackageNotificationKeys";
            foreach (var key in SessionState.GetString(keysKey, string.Empty).Split(',').Where(key => key.Length > 0))
            {
                var parts = SessionState.GetString(key, string.Empty).Split("<MCP_PKG_SEP>");
                if (parts.Length == 4)
                    SchedulePostDomainReloadNotification(parts[0], parts[1], parts[2], parts[3] == bool.TrueString);
                SessionState.EraseString(key);
            }
            SessionState.EraseString(keysKey);
        }
    }
}
