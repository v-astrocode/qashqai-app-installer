#!/vendor/bin/sh
MARK="P200 SWC bridge"
LOG=/data/local/tmp/swc_bridge.log
export PATH=/system/bin:/system/xbin:/vendor/bin:/vendor/xbin:/odm/bin:/sbin
KEEP="com.p200.equalizer com.p200.cardash com.p200.swcbridge com.p200.autostart cn.tbhadb.nissan com.tafayor.killall"

rotate() {
  sz=$(stat -c %s $LOG 2>/dev/null || echo 0)
  if [ "$sz" -gt 204800 ]; then tail -n 200 $LOG > $LOG.tmp 2>/dev/null && mv $LOG.tmp $LOG; fi
}

kill3p() {
  cnt=0
  for p in $(pm list packages -3 2>/dev/null | sed 's/^package://'); do
    case " $KEEP " in *" $p "*) continue;; esac
    am force-stop "$p" 2>/dev/null && cnt=$((cnt+1))
  done
  echo "$(date '+%F %T') CLOSE ALL (HOME long press): force-stopped $cnt third-party apps" >> $LOG
}

n=0; hdown=0; hdown_ts=0
echo "$(date '+%F %T') swc bridge started (uid=$(id -u))" >> $LOG
rotate
while true; do
  logcat -v brief -s McuReceiver:V PanelBoardKeyManager:V 2>>$LOG | while read line; do
    case "$line" in
      *"gotSystemKeyValueAndState---[27,1]"*|*"gotSystemKeyValueAndState---[27,2]"*)
        input keyevent 87 2>>$LOG; n=$((n+1)); echo "$(date '+%F %T') next  #$n" >> $LOG ;;
      *"gotSystemKeyValueAndState---[26,1]"*|*"gotSystemKeyValueAndState---[26,2]"*)
        input keyevent 88 2>>$LOG; n=$((n+1)); echo "$(date '+%F %T') prev  #$n" >> $LOG ;;
      *"onKeyEventChanged:295,isDown:false"*)
        (sleep 0.6; am start -n ru.yandex.music/.main.MainScreenActivity >/dev/null 2>&1 || monkey -p ru.yandex.music -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1) &
        n=$((n+1)); echo "$(date '+%F %T') media->yandex #$n" >> $LOG ;;
      *"onKeyEventChanged:292,isDown:true"*)
        if [ "$hdown" -eq 0 ]; then hdown=1; hdown_ts=$(date +%s); fi ;;
      *"onKeyEventChanged:292,isDown:false"*)
        if [ "$hdown" -eq 1 ]; then
          hdown=0
          held=$(( $(date +%s) - hdown_ts ))
          echo "$(date '+%F %T') home released after ${held}s" >> $LOG
          if [ "$held" -ge 1 ]; then kill3p; fi
          rotate
        fi ;;
    esac
  done
  echo "$(date '+%F %T') logcat stream ended, restarting in 3 s" >> $LOG
  sleep 3
done