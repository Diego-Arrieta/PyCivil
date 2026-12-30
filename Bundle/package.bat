@echo off
setlocal
set REPO=%~dp0..
set OUT=%REPO%\src\PyCivil.Civil3D\bin\Release\net10.0-windows
set EXT=%REPO%\extensions
set STAGE=%REPO%\dist
set BUNDLE=%STAGE%\PyCivil.bundle
set ZIP=%STAGE%\PyCivil.zip

echo [1/4] Building PyCivil.Civil3D (Release)...
dotnet build "%REPO%\src\PyCivil.Civil3D\PyCivil.Civil3D.csproj" -c Release
if errorlevel 1 goto :error

echo [2/4] Staging bundle in %BUNDLE% ...
if exist "%BUNDLE%" rmdir /s /q "%BUNDLE%"
mkdir "%BUNDLE%\Contents"
if errorlevel 1 goto :error
copy /y "%~dp0PyCivil.bundle\PackageContents.xml" "%BUNDLE%\" >nul
if errorlevel 1 goto :error
copy /y "%OUT%\*.dll" "%BUNDLE%\Contents\" >nul
if errorlevel 1 goto :error
copy /y "%OUT%\PyCivil.Civil3D.deps.json" "%BUNDLE%\Contents\" >nul
if errorlevel 1 goto :error
if exist "%OUT%\lib" (
    mkdir "%BUNDLE%\Contents\lib"
    xcopy /e /i /y /q "%OUT%\lib\*" "%BUNDLE%\Contents\lib\" >nul
    if errorlevel 1 goto :error
)

echo [3/4] Copying starter extensions ...
if exist "%EXT%" (
    mkdir "%BUNDLE%\Contents\extensions"
    xcopy /e /i /y /q "%EXT%\*" "%BUNDLE%\Contents\extensions\" >nul
    if errorlevel 1 goto :error
)

echo [4/4] Creating zip package %ZIP% ...
if exist "%ZIP%" del /q "%ZIP%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path '%BUNDLE%' -DestinationPath '%ZIP%'"
if errorlevel 1 goto :error

echo.
echo Shareable package: %ZIP%
echo Extract into %%APPDATA%%\Autodesk\ApplicationPlugins\
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
