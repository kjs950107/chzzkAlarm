@echo off
chcp 65001 > nul
cd /d "%~dp0"

echo [1/2] 테스트 실행...
dotnet run --project tests\CoreTests\CoreTests.csproj -c Release
if errorlevel 1 (
  echo.
  echo 테스트 실패 - 위 메시지를 확인하세요.
  pause
  exit /b 1
)

echo.
echo [2/2] exe 만들기...
dotnet publish src\ChzzkAlarm\ChzzkAlarm.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -o publish
if errorlevel 1 (
  echo.
  echo 빌드 실패 - 위 메시지를 확인하세요.
  pause
  exit /b 1
)

echo.
echo 완료: publish\ChzzkAlarm.exe
pause
