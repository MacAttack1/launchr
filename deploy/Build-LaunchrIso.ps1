<#
.SYNOPSIS
  Turns your own Windows 11 ISO into an installer for LAUNCHR.
.DESCRIPTION
  Copies the contents of a Windows 11 ISO, adds LAUNCHR and an answer file, and writes a new UEFI-bootable ISO.
  The Windows files are not modified, and the source ISO is not changed. The result installs on any 64-bit
  PC that meets the Windows 11 requirements: desktops, laptops, handhelds and mini PCs.
.EXAMPLE
  .\Build-LaunchrIso.ps1 -WindowsIso D:\Win11.iso -OutputIso D:\LAUNCHR.iso
.EXAMPLE
  .\Build-LaunchrIso.ps1 -WindowsIso D:\Win11.iso -OutputIso D:\LAUNCHR.iso -DriverFolder D:\Drivers
  .\Build-LaunchrIso.ps1 -WindowsIso D:\Win11.iso -OutputIso D:\LAUNCHR.iso -RemoveBloatware
  Devices installed from this ISO also lose the apps that Windows brings along and a gaming device does not need, such as
  Copilot, Teams, News and Widgets. "Nightglass.Setup.exe bloatware list" shows all of them.
.EXAMPLE
  .\Build-LaunchrIso.ps1 -CheckIso D:\LAUNCHR.iso
  Checks that an ISO has a working UEFI boot entry. Changes nothing and needs no administrator rights.
.NOTES
  D:\Drivers can hold one subfolder per device. Windows Setup picks the drivers that match.
  A folder named packs next to this script can hold your own sound packs. A pack named after a theme, such as
  "PS4 sounds.launchrsounds", becomes that theme's default on every device that you install.
#>
[CmdletBinding()]
param(
    [string]$WindowsIso,
    [string]$OutputIso,
    [string]$AppFolder,
    [string]$DriverFolder,
    [string]$PackFolder,
    [string]$CheckIso,
    [switch]$RemoveBloatware,
    [string]$UserName = 'Player',
    [string]$Region,
    [string]$Keyboard,
    [string]$TimeZone,
    [string]$WorkFolder = (Join-Path ([IO.Path]::GetTempPath()) 'LaunchrIso')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2
# Not a parameter default: Windows PowerShell 5.1 leaves $PSScriptRoot empty there when a script runs with -File.
if (-not $AppFolder) { $AppFolder = Join-Path $PSScriptRoot 'app' }
if (-not $PackFolder -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'packs'))) { $PackFolder = Join-Path $PSScriptRoot 'packs' }

function New-LaunchrUnattend {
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

function Add-LaunchrToMedia {
    param([string]$Media, [string]$AppFolder, [string]$Unattend, [string]$DriverFolder, [string]$PackFolder, [bool]$RemoveBloatware)
    $payload = [IO.Path]::Combine($Media, 'sources', '$OEM$', '$1', 'LaunchrSetup')
    New-Item -ItemType Directory -Force -Path $payload | Out-Null
    Copy-Item -Path (Join-Path $AppFolder '*') -Destination $payload -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'install.cmd') -Destination $payload
    # install.cmd looks for this file. The apps are removed from the installed Windows, never from the Windows files on the disc.
    if ($RemoveBloatware) { Set-Content -LiteralPath (Join-Path $payload 'remove-bloatware.txt') -Value 'The first start removes the extra apps of Windows.' -Encoding Ascii }
    if ($PackFolder) {
        $packs = @(Get-ChildItem -LiteralPath $PackFolder -File | Where-Object { $_.Extension -in '.launchrsounds', '.ngsounds' })
        if (-not $packs) { throw "No sound packs in $PackFolder." }
        New-Item -ItemType Directory -Force -Path (Join-Path $payload 'packs') | Out-Null
        foreach ($pack in $packs) { Copy-Item -LiteralPath $pack.FullName -Destination (Join-Path $payload 'packs'); Write-Host "Adding $($pack.Name)" }
    }
    # Setup copies $OEM$\$$ into C:\Windows. The answers go straight to Panther, because Setup finds a file in the root of
    # the disc but does not carry it over to the installed Windows unless it has a windowsPE pass. Rufus does the same.
    $windows = [IO.Path]::Combine($Media, 'sources', '$OEM$', '$$')
    $panther = Join-Path $windows 'Panther'
    $scripts = [IO.Path]::Combine($windows, 'Setup', 'Scripts')
    New-Item -ItemType Directory -Force -Path $panther, $scripts | Out-Null
    [IO.File]::WriteAllText((Join-Path $panther 'unattend.xml'), $Unattend, (New-Object Text.UTF8Encoding $false))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SetupComplete.cmd') -Destination $scripts
    if ($DriverFolder) {
        if (-not (Get-ChildItem -LiteralPath $DriverFolder -Recurse -Filter *.inf | Select-Object -First 1)) { throw "No .inf drivers in $DriverFolder. Unpack driver installers first." }
        # Windows Setup searches this folder by name, both while installing and for the installed system.
        $target = Join-Path $Media '$WinPEDriver$'
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Path (Join-Path $DriverFolder '*') -Destination $target -Recurse -Force
    }
}

