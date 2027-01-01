# Changelog

All notable user-facing changes to PieStrap are recorded here.

## [0.9.9] - Unreleased

### Changed

- The servers you joined are kept for 14 days. They used to disappear every time PieStrap started.
- Less disk use while Roblox is in the background and while your Discord status is on.

### Fixed

- Lowering Roblox's FPS in the background could fail if Roblox was starting at the same moment.
- The privacy policy now lists the connection test and the Roblox Studio download too.

## [0.9.8] - 2027-01-01

### Added

- A [privacy policy](PRIVACY.md) lists everything PieStrap sends and where. The setup and Settings link to it.
- You can turn off the check for new PieStrap versions in Settings.
- If you agreed to be counted as a user, you can now stop in Settings.

### Changed

- Releases are built by GitHub from the tagged code. You can verify a download as described in the [code signing policy](CODE_SIGNING.md).

## [0.9.7] - 2027-01-01

### Added

- PieStrap can lower Roblox to about 30, 15 or 5 FPS while you are in another window and restore it when you return. It is off by default, on the While away page.
- The Stats page shows your average FPS for the week, the average for each game, and how last week compares.
- A notification sums up your last week when a new one starts. You can turn it off on the Stats page.

### Changed

- The "Get PieStrap" button on your Discord profile opens the website instead of GitHub.

### Fixed

- When Discord answered late, the live game status and Discord status could skip an update.
- The "Get PieStrap" button was missing from your Discord profile while Roblox was closed or downloading.

## [0.9.6] - 2027-01-01

### Added

- Discord status can show the game's own picture, a button that opens the game's page and, if you turn it on, a button to PieStrap.
- Write the two lines of your Discord status yourself, with pieces such as the game, region, FPS and ping.
- Hide single games from Discord in their Game settings, or show nothing while Roblox is closed.
- Round the corners of the PieStrap window as much as you like, and switch its buttons to colored dots on the left. Turn it on under Window on the Appearance page.

### Changed

- The Discord page has a new look. Its card shows what is on your profile while you play.
- Discord's member list shows the game's name instead of "PieStrap".

### Fixed

- The Discord page said "Connected" even when Discord refused the status. It now shows the reason.

## [0.9.5] - 2026-12-31

### Added

- PieStrap asks once whether it may count you as a user. If you agree, it reports at most once a day that it was opened. Only daily and monthly totals are kept and no user information is collected. If you say no, you can join later in Settings.
- Each game has a settings window for its FastFlag profile, account, crosshair, screen colors and Anti-AFK. Open it from Game settings on a favorite or the gear next to a recent game.
- Clips can be trimmed in the player. The part you keep is saved as a new clip without losing quality, and the original stays.
- 45 FPS option for clips.

### Changed

- Favorite cards are simpler. The profile and account lists moved to Game settings, and the card shows what a game does differently.
- The playtime list has game icons and bars, and switches between this week and all time.
- PieStrap checks for free disk space before it downloads Roblox and tells you how much is needed.
- Clip recording puts less load on the graphics card's video encoder: about a third less on the AMD card it was measured on.

### Fixed

- A game with several places could appear twice in the playtime list.

## [0.9.4] - 2026-12-31

### Changed

- PieStrap checks for its own updates every few hours, not only when it opens.
- Error messages say what went wrong when PieStrap knows it, such as no internet, a full disk or a file in use.

### Fixed

- Turning a mod off while Roblox was still using the file could leave the modded file in place, or remove Roblox's own file. PieStrap now keeps the original and puts it back the next time you open Roblox.
- Pressing Play on the website no longer opens a second PieStrap window when PieStrap is minimized or in the tray.
- FPS comparison, the FastFlag profile warning and server history now cover all places of a game, like the other game settings. Setting a game back to the general profile works in every place too.
- With "restart after a crash" on, the "Opening Roblox" screen closes as soon as Roblox appears instead of staying for 30 seconds.
- Closing Roblox from PieStrap right after it opened no longer makes it start again.
- Opening Roblox no longer waits for minutes when Roblox's update server doesn't answer.
- When a server can't be switched because of your region or its ping, the message no longer says it's a blocked server.

### Removed

- The option to allow multiple Roblox clients. Roblox now closes the first window when a second one opens, and its rules don't allow more than one client. Switching accounts still works.

