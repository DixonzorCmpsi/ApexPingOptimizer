using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ApexPingOptimizer.Models;

public sealed class Server : INotifyPropertyChanged
{
    public string Region { get; init; } = "";
    public string Name { get; init; } = "";
    public string Ip { get; init; } = "";

    private int? _minPing;
    private int? _avgPing;
    private int? _jitter;
    private int _loss;
    private string _status = "—";

    public int? MinPing { get => _minPing; set => Set(ref _minPing, value); }
    public int? AvgPing { get => _avgPing; set => Set(ref _avgPing, value); }
    public int? Jitter  { get => _jitter;  set => Set(ref _jitter,  value); }
    public int  LossPct { get => _loss;    set => Set(ref _loss,    value); }
    public string Status { get => _status; set => Set(ref _status,  value); }

    public string Display => $"{Region}  ·  {Name}";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

public sealed class ServerFile
{
    public List<Server> Servers { get; set; } = new();
}
