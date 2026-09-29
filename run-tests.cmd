@echo off
chcp 65001 >nul
setlocal
title テスト実行 - 住宅総合販売基幹システム

cd /d "%~dp0"

echo =====================================================
echo  テスト実行
echo =====================================================
echo.
echo  計算ロジックのテストと、データベースを使った業務フローのテストを流します。
echo  SQL Server に接続できない場合、データベースを使うテストはスキップされます。
echo.
echo  ※ テストは HousingErpDb に対して実データを作ります。
echo     デモデータをきれいな状態に戻したいときは setup-database.cmd を実行してください。
echo.

dotnet test tests\HousingErp.Tests\HousingErp.Tests.csproj -v q --nologo

echo.
pause
endlocal
