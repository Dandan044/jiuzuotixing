param([switch]$Test,[switch]$Smoke)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath $fx)) {$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'}
    $csc=Join-Path $fx 'csc.exe'
    & $csc /nologo /codepage:65001 /r:System.Drawing.dll MakeIcon.cs
    if ($LASTEXITCODE) {throw 'Icon compiler failed'}
    & .\MakeIcon.exe
    if ($LASTEXITCODE) {throw 'Icon build failed'}
    $flags=@('/nologo','/codepage:65001','/optimize+',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",'/r:System.Xaml.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/win32icon:Stand.ico')
    foreach ($item in 'Main.xaml','Styles.xaml','Toast.xaml','Art.xaml','Stand.ico') { $flags+="/resource:$item,$item" }
    if ($Test) {
        & $csc @flags /target:exe /out:Check.exe /main:Stand.Check Schedule.cs Views.cs Check.cs App.cs
        if ($LASTEXITCODE) {throw 'Test compilation failed'}
        & .\Check.exe
        if ($LASTEXITCODE) {throw 'Test failed'}
    }
    if (Test-Path -LiteralPath App.cs) {
        & $csc @flags /target:winexe /out:StandUp.exe Schedule.cs Views.cs App.cs
        if ($LASTEXITCODE) {throw 'App compilation failed'}
    }
    if ($Smoke) {
        & $csc @flags /target:exe /out:Smoke.exe /main:Stand.Smoke Schedule.cs Views.cs App.cs Smoke.cs
        if ($LASTEXITCODE) {throw 'Smoke test compilation failed'}
        & .\Smoke.exe
        if ($LASTEXITCODE) {throw 'Smoke test failed'}
    }
} finally { Pop-Location }
