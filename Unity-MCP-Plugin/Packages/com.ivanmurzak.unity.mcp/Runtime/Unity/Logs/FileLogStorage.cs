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
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin.Common;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.ReflectorNet.Utils;
using com.IvanMurzak.Unity.MCP.Utils;
using Microsoft.Extensions.Logging;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP
{
    using ILogger = Microsoft.Extensions.Logging.ILogger;

    public class FileLogStorage : ILogStorage, IDisposable
    {
        protected const int DefaultMaxFileSizeMB = 512;

        /// <summary>
        /// While running, the sequence high-water mark is persisted in blocks of this size (a reserved ceiling),
        /// so a crash or an editor restart can never reissue a number, without a disk write per entry.
        /// An orderly Dispose persists the exact value instead.
        /// </summary>
        const long SequenceReservation = 256;

        protected readonly ILogger _logger;
        protected readonly string _directoryPath;
        protected readonly string _requestedFileName;
        protected readonly JsonSerializerOptions _jsonOptions;
        protected readonly object _fileMutex = new();
        protected readonly int _fileBufferSize;
        protected readonly long _maxFileSizeBytes;
        protected readonly ThreadSafeBool _isDisposed = new(false);

        protected string fileName;
        protected string filePath;

        protected FileStream? fileWriteStream;

        /// <summary>
        /// Sidecar holding the sequence high-water mark. It always covers every number issued, so deleting the log
        /// file (Clear, ResetLogFile, the Temp/ wipe on Editor start) never restarts the counter.
        /// </summary>
        readonly string _sequenceFilePath;

        /// <summary>Highest sequence issued so far. Only touched under <see cref="_fileMutex"/>.</summary>
        long _sequence;

        /// <summary>Highest value known to be persisted in the sidecar. Only touched under <see cref="_fileMutex"/>.</summary>
        long _sequenceCeiling;

        public FileLogStorage(
            ILogger? logger = null,
            string? directoryPath = null,
            string? requestedFileName = null,
            int fileBufferSize = 4096,
            int maxFileSizeMB = DefaultMaxFileSizeMB,
            JsonSerializerOptions? jsonOptions = null)
        {
            if (!MainThread.Instance.IsMainThread)
                throw new Exception($"{nameof(FileLogStorage)} must be initialized on the main thread.");

            if (fileBufferSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(fileBufferSize), "File buffer size must be greater than zero.");

            if (maxFileSizeMB <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxFileSizeMB), "Max file size must be greater than zero.");

            _logger = logger ?? UnityLoggerFactory.LoggerFactory.CreateLogger(GetType().GetTypeShortName());

            _directoryPath = Path.GetFullPath(directoryPath ?? (Application.isEditor
                ? $"{Path.GetDirectoryName(Application.dataPath)}/Temp/mcp-server"
                : $"{Application.persistentDataPath}/Temp/mcp-server"));

            _requestedFileName = requestedFileName ?? (Application.isEditor
                ? "ai-editor-logs.txt"
                : "ai-player-logs.txt");

            if (!Directory.Exists(_directoryPath))
                Directory.CreateDirectory(_directoryPath);

            _fileBufferSize = fileBufferSize;
            _maxFileSizeBytes = maxFileSizeMB * 1024L * 1024L;

            _jsonOptions = jsonOptions ?? new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                WriteIndented = false,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };

            fileWriteStream = CreateWriteStream(_requestedFileName, out fileName, out filePath);

            // Editor: Library/ survives the Temp/ wipe that happens on every Editor start. Not Library/mcp-server:
            // that is the server binary cache, deleted on every server update. A caller-chosen directory keeps its
            // sidecar next to the log; so does a player build (no Library there).
            var sequenceDirectory = directoryPath == null && Application.isEditor
                ? Path.GetFullPath($"{Path.GetDirectoryName(Application.dataPath)}/Library/mcp-logs")
                : _directoryPath;
            try
            {
                if (!Directory.Exists(sequenceDirectory))
                    Directory.CreateDirectory(sequenceDirectory);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to create sequence directory {dir}. Using the log directory.", sequenceDirectory);
                sequenceDirectory = _directoryPath;
            }
            _sequenceFilePath = Path.Combine(sequenceDirectory, Path.GetFileNameWithoutExtension(_requestedFileName) + ".sequence");

            // Continue where the previous instance stopped: the larger of the persisted high-water mark
            // (survives Clear and a Temp/ wipe) and the newest entry still in the log file.
            lock (_fileMutex)
            {
                var persisted = ReadPersistedSequence();
                _sequence = Math.Max(persisted, ReadHighestSequenceInFile());
                _sequenceCeiling = persisted;

                // The log knows a higher number than the sidecar (the sidecar was lost): record it now, so the
                // sidecar alone covers every number issued before anything deletes the log.
                if (_sequence > persisted)
                    PersistSequence(_sequence);
            }
        }

        long ReadPersistedSequence()
        {
            try
            {
                return ReadSequenceSidecar(_sequenceFilePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read sequence file {file}.", _sequenceFilePath);
            }
            return 0;
        }

        /// <summary>
        /// The persisted high-water mark: the larger of the sidecar and its <c>.bak</c> copy. The backup
        /// exists only while a copy fallback is in flight (or after a crash inside one), where the sidecar
        /// itself may be truncated or hold a partial value; the backup then still carries the last
        /// committed mark, which covers every number issued, so no sequence ID is reused.
        /// </summary>
        internal static long ReadSequenceSidecar(string sequenceFilePath)
        {
            return Math.Max(
                ReadSequenceFile(sequenceFilePath),
                ReadSequenceFile(sequenceFilePath + ".bak"));
        }

        static long ReadSequenceFile(string path)
        {
            try
            {
                if (File.Exists(path)
                    && long.TryParse(File.ReadAllText(path).Trim(), out var value)
                    && value > 0)
                    return value;
            }
            catch
            {
                // A damaged or unreadable copy reads as zero; the other copy decides.
            }
            return 0;
        }

        long ReadHighestSequenceInFile()
        {
            try
            {
                if (!File.Exists(filePath))
                    return 0;

                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                // Sequences ascend through the file, so the newest readable entry carries the highest one.
                foreach (var entry in ReadLogEntriesFromLinesInReverse(stream))
                    return Math.Max(entry.Sequence, 0);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read the last sequence from {file}.", filePath);
            }
            return 0;
        }

        /// <summary>
        /// Persists <paramref name="value"/> to the sidecar. Writes a temp file and swaps it in, so a failed
        /// write can never truncate the existing high-water mark. Must be called under <see cref="_fileMutex"/>.
        /// </summary>
        void PersistSequence(long value)
        {
            // Recorded before the write: the warning below is itself a Unity log that re-enters Append on this
            // thread (the mutex is reentrant), and a failing disk must not make that recurse.
            _sequenceCeiling = value;
            try
            {
                var tempPath = _sequenceFilePath + ".tmp";
                File.WriteAllText(tempPath, value.ToString());
                SwapInFile(tempPath, _sequenceFilePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist sequence {value} to {file}.", value, _sequenceFilePath);
            }
        }

        /// <summary>
        /// Swaps a written temp file into place. On Windows, <see cref="File.Replace"/> can fail
        /// transiently right after a domain reload / Play Mode transition
        /// (ERROR_UNABLE_TO_REMOVE_REPLACED, #1237) even though the same call succeeds moments
        /// later, so retry briefly and then fall back to copying over the destination.
        /// The copy fallback first preserves the committed destination as <c>.bak</c>: copying over
        /// the only copy would truncate the high-water mark, and a failure or crash mid-copy would
        /// then lose it and reissue sequence IDs. The backup is removed once a committed destination
        /// covers its mark, and <see cref="ReadSequenceSidecar"/> recovers from it if the process dies
        /// before that. A later fallback must not overwrite a backup that already holds a higher mark
        /// than the (possibly truncated) destination: consecutive failed fallbacks keep the original
        /// high-water guard intact.
        /// The temp file is removed on every path, so a failed swap leaves no <c>.tmp</c> behind.
        /// The delegates exist so tests can drive the failure paths on any platform; <paramref name="copy"/>
        /// is only the fallback copy, the backup always uses <see cref="File.Copy(string, string, bool)"/>.
        /// </summary>
        internal static void SwapInFile(
            string tempPath,
            string destinationPath,
            Action<string, string>? replace = null,
            Action<string, string>? copy = null,
            Action<int>? sleep = null)
        {
            replace ??= (source, destination) => File.Replace(source, destination, null);
            copy ??= (source, destination) => File.Copy(source, destination, overwrite: true);
            sleep ??= Thread.Sleep;

            var backupPath = destinationPath + ".bak";
            if (!File.Exists(destinationPath))
            {
                File.Move(tempPath, destinationPath);
                TryDeleteBackupIfCovered(destinationPath, backupPath);
                return;
            }

            Exception? lastError = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    replace(tempPath, destinationPath);
                    TryDeleteBackupIfCovered(destinationPath, backupPath);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    lastError = ex;
                    if (attempt < 2)
                        sleep(10 * (attempt + 1));
                }
            }

            try
            {
                // Preserve the committed value before truncating the destination. If the backup
                // cannot be written, do not touch the destination at all.
                PreserveCommittedSidecar(destinationPath, backupPath);
                copy(tempPath, destinationPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The destination may be truncated; the backup still holds the committed
                // value for ReadSequenceSidecar. Report the original Replace failure.
                throw lastError ?? ex;
            }
            finally
            {
                TryDelete(tempPath);
            }
            TryDeleteBackupIfCovered(destinationPath, backupPath);
        }

        static void PreserveCommittedSidecar(string destinationPath, string backupPath)
        {
            // A previous fallback may have left the backup holding the committed mark while the
            // destination is truncated or partial. Refreshing the backup from that destination
            // would overwrite the guard with the damaged value, so only copy over it when the
            // destination carries a strictly higher mark (or no backup exists yet). When the
            // existing backup already covers the destination, it needs no rewrite and a failed
            // backup copy must not block the fallback from healing the destination.
            if (ReadSequenceFile(destinationPath) > ReadSequenceFile(backupPath)
                || !File.Exists(backupPath))
                File.Copy(destinationPath, backupPath, overwrite: true);
        }

        static void TryDeleteBackupIfCovered(string destinationPath, string backupPath)
        {
            // Keep the guard until the committed destination covers its mark; deleting a higher
            // backup would drop the high-water mark and could reissue sequence IDs.
            if (ReadSequenceFile(destinationPath) >= ReadSequenceFile(backupPath))
                TryDelete(backupPath);
        }

        static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch { /* best effort: a stale .tmp is rewritten, a stale .bak only reads as an older mark */ }
        }

        /// <summary>
        /// Gives every entry its sequence number. Must be called under <see cref="_fileMutex"/>, in the same
        /// critical section that stores the entry, because the capture callback fires from many threads.
        /// </summary>
        void AssignSequences(LogEntry[] entries)
        {
            // Reserve first, assign after: a failing reservation logs a warning that re-enters Append, and that
            // nested entry must get its number before this batch is numbered, or the file would not ascend.
            if (_sequence + entries.Length > _sequenceCeiling)
                PersistSequence(_sequence + entries.Length + SequenceReservation);

            foreach (var entry in entries)
                entry.Sequence = ++_sequence;
        }

        protected virtual FileStream CreateWriteStream(string fileName, out string resultFileName, out string resultFilePath)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(CreateWriteStream));
                throw new ObjectDisposedException(GetType().GetTypeShortName());
            }

            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName);
            var currentFileName = fileName;
            int incrementIndex = 1;

            while (true)
            {
                if (incrementIndex > 1000)
                    throw new Exception("Failed to create unique log file name after 1000 attempts.");

                try
                {
                    var filePath = Path.GetFullPath(Path.Combine(_directoryPath, currentFileName));

                    _logger.LogDebug("Creating log file stream: {file}", filePath);

                    var stream = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, bufferSize: _fileBufferSize, useAsync: false)
                        ?? throw new Exception("Failed to create file stream for log storage.");

                    resultFileName = currentFileName;
                    resultFilePath = filePath;

                    return stream;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to create log file stream for {file}. Retrying with a different file name.",
                        currentFileName);
                    incrementIndex++;
                    currentFileName = $"{baseName}-{incrementIndex}{extension}";
                }
            }
        }

        public virtual void Flush()
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(Flush));
                return;
            }
            lock (_fileMutex)
            {
                fileWriteStream?.Flush();
            }
        }
        public virtual Task FlushAsync()
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(FlushAsync));
                return Task.CompletedTask;
            }
            return Task.Run(() =>
            {
                if (_isDisposed.Value)
                {
                    _logger.LogWarning("{method} called but already disposed, ignored.",
                        nameof(FlushAsync));
                    return;
                }
                lock (_fileMutex)
                {
                    fileWriteStream?.Flush();
                }
            });
        }

        public virtual Task AppendAsync(params LogEntry[] entries)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(AppendAsync));
                return Task.CompletedTask;
            }
            return Task.Run(() =>
            {
                if (_isDisposed.Value)
                {
                    _logger.LogWarning("{method} called but already disposed, ignored.",
                        nameof(AppendAsync));
                    return;
                }
                lock (_fileMutex)
                {
                    AssignSequences(entries);
                    AppendInternal(entries);
                }
            });
        }

        public virtual void Append(params LogEntry[] entries)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(Append));
                return;
            }
            lock (_fileMutex)
            {
                // Numbered in the same critical section that stores the entries.
                AssignSequences(entries);
                AppendInternal(entries);
            }
        }

        /// <summary>Stores entries that already carry their sequence. Must be called under <see cref="_fileMutex"/>.</summary>
        protected virtual void AppendInternal(params LogEntry[] entries)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(AppendInternal));
                return;
            }
            fileWriteStream ??= CreateWriteStream(_requestedFileName, out fileName, out filePath);

            // Check if file size limit reached and reset if needed
            if (fileWriteStream.Length >= _maxFileSizeBytes)
            {
                ResetLogFile();
            }

            foreach (var entry in entries)
            {
                System.Text.Json.JsonSerializer.Serialize(fileWriteStream, entry, _jsonOptions);
                fileWriteStream.WriteByte((byte)'\n');
            }
            fileWriteStream.Flush();
        }

        /// <summary>
        /// Resets the log file by deleting it and creating a new one.
        /// Called when file size limit is reached.
        /// </summary>
        protected virtual void ResetLogFile()
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(ResetLogFile));
                return;
            }

            _logger.LogInformation("Log file size limit reached ({maxSizeMB}MB). Resetting log file.",
                _maxFileSizeBytes / (1024 * 1024));

            fileWriteStream?.Flush();
            fileWriteStream?.Dispose();
            fileWriteStream = null;

            if (File.Exists(filePath))
                File.Delete(filePath);

            fileWriteStream = CreateWriteStream(_requestedFileName, out this.fileName, out filePath);
        }

        /// <summary>
        /// Closes the writer and clears the cache. Readers may keep the file open on Windows.
        /// </summary>
        public virtual void Clear()
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(Clear));
                return;
            }
            lock (_fileMutex)
            {
                fileWriteStream?.Dispose();
                fileWriteStream = null;

                if (File.Exists(filePath))
                {
                    try { File.Delete(filePath); }
                    catch (IOException exception) when ((exception.HResult & 0xffff) == 32 || (exception.HResult & 0xffff) == 33)
                    {
                        // Query readers share read/write access, but not deletion. CoreCLR enforces
                        // that Windows restriction: truncate without closing someone else's reader.
                        using var clear = new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                        clear.SetLength(0);
                        return;
                    }
                }

                if (File.Exists(filePath))
                    _logger.LogError("Failed to delete cache file: {file}", filePath);
            }
        }

        public virtual Task<LogEntry[]> QueryAsync(
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(QueryAsync));
                return Task.FromResult(Array.Empty<LogEntry>());
            }
            return Task.Run(() => Query(maxEntries, logTypeFilter, includeStackTrace, lastMinutes));
        }

        public virtual LogEntry[] Query(
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(Query));
                return Array.Empty<LogEntry>();
            }
            lock (_fileMutex)
            {
                return QueryInternal(maxEntries, logTypeFilter, includeStackTrace, lastMinutes);
            }
        }

        protected virtual LogEntry[] QueryInternal(
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            var allLogs = ReadNewestFirst(CutoffTime(lastMinutes));

            // Apply log type filter
            if (logTypeFilter.HasValue)
            {
                allLogs = allLogs
                    .Where(log => log.LogType == logTypeFilter.Value);
            }

            // Take the most recent entries (up to maxEntries), back in chronological order
            return allLogs
                .Take(maxEntries)
                .Reverse()
                .Select(log => log.Clone(includeStackTrace))
                .ToArray();
        }

        static DateTime? CutoffTime(int lastMinutes)
            => lastMinutes > 0 ? DateTime.Now.AddMinutes(-lastMinutes) : (DateTime?)null;

        /// <summary>
        /// Every stored entry, newest first, ending at the first one older than <paramref name="cutoffTime"/>.
        /// Yields the storage's own instances (a buffered storage shares them with its writer): hand out copies.
        /// Must be enumerated under <see cref="_fileMutex"/>.
        /// </summary>
        protected virtual IEnumerable<LogEntry> ReadNewestFirst(DateTime? cutoffTime)
        {
            if (!File.Exists(filePath))
                yield break;

            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            foreach (var entry in ReadLogEntriesFromLinesInReverse(fileStream, cutoffTime))
                yield return entry;
        }

        public virtual Task<LogEntry[]> QuerySinceAsync(
            long sinceSequence,
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(QuerySinceAsync));
                return Task.FromResult(Array.Empty<LogEntry>());
            }
            return Task.Run(() => QuerySince(sinceSequence, maxEntries, logTypeFilter, includeStackTrace, lastMinutes));
        }

        public virtual LogEntry[] QuerySince(
            long sinceSequence,
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(QuerySince));
                return Array.Empty<LogEntry>();
            }
            lock (_fileMutex)
            {
                // A cursor above everything issued means the counter restarted: read from the beginning.
                var cursor = sinceSequence > _sequence ? 0 : Math.Max(sinceSequence, 0);
                if (maxEntries <= 0 || cursor == _sequence)
                    return Array.Empty<LogEntry>(); // nothing newer than the cursor exists

                // Read newest first down to the cursor, keeping only the OLDEST maxEntries matches.
                var page = new Queue<LogEntry>(); // no capacity: maxEntries comes from the caller and may be huge
                foreach (var entry in ReadNewestFirst(CutoffTime(lastMinutes)))
                {
                    // Sequences ascend through the storage, so the first entry at or below the cursor ends the scan.
                    // That also ends it at entries written before sequences existed (0).
                    if (entry.Sequence <= cursor)
                        break;

                    if (logTypeFilter.HasValue && entry.LogType != logTypeFilter.Value)
                        continue;

                    if (page.Count == maxEntries)
                        page.Dequeue(); // the newest kept so far; an older match takes its place
                    page.Enqueue(entry);
                }

                return page
                    .Reverse()
                    .Select(entry => entry.Clone(includeStackTrace))
                    .ToArray();
            }
        }

        protected virtual IEnumerable<LogEntry> ReadLogEntriesFromLinesInReverse(FileStream fileStream, DateTime? cutoffTime = null)
        {
            if (_isDisposed.Value)
            {
                _logger.LogWarning("{method} called but already disposed, ignored.",
                    nameof(ReadLogEntriesFromLinesInReverse));
                yield break;
            }
            var position = fileStream.Length;
            if (position == 0) yield break;

            var buffer = new byte[_fileBufferSize];
            var lineBuffer = new List<byte>();

            while (position > 0)
            {
                var bytesToRead = (int)Math.Min(position, _fileBufferSize);
                position -= bytesToRead;
                fileStream.Seek(position, SeekOrigin.Begin);
                fileStream.Read(buffer, 0, bytesToRead);

                for (int i = bytesToRead - 1; i >= 0; i--)
                {
                    var b = buffer[i];
                    if (b == '\n')
                    {
                        if (lineBuffer.Count > 0)
                        {
                            lineBuffer.Reverse();
                            var logEntry = DeserializeLogEntry(lineBuffer);
                            if (logEntry != null)
                            {
                                if (cutoffTime.HasValue && logEntry.Timestamp < cutoffTime.Value)
                                    yield break;

                                yield return logEntry;
                            }
                            lineBuffer.Clear();
                        }
                    }
                    else if (b == '\r')
                    {
                        // Ignore \r
                    }
                    else
                    {
                        lineBuffer.Add(b);
                    }
                }
            }

            if (lineBuffer.Count > 0)
            {
                lineBuffer.Reverse();
                var logEntry = DeserializeLogEntry(lineBuffer);
                if (logEntry != null)
                {
                    if (cutoffTime.HasValue && logEntry.Timestamp < cutoffTime.Value)
                        yield break;

                    yield return logEntry;
                }
            }
        }

        protected virtual LogEntry? DeserializeLogEntry(List<byte> jsonBytes)
        {
            var json = System.Text.Encoding.UTF8.GetString(jsonBytes.ToArray());
            return DeserializeLogEntry(json);
        }

        protected virtual LogEntry? DeserializeLogEntry(string json)
        {
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<LogEntry>(json, _jsonOptions);
            }
            catch
            {
                return null;
            }
        }

        public virtual void Dispose()
        {
            Dispose(flush: true);
            GC.SuppressFinalize(this);
        }

        // No flush from the finalizer: the file stream may be finalized already.
        ~FileLogStorage() => Dispose(flush: false);

        void Dispose(bool flush)
        {
            lock (_fileMutex)
            {
                if (_isDisposed.Value)
                    return; // already disposed

                try
                {
                    // Flush before setting the flag: Flush is a no-op once disposed.
                    if (flush)
                        Flush();
                }
                finally
                {
                    _isDisposed.TrySetTrue();

                    fileWriteStream?.Dispose();
                    fileWriteStream = null;

                    // Orderly shutdown: replace the block reservation with the exact value, so a reopened
                    // storage continues right after the last number issued.
                    if (_sequence > 0)
                        PersistSequence(_sequence);
                }
            }
        }
    }
}
