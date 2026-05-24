using System.Collections.ObjectModel;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ApexPingOptimizer.Models;
using ApexPingOptimizer.Services;

namespace ApexPingOptimizer;

public partial class MainWindow : Window
{
    private const int MaxSamples = 90;
    private const long MaxServersJsonBytes = 256 * 1024;

    private readonly ObservableCollection<Server> _servers = new();
    private readonly PingScanner _scanner = new();
    private readonly NetworkTweaks _tweaks = new();
    private readonly LinkedList<int?> _samples = new();
    private PingMonitor? _monitor;

    public MainWindow()
    {
        InitializeComponent();
        ServerGrid.ItemsSource = _servers;
        Loaded += OnLoaded;
        Closed += (_, _) => _monitor?.Dispose();
        GraphCanvas.SizeChanged += (_, _) => RedrawGraph();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        bool admin = IsAdmin();
        AdminStatus.Text = admin
            ? "✓ Running as Administrator"
            : "⚠ Not running as Administrator — registry tweaks will fail";
        AdminStatus.Foreground = (Brush)FindResource(admin ? "GoodBrush" : "WarnBrush");

        ApplyBtn.IsEnabled = admin;
        RevertBtn.IsEnabled = admin && _tweaks.HasBackup;

        LoadServers();
        Status($"Loaded {_servers.Count} datacenter entries from servers.json");
    }

    private static bool IsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    private void LoadServers()
    {
        try
        {
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "servers.json");
            if (!File.Exists(path)) { Status("servers.json is missing — drop it next to the .exe."); return; }

            var info = new FileInfo(path);
            if (info.Length > MaxServersJsonBytes)
            {
                Status($"servers.json is {info.Length} bytes — refusing to parse (cap is {MaxServersJsonBytes}).");
                return;
            }

            var json = File.ReadAllText(path);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("servers", out var arr) || arr.ValueKind != JsonValueKind.Array)
            {
                Status("servers.json: missing or malformed 'servers' array.");
                return;
            }

            int skipped = 0;
            foreach (var item in arr.EnumerateArray())
            {
                var region = TryGetString(item, "region");
                var name   = TryGetString(item, "name");
                var ip     = TryGetString(item, "ip");

                if (string.IsNullOrWhiteSpace(name) || !IpGuard.TryParsePublic(ip, out _))
                {
                    skipped++;
                    continue;
                }

                _servers.Add(new Server { Region = region, Name = name, Ip = ip });
            }

