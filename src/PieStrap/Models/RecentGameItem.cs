using System.ComponentModel;
using System.Windows.Media;
using PieStrap.Services;

namespace PieStrap.Models;

/// <summary>Ana ekrandaki "Oynamaya devam et" satırı; ad, simge ve sabitleme durumu sonradan değişebilir.</summary>
public sealed class RecentGameItem : INotifyPropertyChanged
{
    private string _title = "Roblox oyunu";
    private ImageSource? _icon;
    private bool _isPinned;
    private int? _averageFps;

    public RecentGameItem(string placeId, DateTime? playedAt, bool isPinned = false)
    {
        PlaceId = placeId;
        PlayedAt = playedAt;
        _isPinned = isPinned;
    }

    public string PlaceId { get; }
    public DateTime? PlayedAt { get; }
    public string Initial => string.IsNullOrWhiteSpace(Title) ? "R" : Title.Trim()[0].ToString().ToUpperInvariant();

    public string RelativeTime
    {
        get
        {
            if (PlayedAt is not DateTime played) return UiLocalization.Translate("Sabitlenen oyun");
            var age = DateTime.Now - played;
            var timeText = age.TotalMinutes < 1 ? UiLocalization.Translate("şimdi")
                : age.TotalHours < 24 && played.Date == DateTime.Now.Date ? UiLocalization.Translate("bugün")
                : played.Date == DateTime.Now.Date.AddDays(-1) ? UiLocalization.Translate("dün")
                : age.TotalDays < 7 ? UiLocalization.FormatKey("Time_DaysAgo", Math.Max(2, (int)age.TotalDays))
                : played.ToString("d MMM yyyy", UiLocalization.Culture);
            return IsPinned ? UiLocalization.FormatKey("Status_PinnedTime", timeText) : timeText;
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            Raise(nameof(IsPinned));
            Raise(nameof(PinSymbol));
            Raise(nameof(PinToolTip));
            Raise(nameof(RelativeTime));
        }
    }

    public string PinSymbol => IsPinned ? "★" : "☆";
    public string PinToolTip => UiLocalization.Translate(IsPinned ? "Favorilerden çıkar" : "Üste sabitle");

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; Raise(nameof(Title)); Raise(nameof(Initial)); } }
    }

    public ImageSource? Icon
    {
        get => _icon;
        set { if (!ReferenceEquals(_icon, value)) { _icon = value; Raise(nameof(Icon)); } }
    }

    public int? AverageFps
    {
        get => _averageFps;
        set
        {
            if (_averageFps == value) return;
            _averageFps = value;
            Raise(nameof(AverageFps));
            Raise(nameof(HasAverageFps));
            Raise(nameof(AverageFpsText));
        }
    }

    /// <summary>Oyunun genel ayardan ayrılan yanları; liste her kurulduğunda yeniden yazılır.</summary>
    public string OwnSettings { get; set; } = "";

    public bool HasAverageFps => AverageFps is not null;
    public string AverageFpsText => AverageFps is int fps
        ? UiLocalization.FormatKey("Favorite_AverageFps", fps)
        : string.Empty;

    /// <summary>Sabitlenen favorileri en üstte tutup son oyunlarla tekilleştirerek birleştirir.</summary>
    public static List<RecentGameItem> MergePlaces(
        IEnumerable<string>? favoritePlaceIds,
        IEnumerable<RecentPlace> recentPlaces)
    {
        var recentById = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        foreach (var place in recentPlaces)
        {
            if (!recentById.ContainsKey(place.PlaceId))
                recentById[place.PlaceId] = place.PlayedAt;
        }

        var result = new List<RecentGameItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (favoritePlaceIds is not null)
        {
            foreach (var rawId in favoritePlaceIds)
            {
                var id = rawId?.Trim() ?? string.Empty;
                if (!DesktopShortcutService.IsValidPlaceId(id) || !seen.Add(id)) continue;
                DateTime? playedAt = recentById.TryGetValue(id, out var dt) ? dt : null;
                result.Add(new RecentGameItem(id, playedAt, isPinned: true));
            }
        }

        foreach (var place in recentPlaces)
        {
            if (!DesktopShortcutService.IsValidPlaceId(place.PlaceId) || !seen.Add(place.PlaceId)) continue;
            result.Add(new RecentGameItem(place.PlaceId, place.PlayedAt, isPinned: false));
        }

        return result;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
