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

echo [1/4] Building PyCivil.Civil3D (Release)...
dotnet build "%REPO%\src\PyCivil.Civil3D\PyCivil.Civil3D.csproj" -c Release
if errorlevel 1 goto :error

echo [2/4] Copying bundle manifest to %DEST% ...
if not exist "%DEST%\Contents" mkdir "%DEST%\Contents"
copy /y "%~dp0PyCivil.bundle\PackageContents.xml" "%DEST%\" >nul
if errorlevel 1 goto :error

echo [3/4] Copying PyCivil binaries, IronPython runtime, stdlib, and deps.json ...
copy /y "%OUT%\*.dll" "%DEST%\Contents\" >nul
if errorlevel 1 goto :error
copy /y "%OUT%\PyCivil.Civil3D.deps.json" "%DEST%\Contents\" >nul
if errorlevel 1 goto :error
if exist "%OUT%\lib" (
    if not exist "%DEST%\Contents\lib" mkdir "%DEST%\Contents\lib"
    xcopy /e /i /y /q "%OUT%\lib\*" "%DEST%\Contents\lib\" >nul
    if errorlevel 1 goto :error
)

echo [4/4] Copying starter extensions ...
if exist "%EXT%" (
    if not exist "%DEST%\Contents\extensions" mkdir "%DEST%\Contents\extensions"
    xcopy /e /i /y /q "%EXT%\*" "%DEST%\Contents\extensions\" >nul
    if errorlevel 1 goto :error
)

echo.
echo Done. Start Civil 3D 2026 and test PYCIVILINFO, PYCIVILRUNFILE, PYCIVILDEPS, PYCIVILLOGS, or PYCIVILCONFIG.
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
