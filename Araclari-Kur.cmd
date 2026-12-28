@echo off
setlocal
cd /d "%~dp0"
set "CEVIRGEC_CMD=%~f0"
set "CEVIRGEC_TOOLS=%~dp0tools"
set "CEVIRGEC_NOPAUSE=0"
if /i "%~1"=="/NOPAUSE" set "CEVIRGEC_NOPAUSE=1"

where powershell.exe >nul 2>&1
if errorlevel 1 (
    echo HATA: powershell.exe bulunamadi.
    echo Windows PowerShell olmadan arac kurulumu yapilamaz.
    if "%CEVIRGEC_NOPAUSE%"=="0" pause
    exit /b 1
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$c=[IO.File]::ReadAllText($env:CEVIRGEC_CMD,[Text.Encoding]::UTF8); $m='#'+'__CEVIRGEC_PS__'; $i=$c.LastIndexOf($m); if($i -lt 0){Write-Host 'HATA: Betik bolumu bulunamadi.'; exit 2}; & ([scriptblock]::Create($c.Substring($i+$m.Length)))"
set "RC=%ERRORLEVEL%"

if "%CEVIRGEC_NOPAUSE%"=="0" pause
exit /b %RC%

#__CEVIRGEC_PS__
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# TLS 1.2 (ve destekleniyorsa TLS 1.3) etkinlestir
try {
    $proto = [Net.SecurityProtocolType]::Tls12
    try { $proto = $proto -bor [Net.SecurityProtocolType]::Tls13 } catch {}
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor $proto
} catch {
    try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}
}

# Sistem vekil sunucusu (proxy) varsa kimlik bilgilerini kullan
try {
    if ([Net.WebRequest]::DefaultWebProxy) {
        [Net.WebRequest]::DefaultWebProxy.Credentials = [Net.CredentialCache]::DefaultNetworkCredentials
    }
} catch {}

$toolsDir = $env:CEVIRGEC_TOOLS
if ([string]::IsNullOrWhiteSpace($toolsDir)) {
    Write-Host 'HATA: tools klasoru belirlenemedi.'
    exit 1
}
$toolsDir = $toolsDir.TrimEnd('\')

try {
    New-Item -ItemType Directory -Force -Path $toolsDir | Out-Null
    $probeFile = Join-Path $toolsDir ('.write_test_' + [guid]::NewGuid().ToString('N').Substring(0, 6))
    [IO.File]::WriteAllText($probeFile, 'ok')
    Remove-Item -LiteralPath $probeFile -Force -ErrorAction SilentlyContinue
} catch {
    Write-Host "HATA: '$toolsDir' klasorune yazma izni yok."
    Write-Host 'Klasoru Masaustu veya Belgelerim altina tasiyin ya da yonetici olarak calistirin.'
    exit 1
}

$userAgent = 'CevirgecInstaller/1.0'
$tmpRoot = Join-Path $env:TEMP ('cevirgec_setup_' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmpRoot | Out-Null

function Test-ValidExe {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    try {
        return ((Get-Item -LiteralPath $Path).Length -gt 10240)
    } catch {
        return $false
    }
}

function Download-File {
    param(
        [Parameter(Mandatory = $true)][string]$Url,
        [Parameter(Mandatory = $true)][string]$OutFile,
        [int64]$MinBytes = 102400
    )
    if (Test-Path -LiteralPath $OutFile) {
        Remove-Item -LiteralPath $OutFile -Force -ErrorAction SilentlyContinue
    }

    $curlCmd = Get-Command 'curl.exe' -ErrorAction SilentlyContinue
    if ($curlCmd) {
        Write-Host "  Indiriliyor (curl): $Url"
        & $curlCmd.Source -L --fail --retry 3 --retry-delay 2 --connect-timeout 25 -A $userAgent -o $OutFile $Url
        if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $OutFile) -and (Get-Item -LiteralPath $OutFile).Length -ge $MinBytes) {
            return
        }
        Write-Host "  curl basarisiz oldu (kod: $LASTEXITCODE), PowerShell ile tekrar deneniyor..."
        Remove-Item -LiteralPath $OutFile -Force -ErrorAction SilentlyContinue
    }

    Write-Host "  Indiriliyor (PowerShell): $Url"
    Invoke-WebRequest -Uri $Url -OutFile $OutFile -UseBasicParsing -Headers @{ 'User-Agent' = $userAgent } -MaximumRedirection 10 -TimeoutSec 300
    if (-not (Test-Path -LiteralPath $OutFile) -or (Get-Item -LiteralPath $OutFile).Length -lt $MinBytes) {
        throw "Indirilen dosya eksik veya bos: $Url"
    }
}

