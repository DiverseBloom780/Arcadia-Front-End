using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Multiplayer;
using Xunit;

namespace Arcadia.Tests;

public sealed class LanPlayTests
{
    [Fact]
    public void DetectorFindsConfiguredXemu()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "xemu.exe");
        File.WriteAllText(executable, "xemu");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator { Id = "xemu", Name = "xemu", ExecutablePath = executable });
        var detector = new LanProviderDetector(new EmulatorManagerService(database));

        var detection = detector.Detect().Single(item => item.Definition.Id == "xemu-system-link");

        Assert.True(detection.IsInstalled);
        Assert.Equal("xemu", detection.EmulatorId);
    }

    [Fact]
    public async Task XemuStatusReportsMissingRequiredFile()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "xemu.exe");
        var missingBios = Path.Combine(temp.Path, "bios.bin");
        File.WriteAllText(executable, "xemu");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator
        {
            Id = "xemu", Name = "xemu", ExecutablePath = executable, WorkingDirectory = temp.Path,
            BiosRequirements = new List<BiosRequirement>
            {
                new() { Name = "Xbox BIOS", FileName = "bios.bin", ExpectedPath = missingBios, IsOptional = false }
            }
        });
        var provider = new XemuNetworkProvider(new EmulatorManagerService(database));

        var status = await provider.GetStatusAsync();

        Assert.Equal(ProviderAvailability.NeedsConfiguration, status.Availability);
        Assert.Contains("bios.bin", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CatalogSeparatesIntegrationModesAndDoesNotAdvertiseHostOrJoin()
    {
        var xemu = LanCompatibilityCatalog.Providers.Single(item => item.Id == "xemu-system-link");
        var pcsx2 = LanCompatibilityCatalog.Providers.Single(item => item.Id == "pcsx2-lan");
        var ppsspp = LanCompatibilityCatalog.Providers.Single(item => item.Id == "ppsspp-adhoc");
        var dolphin = LanCompatibilityCatalog.Providers.Single(item => item.Id == "dolphin-netplay");

        Assert.True(xemu.Modes.HasFlag(LanIntegrationMode.EmulatorNativeNetplay));
        Assert.True(xemu.Modes.HasFlag(LanIntegrationMode.PhysicalConsoleSystemLink));
        Assert.True(xemu.Operations.HasFlag(LanOperationSupport.Launch));
        Assert.True(xemu.Operations.HasFlag(LanOperationSupport.ConfigurationInspection));
        Assert.False(xemu.Operations.HasFlag(LanOperationSupport.ProgrammaticHost));
        Assert.False(xemu.Operations.HasFlag(LanOperationSupport.ProgrammaticJoin));
        Assert.True(pcsx2.Modes.HasFlag(LanIntegrationMode.NativeLanGaming));
        Assert.True(pcsx2.Operations.HasFlag(LanOperationSupport.Launch));
        Assert.True(ppsspp.Modes.HasFlag(LanIntegrationMode.LocalWireless));
        Assert.True(dolphin.Modes.HasFlag(LanIntegrationMode.EmulatorNativeNetplay));
        Assert.All(LanCompatibilityCatalog.Providers, provider =>
        {
            Assert.False(provider.Operations.HasFlag(LanOperationSupport.ProgrammaticHost));
            Assert.False(provider.Operations.HasFlag(LanOperationSupport.ProgrammaticJoin));
        });
    }

    [Fact]
    public void XemuProviderDescriptorDoesNotClaimLobbyCreationOrJoin()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "xemu.exe");
        File.WriteAllText(executable, "xemu");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator { Id = "xemu", Name = "xemu", ExecutablePath = executable });
        var provider = new XemuNetworkProvider(new EmulatorManagerService(database));

        Assert.False(provider.Descriptor.Capabilities.HasFlag(MultiplayerCapability.LobbyCreate));
        Assert.False(provider.Descriptor.Capabilities.HasFlag(MultiplayerCapability.LobbyJoin));
        Assert.True(provider.Descriptor.Capabilities.HasFlag(MultiplayerCapability.CompatibilityCheck));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arcadia-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { }
        }
    }
}