function Test-Administrator {
    ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-InOneDrive([string]$Path) {
    foreach ($root in $env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial) {
        if ($root -and $Path.StartsWith($root.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { return $true }
    }
    $false
}

# Returns the drive root of the ISO, whether this call mounted it, and the file that is mounted.
function Mount-WindowsIso([string]$Path, [string]$TempFolder) {
    $already = (Get-DiskImage -ImagePath $Path -ErrorAction SilentlyContinue | Select-Object -First 1)
    $mountedHere = -not ($already -and $already.Attached)
    if ($mountedHere) {
        try { Mount-DiskImage -ImagePath $Path -Access ReadOnly | Out-Null }
        catch {
            # Windows cannot mount files that OneDrive keeps online or stores sparsely. A plain local copy works.
            Write-Host "Windows could not open the ISO where it is ($($_.Exception.Message.Trim())). Making a temporary copy"
            New-Item -ItemType Directory -Force -Path $TempFolder | Out-Null
            $copy = Join-Path $TempFolder 'windows.iso'
            $in = [IO.File]::OpenRead($Path)
            try { $out = [IO.File]::Create($copy); try { $in.CopyTo($out, 4MB) } finally { $out.Dispose() } } finally { $in.Dispose() }
            $Path = $copy
            Mount-DiskImage -ImagePath $Path -Access ReadOnly | Out-Null
        }
    }
    # The drive letter can appear a moment after mounting.
    for ($i = 0; $i -lt 20; $i++) {
        $volume = Get-DiskImage -ImagePath $Path | Get-Volume -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($volume -and "$($volume.DriveLetter)" -match '^[A-Za-z]$') { return [pscustomobject]@{ Root = "$($volume.DriveLetter):\"; MountedHere = $mountedHere; Path = $Path } }
        Start-Sleep -Milliseconds 500
    }
    if ($mountedHere) { Dismount-DiskImage -ImagePath $Path | Out-Null }
    throw 'Windows gave the ISO no drive letter. Close other mounted ISOs and try again.'
}

function Assert-WindowsMedia([string]$Root) {
    $wim = 'install.wim', 'install.esd' | ForEach-Object { [IO.Path]::Combine($Root, 'sources', $_) } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $wim) { throw 'This is not a Windows installation ISO.' }
    # Such answers could win over LAUNCHR's. An ISO made by an older version of this script has one too.
    if (Test-Path -LiteralPath (Join-Path $Root 'autounattend.xml')) { throw 'This ISO already has its own setup answers. Use the original Windows ISO from microsoft.com.' }
    $signature = Get-AuthenticodeSignature -LiteralPath (Join-Path $Root 'setup.exe')
    if ("$($signature.Status)" -eq 'NotSigned') { Write-Warning 'setup.exe has no signature inside the file, so its origin could not be checked. Only continue with an ISO from microsoft.com.' }
    elseif ("$($signature.Status)" -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "setup.exe is not signed by Microsoft ($($signature.Status)). Use an unmodified ISO." }
    $info = Get-WindowsImage -ImagePath $wim -Index 1
    if ([Version]"$($info.Version)" -lt [Version]'10.0.22000') { throw "This ISO holds Windows build $($info.Version). LAUNCHR needs Windows 11." }
    if ("$($info.Architecture)" -notin '9', 'x64', 'amd64') { throw "This ISO is for $($info.Architecture) PCs. LAUNCHR needs the 64-bit x86 version." }
    $language = "$(@($info.Languages)[0])" -replace '\s.*$', ''
    if ($language -notmatch '^[A-Za-z]{2,3}(-[A-Za-z0-9]+)+$') { throw "Could not read the language of this ISO (got '$language')." }
    $language
}

function Assert-AppFolder([string]$Folder) {
    foreach ($file in 'Nightglass.Setup.exe', 'Nightglass.Session.exe', 'Nightglass.Launcher.exe', 'Nightglass.Service.exe') {
        if (-not (Test-Path -LiteralPath (Join-Path $Folder $file))) { throw "$file is not in $Folder. Run publish first, or use the packaged release." }
    }
}

# Follows the same trail as the firmware: boot record, boot catalogue, UEFI entry, boot image. Returns the problem, or nothing.
function Get-IsoBootProblem([string]$Path, [string]$ExpectedBootImage) {
    $file = [IO.File]::Open($Path, 'Open', 'Read', 'ReadWrite')
    try {
        function Read-At([long]$Offset, [int]$Count) {
            $buffer = New-Object byte[] $Count
            [void]$file.Seek($Offset, 'Begin')
            $got = 0
            while ($got -lt $Count) { $n = $file.Read($buffer, $got, $Count - $got); if ($n -le 0) { break }; $got += $n }
            , $buffer
        }
        $record = Read-At (17 * 2048) 2048
        if ([Text.Encoding]::ASCII.GetString($record, 0, 30) -notmatch 'CD001.*EL TORITO') { return 'It has no boot record.' }
        $catalog = Read-At ([long][BitConverter]::ToUInt32($record, 71) * 2048) 2048
        if ($catalog[0] -ne 1 -or $catalog[30] -ne 0x55 -or $catalog[31] -ne 0xAA) { return 'Its boot catalogue is damaged.' }
        $platform = $catalog[1]
        $entry = -1
        if ($platform -eq 0xEF) { $entry = 32 }
        for ($i = 64; $entry -lt 0 -and $i -lt 2016 -and $catalog[$i] -in 0x90, 0x91; $i += 32 * (1 + [BitConverter]::ToUInt16($catalog, $i + 2))) { if ($catalog[$i + 1] -eq 0xEF) { $entry = $i + 32 } }
        if ($entry -lt 0) { return 'It has no UEFI boot entry.' }
        if ($catalog[$entry] -ne 0x88) { return 'Its UEFI boot entry is switched off.' }
        $start = [long][BitConverter]::ToUInt32($catalog, $entry + 8) * 2048
        $sector = Read-At $start 512
        if ($sector[510] -ne 0x55 -or $sector[511] -ne 0xAA) { return 'Its UEFI boot image is damaged.' }
        if ($ExpectedBootImage) {
            $expected = [IO.File]::ReadAllBytes($ExpectedBootImage)
            if ([BitConverter]::ToString((Read-At $start $expected.Length)) -ne [BitConverter]::ToString($expected)) { return 'Its UEFI boot image differs from the one in Windows.' }
        }
    }
    finally { $file.Dispose() }
}

function Write-BootableIso([string]$Folder, [string]$Path) {
    $boot = Join-Path $Folder 'efi\microsoft\boot\efisys.bin'
    if (-not (Test-Path -LiteralPath $boot)) { throw 'The Windows ISO has no UEFI boot image.' }
    $oscdimg = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe" -ErrorAction SilentlyContinue
    if ($oscdimg) {
        & $oscdimg.FullName -m -o -u2 -udfver102 -lNIGHTGLASS "-bootdata:1#pEF,e,b$boot" $Folder $Path
        if ($LASTEXITCODE -ne 0) { throw "oscdimg failed with code $LASTEXITCODE." }
        return
    }
    # Without the Windows ADK, use the disc-image writer built into Windows.
    if (-not ('LaunchrIsoWriter' -as [type])) {
        Add-Type -TypeDefinition @'
using System; using System.IO; using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes;
public static class LaunchrIsoWriter {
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
    Write-Host 'Using the disc writer built into Windows'
    $stream = New-Object -ComObject ADODB.Stream
    $image = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
    try {
        $stream.Type = 1; $stream.Open(); $stream.LoadFromFile($boot)
        $options = New-Object -ComObject IMAPI2FS.BootOptions
        $options.AssignBootImage($stream)
        $options.PlatformId = 0xEF; $options.Emulation = 0; $options.Manufacturer = 'Microsoft'
        $image.FileSystemsToCreate = 4      # UDF, because install.wim is larger than 4 GB
        $image.UDFRevision = 0x102
        $image.FreeMediaBlocks = 0          # no disc size limit
        $image.VolumeName = 'NIGHTGLASS'
        $image.BootImageOptions = $options
        $image.Root.AddTree($Folder, $false)
        $result = $image.CreateResultImage()
        [LaunchrIsoWriter]::Save($result.ImageStream, $Path, $result.BlockSize, $result.TotalBlocks)
    }
    finally { $stream.Close(); [void][Runtime.InteropServices.Marshal]::ReleaseComObject($image) }
}

function Invoke-LaunchrIsoBuild {
    if ($env:OS -ne 'Windows_NT') { throw 'Building the ISO needs Windows.' }
    if (-not (Test-Administrator)) { throw 'Open PowerShell as administrator. Reading the Windows image needs it.' }
    if (-not $WindowsIso -or -not (Test-Path -LiteralPath $WindowsIso)) { throw 'Give the path of a Windows 11 ISO with -WindowsIso. Download one from https://www.microsoft.com/software-download/windows11' }
    if (-not $OutputIso) { throw 'Give the path of the new ISO with -OutputIso.' }
    if (Test-Path -LiteralPath $OutputIso) { throw "$OutputIso already exists. Choose another name or delete it first." }
    Assert-AppFolder $AppFolder
    foreach ($file in 'autounattend.template.xml', 'install.cmd', 'SetupComplete.cmd') {
        if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $file))) { throw "$file is missing next to this script. Unzip the whole release into a new folder." }
    }
    $WindowsIso = (Resolve-Path -LiteralPath $WindowsIso).ProviderPath
    $OutputIso = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputIso)
    if (Test-InOneDrive $OutputIso) { Write-Warning 'The new ISO will be inside OneDrive, which will start uploading about 8 GB. A folder such as C:\LAUNCHR avoids that.' }
    $work = Join-Path $WorkFolder ([Guid]::NewGuid().ToString('N'))   # a new folder every time, so nothing of yours is overwritten
    $media = Join-Path $work 'media'
    New-Item -ItemType Directory -Force -Path $media | Out-Null
    $need = (Get-Item -LiteralPath $WindowsIso).Length + 1GB
    $free = (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($media))).AvailableFreeSpace
    if ($free -lt $need) { throw ('{0} needs {1:N0} GB free for temporary files.' -f $media, ($need / 1GB)) }

    $mounted = $null
    try {
        Write-Host 'Reading the Windows ISO'
        $mounted = Mount-WindowsIso $WindowsIso $work
        $language = Assert-WindowsMedia $mounted.Root

        Write-Host 'Copying Windows files'
        # Hidden and system flags of the disc's root would otherwise be put on the new folder.
        robocopy $mounted.Root $media /E /DCOPY:T /A-:RSH /R:2 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copying failed with robocopy code $LASTEXITCODE." }

        Write-Host 'Adding LAUNCHR'
        $unattend = New-LaunchrUnattend -Template (Join-Path $PSScriptRoot 'autounattend.template.xml') -UserName $UserName -Language $language `
            -Region $(if ($Region) { $Region } else { $language }) -Keyboard $(if ($Keyboard) { $Keyboard } else { $language }) -TimeZone $(if ($TimeZone) { $TimeZone } else { (Get-TimeZone).Id })
        Add-LaunchrToMedia -Media $media -AppFolder $AppFolder -Unattend $unattend -DriverFolder $DriverFolder -PackFolder $PackFolder -RemoveBloatware ([bool]$RemoveBloatware)

        Write-Host 'Writing the new ISO. This takes a few minutes'
        try {
            Write-BootableIso $media $OutputIso
            $problem = Get-IsoBootProblem $OutputIso ([IO.Path]::Combine($media, 'efi', 'microsoft', 'boot', 'efisys.bin'))
            if ($problem) { throw "The new ISO would not start. $problem Install the Windows ADK Deployment Tools and run this again." }
        } catch { Remove-Item -LiteralPath $OutputIso -ErrorAction SilentlyContinue; throw }
        Write-Host "Done: $OutputIso ($([Math]::Round((Get-Item -LiteralPath $OutputIso).Length / 1GB, 1)) GB)"
        Write-Host 'Try it in a virtual machine first. The ISO contains Windows, so keep it for your own devices.'
    }
    finally {
        if ($mounted -and $mounted.MountedHere) { Dismount-DiskImage -ImagePath $mounted.Path -ErrorAction SilentlyContinue | Out-Null }
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()   # the disc writer can hold files open
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# Dot-sourcing loads the functions for tests without running a build.
if ($MyInvocation.InvocationName -ne '.') {
    if ($CheckIso) {
        $problem = Get-IsoBootProblem (Resolve-Path -LiteralPath $CheckIso).ProviderPath
        if ($problem) { Write-Host "This ISO will not start on a UEFI PC. $problem"; exit 1 }
        Write-Host 'The UEFI boot entry of this ISO is good.'
    }
    else { Invoke-LaunchrIsoBuild }
}
