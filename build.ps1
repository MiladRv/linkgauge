# Windows x64. Build in a new staging directory. Never package a working profile.
[CmdletBinding()]
param([switch]$Test)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$stage = Join-Path $root ('build\' + [guid]::NewGuid().ToString('N'))
$cache = Join-Path $root '.cache'
$dist = Join-Path $root 'dist'
$app = Join-Path $stage 'app'
$engine = Join-Path $app 'engine'
$router = Join-Path $engine 'router'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw 'Install the x64 .NET Framework 4.8 compiler.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
foreach ($dir in @($router, $cache, $dist)) {
    [void][IO.Directory]::CreateDirectory($dir)
}

function Expand-CheckedPackage($url, $hash, $target, $selected = $null) {
    $archive = Join-Path $cache ($url.Split('/')[-1])
    if (-not (Test-Path -LiteralPath $archive)) {
        Write-Host "Downloading $url"
        Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $hash) {
        throw "SHA-256 mismatch. Check the package before retrying: $archive"
    }
    if (-not $selected) {
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $target)
        return
    }
    # Skip unused SDK targets, including paths too long for Windows PowerShell.
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($name in $selected) {
            $entry = $zip.GetEntry($name)
            if (-not $entry) { throw "Package is missing $name" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $target $entry.Name))
        }
    } finally {
        $zip.Dispose()
    }
}
function Invoke-Compiler {
    & $csc /nologo /codepage:65001 /platform:x64 @args
    if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed.' }
}

Push-Location $stage
try {
    $python = 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip'
    $sdk = 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3405.78/microsoft.web.webview2.1.0.3405.78.nupkg'
    Expand-CheckedPackage $python '4ACBED6DD1C744B0376E3B1CF57CE906F9DC9E95E68824584C8099A63025A3C3' $engine
    $webFiles = @('lib/net462/Microsoft.Web.WebView2.Core.dll',
                  'lib/net462/Microsoft.Web.WebView2.WinForms.dll',
                  'runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt','NOTICE.txt')
    Expand-CheckedPackage $sdk 'D035807B2AABA871E8C014759626F566E96934E6CE6F0587056EE81D5228C373' $app $webFiles
    foreach ($file in @('gateway.py','home.py','insights.py','modems.py','monitor.py','profile_config.py',
                        'quality.py','winlocal.py','index.html','app.js','style.css','logo.svg','pair.js')) {
        Copy-Item -LiteralPath "$root\engine\$file" -Destination $engine
    }
    foreach ($file in @('irancell.js','tables.js','archer.js')) {
        Copy-Item -LiteralPath "$root\engine\router\$file" -Destination $router
    }
    foreach ($file in $webFiles) {
        Copy-Item -LiteralPath (Join-Path $app ([IO.Path]::GetFileName($file))) -Destination $router
    }
    Copy-Item -LiteralPath "$root\LICENSE" -Destination "$app\LinkGauge-LICENSE.txt"
    Invoke-Compiler /target:exe /out:MakeIcon.exe "$root\desktop\Icon.cs"
    & "$stage\MakeIcon.exe" "$app\LinkGauge.ico"
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
    $common = @('/target:winexe','/win32icon:app\LinkGauge.ico','/r:app\Microsoft.Web.WebView2.Core.dll',
                '/r:app\Microsoft.Web.WebView2.WinForms.dll')
    $refs = @('/r:System.Security.dll','/r:System.Web.Extensions.dll')
    Invoke-Compiler @common @refs /out:app\engine\router\RouterWindow.exe "$root\desktop\RouterWindow.cs" "$root\desktop\AutoSignIn.cs"
    Invoke-Compiler @common @refs /out:app\engine\router\ModemView.exe "$root\desktop\ModemView.cs" "$root\desktop\ModemSignIn.cs"
    Invoke-Compiler @common '/out:app\LinkGauge.exe' "$root\desktop\Desktop.cs" "$root\desktop\QualityWidget.cs" "$root\desktop\NetworkCaption.cs"

    if ($Test) {
        Invoke-Compiler /target:exe /out:WidgetTest.exe "$root\desktop\QualityWidget.cs" "$root\desktop\NetworkCaption.cs" "$root\tests\TestWidget.cs"
        & "$stage\WidgetTest.exe"
        if ($LASTEXITCODE -ne 0) { throw 'Widget test failed.' }
        & "$engine\python.exe" -B "$root\tests\test_engine.py" $engine
        if ($LASTEXITCODE -ne 0) { throw 'Engine test failed.' }
        foreach ($js in @(Get-ChildItem -Path $engine -Recurse -Filter '*.js' -File)) {
            & node --check $js.FullName
            if ($LASTEXITCODE -ne 0) { throw "Invalid JavaScript in $js" }
        }
        & node "$root\tests\meter.js"
        if ($LASTEXITCODE -ne 0) { throw 'Dashboard test failed.' }
        & "$root\tools\router-info\build.ps1" -Test
    }

    $files = Get-ChildItem -LiteralPath $app -File -Recurse | ForEach-Object { $_.FullName.Substring($app.Length+1) }
    if ($files -match '\.sqlite|(^|\\)data\\|__pycache__|\.log$|dpapi|\.pending$|\.ini$') { throw 'Unexpected profile files.' }
    $files | Set-Content -Encoding ascii 'names.txt'
    $setup = @('/target:winexe','/win32icon:app\LinkGauge.ico','/r:System.IO.Compression.dll',
               '/r:System.IO.Compression.FileSystem.dll','/resource:names.txt,Names')
    Invoke-Compiler @setup /define:REMOVE /out:app\Uninstall.exe "$root\desktop\Setup.cs"
    [IO.Compression.ZipFile]::CreateFromDirectory($app, "$stage\payload.zip")
    Invoke-Compiler @setup '/resource:payload.zip,Payload' "/out:$dist\LinkGauge-Setup.exe" "$root\desktop\Setup.cs"
    $sha = (Get-FileHash "$dist\LinkGauge-Setup.exe" -Algorithm SHA256).Hash
    "$sha  LinkGauge-Setup.exe" | Set-Content -Encoding ascii "$dist\SHA256SUMS.txt"
    Write-Host "Created $dist\LinkGauge-Setup.exe"
} finally {
    Pop-Location
}
