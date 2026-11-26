@echo off
chcp 65001 >nul
setlocal
set "EXE=%~dp0..\bin\Release\net10.0-windows\MicListen.exe"
set "LOG=%LOCALAPPDATA%\MicListen\log.txt"

if not exist "%EXE%" (
  echo Сначала соберите проект: dotnet build -c Release
  pause
  exit /b 1
)

taskkill /im MicListen.exe /f >nul 2>&1
if exist "%LOG%" del "%LOG%"

echo.
echo === ШАГ 1 ===
echo Откройте окно Windows: Win+R - mmsys.cpl - вкладка "Запись" - "Микрофон" - "Свойства" - "Прослушать".
echo ПОСТАВЬТЕ галочку "Прослушивать с данного устройства" и нажмите "Применить".
echo Затем вернитесь сюда и нажмите любую клавишу.
pause >nul
start /wait "" "%EXE%" dump --all

echo.
echo === ШАГ 2 ===
echo Теперь СНИМИТЕ галочку, нажмите "Применить", вернитесь сюда и нажмите любую клавишу.
pause >nul
start /wait "" "%EXE%" dump --all

echo.
echo === ШАГ 3 ===  (автотест записи; в наушниках может на секунды появиться ваш голос)
start /wait "" "%EXE%" probe

echo.
echo Готово. Сейчас откроется лог - скопируйте его целиком и пришлите мне.
notepad "%LOG%"
pause
