<#
  Fotoğraf Görüntüleyici - build & register script (Windows 10, no extra downloads).
  Compiles with the C# compiler that ships with .NET Framework 4.x and registers the viewer
  as a selectable default app for common image types.

  .\build.ps1                    interactive menu
  .\build.ps1 -Shell Apply       build + install + register
  .\build.ps1 -Shell Revert      remove the registration and the install folder
#>
param(
    [ValidateSet('', 'Apply', 'Revert', 'Cancel')][string]$Shell = '',
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'

$Root       = Split-Path -Parent $MyInvocation.MyCommand.Path
$Bin        = Join-Path $Root 'bin'
$InstallDir = Join-Path $env:ProgramFiles 'FotografGoruntuleyici'
$ExeName    = 'FotografGoruntuleyici.exe'
$Exe        = Join-Path $InstallDir $ExeName
$ProgId     = 'FotografGoruntuleyici.Image'
$AppName    = 'Fotoğraf Görüntüleyici'
$Exts       = '.jpg', '.jpeg', '.jpe', '.jfif', '.png', '.bmp', '.dib', '.gif', '.tif', '.tiff', '.ico', '.webp', '.heic', '.heif', '.avif'
$Cls        = 'HKLM:\SOFTWARE\Classes'
$CapKey     = 'HKLM:\SOFTWARE\FotografGoruntuleyici'

function Test-Admin {
    ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)
}

function New-AppIcon([string]$path) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap 256, 256
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $frame = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 40, 44))
    $sky   = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(24, 60, 92))
    $sun   = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 205, 90))
    $hill1 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(76, 194, 255))
    $hill2 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 120, 170))
    $edge  = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(120, 120, 126)), 6
    $g.FillRectangle($frame, 24, 44, 208, 168)
    $g.DrawRectangle($edge, 24, 44, 208, 168)
    $g.FillRectangle($sky, 38, 58, 180, 140)
    $g.FillEllipse($sun, 150, 72, 36, 36)
    $g.SetClip((New-Object System.Drawing.Rectangle 38, 58, 180, 140))
    $g.FillPolygon($hill2, [System.Drawing.Point[]]@((New-Object System.Drawing.Point 80,198), (New-Object System.Drawing.Point 150,110), (New-Object System.Drawing.Point 230,198)))
    $g.FillPolygon($hill1, [System.Drawing.Point[]]@((New-Object System.Drawing.Point 30,198), (New-Object System.Drawing.Point 100,128), (New-Object System.Drawing.Point 170,198)))
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $png = $ms.ToArray()
    $fs = [System.IO.File]::Create($path)
    $bw = New-Object System.IO.BinaryWriter $fs
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$png.Length); $bw.Write([uint32]22)
    $bw.Write($png)
    $bw.Close(); $bmp.Dispose()
}

function Invoke-Build {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) was not found.' }
    New-Item -ItemType Directory -Force $Bin | Out-Null
    $ico = Join-Path $Bin 'fotograf-goruntuleyici.ico'
    New-AppIcon $ico
    $src = @(Get-ChildItem (Join-Path $Root 'src') -Filter *.cs | ForEach-Object { $_.FullName })
    Write-Host "Compiling $ExeName ..."
    & $csc /nologo /optimize+ /debug- /unsafe /target:winexe /codepage:65001 "/out:$Bin\$ExeName" "/win32icon:$ico" `
        "/win32manifest:$Root\src\app.manifest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll `
        /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll $src
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
}

function Invoke-Elevated([string]$mode) {
    if (Test-Admin) { return $false }
    Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-NoBuild', '-Shell', $mode)
    return $true
}

function Set-DefaultValue([string]$path, [string]$value) {
    New-Item -Path $path -Force | Out-Null
    Set-ItemProperty -Path $path -Name '(default)' -Value $value
}

function Update-Shell {
    Add-Type -Namespace PVD -Name Shell -MemberDefinition '[System.Runtime.InteropServices.DllImport("shell32.dll")] public static extern void SHChangeNotify(int e, uint f, System.IntPtr a, System.IntPtr b);'
    [PVD.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)   # SHCNE_ASSOCCHANGED
}

