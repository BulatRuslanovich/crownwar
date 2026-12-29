# Windows x64 release. Install the matching Godot .NET export templates first.
# Pass the console executable with -Godot or set GODOT4 if it isn't on PATH.
[CmdletBinding()]
param(
    [string]$Godot = $env:GODOT4,
    [string]$Relay,
    [switch]$SkipTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path

function Find-GodotConsole([string]$Path, [string]$Version) {
    if ($Path) {
        return (Get-Command $Path -CommandType Application -ErrorAction Stop).Source
    }

    $folder = "Godot_v$Version-stable_mono_win64"
    $sibling = Join-Path (Split-Path $root) "$folder\$($folder)_console.exe"
    if (Test-Path -LiteralPath $sibling -PathType Leaf) {
        return $sibling
    }

    foreach ($name in "$($folder)_console.exe", 'godot4_console.exe', 'godot_console.exe', 'godot4.exe', 'godot.exe') {
        $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue
        if ($command) { return $command.Source }
    }

    throw "Pass -Godot <path to Godot $Version .NET console executable> or set GODOT4."
}

function Invoke-CheckedProcess {
    param(
        [string]$Name,
        [string]$Program,
        [string]$Arguments,
        [int]$Timeout = 180,
        [string]$Directory = $root
    )

    Write-Host "== $Name"
    $info = [System.Diagnostics.ProcessStartInfo]::new($Program, $Arguments)
    $info.WorkingDirectory = $Directory
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.WindowStyle = 'Hidden'
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    $process = [System.Diagnostics.Process]::Start($info)
    try {
        # Drain both pipes while the editor writes the export log.
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($Timeout * 1000)) {
            $process.Kill()
            throw "$Name timed out after $Timeout seconds."
        }

        $code = $process.ExitCode
        $log = $stdout.Result + [Environment]::NewLine + $stderr.Result
    }
    finally { $process.Dispose() }

    if ($code -ne 0 -or $log -match 'ERROR:|Unhandled exception|SCRIPT ERROR') {
        Write-Host $log
        throw "$Name failed with exit code $code."
    }

    return $log
}

function Test-Game([string]$Executable, [string]$Name, [string]$Arguments, [string]$Expected) {
    $previous = $env:APPDATA
    try {
        # Keep test games away from the player's settings, rejoin token and network save.
        $env:APPDATA = (New-Item -ItemType Directory -Path "$stage\$Name-profile").FullName
        $log = Join-Path $stage "$Name-godot.log"
        $options = '--headless --log-file "{0}" {1}' -f $log, $Arguments
        $cwd = if ($Executable -eq $editor) { $root } else { $stage }
        $null = Invoke-CheckedProcess $Name $Executable $options -Directory $cwd -Timeout 90

        $output = Get-Content -LiteralPath $log -Raw -Encoding UTF8
        if (-not $output -or $output -notmatch $Expected -or $output -match 'ERROR:|Exception|leaked') {
            Write-Host $output
            throw "$Name failed to start cleanly."
        }
    }
    finally {
        $env:APPDATA = $previous
    }
}

function New-VerifiedArchive([string]$Exe, [string]$Zip, [string]$Hash) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::Open($Zip, 'Create')
    try {
        $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $Exe, 'Warcrown.exe')
    }
    finally { $archive.Dispose() }

    $archive = [System.IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        if ($archive.Entries.Count -ne 1 -or $archive.Entries[0].FullName -cne 'Warcrown.exe') {
            throw 'Unexpected release archive contents.'
        }

        $stream = $archive.Entries[0].Open()
        try {
            if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $Hash) {
                throw 'The archived executable differs from the original.'
            }
        }
        finally { $stream.Dispose() }
    }
    finally { $archive.Dispose() }
}

# Only the optional text asset contains the deployment address. The EXE and ZIP stay portable.
if ($Relay) {
    $address = $null
    if ($Relay.Length -gt 400 -or $Relay -match '[^!-~]|[?#@\\]' -or
        -not [Uri]::TryCreate($Relay, [UriKind]::Absolute, [ref]$address) -or
        $address.Scheme -ne 'wss' -or $address.IsLoopback -or !$address.Host -or $address.Port -eq 0) {
        throw 'Pass a public WSS address such as -Relay wss://play.example.org/ws.'
    }
}