## [0.9.3] - 2026-12-31

### Added

- Crosshair: pick a shape, color and size, and it stays in the middle of the game.
- Screen colors: change brightness, vividness and warmth while you play. Your screen goes back to normal when you leave the game or switch windows.
- Each game can have its own crosshair and screen colors. Neither touches Roblox's files.
- Skies: five ready-made skies, or your own picture. They show in games that don't have their own sky.
- Eight ready-made cursors in any color, and the classic "oof" death sound.
- Mod packs can change the sky too.
- Accent color: 12 colors instead of 4, or any color you pick.
- The setup checks for a newer PieStrap before it installs anything, and can download it for you.

### Changed

- The Mods page has three tabs: crosshair and colors, file mods, and mod packs. "Turn all off" switches off every file mod at once.
- File mods (sky, cursor, death sound, font and mod packs) and Anti-AFK now show a clear warning: Roblox's rules don't allow changing game files or automating gameplay, so they put your account at risk. They are off by default.

### Fixed

- Custom death sounds work again.
- Games with several places, such as a lobby and matches, are listed once. Anti-AFK, account and FastFlag choices for a game now cover all of its places.

## [0.9.2] - 2026-12-30

### Added

- Uninstalling PieStrap asks whether to delete your settings, designs and added accounts too. They are kept unless you choose Delete, and your clips always stay.

### Changed

- Updating from inside PieStrap no longer opens the setup wizard. PieStrap updates itself in the same folder, keeps your design and shortcuts, and opens the new version.

### Fixed

- Uninstalling PieStrap now gives Roblox links on websites back to the app that opened them before.

## [0.9.1] - 2026-12-30

### Added

- Clips can include sound from other apps, such as your friends on Discord. Pick the apps on the Clips page and set how loud they are. Only Roblox is recorded unless you pick something.

## [0.9.0] - 2026-12-30

### Added

- Clips: press a shortcut while you play and the last 15, 30 or 60 seconds are saved as a video with Roblox's sound. Your microphone can be recorded too: pick which one, see its level live, listen to a short test, and set the game and mic volume. Clips are off by default, and nothing is written to disk until you press the shortcut.
- The Clips page plays, shows and deletes your clips. They are normal MP4 files in `Videos\PieStrap`.

### Fixed

- Pictures on favorite game cards showed only their top part. They are centered now.

## [0.8.4] - 2026-12-30

### Added

- FastFlag presets show which one is applied to the active profile. Back to my settings puts the profile back to how it was before you tried a preset.
- Pinned games can have their own account. Opening the game from PieStrap uses that account, and your selected account stays as it is.
- Customize has a Launch button section that works with every design. Change its text, colors, size and corners, put a picture, GIF or video on it, and pick one of six effects.
- Every design has its own PieStrap logo. You can pick any of them for your own designs in Customize.

### Changed

- PieStrap opens faster, and so does Play in the browser. The installed app is now a small program with its files next to it instead of one large file.
- Animated designs use less memory, and they pause while another window fully covers PieStrap.
- While you play, PieStrap reads only the new lines of Roblox's log instead of the whole file every two seconds.
- Old update installers and other leftover PieStrap files are deleted automatically.

### Fixed

- FastFlags imported from other launchers were applied, but the Settings tab on the FastFlags page showed them as off.
- Trying one FastFlag preset after another mixed their values. The page now also says how many FastFlags changed.
- If you use your own design and picked another one in Setup, the button still said Keep mine.

## [0.8.3] - 2026-12-30

### Added

- One new design: Puzzle.
- Share your designs: Share on the Appearance page saves a design and its background as one file. To add one, press Add a design or drag the file onto PieStrap. You see a preview before it's added.
- Back up your settings: Settings can save your FastFlag profiles, favorites, stats, blocked servers, designs and other settings to one file, and restore them later. Accounts and mod files are not included. PieStrap saves your current settings before it restores a backup.

### Changed

- Get Roblox Studio downloads the official installer inside PieStrap and opens it, instead of sending you to a web page. PieStrap checks that Roblox signed it.

### Fixed

- On PCs without WebView2, PieStrap rejected Microsoft's own WebView2 installer because it couldn't read who signed it.
- The memory indicator and the green, yellow and red labels were hard to read in designs with light colors. The window's title bar buttons now follow the design too.
- The text on the launch button and other main buttons could disappear when you pointed at them.

