# دو پیشنهاد طراحی (بدون کد)

این سند فقط پیشنهاد است؛ هیچ کدی تغییر نکرده است.

## الف) اگر برنامه بدون قطع بسته شود و سرور بمیرد، چطور اینترنت برگردد؟

### وضعیت فعلی (بر اساس کد)

- تونل `PIAConfigTunnel` یک سرویس جدا (`PiaConfig.exe /service`) است که با `tunnel.dll`
  اجرا می شود و مستقل از برنامه tray باقی می ماند (`Program.cs`, `ServiceManager.cs`).
- اگر کاربر از برنامه خارج شود و گزینه «تونل را نگه دار» را انتخاب کند،
  `TrayController.ExitAsync` قبل از خروج `LeaseStore.MarkDetachedIntentional("user-exit",
  state)` را صدا می زند؛ lease به حالت `DetachedIntentional` می رود و سرویس/آداپتور/مسیرها
  دست نخورده می مانند (`TrayController.cs`, `TunnelLease.cs`).
- تسک زمان بندی شده `PIAConfigTunnelWatchdog` هر دقیقه `PiaConfig.exe watchdog` را اجرا
  می کند (`WatchdogTaskManager.cs`, `WatchdogRunner.cs`). این watchdog فقط سلامت ساختاری را
  بررسی می کند: سرویس running، آداپتور `PIAConfigTunnel` Up، مسیرهای `0.0.0.0/1` و
  `128.0.0.0/1` روی همان ifIndex و DNS روی همان ifIndex (`WatchdogLogic.cs`).
- watchdog فقط cleanup است و reconnect نمی کند (invariant 3). برای تونل detached، اگر دو
  بررسی پیاپی unhealthy باشد، `ConnectionManager.DisconnectCoreAsync` را صدا می زند و
  سرویس/آداپتور/مسیرها/DNS/session/state/lease/task را پاک می کند و اینترنت مستقیم برمی گردد
  (`WatchdogLogic.cs`, `WatchdogRunner.cs`, `ConnectionManager.cs`).
- اما اگر سرور WireGuard بمیرد ولی سرویس و آداپتور و مسیرها و DNS سر جای خود باشند
  (یعنی مرگ در سطح peer، نه سرویس)، watchdog ساختاری آن را «سالم» می بیند و هیچ کاری نمی کند.
  ترافیک همچنان به `PIAConfigTunnel` می رود، DNS تونل هم پاسخ نمی دهد (یا محلی cache می شود) و
  اینترنت کاربر عملا قطع می ماند تا کاربر دستی disconnect کند یا برنامه را باز کند. چون
  Kill-switch روشن نیست، اگر سرویس/آداپتور حذف شوند اینترنت مستقیم برمی گردد؛ مشکل این است که
  تشخیص مرگ peer در حالت بدون برنامه وجود ندارد.

### پیشنهادها (به ترتیب اولویت)

1. **تشخیص زنده بودن peer در watchdog برای تونل های detached (cleanup-only):**
   - watchdog علاوه بر سلامت ساختاری، آمار UAPI تونل (مثل `last_handshake_time` و `rx_bytes`)
     را از named pipe مخصوص تونل بخواند (بدون هیچ probe اینترنتی/public IP؛ فقط آمار محلی
     تونل). اگر تونل detached باشد و با گذشت یک بازه منطقی (مثلا بیش از دو برابر
     `RekeyAfterTime` یا چند برابر keepalive بدون handshake/rx جدید) هیچ نشانه ای از پاسخ
     سرور نباشد، این را به عنوان یک سیگنال unhealthy در نظر بگیرد و طبق سیاست دو بررسی
     پیاپی (two-check) cleanup کند تا اینترنت مستقیم برگردد.
   - این پیشنهاد باید invariant ها را رعایت کند: watchdog هرگز reconnect نکند، فقط cleanup
     کند؛ فقط منابع PIAConfig را لمس کند؛ در صورت شکست capture یا نامشخص بودن آمار تصمیم
     مخرب نگیرد؛ وابسته به public-IP probe نباشد (invariant 13).
   - باید مراقب بود تونل سالم ولی بیکار (idle) به اشتباه مرده حساب نشود: در تونل بیکار
     handshake ممکن است تا زمان rekey قدیمی باشد. باید از `PersistentKeepalive = 25` و
     تنظیمات AWG (RekeyAfterTime/KeepaliveTimeout) برای آستانه استفاده شود و تایمر محافظه کار
     باشد؛ همچنین تفاوت «هیچ rx جدید» و «handshake خیلی قدیمی» با هم سنجیده شود.
   - اگر آمار UAPI از watchdog در دسترس نباشد (سرویس/pipe جواب ندهد)، این خودش می تواند
     شاهدی بر مشکل سرویس باشد یا محافظه کارانه فقط لاگ شود.

