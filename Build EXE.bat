@echo off
cd /d "%~dp0"
python -m pip install -q customtkinter pyinstaller
if errorlevel 1 goto failed
python -m PyInstaller --noconfirm --clean --onefile --windowed --collect-all customtkinter --icon icon.ico --add-data "icon.ico;." --name CardPayoffPlanner card_payoff_planner.py
if errorlevel 1 goto failed
echo.
echo Done. Your program is dist\CardPayoffPlanner.exe
pause
exit /b 0
:failed
echo.
echo Build failed. The reason is in the messages above.
pause
exit /b 1
