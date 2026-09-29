@echo off
chcp 65001 >nul
setlocal
title 住宅総合販売基幹システム

cd /d "%~dp0"

echo =====================================================
echo  住宅総合販売基幹システム
echo =====================================================
echo.

where dotnet >nul 2>&1
if errorlevel 1 goto :nodotnet

echo [1/3] ビルドしています...
dotnet build -c Release -v q --nologo
if errorlevel 1 goto :buildfail

echo [2/3] データベース接続を確認しています...
dotnet run -c Release --project src\HousingErp.DbSetup --no-build -- --check
if errorlevel 1 goto :nodb

echo [3/3] アプリケーションを起動します...
start "" "src\HousingErp.App\bin\Release\net10.0-windows\HousingErp.App.exe"
endlocal
exit /b 0

:nodotnet
echo [エラー] .NET SDK が見つかりません。
echo          https://dotnet.microsoft.com/download から .NET 10 SDK をインストールしてください。
pause
exit /b 1

:buildfail
echo.
echo [エラー] ビルドに失敗しました。上のメッセージを確認してください。
pause
exit /b 1

:nodb
echo.
echo [エラー] データベースに接続できません。
echo.
echo   1. SQL Server (SQLEXPRESS) のサービスが起動しているか確認してください。
echo   2. 初回は setup-database.cmd を実行してデータベースを作成してください。
echo   3. 接続先を変える場合は、ログイン画面の「接続設定」から変更できます。
echo.
pause
exit /b 2
