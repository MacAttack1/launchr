@echo off
rem Windows runs this once, before the first sign-in. It leaves a way to install Vela by hand in case Windows skipped
rem the automatic steps. The automatic installation removes the icon again.
if exist C:\VelaSetup\install.cmd >"%PUBLIC%\Desktop\Install Vela.cmd" echo @"C:\VelaSetup\install.cmd"
exit /b 0
