@echo off
setlocal
pushd "%~dp0" || exit /b 1
where java >nul 2>&1 || (echo Нужна Java ^(JDK^): https://adoptium.net & exit /b 1)
where jarsigner >nul 2>&1 || (echo jarsigner не найден — установите JDK, а не JRE. & exit /b 1)
if not exist apktool.jar (
  echo Скачиваю apktool 2.9.3...
  powershell -NoProfile -Command "try { Invoke-WebRequest -Uri 'https://github.com/iBotPeaches/Apktool/releases/download/v2.9.3/apktool_2.9.3.jar' -OutFile 'apktool.jar' } catch { Write-Host $_.Exception.Message; exit 1 }" || (echo Не удалось скачать apktool. Скачайте apktool_2.9.3.jar и положите рядом как apktool.jar & exit /b 1)
)
if not exist release.jks (
  echo Создаю ключ подписи release.jks...
  keytool -genkeypair -keystore release.jks -alias navi -keyalg RSA -keysize 2048 -sigalg SHA256withRSA -validity 10950 -dname CN=NaviBridge -storepass navi-bridge -keypass navi-bridge || exit /b 1
)
if exist dist rmdir /s /q dist
java -jar apktool.jar b . -o dist\NaviBridge-unsigned.apk || exit /b 1
jarsigner -keystore release.jks -storepass navi-bridge -sigalg SHA256withRSA -digestalg SHA-256 -signedjar dist\NaviBridge.apk dist\NaviBridge-unsigned.apk navi || exit /b 1
echo.
echo Готово: dist\NaviBridge.apk — положите его рядом с QashqaiAppInstaller.exe.
popd
