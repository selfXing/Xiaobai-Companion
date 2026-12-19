#Requires -Version 5.1
<#
.SYNOPSIS
Packages the current local commit. Does not add files to Git or contact a remote.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repo = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $repo
try {
  $commit = git rev-parse --verify HEAD
  if ($LASTEXITCODE -ne 0) { throw 'Run in a local Git checkout with a committed revision.' }
  $pending = git status --porcelain
  if ($LASTEXITCODE -ne 0 -or $pending) { throw 'Commit or set aside outstanding changes first.' }
  $source = [IO.File]::ReadAllText("$repo\src\AssemblyInfo.cs")
  $versionMatch = [regex]::Match($source, 'AssemblyInformationalVersion\("(\d+\.\d+\.\d+)"\)')
  if (!$versionMatch.Success) { throw 'Set the release version in src/AssemblyInfo.cs first.' }
  $version = $versionMatch.Groups[1].Value
  $base = "Xiaobai-Companion-$version"
  $temp = Join-Path $repo ('work\p-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
  $null = New-Item -ItemType Directory -Path $temp
  $srcZip = Join-Path $temp "$base-source.zip"
  $winZip = Join-Path $temp "$base-windows-x64.zip"
  $output = Join-Path $repo "release\$version-$($commit.Substring(0,8))"
  if (Test-Path -LiteralPath $output) { throw "Keep or rename the existing package directory before rebuilding: $output" }

  # No working directory snapshots. Permit known source, document and artwork
  # paths only. Inspect the actual archive, including possible export attributes.
  git archive --format=zip "--prefix=$base/" "--output=$srcZip" $commit
  if ($LASTEXITCODE -ne 0) { throw 'git archive failed.' }
  $allow = @(
    '^(README|CONTRIBUTING|SECURITY|NOTICE|CHANGELOG)\.md$',
    '^(\.editorconfig|\.gitattributes|\.gitignore|LICENSE|build\.cmd)$',
    '^(src/(helpers/)?|tests/|examples/)[a-zA-Z0-9]+\.cs$',
    '^assets/(pet\.ico|(approved|actions|ascend|current|daily|expressions|mood|nest|play|sky|wardrobe)\.png)$',
    '^docs/(使用说明|测试说明|第三方组件|绘图提示词|隐私说明|演示)\.md$',
    '^docs/快速开始\.txt$',
    '^docs/screenshots/((character|chat|moonlight|nest|skills|status)\.png|(tricks|daily|magic|voice)\.gif)$',
    '^docs/videos/((daily|magic|voice)\.mp4|codex\.gif)$',
    '^licenses/(GPT-Niang-LICENSE|角色素材声明)\.txt$',
    '^licenses/optional/(Paraformer-README\.md|(Kokoro-LICENSE|LICENSE-silero|llama-LICENSE|onnxruntime-LICENSE|onnxruntime-NOTICES|Qwen-LICENSE|sherpa-LICENSE)\.txt)$',
    '^tools/(compiler\.rsp|components\.json|package\.ps1|setup-local\.ps1|test\.ps1)$'
  ) -join '|'
  $inputZip = [IO.Compression.ZipFile]::OpenRead($srcZip)
  try {
    foreach ($entry in $inputZip.Entries) {
      if (!$entry.FullName.StartsWith("$base/") -or $entry.FullName.Contains('..')) { throw 'Invalid archive path.' }
      if (!$entry.Name) { continue }
      $file = $entry.FullName.Substring($base.Length + 1)
      if ($file -cnotmatch $allow) { throw "Unexpected source file. Review before release: $file" }
    }
  } finally { $inputZip.Dispose() }

  [IO.Compression.ZipFile]::ExtractToDirectory($srcZip, $temp)
  $clean = Join-Path $temp $base
  & "$clean\build.cmd"
  if ($LASTEXITCODE -ne 0) { throw 'Build from archive failed.' }
  & "$clean\tools\test.ps1"
  $win = Join-Path $temp "$base-windows-x64"
  $null = New-Item -ItemType Directory -Path $win,"$win\docs","$win\tools"
  Copy-Item -LiteralPath "$clean\dist\Xiaobai.exe" -Destination $win
  foreach ($file in 'LICENSE','NOTICE.md') { Copy-Item -LiteralPath "$clean\$file" -Destination $win }
  Copy-Item -LiteralPath "$clean\licenses" -Destination $win -Recurse
  Copy-Item -LiteralPath "$clean\tools\components.json" -Destination "$win\tools"
  Copy-Item -LiteralPath "$clean\docs\screenshots" -Destination "$win\docs" -Recurse
  foreach ($doc in '使用说明.md','隐私说明.md','第三方组件.md','绘图提示词.md','演示.md') {
    Copy-Item -LiteralPath "$clean\docs\$doc" -Destination "$win\docs"
  }
  $start = [IO.File]::ReadAllText("$clean\docs\快速开始.txt")
  [IO.File]::WriteAllText("$win\快速开始.txt", $start.Replace("`r`n","`n").Replace("`n","`r`n"), [Text.UTF8Encoding]::new($true))
  # Windows PowerShell can insert backslashes into ZIP entry names. Always
  # write UTF-8, forward-slash paths so independent extractors agree.
  $zip = [IO.Compression.ZipFile]::Open($winZip, [IO.Compression.ZipArchiveMode]::Create, [Text.Encoding]::UTF8)
  try {
    foreach ($asset in (Get-ChildItem -LiteralPath $win -Recurse -File | Sort-Object FullName)) {
      $name = $asset.FullName.Substring($temp.Length + 1).Replace('\','/')
      if (!$name.StartsWith("$base-windows-x64/")) { throw "Unexpected portable path: $name" }
      $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $zip, $asset.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
    }
  } finally { $zip.Dispose() }
  $sums = foreach ($archive in $srcZip, $winZip) {
    $item = Get-Item -LiteralPath $archive
    $digest = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$digest  $($item.Name)"
  }
  $null = New-Item -ItemType Directory -Path $output
  Copy-Item -LiteralPath $srcZip,$winZip -Destination $output
  [IO.File]::WriteAllText("$output\SHA256SUMS.txt", ($sums -join "`n") + "`n", [Text.Encoding]::ASCII)
  Write-Host "Commit: $commit"
  Write-Host "Packages: $output"
} finally {
  Pop-Location
}
