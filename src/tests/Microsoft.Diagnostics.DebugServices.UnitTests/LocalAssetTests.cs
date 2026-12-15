// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO;
using Microsoft.Diagnostics.DebugServices.Implementation;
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
        public void ExplicitRuntimeDirectorySelectsLocalAssetByFileName()
        {
            string directory = Path.GetFullPath("runtime");
            Assert.Equal(Path.Combine(directory, "dac.dll"),
                Implementation.Runtime.GetLocalCandidatePath("symbols/dac.dll", directory, null));
        }

        [Fact]
        public void LocalRuntimeModuleSuppliesDefaultDirectory()
        {
            string directory = Path.GetFullPath("runtime");
            Assert.Equal(Path.Combine(directory, "dac.dll"),
                Implementation.Runtime.GetLocalCandidatePath("dac.dll", null, Path.Combine(directory, "coreclr.dll")));
        }

        [Fact]
        public void LocalAssemblySuppliesDirectoryForPdbFileName()
        {
            string directory = Path.GetFullPath("symbols");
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
            string local = Path.GetFullPath("runtime");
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