function Invoke-Apply {
    if (-not (Test-Path (Join-Path $Bin $ExeName))) { throw "bin\$ExeName not found - build first." }
    New-Item -ItemType Directory -Force $InstallDir | Out-Null
    Copy-Item (Join-Path $Bin $ExeName) $InstallDir -Force
    Copy-Item (Join-Path $Root 'build.ps1') $InstallDir -Force
    $rv = Join-Path $Root 'Revert to Windows Photos.cmd'
    if (Test-Path $rv) { Copy-Item $rv $InstallDir -Force }

    $open = "`"$Exe`" `"%1`""
    # ProgID used by the default-apps list
    Set-DefaultValue "$Cls\$ProgId" 'Image'
    Set-DefaultValue "$Cls\$ProgId\DefaultIcon" "`"$Exe`",0"
    Set-DefaultValue "$Cls\$ProgId\shell\open\command" $open
    # "Open with" entry
    Set-DefaultValue "$Cls\Applications\$ExeName\shell\open\command" $open
    New-ItemProperty -Path "$Cls\Applications\$ExeName" -Name FriendlyAppName -Value $AppName -Force | Out-Null
    New-Item -Path "$Cls\Applications\$ExeName\SupportedTypes" -Force | Out-Null
    # Settings > Apps > Default apps
    New-Item -Path "$CapKey\Capabilities\FileAssociations" -Force | Out-Null
    New-ItemProperty -Path "$CapKey\Capabilities" -Name ApplicationName -Value $AppName -Force | Out-Null
    New-ItemProperty -Path "$CapKey\Capabilities" -Name ApplicationDescription -Value 'Minimal dark image viewer' -Force | Out-Null
    foreach ($e in $Exts) {
        New-ItemProperty -Path "$Cls\Applications\$ExeName\SupportedTypes" -Name $e -Value '' -Force | Out-Null
        New-ItemProperty -Path "$CapKey\Capabilities\FileAssociations" -Name $e -Value $ProgId -Force | Out-Null
        $k = [Microsoft.Win32.Registry]::LocalMachine.CreateSubKey("SOFTWARE\Classes\$e\OpenWithProgids")
        $k.SetValue($ProgId, [byte[]]@(), [Microsoft.Win32.RegistryValueKind]::None)
        $k.Close()
    }
    New-ItemProperty -Path 'HKLM:\SOFTWARE\RegisteredApplications' -Name 'FotografGoruntuleyici' `
        -Value 'SOFTWARE\FotografGoruntuleyici\Capabilities' -Force | Out-Null
    Update-Shell
    Write-Host 'Installed and registered.' -ForegroundColor Green
}

function Invoke-Revert {
    foreach ($e in $Exts) {
        $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SOFTWARE\Classes\$e\OpenWithProgids", $true)
        if ($k) { $k.DeleteValue($ProgId, $false); $k.Close() }
    }
    Remove-ItemProperty -Path 'HKLM:\SOFTWARE\RegisteredApplications' -Name 'FotografGoruntuleyici' -ErrorAction SilentlyContinue
    foreach ($p in "$Cls\$ProgId", "$Cls\Applications\$ExeName", $CapKey) {
        if (Test-Path $p) { Remove-Item $p -Recurse -Force }
    }
    Update-Shell
    Remove-Item $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host 'Removed. Windows will use its own default app again.' -ForegroundColor Green
}

# ------------------------------------------------------------------ main
if ($Shell -ne 'Revert' -and -not $NoBuild) { Invoke-Build }

if ($Shell -eq '') {
    Write-Host ''
    Write-Host '  [1] Install / register Fotoğraf Görüntüleyici'
    Write-Host '  [2] Remove it'
    Write-Host '  [3] Cancel'
    switch (Read-Host 'Choice') { '1' { $Shell = 'Apply' } '2' { $Shell = 'Revert' } default { $Shell = 'Cancel' } }
}

switch ($Shell) {
    'Apply' {
        if (-not (Invoke-Elevated 'Apply')) { Invoke-Apply; Start-Sleep 1 }
        Write-Host ''
        Write-Host 'One last step: Windows 10 only lets YOU pick the default app.' -ForegroundColor Yellow
        Write-Host 'Settings > Apps > Default apps > Photo viewer > choose "Fotoğraf Görüntüleyici".'
        Write-Host '(or right-click an image > Open with > Choose another app > Fotoğraf Görüntüleyici > Always)'
        Start-Process 'ms-settings:defaultapps'
    }
    'Revert' { if (-not (Invoke-Elevated 'Revert')) { Invoke-Revert; if ($NoBuild) { Start-Sleep 2 } } }
    default  { Write-Host 'Nothing changed.' }
}
