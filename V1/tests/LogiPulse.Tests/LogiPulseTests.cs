using LogiPulse.Models;
using LogiPulse.Services;
using Xunit;

namespace LogiPulse.Tests;

public sealed class LogiPulseTests
{
    private sealed class FakeAudioPlayer : IAudioAlertPlayer
    {
        public int PlayCount { get; private set; }
        public string? LastPath { get; private set; }

        public void PlayAlert(string? customSoundPath)
        {
            PlayCount++;
            LastPath = customSoundPath;
        }
    }

    private sealed class StubProvider : IBatteryProvider
    {
        private readonly ProviderPollResult _result;
        public StubProvider(string name, ProviderPollResult result)
        {
            Name = name;
            _result = result;
        }

        public string Name { get; }
        public Task<ProviderPollResult> PollAsync(CancellationToken cancellationToken) => Task.FromResult(_result);
    }

    [Theory]
    [InlineData(85, false, true, 10, BatteryVisualPalette.NeonGreen)]
    [InlineData(45, false, true, 10, BatteryVisualPalette.NeonYellow)]
    [InlineData(20, false, true, 10, BatteryVisualPalette.NeonOrange)]
    [InlineData(10, false, true, 10, BatteryVisualPalette.NeonRed)]
    [InlineData(24, false, true, 25, BatteryVisualPalette.NeonRed)] // Custom threshold!
    [InlineData(5, true, true, 10, BatteryVisualPalette.NeonCyan)]   // Charging overrides critical red
    [InlineData(50, false, false, 10, BatteryVisualPalette.OfflineGray)]
    public void BatteryVisualPalette_RespectsDynamicThresholdAndCharging(
        int pct, bool charging, bool online, int threshold, string expectedHex)
    {
        string actual = BatteryVisualPalette.GetHexColor(pct, charging, online, threshold);
        Assert.Equal(expectedHex, actual);
    }

    [Fact]
    public void AlertService_TriggersOnceAtCustomThreshold_RespectsRepeatCooldown_AndResetsWhenCharging()
    {
        var audio = new FakeAudioPlayer();
        var service = new AlertService(audio);
        var config = new AppConfig
        {
            CriticalThresholdPercent = 15,
            AudioAlertEnabled = true,
            RepeatAlertEnabled = true,
            RepeatAlertMinutes = 10,
            CustomSoundPath = "custom.wav"
        };

        var mouseLow = new DeviceBatteryState
        {
            Id = "ghub:mouse1",
            Name = "PRO X SUPERLIGHT 2",
            Kind = DeviceKind.Mouse,
            BatteryPercent = 14,
            IsCharging = false,
            IsOnline = true
        };

        DateTimeOffset t0 = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

        // 1. First drop below 15% triggers immediately.
        var r1 = service.Evaluate(new[] { mouseLow }, config, t0);
        Assert.Single(r1);
        Assert.Equal(1, audio.PlayCount);
        Assert.Equal("custom.wav", audio.LastPath);

        // 2. Two minutes later: cooldown not elapsed -> no spam.
        var r2 = service.Evaluate(new[] { mouseLow }, config, t0.AddMinutes(2));
        Assert.Empty(r2);
        Assert.Equal(1, audio.PlayCount);

        // 3. Ten minutes later: repeat alert fires.
        var r3 = service.Evaluate(new[] { mouseLow }, config, t0.AddMinutes(10));
        Assert.Single(r3);
        Assert.Equal(2, audio.PlayCount);

        // 4. Plugged in to charge -> resets alert state & no sound.
        var mouseCharging = mouseLow with { IsCharging = true };
        var r4 = service.Evaluate(new[] { mouseCharging }, config, t0.AddMinutes(11));
        Assert.Empty(r4);
        Assert.Equal(2, audio.PlayCount);

        // 5. Unplugged again while still <= 15% -> alerts immediately since charging reset state.
        var r5 = service.Evaluate(new[] { mouseLow }, config, t0.AddMinutes(12));
        Assert.Single(r5);
        Assert.Equal(3, audio.PlayCount);
    }

    [Fact]
    public void GHubProtocolParser_DynamicallyDiscoversMultipleWirelessDevicesAndModels()
    {
        const string devicesJson = """
        {
          "msgId": "1",
          "path": "/devices/list",
          "payload": {
            "deviceInfos": [
              {
                "id": "dev001",
                "displayName": "PRO X SUPERLIGHT 2",
                "deviceModel": "G PRO X SUPERLIGHT 2",
                "deviceType": "MOUSE",
                "state": "ACTIVE",
                "capabilities": { "hasBatteryStatus": true }
              },
              {
                "id": "dev002",
                "displayName": "G915 X LIGHTSPEED",
                "deviceType": "KEYBOARD",
                "state": "ACTIVE",
                "capabilities": { "hasBatteryStatus": true }
              },
              {
                "id": "dev003",
                "displayName": "G733 LIGHTSPEED",
                "deviceType": "HEADSET",
                "state": "ACTIVE",
                "capabilities": { "hasBatteryStatus": true }
              },
              {
                "id": "dev004",
                "displayName": "G502 HERO Wired",
                "deviceType": "MOUSE",
                "connectionType": "WIRED",
                "capabilities": { "hasBatteryStatus": false }
              }
            ]
          }
        }
        """;

        var list = GHubProtocolParser.ParseDevicesList(devicesJson);
        Assert.Equal(4, list.Count);
        Assert.Equal(DeviceKind.Mouse, list[0].Kind);
        Assert.True(list[0].HasBatteryCapability);
        Assert.Equal("PRO X SUPERLIGHT 2", list[0].Name);

        Assert.Equal(DeviceKind.Keyboard, list[1].Kind);
        Assert.Equal(DeviceKind.Headset, list[2].Kind);
        Assert.False(list[3].HasBatteryCapability);
    }

