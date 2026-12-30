@echo off
setlocal
set REPO=%~dp0..
set DEST=%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle
set OUT=%REPO%\src\PyCivil.Civil3D\bin\Release\net10.0-windows
set EXT=%REPO%\extensions

tasklist /fi "imagename eq acad.exe" /nh 2>nul | find /i "acad.exe" >nul
if not errorlevel 1 (
    echo WARNING: AutoCAD / Civil 3D is running.
    echo Close it before reinstalling: loaded DLLs cannot be overwritten.
    echo.
)

echo [1/5] Building PyCivil.Civil3D (Release)...
dotnet build "%REPO%\src\PyCivil.Civil3D\PyCivil.Civil3D.csproj" -c Release
if errorlevel 1 goto :error

echo [2/5] Copying bundle manifest to %DEST% ...
if not exist "%DEST%\Contents" mkdir "%DEST%\Contents"
copy /y "%~dp0PyCivil.bundle\PackageContents.xml" "%DEST%\" >nul
if errorlevel 1 goto :error

echo [3/5] Copying PyCivil binaries, IronPython runtime, WebView2, and deps.json ...
copy /y "%OUT%\*.dll" "%DEST%\Contents\" >nul
if errorlevel 1 goto :error
copy /y "%OUT%\PyCivil.Civil3D.deps.json" "%DEST%\Contents\" >nul
if errorlevel 1 goto :error
if exist "%OUT%\runtimes\win-x64\native\WebView2Loader.dll" (
    if not exist "%DEST%\Contents\runtimes\win-x64\native" mkdir "%DEST%\Contents\runtimes\win-x64\native"
    copy /y "%OUT%\runtimes\win-x64\native\WebView2Loader.dll" "%DEST%\Contents\runtimes\win-x64\native\" >nul
    copy /y "%OUT%\runtimes\win-x64\native\WebView2Loader.dll" "%DEST%\Contents\" >nul
)

echo [4/5] Copying stdlib and pycivillib ...
if exist "%OUT%\lib" (
    if not exist "%DEST%\Contents\lib" mkdir "%DEST%\Contents\lib"
    xcopy /e /i /y /q "%OUT%\lib\*" "%DEST%\Contents\lib\" >nul
    if errorlevel 1 goto :error
)
if exist "%OUT%\pycivillib" (
    if not exist "%DEST%\Contents\pycivillib" mkdir "%DEST%\Contents\pycivillib"
    xcopy /e /i /y /q "%OUT%\pycivillib\*" "%DEST%\Contents\pycivillib\" >nul
    if errorlevel 1 goto :error
)

echo [5/5] Copying starter extensions ...
if exist "%EXT%" (
    if not exist "%DEST%\Contents\extensions" mkdir "%DEST%\Contents\extensions"
    xcopy /e /i /y /q "%EXT%\*" "%DEST%\Contents\extensions\" >nul
    if errorlevel 1 goto :error
)

echo.
echo Done. Start Civil 3D 2026 and check the "PyCivil" ribbon tab.
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
