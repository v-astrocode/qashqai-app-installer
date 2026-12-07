package com.dfl.navi.hmi.view;

import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Toast;

/** «Мост»: пакет Amap, но открывает Яндекс.Навигатор (или его страницу в RuStore). */
public class Bridge extends Activity {
    static final String YANDEX = "ru.yandex.yandexnavi";
    static final String RUSTORE = "ru.vk.store";

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        PackageManager pm = getPackageManager();
        Intent i = pm.getLaunchIntentForPackage(YANDEX);
        if (i != null) {
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            startActivity(i);
        } else {
            Toast.makeText(this, "Установите Яндекс Навигатор через RuStore", Toast.LENGTH_LONG).show();
            Intent m = new Intent(Intent.ACTION_VIEW, Uri.parse("market://details?id=" + YANDEX));
            m.setPackage(RUSTORE);
            try {
                startActivity(m);
            } catch (Exception e) {
                Intent w = new Intent(Intent.ACTION_VIEW, Uri.parse("https://rustore.ru/catalog/app/" + YANDEX));
                w.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                try { startActivity(w); } catch (Exception e2) { /* ignore */ }
            }
        }
        finish();
    }
}
