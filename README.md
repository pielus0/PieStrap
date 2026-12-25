<p align="center">
  <img src="src/PieStrap/Assets/PieStrap-Logo.svg" alt="PieStrap app icon" width="128">
</p>

# PieStrap

**PieStrap** is an independent Windows launcher that downloads, verifies, and starts the official Roblox client. It brings installation, FastFlag settings, recently played experiences, session tools, and optional client content mods together in one WPF desktop app.

> PieStrap is not developed, published, or supported by Roblox Corporation. When you enable mods, PieStrap replaces selected local Roblox content files and keeps backups for restoration. It does not inject code into the Roblox process or modify its memory.

## Screenshots / Ekran görüntüleri

<p align="center">
  <img src="assets/screenshots/home.png" alt="PieStrap home page / PieStrap ana sayfası" width="49%">
  <img src="assets/screenshots/fastflags.png" alt="PieStrap FastFlags settings / PieStrap FastFlag ayarları" width="49%">
</p>
<p align="center">
  <img src="assets/screenshots/music-overlay.png" alt="PieStrap music overlay with Spotify, Apple Music, SoundCloud, and YouTube Music / Spotify, Apple Music, SoundCloud ve YouTube Music destekli PieStrap müzik katmanı" width="88%">
</p>

## Features

- Finds the current Roblox version, downloads required packages, verifies them against the manifest's MD5 values, and extracts them to a local version folder.
- Checks GitHub for a newer PieStrap release on startup. **Update & Install** downloads the setup file, verifies it against that release's SHA-256 checksum, and starts the installer; **Release Notes** opens the release page.
- Can register `roblox-player:` and `roblox:` links to open with PieStrap. The previous handler is backed up and restored when PieStrap is unregistered.
- Can optionally allow multiple Roblox clients at once by holding Roblox's single-instance mutex. Roblox does not officially support this; use it at your own risk.
- Provides optional custom death sounds, cursors, fonts, and content packs under `Mods/<PackName>/content/`. Original client content files are backed up and can be restored from the Mods page.
- Opens saved Roblox accounts in separate in-app browser profiles. Account names are saved only when you enable account saving.
- Manages supported FastFlags through settings cards or an advanced editor, with profiles, search, JSON import/export, and automatic saving.
- Lists recently played experiences from Roblox logs, with options to join, pin favorites, and create desktop shortcuts.
- Shows download progress, the installed version, live game status, and a local session summary. Its playtime page breaks this week's and all-time playtime down by game; data stays on the computer.
- Displays a seven-day playtime chart and daily average FPS when activity tracking and FPS samples are available.
- Shows each favorite game's average FPS when activity tracking and the FPS overlay are enabled and samples are available; the FPS line stays hidden otherwise.
- Offers an optional break reminder during Roblox sessions, with 1, 1.5, 2, or 3 hour intervals.
- Displays current physical RAM usage and available memory in the header, with the indicator color changing as free memory gets low.
- Follows Spotify, Apple Music, SoundCloud, or YouTube Music through Windows media sessions. Choose a source from an animated selector with app icons; the selected app can show album-art notifications and an optional playback overlay with controls.
- Adds a PieStrap notification-area menu that changes with Roblox's state. It shows the current experience and live session time while playing, and total play time while Roblox is closed; it also shows FastFlag and memory summaries. The menu closes when you click outside it or press Esc.
- Can show the Roblox server country in this menu when activity tracking and server location lookup are enabled and a location is available.
- Shows a short branded startup animation when PieStrap is opened from the desktop, then transitions into the main window.
- Uses animated transitions when switching app pages, with refreshed app branding and corrected English translations.
- Includes a Discord Rich Presence preview and optional integrations such as an FPS/ping display, server location, and experience names and icons. Some features are off by default.
- Provides a Roblox Studio launch menu beside **Play** and an optional setup choice that opens Roblox's official Studio download page after installation.
- Creates a diagnostic ZIP with the PieStrap version, Windows details, and recent app log. You can choose whether to include the latest Roblox log.

## Installation and use