            if (skipped > 0) Status($"Loaded {_servers.Count} servers, skipped {skipped} invalid entries.");
        }
        catch (Exception ex)
        {
            Status($"Failed to load servers.json: {ex.Message}");
        }
    }

    private static string TryGetString(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";

    private void ScanAll_Click(object sender, RoutedEventArgs e) => AsyncCommand.Run(async () =>
    {
        SetScanButtons(false);
        try
        {
            Status("Scanning all datacenters…");
            await _scanner.ScanAsync(_servers, new Progress<Server>(_ => { }));
            var best = _servers.Where(s => s.AvgPing.HasValue).OrderBy(s => s.AvgPing).FirstOrDefault();
            Status(best is null
                ? "Scan complete — no servers reachable."
                : $"Scan complete. Best: {best.Region} · {best.Name} at {best.AvgPing} ms (jitter {best.Jitter} ms).");
        }
        finally { SetScanButtons(true); }
    }, Status, "Scan all");

    private void ScanSelected_Click(object sender, RoutedEventArgs e) => AsyncCommand.Run(async () =>
    {
        if (ServerGrid.SelectedItem is not Server s) { Status("Select a server first."); return; }
        SetScanButtons(false);
        try
        {
            Status($"Pinging {s.Name}…");
            await _scanner.ScanOneAsync(s);
            Status($"{s.Name}: {s.Status}");
        }
        finally { SetScanButtons(true); }
    }, Status, "Scan selected");

    private void SetScanButtons(bool enabled)
    {
        ScanAllBtn.IsEnabled = enabled;
        ScanSelectedBtn.IsEnabled = enabled;
    }

    private void ServerGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _monitor?.Dispose();
        _monitor = null;
        _samples.Clear();
        MonitorCurrent.Text = "—";
        RedrawGraph();

        if (ServerGrid.SelectedItem is not Server s)
        {
            MonitorTarget.Text = "Select a server to start monitoring";
            return;
        }

        _monitor = PingMonitor.TryCreate(s.Ip, OnPingSample);
        if (_monitor is null)
        {
            MonitorTarget.Text = $"{s.Name} rejected (not a public IPv4)";
            return;
        }

        MonitorTarget.Text = $"Pinging {s.Name} · {s.Ip} (every 1s)";
        _monitor.Start();
    }

    private void OnPingSample(int? ms)
    {
        Dispatcher.Invoke(() =>
        {
            _samples.AddLast(ms);
            while (_samples.Count > MaxSamples) _samples.RemoveFirst();
            MonitorCurrent.Text = ms.HasValue ? $"{ms} ms" : "lost";
            MonitorCurrent.Foreground = SampleBrush(ms);
            RedrawGraph();
        });
    }

    private Brush SampleBrush(int? ms) => ms switch
    {
        null  => (Brush)FindResource("AccentBrush"),
        < 60  => (Brush)FindResource("GoodBrush"),
        < 100 => (Brush)FindResource("WarnBrush"),
        _     => (Brush)FindResource("AccentBrush"),
    };

    private void RedrawGraph()
    {
        GraphCanvas.Children.Clear();
        double w = GraphCanvas.ActualWidth;
        double h = GraphCanvas.ActualHeight;
        if (w <= 0 || h <= 0 || _samples.Count < 2) return;

        var values = _samples.ToList();
        int maxMs = Math.Max(80, values.Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty(80).Max());
        maxMs = (int)(Math.Ceiling(maxMs / 50.0) * 50);

        for (int gridY = 0; gridY <= maxMs; gridY += 50)
        {
            double y = h - (gridY / (double)maxMs) * h;
            GraphCanvas.Children.Add(new Line
            {
                X1 = 0, X2 = w, Y1 = y, Y2 = y, StrokeThickness = 1,
                Stroke = new SolidColorBrush(Color.FromArgb(40, 139, 148, 158))
            });
            var label = new TextBlock { Text = $"{gridY}", Foreground = (Brush)FindResource("SubtleBrush"), FontSize = 10 };
            Canvas.SetLeft(label, 4);
            Canvas.SetTop(label, Math.Max(0, y - 12));
            GraphCanvas.Children.Add(label);
        }

        var poly = new Polyline { Stroke = (Brush)FindResource("AccentBrush"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i < values.Count; i++)
        {
            int? v = values[i];
            if (!v.HasValue) continue;
            double x = (i / (double)(MaxSamples - 1)) * w;
            double y = h - (Math.Min(v.Value, maxMs) / (double)maxMs) * h;
            poly.Points.Add(new Point(x, y));
        }
        GraphCanvas.Children.Add(poly);
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => AsyncCommand.Run(async () =>
    {
        await Task.Yield();
        if (!IsAdmin()) { Status("Apply requires Administrator. Re-launch as admin."); return; }

        if (_tweaks.HasBackup)
        {
            var ok = MessageBox.Show(this, "A previous backup already exists. Apply will overwrite it. Continue?",
                "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ok != MessageBoxResult.Yes) return;
        }

        var notes = _tweaks.Apply();
        RevertBtn.IsEnabled = true;
        Status("Tweaks applied:\n" + string.Join("\n", notes) + "\n  Backup: " + NetworkTweaks.BackupPath);
    }, Status, "Apply tweaks");

    private void Revert_Click(object sender, RoutedEventArgs e) => AsyncCommand.Run(async () =>
    {
        await Task.Yield();
        if (!IsAdmin()) { Status("Revert requires Administrator. Re-launch as admin."); return; }

        var notes = _tweaks.Revert();
        RevertBtn.IsEnabled = _tweaks.HasBackup;
        Status("Tweaks reverted:\n" + string.Join("\n", notes));
    }, Status, "Revert tweaks");

    private void Status(string text) => StatusText.Text = text;
}
