# NaviBridge — «Навигатор» (мост для кнопки NAVI и карточки лаунчера)

Лаунчер (`com.dfl.launcher`) и аппаратная кнопка NAVI запускают **явный компонент**
`com.autonavi.amapauto/com.dfl.navi.hmi.view.StartupActivity` (проверено по logcat).
Настроить другую цель нельзя (NaviAdapter — лишь протокол Amap↔ГУ), поэтому мост носит
имя пакета Amap и три «знакомых» лаунчеру activity (`StartupActivity`, `MainActivity`,
`AutoMapActivity`), каждая просто открывает **Яндекс.Навигатор** (`ru.yandex.yandexnavi`),
а если его нет — его страницу в RuStore (`market://details?id=…`) или сайт.

Готовый подписанный APK: [../NaviBridge.apk](../NaviBridge.apk).

## Установка

Проще всего — мастером: `QashqaiAppInstaller.exe`, раздел 4, кнопка «NAV → Яндекс.Навигатор».
Он повторяет проверенный сценарий (см. `deploy_all.py` из рабочей папки прошивки):

1. штатный Amap лежит в vendor-разделе (`vendor_a: app/Navi/Navi.apk`) и подписан сертификатом
   производителя — `adb install` поверх него с другой подписью невозможен;
2. поэтому: `mount -o remount,rw /vendor`, бэкап `Navi.apk.bak`, содержимое `Navi.apk`
   перезаписывается NaviBridge.apk (через `cat` — сохраняются inode, права и SELinux-контекст),
   `mount -o remount,ro /vendor`;
3. перезагрузка магнитолы (PackageManager rescan; для system/vendor-пакетов смена подписи
   при rescanе доверяется);
4. после перезагрузки: `pm enable` + `cmd package install-existing` (Amap ранее могли
   отключать для user 0), запуск компонента кнопки, просмотр logcat.
   Если vendor-пакет не подхватился, установка останавливается с ошибкой, оригинал остаётся в `Navi.apk.bak`.

Данные и карты Amap (~11 ГБ) при этом очищаются (`pm clear` + `pm uninstall --user 0`).

## Сборка из исходников

Нужны Android SDK (build-tools 35+, platform android-36; путь из `ANDROID_SDK_ROOT`/`ANDROID_HOME`)
и JDK, плюс Python-пакет `cryptography`:

```
python build_apk.py . ..\NaviBridge.apk
```

Ключ подписи — `app.key` (PEM) и `app.crt` рядом со скриптом (в репозиторий не входят:
подпишите своим ключом или используйте готовый APK).

Иконка: `powershell -ExecutionPolicy Bypass -File tools\make_icon.ps1` (мастер `icon_1024.png`, mipmap-*).
