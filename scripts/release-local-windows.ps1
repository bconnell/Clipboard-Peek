#requires -Version 5.1
# Native candidate gate; build the exact committed snapshot, never the dirty checkout.
[CmdletBinding()]
param([string]$RepoRoot = '', [string]$OutputDirectory = (Join-Path $HOME 'Downloads'))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Assert-True([bool]$Condition,[string]$Message) { if (-not $Condition) { throw $Message } }
function SafePath([string]$Path) {
    $dir = [IO.Path]::GetFullPath($Path)
    while ($dir) {
        if (Test-Path -LiteralPath $dir) {
            Assert-True (-not ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) 'Reparse point refused.'
        }
        $parent = [IO.Directory]::GetParent($dir)
        if ($null -eq $parent) { break }
        $dir = $parent.FullName
    }
}
function EncodeArgument([AllowEmptyString()][string]$Value) {
    if ($Value.Length -eq 0) { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    $sb = New-Object Text.StringBuilder
    [void]$sb.Append('"')
    $slashes = 0
    foreach ($character in $Value.ToCharArray()) {
        if ($character -eq '\') { $slashes++; continue }
        if ($character -eq '"') {
            [void]$sb.Append(('\' * (2 * $slashes + 1))); [void]$sb.Append('"'); $slashes = 0; continue
        }
        if ($slashes -gt 0) { [void]$sb.Append(('\' * $slashes)); $slashes = 0 }
        [void]$sb.Append($character)
    }
    if ($slashes -gt 0) { [void]$sb.Append(('\' * (2 * $slashes))) }
    [void]$sb.Append('"')
    $sb.ToString()
}
function RunNative([string]$Label,[string]$Executable,[string[]]$Arguments,[string]$Directory,[int]$TimeoutSeconds = 900) {
    $stdout = Join-Path $logs "$Label.stdout.txt"
    $stderr = Join-Path $logs "$Label.stderr.txt"
    $line = [string]::Join(' ',[string[]]@($Arguments | ForEach-Object { EncodeArgument ([string]$_) }))
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Write-Host "[RUN] $Label"
    $process = Start-Process -FilePath $Executable -ArgumentList $line -WorkingDirectory $Directory -NoNewWindow -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $started = $null
    if (-not $process.HasExited) { try { $started = $process.StartTime } catch { } }
    $last = 0
    try {
        while (-not $process.WaitForExit(1000)) {
            $size = (Get-Item -LiteralPath $stdout).Length + (Get-Item -LiteralPath $stderr).Length
            if ($size -gt 32MB) { throw "$Label generated more than 32 MiB of evidence logs; stopped owned process." }
            if ($clock.Elapsed.TotalSeconds -ge $TimeoutSeconds) { throw "$Label exceeded its $TimeoutSeconds second execution budget." }
            if ($clock.Elapsed.TotalSeconds -ge $last + 10) { $last = [int]$clock.Elapsed.TotalSeconds; Write-Host "  $Label running $last s" }
        }
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) {
            Write-Host ([string]::Join([Environment]::NewLine, [string[]]@(Get-Content -LiteralPath $stderr -Tail 12)))
            throw "$Label failed ($($process.ExitCode)); see the evidence ZIP."
        }
        Write-Host "[PASS] $Label ($([math]::Round($clock.Elapsed.TotalSeconds,1)) s)"
        [IO.File]::ReadAllText($stdout,[Text.Encoding]::UTF8)
    } finally {
        if (-not $process.HasExited) {
            # The .NET build uses isolated build servers. Never kill by process name.
            if ($PSVersionTable.PSVersion.Major -ge 7) {
                try { $process.Kill($true) } catch { Write-Warning 'Owned process tree could not be terminated.' }
            } else {
                $current = Get-Process -Id $process.Id -ErrorAction SilentlyContinue
                if ($null -ne $current -and $null -ne $started -and $current.StartTime -eq $started -and -not $process.HasExited) {
                    & taskkill.exe /PID $process.Id /T /F | Out-Null
                }
            }
            [void]$process.WaitForExit(5000)
        }
        $process.Dispose()
    }
}
function PublishZip([string]$Directory,[string]$Destination) {
    SafePath $Destination
    $prior = if (Test-Path -LiteralPath $Destination -PathType Leaf) { (Get-FileHash -LiteralPath $Destination).Hash } else { 'ABSENT' }
    $pending = Join-Path $OutputDirectory ('.ClipboardPeek-' + [guid]::NewGuid().ToString('N') + '.zip')
    try {
        $prefix = [IO.Path]::GetFullPath($Directory).TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
        $files = @(Get-ChildItem -LiteralPath $Directory -File -Recurse)
        [IO.Compression.ZipFile]::CreateFromDirectory($Directory,$pending)
        $archive = [IO.Compression.ZipFile]::OpenRead($pending)
        try {
            Assert-True (@($archive.Entries | Where-Object {$_.Name}).Count -eq $files.Count) 'Archive inventory differs.'
            foreach ($file in $files) {
                $name = $file.FullName.Substring($prefix.Length).Replace('\','/')
                $entry = $archive.GetEntry($name)
                Assert-True ($null -ne $entry -and $entry.Length -eq $file.Length) "Archive entry missing: $name"
                $stream = $entry.Open()
                try { $sha = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                finally { $stream.Dispose() }
                Assert-True ($sha -eq (Get-FileHash -LiteralPath $file.FullName).Hash) "Archive entry mismatch: $name"
            }
        } finally { $archive.Dispose() }
        $now = if (Test-Path -LiteralPath $Destination -PathType Leaf) { (Get-FileHash -LiteralPath $Destination).Hash } else { 'ABSENT' }
        Assert-True ($now -eq $prior) 'Destination changed during validation.'
        $hash = (Get-FileHash -LiteralPath $pending).Hash
        $backup = $null
        if ($prior -eq 'ABSENT') { [IO.File]::Move($pending,$Destination) }
        else {
            # PowerShell can bind a null backup path as an empty string.
            # Keep a real owned backup until the replacement and prior bytes
            # independently verify; never delete the previous evidence first.
            $backup = Join-Path $OutputDirectory ('.ClipboardPeek-previous-' + [guid]::NewGuid().ToString('N') + '.zip')
            [IO.File]::Replace($pending,$Destination,$backup)
        }
        if ((Get-FileHash -LiteralPath $Destination).Hash -ne $hash) {
            if ($backup) { Write-Warning "Previous archive preserved: $backup" }
            throw 'Published archive digest differs.'
        }
        if ($backup) {
            if ((Get-FileHash -LiteralPath $backup).Hash -ne $prior) {
                Write-Warning "Previous archive backup retained: $backup"
                throw 'Prior archive backup digest differs.'
            }
            Remove-Item -LiteralPath $backup -Force
        }
        Write-Host "Archive: $Destination"
        Write-Host "SHA256: $hash"
    } finally { if (Test-Path -LiteralPath $pending -PathType Leaf) { Remove-Item -LiteralPath $pending -Force } }
}

Assert-True ($env:OS -eq 'Windows_NT') 'Windows x64 native host required.'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Join-Path $PSScriptRoot '..'
    if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot 'src/ClipboardPeek/ClipboardPeek.csproj'))) {
        $RepoRoot = Join-Path $HOME 'source/repos/Clipboard-Peek'
    }
}
$root = [IO.Path]::GetFullPath($RepoRoot)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
SafePath $root
SafePath $OutputDirectory
Assert-True (Test-Path -LiteralPath $OutputDirectory -PathType Container) 'Output directory unavailable.'
$git = (Get-Command git.exe -CommandType Application | Select-Object -First 1).Source
$dotnet = (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
$stage = Join-Path ([IO.Path]::GetTempPath()) ('ClipboardPeek-gate-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $stage 'source'
$logs = Join-Path $stage 'evidence'
$publish = Join-Path $stage 'publish'
$package = Join-Path $stage 'package'
[void][IO.Directory]::CreateDirectory($stage)
[void][IO.Directory]::CreateDirectory($logs)
$success = $false
$previousEnvironment=@{}
foreach ($name in @('DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO','GIT_OPTIONAL_LOCKS','GIT_TERMINAL_PROMPT')) {
    $previousEnvironment[$name]=[Environment]::GetEnvironmentVariable($name,'Process')
}
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    $env:DOTNET_NOLOGO='1'
    $env:GIT_OPTIONAL_LOCKS='0'
    $env:GIT_TERMINAL_PROMPT='0'
    $top = [string](RunNative 'repository' $git @('--no-pager','rev-parse','--show-toplevel') $root 30)
    Assert-True ([IO.Path]::GetFullPath($top.Trim()) -eq $root) 'Wrong repository root.'
    $sha = ([string](RunNative 'commit' $git @('--no-pager','rev-parse','HEAD') $root 30)).Trim()
    Assert-True ($sha -match '^[a-f0-9]{40}$') 'Invalid commit identity.'
    $sourceZip = Join-Path $stage 'source.zip'
    $null = RunNative 'snapshot' $git @('--no-pager','archive','--format=zip','--output',$sourceZip,$sha) $root 60
    [IO.Compression.ZipFile]::ExtractToDirectory($sourceZip,$source)
    $app = 'src/ClipboardPeek/ClipboardPeek.csproj'; $tests = 'tests/ClipboardPeek.Core.Tests/ClipboardPeek.Core.Tests.csproj'
    Assert-True (Test-Path -LiteralPath (Join-Path $source $app) -PathType Leaf) 'Snapshot lacks project.'
    $sdk = ([string](RunNative 'sdk' $dotnet @('--version') $source 30)).Trim()
    $inventory = Get-Content -LiteralPath (Join-Path $source 'licenses/portable-dependencies.json') -Raw | ConvertFrom-Json
    Assert-True ($sdk -eq $inventory.sdkVersion) 'SDK differs from reviewed portable dependency inventory; no install performed.'
    Write-Host "Snapshot $sha; SDK $sdk. Existing checkout and NuGet cache preserved."
    try { $os = Get-CimInstance Win32_OperatingSystem; Write-Host "Available physical RAM: $([math]::Round($os.FreePhysicalMemory/1024,1)) MiB" } catch { Write-Warning 'Memory telemetry unavailable.' }
    $feed = 'https://api.nuget.org/v3/index.json'
    $null = RunNative 'restore-tests' $dotnet @('restore',$tests,'--disable-parallel','--disable-build-servers','--source',$feed,'-p:NuGetAuditMode=all') $source
    $null = RunNative 'core-tests' $dotnet @('run','-c','Release','--no-restore','--disable-build-servers','--project',$tests) $source
    $null = RunNative 'restore-portable' $dotnet @('restore',$app,'-r','win-x64','--disable-parallel','--disable-build-servers','--source',$feed,'-p:PublishSingleFile=true','-p:SelfContained=true','-p:NuGetAuditMode=all') $source
    $null = RunNative 'dependencies' $dotnet @('run','-c','Release','--no-build','--project',$tests,'--','--verify-dependencies','win-x64','src/ClipboardPeek/obj/project.assets.json','licenses/portable-dependencies.json',$sdk) $source
    $null = RunNative 'audit' $dotnet @('list',$app,'package','--vulnerable','--include-transitive','--format','json','--no-restore','--source',$feed) $source
    $null = RunNative 'verify-advisories' $dotnet @('run','-c','Release','--no-build','--project',$tests,'--','--verify-nuget-audit',(Join-Path $logs 'audit.stdout.txt')) $source
    $null = RunNative 'publish' $dotnet @('publish',$app,'-c','Release','-r','win-x64','--self-contained','true','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:DebugType=none','-p:DebugSymbols=false','-m:1','--disable-build-servers','--no-restore','-o',$publish) $source
    $exe = Join-Path $publish 'ClipboardPeek.exe'
    $null = RunNative 'verify-bundle' $dotnet @('run','-c','Release','--no-build','--project',$tests,'--','--verify-bundle','win-x64',$exe,'licenses/portable-dependencies.json') $source
    [void][IO.Directory]::CreateDirectory($package)
    Copy-Item -LiteralPath $exe -Destination $package
    Copy-Item -LiteralPath (Join-Path $source 'LICENSE'),(Join-Path $source 'THIRD_PARTY_NOTICES.md') -Destination $package
    Copy-Item -LiteralPath (Join-Path $source 'licenses') -Destination $package -Recurse
    $exeHash = (Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $package 'SHA256SUMS.txt') -Encoding ascii -Value "$exeHash  ClipboardPeek.exe"
    Set-Content -LiteralPath (Join-Path $package 'BUILD-INFO.txt') -Encoding UTF8 -Value @("Commit: $sha","SDK: $sdk","Executable SHA256: $exeHash",'Native build, core tests, package provenance, advisory and bundle structure passed. Windows GUI and final release approval NOT RUN.')
    PublishZip $package (Join-Path $OutputDirectory 'ClipboardPeek-win-x64.zip')
    $success = $true
    Set-Content -LiteralPath (Join-Path $logs 'status.txt') -Value "PASS: Windows native package candidate $sha. Manual GUI and release gates remain OPEN."
} catch {
    Set-Content -LiteralPath (Join-Path $logs 'status.txt') -Value "OPEN: $($_.Exception.Message)"
    Write-Warning $_.Exception.Message
} finally {
    try {
        PublishZip $logs (Join-Path $OutputDirectory 'ClipboardPeek-Validation-Evidence.zip')
        Remove-Item -LiteralPath $stage -Recurse -Force
        Write-Host 'Only owned temporary output retired.'
    } catch { $success = $false; Write-Warning "Evidence retained at $stage : $($_.Exception.Message)" }
    foreach ($name in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($name,$previousEnvironment[$name],'Process')
    }
}
if (-not $success) { exit 1 }
