[CmdletBinding()]
param([switch]$Test, [switch]$TestOcr)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$work = Join-Path $root ('build\router-' + [guid]::NewGuid().ToString('N').Substring(0,12))
$out = Join-Path $root 'dist\router-info'
[void][IO.Directory]::CreateDirectory($work)
[void][IO.Directory]::CreateDirectory($out)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Invoke-RouterCompiler {
    & $csc /nologo /codepage:65001 /warnaserror+ /optimize+ /target:exe /platform:anycpu @args
    if ($LASTEXITCODE -ne 0) { throw 'Router Info compilation failed' }
}
Push-Location $work
try {
    Invoke-RouterCompiler /out:MakeIcon.exe "$root\desktop\Icon.cs"
    & "$work\MakeIcon.exe" "$work\Router.ico"
    if ($LASTEXITCODE -ne 0) { throw 'Icon failed' }
    $meta = Join-Path $env:WINDIR 'System32\WinMetadata'
    $inputs = @('Foundation','Media','Graphics','Globalization','Storage') | ForEach-Object { "/r:$meta\Windows.$_.winmd" }
    foreach ($lib in @('System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime')) {
        $dll = Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\$lib" -Filter "$lib.dll" -Recurse |
               Select-Object -First 1
        $inputs += "/r:$($dll.FullName)"
    }
    $inputs += @('/r:System.Xml.Linq.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
                 "$PSScriptRoot\Versions.cs","$PSScriptRoot\VersionImport.cs",
                 "$PSScriptRoot\RouterInfo.cs","$PSScriptRoot\ConsoleApp.cs")
    $name = 'LinkGauge-RouterInfo.exe'
    Invoke-RouterCompiler /win32icon:Router.ico "/out:$name" @inputs
    if ($Test -or $TestOcr) {
        Invoke-RouterCompiler /main:RouterInfoTests /out:Tests.exe @inputs "$root\tests\RouterInfoTests.cs"
        if ($TestOcr) { & "$work\Tests.exe" --ocr }
        else { & "$work\Tests.exe" }
        if ($LASTEXITCODE -ne 0) { throw 'Router Info tests failed' }
        $answers = @('m', 'Sample', 'Demo-100', 'A1', 'v2.3', '1', 's', '')
        $answers | & "$work\$name" | Out-Null
        $report = Get-ChildItem -LiteralPath $work -Filter 'LinkGauge-Router-*.txt'
        if ($LASTEXITCODE -ne 0 -or !$report -or (Get-Content $report.FullName -Raw) -notmatch 'Demo-100') {
            throw 'Manual report test failed'
        }
        Write-Host 'Manual report creation passed'
    }
    Copy-Item -LiteralPath "$work\$name" -Destination $out -Force
    $hash = (Get-FileHash "$out\$name" -Algorithm SHA256).Hash
    "$hash  $name" | Set-Content "$out\SHA256SUMS.txt" -Encoding ASCII
    Write-Host "Created $out\$name"
} finally {
    Pop-Location
}
