@echo off
REM ============================================================================
REM  FPS_Training Tool —— Standalone Windows 构建脚本
REM  在 Windows 真机上出包，沿用当前工程的 Scripting Backend 设置
REM  （Project Settings > Player > Other Settings），不会强制切换到 IL2CPP。
REM
REM  前置：
REM    1) 先关闭 Unity 编辑器 —— batchmode 需要独占 Library 锁。
REM    2) Unity Hub 安装 2022.3.62f3 及对应的 Windows Build Support 模块。
REM
REM  用法：在项目根目录双击运行，或在 cmd/PowerShell 中执行 build_windows.bat。
REM  若 Unity 不在默认路径，可先设置环境变量再运行：
REM        set "UNITY=D:\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe"
REM        build_windows.bat
REM ============================================================================
setlocal

REM ---- 工程目录固定为脚本所在目录（本脚本应位于工程根目录） ----
SET "PROJECT=%~dp0"

REM ---- Unity 路径：优先使用外部预设的 UNITY，否则用 Hub 默认安装位置 ----
IF NOT DEFINED UNITY SET "UNITY=%ProgramFiles%\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe"

IF NOT EXIST "%UNITY%" (
  echo 错误：未找到 Unity 编辑器：%UNITY%
  echo 请安装 Unity 2022.3.62f3，或用 UNITY 环境变量指定 Unity.exe 路径。
  exit /b 1
)

SET "OUT=%PROJECT%Build\Windows\FPS_Training.exe"
SET "LOG=%PROJECT%Build\build_windows.log"

IF NOT EXIST "%PROJECT%Build" mkdir "%PROJECT%Build"

REM 防御：清理可能残留的 WebGL 专用 csc.rsp（桌面端会让构建失败），连同自动生成的 .meta
IF EXIST "%PROJECT%Assets\csc.rsp" del /q "%PROJECT%Assets\csc.rsp"
IF EXIST "%PROJECT%Assets\csc.rsp.meta" del /q "%PROJECT%Assets\csc.rsp.meta"

"%UNITY%" -batchmode -quit ^
  -projectPath "%PROJECT%" ^
  -buildWindows64Player "%OUT%" ^
  -logFile "%LOG%"

IF ERRORLEVEL 1 (
  echo 构建失败：Unity 返回非零退出码，详见 %LOG%
  exit /b 1
)

REM Unity batchmode 即便构建失败也可能 exit 0，需按编译错误和产物判定
findstr /C:"error CS" "%LOG%" >nul 2>&1
IF NOT ERRORLEVEL 1 (
  echo 构建失败：存在编译错误，详见 %LOG%
  exit /b 1
)

IF NOT EXIST "%OUT%" (
  echo 构建失败：未生成 %OUT%，详见 %LOG%
  exit /b 1
)

echo ============================================
echo 构建完成。运行游戏：
echo   %OUT%
echo 构建日志： %LOG%
echo ============================================
endlocal
