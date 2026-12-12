cd /d "%~dp0.."
./build.bat
cd /d "%~dp0.."

set "STS2_DIR="
for /f "delims=" %%I in ('dotnet msbuild common.props -nologo -getProperty:Sts2Dir') do set "STS2_DIR=%%I"
if not defined STS2_DIR exit /b 1

for %%I in ("%STS2_DIR%\ModUploader-win-x64") do set "UPLOADER_DIR=%%~fI"
set "PUBLISH_DIR=intentgraph2\publish"
set "WORKSHOP_DIR=%UPLOADER_DIR%\intentgraph"
if exist "%WORKSHOP_DIR%" (
    rmdir /s /q "%WORKSHOP_DIR%"
)
mkdir "%WORKSHOP_DIR%"

robocopy "workshop-upload-info" "%WORKSHOP_DIR%" /E /XF .gitkeep /R:0
robocopy "%PUBLISH_DIR%" "%WORKSHOP_DIR%\content" /E /R:0

cd /d "%UPLOADER_DIR%"
".\ModUploader.exe" upload -w intentgraph

