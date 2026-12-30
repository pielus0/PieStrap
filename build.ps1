# PieStrap.exe ve PieStrap-Setup.exe üretir.
# Gereksinimler: .NET 10 SDK. Kurulum arayüzü WPF, kurulum paketi WiX MSI kullanır.
#
#   ./build.ps1                      tek dosya, .NET dahil (sıkıştırılmış). Ek kurulum gerekmez.
#   ./build.ps1 -FrameworkDependent  çok daha küçük exe; kullanıcıda .NET 10 Desktop Runtime gerekir.
#   ./build.ps1 -SourceZip           yalnızca kaynak dosyaları içeren temiz zip üretir (bin/obj/dist hariç).
param([switch]$FrameworkDependent, [switch]$SourceZip)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$csproj = "$root\src\PieStrap\PieStrap.csproj"

# Sürüm tek yerden (csproj) okunur; kurulum sihirbazına da aktarılır.
[xml]$proj = Get-Content $csproj
$version = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { $version = "0.5.0" }
Write-Host "==> Sürüm: $version"

if ($SourceZip) {
    $distDir = "$root\dist"
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
    $zipPath = "$distDir\PieStrap-src-$version.zip"
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

    $excludedDirs = @("bin", "obj", "publish", "publish-fd", "publish-next", "dist", ".vs", ".git")
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem

    $rootFull = [System.IO.Path]::GetFullPath($root).TrimEnd('\', '/')
    $archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem -LiteralPath $rootFull -Recurse -Force -File | ForEach-Object {
            $rel = $_.FullName.Substring($rootFull.Length).TrimStart('\', '/')
            $segments = $rel -split '[\\/]'
            $skip = $false
            foreach ($seg in $segments[0..($segments.Length - 2)]) {
                if ($excludedDirs -contains $seg -or $seg -like "publish-next-*") { $skip = $true; break }
            }
            if (-not $skip) {
                $entryName = ($segments -join '/')
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, $_.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
    }
    finally {
        $archive.Dispose()
    }

    $kb = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1KB, 1)
    Write-Host "Hazır: $zipPath ($kb KB)"
    exit 0
}

if ($FrameworkDependent) {
    Write-Host "==> PieStrap.exe derleniyor (.NET çalışma zamanı GEREKİR, küçük boyut)..."
    dotnet publish $csproj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -o "$root\publish-fd"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız oldu." }
    $stalePdb = "$root\publish-fd\PieStrap.pdb"
    if (Test-Path $stalePdb) { Remove-Item -LiteralPath $stalePdb -Force }
    $legacyExePath = "$root\publish-fd\FStrap.exe"
    if (Test-Path -LiteralPath $legacyExePath) { Remove-Item -LiteralPath $legacyExePath -Force -ErrorAction SilentlyContinue }
    Write-Host ""
    Write-Host "Hazır: $root\publish-fd\PieStrap.exe (kurulum sihirbazı bu modda üretilmez)"
    exit 0
}

Write-Host "==> PieStrap.exe derleniyor (tek dosya, .NET dahil, sıkıştırılmış)..."
$publishFolderName = "publish"
$publishExePath = [System.IO.Path]::GetFullPath((Join-Path $root "$publishFolderName\PieStrap.exe"))
$legacyPublishExePath = [System.IO.Path]::GetFullPath((Join-Path $root "$publishFolderName\FStrap.exe"))
$runningAppPaths = @(Get-Process -Name @("PieStrap", "FStrap") -ErrorAction SilentlyContinue | ForEach-Object {
    try { [System.IO.Path]::GetFullPath($_.Path) } catch { $null }
} | Where-Object { $_ })
$publishLocked = ($runningAppPaths -contains $publishExePath) -or ($runningAppPaths -contains $legacyPublishExePath)
if (-not $publishLocked -and (Test-Path -LiteralPath $publishExePath)) {
    $probe = $null
    try {
        $probe = [System.IO.File]::Open($publishExePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    }
    catch { $publishLocked = $true }
    finally { if ($probe) { $probe.Dispose() } }
}

if ($publishLocked) {
    $suffix = 1
    while ($true) {
        $publishFolderName = if ($suffix -eq 1) { "publish-next" } else { "publish-next-$suffix" }
        $publishExePath = [System.IO.Path]::GetFullPath((Join-Path $root "$publishFolderName\PieStrap.exe"))
        $legacyCandidatePath = [System.IO.Path]::GetFullPath((Join-Path $root "$publishFolderName\FStrap.exe"))
        $candidateLocked = ($runningAppPaths -contains $publishExePath) -or ($runningAppPaths -contains $legacyCandidatePath)
        if (-not $candidateLocked -and (Test-Path -LiteralPath $publishExePath)) {
            $probe = $null
            try {
                $probe = [System.IO.File]::Open($publishExePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
            }
            catch { $candidateLocked = $true }
            finally { if ($probe) { $probe.Dispose() } }
        }
        if (-not $candidateLocked) { break }
        $suffix++
    }
    Write-Warning "publish klasöründeki uygulama kullanımda; yeni sürüm $publishFolderName klasörüne üretilecek. Çalışan uygulama açık kalacak."
}

$publishOutput = Join-Path $root $publishFolderName
dotnet publish $csproj `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=false `
    -o $publishOutput
if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız oldu." }
$stalePdb = Join-Path $publishOutput "PieStrap.pdb"
if (Test-Path $stalePdb) { Remove-Item -LiteralPath $stalePdb -Force }
$staleLegacyPdb = Join-Path $publishOutput "FStrap.pdb"
if (Test-Path $staleLegacyPdb) { Remove-Item -LiteralPath $staleLegacyPdb -Force }

$legacyExePath = Join-Path $publishOutput "FStrap.exe"
if ((Test-Path -LiteralPath $legacyExePath) -and $runningAppPaths -notcontains [System.IO.Path]::GetFullPath($legacyExePath)) {
    Remove-Item -LiteralPath $legacyExePath -Force -ErrorAction SilentlyContinue
}

$size = [math]::Round((Get-Item (Join-Path $publishOutput "PieStrap.exe")).Length / 1MB, 1)
Write-Host "    PieStrap.exe: $size MB"

# Kurulan kopya klasör halindedir: tek büyük exe'yi Windows her açılışta baştan tarar ve açılış yaklaşık bir saniye gecikir.
Write-Host "==> Kurulacak dosyalar hazırlanıyor..."
$appDir = Join-Path $root "dist\app"
Remove-Item -LiteralPath $appDir -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $appDir
if ($LASTEXITCODE -ne 0) { throw "Kurulacak dosyalar hazırlanamadı." }
Get-ChildItem -LiteralPath $appDir -Recurse -File -Include "*.pdb", "Microsoft.Web.WebView2.*.xml" | Remove-Item -Force

$wixToolDir = Join-Path $env:TEMP "fstrap-wix5"
$wixExe = Join-Path $wixToolDir "wix.exe"
if (-not (Test-Path -LiteralPath $wixExe)) {
    Write-Host "==> WiX Toolset 5.0.2 indiriliyor..."
    dotnet tool install --tool-path $wixToolDir wix --version 5.0.2
    if ($LASTEXITCODE -ne 0) { throw "WiX Toolset indirilemedi." }
}

Write-Host "==> WiX MSI hazırlanıyor..."
$msiPath = Join-Path $root "dist\PieStrap-Product.msi"
$wxsPath = Join-Path $root "installer\PieStrap.Product.wxs"
& $wixExe build -arch x64 -d "AppVersion=$version" -d "AppDir=$appDir" -o $msiPath $wxsPath
if ($LASTEXITCODE -ne 0) { throw "WiX MSI derlemesi başarısız oldu." }

Write-Host "==> WPF kurulum arayüzü hazırlanıyor..."
$setupPublish = Join-Path $root "dist\setup-ui"
$setupProject = Join-Path $root "installer\PieStrap.Setup\PieStrap.Setup.csproj"
dotnet publish $setupProject -c Release -p:PayloadMsiPath=$msiPath -p:Version=$version -o $setupPublish
if ($LASTEXITCODE -ne 0) { throw "WPF kurulum arayüzü derlemesi başarısız oldu." }

$setupExe = Join-Path $setupPublish "PieStrap-Setup.exe"
if (-not (Test-Path -LiteralPath $setupExe)) { throw "Kurulum arayüzü EXE dosyası oluşturulamadı." }
$setupOutput = Join-Path $root "dist\PieStrap-Setup.exe"
Copy-Item -LiteralPath $setupExe -Destination $setupOutput -Force
$setupHash = (Get-FileHash -LiteralPath $setupOutput -Algorithm SHA256).Hash.ToLowerInvariant()
$checksumPath = Join-Path $root "dist\SHA256SUMS.txt"
$appHash = (Get-FileHash -LiteralPath (Join-Path $publishOutput "PieStrap.exe") -Algorithm SHA256).Hash.ToLowerInvariant()
"$setupHash  PieStrap-Setup.exe", "$appHash  PieStrap.exe" | Set-Content -LiteralPath $checksumPath -Encoding ascii

# MSI and WPF publish output are embedded in the final setup EXE; don't keep duplicate ~150 MB artifacts.
Remove-Item -LiteralPath $msiPath, (Join-Path $root "dist\PieStrap-Product.wixpdb"), $setupPublish, $appDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root "dist\FStrap-Setup.exe"), (Join-Path $root "dist\FStrap-Product.msi"), (Join-Path $root "dist\FStrap-Product.wixpdb") -Force -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "Hazır:"
Write-Host "  $(Join-Path $publishOutput 'PieStrap.exe')"
Write-Host "  $setupOutput"
Write-Host "  $checksumPath"