    [Fact]
    public void GHubProtocolParser_ParsesBatteryStatePayload()
    {
        const string batteryJson = """
        {
          "msgId": "2",
          "path": "/battery/dev001/state",
          "payload": {
            "percentage": 73,
            "charging": true
          }
        }
        """;

        GHubBatteryReading? reading = GHubProtocolParser.ParseBatteryState(batteryJson);
        Assert.NotNull(reading);
        Assert.Equal(73, reading.Percentage);
        Assert.True(reading.IsCharging);
        Assert.True(reading.IsOnline);
    }

    [Fact]
    public void HidppProtocol_ParsesUnifiedBatteryAndVoltageCorrectly()
    {
        // Unified battery response: 62%, level flags 0x04, charging status = 1 (recharging)
        byte[] unifiedResp = { 0x11, 0xFF, 0x06, 0x1A, 62, 0x04, 0x01, 0, 0, 0 };
        HidppBatteryInfo? unified = HidppProtocol.ParseUnifiedBatteryResponse(unifiedResp);
        Assert.NotNull(unified);
        Assert.Equal(62, unified.Percentage);
        Assert.True(unified.IsCharging);

        // Voltage response: 4040 mV (0x0FC8) -> ~80%, flags = 0x00 (discharging)
        byte[] voltageResp = { 0x11, 0x01, 0x07, 0x0A, 0x0F, 0xC8, 0x00, 0, 0, 0 };
        HidppBatteryInfo? voltage = HidppProtocol.ParseBatteryVoltageResponse(voltageResp);
        Assert.NotNull(voltage);
        Assert.Equal(80, voltage.Percentage);
        Assert.False(voltage.IsCharging);
    }

    [Fact]
    public async Task BatteryAggregatorService_MergesGHubAndHidppWithoutDuplicates_AndRespectsHiddenDevices()
    {
        var ghubDevices = new[]
        {
            new DeviceBatteryState { Id = "ghub:1", Name = "PRO X SUPERLIGHT 2", Kind = DeviceKind.Mouse, BatteryPercent = 80, Source = "Logitech G HUB" },
            new DeviceBatteryState { Id = "ghub:2", Name = "G915 X LIGHTSPEED", Kind = DeviceKind.Keyboard, BatteryPercent = 55, Source = "Logitech G HUB" }
        };

        var hidDevices = new[]
        {
            // Duplicate of mouse from G HUB (should be deduplicated)
            new DeviceBatteryState { Id = "hidpp:C547:01", Name = "PRO X SUPERLIGHT 2", Kind = DeviceKind.Mouse, BatteryPercent = 79, Source = "USB HID++ 2.0" },
            // Additional headset not reported by G HUB (should be appended!)
            new DeviceBatteryState { Id = "hidpp:0AB5:FF", Name = "G733 LIGHTSPEED", Kind = DeviceKind.Headset, BatteryPercent = 9, Source = "USB HID++ 2.0" }
        };

        var audio = new FakeAudioPlayer();
        var aggregator = new BatteryAggregatorService(
            new StubProvider("Logitech G HUB", new ProviderPollResult(ghubDevices, true, "OK", Array.Empty<string>())),
            new StubProvider("USB HID++ 2.0", new ProviderPollResult(hidDevices, true, "OK", Array.Empty<string>())),
            new MockBatteryProvider(),
            new AlertService(audio));

        var config = new AppConfig
        {
            UseDemoMode = false,
            AlwaysCombineHidppWithGHub = true,
            CriticalThresholdPercent = 10,
            HiddenDeviceIds = new List<string> { "ghub:2" }
        };

        AggregatedPollSnapshot snapshot = await aggregator.PollAsync(config, CancellationToken.None);

        Assert.Equal(3, snapshot.AllDevices.Count);
        Assert.Equal(2, snapshot.VisibleDevices.Count);
        Assert.DoesNotContain(snapshot.VisibleDevices, d => d.Id == "ghub:2");
        Assert.Contains(snapshot.VisibleDevices, d => d.Name == "G733 LIGHTSPEED");
        // Headset is at 9% <= 10% -> audio alert triggered!
        Assert.Equal(1, audio.PlayCount);
    }

