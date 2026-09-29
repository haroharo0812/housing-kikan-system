@echo off
chcp 65001 >nul
setlocal
title 画面の自己点検 - 住宅総合販売基幹システム

cd /d "%~dp0"

rem 使い方 : selftest.cmd [ログインID] [パスワード]
rem          省略時は admin / Password1! を使います。
set "SELFTEST_USER=%~1"
set "SELFTEST_PASS=%~2"
if "%SELFTEST_USER%"=="" set "SELFTEST_USER=admin"
if "%SELFTEST_PASS%"=="" set "SELFTEST_PASS=Password1!"

echo =====================================================
echo  画面の自己点検
echo =====================================================
echo.
echo  %SELFTEST_USER% でログインし、すべての業務画面を順に開いて
echo  エラーが出ないかを確認します。画面ごとのスクリーンショットも保存します。
echo.
echo  パスワードを変更している場合は selftest.cmd ログインID パスワード と指定してください。
echo.

dotnet build -c Release -v q --nologo
if errorlevel 1 goto :fail

"src\HousingErp.App\bin\Release\net10.0-windows\HousingErp.App.exe" --selftest "%~dp0selftest" --user "%SELFTEST_USER%" --password "%SELFTEST_PASS%"

echo.
echo  スクリーンショットの保存先 : %~dp0selftest
echo.
pause
endlocal
exit /b 0

:fail
echo [エラー] ビルドに失敗しました。
pause
exit /b 1
