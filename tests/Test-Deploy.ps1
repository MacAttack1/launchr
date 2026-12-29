# Runs on any PowerShell 7. Covers everything in the builder that does not need Windows.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
. (Join-Path $repo 'deploy/Build-VelaIso.ps1')
$failed = 0
function Check($name, [scriptblock]$test) { try { if (-not (& $test)) { throw 'returned false' }; "ok    $name" } catch { "FAIL  ${name}: $_"; $script:failed++ } }
function Throws([scriptblock]$s) { try { & $s | Out-Null; $false } catch { $true } }
$template = Join-Path $repo 'deploy/autounattend.template.xml'
$good = @{ Template = $template; UserName = 'Player'; Language = 'en-US'; Region = 'en-GB'; Keyboard = 'en-GB'; TimeZone = 'GMT Standard Time' }
$xml = [xml](New-VelaUnattend @good)
$ns = @{ u = 'urn:schemas-microsoft-com:unattend' }

Check 'no placeholders are left' { (New-VelaUnattend @good) -notmatch '\{\{' }
Check 'no windowsPE pass, so the disk is always chosen by hand' { -not (Select-Xml $xml -XPath "//u:settings[@pass='windowsPE']" -Namespace $ns) }
Check 'specialize command fits the 259 character limit' { (Select-Xml $xml -XPath '//u:RunSynchronousCommand/u:Path' -Namespace $ns).Node.InnerText.Length -le 259 }
Check 'account and automatic sign-in match' { (Select-Xml $xml -XPath '//u:LocalAccount/u:Name' -Namespace $ns).Node.InnerText -eq (Select-Xml $xml -XPath '//u:AutoLogon/u:Username' -Namespace $ns).Node.InnerText }
Check 'special characters are escaped' { $a = $good.Clone(); $a.UserName = "Tom & Jo"; ([xml](New-VelaUnattend @a)).OuterXml -match 'Tom &amp; Jo' }
foreach ($bad in 'a/b', 'Administrator', '', 'name.', ('x' * 21)) { Check "account name '$bad' is refused" { $a = $good.Clone(); $a.UserName = $bad; Throws { New-VelaUnattend @a } } }

$temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
try {
    $app = New-Item -ItemType Directory "$temp/app/sub"; $media = New-Item -ItemType Directory "$temp/media/sources"; $drivers = New-Item -ItemType Directory "$temp/drivers/ally"
    Check 'incomplete app folder is refused' { Throws { Assert-AppFolder "$temp/app" } }
    'Setup', 'Session', 'Launcher', 'Service' | ForEach-Object { Set-Content "$temp/app/Vela.$_.exe" x }; Set-Content "$temp/app/sub/a.dll" x
    Check 'complete app folder is accepted' { Assert-AppFolder "$temp/app"; $true }
    Check 'driver folder without drivers is refused' { Throws { Add-VelaToMedia "$temp/media" "$temp/app" '<x/>' "$temp/drivers" } }
    Set-Content "$temp/drivers/ally/wifi.inf" x
    Add-VelaToMedia "$temp/media" "$temp/app" '<x/>' "$temp/drivers"
    Check 'files land where Setup and the fallback look' { (Test-Path -LiteralPath "$temp/media/sources/`$OEM`$/`$1/VelaSetup/sub/a.dll") -and (Test-Path -LiteralPath "$temp/media/`$WinPEDriver`$/ally/wifi.inf") }
    Check 'answer file has no byte order mark' { [IO.File]::ReadAllBytes("$temp/media/autounattend.xml")[0] -eq 0x3C }
}
finally { Remove-Item $temp -Recurse -Force }
if ($failed) { "$failed failed"; exit 1 } else { 'All deployment checks passed' }
