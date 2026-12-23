using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using NotWin.Core;

namespace NotWin.Dock;

/// <summary>One dock slot. Kept alive across refreshes (updated in place) so hover state and the icon survive.</summary>
public sealed class DockItemViewModel : INotifyPropertyChanged
{
    private DockItem _item;
    private ImageSource _icon;

    public DockItemViewModel(DockItem item, ImageSource icon)
    {
        _item = item;
        _icon = icon;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public DockItem Item => _item;
    public string AppId => _item.AppId;
    public string DisplayName => _item.DisplayName;
    public bool Running => _item.Running;

    /// <summary>The name tooltip: only for apps with no windows (running ones show window previews instead, Plan 7).</summary>
    public bool ShowTooltip => !_item.Running || !PreviewsEnabled;

    /// <summary>The "Window previews in the dock" switch, set by the dock controller.</summary>
    public static bool PreviewsEnabled { get; set; } = true;
    public bool Focused => _item.Focused;
    public ImageSource Icon => _icon;

    /// <summary>The red number; null: none.</summary>
    public string? Badge { get => _badge; set { if (_badge != value) { _badge = value; Raise(); } } }

    /// <summary>A window of the app asked for attention: the icon pulses and its dot stays red until the app is opened.</summary>
    public bool Attention { get => _attention; set { if (_attention != value) { _attention = value; Raise(); } } }

    private string? _badge;
    private bool _attention;

    public void Update(DockItem item, ImageSource icon)
    {
        _item = item;
        if (!ReferenceEquals(_icon, icon)) { _icon = icon; Raise(nameof(Icon)); }
        Raise(nameof(Item)); Raise(nameof(DisplayName)); Raise(nameof(Running)); Raise(nameof(Focused)); Raise(nameof(ShowTooltip));
    }

    private void Raise([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