## [0.8.2] - 2026-12-30

### Added

- Find a server: on the Servers page, paste a game link or pick one of your games to see its open servers with their player counts, then join the one you want. Sort by most or fewest players. Servers you have already played on show the ping you had there. Lagging servers are marked and blocked ones are hidden.

- See a server's country before you join. Turn on Show countries in the server finder and PieStrap looks up the servers on screen with your saved account, puts the ones close to you first and shows the ping to expect. It's off by default because it uses a request Roblox doesn't document.

### Changed

- The Servers page is split into three tabs: Find a server, Ping and region, and Blocked servers.
- Joining a server from the server history uses the selected account.
- Game links work without https:// at the start.

### Fixed

- Picking another account right after playing could jump back to the previous one.
- When PieStrap moves you off a server, it no longer prefers servers by the ping Roblox lists. That number is the average of the players already there, so far-away servers could look close.

## [0.8.1] - 2026-12-29

### Added

- Design editor: press Customize on the Appearance page to change a design's colors, corners, borders, spacing, font, menu and background without opening its file. You see every change right away and can undo it. Built-in designs stay as they are; PieStrap makes you a copy.
- You can delete your own designs from the Appearance page. They go to the Recycle Bin.

### Changed

- Sliders match your design.

### Fixed

- The launch button on Home could show and open a different account from the one selected on the Accounts page. Launching Roblox or a game from Home now uses the selected account. If you switch accounts inside Roblox, the selection follows.

## [0.8.0] - 2026-12-29

### Added

- Anti-AFK: keeps you in the game when you take a break. Every 15 minutes without input it turns the camera slightly and back, then returns to the window you were using. It waits while you are typing or in another full-screen app, stops after 1, 2 or 4 hours, and can be turned off per game. It is off by default; Roblox's rules don't mention it directly and some games forbid it, so use it at your own risk.
- Auto mute: Roblox goes silent when you switch to another window and its sound comes back when you return. Your music and other apps aren't affected. It is off by default. You'll find it with Anti-AFK on the new While away page.
- If you save accounts, the launch button on Home shows which account Roblox will open with.

### Changed

- Questions and error messages open in a window that matches your design instead of the old Windows box. Buttons say what they do, in the language you chose for PieStrap.

## [0.7.2] - 2026-12-29

### Fixed

- If you had chosen an install folder that also holds the official Roblox or another program's `Versions` folder, PieStrap could delete those files, including Roblox Studio, when it cleaned up old versions or repaired Roblox. It now removes only the versions it installed itself. The default install folder was never affected.
- If that folder already has the same Roblox version from another program, PieStrap installs its copy next to it instead of replacing it.

## [0.7.1] - 2026-12-29

### Changed

- Downloading, installing and opening Roblox has a new progress card in your design's colors. It shows a smooth bar, how much is downloaded and about how long is left, instead of file names.
- The menu next to the launch button has a new look and lists the last three games you played, so you can jump back in. It shows Roblox Studio options based on whether Studio is installed.
- Saved accounts are cards with the avatar, the name and a Select button, instead of a drop-down list. Play opens the Roblox app signed in to that account instead of the website. Removing an account asks first.
- After you play with a saved account, the launch button on Home opens that account too.
- Spotify, Apple Music, SoundCloud and YouTube Music show their real logos. The logo also appears on the music overlay and the song notification.
- The small window that opens when you press Play on the Roblox website uses the same card and your design's background.

### Fixed

- Blocked servers on the Servers page had no country flags.
- PieStrap could freeze for a moment while Roblox files were being unpacked.

## [0.7.0] - 2026-12-29

### Added

