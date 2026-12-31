using System;
using System.Runtime.InteropServices;
using DockWM.Mac;
using Xunit;

public class MacUpdateTests
{
    [Theory]
    [InlineData(Architecture.Arm64,"DockWM-macOS-arm64.zip")]
    [InlineData(Architecture.X64,"DockWM-macOS-x64.zip")]
    public void ChoosesNativePackage(Architecture architecture,string expected) =>
        Assert.Equal(expected,MacRelease.Name(architecture));

    [Fact]
    public void RefusesUnsupportedArchitecture() =>
        Assert.Throws<PlatformNotSupportedException>(() => MacRelease.Name(Architecture.X86));
}
