@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ==========================================================
echo   NIUNIA 3D ANIMATION ENGINE v2.0 (Localhost Server)
echo   Adres: http://localhost:8765/niunia_engine.html
echo   (Wymagane dla auto-ladowania GLB oraz Mikrofonu Mowa na Tekst)
echo ==========================================================
echo.
start "" "http://localhost:8765/niunia_engine.html"
python -m http.server 8765 --bind 127.0.0.1
if errorlevel 1 (
    py -m http.server 8765 --bind 127.0.0.1
)
pause
