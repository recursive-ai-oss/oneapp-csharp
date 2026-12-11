# A person's path through an in-app update on Windows, with a real per-user install and, when a code-signing certificate can be made, an MSIX.
# Run from the repository root in Windows PowerShell:
#   tools\update-proof-windows.ps1 -Step user     oneapp install --unpackaged of version 1, update to version 2 through the app's UI, show the swap
#   tools\update-proof-windows.ps1 -Step msix     MSIX version 1 installed, launched from its Start-menu identity, updated to 2, then everything removed
#       [-Pfx file.pfx -PfxPassword pw]  sign with an existing, already trusted certificate instead of making one
# It removes what it created: the install, the shortcut, the Uninstall entry, the certificate, the packages and its work folder. Needs the .NET SDK.
param(
    [Parameter(Mandatory)][ValidateSet('user', 'msix')][string]$Step,
    [string]$Work = (Join-Path $env:USERPROFILE 'update-proof'),
    # msix step: a .pfx whose subject is CN=OneAppUpdateTest and whose certificate the machine already trusts
    # (LocalMachine\TrustedPeople). When given, the script makes and imports no certificate. Without it, it makes one.
    [string]$Pfx,
    [string]$PfxPassword = 'test'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$appId = 'org.recursiveai.Updatable'
$cli = Join-Path $Work 'cli\oneapp.dll'
$serve = Join-Path $Work 'serve'
$info = Join-Path $Work 'info.json'
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$appId"
New-Item -ItemType Directory -Force -Path $Work, $serve, (Join-Path $Work 'signing'), (Join-Path $Work 'captures') | Out-Null
$feed = Join-Path $root '.nodefeed'
if (Test-Path $feed) { $env:RestoreAdditionalProjectSources = $feed }
$env:ONEAPP_SIGNING_CONFIG = Join-Path $Work 'signing\signing.json'
function Oa { & dotnet $cli @args }
function OaApp { & dotnet $cli @args --app $info }
function Log($m) { Write-Output "== $m" }
function Field($json, $name) { ($json | ConvertFrom-Json).$name }

Log 'build the tool'
dotnet build (Join-Path $root 'src\OneApp.Cli') -c Release -o (Join-Path $Work 'cli') --nologo -v quiet -clp:NoSummary
if ($LASTEXITCODE) { throw "build failed" }
Log 'update key'
$key = (Oa update-key) -join ''
$pub = Field $key 'publicKey'
$port = 20000 + (Get-Random -Maximum 20000)
$env:OneAppUpdateUrl = "http://127.0.0.1:$port/update.json"
$env:OneAppUpdateKey = $pub
$env:OneAppHarness = 'true'
$project = Join-Path $root 'samples\Updatable'

# A small static server for the manifest and the packages.
$server = Start-Job -ArgumentList $serve, $port -ScriptBlock {
    param($dir, $port)
    $l = [System.Net.HttpListener]::new(); $l.Prefixes.Add("http://127.0.0.1:$port/"); $l.Start()
    while ($l.IsListening) {
        $c = $l.GetContext()
        $f = Join-Path $dir ([Uri]::UnescapeDataString($c.Request.Url.AbsolutePath.TrimStart('/')))
        if (Test-Path $f -PathType Leaf) { $b = [IO.File]::ReadAllBytes($f); $c.Response.ContentLength64 = $b.Length; $c.Response.OutputStream.Write($b, 0, $b.Length) } else { $c.Response.StatusCode = 404 }
        $c.Response.Close()
    }
}
Start-Sleep 2

$proofFile = Join-Path $env:USERPROFILE '.updatable-proof'
function StartApp($exe, $pkg) {
    Remove-Item $info -ErrorAction SilentlyContinue
    $env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info; $env:UPDATABLE_AUTOCHECK = '0'
    if ($pkg) {
        # A person starts a packaged app from its Start-menu entry, which activates <family name>!<application id>.
        # The app does not get this script's environment, so it reads its settings from a file in the profile folder (removed at the end).
        Set-Content -Path $proofFile -Value @("ONEAPP_HARNESS=tcp:0", "ONEAPP_HARNESS_INFO=$info", 'UPDATABLE_AUTOCHECK=0')
        $aumid = "$($pkg.PackageFamilyName)!App"
        "activating shell:AppsFolder\$aumid"
        Start-Process explorer.exe "shell:AppsFolder\$aumid"
        for ($i = 0; $i -lt 300 -and -not (Test-Path $info); $i++) { Start-Sleep -Milliseconds 100 }
        if (-not (Test-Path $info)) { throw 'the app did not start from its Start-menu identity' }
        $pidn = (Get-Content $info -Raw | ConvertFrom-Json).pid
        return (Get-Process -Id $pidn)
    }
    $p = Start-Process -FilePath $exe -PassThru
    for ($i = 0; $i -lt 200 -and -not (Test-Path $info); $i++) { Start-Sleep -Milliseconds 100 }
    if (-not (Test-Path $info)) { throw 'the app did not start' }
    $p
}
function UiStep($selector, $state) {
    OaApp click $selector | Out-Null
    for ($i = 0; $i -lt 240; $i++) {
        $u = (OaApp call update) -join ''
        if ((Field $u 'state') -eq $state) { return $u }
        Start-Sleep -Milliseconds 500
    }
    throw "state $state not reached: $u"
}

try {
    if ($Step -eq 'user') {
        Log 'package version 2 (zip of the install folder, signed manifest), install version 1 per user'
        $env:OneAppVersion = '2.0.0'
        Oa package $project --format zip --rid win-x64 --no-aot --update-manifest --output $serve
        $env:OneAppVersion = '1.0.0'
        Oa install $project --unpackaged --no-aot
        $dir = Join-Path $env:LOCALAPPDATA "Programs\$appId"
        $exe = Join-Path $dir 'updatable.exe'
        "install folder: $dir"
        "Apps & features before: DisplayVersion=$((Get-ItemProperty $uninstallKey).DisplayVersion)"
        $p = StartApp $exe
        OaApp wait '#version' --text 'Version 1.0.0' --timeout 30000
        OaApp capture --out (Join-Path $Work 'captures\1-v1-start.png') | Out-Null
        Log 'Check for updates'
        UiStep '#page .row button' 'available'
        OaApp capture --out (Join-Path $Work 'captures\2-available.png') | Out-Null
        Log 'Download'
        UiStep '[data-slot=update-banner] button' 'ready' | Out-Null
        OaApp capture --out (Join-Path $Work 'captures\3-ready.png') | Out-Null
        Log 'Restart (watching for the helper)'
        $oldPid = $p.Id
        OaApp click '[data-slot=update-banner] button' | Out-Null
        $helperSeen = $null
        for ($i = 0; $i -lt 300; $i++) {
            $h = Get-CimInstance Win32_Process -Filter "Name='updatable.exe'" | Where-Object { $_.ExecutablePath -like '*oneapp-update-helper-*' }
            if ($h) { $helperSeen = "helper process $($h.ProcessId) from $($h.ExecutablePath) args: $($h.CommandLine)"; break }
            Start-Sleep -Milliseconds 50
        }
        $helperSeen
        for ($i = 0; $i -lt 200 -and (Get-Process -Id $oldPid -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
        "old process $oldPid ended: $(-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue))"
        $newPid = $null
        for ($i = 0; $i -lt 300; $i++) {
            if (Test-Path $info) { $n = (Get-Content $info -Raw | ConvertFrom-Json).pid; if ($n -and $n -ne $oldPid) { $newPid = $n; break } }
            Start-Sleep -Milliseconds 200
        }
        if (-not $newPid) { throw 'the new version did not start' }
        "new process $newPid, image $((Get-Process -Id $newPid).Path)"
        OaApp wait '#version' --text 'Version 2.0.0' --timeout 30000
        OaApp capture --out (Join-Path $Work 'captures\4-v2-running.png') | Out-Null
        OaApp call update
        "Apps & features after: DisplayVersion=$((Get-ItemProperty $uninstallKey).DisplayVersion)"
        "install folder after: $(@(Get-ChildItem $dir).Count) files, program $((Get-Item $exe).VersionInfo.FileVersion), uninstaller present: $(Test-Path (Join-Path $dir 'uninstall.ps1'))"
        Start-Sleep 8
        "leftover .old / .update folders: $(@(Get-ChildItem (Split-Path $dir) | Where-Object { $_.Name -in "$appId.old", "$appId.update" }).Count)"
        OaApp call quit | Out-Null
    }
    else {
        function Counts { "certificates named OneAppUpdateTest: user My=$(@(Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -eq 'CN=OneAppUpdateTest').Count) user TrustedPeople=$(@(Get-ChildItem Cert:\CurrentUser\TrustedPeople | Where-Object Subject -eq 'CN=OneAppUpdateTest').Count) machine TrustedPeople=$(@(Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=OneAppUpdateTest').Count); packages=$(@(Get-AppxPackage -Name $appId).Count)" }
        "before: $(Counts)"
        $thumb = $null
        if ($Pfx) {
            Log "signing with the given certificate $Pfx (nothing is imported or created)"
            $pfx = $Pfx
            $env:ONEAPP_WINDOWS_CERT_PASSWORD = $PfxPassword
            $trusted = @(Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=OneAppUpdateTest').Count
            if (-not $trusted) { throw 'the machine does not trust CN=OneAppUpdateTest in LocalMachine\TrustedPeople' }
        }
        else {
        Log 'self-signed test certificate: current user key, trusted for the run in the machine store (removed at the end)'
        $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=OneAppUpdateTest' -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddDays(2)
        $thumb = $cert.Thumbprint
        "certificate $thumb"
        $pfx = Join-Path $Work 'test.pfx'
        $pw = ConvertTo-SecureString 'test' -AsPlainText -Force
        Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $pw | Out-Null
        $cer = Join-Path $Work 'test.cer'
        Export-Certificate -Cert $cert -FilePath $cer | Out-Null
        try { Import-Certificate -FilePath $cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null } catch { Remove-Item "Cert:\CurrentUser\My\$thumb" -ErrorAction SilentlyContinue; "after: $(Counts)"; throw "Windows needs the certificate in LocalMachine\TrustedPeople for a sideloaded package and this account is not an administrator: $($_.Exception.Message)" }
        $env:ONEAPP_WINDOWS_CERT_PASSWORD = 'test'
        }
        try {
            Log 'package versions 1 and 2'
            $env:OneAppVersion = '1.0.0'
            $v1 = Join-Path $Work 'v1'; New-Item -ItemType Directory -Force $v1 | Out-Null
            Oa package $project --format msix --cert $pfx --output $v1
            $env:OneAppVersion = '2.0.0'
            Oa package $project --format msix --cert $pfx --update-manifest --output $serve
            Log 'install version 1 with oneapp install'
            $env:OneAppVersion = '1.0.0'
            Oa install $project --cert $pfx
            if ($LASTEXITCODE) { throw "oneapp install failed" }
            $pkg = Get-AppxPackage -Name $appId
            "installed: $($pkg.PackageFullName) version $($pkg.Version)"
            $p = StartApp $null $pkg
            OaApp wait '#version' --text 'Version 1.0.0' --timeout 30000
            Log 'Check, Download, Restart'
            OaApp capture --out (Join-Path $Work 'captures\m1-v1-start.png') | Out-Null
            UiStep '#page .row button' 'available' | Out-Null
            OaApp capture --out (Join-Path $Work 'captures\m2-available.png') | Out-Null
            UiStep '[data-slot=update-banner] button' 'ready' | Out-Null
            OaApp capture --out (Join-Path $Work 'captures\m3-ready.png') | Out-Null
            OaApp call update
            $oldPid = $p.Id
            OaApp click '[data-slot=update-banner] button' | Out-Null
            $v2 = $null
            for ($i = 0; $i -lt 240; $i++) {
                $pk = Get-AppxPackage -Name $appId
                if ($pk.Version -like '2.0.0*') { $v2 = $pk; break }
                Start-Sleep -Milliseconds 500
            }
            if (-not $v2) { throw 'the package was not updated' }
            "after the update: $($v2.PackageFullName) version $($v2.Version)"
            $dataFile = Join-Path $env:LOCALAPPDATA "Packages\$($v2.PackageFamilyName)\LocalCache\Local\$appId\starts.log"
            $newPid = $null
            for ($i = 0; $i -lt 300; $i++) {
                if (Test-Path $info) { $n = (Get-Content $info -Raw | ConvertFrom-Json).pid; if ($n -and $n -ne $oldPid) { $newPid = $n; break } }
                Start-Sleep -Milliseconds 200
            }
            if (-not $newPid) { throw 'the new version did not start' }
            "old process $oldPid ended: $(-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)); new process $newPid"
            OaApp wait '#version' --text 'Version 2.0.0' --timeout 30000
            OaApp capture --out (Join-Path $Work 'captures\m4-v2-running.png') | Out-Null
            Start-Sleep 2
            $run = Get-Process updatable -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*$($v2.PackageFullName)*" }
            "new version running: $(@($run).Count -gt 0) ($(@($run | ForEach-Object { $_.Path }) -join '; '))"
            "data file $dataFile : $(if (Test-Path $dataFile) { (Get-Content $dataFile) -join ' | ' } else { 'MISSING' })"
            $familyDir = Join-Path $env:LOCALAPPDATA "Packages\$($v2.PackageFamilyName)"
        }
        finally {
            Get-Process updatable -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '*WindowsApps*' } | Stop-Process -Force
            Oa uninstall $appId
            "after oneapp uninstall: packages=$(@(Get-AppxPackage -Name $appId).Count), package data folder exists=$(if ($familyDir) { Test-Path $familyDir } else { 'n/a' })"
            Get-AppxPackage -Name $appId | Remove-AppxPackage
            if ($thumb) {
                Remove-Item "Cert:\LocalMachine\TrustedPeople\$thumb" -ErrorAction SilentlyContinue
                Remove-Item "Cert:\CurrentUser\TrustedPeople\$thumb" -ErrorAction SilentlyContinue
                Remove-Item "Cert:\CurrentUser\My\$thumb" -ErrorAction SilentlyContinue
            }
            "after: $(Counts)"
        }
    }
}
finally {
    Remove-Item $proofFile -ErrorAction SilentlyContinue
    Get-Process updatable -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*Programs\$appId*" } | Stop-Process -Force
    Stop-Job $server -ErrorAction SilentlyContinue; Remove-Job $server -Force -ErrorAction SilentlyContinue
    if ($Step -eq 'user') {
        Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Programs') -ErrorAction SilentlyContinue | Where-Object { $_.Name -in "$appId.old", "$appId.update" } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        Get-ChildItem $env:TEMP -Filter 'oneapp-update-helper-*' -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        Oa uninstall $appId; "after uninstall: install folder exists = $(Test-Path (Join-Path $env:LOCALAPPDATA "Programs\$appId")), Uninstall entry exists = $(Test-Path $uninstallKey)" }
}
