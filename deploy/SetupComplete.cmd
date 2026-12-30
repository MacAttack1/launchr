@echo off
rem Windows runs this once, before the first sign-in. It leaves a way to install LAUNCHR by hand in case Windows skipped
rem the automatic steps. The automatic installation removes the icon again.
if exist C:\LaunchrSetup\install.cmd >"%PUBLIC%\Desktop\Install LAUNCHR.cmd" echo @"C:\LaunchrSetup\install.cmd"
exit /b 0
