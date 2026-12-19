#Requires -Version 5.1
<#
.SYNOPSIS
Builds a separate Xiaobai installation with verified optional components.
.DESCRIPTION
-Download enables HTTPS downloads to a local build cache. -ImportFrom instead
reads an existing 伙伴对话 directory without any network access. Only the
files pinned by components.json are used. Host EXEs are always rebuilt.
#>
[CmdletBinding(DefaultParameterSetName='Help')]
param(
  [Parameter(ParameterSetName='Fetch', Mandatory=$true)]
  [switch]$Download,
  [Parameter(ParameterSetName='Import', Mandatory=$true)]
  [string]$ImportFrom,
  [ValidateSet('Chat','Voice','Hearing','All')]
  [string]$Component = 'Chat',
  [Parameter(ParameterSetName='Fetch')]
  [string]$CacheDir
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSCmdlet.ParameterSetName -eq 'Help' -or (!$ImportFrom -and !$Download)) {
  throw 'Choose -Download or -ImportFrom <path to 伙伴对话>. Read docs/第三方组件.md first.'
}
$repo = Split-Path -Parent $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$curl = Join-Path $env:WINDIR 'System32\curl.exe'
$tar = Join-Path $env:WINDIR 'System32\tar.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Requires .NET Framework 4.8 x64.' }
if ($ImportFrom) { $ImportFrom = (Resolve-Path -LiteralPath $ImportFrom).Path }
if ($Download) {
  if (!(Test-Path -LiteralPath $curl) -or !(Test-Path -LiteralPath $tar)) {
    throw 'Windows curl.exe and tar.exe are required to download the optional components.'
  }
  if (!$CacheDir) { $CacheDir = Join-Path $repo 'work\downloads' }
  $CacheDir = [IO.Directory]::CreateDirectory($CacheDir).FullName
}
$manifest = Get-Content -LiteralPath "$PSScriptRoot\components.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$items = @($manifest.items | Where-Object { $Component -eq 'All' -or $_.group -eq $Component })
if (!$items.Count) { throw 'No matching components.' }
$dest = Join-Path $repo "dist\local-$Component"
if (Test-Path -LiteralPath $dest) { throw "$dest already exists. Keep it or rename it before rebuilding." }
$job = Join-Path $repo ('work\setup-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$stage = Join-Path $job 'app'
$data = Join-Path $stage '伙伴对话'
$null = New-Item -ItemType Directory -Path $data
$packages = @{}

function Assert-PinnedFile([string]$Path, [string]$Digest, [long]$Size=0) {
  $file = Get-Item -LiteralPath $Path
  if ($file.PSIsContainer -or ($Size -gt 0 -and $file.Length -ne $Size) -or
      $Digest -notmatch '^[0-9a-f]{64}$' -or (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Digest) {
    throw "File size or SHA-256 mismatch: $Path"
  }
}

function Get-SourceArchive($Spec) {
  $path = Join-Path $CacheDir $Spec.name
  if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
    $part = $path + '.' + [Guid]::NewGuid().ToString('N') + '.part'
    Write-Host "Downloading $($Spec.name)"
    & $curl -q --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --retry 2 --connect-timeout 30 --max-time 1800 --output $part $Spec.url
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $($Spec.name)" }
    Assert-PinnedFile $part $Spec.sha256
    [IO.File]::Move($part, $path)
  } else {
    Assert-PinnedFile $path $Spec.sha256
  }
  return $path
}

function Build-SpeechHost([string]$Name, [string]$Folder) {
  $output = Join-Path $Folder "$Name.exe"
  & $csc /nologo /platform:x64 /target:exe /optimize+ /codepage:65001 "/r:$Folder\sherpa-onnx.dll" "/out:$output" "src\helpers\$Name.cs" | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "$Name failed to build." }
  return "$Name.exe|$((Get-Item -LiteralPath $output).Length)|$((Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash)"
}

Push-Location -LiteralPath $repo
try {
  if ($Download) {
    foreach ($spec in $manifest.downloads) {
      $requested = @($items | Where-Object { $_.package -eq $spec.id })
      if (!$requested.Count) { continue }
      $source = Get-SourceArchive $spec
      $members = @($requested | Where-Object { $_.member } | Select-Object -ExpandProperty member -Unique)
      if ($members.Count) {
        $unpack = (New-Item -ItemType Directory -Path "$job\$($spec.id)").FullName
        & $tar -xf $source -C $unpack @members
        if ($LASTEXITCODE -ne 0) { throw "Cannot extract $($spec.name)." }
        $source = $unpack
      }
      $packages[$spec.id] = $source
    }
  }
  $packages['notice'] = Join-Path $repo 'licenses\optional'
  foreach ($item in $items) {
    if ($ImportFrom -and $item.package -ne 'notice') {
      $source = Join-Path $ImportFrom $item.file
    } else {
      $source = $packages[$item.package]
      if ($item.member) { $source = Join-Path $source $item.member }
    }
    $target = Join-Path $data $item.file
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    [IO.File]::Copy($source, $target, $false)
    Assert-PinnedFile $target $item.sha256 $item.bytes
  }
  Write-Host "Verified $($items.Count) pinned files."
  $options = @()
  if ($Component -ne 'Chat') {
    # Keep generated fingerprints in a separate tree. Never patch the tracked
    # C# source or accept an unverified, prebuilt speech helper from a cache.
    $generated = [IO.File]::ReadAllText("$repo\src\DefaultHosts.cs")
    foreach ($row in @(@('Voice','VoiceHost','voice'),@('Hearing','ListenHost','hearing'))) {
      if ($Component -ne 'All' -and $Component -ne $row[0]) { continue }
      $entry = Build-SpeechHost $row[1] (Join-Path $data $row[2])
      $pattern = [regex]::Escape($row[1]) + '\.exe\|\d+\|[0-9a-fA-F]{64}'
      if ([regex]::Matches($generated, $pattern).Count -ne 1) { throw "Missing fingerprint for $($row[1])." }
      $generated = $generated -replace $pattern, $entry
    }
    $generated = $generated.Replace('#if !LOCAL_HOSTS','#if LOCAL_HOSTS')
    $binding = Join-Path $stage 'HostBindings.cs'
    [IO.File]::WriteAllText($binding, $generated, [Text.UTF8Encoding]::new($true))
    $options = @('/define:LOCAL_HOSTS', $binding)
  }
  & $csc /nologo /target:winexe "/out:$stage\Xiaobai.exe" "/lib:$fx\WPF" '@tools\compiler.rsp' 'src\*.cs' @options
  if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
  $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
  # Both are fresh, fixed subdirectories of this checkout. Never replace an
  # existing installation or any files in the supplied import directory.
  $basePath = [IO.Path]::GetFullPath($repo).TrimEnd('\') + '\'
  foreach ($p in @($stage, $dest)) {
    if (![IO.Path]::GetFullPath($p).StartsWith($basePath, [StringComparison]::OrdinalIgnoreCase)) {
      throw 'Output escaped the project directory.'
    }
  }
  [IO.Directory]::Move($stage, $dest)
  Write-Host "Ready: $dest\Xiaobai.exe"
} finally {
  Pop-Location
}
