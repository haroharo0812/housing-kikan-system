@echo off
chcp 65001 >nul
setlocal
title データベース構築 - 住宅総合販売基幹システム

cd /d "%~dp0"

echo =====================================================
echo  住宅総合販売基幹システム データベース構築
echo =====================================================
echo.
echo  SQL Server に HousingErpDb を作成し、マスタを投入します。
echo  既存の HousingErpDb がある場合、テーブルは作り直されます。
echo.
set /p ANS="デモ業務データ (5事業ぶんの物件・契約・請求など) も投入しますか? [Y/n] : "
if /i "%ANS%"=="n" goto :nodemo

dotnet run -c Release --project src\HousingErp.DbSetup -- --demo
goto :done

:nodemo
dotnet run -c Release --project src\HousingErp.DbSetup

:done
echo.
pause
endlocal
