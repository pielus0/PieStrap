namespace PieStrap.Models;

public class AppSettings
{
    public bool ApplyFastFlagsOnLaunch { get; set; } = true;

    /// <summary>İlk 30 sn içinde hata koduyla kapanan istemciyi yeniden başlat (en çok 5). Varsayılan: kapalı.</summary>
    public bool AutoRestartOnCrash { get; set; }

    /// <summary>Oyun adı/simgesi için Roblox'un herkese açık API'lerine istek at. Varsayılan: açık.</summary>
    public bool FetchGameInfo { get; set; } = true;

    /// <summary>Read local Roblox session logs for the recent-games list.</summary>
    public bool TrackGameActivity { get; set; } = true;

    public string Theme { get; set; } = "Gece";
    public string AccentColor { get; set; } = "Mor";
    /// <summary>Hazır tasarımın adı veya "user:" + tema klasörü.</summary>
    public string Design { get; set; } = "Classic";
    /// <summary>Ana pencerenin köşelerini ve düğmelerini PieStrap çizer.</summary>
    public bool OwnWindowFrame { get; set; }
    public int WindowRadius { get; set; } = 20;
    /// <summary>"windows" (sağda) ya da "dots" (solda renkli noktalar).</summary>
    public string WindowButtons { get; set; } = "dots";

    /// <summary>Hareketli arka plan Roblox açıkken de oynasın mı.</summary>
    public bool WallpaperWhilePlaying { get; set; }
    public string Language { get; set; } = "tr";

    /// <summary>İlk açılış karşılama ekranı tamamlandı mı?</summary>
    public bool FirstRunCompleted { get; set; }

    /// <summary>Kullanıcı sayısına katılma izni; null ise henüz sorulmadı.</summary>
    public bool? ShareUsage { get; set; }
    /// <summary>Açılışta ve açıkken birkaç saatte bir GitHub'a yeni PieStrap sürümü sorulur.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>En son sayıldığı gün (UTC, yyyy-MM-dd).</summary>
    public string? LastCountedDay { get; set; }

    /// <summary>Only save Roblox usernames locally when the user opts in. Never stores passwords or session cookies.</summary>
    public bool SaveAccountNames { get; set; }
    public List<string> SavedAccountNames { get; set; } = new();
    /// <summary>Hesaplar sayfasında en son seçilen hesap.</summary>
    public string? SelectedAccountName { get; set; }
    /// <summary>Oyuna (place numarası) atanan hesap; olmayanlar seçili hesapla açılır.</summary>
    public Dictionary<string, string> GameAccounts { get; set; } = new();
    /// <summary>Roblox'ta oturumu açık olduğu en son görülen hesap; Roblox içinden yapılan değişikliği anlamak için.</summary>
    public string? LastRobloxAccount { get; set; }

    /// <summary>Roblox istemcisinin kurulacağı kök klasör. Boşsa uygulama veri klasörü kullanılır.</summary>
    public string? InstallDir { get; set; }

    /// <summary>Açıkça izin verilirse sunucu IP'si ipinfo.io'ya sorulup konum gösterilir. Varsayılan: kapalı.</summary>
    public bool LookupServerLocation { get; set; }

    /// <summary>Sunucu bulucu, sunucuların ülkesini kayıtlı hesabın oturumuyla Roblox'a sorar. Varsayılan: kapalı.</summary>
    public bool ShowCountryBeforeJoin { get; set; }

    /// <summary>Show an FPS/ping overlay while Roblox is running. Disabled by default.</summary>
    public bool ShowPingOverlay { get; set; }
    public string PingOverlayPosition { get; set; } = "BottomLeft";

    /// <summary>Kullanıcı uzaktayken 15 dakikada bir kamera tuşuna basar. Varsayılan: kapalı.</summary>
    public bool AntiAfkEnabled { get; set; }
    /// <summary>Kullanıcı dönmeden en fazla kaç saat oyunda tutulur (1, 2 veya 4).</summary>
    public int AntiAfkHours { get; set; } = 2;
    public List<string> AntiAfkOffPlaceIds { get; set; } = new();

    /// <summary>Başka pencereye geçince Roblox'un sesini kapatır. Varsayılan: kapalı.</summary>
    public bool AutoMuteEnabled { get; set; }
    /// <summary>Roblox arkadayken işlemci payı, dolayısıyla FPS'i azaltılır.</summary>
    public bool SlowInBackground { get; set; }
    /// <summary>Arkadayken hedeflenen FPS: 30, 15 ya da 5.</summary>
    public int BackgroundFps { get; set; } = 15;
    /// <summary>PieStrap'in kapattığı bir ses henüz geri açılmadı.</summary>
    public bool AutoMutePending { get; set; }