2. **مسیر جایگزین سریع برای کاربر:** یک دکمه/فرمان فوری «بازگرداندن اینترنت» در tray و
   میانبر CLI (مثلا `disconnect --restore`) که مستقل از باز کردن پنجره کامل، تونل را پاک
   کند؛ در حالت برنامه بسته، این گزینه فقط با اجرای دوباره برنامه یا اسکریپت در دسترس است،
   ولی در حالت برنامه باز، تجربه کاربری را بهتر می کند.

3. **پیشنهاد عملیاتی برای وضعیت فعلی تا پیاده سازی:** در راهنمای کاربر و پیام خروج توضیح
   داده شود که اگر سرور بمیرد، کاربر باید «قطع اتصال» را بزند؛ همچنین گزینه ای در تنظیمات
   «در صورت قطع ارتباط سرور، به جای نگه داشتن تونل، تونل را حذف کن» وجود ندارد و می تواند
   به عنوان گزینه اختیاری در آینده اضافه شود (اگر کاربر بخواهد watchdog سریع تر حذف کند).
   اما این با طراحی «نگه داشتن تونل در خروج» تضاد دارد و باید انتخابی باشد.

4. **نکته DNS:** بعد از حذف تونل، DNS آداپتور تونل حذف می شود و DNS سیستم به حالت قبل
   برمی گردد؛ ولی DNS cache ویندوز ممکن است پاسخ های قبلی را نگه دارد (مشکل مشابه باگی که
   در `DnsResolveOkAsync` اصلاح شد). پس از cleanup، کاربر ممکن است نیاز به `ipconfig /flushdns`
   یا بستن/باز کردن برنامه داشته باشد؛ این را می توان در cleanup بعد از حذف آداپتور تونل
   انجام داد (flush DNS فقط در صورت عدم وجود آداپتور تونل).

## ب) انتظار mutex روی رشته رابط (A19)

### وضعیت فعلی (بر اساس کد)

- `TrayController.EnsureLeaseHeartbeat` از مسیرهایی مثل `RefreshStatus` (که در تایمر 4 ثانیه
  ای و رویدادها نیز صدا زده می شود) و `TryReclaimLeaseOwnership` در تیک مانیتور اجرا می شود.
  این متد به صورت همزمان روی رشته UI این کارها را انجام می دهد:
  - `NamedMutexGuard.TryAcquire(OperationMutexName, 1500, ...)`؛ سازنده `NamedMutexGuard` روی
    یک thread پس زمینه `WaitForSingleObject` می زند و تا اتمام `_acquiredSignal.Wait()` روی
    رشته UI بلاک می شود. اگر operation mutex آزاد نباشد، تا 1500 میلی ثانیه UI بلاک است
    (`TrayController.cs`, `NamedMutexGuard.cs`).
  - اگر operation mutex گرفته شود، `LeaseStore.AdoptForCurrentProcess(..., 3000)` صدا زده
    می شود که `AcquireLeaseMutex(3000)` دارد و آن هم تا 3000 میلی ثانیه روی رشته UI بلاک
    می کند (در صورت contention روی lease mutex).
