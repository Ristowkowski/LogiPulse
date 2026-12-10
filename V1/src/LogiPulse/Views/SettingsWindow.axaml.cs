using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using LogiPulse.Models;
using LogiPulse.ViewModels;

namespace LogiPulse.Views;

public partial class SettingsWindow : Window
{
    private readonly MainWidgetViewModel _mainVm;
    private readonly Dictionary<string, CheckBox> _deviceVisibilityCheckboxes = new(StringComparer.OrdinalIgnoreCase);

    public SettingsWindow()
    {
        InitializeComponent();
        _mainVm = null!;
    }

    public SettingsWindow(MainWidgetViewModel mainVm)
    {
        InitializeComponent();
        _mainVm = mainVm;
        LoadFromConfig();
    }

    private void LoadFromConfig()
    {
        AppConfig cfg = _mainVm.Config;

        ThresholdSlider.Value = cfg.CriticalThresholdPercent;
        ThresholdValueText.Text = $"{cfg.CriticalThresholdPercent} %";
        AudioEnabledCheck.IsChecked = cfg.AudioAlertEnabled;
        RepeatEnabledCheck.IsChecked = cfg.RepeatAlertEnabled;
        RepeatMinutesBox.Value = cfg.RepeatAlertMinutes;
        SoundPathBox.Text = cfg.CustomSoundPath ?? string.Empty;

        int opacityPct = (int)Math.Round(cfg.WidgetOpacity * 100);
        OpacitySlider.Value = opacityPct;
        OpacityValueText.Text = $"{opacityPct} %";

        VerticalLayoutCheck.IsChecked = cfg.IsVertical;
        LockPositionCheck.IsChecked = cfg.IsLocked;
        AlwaysOnTopCheck.IsChecked = cfg.AlwaysOnTop;
        AutostartCheck.IsChecked = OperatingSystem.IsWindows()
            ? (cfg.StartWithWindows || LogiPulse.Services.WindowsDesktopHelper.IsAutostartEnabled())
            : cfg.StartWithWindows;
        CombineHidppCheck.IsChecked = cfg.AlwaysCombineHidppWithGHub;
        DemoModeCheck.IsChecked = cfg.UseDemoMode;

        RebuildDeviceVisibilityList();
        RebuildDemoSliders();
    }

    private void RebuildDeviceVisibilityList()
    {
        DeviceVisibilityPanel.Children.Clear();
        _deviceVisibilityCheckboxes.Clear();

        if (_mainVm.AllDevices.Count == 0)
        {
            DeviceVisibilityPanel.Children.Add(new TextBlock
            {
                Text = "Aktuell keine Geräte erkannt. Starte Logitech G HUB oder aktiviere den Test-Modus.",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse("#8EA4C8")),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        var hidden = new HashSet<string>(_mainVm.Config.HiddenDeviceIds, StringComparer.OrdinalIgnoreCase);
        foreach (DeviceBatteryState dev in _mainVm.AllDevices)
        {
            var cb = new CheckBox
            {
                Content = $"{dev.DisplayName} ({dev.Kind}) – {dev.BatteryPercent}% [{dev.Source}]",
                IsChecked = !hidden.Contains(dev.Id)
            };
            _deviceVisibilityCheckboxes[dev.Id] = cb;
            DeviceVisibilityPanel.Children.Add(cb);
        }
    }

    private void RebuildDemoSliders()
    {
        bool demoOn = DemoModeCheck.IsChecked == true;
        DemoControlsContainer.IsVisible = demoOn;
        DemoSlidersPanel.Children.Clear();

        if (!demoOn)
        {
            return;
        }

        foreach (DeviceBatteryState dev in _mainVm.Aggregator.MockProvider.GetCurrentSnapshot())
        {
            string devId = dev.Id;

            var card = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#1B2338")),
                CornerRadius = new Avalonia.CornerRadius(8),
                Padding = new Avalonia.Thickness(10, 8)
            };

            var stack = new StackPanel { Spacing = 4 };
            var topGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto")
            };

            var title = new TextBlock
            {
                Text = $"{dev.DisplayName} ({dev.Kind})",
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };

            var pctLabel = new TextBlock
            {
                Text = $"{dev.BatteryPercent} %",
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#00FF9C")),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Avalonia.Thickness(8, 0)
            };

            var chargingCheck = new CheckBox
            {
                Content = "Lädt",
                IsChecked = dev.IsCharging,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid.SetColumn(title, 0);
            Grid.SetColumn(pctLabel, 1);
            Grid.SetColumn(chargingCheck, 2);
            topGrid.Children.Add(title);
            topGrid.Children.Add(pctLabel);
            topGrid.Children.Add(chargingCheck);

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = dev.BatteryPercent,
                TickFrequency = 1,
                IsSnapToTickEnabled = true
            };

            void PushDemoUpdate()
            {
                int val = (int)Math.Round(slider.Value);
                pctLabel.Text = $"{val} %";
                _mainVm.Aggregator.MockProvider.UpdateDevice(devId, val, chargingCheck.IsChecked == true);
                _ = _mainVm.PollNowAsync();
            }

            slider.ValueChanged += (_, _) => PushDemoUpdate();
            chargingCheck.IsCheckedChanged += (_, _) => PushDemoUpdate();

            stack.Children.Add(topGrid);
            stack.Children.Add(slider);
            card.Child = stack;
            DemoSlidersPanel.Children.Add(card);
        }
    }