$project = Get-Content -LiteralPath "$root\project.godot" -Raw
$version = [regex]::Match($project, '(?m)^config/version="(\d+\.\d+\.\d+)"').Groups[1].Value
if (-not $version) { throw 'Set config/version in project.godot to MAJOR.MINOR.PATCH.' }

$sdk = ([xml](Get-Content -LiteralPath "$root\warcrown.csproj" -Raw)).Project.Sdk
$engineVersion = $sdk.Split('/')[-1]
$editor = Find-GodotConsole $Godot $engineVersion

$build = [System.IO.Directory]::CreateDirectory((Join-Path $root 'build')).FullName
$stage = Join-Path $build ('.export-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -Path $stage -ItemType Directory

Push-Location -LiteralPath $root
try {
    $actual = (Invoke-CheckedProcess 'Version' $editor '--version' -Timeout 30).Trim()
    if ($actual -notmatch ('^' + [regex]::Escape($engineVersion) + '\..*\.mono\.')) {
        throw "Expected Godot $engineVersion .NET, found '$actual'."
    }

    Write-Host "== Build Warcrown $version"
    dotnet build warcrown.sln --nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

    if (-not $SkipTests) {
        dotnet test tests/Warcrown.Sim.Tests -c Release --nologo --no-restore
        if ($LASTEXITCODE -ne 0) { throw 'Simulation tests failed.' }

        dotnet test tests/Warcrown.Relay.Tests -c Release --nologo --no-restore
        if ($LASTEXITCODE -ne 0) { throw 'Internet room tests failed.' }
    }

    $null = Invoke-CheckedProcess 'Import' $editor '--headless --path . --import'
    if (-not $SkipTests) {
        Test-Game $editor 'Menu' '--path . --fixed-fps 60 --quit-after 1400 -- --smoke-flow' 'Smoke flow finished'
    }

    $exe = Join-Path $stage 'Warcrown.exe'
    $zip = Join-Path $stage 'Warcrown-windows-x64.zip'
    $sums = Join-Path $stage 'SHA256SUMS.txt'
    $arguments = '--headless --path . --export-release "Windows Desktop" "{0}"' -f $exe
    $null = Invoke-CheckedProcess 'Export' $editor $arguments -Timeout 600

    if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne "$version.0") {
        throw "Warcrown.exe does not have the expected file version $version."
    }

    if ((Test-Path "$stage\*.pck") -or (Test-Path "$stage\data_*")) {
        throw 'The export produced side files. Check embedded PCK and .NET build outputs.'
    }

    Test-Game $exe 'Standalone' '--quit-after 60' 'Godot Engine'
    Write-Host '== Verify archive and checksums'
    $exeHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    New-VerifiedArchive $exe $zip $exeHash
    $zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $files = @($exe, $zip)
    $hashes = @("$exeHash  Warcrown.exe", "$zipHash  Warcrown-windows-x64.zip")

    if ($Relay) {
        $serverFile = Join-Path $stage 'warcrown-server.txt'
        Set-Content -LiteralPath $serverFile -Encoding Ascii -Value $address.AbsoluteUri
        $serverHash = (Get-FileHash -LiteralPath $serverFile -Algorithm SHA256).Hash.ToLowerInvariant()
        $hashes += "$serverHash  warcrown-server.txt"
        $files += $serverFile
    }

    Set-Content -LiteralPath $sums -Encoding Ascii -Value $hashes
    $files += $sums

    # Only replace verified artifacts. Leave unrelated files and earlier exports untouched.
    $release = [System.IO.Directory]::CreateDirectory((Join-Path $build 'release')).FullName
    foreach ($file in $files) {
        Move-Item -LiteralPath $file -Destination $release -Force
    }

    Write-Host "== Warcrown $version ready in $release"
    Get-Content -LiteralPath "$release\SHA256SUMS.txt"
}
finally {
    Pop-Location
    $folder = Get-Item -LiteralPath $stage -Force
    if ($folder.Parent.FullName -eq $build -and $folder.Name -match '^\.export-[a-f0-9]{32}$' -and
        -not ($folder.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
