// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Microsoft.Diagnostics.DebugServices.Implementation
{
    internal sealed class StagedSymbolFiles
    {
        private readonly Dictionary<string, string> _paths = new(StringComparer.Ordinal);
        private bool _shutdown;

        internal StagedSymbolFiles(IServiceEvent shutdown)
        {
            shutdown.RegisterOneShot(Cleanup);
        }

        internal string GetExisting(string index)
        {
            lock (_paths)
            {
                return GetExistingUnderLock(index);
            }
        }

        private string GetExistingUnderLock(string index) =>
            _paths.TryGetValue(index, out string path) && PathUtilities.IsSafeAbsoluteLocalPath(path) && File.Exists(path) ? path : null;

        internal static string ResolveStagingDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || PathUtilities.IsRemoteOrDevicePath(directory))
            {
                return null;
            }
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // Unix permits TMPDIR to name a directory relative to the process working directory.
                directory = Path.GetFullPath(directory);
            }
            return PathUtilities.IsSafeAbsoluteLocalPath(directory) ? directory : null;
        }

        internal string GetOrCreate(string index, string fullPathName, Stream source)
        {
            lock (_paths)
            {
                if (_shutdown)
                {
                    return null;
                }
                string existing = GetExistingUnderLock(index);
                if (existing != null)
                {
                    return existing;
                }

                string directory = ResolveStagingDirectory(Path.GetTempPath());
                if (directory is null)
                {
                    Trace.TraceError("Invalid local symbol staging directory.");
                    return null;
                }

                string path = Path.Combine(directory, Path.GetRandomFileName() + "-" + PathUtilities.GetFileName(fullPathName));
                Stream output = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                try
                {
                    using (output)
                    {
                        source.CopyTo(output);
                    }
                    _paths[index] = path;
                    return path;
                }
                catch
                {
                    Delete(path);
                    throw;
                }
            }
        }

        private void Cleanup()
        {
            lock (_paths)
            {
                _shutdown = true;
                foreach (string path in _paths.Values)
                {
                    Delete(path);
                }
                _paths.Clear();
            }
        }

        private static void Delete(string path)
        {
            try
            {
                if (PathUtilities.IsSafeAbsoluteLocalPath(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                Trace.TraceError("Could not remove staged symbol file {0}: {1}", path, ex.Message);
            }
        }
    }
}
