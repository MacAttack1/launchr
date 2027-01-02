# Runs on any PowerShell 7. Covers everything in the builder that does not need Windows.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
. (Join-Path $repo 'deploy/Build-LaunchrIso.ps1')
$failed = 0
function Check($name, [scriptblock]$test) { try { if (-not (& $test)) { throw 'returned false' }; "ok    $name" } catch { "FAIL  ${name}: $_"; $script:failed++ } }
function Throws([scriptblock]$s, [string]$Because = '') { try { & $s | Out-Null; $false } catch { if ("$_" -notmatch $Because) { throw "wrong error: $_" }; $true } }
$template = Join-Path $repo 'deploy/autounattend.template.xml'
$good = @{ Template = $template; UserName = 'Player'; Language = 'en-US'; Region = 'en-GB'; Keyboard = 'en-GB'; TimeZone = 'GMT Standard Time' }
$xml = [xml](New-LaunchrUnattend @good)
$ns = @{ u = 'urn:schemas-microsoft-com:unattend' }

Check 'no placeholders are left' { (New-LaunchrUnattend @good) -notmatch '\{\{' }
Check 'no windowsPE pass, so the disk is always chosen by hand' { -not (Select-Xml $xml -XPath "//u:settings[@pass='windowsPE']" -Namespace $ns) }
Check 'only passes are used that Windows reads from the Panther folder' { (@(Select-Xml $xml -XPath '//u:settings/@pass' -Namespace $ns).Node.Value -join ',') -eq 'specialize,oobeSystem' }
Check 'firmware updates wait, and only those' { $c = @(Select-Xml $xml -XPath '//u:RunSynchronousCommand/u:Path' -Namespace $ns).Node.InnerText; $c.Count -eq 3 -and $c[0] -match 'DenyDeviceClasses" /v 1 /t REG_SZ /d \{f2e7dd72-6468-4e36-b6f1-6488f42c1b52\} /f$' -and -not ($c | Where-Object { $_.Length -gt 259 }) }
Check 'first sign-in runs the installer script' { (Select-Xml $xml -XPath '//u:FirstLogonCommands//u:CommandLine' -Namespace $ns).Node.InnerText -eq 'cmd /c C:\LaunchrSetup\install.cmd auto' }
Check 'account and automatic sign-in match' { (Select-Xml $xml -XPath '//u:LocalAccount/u:Name' -Namespace $ns).Node.InnerText -eq (Select-Xml $xml -XPath '//u:AutoLogon/u:Username' -Namespace $ns).Node.InnerText }
Check 'special characters are escaped' { $a = $good.Clone(); $a.UserName = "Tom & Jo"; ([xml](New-LaunchrUnattend @a)).OuterXml -match 'Tom &amp; Jo' }
foreach ($bad in 'a/b', 'Administrator', '', 'name.', ('x' * 21)) { Check "account name '$bad' is refused" { $a = $good.Clone(); $a.UserName = $bad; Throws { New-LaunchrUnattend @a } } }

$temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
try {
    $app = New-Item -ItemType Directory "$temp/app/sub"; $media = New-Item -ItemType Directory "$temp/media/sources"; $drivers = New-Item -ItemType Directory "$temp/drivers/ally"
    Check 'incomplete app folder is refused' { Throws { Assert-AppFolder "$temp/app" } }
    'Setup', 'Session', 'Launcher', 'Service' | ForEach-Object { Set-Content "$temp/app/Nightglass.$_.exe" x }; Set-Content "$temp/app/sub/a.dll" x
    Check 'complete app folder is accepted' { Assert-AppFolder "$temp/app"; $true }
    Check 'driver folder without drivers is refused' { Throws { Add-LaunchrToMedia "$temp/media" "$temp/app" '<x/>' "$temp/drivers" } }
    Set-Content "$temp/drivers/ally/wifi.inf" x
    Add-LaunchrToMedia "$temp/media" "$temp/app" '<x/>' "$temp/drivers"
    $packs = New-Item -ItemType Directory "$temp/packs"
    Check 'pack folder without packs is refused' { Throws { Add-LaunchrToMedia "$temp/media" "$temp/app" '<x/>' '' "$packs" } 'No sound packs' }
    Set-Content "$packs/PS4 sounds.launchrsounds" x; Set-Content "$packs/notes.txt" x; Add-LaunchrToMedia "$temp/media" "$temp/app" '<x/>' '' "$packs"
    Check 'own sound packs land beside the setup files' { @(Get-ChildItem -LiteralPath "$temp/media/sources/`$OEM`$/`$1/LaunchrSetup/packs").Name -eq 'PS4 sounds.launchrsounds' }
    $flag = "$temp/media/sources/`$OEM`$/`$1/LaunchrSetup/remove-bloatware.txt"
    Check 'extra apps stay unless asked otherwise' { $before = Test-Path -LiteralPath $flag; Add-LaunchrToMedia "$temp/media" "$temp/app" '<x/>' -RemoveBloatware $true; -not $before -and (Test-Path -LiteralPath $flag) -and [IO.File]::ReadAllText((Join-Path $repo 'deploy/install.cmd')).Contains('remove-bloatware.txt') }
    Check 'files land where Setup and the fallback look' { (Test-Path -LiteralPath "$temp/media/sources/`$OEM`$/`$1/LaunchrSetup/sub/a.dll") -and (Test-Path -LiteralPath "$temp/media/`$WinPEDriver`$/ally/wifi.inf") }
    $answers = "$temp/media/sources/`$OEM`$/`$`$/Panther/unattend.xml"
    # In the root of the disc, Windows Setup drops an answer file that has no windowsPE pass (seen on build 26300).
    Check 'answer file goes to the installed Windows, not the disc root' { (Test-Path -LiteralPath $answers) -and -not (Test-Path "$temp/media/autounattend.xml") }
    Check 'answer file has no byte order mark' { [IO.File]::ReadAllBytes($answers)[0] -eq 0x3C }
    Check 'fallback installer is on the disc' { (Test-Path -LiteralPath "$temp/media/sources/`$OEM`$/`$1/LaunchrSetup/install.cmd") -and (Test-Path -LiteralPath "$temp/media/sources/`$OEM`$/`$`$/Setup/Scripts/SetupComplete.cmd") }
    Check 'command scripts have Windows line endings' { -not ('install.cmd', 'SetupComplete.cmd' | Where-Object { [IO.File]::ReadAllText((Join-Path $repo "deploy/$_")) -match '(?<!\r)\n' }) }
}
finally { Remove-Item $temp -Recurse -Force }

