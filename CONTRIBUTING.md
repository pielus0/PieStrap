# Contributing to PieStrap

Thanks for your interest in improving PieStrap. Bug reports, focused fixes, and practical feature suggestions are welcome.

## Before you start

- Search existing issues and pull requests before opening a new one.
- Use the issue forms for bug reports and feature requests. Include the app and Windows versions, steps to reproduce, and expected and actual behavior for bugs.
- For larger changes, open an issue first to discuss the approach.
- Do not include account cookies, passwords, or other secrets in issues, logs, screenshots, or pull requests.

## Development setup

- Windows 10 (build 19041) or later, x64
- .NET 10 SDK
- Internet access for restoring packages and building the installer

Build the app and installer from the repository root:

```powershell
./build.ps1
```

Run the automated tests:

```powershell
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

The default build uses WiX Toolset 5.0.2 and downloads it to a temporary tools folder when needed. See the README for framework-dependent and source archive build options.

## Pull requests

- Keep each pull request focused and explain the user-facing reason for the change.
- Describe behavior changes and list the checks you ran. If a check could not be run, say so.
- Update the README or other documentation when behavior or setup instructions change.
- Do not commit build output, generated installers, credentials, or unrelated formatting changes.
- Keep changes consistent with the existing C# and WPF patterns in the codebase.

The GitHub Actions workflow runs the automated tests and builds the app and installer on Windows for pushes to `main`, pull requests, and manual runs.

## Katkıda bulunma

PieStrap'i geliştirmekle ilgilendiğiniz için teşekkürler. Hata bildirimleri, kapsamı net düzeltmeler ve kullanışlı özellik önerileri memnuniyetle karşılanır.

### Başlamadan önce

- Yeni bir sorun veya pull request açmadan önce mevcut olanları arayın.
- Hata ve özellik formlarını kullanın. Hatalar için uygulama ve Windows sürümünü, yeniden oluşturma adımlarını, beklenen ve gerçekleşen davranışı ekleyin.
- Büyük değişikliklerde önce bir issue açıp yaklaşımı konuşun.
- Issue, günlük, ekran görüntüsü veya pull request içinde hesap çerezi, parola ya da başka gizli bilgi paylaşmayın.

### Geliştirme ortamı

- Windows 10 (19041 derlemesi) veya üzeri, x64
- .NET 10 SDK
- Paketleri geri yüklemek ve kurulum paketini oluşturmak için internet erişimi

Depo kök dizininde uygulamayı ve kurulum dosyasını derleyin:

```powershell
./build.ps1
```

Otomatik testleri çalıştırın:

```powershell
dotnet test ./tests/PieStrap.Tests/PieStrap.Tests.csproj
```

Varsayılan derleme WiX Toolset 5.0.2 kullanır; gerektiğinde geçici bir araç klasörüne indirir. Framework-dependent ve kaynak arşivi seçenekleri için README'ye bakın.

### Pull request'ler

- Her pull request'i tek bir amaca odaklayın ve değişikliğin kullanıcıya neden fayda sağladığını açıklayın.
- Davranış değişikliklerini ve çalıştırdığınız kontrolleri belirtin. Bir kontrolü çalıştıramadıysanız bunu yazın.
- Davranış veya kurulum talimatları değiştiğinde README'yi ya da ilgili belgeleri güncelleyin.
- Derleme çıktılarını, oluşturulmuş kurulum dosyalarını, kimlik bilgilerini veya ilgisiz biçimlendirme değişikliklerini eklemeyin.
- Kod değişikliklerini projedeki mevcut C# ve WPF düzeniyle uyumlu tutun.

GitHub Actions iş akışı `main` dalına gönderimlerde, pull request'lerde ve elle başlatıldığında Windows üzerinde otomatik testleri çalıştırıp uygulama ve kurulum dosyasını derler.