1. Download and run [PieStrap-Setup.exe](https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe).
2. For a download-integrity check, get `SHA256SUMS.txt` from the same [release](https://github.com/pielus0/PieStrap/releases/latest), then compare its hash with `Get-FileHash .\PieStrap-Setup.exe -Algorithm SHA256`. Because both files come from the same release, this detects corruption but does not independently authenticate the publisher.
3. Open PieStrap after installation. The protocol registration needed to launch Roblox links from a browser is configured by the installer. If needed, you can also register it with `PieStrap.exe --register`.
4. Click **Play** in PieStrap or launch an experience from the Roblox website. Use the arrow beside **Play** to open Studio or its official download page. The client may need to download its packages the first time.
5. Change settings and FastFlags in the app. Changes are saved locally.

To remove PieStrap's protocol registration, run `PieStrap.exe --unregister`. This restores the previous link handler. Starting the app without arguments opens its main window.

## Requirements

- Windows 10 (build 19041) or later, x64
- Internet access to download Roblox client packages and use online features such as experience information
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build the project

The default `PieStrap.exe` build includes the .NET runtime. The framework-dependent build requires the .NET 10 Desktop Runtime on the target machine.

## Build and test

Open PowerShell in this directory (the repository root):

```powershell
# Single-file app with .NET included, plus the setup wizard
./build.ps1

# Smaller app; .NET 10 Desktop Runtime must be installed on the target machine
./build.ps1 -FrameworkDependent

# Source archive without build output folders
./build.ps1 -SourceZip

# Tests
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

The default build requires the .NET 10 SDK and downloads WiX Toolset 5.0.2 to a temporary tools folder. Internet access is therefore needed the first time the installer is packaged. `-FrameworkDependent` creates only the app; it does not create the setup wizard.

| Output | Description |
| --- | --- |
| `publish/PieStrap.exe` | Single-file app with the .NET runtime included |
| `dist/PieStrap-Setup.exe` | Windows setup wizard containing the app |
| `dist/SHA256SUMS.txt` | SHA-256 checksum for the setup file |
| `publish-fd/PieStrap.exe` | Smaller app created with `-FrameworkDependent` |
| `dist/PieStrap-src-<version>.zip` | Source archive created with `-SourceZip` |

The `<Version>` field in `src/PieStrap/PieStrap.csproj` is the single source of the app version. If `publish/PieStrap.exe` is running during a build, the new app is written to a folder such as `publish-next`.

The GitHub Actions workflow runs tests on pushes to `main`, pull requests, and manual runs. On Windows, it builds the app and setup wizard and publishes them with the setup checksum in an artifact named `PieStrap`.

## Privacy and security

- On startup, PieStrap requests public release metadata from GitHub to check for app updates; no account details are included in the request.
- Client packages are checked against the MD5 values in the Roblox manifest. ZIP paths are validated to prevent extraction outside the target folder.
- If the WebView2 installer needs to run, its Windows Authenticode signature is checked and must be from Microsoft.
- "Add account" opens an in-app Roblox sign-in window. PieStrap reads the public username to identify the signed-in account; WebView2 keeps that account's browser session in a separate profile under `%LocalAppData%\PieStrap\Accounts` until you remove the account. PieStrap does not extract passwords or cookie values.
- If you enable custom mods, PieStrap replaces selected files in the local Roblox version's `content` folder. It backs up original files and the Mods page can restore them. Mod files are provided by the user; inspect them before enabling a pack.
- Client packages are downloaded from Roblox infrastructure. When experience names and icons are enabled, only the public place ID is sent to Roblox API endpoints; no session cookie or account information is sent.
- Server location lookup is off by default. If enabled, ipinfo.io is used to estimate location from the IP address.
- Diagnostic ZIPs are saved under `Documents\PieStrap Reports`; the app log masks the Windows username. The latest Roblox log is included only if you select its checkbox and may contain a user ID or server IP address.
- Per-game playtime and session history are stored locally. Break reminders require notifications to be enabled and are off by default.
- Track details and available album art from the selected music app are read from the local Windows media session and displayed locally by PieStrap.
- The FPS/ping display is off by default. FPS is read from Windows ETW frame events through the bundled PresentMon; no screenshots are taken.
- FastFlags are restricted to Roblox's allowlist. Since Roblox may change the list, compare `FastFlagService.AllowedFlags` with the current list periodically.

## Data locations

App data is stored under the current Windows user's `%LOCALAPPDATA%\PieStrap` folder. Roblox versions are in `Versions`, logs in `logs`, experience/icon cache in `cache`, custom content packs in `Mods`, and downloaded PieStrap installers in `updates`. Settings, per-game playtime, session history, and FastFlag profiles are stored locally as JSON. WebView2 account profiles are stored separately in `Accounts`. Existing FStrap data is moved there automatically the first time PieStrap starts.

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md) for development setup and pull request guidelines. Report security issues privately as described in [SECURITY.md](SECURITY.md); do not post vulnerability details in public issues.

## Project structure

```text
src/PieStrap/        WPF desktop app and services
installer/         WiX package and WPF setup wizard
tests/             Automated tests
assets/            App and installer assets
.github/workflows/ CI build and artifact workflow
build.ps1          Local build and packaging script
CONTRIBUTING.md    Contribution and pull request guidelines
SECURITY.md        Private vulnerability reporting policy
CHANGELOG.md       User-facing release history
```

## License and trademarks

PieStrap is licensed under the GNU General Public License v3.0 only (GPL-3.0-only); see [`LICENSE`](LICENSE) for the full terms. The bundled PresentMon component retains its separate MIT license and Intel copyright notice in `src/PieStrap/Assets/PresentMon/LICENSE.txt`. Roblox and its logos are trademarks of their respective owners. PieStrap is an independent project.

---

# PieStrap (Türkçe)

**PieStrap**, Roblox'un resmi Windows istemcisini indirip doğrulayan ve başlatan bağımsız bir masaüstü başlatıcısıdır. Kurulum, FastFlag ayarları, son oynanan oyunlar, oturum araçları ve isteğe bağlı istemci içerik modlarını tek bir WPF uygulamasında toplar.

> PieStrap, Roblox Corporation tarafından geliştirilmez, yayımlanmaz veya desteklenmez. Modları açtığınızda seçili yerel Roblox içerik dosyalarını değiştirir ve geri yüklemek için yedekler. Roblox işlemine kod enjekte etmez veya belleğini değiştirmez.

## Özellikler

- Güncel Roblox sürümünü bulur; gerekli paketleri indirir, manifestteki MD5 değerleriyle doğrular ve yerel sürüm klasörüne açar.
- Açılışta GitHub'da yeni PieStrap sürümü arar. **Güncelle ve Kur** setup dosyasını indirip aynı sürümdeki SHA-256 özetiyle doğrular ve kurulum sihirbazını başlatır; **Sürüm Notları** sürüm sayfasını açar.
- `roblox-player:` ve `roblox:` bağlantılarını PieStrap ile açılacak şekilde kaydedebilir. Önceki bağlantı işleyicisi yedeklenir ve PieStrap kaydı kaldırıldığında geri yüklenir.
- İsteğe bağlı olarak Roblox'un tek örnek kilidini (mutex) tutarak birden fazla istemcinin açılmasını sağlar. Roblox bunu resmi olarak desteklemez; risk kullanıcıya aittir.
- İsteğe bağlı özel ölüm sesi, imleç, yazı tipi ve `Mods/<PaketAdı>/content/` altındaki içerik paketlerini yönetir. Orijinal istemci içerik dosyaları yedeklenir ve Modlar sayfasından geri yüklenebilir.
- Kaydedilmiş Roblox hesaplarını uygulama içindeki ayrı tarayıcı profillerinde açar. Hesap adları yalnızca kaydetme seçeneği açıldığında saklanır.
- Desteklenen FastFlag'leri ayar kartları veya gelişmiş düzenleyici üzerinden yönetir. Profiller, arama, JSON içe/dışa aktarma ve otomatik kaydetme sunar.
- Roblox günlüklerinden son oynanan oyunları listeler; oyuna katılma, favorileri sabitleme ve masaüstü kısayolu oluşturma seçenekleri sunar.
- İndirme ilerlemesini, kurulu sürümü, canlı oyun durumunu ve yerel oturum özetini gösterir. Oyun süresi sayfası bu haftaki ve tüm zamanlardaki süreleri oyunlara göre ayırır; veriler bilgisayarda kalır.
- Son yedi günün oynama süresini grafikle gösterir; etkinlik takibi ve FPS örneği varsa günlük ortalama FPS'i de sunar.
- Etkinlik takibi ve FPS katmanı açıksa, örnek bulunan favori oyunlarda ortalama FPS'i gösterir. Örnek yoksa FPS satırı görünmez.
- Roblox oturumu sırasında isteğe bağlı mola hatırlatıcısı sunar; 1, 1,5, 2 veya 3 saat aralığı seçilebilir.
- Üst çubukta kullanılan fiziksel RAM miktarını ve boş belleği gösterir; boş bellek azaldıkça gösterge rengini değiştirir.
- Spotify, Apple Music, SoundCloud veya YouTube Music'i Windows medya oturumları üzerinden takip eder. Uygulama simgeleri ve animasyonlu seçim kutusundan kaynak seçilebilir; seçilen uygulama için albüm kapaklı bildirim ve oynatma kontrolleri olan isteğe bağlı ekran katmanı sunar.
- Roblox'un durumuna göre değişen PieStrap bildirim alanı menüsü sunar. Oyun açıkken deneyim adını ve canlı oturum süresini, kapalıyken toplam oynama süresini gösterir; FastFlag ve bellek özetleri de menüde yer alır. Dışarı tıklayınca veya Esc'ye basınca kapanır.
- Etkinlik takibi ve sunucu konumu sorgusu açıksa, konum bilgisi elde edildiğinde bildirim alanı menüsünde Roblox sunucusunun ülkesini gösterir.
- PieStrap masaüstünden açıldığında logonun sola kayıp uygulama adını gösterdiği kısa bir açılış animasyonu oynatır.
- Sayfalar arasında geçiş animasyonları, yenilenmiş marka görünümü ve düzeltilmiş İngilizce çeviriler içerir.
- Discord Rich Presence önizlemesi ve FPS/ping göstergesi, sunucu konumu, oyun adı ve simgesi gibi isteğe bağlı entegrasyonlar içerir. Bazı özellikler varsayılan olarak kapalıdır.
- **Oyna** düğmesinin yanındaki menüden Roblox Studio'yu açabilir veya resmi indirme sayfasına gidebilirsiniz. Kurulum sihirbazındaki isteğe bağlı Studio seçeneği, kurulumdan sonra resmi indirme sayfasını açar.
- PieStrap sürümü, Windows bilgisi ve son uygulama günlüğünü içeren tanılama ZIP'i oluşturur. Son Roblox günlüğünü ekleyip eklememeyi seçebilirsiniz.

## Kurulum ve kullanım

1. [PieStrap-Setup.exe](https://github.com/pielus0/PieStrap/releases/latest/download/PieStrap-Setup.exe) dosyasını indirip çalıştırın.
2. İndirmenin bozulmadığını kontrol etmek için aynı [sürüm sayfasındaki](https://github.com/pielus0/PieStrap/releases/latest) `SHA256SUMS.txt` dosyasını indirin ve içindeki hash değerini `Get-FileHash .\PieStrap-Setup.exe -Algorithm SHA256` komutunun sonucuyla karşılaştırın. İki dosya aynı sürümden geldiği için bu kontrol yayıncı kimliğini bağımsız olarak doğrulamaz.
3. Kurulumdan sonra PieStrap'i açın. Roblox bağlantılarını tarayıcıdan başlatmak için gereken protokol kaydını kurulum sihirbazı yapılandırır. Gerekirse `PieStrap.exe --register` komutuyla da kayıt yapabilirsiniz.
4. PieStrap'teki **Oyna** düğmesini kullanın veya Roblox web sitesinden bir oyun başlatın. **Oyna** yanındaki ok Studio'yu veya resmi indirme sayfasını açar. İlk açılışta istemci paketlerinin indirilmesi gerekebilir.
5. Ayarları ve FastFlag'leri uygulamadan değiştirin. Değişiklikler yerel olarak kaydedilir.

PieStrap'in protokol kaydını kaldırmak için `PieStrap.exe --unregister` komutunu çalıştırın. Önceki bağlantı işleyicisi geri yüklenir. Uygulamayı argümansız açmak ana pencereyi gösterir.

## Gereksinimler

- Windows 10 (19041 derlemesi) veya üzeri, x64
- Roblox istemci paketlerini indirmek ve oyun bilgisi gibi çevrimiçi özellikleri kullanmak için internet bağlantısı
- Projeyi derlemek için [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

Varsayılan `PieStrap.exe` derlemesi .NET çalışma zamanını içerir. Framework-dependent derleme hedef bilgisayarda .NET 10 Desktop Runtime bulunmasını gerektirir.

## Derleme ve test

PowerShell'i depo ana klasöründe açın:

```powershell
# .NET dahil tek dosyalı uygulama ve kurulum sihirbazı
./build.ps1

# Daha küçük uygulama; hedef bilgisayarda .NET 10 Desktop Runtime kurulu olmalı
./build.ps1 -FrameworkDependent

# Derleme çıktısı klasörleri olmadan kaynak arşivi
./build.ps1 -SourceZip

# Testler
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

Varsayılan derleme .NET 10 SDK'ya ek olarak WiX Toolset 5.0.2'yi geçici araç klasörüne indirir. Bu nedenle kurulum paketini ilk kez oluştururken internet bağlantısı gerekir. `-FrameworkDependent` yalnızca uygulamayı üretir; kurulum sihirbazını üretmez.

| Çıktı | Açıklama |
| --- | --- |
| `publish/PieStrap.exe` | .NET çalışma zamanı dahil tek dosyalı uygulama |
| `dist/PieStrap-Setup.exe` | Uygulamayı içeren Windows kurulum sihirbazı |
| `dist/SHA256SUMS.txt` | Kurulum dosyasının SHA-256 checksum değeri |
| `publish-fd/PieStrap.exe` | `-FrameworkDependent` ile oluşturulan küçük uygulama |
| `dist/PieStrap-src-<version>.zip` | `-SourceZip` ile oluşturulan kaynak arşivi |

Uygulama sürümünün tek kaynağı `src/PieStrap/PieStrap.csproj` içindeki `<Version>` alanıdır. Derleme sırasında `publish/PieStrap.exe` çalışıyorsa yeni uygulama `publish-next` benzeri bir klasöre yazılır.

GitHub Actions iş akışı `main` dalına push, pull request ve elle çalıştırma durumlarında testleri çalıştırır. Windows üzerinde uygulama ve kurulum sihirbazını derleyip kurulum checksum'ıyla birlikte `PieStrap` adlı artifact olarak yayımlar.

## Gizlilik ve güvenlik

- PieStrap, uygulama güncellemesini denetlemek için açılışta GitHub'dan herkese açık sürüm bilgisini ister; isteğe hesap bilgileri eklenmez.
- İstemci paketleri Roblox manifestindeki MD5 değerleriyle denetlenir. ZIP yolları, hedef klasör dışına çıkarma yapılmasını önlemek için doğrulanır.
- WebView2 kurucusunun çalıştırılması gerekirse Windows Authenticode imzası denetlenir ve imzanın Microsoft'a ait olması beklenir.
- "Hesap ekle" uygulama içinde Roblox giriş penceresi açar. PieStrap, giriş yapılan hesabı tanımak için herkese açık kullanıcı adını okur; WebView2 bu hesabın tarayıcı oturumunu hesap silinene kadar `%LocalAppData%\PieStrap\Accounts` altında ayrı bir profilde saklar. PieStrap şifreleri veya çerez değerlerini dışarı çıkarmaz.
- Özel modları açarsanız seçilen dosyalar yerel Roblox sürümünün `content` klasörüne kopyalanır. Orijinal dosyalar yedeklenir ve Modlar sayfasından geri yüklenebilir. Mod dosyalarını açmadan önce kaynağını kontrol edin.
- İstemci paketleri Roblox altyapısından indirilir. Oyun adı ve simgesi özelliği açıkken yalnızca herkese açık place numarası Roblox API uç noktalarına gönderilir; oturum çerezi veya hesap bilgisi gönderilmez.
- Sunucu konumu sorgusu varsayılan olarak kapalıdır. Etkinleştirilirse IP adresinden yaklaşık konum belirlemek için ipinfo.io kullanılır.
- Tanılama ZIP'leri `Belgeler\PieStrap Reports` klasörüne kaydedilir; uygulama günlüğünde Windows kullanıcı adı maskelenir. Son Roblox günlüğü yalnızca kutucuğu seçerseniz eklenir ve kullanıcı numarası ya da sunucu IP adresi içerebilir.
- Oyun başına süre ve oturum geçmişi yerel olarak saklanır. Mola hatırlatıcısı bildirimlerin açık olmasını gerektirir ve varsayılan olarak kapalıdır.
- Seçilen müzik uygulamasının şarkı bilgisi ve mevcut albüm kapağı yerel Windows medya oturumundan okunur; PieStrap içinde yerel olarak gösterilir.
- FPS/ping göstergesi varsayılan olarak kapalıdır. FPS, paketteki PresentMon aracılığıyla Windows ETW kare olaylarından okunur; ekran görüntüsü alınmaz.
- FastFlag'ler Roblox'un izin listesiyle sınırlandırılır. Roblox listeyi değiştirebileceğinden `FastFlagService.AllowedFlags` değerini güncel listeyle düzenli olarak karşılaştırın.

## Veri konumları

Uygulama verileri geçerli Windows kullanıcısının `%LOCALAPPDATA%\PieStrap` klasöründe tutulur. Roblox sürümleri `Versions`, günlükler `logs`, oyun ve simge önbelleği `cache`, özel içerik paketleri `Mods`, indirilen PieStrap kurucuları `updates` altındadır. Ayarlar, oyun başına süre, oturum geçmişi ve FastFlag profilleri yerel JSON dosyalarında saklanır. WebView2 hesap profilleri ayrı olarak `Accounts` klasöründedir. Eski FStrap verileri PieStrap ilk kez açıldığında otomatik taşınır.

## Katkı ve güvenlik

Geliştirme ortamı ve pull request yönergeleri için [CONTRIBUTING.md](CONTRIBUTING.md) dosyasına bakın. Güvenlik sorunlarını [SECURITY.md](SECURITY.md) içindeki yönergelere göre özel olarak bildirin; güvenlik açığı ayrıntılarını herkese açık issue'larda paylaşmayın.

## Proje yapısı

```text
src/PieStrap/        WPF masaüstü uygulaması ve servisler
installer/         WiX paketi ve WPF kurulum sihirbazı
tests/             Otomatik testler
assets/            Uygulama ve kurulum varlıkları
.github/workflows/ CI derleme ve artifact iş akışı
build.ps1          Yerel derleme ve paketleme betiği
CONTRIBUTING.md    Katkı ve pull request yönergeleri
SECURITY.md        Güvenlik açığı bildirme politikası
CHANGELOG.md       Kullanıcıya dönük sürüm geçmişi
```

## Lisans ve marka

PieStrap, GNU General Public License v3.0 only (GPL-3.0-only) ile lisanslanmıştır; lisansın tam metni için [`LICENSE`](LICENSE) dosyasına bakın. Pakete dahil PresentMon bileşeni, `src/PieStrap/Assets/PresentMon/LICENSE.txt` dosyasındaki ayrı MIT lisansı ve Intel telif bildirimiyle dağıtılır. Roblox ve logoları ilgili sahiplerinin ticari markalarıdır. PieStrap bağımsız bir projedir.



