// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Diagnostics.DebugServices.Implementation;
using Microsoft.SymbolStore;
using Microsoft.SymbolStore.KeyGenerators;
using Xunit;

namespace Microsoft.Diagnostics.DebugServices.UnitTests
{
    public class LocalAssetTests
    {
        [Theory]
        [InlineData(DriveType.Fixed, true)]
        [InlineData(DriveType.Removable, true)]
        [InlineData(DriveType.Network, false)]
        [InlineData(DriveType.Unknown, false)]
        [InlineData(DriveType.NoRootDirectory, false)]
        public void UsesDriveClassificationBeforeLookingForLocalAssets(DriveType type, bool accepted)
        {
            Assert.Equal(accepted, PathUtilities.IsLocalWindowsDrivePath(@"Z:\fixture", root =>
            {
                Assert.Equal(@"Z:\", root);
                return type;
            }));
        }

        [Theory]
        [InlineData(FileAttributes.Directory, FileAttributes.Normal, true, 2)]
        [InlineData(FileAttributes.Directory | FileAttributes.ReparsePoint, FileAttributes.Normal, false, 1)]
        [InlineData(FileAttributes.Directory, FileAttributes.ReparsePoint, false, 2)]
        public void InspectsOrdinaryComponentsInOrder(FileAttributes directory, FileAttributes file, bool expected, int expectedCount)
        {
            const string parent = @"C:\fixture";
            const string path = parent + @"\library.dll";
            var calls = new List<string>();
            Assert.Equal(expected, PathUtilities.HasSafeWindowsComponents(path, component =>
            {
                calls.Add(component);
                return component == parent ? directory : file;
            }));
            Assert.Equal(expectedCount, calls.Count);
            Assert.Equal(parent, calls[0]);
            if (expectedCount > 1)
            {
                Assert.Equal(path, calls[1]);
            }
        }

        [Theory]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("name.")]
        [InlineData("name ")]
        [InlineData("name:part")]
        public void RequiresLiteralWindowsComponentNamesBeforeReadingAttributes(string component)
        {
            string path = @"C:\fixture\" + component;
            var calls = new List<string>();
            Assert.False(PathUtilities.HasSafeWindowsComponents(path, candidate =>
            {
                calls.Add(candidate);
                return FileAttributes.Directory;
            }));
            Assert.Equal(new[] { @"C:\fixture" }, calls);
        }

        [Fact]
        public void MissingWindowsCandidatesAreAllowed()
        {
            const string path = @"C:\fixture";
            Assert.True(PathUtilities.HasSafeWindowsComponents(path, _ => throw new FileNotFoundException()));
            Assert.True(PathUtilities.HasSafeWindowsComponents(path, _ => throw new DirectoryNotFoundException()));
        }

        [Fact]
        public void UninspectableWindowsCandidatesAreRejected()
        {
            const string path = @"C:\fixture";
            Assert.False(PathUtilities.HasSafeWindowsComponents(path, _ => throw new UnauthorizedAccessException()));
            Assert.False(PathUtilities.HasSafeWindowsComponents(path, _ => throw new IOException()));
            Assert.False(PathUtilities.HasSafeWindowsComponents(path, _ => throw new ArgumentException()));
            Assert.False(PathUtilities.HasSafeWindowsComponents(path, _ => throw new NotSupportedException()));
        }

        [Fact]
        public void ResolvesTemporaryDirectoryUsingHostRules()
        {
            const string directory = "symbol-staging";
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            {
                Assert.Null(StagedSymbolFiles.ResolveStagingDirectory(directory));
            }
            else
            {
                Assert.Equal(Path.GetFullPath(directory), StagedSymbolFiles.ResolveStagingDirectory(directory));
            }
        }

