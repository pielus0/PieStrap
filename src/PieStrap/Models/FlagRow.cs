using System.ComponentModel;
using PieStrap.Services;

namespace PieStrap.Models;

/// <summary>Düzenleyici tablosundaki bir satır: bayrak adı + düzenlenebilir değer.</summary>
public sealed class FlagRow : INotifyPropertyChanged
{
    private readonly Action<FlagRow> _onEdited;
    private bool _enabled;

    public FlagRow(string name, object value, bool enabled, Action<FlagRow> onEdited)
    {
        Name = name;
        Value = value;
        _enabled = enabled;
        _onEdited = onEdited;
    }

    public string Name { get; }
    public object Value { get; private set; }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            Raise(nameof(Enabled));
            _onEdited(this);
        }
    }

    public string ValueText
    {
        get => FastFlagService.FormatValue(Value);
        set
        {
            if (string.IsNullOrWhiteSpace(value)) { Raise(nameof(ValueText)); return; } // boş değer kabul edilmez
            var parsed = FastFlagService.ParseValue(value);
            if (Equals(parsed, Value)) { Raise(nameof(ValueText)); return; }
            Value = parsed;
            Raise(nameof(ValueText));
            _onEdited(this);
        }
    }

    /// <summary>Roblox bu bayrağı okur mu? (izin listesinde mi)</summary>
    public bool Allowed => FastFlagService.AllowedFlags.Contains(Name);
    public string AllowedMark => Allowed ? "✓" : "✕";
    public string[] Tags => FastFlagService.TagsFor(Name).Select(Services.UiLocalization.Translate).ToArray();

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