    [Fact]
    public async Task BatteryAggregatorService_DeduplicatesPro2WirelessMouseVsPro2Lightspeed()
    {
        var ghubDevices = new[]
        {
            new DeviceBatteryState { Id = "ghub:dev00000002", Name = "PRO 2 Wireless Mouse", Kind = DeviceKind.Mouse, BatteryPercent = 51, IsCharging = true, Source = "Logitech G HUB" },
            new DeviceBatteryState { Id = "ghub:dev00000001", Name = "PRO X TKL Wireless Keyboard", Kind = DeviceKind.Keyboard, BatteryPercent = 58, Source = "Logitech G HUB" },
            new DeviceBatteryState { Id = "ghub:dev00000000", Name = "PRO X Wireless Gaming Headset", Kind = DeviceKind.Headset, BatteryPercent = 38, Source = "Logitech G HUB" }
        };

        var hidDevices = new[]
        {
            new DeviceBatteryState { Id = "hidpp:C547:01", Name = "PRO X TKL", Kind = DeviceKind.Keyboard, BatteryPercent = 58, Source = "USB HID++ 2.0" },
            new DeviceBatteryState { Id = "hidpp:C547:02", Name = "PRO 2 LIGHTSPEED", Kind = DeviceKind.Mouse, BatteryPercent = 51, IsCharging = true, Source = "USB HID++ 2.0" }
        };

        var aggregator = new BatteryAggregatorService(
            new StubProvider("Logitech G HUB", new ProviderPollResult(ghubDevices, true, "OK", Array.Empty<string>())),
            new StubProvider("USB HID++ 2.0", new ProviderPollResult(hidDevices, true, "OK", Array.Empty<string>())),
            new MockBatteryProvider(),
            new AlertService(new FakeAudioPlayer()));

        // Even with AlwaysCombineHidppWithGHub enabled, both mice must merge into 1!
        var combinedConfig = new AppConfig { UseDemoMode = false, AlwaysCombineHidppWithGHub = true };
        AggregatedPollSnapshot combined = await aggregator.PollAsync(combinedConfig, CancellationToken.None);
        Assert.Equal(3, combined.VisibleDevices.Count);
        Assert.Single(combined.VisibleDevices, d => d.Kind == DeviceKind.Mouse);

        // And by default (AlwaysCombineHidppWithGHub = false), G HUB alone returns the exact 3 devices cleanly.
        var defaultConfig = new AppConfig { UseDemoMode = false, AlwaysCombineHidppWithGHub = false };
        AggregatedPollSnapshot defaultSnap = await aggregator.PollAsync(defaultConfig, CancellationToken.None);
        Assert.Equal(3, defaultSnap.VisibleDevices.Count);
        Assert.All(defaultSnap.VisibleDevices, d => Assert.Equal("Logitech G HUB", d.Source));
    }

    [Fact]
    public async Task BatteryAggregatorService_FallsBackToHidppWhenGHubOffline()
    {
        var hidDevices = new[]
        {
            new DeviceBatteryState { Id = "hidpp:C547:02", Name = "PRO 2 LIGHTSPEED", Kind = DeviceKind.Mouse, BatteryPercent = 51, IsCharging = true, Source = "USB HID++ 2.0" }
        };

        var aggregator = new BatteryAggregatorService(
            new StubProvider("Logitech G HUB", new ProviderPollResult(Array.Empty<DeviceBatteryState>(), false, "Offline", Array.Empty<string>())),
            new StubProvider("USB HID++ 2.0", new ProviderPollResult(hidDevices, true, "HID++ aktiv", Array.Empty<string>())),
            new MockBatteryProvider(),
            new AlertService(new FakeAudioPlayer()));

        AggregatedPollSnapshot snapshot = await aggregator.PollAsync(new AppConfig { UseDemoMode = false }, CancellationToken.None);
        Assert.Single(snapshot.VisibleDevices);
        Assert.Equal("USB HID++ 2.0", snapshot.VisibleDevices[0].Source);
    }

    [Fact]
    public void ConfigService_RoundTripsAndClampsValues()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"logipulse_test_{Guid.NewGuid():N}.json");
        try
        {
            var svc = new ConfigService(tempFile);
            var cfg = new AppConfig
            {
                WindowX = 1420,
                WindowY = 85,
                IsLocked = true,
                IsVertical = true,
                CriticalThresholdPercent = 22,
                RepeatAlertMinutes = 15,
                WidgetOpacity = 0.85,
                HiddenDeviceIds = new List<string> { "ghub:old" }
            };

            svc.Save(cfg);
            AppConfig loaded = svc.Load();

            Assert.Equal(1420, loaded.WindowX);
            Assert.Equal(85, loaded.WindowY);
            Assert.True(loaded.IsLocked);
            Assert.True(loaded.IsVertical);
            Assert.Equal(22, loaded.CriticalThresholdPercent);
            Assert.Equal(15, loaded.RepeatAlertMinutes);
            Assert.Equal(0.85, loaded.WidgetOpacity, 2);
            Assert.Contains("ghub:old", loaded.HiddenDeviceIds);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
