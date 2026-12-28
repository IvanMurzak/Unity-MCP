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
using System;
using System.Collections.Generic;
using System.Linq;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.Unity.MCP.Editor.API;
using Microsoft.AspNetCore.SignalR.Client;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// Runs Package Manager operations for tool calls and answers each call exactly once, whether or not a domain reload
    /// follows and whenever it comes: every step is stored in SessionState, and the next domain continues from there.
    /// Main thread only. The virtual members are the editor; tests replace them.
    /// </summary>
    internal class PackageOperations
    {
        internal const string Add = "add";
        internal const string Remove = "remove";

        internal enum Step { Queued, Requested, Completed }

        [Serializable]
        internal sealed class Operation
        {
            public string requestId = string.Empty;
            /// <summary><see cref="Add"/>, <see cref="Remove"/>, or the caller's own word for a notification.</summary>
            public string type = string.Empty;
            /// <summary>The package as the caller named it.</summary>
            public string package = string.Empty;
            public Step step;
            /// <summary>The serialized Package Manager request: Unity keeps its result across a domain reload.</summary>
            public string request = string.Empty;
            /// <summary>Set on completion: the package to look up before answering. Empty for a notification.</summary>
            public string name = string.Empty;
            public string version = string.Empty;
            /// <summary>Set on completion when the operation failed.</summary>
            public string error = string.Empty;
        }

        internal readonly struct InstalledPackage
        {
            public readonly string Name, DisplayName, Version;

            public InstalledPackage(string name, string displayName, string version)
            {
                Name = name;
                DisplayName = string.IsNullOrEmpty(displayName) ? name : displayName;
                Version = version;
            }
        }

        [Serializable]
        sealed class Store
        {
            public List<Operation> operations = new();
        }

        readonly string _storeKey;
        readonly List<Operation> _operations;
        readonly Dictionary<string, Request> _requests = new();
        readonly EditorQuietTimer _quiet = new();
        bool _subscribed;

        internal PackageOperations(string storeKey)
        {
            _storeKey = storeKey;
            var json = SessionState.GetString(storeKey, string.Empty);
            _operations = string.IsNullOrEmpty(json) ? new List<Operation>() : JsonUtility.FromJson<Store>(json).operations;
        }

        void Save()
        {
            if (_operations.Count > 0)
                SessionState.SetString(_storeKey, JsonUtility.ToJson(new Store { operations = _operations }));
            else
                SessionState.EraseString(_storeKey);
        }

        internal void Enqueue(Operation operation)
        {
            _operations.RemoveAll(other => other.requestId == operation.requestId);
            _operations.Add(operation);
            Save();
            _quiet.Restart();
        }

        /// <summary>Runs the stored operations, including those of the previous domain, on the editor's updates.</summary>
        internal void Resume()
        {
            if (_subscribed || _operations.Count == 0)
                return;

            _subscribed = true;
            EditorApplication.update += OnEditorUpdate;
        }

        void OnEditorUpdate()
        {
            Update();
            if (_operations.Count > 0)
                return;

            _subscribed = false;
            EditorApplication.update -= OnEditorUpdate;
        }

        internal void Update()
        {
            // One request at a time: Package Manager refuses a second one in Unity 2022.3. The next starts an update later,
            // when Unity has registered the packages of the previous one.
            var current = _operations.Find(operation => operation.step == Step.Requested) ?? _operations.Find(operation => operation.step == Step.Queued);
            if (current != null)
            {
                try
                {
                    Advance(current);
                }
                catch (Exception e)
                {
                    Fail(current, e.Message);
                }
            }

            // Kept while disconnected: a reload before the reconnection would lose an answer that is only waiting in memory.
            var isQuiet = IsQuiet();
            if (!IsConnected)
                return;

            // A failed operation changed nothing, so there is no reload to wait for.
            foreach (var operation in _operations.Where(operation => operation.step == Step.Completed && (isQuiet || operation.error.Length > 0)).ToArray())
            {
                _operations.Remove(operation);
                Save();
                Answer(operation.requestId, Describe(operation).SetRequestID(operation.requestId));
            }
        }

        void Advance(Operation operation)
        {
            if (operation.step == Step.Queued)
            {
                if (operation.type == Remove)
                {
                    var installed = FindInstalled(operation.package);
                    if (installed == null)
                    {
                        Complete(operation, error: Tool_Package.Error.PackageNotFound(operation.package));
                        return;
                    }
                    operation.package = installed.Value.Name;
                }

                operation.request = Start(operation);
                operation.step = Step.Requested;
                Save();
            }
            else if (TryGetResult(operation, out var name, out var version, out var error))
            {
                if (error != null)
                    Fail(operation, error);
                else
                    Complete(operation, name, version);
            }
        }

        void Fail(Operation operation, string error)
            => Complete(operation, error: Tool_Package.Error.PackageOperationFailed(operation.type, operation.package, error));

        void Complete(Operation operation, string name = "", string version = "", string error = "")
        {
            _requests.Remove(operation.requestId);
            operation.name = name;
            operation.version = version;
            operation.error = error;
            operation.request = string.Empty;
            operation.step = Step.Completed;
            Save();
            _quiet.Restart();
        }

        /// <summary>The answer, from what is installed now and not from what Package Manager promised.</summary>
        ResponseCallTool Describe(Operation operation)
        {
            if (operation.error.Length > 0)
                return ResponseCallTool.Error(operation.error);

            var label = operation.package;
            if (operation.name.Length > 0)
            {
                var installed = FindInstalled(operation.name);
                var isApplied = operation.type == Remove ? installed == null : installed?.Version == operation.version;
                if (!isApplied && IsPlaying)
                    return ResponseCallTool.Success($"[Success] Package {operation.type} completed: {label}. Unity applies it to the project when play mode ends.");

                if (operation.type == Remove)
                {
                    if (installed != null)
                        return Failed($"it is no longer a direct dependency of the project, but {installed.Value.Name} v{installed.Value.Version} " +
                            "is still installed, probably because another package depends on it");
                }
                else if (installed == null)
                    return Failed("Package Manager reported success, but the package is not installed");
                else if (installed.Value.Version != operation.version)
                    return Failed($"Package Manager reported v{operation.version}, but v{installed.Value.Version} is installed");
                else
                    label = $"{installed.Value.DisplayName} v{installed.Value.Version}";
            }

            if (CompilationErrors is string errors)
                return ResponseCallTool.Success($"[Warning] Package {operation.type} completed: {label}, but the project has compilation errors. Details:\n{errors}");

            return ResponseCallTool.Success($"[Success] Package {operation.type} completed: {label}.{ScriptUtils.PendingCompilationNote()}");

            ResponseCallTool Failed(string reason)
                => ResponseCallTool.Error(Tool_Package.Error.PackageOperationFailed(operation.type, operation.package, reason));
        }

        /// <summary>Starts the Package Manager request and returns it serialized.</summary>
        protected virtual string Start(Operation operation)
        {
            Request request = operation.type == Add ? Client.Add(operation.package) : Client.Remove(operation.package);
            _requests[operation.requestId] = request;
            return JsonUtility.ToJson(request);
        }

        /// <summary>False while the request runs. The result is a package, or an error.</summary>
        protected virtual bool TryGetResult(Operation operation, out string name, out string version, out string? error)
        {
            name = operation.package;
            version = string.Empty;
            error = null;

            if (!_requests.TryGetValue(operation.requestId, out var request))
            {
                request = operation.type == Add
                    ? JsonUtility.FromJson<AddRequest>(operation.request)
                    : (Request)JsonUtility.FromJson<RemoveRequest>(operation.request);
                _requests[operation.requestId] = request;
            }

            if (!request.IsCompleted)
                return false;

            if (request.Status != StatusCode.Success)
                error = request.Error?.message ?? "Unknown error";
            else if (request is AddRequest add)
            {
                name = add.Result.name;
                version = add.Result.version;
            }
            return true;
        }

        protected virtual InstalledPackage? FindInstalled(string name)
        {
            var package = PackageInfo.GetAllRegisteredPackages()
                .FirstOrDefault(package => package.name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return package == null ? null : new InstalledPackage(package.name, package.displayName, package.version);
        }

        protected virtual bool IsQuiet() => _quiet.Update();

        protected virtual bool IsConnected => UnityMcpPluginEditor.ConnectionState.CurrentValue == HubConnectionState.Connected;

        protected virtual bool IsPlaying => EditorApplication.isPlaying;

        protected virtual string? CompilationErrors => ScriptUtils.HasCompilationErrors() ? ScriptUtils.GetCompilationErrorDetails() : null;

        protected virtual void Answer(string requestId, ResponseCallTool response)
            => _ = UnityMcpPluginEditor.NotifyToolRequestCompleted(new RequestToolCompletedData { RequestId = requestId, Result = response });
    }
}
