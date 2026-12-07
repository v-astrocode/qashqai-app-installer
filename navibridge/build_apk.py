# -*- coding: utf-8 -*-
"""Сборка APK: aapt2 -> javac -> d8 -> zipalign -> apksigner. python build_apk.py [app_dir] [out.apk]

Нужны: Android SDK (build-tools 35+, platform android-36) и JDK.
Путь к SDK берётся из ANDROID_SDK_ROOT / ANDROID_HOME.
Ключ подписи: app.key (PEM) и app.crt рядом со скриптом; если их нет —
просто используйте готовый NaviBridge.apk из корня репозитория.
"""
import os, sys, shutil, glob, zipfile, subprocess

ROOT = os.path.dirname(os.path.abspath(__file__))
SDK = (os.environ.get('ANDROID_SDK_ROOT') or os.environ.get('ANDROID_HOME')
       or os.path.expanduser(r'~\.bubblewrap\android_sdk'))
_bts = sorted(glob.glob(os.path.join(SDK, 'build-tools', '*')))
BT = _bts[-1] if _bts else os.path.join(SDK, 'build-tools', '35.0.0')
ANDROID_JAR = os.path.join(SDK, 'platforms', 'android-36', 'android.jar')
if not os.path.isfile(ANDROID_JAR):
    _jars = sorted(glob.glob(os.path.join(SDK, 'platforms', '*', 'android.jar')))
    ANDROID_JAR = _jars[-1] if _jars else ANDROID_JAR
KEY = os.path.join(ROOT, 'app.key')
CERT = os.path.join(ROOT, 'app.crt')
def run(*cmd):
    print('>', ' '.join(os.path.basename(c) if i == 0 else c for i, c in enumerate(cmd)), flush=True)
    r = subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8', errors='replace')
    if r.returncode != 0:
        print(r.stdout); print(r.stderr); sys.exit('ERROR ' + os.path.basename(cmd[0]))
    elif r.stderr.strip() and 'WARNING' not in r.stderr: print(r.stderr.strip())
def build(app, final):
    out = os.path.join(app, 'build'); shutil.rmtree(out, ignore_errors=True)
    for d in ('flat', 'classes', 'dex'): os.makedirs(os.path.join(out, d))
    flats = []
    for root, _, files in os.walk(os.path.join(app, 'res')):
        for f in files:
            flats.append(os.path.join(root, f))
    for f in flats:
        run(os.path.join(BT, 'aapt2.exe'), 'compile', '-o', os.path.join(out, 'flat'), f)
    base = os.path.join(out, 'base.apk')
    run(os.path.join(BT, 'aapt2.exe'), 'link', '-o', base, '-I', ANDROID_JAR, '--manifest', os.path.join(app, 'AndroidManifest.xml'), '--min-sdk-version', '26', '--target-sdk-version', '28', *glob.glob(os.path.join(out, 'flat', '*')))
    srcs = glob.glob(os.path.join(app, 'src', '**', '*.java'), recursive=True)
    run('javac', '-encoding', 'UTF-8', '--release', '8', '-nowarn', '-Xlint:-options', '-cp', ANDROID_JAR, '-d', os.path.join(out, 'classes'), *srcs)
    classes = glob.glob(os.path.join(out, 'classes', '**', '*.class'), recursive=True)
    run('java', '-cp', os.path.join(BT, 'lib', 'd8.jar'), 'com.android.tools.r8.D8', '--release', '--min-api', '26', '--lib', ANDROID_JAR, '--output', os.path.join(out, 'dex'), *classes)
    unaligned = os.path.join(out, 'unaligned.apk'); shutil.copy(base, unaligned)
    with zipfile.ZipFile(unaligned, 'a', zipfile.ZIP_DEFLATED) as z: z.write(os.path.join(out, 'dex', 'classes.dex'), 'classes.dex')
    aligned = os.path.join(out, 'aligned.apk')
    run(os.path.join(BT, 'zipalign.exe'), '-p', '-f', '4', unaligned, aligned)
    if not (os.path.isfile(KEY) and os.path.isfile(CERT)):
        sys.exit('Нет ключа подписи (app.key/app.crt рядом с build_apk.py). Положите свой ключ '
                 'или используйте готовый NaviBridge.apk из корня репозитория.')
    from cryptography.hazmat.primitives import serialization
    key = serialization.load_pem_private_key(open(KEY, 'rb').read(), None)
    pk8 = os.path.join(out, 'app.pk8')
    open(pk8, 'wb').write(key.private_bytes(serialization.Encoding.DER, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
    run('java', '-jar', os.path.join(BT, 'lib', 'apksigner.jar'), 'sign', '--v1-signing-enabled', 'true', '--v2-signing-enabled', 'true', '--key', pk8, '--cert', CERT, '--out', final, aligned)
    os.remove(pk8)
    run('java', '-jar', os.path.join(BT, 'lib', 'apksigner.jar'), 'verify', final)
    print('OK:', final, os.path.getsize(final), 'bytes')
if __name__ == '__main__':
    build(sys.argv[1], sys.argv[2])