- Designs: pick Classic, Soft, Terminal, Dock, Glass, Karasu, Torii, Sakura or New Year from a gallery on the new Appearance page. Karasu (crows and a red moon), Torii (a gate in the sea at sunset), Sakura (a pagoda at night), New Year (fireworks over a snowy village) and Glass (rain on a window) have moving backgrounds drawn for PieStrap.
- Your own background: choose a picture, GIF or video. Videos play without sound. Backgrounds pause while a game is open or the window is hidden, so they don't cost you FPS. You can turn on an option to keep them moving during games.
- Make your own design: copy one and edit its file to change corners, borders, spacing, font, colors, background, and where the menu sits (left, right, top or bottom, with or without labels). PieStrap updates as soon as you save and tells you which line has a mistake. Theme files contain only values, never code.
- On December 31 the launch button counts down to the new year. If the New Year design is on at midnight, the sky fills with fireworks.
- New setup: try PieStrap before you install it. Pick a design, click around in a live preview, and PieStrap opens with the design and language you chose. Updating keeps the design you already use.
- Updating PieStrap has its own screen in your design's colors: the logo, spinning dots, then a download bar. You can cancel it.
- Search: press Ctrl+F and type a setting's name to jump straight to it.

### Changed

- Every menu has been reorganized into four groups: Play, Roblox, In game and PieStrap. Servers, Accounts, Overlay, Music, Stats and Appearance now have their own pages, and Connection opens inside the main window.
- The preferred server region moved from Home to Servers, next to the ping comparison and your blocked servers.
- The bar at the bottom appears only when there is something to tell you.

### Fixed

- Some texts stayed in Turkish when PieStrap was set to English, such as the protocol routing status, FastFlags table headers, music overlay buttons and launch errors. Dates and day names now follow PieStrap's language too.
- The diagnostic report is now always in English, so anyone can read it in a bug report.

## [0.6.0] - 2026-12-29

### Added

- Ping comparison: see which countries give you the lowest ping, measured on the servers you join, and prefer the closest region with one click.
- A notification when a server's ping is far above your usual. Click it to switch servers; PieStrap never switches for this on its own.
- Connection window: each tool now has its own box with its options and a Start button. Cloudflare WARP, SplitWire-Turkey and Zapret (for advanced users) join GoodbyeDPI, which gets two more presets for Turkey.

### Changed

- When switching servers, familiar servers in your lowest-ping country are tried first.
- The status at the top now just says whether Roblox is up to date. Hover over it to see the version.

### Fixed

- The overlay showed no ping on most Roblox servers because they don't answer ping requests. It now measures along the route and marks approximate values with ~.
- Country names appeared in their own language ("Deutschland") when PieStrap was set to Turkish.
- The game, Connection and account windows had a white title bar. They now follow your theme.

## [0.5.1] - 2026-12-28

### Added

- Profile comparison: see which FastFlag profile gives the most FPS in each game, measured live while you play, and switch to it with one click.
- If you enter a game from the Roblox home page, PieStrap can't know the game in advance and its own profile isn't applied. PieStrap now tells you and offers to rejoin with it.

### Changed

- The setup file is about 57 MB instead of 175 MB. The installed app is unchanged in size.

### Fixed

- When you moved between games without closing Roblox, FPS from the earlier game was counted toward the last one.
- Restarting Roblox within a few seconds was recorded as one session.
- With crash restart on, switching servers or rejoining within 30 seconds of a launch could fail with a launch error.

## [0.5.0] - 2026-12-28

### Added

- Connection window: test access to Roblox, start or stop an existing GoodbyeDPI service, and optionally download, install, or remove the official GoodbyeDPI release.
- The music overlay's play button uses the color of the selected music platform.

### Changed

- Much lower memory use: single-file compression and concurrent garbage collection are disabled.
- The Roblox log is only reread when it changes.

## [0.4.1] - 2026-12-28

### Added

- Preferred server region (Europe, Asia, or Americas) next to the launch profile on the home page.

### Changed

- When leaving a blocked server, familiar or lower-ping servers are preferred over random ones.
- Faster server detection and switching.
- Redesigned About page with version and project links.

### Fixed

- The country of a second server sharing the same IP address was never looked up.

## [0.4.0] - 2026-12-28

### Added

- Server history for favorite games, with rejoin, country flags, and player counts.
- Server blocklist with automatic switching and a "Switching server" notification.

### Changed

- Redesigned settings page and FastFlag editor.
- More complete English translations, including the "Default" profile name and flag tags.
- Server history is cleared at startup; blocked servers are kept.
- Built-in per-game FastFlag profiles were removed if unmodified.

### Fixed

- Favorite game names and icons stayed outdated after game updates.

## [0.3.1] - 2026-12-26

### Fixed

- Sign-in data from an unfinished "Add account" attempt is now removed when the window closes, and leftovers are cleared at startup.
- README: corrected the FPS description and build folder, and documented the multiple-instance option.

