/*
 * @Author: 苏俊
 * @Date: 2026-10-20 09:44:16
 * @LastEditors: 苏俊
 * @LastEditTime: 2026-11-30 15:41:52
 * @FilePath: \UT70 tool\start.bat
 * @Description: 
 * 
 * Copyright (c) 2026 by 苏俊, All Rights Reserved. 
 */
@echo off
setlocal
call "%~dp0build.bat" -IfNeeded
if errorlevel 1 (
  echo.
  echo Build failed. Review the error above.
  pause
  exit /b 1
)
start "UT70 Power Lab" /D "%~dp0bin\Release" "%~dp0bin\Release\UT70Dashboard.exe"