    /// <summary>Oynarken son saniyeleri bellekte tutar; kısayola basınca klip kaydeder. Varsayılan: kapalı.</summary>
    public bool ClipsEnabled { get; set; }
    public int ClipSeconds { get; set; } = 30;
    public int ClipFps { get; set; } = 60;
    public bool ClipMicrophone { get; set; }
    /// <summary>Boşsa Windows'un varsayılan mikrofonu.</summary>
    public string? ClipMicrophoneId { get; set; }
    /// <summary>Klipteki ses düzeyleri, yüzde (0-200).</summary>
    public int ClipMicrophoneVolume { get; set; } = 100;
    public int ClipGameVolume { get; set; } = 100;
    public int ClipAppsVolume { get; set; } = 100;
    /// <summary>Sesi klibe eklenen öteki uygulamaların program adları, ör. "Discord".</summary>
    public List<string> ClipApps { get; set; } = new();
    public string ClipHotkey { get; set; } = "Ctrl+F8";

    public bool ShowSpotifySongToast { get; set; }
    public bool ShowSpotifyOverlay { get; set; }
    public string MusicSourceApp { get; set; } = "Spotify";
    public string SpotifyOverlayPosition { get; set; } = "TopLeft";
    public bool SpotifyOverlayControls { get; set; } = true;

    public Dictionary<string, object> FastFlags { get; set; } = new()
    {
        ["FFlagDebugGraphicsPreferD3D11"] = true
    };

    public string ActiveFastFlagProfile { get; set; } = "Varsayılan";
    public Dictionary<string, Dictionary<string, object>> FastFlagProfiles { get; set; } = new();
    /// <summary>FastFlags that remain in a profile but are not written to Roblox.</summary>
    public Dictionary<string, List<string>> DisabledFastFlagProfiles { get; set; } = new();
    /// <summary>Hazır paket uygulanmadan önceki kendi ayarları (profil adı → değerler).</summary>
    public Dictionary<string, FlagSnapshot> FlagsBeforePreset { get; set; } = new();
    /// <summary>Place ID to FastFlag profile name; absent entries use the currently selected profile.</summary>
    /// <summary>"" (fark etmez), "europe", "asia" veya "america".</summary>
    public string PreferredRegion { get; set; } = "";
    public List<ServerEntry> ServerHistory { get; set; } = new();
    /// <summary>Ülkelere göre ping özeti; IP veya sunucu kimliği içermez.</summary>
    public List<ServerPingRecord> ServerPings { get; set; } = new();
    public Dictionary<string, string> GameFastFlagProfiles { get; set; } = new();

    /// <summary>Ana ekranda "Oynamaya devam et" listesinin üstüne sabitlenen favori oyunların place numaraları.</summary>
    public List<string> FavoritePlaceIds { get; set; } = new();

    /// <summary>Ana sayfada canlı Roblox durumu ve oturum süresi özetini göster. Varsayılan: açık.</summary>
    public bool ShowLiveStatus { get; set; } = true;

    /// <summary>Show Windows notifications for launcher events.</summary>
    public bool EnableNotifications { get; set; } = true;

