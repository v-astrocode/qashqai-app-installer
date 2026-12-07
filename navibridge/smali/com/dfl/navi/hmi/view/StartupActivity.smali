.class public Lcom/dfl/navi/hmi/view/StartupActivity;
.super Landroid/app/Activity;
.source "StartupActivity.java"

# direct methods
.method public constructor <init>()V
    .locals 0
    invoke-direct {p0}, Landroid/app/Activity;-><init>()V
    return-void
.end method

# virtual methods
.method protected onCreate(Landroid/os/Bundle;)V
    .locals 4
    invoke-super {p0, p1}, Landroid/app/Activity;->onCreate(Landroid/os/Bundle;)V

    #PackageManager pm = getPackageManager();
    invoke-virtual {p0}, Lcom/dfl/navi/hmi/view/StartupActivity;->getPackageManager()Landroid/content/pm/PackageManager;
    move-result-object v0

    #Intent i = pm.getLaunchIntentForPackage("ru.yandex.yandexnavi");
    const-string v1, "ru.yandex.yandexnavi"
    invoke-virtual {v0, v1}, Landroid/content/pm/PackageManager;->getLaunchIntentForPackage(Ljava/lang/String;)Landroid/content/Intent;
    move-result-object v2

    if-eqz v2, :try_maps

    invoke-virtual {p0, v2}, Lcom/dfl/navi/hmi/view/StartupActivity;->startActivity(Landroid/content/Intent;)V
    invoke-virtual {p0}, Lcom/dfl/navi/hmi/view/StartupActivity;->finish()V
    return-void

    :try_maps
    const-string v1, "ru.yandex.yandexmaps"
    invoke-virtual {v0, v1}, Landroid/content/pm/PackageManager;->getLaunchIntentForPackage(Ljava/lang/String;)Landroid/content/Intent;
    move-result-object v2

    if-eqz v2, :try_rustore

    invoke-virtual {p0, v2}, Lcom/dfl/navi/hmi/view/StartupActivity;->startActivity(Landroid/content/Intent;)V
    invoke-virtual {p0}, Lcom/dfl/navi/hmi/view/StartupActivity;->finish()V
    return-void

    :try_rustore
    const-string v1, "ru.vk.store"
    invoke-virtual {v0, v1}, Landroid/content/pm/PackageManager;->getLaunchIntentForPackage(Ljava/lang/String;)Landroid/content/Intent;
    move-result-object v2

    if-eqz v2, :done

    invoke-virtual {p0, v2}, Lcom/dfl/navi/hmi/view/StartupActivity;->startActivity(Landroid/content/Intent;)V

    :done
    invoke-virtual {p0}, Lcom/dfl/navi/hmi/view/StartupActivity;->finish()V
    return-void
.end method