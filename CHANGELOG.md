# Changelog

All notable user-facing changes to PieStrap are recorded here.

## [Unreleased]

- Rebranded the app and installer as PieStrap. Existing FStrap user data is migrated on first launch.

## [0.1.0] - 2026-12-15

### Added

- Independent Windows launcher for downloading, verifying, and starting the official Roblox client.
- Registration and restoration support for `roblox-player:` and `roblox:` links.
- FastFlag settings cards, advanced editor, profiles, search, JSON import/export, and automatic saving.
- Recently played experiences with join, favorite pinning, and desktop shortcut options.
- Download progress, installed version, live game state, and local session summary.
- Spotify media-session integration, album-art notifications, and optional playback overlay controls.
- Optional Discord Rich Presence, FPS/ping display, server location lookup, and experience names and icons.
- Log-folder shortcuts and diagnostic reports with sensitive values masked where supported.
- Windows x64 setup installer and automated Windows CI build and test workflow.

### Security and privacy

- Roblox client packages are checked against manifest MD5 values; archive extraction paths are validated.
- WebView2 installer signatures are checked when its installation is required.
- PieStrap does not read Roblox account cookies or modify client files.
- Diagnostic reports mask the Windows username and require approval before including the latest Roblox log.

---

# Değişiklik günlüğü

PieStrap'teki kullanıcıya dönük önemli değişiklikler burada listelenir.

## [Yayınlanmadı]

- Uygulama ve kurulum sihirbazı PieStrap olarak yeniden adlandırıldı. Eski FStrap kullanıcı verileri ilk açılışta taşınır.

## [0.1.0] - 2026-12-15

### Eklendi

- Resmi Roblox istemcisini indiren, doğrulayan ve başlatan bağımsız Windows başlatıcısı.
- `roblox-player:` ve `roblox:` bağlantılarını kaydetme ve önceki işleyiciyi geri yükleme desteği.
- FastFlag ayar kartları, gelişmiş düzenleyici, profiller, arama, JSON içe/dışa aktarma ve otomatik kaydetme.
- Son oynanan oyunlar, oyuna katılma, favorileri sabitleme ve masaüstü kısayolu seçenekleri.
- İndirme ilerlemesi, kurulu sürüm, canlı oyun durumu ve yerel oturum özeti.
- Spotify medya oturumu entegrasyonu, albüm kapaklı bildirimler ve isteğe bağlı oynatma katmanı kontrolleri.
- İsteğe bağlı Discord Rich Presence, FPS/ping göstergesi, sunucu konumu araması ve oyun adı ile simgesi.
- Günlük klasörlerine kısayollar ve desteklenen alanları maskeleyen tanılama raporları.
- Windows x64 kurulum paketi ve otomatik Windows derleme ve test iş akışı.

### Güvenlik ve gizlilik

- Roblox istemci paketleri manifestteki MD5 değerlerine göre doğrulanır; arşiv açma yolları denetlenir.
- WebView2 kurulumu gerektiğinde yükleyici imzaları doğrulanır.
- PieStrap Roblox hesap çerezlerini okumaz ve istemci dosyalarını değiştirmez.
- Tanılama raporları Windows kullanıcı adını maskeler; en güncel Roblox günlüğünü eklemeden önce onay ister.