    public long TotalTrackedSeconds { get; set; }
    public int TotalSessionCount { get; set; }
    public long LastSessionSeconds { get; set; }
    public string? LastSessionPlaceId { get; set; }
    public DateTime? LastSessionEndedUtc { get; set; }
    public List<GameSessionRecord> GameSessions { get; set; } = new();
    /// <summary>Lifetime per-game totals kept separately from the bounded session history; stored locally.</summary>
    public Dictionary<string, long> GamePlaytimeSeconds { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Yeni hafta başlayınca geçen haftanın özeti bildirilir.</summary>
    public bool WeeklySummary { get; set; } = true;
    /// <summary>Özeti gösterilmiş ya da atlanmış son haftanın pazartesisi.</summary>
    public DateTime? WeeklySummarySeen { get; set; }
    public bool BreakReminderEnabled { get; set; }
    public int BreakReminderMinutes { get; set; } = 120;

    /// <summary>Oynanan oyunu yerel Discord masaüstü istemcisine IPC üzerinden bildirir. Varsayılan: kapalı.</summary>
    public bool EnableDiscordRpc { get; set; }
    public bool DiscordShowGameName { get; set; } = true;
    public bool DiscordShowElapsed { get; set; } = true;
    public bool DiscordShowServerRegion { get; set; }
    public bool DiscordShowSpotify { get; set; }
    public bool DiscordShowProfile { get; set; }
    public bool DiscordShowPerf { get; set; }
    /// <summary>Kart satırlarını kullanıcı yazar; parçalar için <see cref="Services.DiscordStatus"/>.</summary>
    public bool DiscordCustomText { get; set; }
    public string DiscordLine1 { get; set; } = "";
    public string DiscordLine2 { get; set; } = "";
    /// <summary>Büyük resim oyunun simgesi olur; kapalıyken PieStrap logosu.</summary>
    public bool DiscordShowIcon { get; set; } = true;
    public bool DiscordGameButton { get; set; } = true;
    public bool DiscordDownloadButton { get; set; }
    /// <summary>Roblox kapalıyken Discord'da hiçbir şey görünmez.</summary>
    public bool DiscordHideIdle { get; set; }
    /// <summary>Discord'da hiç görünmeyen oyunlar.</summary>
    public List<string> DiscordHiddenPlaceIds { get; set; } = new();

    /// <summary>Nişangâh ve ekran rengi; kendi ayarı olmayan bütün oyunlarda geçerlidir.</summary>
    public GameLook Look { get; set; } = new();
    /// <summary>Oyuna (place numarası) özel nişangâh ve ekran rengi.</summary>
    public Dictionary<string, GameLook> GameLooks { get; set; } = new();

    /// <summary>Roblox dosyalarını değiştirmenin riski okunup kabul edildi.</summary>
    public bool ModRiskAccepted { get; set; }
    /// <summary>Özel modlar ve içerik yöneticisi ayarları.</summary>
    public bool EnableCustomDeathSound { get; set; }
    /// <summary>Roblox'un içindeki seslerden biri ("oof" ya da "ouch"); null ise kullanıcının dosyası.</summary>
    public string? DeathSoundPreset { get; set; }
    public string? CustomDeathSoundPath { get; set; }
    public bool EnableCustomCursor { get; set; }
    /// <summary>Hazır imlecin adı; null ise kullanıcının dosyası.</summary>
    public string? CursorDesign { get; set; }
    public string CursorColor { get; set; } = "#FFFFFF";
    public string? CustomCursorPath { get; set; }
    public bool EnableCustomFont { get; set; }
    public string? CustomFontPath { get; set; }
    /// <summary>Hazır gökyüzünün adı, "own" ise kullanıcının resmi, null ise Roblox'un gökyüzü.</summary>
    public string? SkyDesign { get; set; }
    public string? CustomSkyPath { get; set; }
    public List<string> EnabledModPacks { get; set; } = new();

    /// <summary>Bağlantı penceresinde WARP için son kullanılan seçenek.</summary>
    public bool WarpDnsOnly { get; set; }
}

public sealed class ServerEntry
{
    /// <summary>Roblox sunucuları günler içinde kapanır; daha eskisine zaten girilemez. Engellenenler silinmez.</summary>
    internal static readonly TimeSpan KeepFor = TimeSpan.FromDays(14);

    internal static void Trim(List<ServerEntry> history, DateTime nowUtc) => history.RemoveAll(s => s is null || !s.Blocked && nowUtc - s.LastJoinedUtc > KeepFor);

    public string JobId { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public DateTime? FirstJoinedUtc { get; set; }
    public DateTime LastJoinedUtc { get; set; }
    public int JoinCount { get; set; } = 1;
    public string? Country { get; set; }
    public int? Players { get; set; }
    /// <summary>Kullanıcının bu sunucuda ölçülen pingi (ortanca).</summary>
    public int? PingMs { get; set; }
    public bool Blocked { get; set; }
}

public sealed class FlagSnapshot
{
    public Dictionary<string, object> Flags { get; set; } = new();
    public List<string> Disabled { get; set; } = new();
}

public sealed class ServerPingRecord
{
    public string Country { get; set; } = "";
    public int Ms { get; set; }
    /// <summary>Örneklerin %75'inin altında kaldığı değerin ortancadan farkı; tek tük sıçramalar sayılmaz.</summary>
    public int SpreadMs { get; set; }
    public DateTime MeasuredUtc { get; set; }
}

public sealed class GameSessionRecord
{
    public string? PlaceId { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime EndedAtUtc { get; set; }
    public long DurationSeconds { get; set; }
    public long FpsTotal { get; set; }
    public int FpsSampleCount { get; set; }
    /// <summary>Oturum başlarken uygulanmış flag'lerin parmak izi; bilinmiyorsa null.</summary>
    public string? FlagSignature { get; set; }
}
