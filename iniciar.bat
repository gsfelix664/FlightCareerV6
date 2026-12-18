@echo off
cd /d "%~dp0"
dotnet run --project src\FlightCareer.UI
if errorlevel 1 pause
