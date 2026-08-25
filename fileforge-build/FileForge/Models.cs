using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace FileForge;

public sealed class ThumbnailItem
{
    public int PageNumber { get; init; }
    public ImageSource? Preview { get; init; }
}

public sealed class PageItem : INotifyPropertyChanged
{
    private int _order;
    private int _rotation;
    private bool _removed;

    public int Order
    {
        get => _order;
        set { _order = value; OnPropertyChanged(); OnPropertyChanged(nameof(Status)); }
    }

    public int OriginalPage { get; init; }

    public int Rotation
    {
        get => _rotation;
        set { _rotation = ((value % 360) + 360) % 360; OnPropertyChanged(); OnPropertyChanged(nameof(Status)); }
    }

    public bool Removed
    {
        get => _removed;
        set { _removed = value; OnPropertyChanged(); OnPropertyChanged(nameof(Status)); }
    }

    public string Status => Removed ? "Removed" : Rotation == 0 ? "Keep" : $"Keep · rotate {Rotation}°";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