function Expand-ArchiveAny {
    param(
        [Parameter(Mandatory = $true)][string]$ArchivePath,
        [Parameter(Mandatory = $true)][string]$DestDir
    )
    if (Test-Path -LiteralPath $DestDir) {
        Remove-Item -LiteralPath $DestDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    New-Item -ItemType Directory -Force -Path $DestDir | Out-Null

    $isZip = ($ArchivePath -match '\.zip$')
    if ($isZip) {
        try {
            Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop
            [System.IO.Compression.ZipFile]::ExtractToDirectory($ArchivePath, $DestDir)
            return
        } catch {
            Write-Host '  .NET Zip cikarma basarisiz, alternatif yontem deneniyor...'
        }
    }

    $tarCmd = Get-Command 'tar.exe' -ErrorAction SilentlyContinue
    if ($tarCmd) {
        & $tarCmd.Source -xf $ArchivePath -C $DestDir
        if ($LASTEXITCODE -eq 0) { return }
        Write-Host "  tar.exe cikarma basarisiz (kod: $LASTEXITCODE)."
    }

    if ($isZip) {
        Expand-Archive -LiteralPath $ArchivePath -DestinationPath $DestDir -Force
        return
    }

    throw "Bu arsiv bicimi cikarilamadi: $ArchivePath"
}

function Get-GitHubAssets {
    param(
        [Parameter(Mandatory = $true)][string]$Repo
    )
    $apiUrl = "https://api.github.com/repos/$Repo/releases/latest"
    try {
        $headers = @{
            'User-Agent' = $userAgent
            'Accept'     = 'application/vnd.github+json'
        }
        $release = Invoke-RestMethod -Uri $apiUrl -Headers $headers -UseBasicParsing -TimeoutSec 25
        if ($release -and $release.assets) {
            return @($release.assets | ForEach-Object {
                [pscustomobject]@{
                    name = [string]$_.name
                    browser_download_url = [string]$_.browser_download_url
                }
            })
        }
    } catch {
        Write-Host "  GitHub API yanit vermedi ($($_.Exception.Message)), web sayfasi uzerinden araniyor..."
    }

    # Yedek yontem: API rate-limit (403) veya engellenme durumunda releases/expanded_assets HTML sayfasini oku
    $latestUrl = "https://github.com/$Repo/releases/latest"
    $req = [System.Net.HttpWebRequest]::Create($latestUrl)
    $req.Method = 'HEAD'
    $req.AllowAutoRedirect = $false
    $req.UserAgent = $userAgent
    $req.Timeout = 25000
    $resp = $null
    try {
        $resp = $req.GetResponse()
        $location = [string]$resp.Headers['Location']
    } finally {
        if ($resp) { $resp.Close() }
    }

    if ([string]::IsNullOrWhiteSpace($location) -or $location -notmatch '/releases/tag/([^/?#]+)') {
        throw "$Repo son surum etiketi alinamadi."
    }
    $tag = $Matches[1]
    $expandedUrl = "https://github.com/$Repo/releases/expanded_assets/$tag"
    $html = (Invoke-WebRequest -Uri $expandedUrl -UseBasicParsing -Headers @{ 'User-Agent' = $userAgent } -TimeoutSec 25).Content
    $regex = [regex]('href="(/[^"]+/releases/download/[^"]+)"')
    $found = @()
    $seen = @{}
    foreach ($m in $regex.Matches($html)) {
        $rel = $m.Groups[1].Value
        $fname = [System.Uri]::UnescapeDataString(($rel -split '/')[-1])
        if (-not $seen.ContainsKey($fname)) {
            $seen[$fname] = $true
            $found += [pscustomobject]@{
                name = $fname
                browser_download_url = "https://github.com$rel"
            }
        }
    }
    if ($found.Count -eq 0) {
        throw "$Repo surum $tag icinde indirilebilir dosya bulunamadi."
    }
    return $found
}

function Find-MatchingAssets {
    param(
        [Parameter(Mandatory = $true)][array]$Assets,
        [Parameter(Mandatory = $true)][string[]]$Patterns
    )
    $result = @()
    foreach ($pat in $Patterns) {
        $match = $Assets | Where-Object { $_.name -match $pat } | Select-Object -First 1
        if ($match) { $result += $match }
    }
    return $result
}

function Install-ImageMagick {
    $destDir = Join-Path $toolsDir 'imagemagick'
    $magickExe = Join-Path $destDir 'magick.exe'
    Write-Host '[1/3] ImageMagick kontrol ediliyor...'
    if (Test-ValidExe $magickExe) {
        Write-Host "  ImageMagick zaten kurulu: $magickExe"
        return $true
    }

    try {
        $assets = Get-GitHubAssets -Repo 'ImageMagick/ImageMagick'
        $candidates = Find-MatchingAssets -Assets $assets -Patterns @(
            '^ImageMagick-.*-Q16-x64-static\.exe$',
            '^ImageMagick-.*-Q16-HDRI-x64-static\.exe$',
            '^ImageMagick-.*-portable-Q16-x64\.7z$'
        )
        if ($candidates.Count -eq 0) {
            throw 'ImageMagick son surumunde uygun Windows x64 dosyasi bulunamadi.'
        }

        New-Item -ItemType Directory -Force -Path $destDir | Out-Null

        foreach ($asset in $candidates) {
            try {
                Write-Host "  Denenen paket: $($asset.name)"
                $tmpFile = Join-Path $tmpRoot $asset.name
                Download-File -Url $asset.browser_download_url -OutFile $tmpFile

                if ($asset.name -match '\.(zip|7z)$') {
                    Write-Host '  ImageMagick arsivi cikariliyor...'
                    $extDir = Join-Path $tmpRoot 'imagemagick_ext'
                    Expand-ArchiveAny -ArchivePath $tmpFile -DestDir $extDir
                    $binDir = Get-ChildItem -LiteralPath $extDir -Recurse -Filter 'magick.exe' | Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
                    if (-not $binDir) { throw 'Arsiv icinde magick.exe bulunamadi.' }
                    Copy-Item -Path (Join-Path $binDir '*') -Destination $destDir -Recurse -Force
                } else {
                    Write-Host '  ImageMagick sessizce kuruluyor...'
                    $instArgs = @(
                        '/CURRENTUSER',
                        '/VERYSILENT',
                        '/SUPPRESSMSGBOXES',
                        '/NORESTART',
                        '/NOICONS',
                        ('/DIR="' + $destDir + '"')
                    )
                    $proc = Start-Process -FilePath $tmpFile -ArgumentList $instArgs -Wait -PassThru
                    if ($proc.ExitCode -ne 0) {
                        Write-Host "  Kurulum cikis kodu: $($proc.ExitCode)"
                    }
                }

                if (Test-ValidExe $magickExe) {
                    Write-Host "  OK: ImageMagick kuruldu: $magickExe"
                    return $true
                }
                Write-Host "  UYARI: $($asset.name) sonrasi magick.exe olusmadi, varsa alternatif deneniyor..."
            } catch {
                Write-Host "  UYARI: $($asset.name) basarisiz: $($_.Exception.Message)"
            }
        }

        Write-Host '  UYARI: ImageMagick kurulamadi.'
        return $false
    } catch {
        Write-Host "  UYARI: ImageMagick kurulamadi: $($_.Exception.Message)"
        return $false
    }
}

function Install-Ffmpeg {
    $destDir = Join-Path $toolsDir 'ffmpeg'
    $ffmpegExe = Join-Path $destDir 'ffmpeg.exe'
    $ffprobeExe = Join-Path $destDir 'ffprobe.exe'
    Write-Host '[2/3] FFmpeg + FFprobe kontrol ediliyor...'
    if ((Test-ValidExe $ffmpegExe) -and (Test-ValidExe $ffprobeExe)) {
        Write-Host "  FFmpeg zaten kurulu: $ffmpegExe"
        return $true
    }

    try {
        $zipFile = Join-Path $tmpRoot 'ffmpeg-release-essentials.zip'
        $downloaded = $false

        try {
            Download-File -Url 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip' -OutFile $zipFile -MinBytes 10485760
            $downloaded = $true
        } catch {
            Write-Host "  gyan.dev indirilemedi ($($_.Exception.Message)), GitHub yedek kaynagi deneniyor..."
        }

        if (-not $downloaded) {
            $assets = Get-GitHubAssets -Repo 'GyanD/codexffmpeg'
            $candidates = Find-MatchingAssets -Assets $assets -Patterns @(
                'essentials_build\.zip$',
                'essentials_build\.7z$'
            )
            foreach ($asset in $candidates) {
                try {
                    Write-Host "  Denenen paket: $($asset.name)"
                    $zipFile = Join-Path $tmpRoot $asset.name
                    Download-File -Url $asset.browser_download_url -OutFile $zipFile -MinBytes 10485760
                    $downloaded = $true
                    break
                } catch {
                    Write-Host "  UYARI: $($asset.name) indirilemedi: $($_.Exception.Message)"
                }
            }
        }

        if (-not $downloaded) {
            throw 'FFmpeg paketi hicbir kaynaktan indirilemedi.'
        }

        Write-Host '  FFmpeg arsivi cikariliyor...'
        $extDir = Join-Path $tmpRoot 'ffmpeg_ext'
        Expand-ArchiveAny -ArchivePath $zipFile -DestDir $extDir
        $binDir = Get-ChildItem -LiteralPath $extDir -Recurse -Filter 'ffmpeg.exe' | Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
        if (-not $binDir) { throw 'Arsiv icinde ffmpeg.exe bulunamadi.' }

        New-Item -ItemType Directory -Force -Path $destDir | Out-Null
        Copy-Item -LiteralPath (Join-Path $binDir 'ffmpeg.exe') -Destination $destDir -Force
        $srcProbe = Join-Path $binDir 'ffprobe.exe'
        if (Test-Path -LiteralPath $srcProbe) {
            Copy-Item -LiteralPath $srcProbe -Destination $destDir -Force
        }

        if ((Test-ValidExe $ffmpegExe) -and (Test-ValidExe $ffprobeExe)) {
            Write-Host "  OK: FFmpeg ve FFprobe kuruldu: $destDir"
            return $true
        }
        Write-Host '  UYARI: FFmpeg veya FFprobe eksik kopyalandi.'
        return $false
    } catch {
        Write-Host "  UYARI: FFmpeg kurulamadi: $($_.Exception.Message)"
        return $false
    }
}

function Install-Qpdf {
    $destDir = Join-Path $toolsDir 'qpdf'
    $qpdfExe = Join-Path $destDir 'qpdf.exe'
    Write-Host '[3/3] qpdf (kayipsiz PDF birlestirme) kontrol ediliyor...'
    if (Test-ValidExe $qpdfExe) {
        Write-Host "  qpdf zaten kurulu: $qpdfExe"
        return $true
    }

    try {
        $assets = Get-GitHubAssets -Repo 'qpdf/qpdf'
        $candidates = Find-MatchingAssets -Assets $assets -Patterns @(
            'msvc64\.zip$',
            'mingw64\.zip$'
        )
        if ($candidates.Count -eq 0) {
            throw 'qpdf son surumunde uygun Windows x64 zip dosyasi bulunamadi.'
        }

        foreach ($asset in $candidates) {
            try {
                Write-Host "  Denenen paket: $($asset.name)"
                $zipFile = Join-Path $tmpRoot $asset.name
                Download-File -Url $asset.browser_download_url -OutFile $zipFile -MinBytes 1048576

                Write-Host '  qpdf arsivi cikariliyor...'
                $extDir = Join-Path $tmpRoot 'qpdf_ext'
                Expand-ArchiveAny -ArchivePath $zipFile -DestDir $extDir
                $binDir = Get-ChildItem -LiteralPath $extDir -Recurse -Filter 'qpdf.exe' | Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
                if (-not $binDir) { throw 'Arsiv icinde qpdf.exe bulunamadi.' }

                New-Item -ItemType Directory -Force -Path $destDir | Out-Null
                Copy-Item -Path (Join-Path $binDir '*') -Destination $destDir -Recurse -Force

                if (Test-ValidExe $qpdfExe) {
                    Write-Host "  OK: qpdf kuruldu: $qpdfExe"
                    return $true
                }
            } catch {
                Write-Host "  UYARI: $($asset.name) basarisiz: $($_.Exception.Message)"
            }
        }

        Write-Host '  UYARI: qpdf kurulamadi.'
        return $false
    } catch {
        Write-Host "  UYARI: qpdf kurulamadi: $($_.Exception.Message)"
        return $false
    }
}

function Install-YtDlp {
    $destDir = Join-Path $toolsDir 'yt-dlp'
    $ytExe = Join-Path $destDir 'yt-dlp.exe'
    Write-Host '[4/4] yt-dlp (YouTube HD MP4/MP3 indirme - SHA256 dogrulamali) kontrol ediliyor...'
    if (Test-ValidExe $ytExe) {
        Write-Host "  yt-dlp zaten kurulu: $ytExe"
        return $true
    }

    try {
        $sumsFile = Join-Path $tmpRoot 'yt-dlp-SHA2-256SUMS'
        $tmpExe = Join-Path $tmpRoot 'yt-dlp.exe'
        Download-File -Url 'https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS' -OutFile $sumsFile -MinBytes 64
        $sumsContent = Get-Content -LiteralPath $sumsFile -Raw
        $expectedHash = $null
        foreach ($line in ($sumsContent -split "`r?`n")) {
            if ($line.Trim() -match '^([0-9a-fA-F]{64})\s+\*?yt-dlp\.exe$') {
                $expectedHash = $Matches[1].ToLowerInvariant()
                break
            }
        }
        if (-not $expectedHash) {
            throw 'Resmi SHA2-256SUMS icinde yt-dlp.exe ozeti bulunamadi.'
        }

        Download-File -Url 'https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe' -OutFile $tmpExe -MinBytes 1048576
        $actualHash = (Get-FileHash -LiteralPath $tmpExe -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $expectedHash) {
            Remove-Item -LiteralPath $tmpExe -Force -ErrorAction SilentlyContinue
            throw "GUVENLIK HATASI: yt-dlp.exe SHA-256 ozeti eslesmedi! Beklenen=$expectedHash Gercek=$actualHash"
        }

        New-Item -ItemType Directory -Force -Path $destDir | Out-Null
        Copy-Item -LiteralPath $tmpExe -Destination $ytExe -Force
        if (Test-ValidExe $ytExe) {
            Write-Host "  OK: yt-dlp kuruldu ve SHA-256 ile dogrulandi: $ytExe"
            return $true
        }
        return $false
    } catch {
        Write-Host "  UYARI: yt-dlp kurulamadi: $($_.Exception.Message)"
        return $false
    }
}

Write-Host '============================================================'
Write-Host '  Cevirgec - Windows 10/11 (LTSC Uyumlu) Arac Kurulumu'
Write-Host '============================================================'
Write-Host ''
Write-Host "Hedef klasor: $toolsDir"
Write-Host 'Bu betik gerekli acik kaynak araclari "tools" klasorune kurar:'
Write-Host '  1. ImageMagick (zorunlu, statik surum - winget gerekmez)'
Write-Host '  2. FFmpeg + FFprobe (video ve ses donusumleri icin)'
Write-Host '  3. qpdf (kayipsiz PDF birlestirme icin)'
Write-Host '  4. yt-dlp (YouTube HD MP4 / MP3 indirme icin, SHA-256 dogrulamali)'
Write-Host ''

$okMagick = $false
$okFfmpeg = $false
$okQpdf = $false
$okYtDlp = $false

try {
    $okMagick = Install-ImageMagick
    Write-Host ''
    $okFfmpeg = Install-Ffmpeg
    Write-Host ''
    $okQpdf = Install-Qpdf
    Write-Host ''
    $okYtDlp = Install-YtDlp
} finally {
    if (Test-Path -LiteralPath $tmpRoot) {
        Remove-Item -LiteralPath $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host ''
Write-Host '------------------------------------------------------------'
Write-Host 'Kurulum Ozeti:'
Write-Host ("  ImageMagick : " + $(if ($okMagick) { 'HAZIR' } else { 'EKSIK' }))
Write-Host ("  FFmpeg      : " + $(if ($okFfmpeg) { 'HAZIR' } else { 'EKSIK' }))
Write-Host ("  qpdf        : " + $(if ($okQpdf) { 'HAZIR' } else { 'EKSIK' }))
Write-Host ("  yt-dlp      : " + $(if ($okYtDlp) { 'HAZIR' } else { 'EKSIK' }))
Write-Host '------------------------------------------------------------'

if ($okMagick -and $okFfmpeg -and $okQpdf -and $okYtDlp) {
    Write-Host 'Tamamlandi! Cevirgec.exe dosyasini dogrudan calistirabilirsiniz.'
    exit 0
}

Write-Host 'UYARI: Bazi araclar kurulamadi. Internet baglantinizi veya guvenlik duvarini kontrol edip betigi tekrar calistirin.'
exit 1
