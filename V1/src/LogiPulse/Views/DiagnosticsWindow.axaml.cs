using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LogiPulse.Models;
using LogiPulse.ViewModels;

namespace LogiPulse.Views;

public partial class DiagnosticsWindow : Window
{
    private readonly MainWidgetViewModel _mainVm;

    public DiagnosticsWindow()
    {
        InitializeComponent();
        _mainVm = null!;
    }

    public DiagnosticsWindow(MainWidgetViewModel mainVm)
    {
        InitializeComponent();
        _mainVm = mainVm;
        _mainVm.SnapshotUpdated += RenderDiagnostics;
        Closed += (_, _) => _mainVm.SnapshotUpdated -= RenderDiagnostics;
        RenderDiagnostics();
    }

    private void RenderDiagnostics()
    {
        StatusText.Text = _mainVm.PrimaryStatus;

        var sb = new StringBuilder();
        sb.AppendLine("=== Aktuell erkannte Geräte ===");
        if (_mainVm.AllDevices.Count == 0)
        {
            sb.AppendLine("(Keine kabellosen Geräte gefunden)");
        }
        else
        {
            foreach (DeviceBatteryState d in _mainVm.AllDevices)
            {
                sb.AppendLine($"- {d.DisplayName} | Typ={d.Kind} | Akku={d.BatteryPercent}% | Lädt={d.IsCharging} | Online={d.IsOnline} | Quelle={d.Source} | ID={d.Id}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("=== Protokoll-Log ===");
        foreach (string line in _mainVm.DiagnosticLog)
        {
            sb.AppendLine(line);
        }

        LogTextBox.Text = sb.ToString();
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        await _mainVm.PollNowAsync();
        RenderDiagnostics();
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is not null && !string.IsNullOrEmpty(LogTextBox.Text))
        {
            await Clipboard.SetTextAsync(LogTextBox.Text);
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
