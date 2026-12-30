@echo off
setlocal
set REPO=%~dp0..
set DEST=%APPDATA%\Autodesk\ApplicationPlugins\PyCivil.bundle

tasklist /fi "imagename eq acad.exe" /nh 2>nul | find /i "acad.exe" >nul
if not errorlevel 1 (
    echo WARNING: AutoCAD / Civil 3D is running.
    echo Close it before reinstalling: loaded DLLs cannot be overwritten.
    echo.
)

call "%~dp0package.bat"
if errorlevel 1 goto :error

echo Installing multi-version bundle (Civil 3D 2025-2027) to %DEST% ...
if exist "%DEST%" rmdir /s /q "%DEST%"
xcopy /e /i /y /q "%REPO%\dist\PyCivil.bundle\*" "%DEST%\" >nul
if errorlevel 1 goto :error

echo.
echo Done. Start Civil 3D 2025, 2026, or 2027 and check the "PyCivil" ribbon tab (core panels plus QA_QC, Datos, Civil3D and Seleccion tools).
exit /b 0

:error
echo.
echo FAILED. Check the messages above.
exit /b 1
