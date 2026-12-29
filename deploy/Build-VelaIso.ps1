<#
.SYNOPSIS
  Turns your own Windows 11 ISO into an installer for Vela.
.DESCRIPTION
  Copies the contents of a Windows 11 ISO, adds Vela and an answer file, and writes a new UEFI-bootable ISO.
  The Windows files are not modified, and the source ISO is not changed. The result installs on any 64-bit
  PC that meets the Windows 11 requirements: desktops, laptops, handhelds and mini PCs.
.EXAMPLE
  .\Build-VelaIso.ps1 -WindowsIso D:\Win11.iso -OutputIso D:\Vela.iso
.EXAMPLE
  .\Build-VelaIso.ps1 -WindowsIso D:\Win11.iso -OutputIso D:\Vela.iso -DriverFolder D:\Drivers
  D:\Drivers can hold one subfolder per device. Windows Setup picks the drivers that match.
#>
[CmdletBinding()]
param(
    [string]$WindowsIso,
    [string]$OutputIso,
    [string]$AppFolder = (Join-Path $PSScriptRoot 'app'),
    [string]$DriverFolder,
    [string]$UserName = 'Player',
    [string]$Region,
    [string]$Keyboard,
    [string]$TimeZone,
    [string]$WorkFolder = (Join-Path ([IO.Path]::GetTempPath()) 'VelaIso')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

function New-VelaUnattend {
    param([string]$Template, [string]$UserName, [string]$Language, [string]$Region, [string]$Keyboard, [string]$TimeZone)
    if ($UserName -notmatch '^[^"/\\\[\]:;|=,+*?<>@]{1,20}$' -or $UserName.Trim(' .') -ne $UserName) { throw "'$UserName' is not a valid Windows account name." }
    if ($UserName -in 'Administrator', 'Guest', 'DefaultAccount', 'WDAGUtilityAccount', 'SYSTEM', 'NONE') { throw "'$UserName' is reserved by Windows." }
    $text = Get-Content -LiteralPath $Template -Raw -Encoding UTF8
    $values = @{ USER = $UserName; LANGUAGE = $Language; REGION = $Region; KEYBOARD = $Keyboard; TIMEZONE = $TimeZone }
    foreach ($key in $values.Keys) {
        if (-not $values[$key]) { throw "No value for $key." }
        $text = $text.Replace("{{$key}}", [Security.SecurityElement]::Escape($values[$key]))
    }
    [void][xml]$text   # stops here if the result is not valid XML
    $text
}

function Add-VelaToMedia {
    param([string]$Media, [string]$AppFolder, [string]$Unattend, [string]$DriverFolder)
    $payload = [IO.Path]::Combine($Media, 'sources', '$OEM$', '$1', 'VelaSetup')
    New-Item -ItemType Directory -Force -Path $payload | Out-Null
    Copy-Item -Path (Join-Path $AppFolder '*') -Destination $payload -Recurse -Force
    [IO.File]::WriteAllText((Join-Path $Media 'autounattend.xml'), $Unattend, (New-Object Text.UTF8Encoding $false))
    if ($DriverFolder) {
        if (-not (Get-ChildItem -LiteralPath $DriverFolder -Recurse -Filter *.inf | Select-Object -First 1)) { throw "No .inf drivers in $DriverFolder. Unpack driver installers first." }
        # Windows Setup searches this folder by name, both while installing and for the installed system.
        $target = Join-Path $Media '$WinPEDriver$'
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Path (Join-Path $DriverFolder '*') -Destination $target -Recurse -Force
    }
}

function Assert-AppFolder([string]$Folder) {
    foreach ($file in 'Vela.Setup.exe', 'Vela.Session.exe', 'Vela.Launcher.exe', 'Vela.Service.exe') {
        if (-not (Test-Path -LiteralPath (Join-Path $Folder $file))) { throw "$file is not in $Folder. Run publish first, or use the packaged release." }
    }
}

function Write-BootableIso([string]$Folder, [string]$Path) {
    $boot = Join-Path $Folder 'efi\microsoft\boot\efisys.bin'
    if (-not (Test-Path -LiteralPath $boot)) { throw 'The Windows ISO has no UEFI boot image.' }
    $oscdimg = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe" -ErrorAction SilentlyContinue
    if ($oscdimg) {
        & $oscdimg.FullName -m -o -u2 -udfver102 -lVELA "-bootdata:1#pEF,e,b$boot" $Folder $Path
        if ($LASTEXITCODE -ne 0) { throw "oscdimg failed with code $LASTEXITCODE." }
        return
    }
    # Without the Windows ADK, use the disc-image writer built into Windows.
    if (-not ('VelaIsoWriter' -as [type])) {
        Add-Type -TypeDefinition @'
using System; using System.IO; using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes;
public static class VelaIsoWriter {
    public static void Save(object source, string path, int blockSize, int blocks) {
        var input = (IStream)source; var buffer = new byte[blockSize * 1024]; var got = Marshal.AllocHGlobal(4);
        try { using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20)) {
            long left = (long)blockSize * blocks;
            while (left > 0) {
                input.Read(buffer, (int)Math.Min(buffer.Length, left), got); int n = Marshal.ReadInt32(got);
                if (n <= 0) throw new EndOfStreamException("The disc image ended early.");
                output.Write(buffer, 0, n); left -= n;
            } } } finally { Marshal.FreeHGlobal(got); }
    }
}
'@
    }
    $stream = New-Object -ComObject ADODB.Stream
    $image = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
    try {
        $stream.Type = 1; $stream.Open(); $stream.LoadFromFile($boot)
        $options = New-Object -ComObject IMAPI2FS.BootOptions
        $options.AssignBootImage($stream)
        $options.PlatformId = 0xEF; $options.Emulation = 0; $options.Manufacturer = 'Microsoft'
        $image.FileSystemsToCreate = 4      # UDF, because install.wim is larger than 4 GB
        $image.FreeMediaBlocks = 0          # no disc size limit
        $image.VolumeName = 'VELA'
        $image.BootImageOptions = $options
        $image.Root.AddTree($Folder, $false)
        $result = $image.CreateResultImage()
        [VelaIsoWriter]::Save($result.ImageStream, $Path, $result.BlockSize, $result.TotalBlocks)
    }
    finally { $stream.Close(); [void][Runtime.InteropServices.Marshal]::ReleaseComObject($image) }
}