- نتیجه: در بدترین حالت می تواند چند ثانیه UI را بلاک کند و پنجره «Not Responding» نشان دهد؛
  A19 باید سه حالت را جدا اندازه گیری کند: contention فقط روی operation mutex (تا 1.5s)،
  contention فقط روی lease mutex (تا 3s) و حالت ترتیبی کنترل شده. نباید فرض کرد که همیشه
  1.5+3=4.5 ثانیه است، چون اگر operation mutex گرفته نشود اصلا سراغ lease mutex نمی رود
  (`EnsureLeaseHeartbeat`).
- علاوه بر این، `RefreshStatus` در هر 4 ثانیه و در چند رویداد صدا زده می شود؛ اگر هر بار
  heartbeat را دوباره بررسی کند، هزینه contention می تواند تکرار شود.

### پیشنهادها (بدون کد)

1. **انتقال `EnsureLeaseHeartbeat` به خارج از رشته UI:**
   - `EnsureLeaseHeartbeat` را async و روی thread pool اجرا کنید (مثلا یک `Task.Run` با
     محافظ in-flight تا دو اجرای همزمان نداشته باشیم) و نتیجه (شروع/به روزرسانی heartbeat یا
     خطا) را با `Dispatcher.BeginInvoke` به UI برگردانید. در این صورت بلوک شدن mutex روی
     رشته UI رخ نمی دهد.
   - `NamedMutexGuard` برای این کار باید یک API غیرهمزمان (مثلا `TryAcquireAsync`) داشته باشد
     که `_acquiredSignal.Wait()` را روی thread pool انجام دهد یا از `TaskCompletionSource`
     استفاده کند؛ در غیر این صورت اگر متد async شود ولی همچنان `TryAcquire` همزمان صدا زده
     شود، بلاک شدن از بین نمی رود (چون Wait داخل سازنده است).
   - `LeaseStore.AdoptForCurrentProcess` را نیز باید در همان کار پس زمینه صدا زد، نه روی
     Dispatcher؛ عملیات فایل/مutex طولانی نباید روی رشته UI باشد.

2. **کاهش دفعات فراخوانی:**
   - `EnsureLeaseHeartbeat` را در `RefreshStatus` هر تیک صدا نزنید؛ فقط وقتی لازم است
     (startup، connect، تغییر مالکیت واقعی، بازگشت از خطا) با یک پرچم/زمان بندی حداقلی.
   - `TryReclaimLeaseOwnership` که در هر تیک مانیتور ownership را چک می کند و در صورت لزوم
     `EnsureLeaseHeartbeat` را صدا می زند، می تواند خودش به صورت async اجرا شود و نتیجه را
     به UI بدهد.

3. **حفظ رفتار fail-closed و ترتیب:**
   - نباید به خاطر async شدن، lease بدون گرفتن operation mutex تغییر کند (A18). ترتیب
     operation mutex -> lease mutex -> heartbeat باید حفظ شود و در صورت timeout، fail-closed
     بماند و لاگ `PC-8147`/`PC-8212` ثبت شود.
   - در زمان خروج برنامه، `TrayController.ExitAsync` باید منتظر کار پس زمینه باشد یا آن را
     به درستی cancel کند تا heartbeat پس از shutdown دوباره lease نسازد.
   - برای UI responsiveness، می توان یک in-flight flag مشابه `_probing` مانیتور داشت تا
     درخواست های تکراری صف نشوند.

4. **معیار پذیرش A19 پیشنهادی (نیاز به تایید مالک):**
   - مثلث قبل: تأخیر dispatcher/input p95 <= 250ms و حداکثر <= 1000ms، بدون پنجره
     Not Responding و بدون توقف message pump بیش از 2000ms، و بازگشت heartbeat حداکثر
     10 ثانیه پس از آزاد شدن mutex.
   - این اعداد در طراحی Phase 0.2C به عنوان پیشنهاد آمده اند و باید قبل از اجرای A19 توسط
     مالک تایید شوند.

این سند فقط پیشنهاد است و هیچ کدی تغییر نکرده است.