        [Fact]
        public void StagedSymbolsAreReusedAndRemovedOnShutdown()
        {
            var shutdown = new ServiceEvent();
            var staging = new StagedSymbolFiles(shutdown);
            using var source = new MemoryStream(new byte[] { 1, 2, 3 });
            string first = staging.GetOrCreate("v1", "library.pdb", source);
            string second;
            try
            {
                Assert.Equal(first, staging.GetExisting("v1"));
                Assert.Null(staging.GetExisting("unknown"));
                Assert.Equal(first, staging.GetOrCreate("v1", "library.pdb", source));
                Assert.Equal(source.ToArray(), File.ReadAllBytes(first));
                source.Position = 0;
                second = staging.GetOrCreate("v2", "library.pdb", source);
                Assert.NotEqual(first, second);
                Assert.Equal(source.ToArray(), File.ReadAllBytes(second));
            }
            finally
            {
                shutdown.Fire();
            }
            Assert.Null(staging.GetExisting("v1"));
            Assert.False(File.Exists(first));
            Assert.False(File.Exists(second));
            Assert.Null(staging.GetOrCreate("v1", "library.pdb", source));
        }

        [Fact]
        public void DownloadFileUsesTheStagedCopyWhenTheLocalProviderHasNoEntry()
        {
            var host = new SymbolServiceTests();
            var service = new SymbolService(host);
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                service.AddDirectoryPath(directory);
                SymbolStoreKey key = PEFileKeyGenerator.GetKey("library.dll", 1, 16);
                Assert.Null(service.DownloadFile(key));
                using var source = new MemoryStream(new byte[] { 1, 2, 3 });
                string staged = service.StagedFiles.GetOrCreate(key.Index, key.FullPathName, source);
                Assert.NotNull(staged);
                Assert.Equal(staged, service.DownloadFile(key));
            }
            finally
            {
                ((ServiceEvent)host.OnShutdownEvent).Fire();
                Directory.Delete(directory);
            }
        }

        private static string NewLocalFixturePath()
        {
            string root = Path.DirectorySeparatorChar == '\\' ? Path.GetPathRoot(Environment.SystemDirectory) : "/";
            return Path.Combine(root, Guid.NewGuid().ToString("N"));
        }

        [Fact]
        public void ExplicitRuntimeDirectorySelectsLocalAssetByFileName()
        {
            string directory = NewLocalFixturePath();
            Assert.Equal(Path.Combine(directory, "dac.dll"),
                Implementation.Runtime.GetLocalCandidatePath("symbols/dac.dll", directory, null));
        }

        [Fact]
        public void LocalRuntimeModuleSuppliesDefaultDirectory()
        {
            string directory = NewLocalFixturePath();
            Assert.Equal(Path.Combine(directory, "dac.dll"),
                Implementation.Runtime.GetLocalCandidatePath("dac.dll", null, Path.Combine(directory, "coreclr.dll")));
        }

        [Fact]
        public void LocalAssemblySuppliesDirectoryForPdbFileName()
        {
            string directory = NewLocalFixturePath();
            Assert.Equal(Path.Combine(directory, "library.pdb"),
                SymbolService.GetLocalPdbPath(Path.Combine(directory, "library.dll"), "obj/library.pdb"));
            Assert.Null(SymbolService.GetLocalPdbPath("library.dll", "library.pdb"));
        }

        [Theory]
        [InlineData(@"\\")]
        [InlineData(@"//")]
        [InlineData(@"/\")]
        [InlineData(@"\/")]
        [InlineData(@"\\?\")]
        [InlineData(@"C:folder")]
        public void NonLocalRootsAreRejectedBeforeAssetSelection(string root)
        {
            string local = NewLocalFixturePath();
            Assert.False(PathUtilities.IsSafeAbsoluteLocalPath(root));
            Assert.Null(Implementation.Runtime.GetLocalCandidatePath("dac.dll", root, Path.Combine(local, "coreclr.dll")));
            Assert.Null(Implementation.Runtime.GetLocalCandidatePath("dac.dll", null, root));
            Assert.Null(SymbolService.GetLocalPdbPath(root, "library.pdb"));
        }

        [Fact]
        public void RelativeModuleNamesDoNotSelectAWorkingDirectory()
        {
            Assert.Null(Implementation.Runtime.GetLocalCandidatePath("dac.dll", null, "coreclr.dll"));
        }
    }
}
