#Requires -Version 5.1
<#
.SYNOPSIS
Builds and runs the isolated Windows regression suite. The default suite
requires no optional models, logged-in accounts or network access.
#>
[CmdletBinding()]
param(
  [switch]$Full,
  [switch]$Examples,
  [string]$RuntimeRoot,
  [string]$HostBindings
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Requires .NET Framework 4.8 x64 on Windows.' }
if ($RuntimeRoot) { $RuntimeRoot = (Resolve-Path -LiteralPath $RuntimeRoot).Path }
if ($HostBindings) { $HostBindings = (Resolve-Path -LiteralPath $HostBindings).Path }
if (!$RuntimeRoot) { $RuntimeRoot = Join-Path $repo 'dist' }
if ($Full -and !(Test-Path -LiteralPath "$RuntimeRoot\伙伴对话\xiaobai.gguf")) {
  throw 'Full tests require optional components. See docs/第三方组件.md.'
}
$run = Join-Path $repo ('work\check-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$null = New-Item -ItemType Directory -Path $run
$tests = @(
  'OfflineCheck', 'LifeCheck', 'MagicCheck', 'SoloTest', 'IdleCheck',
  'FocusCheck', 'MemoryCheck', 'NestCheck', 'IntegrationCheck'
)
if ($Full) {
  $tests += 'ButtonCheck','ChatCheck','RouteCheck','VoiceCheck','FaceCheck','LiveCheck','AcousticCheck'
} else {
  # Never auto-detect installed models during the minimal run.
  $RuntimeRoot = (New-Item -ItemType Directory -Path "$run\empty").FullName
}
$bindings = @()
if ($HostBindings) {
  $bindings = @('/define:LOCAL_HOSTS', $HostBindings)
}

function Build-TestProgram([string]$Name, [string]$Source) {
  & $csc /nologo /target:exe "/main:$Name" "/out:$run\$Name.exe" "/lib:$fx\WPF" '@tools\compiler.rsp' 'src\*.cs' @bindings $Source
  if ($LASTEXITCODE -ne 0) { throw "Cannot compile $Name." }
}

Push-Location -LiteralPath $repo
try {
  Write-Host "Test output: $run"
  foreach ($test in $tests) {
    Build-TestProgram $test "tests\$test.cs"
    $log = Join-Path $run "$test.log"
    & "$run\$test.exe" $run $RuntimeRoot > $log
    if ($LASTEXITCODE -ne 0) {
      Get-Content -LiteralPath $log -Tail 15 | Out-Host
      throw "$test failed. See $log."
    }
    Write-Host ("{0,-20} PASS" -f $test)
  }
  if ($Examples) {
    foreach ($example in 'LifeFilm','Showcase') {
      Build-TestProgram $example "examples\$example.cs"
    }
    & "$run\LifeFilm.exe" $run > "$run\LifeFilm.log"
    if ($LASTEXITCODE -ne 0) { throw 'LifeFilm failed.' }
    if ($Full) {
      & "$run\Showcase.exe" $run $RuntimeRoot > "$run\Showcase.log"
      if ($LASTEXITCODE -ne 0) { throw 'Showcase failed.' }
    }
  }
  Write-Host "All $($tests.Count) suites passed."
} finally {
  Pop-Location
}
