// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.IO;
using Microsoft.Diagnostics.DebugServices.Implementation;
using Xunit;

namespace Microsoft.Diagnostics.DebugServices.UnitTests
{
    public class LocalAssetTests
    {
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
