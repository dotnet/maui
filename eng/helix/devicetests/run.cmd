@echo off
rem Helix work item entry point for the opt-in `dotnet test` on Helix device-test lane (Windows).
rem See run.sh; Windows queues have no pwsh or dotnet, so both come from the correlation payload.
setlocal EnableDelayedExpansion
set "payload=%HELIX_CORRELATION_PAYLOAD%"
set "tree=%payload%\maui"
set "marker=%tree%\.extracted-%HELIX_CORRELATION_ID%"

if not exist "%marker%" (
  if exist "%tree%" rmdir /s /q "%tree%"
  mkdir "%tree%"
  echo Extracting payload into %tree%...
  tar -xzf "%payload%\maui.tar.gz" -C "%tree%" || exit /b 1
  type nul > "%marker%"
)
if not exist "%payload%\pwsh\pwsh.exe" (
  mkdir "%payload%\pwsh" 2>nul
  tar -xf "%payload%\pwsh.zip" -C "%payload%\pwsh" || exit /b 1
)

rem workitem.args can exceed cmd's 1023-character `set /p` limit (Controls category filters), so
rem PowerShell reads its `-Name value` pairs and splats them.
"%payload%\pwsh\pwsh.exe" -NoProfile -NonInteractive -Command "$a = @{}; $t = (Get-Content -Raw -LiteralPath '%~dp0workitem.args').Trim() -split '\s+'; for ($i = 0; $i -lt $t.Count; $i += 2) { $a[$t[$i].TrimStart('-')] = $t[$i + 1] }; if (Test-Path -LiteralPath '%~dp0app.tar.gz') { $a.AppArchive = '%~dp0app.tar.gz' }; & '%tree%\eng\helix\devicetests\Invoke-HelixDeviceTest.ps1' -RepoRoot '%tree%' @a; exit $LASTEXITCODE"
exit /b %ERRORLEVEL%
