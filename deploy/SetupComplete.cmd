@echo off
rem Windows runs this once, before the first sign-in. It leaves a way to install Nightglass by hand in case Windows skipped
rem the automatic steps. The automatic installation removes the icon again.
if exist C:\NightglassSetup\install.cmd >"%PUBLIC%\Desktop\Install Nightglass.cmd" echo @"C:\NightglassSetup\install.cmd"
exit /b 0
