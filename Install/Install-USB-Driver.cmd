@echo off
setlocal
echo EasyWall - Silicon Labs CP210x USB illesztoprogram telepitese
echo A telepitest rendszergazdakent kell futtatni.
pnputil.exe /add-driver "%~dp0CP210x_Universal_Windows_Driver\*.inf" /subdirs /install
if errorlevel 1 (
  echo A telepites sikertelen. Futtasd a fajlt rendszergazdakent, vagy hasznald az Eszkozkezelot.
  pause
  exit /b 1
)
echo A CP210x illesztoprogram telepitese befejezodott. Ellenorizd a COM portot az Eszkozkezeloben.
pause
exit /b 0
