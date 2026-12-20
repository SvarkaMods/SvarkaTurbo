@echo off
set "DOTNET_EXE=C:\Program Files\dotnet\dotnet.exe"
set "RIMWORLD_MODS=C:\RimWorld\Mods"
set "TARGET_MOD_DIR=%RIMWORLD_MODS%\SvarkaTurbo"
set "MODS_CONFIG=%LocalAppData%Low\Ludeon Studios\RimWorld by Ludeon Studios\Config\ModsConfig.xml"

echo [SvarkaTurbo] Checking .NET 10 SDK...
if not exist "%DOTNET_EXE%" (
    echo [ERROR] Not found: %DOTNET_EXE%
    pause
    exit /b 1
)

echo [SvarkaTurbo] Building SvarkaTurbo.dll (.NET 10 SDK)...
"%DOTNET_EXE%" build SvarkaTurbo.csproj -c Release
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build failed! Check compiler errors above.
    pause
    exit /b 1
)

echo [SvarkaTurbo] Deploying mod files to "%TARGET_MOD_DIR%"...
if not exist "%RIMWORLD_MODS%" (
    echo [WARN] Folder "%RIMWORLD_MODS%" not found! Edit RIMWORLD_MODS path in Build.bat.
    pause
    exit /b 1
)

if exist "%TARGET_MOD_DIR%" rmdir /s /q "%TARGET_MOD_DIR%"
mkdir "%TARGET_MOD_DIR%\About"
mkdir "%TARGET_MOD_DIR%\1.7\Assemblies"
mkdir "%TARGET_MOD_DIR%\1.7\Defs"
mkdir "%TARGET_MOD_DIR%\1.7\Patches"

xcopy /y /q "..\About\*" "%TARGET_MOD_DIR%\About\" >nul
copy /y "..\1.7\Assemblies\SvarkaTurbo.dll" "%TARGET_MOD_DIR%\1.7\Assemblies\" >nul
xcopy /y /q "..\1.7\Defs\*" "%TARGET_MOD_DIR%\1.7\Defs\" >nul
xcopy /y /q "..\1.7\Patches\*" "%TARGET_MOD_DIR%\1.7\Patches\" >nul

echo [SvarkaTurbo] Activating svarkamods.svarkaturbo in ModsConfig.xml...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
    "$cfg = '%MODS_CONFIG%'; " ^
    "if (Test-Path $cfg) { " ^
    "  [xml]$xml = Get-Content $cfg -Encoding UTF8; " ^
    "  $active = $xml.ModsConfigData.activeMods; " ^
    "  foreach ($n in @($active.SelectNodes('li'))) { " ^
    "    if ($n.InnerText -eq 'svarkamods.svarkaturbo') { [void]$active.RemoveChild($n) } " ^
    "  }; " ^
    "  $newNode = $xml.CreateElement('li'); " ^
    "  $newNode.InnerText = 'svarkamods.svarkaturbo'; " ^
    "  $libNode = $active.SelectNodes('li') | Where-Object { $_.InnerText -eq 'svarkamods.svarkalib' } | Select-Object -First 1; " ^
    "  if ($libNode) { [void]$active.InsertAfter($newNode, $libNode) } else { [void]$active.AppendChild($newNode) }; " ^
    "  $xml.Save($cfg); " ^
    "  Write-Host '[SUCCESS] SvarkaTurbo v2.1 deployed cleanly!' -ForegroundColor Green; " ^
    "} else { Write-Host '[WARN] ModsConfig.xml not found, activate manually in game.' -ForegroundColor Yellow }"

pause