# --- Windows PowerShell 5.1 ---
$script = Join-Path $repo 'deploy/Build-LaunchrIso.ps1'
$ast = [Management.Automation.Language.Parser]::ParseFile($script, [ref]$null, [ref]$null)
Check 'no parameter default uses $PSScriptRoot, which 5.1 leaves empty there' { $ast.ParamBlock.Extent.Text -notmatch 'PSScriptRoot|PSCommandPath|MyInvocation' }
Check 'script is plain ASCII, because 5.1 misreads other encodings' { -not ([IO.File]::ReadAllBytes($script) | Where-Object { $_ -gt 127 }) }

# --- The whole build, with stand-ins for the steps that need Windows ---
$temp = Join-Path ([IO.Path]::GetTempPath()) "nightglass $([Guid]::NewGuid())"
try {
    New-Item -ItemType Directory "$temp/disc/sources", "$temp/app", "$temp/out" | Out-Null
    Set-Content "$temp/disc/sources/install.wim" x; Set-Content "$temp/disc/setup.exe" x; Set-Content "$temp/win.iso" x
    'Setup', 'Session', 'Launcher', 'Service' | ForEach-Object { Set-Content "$temp/app/Nightglass.$_.exe" x }
    $env:OS = 'Windows_NT'
    $state = @{ Dismounted = 0; Media = $null; MountFails = 0; Mounted = $false; MountedPath = $null; Signature = 'Valid'; Arch = 9; WriteFails = $false }
    function Test-Administrator { $true }
    function Get-DiskImage { param($ImagePath, $ErrorAction) [pscustomobject]@{ Attached = $state.Mounted } }
    function Mount-DiskImage { param($ImagePath, $Access) if ($state.MountFails-- -gt 0) { throw 'cannot mount' }; $state.MountedPath = $ImagePath }
    function Dismount-DiskImage { param($ImagePath, $ErrorAction) $state.Dismounted++ }
    function Get-Volume { param([Parameter(ValueFromPipeline)]$i) process { [pscustomobject]@{ DriveLetter = [char]'E' } } }
    function Get-AuthenticodeSignature { param($LiteralPath) [pscustomobject]@{ Status = $state.Signature; SignerCertificate = [pscustomobject]@{ Subject = 'CN=Microsoft Windows, O=Microsoft Corporation, C=US' } } }
    function Get-WindowsImage { param($ImagePath, $Index) [pscustomobject]@{ Version = '10.0.26300.9457'; Architecture = $state.Arch; Languages = @('en-US (Default)') } }
    function robocopy { Copy-Item "$temp/disc/*" $args[1] -Recurse; $global:LASTEXITCODE = 1 }
    function Write-BootableIso($Folder, $Path) { Set-Content $Path iso; if ($state.WriteFails) { throw 'disc writer failed' }; $state.Media = @(Get-ChildItem $Folder -Recurse -Force -File | ForEach-Object Name) }
    # The mounted disc has a drive letter only on Windows, so point the media checks at the folder.
    $realMedia = ${function:Assert-WindowsMedia}
    function Assert-WindowsMedia([string]$Root) { if ($Root -ne 'E:\') { throw "root was $Root" }; & $realMedia "$temp/disc" }
    $realProblem = ${function:Get-IsoBootProblem}
    function Get-IsoBootProblem($Path, $Expected) { $state.Problem }
    $state.Problem = $null
    $WindowsIso = "$temp/win.iso"; $AppFolder = "$temp/app"; $DriverFolder = ''; $PackFolder = ''; $WorkFolder = "$temp/work"; $TimeZone = 'UTC'
    function Build($name) { $script:OutputIso = "$temp/out/$name.iso"; Invoke-LaunchrIsoBuild *> $null }
    function Clean { -not (Get-ChildItem "$temp/work" -ErrorAction SilentlyContinue) }

    Check 'full build writes an ISO holding Windows, LAUNCHR and the answers' { Build a; (Test-Path "$temp/out/a.iso") -and -not ('install.wim', 'Nightglass.Setup.exe', 'unattend.xml', 'install.cmd' | Where-Object { $_ -notin $state.Media }) }
    Check 'temporary files are removed and the ISO is dismounted' { (Clean) -and $state.Dismounted -eq 1 }
    Check 'an existing output file is never overwritten' { (Throws { Build a } 'already exists') -and (Get-Content "$temp/out/a.iso") -eq 'iso' }
    Check 'an ISO that cannot be mounted in place is copied first' { $state.MountFails = 1; Build b; $state.MountedPath -like '*windows.iso' -and (Clean) }
    Check 'an ISO you had already mounted stays mounted' { $state.Mounted = $true; $n = $state.Dismounted; Build c; $state.Mounted = $false; $state.Dismounted -eq $n }
    Check 'x64 as text is accepted' { $state.Arch = 'x64'; Build d; $true }
    Check 'ARM ISO is refused' { $state.Arch = 12; $t = Throws { Build e } '64-bit x86'; $state.Arch = 9; $t -and (Clean) }
    Check 'an ISO that already has setup answers is refused' { Set-Content "$temp/disc/autounattend.xml" x; $t = Throws { Build j } 'original Windows ISO'; Remove-Item "$temp/disc/autounattend.xml"; $t }
    Check 'tampered setup.exe is refused' { $state.Signature = 'HashMismatch'; $t = Throws { Build f } 'not signed by Microsoft'; $state.Signature = 'NotSigned'; Build g; $state.Signature = 'Valid'; $t }
    Check 'a failed write leaves no broken ISO behind' { $state.WriteFails = $true; $t = Throws { Build h } 'disc writer failed'; $state.WriteFails = $false; $t -and -not (Test-Path "$temp/out/h.iso") -and (Clean) }
    Check 'an ISO that would not start is refused and removed' { $state.Problem = 'It has no boot record.'; $t = Throws { Build i } 'would not start'; $state.Problem = $null; $t -and -not (Test-Path "$temp/out/i.iso") }
    if (Get-Command xorriso -ErrorAction SilentlyContinue) {
        $tree = New-Item -ItemType Directory "$temp/tree"; $efi = New-Object byte[] 1474560; $efi[0] = 0xEB; $efi[510] = 0x55; $efi[511] = 0xAA; $efi[900000] = 7
        [IO.File]::WriteAllBytes("$tree/efi.bin", $efi); [IO.File]::WriteAllBytes("$tree/bios.bin", $efi[0..4095]); [IO.File]::WriteAllBytes("$temp/other.bin", (New-Object byte[] 1474560))
        function Iso($name, $options) { & xorriso -as mkisofs -quiet -o "$temp/$name" @options "$tree" 2>$null; "$temp/$name" }
        Check 'UEFI-only disc is good' { -not (& $realProblem (Iso 1.iso ('-e', 'efi.bin', '-no-emul-boot')) "$tree/efi.bin") }
        Check 'BIOS and UEFI disc, like the original Windows ISO, is good' { -not (& $realProblem (Iso 2.iso ('-b', 'bios.bin', '-no-emul-boot', '-eltorito-alt-boot', '-e', 'efi.bin', '-no-emul-boot')) "$tree/efi.bin") }
        Check 'BIOS-only disc is reported' { (& $realProblem (Iso 3.iso ('-b', 'bios.bin', '-no-emul-boot'))) -match 'no UEFI' }
        Check 'disc without boot data is reported' { (& $realProblem (Iso 4.iso @())) -match 'no boot record' }
        Check 'wrong boot image is reported' { (& $realProblem "$temp/1.iso" "$temp/other.bin") -match 'differs' }
    }
    Check 'OneDrive paths are recognised' { $env:OneDrive = Join-Path $temp One; (Test-InOneDrive (Join-Path $env:OneDrive x.iso)) -and -not (Test-InOneDrive (Join-Path $temp OneMore x.iso)) }
}
finally { Remove-Item $temp -Recurse -Force }
if ($failed) { "$failed failed"; exit 1 } else { 'All deployment checks passed' }