    private void OnThresholdSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (ThresholdValueText is not null)
        {
            ThresholdValueText.Text = $"{(int)Math.Round(e.NewValue)} %";
        }
    }

    private void OnOpacitySliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (OpacityValueText is not null)
        {
            OpacityValueText.Text = $"{(int)Math.Round(e.NewValue)} %";
        }
    }

    private void OnDemoModeCheckChanged(object? sender, RoutedEventArgs e)
    {
        if (_mainVm is null)
        {
            return;
        }

        RebuildDemoSliders();
    }

    private void OnAddDemoDeviceClick(object? sender, RoutedEventArgs e)
    {
        _mainVm.Aggregator.MockProvider.AddExtraDemoDevice();
        RebuildDemoSliders();
        _ = _mainVm.PollNowAsync();
    }

    private void OnRemoveDemoDeviceClick(object? sender, RoutedEventArgs e)
    {
        _mainVm.Aggregator.MockProvider.RemoveLastExtraDemoDevice();
        RebuildDemoSliders();
        _ = _mainVm.PollNowAsync();
    }

    private async void OnBrowseSoundClick(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Warnton auswählen (.wav oder .mp3)",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Audio-Dateien")
                {
                    Patterns = new[] { "*.wav", "*.mp3" }
                }
            }
        });

        IStorageFile? picked = files.FirstOrDefault();
        if (picked is not null)
        {
            SoundPathBox.Text = picked.TryGetLocalPath() ?? picked.Path.LocalPath;
        }
    }

    private void OnResetSoundClick(object? sender, RoutedEventArgs e)
    {
        SoundPathBox.Text = string.Empty;
    }

    private void OnTestSoundClick(object? sender, RoutedEventArgs e)
    {
        string? customPath = string.IsNullOrWhiteSpace(SoundPathBox.Text) ? null : SoundPathBox.Text.Trim();
        _mainVm.TestAudioAlert(customPath);
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        var hiddenIds = new HashSet<string>(_mainVm.Config.HiddenDeviceIds, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in _deviceVisibilityCheckboxes)
        {
            if (kv.Value.IsChecked == true)
            {
                hiddenIds.Remove(kv.Key);
            }
            else
            {
                hiddenIds.Add(kv.Key);
            }
        }

        var updated = new AppConfig
        {
            WindowX = _mainVm.Config.WindowX,
            WindowY = _mainVm.Config.WindowY,
            CriticalThresholdPercent = (int)Math.Round(ThresholdSlider.Value),
            AudioAlertEnabled = AudioEnabledCheck.IsChecked == true,
            RepeatAlertEnabled = RepeatEnabledCheck.IsChecked == true,
            RepeatAlertMinutes = (int)(RepeatMinutesBox.Value ?? 10),
            CustomSoundPath = string.IsNullOrWhiteSpace(SoundPathBox.Text) ? null : SoundPathBox.Text.Trim(),
            WidgetOpacity = OpacitySlider.Value / 100.0,
            IsVertical = VerticalLayoutCheck.IsChecked == true,
            IsLocked = LockPositionCheck.IsChecked == true,
            AlwaysOnTop = AlwaysOnTopCheck.IsChecked == true,
            StartWithWindows = AutostartCheck.IsChecked == true,
            AlwaysCombineHidppWithGHub = CombineHidppCheck.IsChecked == true,
            UseDemoMode = DemoModeCheck.IsChecked == true,
            HiddenDeviceIds = hiddenIds.ToList()
        };

        _mainVm.ApplyConfigChanges(updated);
        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