function Invoke-VelaIsoBuild {
    if ($env:OS -ne 'Windows_NT') { throw 'Building the ISO needs Windows.' }
    if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Open PowerShell as administrator. Reading the Windows image needs it.' }
    if (-not $WindowsIso -or -not (Test-Path -LiteralPath $WindowsIso)) { throw 'Give the path of a Windows 11 ISO with -WindowsIso. Download one from https://www.microsoft.com/software-download/windows11' }
    if (-not $OutputIso) { throw 'Give the path of the new ISO with -OutputIso.' }
    if (Test-Path -LiteralPath $OutputIso) { throw "$OutputIso already exists. Choose another name or delete it first." }
    Assert-AppFolder $AppFolder
    $WindowsIso = (Resolve-Path -LiteralPath $WindowsIso).ProviderPath
    $OutputIso = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputIso)
    $media = Join-Path $WorkFolder ([Guid]::NewGuid().ToString('N'))   # a new folder every time, so nothing of yours is overwritten
    New-Item -ItemType Directory -Force -Path $media | Out-Null
    $need = (Get-Item -LiteralPath $WindowsIso).Length + 1GB
    $free = (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($media))).AvailableFreeSpace
    if ($free -lt $need) { throw ('{0} needs {1:N0} GB free for temporary files.' -f $media, ($need / 1GB)) }

    $mounted = $null
    try {
        Write-Host 'Reading the Windows ISO'
        $mounted = Mount-DiskImage -ImagePath $WindowsIso -Access ReadOnly -PassThru
        $drive = ($mounted | Get-Volume).DriveLetter
        if (-not $drive) { throw 'Windows gave the ISO no drive letter.' }
        $root = "${drive}:\"
        $wim = 'install.wim', 'install.esd' | ForEach-Object { Join-Path $root "sources\$_" } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $wim) { throw 'This is not a Windows installation ISO.' }
        $signature = Get-AuthenticodeSignature -LiteralPath (Join-Path $root 'setup.exe')
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'setup.exe is not signed by Microsoft. Use an unmodified ISO.' }
        $info = Get-WindowsImage -ImagePath $wim -Index 1
        if ([Version]$info.Version -lt [Version]'10.0.22000') { throw "This ISO holds Windows build $($info.Version). Vela needs Windows 11." }
        if ($info.Architecture -ne 9) { throw 'This ISO is not for 64-bit x86 PCs.' }
        $language = @($info.Languages)[0] -replace '\s.*$', ''

        Write-Host 'Copying Windows files'
        robocopy $root $media /E /NFL /NDL /NJH /NJS /NP /A-:R | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copying failed with robocopy code $LASTEXITCODE." }

        Write-Host 'Adding Vela'
        $unattend = New-VelaUnattend -Template (Join-Path $PSScriptRoot 'autounattend.template.xml') -UserName $UserName -Language $language `
            -Region $(if ($Region) { $Region } else { $language }) -Keyboard $(if ($Keyboard) { $Keyboard } else { $language }) -TimeZone $(if ($TimeZone) { $TimeZone } else { (Get-TimeZone).Id })
        Add-VelaToMedia -Media $media -AppFolder $AppFolder -Unattend $unattend -DriverFolder $DriverFolder

        Write-Host 'Writing the new ISO. This takes a few minutes'
        try { Write-BootableIso $media $OutputIso } catch { Remove-Item -LiteralPath $OutputIso -ErrorAction SilentlyContinue; throw }
        Write-Host "Done: $OutputIso ($([Math]::Round((Get-Item -LiteralPath $OutputIso).Length / 1GB, 1)) GB)"
        Write-Host 'Try it in a virtual machine first. The ISO contains Windows, so keep it for your own devices.'
    }
    finally {
        if ($mounted) { Dismount-DiskImage -ImagePath $WindowsIso | Out-Null }
        Remove-Item -LiteralPath $media -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# Dot-sourcing loads the functions for tests without running a build.
if ($MyInvocation.InvocationName -ne '.') { Invoke-VelaIsoBuild }
