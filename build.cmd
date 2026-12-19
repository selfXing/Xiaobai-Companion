@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" (
    echo The x64 .NET Framework 4.8 compiler is required. 1>&2
    goto failed
)
if not exist dist mkdir dist
if not exist dist goto failed
"%fx%\csc.exe" /nologo /target:winexe /out:dist\Xiaobai.exe "/lib:%fx%\WPF" @tools\compiler.rsp src\*.cs
if errorlevel 1 goto failed
echo Built "%CD%\dist\Xiaobai.exe"
popd
exit /b 0

:failed
echo Build failed. Close a running copy in the destination and check the diagnostics above. 1>&2
popd
exit /b 1