## [0.3.0] - 2026-12-18

### Added

- Per-game weekly and lifetime playtime summaries, plus an optional break reminder.
- Average FPS on favorite game cards when activity and FPS samples are available.
- Roblox Studio launch and official download shortcuts, with an optional setup choice to open its download page.
- A Discord Rich Presence preview and server country in the notification-area menu when location lookup is enabled.
- One-click diagnostic ZIP exports with optional Roblox logs.
- Separate in-app Roblox account sessions and a startup check for new PieStrap releases.

### Updated

- Renamed the remaining application and setup namespaces to PieStrap while preserving existing user-data and registry migration behavior.
- Refreshed the setup wizard and updated the bilingual README for the current features.

## [0.2.0] - 2026-12-16

### Added

- Selectable music tracking for Spotify, Apple Music, SoundCloud, and YouTube Music, with app icons, animated source selection, album-art notifications, and optional playback controls.
- A live notification-area menu with Roblox state, experience name, session or total play time, FastFlag count, and memory usage. It supports opening PieStrap, closing Roblox, outside-click dismissal, and Escape.
- A branded startup animation that moves the PieStrap logo aside to reveal the app name.
- Physical RAM usage and available-memory status in the app header, with color changes as available memory gets low.
- Animated page transitions, refreshed PieStrap branding, and corrected English UI translations.
- Copyright metadata for the application and setup executable.
- Updated project, solution, installer, and asset names to PieStrap while retaining migration support for existing FStrap user data.

### Updated

- Refreshed the bilingual README and release download links for the `pielus0/PieStrap` repository.
- Improved the setup package and included a SHA-256 checksum for release verification.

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

## [0.3.0] - 2026-12-18

### Eklendi

- Oyun başına haftalık ve toplam oynama süresi özeti ile isteğe bağlı mola hatırlatıcısı.
- Etkinlik takibi ve FPS örneği varsa favori oyun kartlarında ortalama FPS.
- Roblox Studio'yu açma ve resmi indirme sayfasına gitme seçenekleri; kurulumda indirme sayfasını açan isteğe bağlı seçim.
- Discord Rich Presence önizlemesi ve konum sorgusu açıksa bildirim alanı menüsünde sunucu ülkesi.
- Roblox günlüğünü isteğe bağlı ekleyebilen tek tık tanılama ZIP'i.
- Uygulama içinde ayrı Roblox hesap oturumları ve açılışta PieStrap güncelleme denetimi.

### Güncellendi

- Eski kullanıcı verisi ve kayıt defteri taşıma davranışları korunarak uygulama ve kurulum ad alanları PieStrap olarak tamamlandı.
- Kurulum sihirbazı yenilendi ve iki dilli README güncel özelliklere göre düzenlendi.

## [0.2.0] - 2026-12-16

### Eklendi

- Spotify, Apple Music, SoundCloud ve YouTube Music için uygulama simgeleri ve animasyonlu kaynak seçimi; albüm kapaklı bildirimler ve isteğe bağlı oynatma kontrolleri.
- Roblox durumunu, oyun adını, oturum veya toplam oynama süresini, FastFlag sayısını ve bellek kullanımını gösteren canlı bildirim alanı menüsü. PieStrap'i açabilir, Roblox'u kapatabilir; dışarı tıklayınca veya Esc'ye basınca menüyü kapatabilirsiniz.
- PieStrap logosunun sola kayarak uygulama adını gösterdiği markalı açılış animasyonu.
- Uygulama üst çubuğunda fiziksel RAM ve kullanılabilir bellek göstergesi; boş bellek azaldıkça renk değişimi.
- Sayfa geçiş animasyonları, yenilenmiş PieStrap görünümü ve düzeltilmiş İngilizce arayüz çevirileri.
- Uygulama ve kurulum dosyası için telif hakkı metadata'sı.
- Proje, çözüm, kurulum ve varlık adları PieStrap olarak güncellendi; eski FStrap kullanıcı verileri için taşıma desteği korundu.

### Güncellendi

- İki dilli README ve `pielus0/PieStrap` deposuna ait indirme bağlantıları yenilendi.
- Kurulum paketi iyileştirildi ve sürüm dosyası doğrulaması için SHA-256 özeti eklendi.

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
