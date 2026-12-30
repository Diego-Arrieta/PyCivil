@echo off
setlocal
set REPO=%~dp0..
set OUT_R25=%REPO%\src\PyCivil.Civil3D\bin\Release\net8.0-windows
set OUT_R26=%REPO%\src\PyCivil.Civil3D\bin\Release\net10.0-windows
set EXT=%REPO%\extensions
set STAGE=%REPO%\dist
set BUNDLE=%STAGE%\PyCivil.bundle
set ZIP=%STAGE%\PyCivil.zip

echo [1/5] Building PyCivil.Civil3D (Release: R25 net8.0 + R26 net10.0)...
dotnet build "%REPO%\src\PyCivil.Civil3D\PyCivil.Civil3D.csproj" -c Release
if errorlevel 1 goto :error

echo [2/5] Staging multi-version bundle in %BUNDLE% ...
if exist "%BUNDLE%" rmdir /s /q "%BUNDLE%"
mkdir "%BUNDLE%\Contents\R25"
mkdir "%BUNDLE%\Contents\R26"
if errorlevel 1 goto :error
copy /y "%~dp0PyCivil.bundle\PackageContents.xml" "%BUNDLE%\" >nul
if errorlevel 1 goto :error

copy /y "%OUT_R25%\*.dll" "%BUNDLE%\Contents\R25\" >nul
if errorlevel 1 goto :error
copy /y "%OUT_R25%\PyCivil.Civil3D.deps.json" "%BUNDLE%\Contents\R25\" >nul
if errorlevel 1 goto :error
if exist "%OUT_R25%\runtimes\win-x64\native\WebView2Loader.dll" (
    mkdir "%BUNDLE%\Contents\R25\runtimes\win-x64\native"
    copy /y "%OUT_R25%\runtimes\win-x64\native\WebView2Loader.dll" "%BUNDLE%\Contents\R25\runtimes\win-x64\native\" >nul
    copy /y "%OUT_R25%\runtimes\win-x64\native\WebView2Loader.dll" "%BUNDLE%\Contents\R25\" >nul
)

copy /y "%OUT_R26%\*.dll" "%BUNDLE%\Contents\R26\" >nul
if errorlevel 1 goto :error
copy /y "%OUT_R26%\PyCivil.Civil3D.deps.json" "%BUNDLE%\Contents\R26\" >nul
if errorlevel 1 goto :error
if exist "%OUT_R26%\runtimes\win-x64\native\WebView2Loader.dll" (
    mkdir "%BUNDLE%\Contents\R26\runtimes\win-x64\native"
    copy /y "%OUT_R26%\runtimes\win-x64\native\WebView2Loader.dll" "%BUNDLE%\Contents\R26\runtimes\win-x64\native\" >nul
    copy /y "%OUT_R26%\runtimes\win-x64\native\WebView2Loader.dll" "%BUNDLE%\Contents\R26\" >nul
)

echo [3/5] Copying shared stdlib, pycivillib, and starter extensions ...
if exist "%OUT_R25%\lib" (
    mkdir "%BUNDLE%\Contents\lib"
    xcopy /e /i /y /q "%OUT_R25%\lib\*" "%BUNDLE%\Contents\lib\" >nul
    if errorlevel 1 goto :error
)
if exist "%OUT_R25%\pycivillib" (
    mkdir "%BUNDLE%\Contents\pycivillib"
    xcopy /e /i /y /q "%OUT_R25%\pycivillib\*" "%BUNDLE%\Contents\pycivillib\" >nul
    if errorlevel 1 goto :error
)
if exist "%EXT%" (
    mkdir "%BUNDLE%\Contents\extensions"
    xcopy /e /i /y /q "%EXT%\*" "%BUNDLE%\Contents\extensions\" >nul
    if errorlevel 1 goto :error
)

echo [4/5] Creating zip package %ZIP% ...
if exist "%ZIP%" del /q "%ZIP%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path '%BUNDLE%' -DestinationPath '%ZIP%'"
if errorlevel 1 goto :error

echo [5/5] Done.
echo Shareable package: %ZIP%
echo Extract into %%APPDATA%%\Autodesk\ApplicationPlugins\
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
