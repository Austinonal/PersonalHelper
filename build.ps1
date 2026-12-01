$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $speech = (Get-ChildItem "$env:WINDIR/Microsoft.NET/assembly/GAC_MSIL/System.Speech" -Recurse -Filter System.Speech.dll | Select-Object -First 1).FullName
    $references = @('WindowsBase','PresentationFramework','PresentationCore') | ForEach-Object { "/r:$framework/WPF/$_.dll" }
    $meta = Join-Path $env:WINDIR 'System32/WinMetadata'
    $runtime = (Get-ChildItem "$env:WINDIR/Microsoft.NET/assembly/GAC_MSIL/System.Runtime" -Recurse -Filter System.Runtime.dll | Select-Object -First 1).FullName
    $references += @("/r:$meta/Windows.Foundation.winmd","/r:$meta/Windows.Media.winmd","/r:$runtime")
    & "$framework/csc.exe" /nologo /codepage:65001 /target:winexe /win32icon:Nocturne.ico /out:Nocturne.exe /resource:Window.xaml,Window.xaml /resource:Coucou-LICENSE.txt,Coucou-LICENSE.txt /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Xaml.dll /r:System.Web.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll "/r:$speech" $references App.cs Services.cs Capture.cs Island.cs SystemMedia.cs AudioLevel.cs Machine.cs Calendar.cs Talk.cs Tools.cs Qr.cs Drop.cs Install.cs Extras.cs Boards.cs
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    $check = Start-Process -FilePath (Join-Path $PSScriptRoot 'Nocturne.exe') -ArgumentList '--check' -Wait -PassThru -WindowStyle Hidden -RedirectStandardError (Join-Path ([System.IO.Path]::GetTempPath()) 'Nocturne-check-error.txt')
    if ($check.ExitCode) { throw (Get-Content (Join-Path ([System.IO.Path]::GetTempPath()) 'Nocturne-check-error.txt') -Raw) }
} finally { Pop-Location }



