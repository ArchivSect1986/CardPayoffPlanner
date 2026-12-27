@echo off
cd /d "%~dp0"
python -m pip install -q customtkinter
python card_payoff_planner.py
if errorlevel 1 pause
