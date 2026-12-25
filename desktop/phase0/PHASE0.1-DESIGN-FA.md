# Phase 0.1 — طراحی watchdog مستقل، مالکیت تونل و اصلاح state خراب

وضعیت: **فقط سند طراحی و بازبینی محدود** — هیچ کد محصولی، رفتار شبکه، IPv6، چرخه اتصال، UI یا قابلیت سرورها در این فاز تغییر نکرده است. پیاده‌سازی watchdog منوط به تأیید شماست.

این سند جایگزین جزئیات بخش‌های مالکیت، سیاست بازیابی و امنیت سند اولیه `desktop/phase0/WATCHDOG-DESIGN.md` است؛ آن سند به‌عنوان پیشنهاد اولیه Phase 0 حفظ می‌شود.

---

## 1. معماری نهایی پیشنهادی watchdog

- **بدون سرویس ویندوزی جدید و بدون فایل PowerShell نصب‌شده روی سیستم.** یک Scheduled Task ثابت به نام `PIAConfigTunnelWatchdog` تنها مکانیزم مستقل است.
- تسک با کاربر `NT AUTHORITY\SYSTEM` (SID `S-1-5-18`)، بالاترین دسترسی، مخفی و بدون رمز ذخیره‌شده اجرا می‌شود.
- Action تسک فقط خود برنامه است: `"C:\Program Files\PiaConfig\PiaConfig.exe" watchdog` (مسیر واقعی نصب؛ آرگومان ثابت). یک پردازش کوتاه‌عمر (چند ثانیه) اجرا می‌شود و خارج می‌شود؛ هر ۶۰ ثانیه تکرار می‌شود.
- دستور داخلی `watchdog` از همان مسیر تست‌شده cleanup در `ConnectionManager.DisconnectCoreAsync` و `NetworkOps` استفاده می‌کند؛ منطق شبکه جدید یا موازی ساخته نمی‌شود.
- Task Scheduler با `MultipleInstancesPolicy = IgnoreNew` تنظیم می‌شود و برنامه نیز هنگام ورود به `watchdog` یک mutex سراسری می‌گیرد (بخش 4).
- مانیتور درون‌برنامه‌ای فعلی tray به‌عنوان مسیر سریع حفظ می‌شود؛ watchdog فقط نقش پشتیبان مستقل از عمر UI را دارد.
- **همه دستورهای connect/disconnect/cleanup و watchdog** باید یک mutex سراسری مشترک برای عملیات تونل بگیرند (`Global\PiaConfigTunnelOperationMutex`) تا watchdog در میانه connect، disconnect یا reconnect متعلق به UI دخالت نکند. در صورت مشغول بودن mutex، tick فعلی watchdog بدون تغییر چیزی خارج می‌شود و tick بعدی دوباره تلاش می‌کند.
- clean disconnect موفق، تسک را حذف می‌کند؛ اگر cleanup ناقص باشد تسک می‌ماند تا tickهای بعدی cleanup idempotent را کامل کنند.

## 2. مدل مالکیت و heartbeat (رفع سناریوی خروج عمدی UI)

### فایل مالکیت/اجاره (`tunnel-lease.json`)

در کنار `state.json` در `%ProgramData%\PiaConfig` یک فایل اجاره با ACL محدود ساخته می‌شود (فیلدهای پیشنهادی):

- `connectionId` (GUID یکتا برای هر اتصال)
- `mode`: یکی از `Connecting`، `OwnedActive`، `DetachedIntentional`، `DetachedObserved`
- `reason`: `user-exit`، `cli-connect`، `owner-lost`، `owner-unresponsive`، `startup-adopt`
- `ownerPid`، `ownerProcessStartUtc`، `ownerSessionId` (برای تشخیص استفاده مجدد PID)
- `processHeartbeatUtc` (توسط یک تایمر پس‌زمینه در پردازش مالک هر ۱۰ ثانیه؛ مستقل از message loop رابط کاربری)
- `monitorHeartbeatUtc` (توسط حلقه مانیتور مالک در هر tick؛ اگر UI هنگ کند این زمان کهنه می‌شود)
- `updatedAtUtc`، `tunnelServiceName`، `adapterName`، `endpointIp`، `endpointIfIndex`، `endpointNextHop`
- `exePath` (مسیر اجرایی مورد انتظار برای بررسی امنیتی تسک)

این فایل هیچ رمز یا توکنی ندارد و فقط با atomic write (فایل موقت + rename) و تحت mutex عملیات نوشته می‌شود. `state.json` همچنان برای وضعیت اتصال و baseline نگه داشته می‌شود، اما مالکیت تونل و تصمیم‌های watchdog بر اساس `tunnel-lease.json` + وضعیت واقعی سرویس/آداپتور است، نه فقط `state.json`.

### وضعیت‌ها و تفکیک سناریوها

| وضعیت | تشخیص | رفتار watchdog |
|---|---|---|
| UI باز و تونل فعال (`OwnedActive`) | `mode=OwnedActive`، پردازش با PID+زمان شروع وجود دارد، `processHeartbeatUtc` و `monitorHeartbeatUtc` تازه‌اند | passive؛ هیچ cleanup یا reconnect انجام نمی‌دهد (ریسک رقابت با reconnect مالک را ندارد) |
| پنجره اصلی بسته اما tray زنده است | پردازش tray همان مالک است و heartbeat ادامه دارد | مانند `OwnedActive`؛ بستن پنجره مالکیت را تغییر نمی‌دهد |
| خروج عمدی از tray با انتخاب «خروج بدون قطع اتصال» | قبل از خروج، برنامه عمداً `mode=DetachedIntentional, reason=user-exit` می‌نویسد و heartbeat را متوقف می‌کند | هرگز صرفاً به‌خاطر توقف heartbeat تونل را قطع نمی‌کند؛ تونل سالم را دست‌نخورده نگه می‌دارد و فقط سلامت آن را پایش می‌کند |
| `connect` از CLI | پس از موفقیت اتصال، پیش از خروج پردازش، `mode=DetachedIntentional, reason=cli-connect` نوشته می‌شود | همان رفتار خروج عمدی؛ تونل سالم دست‌نخورده می‌ماند |
| UI کرش کرد | پردازش با PID+زمان شروع دیگر وجود ندارد یا `processHeartbeatUtc` بیش از آستانه کهنه است | ابتدا سلامت واقعی تونل بررسی می‌شود: اگر سالم بود به `DetachedObserved, reason=owner-lost` تبدیل و تونل حفظ می‌شود (بدون قطع ناخواسته)؛ اگر ناسالم/ناسازگار بود cleanup کامل |
| UI هنگ یا بی‌پاسخ شد | پردازش زنده است اما `monitorHeartbeatUtc` بیش از آستانه (پیشنهاد ۱۲۰ ثانیه) کهنه شده است | مانند owner-lost؛ اگر تونل سالم است adopt و پایش ادامه می‌یابد؛ در صورت ناسالم بودن cleanup |
| سرویس/آداپتور تونل ناگهان متوقف یا حذف شد | وضعیت واقعی سرویس `PIAConfigTunnel` یا آداپتور آن با وضعیت فعال lease/state ناسازگار است | اگر مالک زنده است، مانیتور مالک تصمیم reconnect می‌گیرد و watchdog دخالت نمی‌کند؛ اگر مالک detached یا ازدست‌رفته است، پس از دو tick پیاپی ناسالمی، cleanup PIAConfig-owned اجرا می‌شود (بدون reconnect خودکار) |
| حالت یتیم/ناسازگار | منابع `PIAConfigTunnel` وجود دارند اما state/lease معتبر نیست، یا state/lease اتصال را نشان می‌دهد ولی هیچ منبع `PIAConfigTunnel` وجود ندارد | در حالت اول cleanup مبتنی بر منابع واقعی (بخش 5)؛ در حالت دوم بدون دست‌زدن به شبکه، فایل‌های state/lease نامعتبر قرنطینه/پاک‌سازی می‌شوند |
| غیرفعال | نه state و نه lease و نه سرویس/آداپتور `PIAConfigTunnel` وجود دارد | تسک watchdog حذف/غیرفعال می‌شود |

### اعتبار مالکیت مستقل از پردازش UI

- خود تسک `SYSTEM` و فایل اجاره روی دیسک (با ACL محدود) مرجع تصمیم‌اند؛ watchdog به presence یا پاسخ UI وابسته نیست.
- `DetachedIntentional` یک قصد صریح و پایدار است که با heartbeat اثبات نمی‌شود؛ از این رو خروج عمدی UI با کرش اشتباه گرفته نمی‌شود.
- اگر کاربر بعداً برنامه tray را دوباره باز کند و تونل از حالت detached فعال باشد، برنامه جدید می‌تواند با همان `connectionId` مالکیت را به `OwnedActive` با PID جدید منتقل کند؛ تسک watchdog بدون تغییر می‌ماند.
- در کرش/هنگ، اگر تونل سالم باشد watchdog آن را نمی‌کشد؛ فقط مالکیت را به حالت observed منتقل می‌کند. این تصمیم نقطه باز تأیید (بخش 8) است؛ گزینه سخت‌گیرانه‌تر «cleanup در هر owner-lost حتی با تونل سالم» نیز قابل انتخاب است.

## 3. سیاست بازیابی cleanup-only

در این نسخه هیچ reconnect خودکاری توسط watchdog انجام نمی‌شود؛ فقط cleanup امن منابع PIAConfig و بازگرداندن اینترنت عادی.

### شرایطی که cleanup را trigger می‌کند

1. مالک detached (`DetachedIntentional` یا `DetachedObserved`) یا owner-lost است و تونل ناسالم یا ناسازگار است:
   - سرویس `PIAConfigTunnel` وجود ندارد یا Stopped است در حالی که lease/state اتصال را فعال می‌داند.
   - آداپتور `PIAConfigTunnel` وجود ندارد یا Up نیست.
   - routes یا DNS مربوط به آداپتور فعلی `PIAConfigTunnel` ناقص/باقی‌مانده است.
   - probe خروجی عمومی (اختیاری، دو بار پیاپی) شکست بخورد یا IP عمومی برابر baseline پیش از اتصال شود (نشت به مسیر عادی).
2. منابع `PIAConfigTunnel` وجود دارند اما state و lease معتبر نیستند (حالت یتیم/ناسازگار).
3. cleanup قبلی ناقص مانده و `state.json`/lease هنوز وجود دارد (tickهای بعدی با backoff منظم ادامه می‌دهند).
4. خطای قابل‌تشخیص در حین اتصال که مالک مرده است (مثلاً `Connecting` با heartbeat کهنه و سرویس نیمه‌ساخته).

### شرایطی که تونل سالم باید دست‌نخورده بماند

1. `OwnedActive` با heartbeat معتبر: watchdog هیچ cleanupای انجام نمی‌دهد؛ حتی اگر سرویس لحظه‌ای stopped شود، تصمیم reconnect/cleanup با مالک است.
2. `DetachedIntentional` با تونل سالم: خروج عمدی UI هرگز باعث قطع تونل نمی‌شود.
3. `DetachedObserved` (adopt شده از کرش/هنگ) با تونل سالم: تا زمانی که سلامت حفظ شود، تونل ادامه دارد.
4. حالت بدون منابع `PIAConfigTunnel` و بدون تونل فعال: هیچ cleanup شبکه‌ای اجرا نمی‌شود؛ فقط فایل‌های state/lease نامعتبر در صورت لزوم قرنطینه می‌شوند.
5. مالک زنده در حال connect/reconnect است: mutex عملیات مشترک باعث می‌شود watchdog صبر کند و tick را رد کند.

### آستانه‌های پیشنهادی (برای تأیید)

- tick تسک: ۶۰ ثانیه
- heartbeat پردازش: هر ۱۰ ثانیه، کهنگی > ۴۵ ثانیه (یا نبود PID+زمان شروع)
- heartbeat مانیتور: کهنگی > ۱۲۰ ثانیه (UI هنگ)
- ناسالمی تونل: دو tick پیاپی (حدود ۲ دقیقه) پیش از cleanup، برای حذف نوسان‌های گذرا
- backoff cleanup ناموفق: tick بعدی ۶۰ ثانیه بعد، بدون حلقه سریع

## 4. مدل امنیتی Scheduled Task

- **ایجاد و به‌روزرسانی:** فقط برنامه با دسترسی Administrator (که manifest آن از قبل `requireAdministrator` است) یا installer می‌تواند تسک را با Task Scheduler API و `TASK_CREATE_OR_UPDATE` بسازد/به‌روز کند. نام تسک ثابت `PIAConfigTunnelWatchdog` است. watchdog در حال اجرا اجازه تغییر تعریف تسک را ندارد.
- **ACL تسک و محافظت از تغییر توسط کاربران عادی:** هنگام ثبت، یک security descriptor صریح داده می‌شود که فقط `SYSTEM` و `Administrators` کنترل کامل دارند (برای مثال DACL معادل `D:(A;;GA;;;SY)(A;;GA;;;BA)`). مسیر ذخیره تسک در `%SystemRoot%\System32\Tasks` نیز توسط ویندوز محافظت می‌شود؛ پس از ساخت، وجود تسک، principal بودن `SYSTEM` و RunLevel Highest بررسی می‌شود. کاربران عادی نباید بتوانند تسک را تغییر دهند، حذف کنند یا trigger آن را عوض کنند.
- **اعتبارسنجی مسیر executable:** مسیر با `Path.GetFullPath` نرمال‌سازی و بررسی می‌شود: مطلق، موجود، بدون reparse point/symlink، و ترجیحاً زیر `%ProgramFiles%\PiaConfig` با ACL فقط‌نویسنده Administrator/SYSTEM. مسیر در Action با کوتیشن ثابت نوشته می‌شود. اگر برنامه از مسیر توسعه/کاربری اجرا شود، سیاست پیشنهادی: نصب تسک فقط برای مسیر نصب امن مجاز است یا هشدار ثبت می‌شود (نیاز به تصمیم، بخش 8).
- **اعتبارسنجی آرگومان ثابت:** Action فقط `"<exe path>" watchdog` است؛ هیچ اسکریپت، `cmd`، `powershell` یا ورودی کاربر در تعریف تسک نیست. parser برنامه فقط دستور ثابت `watchdog` را می‌پذیرد و آرگومان آزاد (مسیر، region، دستور) را نمی‌پذیرد/تأیید می‌کند. `exePath` ثبت‌شده در lease نیز هنگام اجرا با مسیر پردازش جاری مقایسه می‌شود.
- **مجوزهای heartbeat/lease و state:** پوشه `%ProgramData%\PiaConfig` از قبل با `icacls /inheritance:r /grant:r *S-1-5-18:F *S-1-5-32-544:F` سخت‌سازی شده است (فقط SYSTEM و Administrators کنترل کامل؛ وراثت حذف). فایل‌های `tunnel-lease.json`، `watchdog.heartbeat` (در صورت جدا بودن) و `state.json` باید با همان ACL ساخته/به‌روز شوند؛ نوشتن atomic با فایل موقت + rename. هیچ کاربر عادی دسترسی نوشتن/خواندن ندارد؛ هیچ secretی در آن‌ها نیست. فایل‌های قرنطینه state هم در همین پوشه می‌مانند.
- **امنیت mutex سراسری:** mutexهای `Global\PiaConfigTunnelOperationMutex` و `Global\PiaConfigTunnelWatchdogMutex` با security descriptor محدود به `SYSTEM` و `Administrators` ساخته می‌شوند (نه Everyone/Users) تا کاربر عادی نتواند mutex را باز کند، بگیرد یا سیگنال دهد. Mutex watchdog کوتاه‌مدت و در کل طول tick نگه داشته می‌شود؛ در صورت busy بودن، tick با log rate-limited رد می‌شود.
- **جلوگیری از اجرای تکراری:** نام ثابت تسک + `MultipleInstancesPolicy=IgnoreNew` + mutex `Global\PiaConfigTunnelWatchdogMutex` + verify یکتایی action/trigger. اگر تسک تکراری/قدیمی با نام دیگر پیدا شد، watchdog فقط نام ثابت را می‌شناسد و برنامه نسخه‌های قبلی خود را به‌روزرسانی می‌کند (نام‌های دیگر را حذف نمی‌کند مگر با پیشوند `PIAConfigWatchdog` که خودش ساخته باشد).
- **شرایط حذف تسک:** فقط پس از disconnect کامل و تأییدشده (یا uninstall) تسک حذف می‌شود؛ اگر cleanup ناقص است تسک می‌ماند. اگر تسک بعداً بدون تونل اجرا شود و هیچ state/lease/سرویس/آداپتوری نباشد، خودش تسک را حذف می‌کند.
- **رفتار uninstaller:** ابتدا برنامه/tunnel را متوقف و disconnect می‌کند؛ سپس تسک `PIAConfigTunnelWatchdog` را حذف می‌کند (فراخوانی API برنامه + fallback `schtasks /delete /tn PIAConfigTunnelWatchdog /f`) و در صورت خطا log می‌کند؛ سپس فایل‌ها را حذف می‌کند. اگر حذف تسک ناموفق باشد، تلاش دوباره/هشدار ثبت می‌شود و uninstaller منابع PIAConfig را نیمه‌کاره رها نمی‌کند.
- **بازیابی پس از نصب یا حذف ناقص تسک:** ساخت/به‌روزرسانی idempotent است و پس از create، وجود/principal/action بررسی می‌شود؛ اگر تأیید نشد تسک ناقص حذف و اتصال قبل از ساخت سرویس متوقف می‌شود (سیاست fail-safe پیشنهادی). اگر برنامه بین ساخت تسک و ایجاد تونل کرش کند، tick بعدی تسک بدون منابع، خودش را حذف می‌کند. اگر حذف تسک در disconnect ناموفق بماند، تسک با state/lease باقی می‌ماند و tick بعدی cleanup و حذف را کامل می‌کند. مالک زنده در هر چرخه مانیتور (مثلاً هر ۳۰ ثانیه) وجود تسک را بررسی و در صورت نبود، آن را بازسازی می‌کند (با log).
- **عدم ذخیره secret:** تعریف تسک فقط مسیر، آرگومان ثابت `watchdog`، principal `SYSTEM`، trigger/timeout و تنظیمات اجراست؛ هیچ رمز، توکن، کلید یا credential در XML تسک ذخیره نمی‌شود.

## 5. اصلاح پیشنهادی startup برای state.json خراب

### علت یافته Phase 0

`QuickStatus.StateExists` از `StateStore.Load()` پر می‌شود و `Load` در صورت JSON خراب `null` برمی‌گرداند؛ بنابراین `TrayApp.RunStartupRecoveryAsync` فایل خراب را «باقی‌مانده» تشخیص نمی‌دهد و آن را رها می‌کند. در مقابل، `disconnect` CLI چون `state=null` می‌بیند و `Fully=true` می‌گیرد، فایل خراب را حذف می‌کند؛ این ناهمگونی باید برطرف شود.

### استراتژی اصلاح (بدون تغییر کد در این فاز)

1. **تشخیص مشترک:** یک منطق مشترک برای startup tray، `disconnect` CLI و `connect` pre-cleanup تعریف شود که به‌جای تکیه بر state قابل‌تجزیه:
   - وجود فایل `state.json`؛
   - معتبر/خراب بودن JSON؛
   - وجود واقعی سرویس `PIAConfigTunnel` (SCM)؛
   - وجود واقعی آداپتور با نام دقیق `PIAConfigTunnel` و ifIndex فعلی آن؛
   - وجود `tunnel-lease.json` معتبر؛
   - وجود routes/DNS متعلق به آداپتور فعلی را از snapshot واقعی بررسی کند.
2. **state خراب/نامعتبر + بدون هیچ منبع `PIAConfigTunnel`:**
   - هیچ cleanup شبکه‌ای اجرا نشود؛ هیچ route/DNS/servisi لمس نشود.
   - فایل خراب **قرنطینه** شود: rename اتمی به نامی مثل `state.corrupt-20261225T121500Z.json` در همان پوشه با همان ACL (فایل اصلی حفظ می‌شود برای عیب‌یابی؛ حذف مستقیم لازم نیست). سقف نگهداری مثلاً ۵ فایل آخر پیشنهاد می‌شود.
   - log با کد جدید (مثلاً `PC-8144`) و بدون secret.
3. **state خراب/ناموجود + وجود سرویس/آداپتور `PIAConfigTunnel`:**
   - NEVER حذف منابع شبکه فقط به‌خاطر خرابی state.
   - cleanup مبتنی بر منابع واقعی: توقف/حذف فقط سرویس `PIAConfigTunnel`؛ حذف routes/DNS فقط روی ifIndex آداپتور فعلی `PIAConfigTunnel` (که با نام دقیق و `-IncludeHidden` پیدا می‌شود، نه `state.TunnelIfIndex`).
   - اگر `tunnel-lease.json` معتبر است، اطلاعات endpoint (`endpointIp`/`endpointIfIndex`/`endpointNextHop`) از آن گرفته می‌شود؛ در غیر این صورت endpoint /32 فقط در صورتی حذف می‌شود که یک route با tuple دقیق `prefix/32 + ifIndex + nextHop` از lease/state وجود داشته باشد. اگر هیچ metadata معتبری نبود، endpoint /32 دست‌نخورده می‌ماند و در log به‌عنوان residue نامشخص ثبت می‌شود (برای جلوگیری از حذف اشتباه route آداپتور فیزیکی).
   - پس از cleanup، snapshot routes/DNS قبل و بعد مقایسه شود؛ اگر cleanup کامل بود، state قرنطینه و lease حذف شود؛ اگر ناقص بود، lease/state (یا کپی قرنطینه) بماند و watchdog/CLI در تلاش بعدی کامل کند.
4. **state معتبر + بدون منبع:** بدون cleanup شبکه‌ای؛ state در صورت کهنه بودن/عدم اتصال واقعی با همان منطق قرنطینه یا حذف امن شود (نیاز به تصمیم دقیق در پیاده‌سازی؛ رفتار فعلی `disconnect` را می‌توان حفظ کرد اما startup هم باید همان رفتار را داشته باشد).
5. **یکپارچگی CLI و tray startup:** هر دو از یک تابع مشترک «بازبینی/بازیابی باقی‌مانده‌ها» استفاده کنند؛ تفاوت تنها در این است که startup tray در صورت اتصال واقعی healthy (سرویس Running و آداپتور Up) نباید تونل را قطع کند (مطابق رفتار فعلی که تونل را adopt می‌کند). `disconnect` CLI در حالت corrupt هم به‌جای حذف مستقیم، قرنطینه کند. `connect` pre-cleanup هم همین منطق را به کار گیرد تا رفتار سه مسیر یکسان باشد.
6. **عدم استفاده از ifIndex کهنه:** هر حذف route/DNS باید با ifIndex آداپتور فعلی `PIAConfigTunnel` یا tuple کامل و تأییدشده endpoint انجام شود؛ هیچ‌گاه `state.TunnelIfIndex` به‌تنهایی برای حذف از آداپتور دیگر استفاده نشود. (اصلاح `706e87a` و آزمون‌های Phase 0 این رفتار را برای حالت بدون تونل تأیید کرده‌اند.)
7. **حفظ routes/DNS بی‌ربط:** قبل و بعد از cleanup snapshot کامل IPv4 و IPv6 routes و DNS گرفته شود و در صورت تغییر غیرمنتظره هشدار/log ثبت شود؛ فقط منابع PIAConfig لمس شوند.

### پیشنهاد تست‌های این اصلاح (قبل از پیاده‌سازی)

- unit test برای منطق مشترک تشخیص: missing/corrupt/valid state × وجود/عدم وجود سرویس/آداپتور/lease.
- تست واقعی ویندوز بدون credential (توسعه‌ی `verify-phase0.ps1`):
  - state خراب + بدون سرویس/آداپتور: فقط قرنطینه، routes/DNS/سرویس‌های بی‌ربط بدون تغییر.
  - state خراب + سرویس/آداپتور ساختگی `PIAConfigTunnel` (شبیه‌سازی با سرویس dummy و آداپتور واقعی در صورت امکان، یا حداقل تست منطق Decide): cleanup فقط PIAConfig-owned و عدم حذف route آداپتور دیگر.
  - state خراب + tray startup: فایل state دیگر باقی نماند (رفع FAIL فعلی) و routes/DNS بدون تغییر.
  - state معتبر کهنه + آداپتور فیزیکی با ifIndex هم‌شماره + IP متفاوت: routes/DNS بدون تغییر (تست فعلی Phase 0).
- تست‌های integration واقعی تونل برای حالت corrupt+active نیازمند محیط PIA محلی هستند (بخش بعد) و فعلاً NOT TESTED.

## 6. سناریوهای خرابی و رفتار بازیابی

| سناریو | تشخیص | رفتار پیشنهادی | نتیجه برای کاربر |
|---|---|---|---|
| خروج عادی tray با انتخاب قطع اتصال | disconnect کامل | cleanup منابع PIAConfig، حذف state/lease، حذف تسک، خروج | اینترنت عادی؛ تسک حذف شده |
| خروج عادی tray با انتخاب خروج بدون قطع | lease به `DetachedIntentional` | حفظ تونل و تسک؛ پایش سلامت؛ فقط در صورت ناسالمی cleanup | تونل فعال می‌ماند؛ watchdog مراقب است |
| بستن پنجره اصلی | tray زنده است | heartbeat/monitor ادامه دارد؛ watchdog passive | تونل فعال و پایش می‌شود |
| `connect` از CLI | بعد از موفقیت lease=`DetachedIntentional` | پردازش CLI خارج می‌شود؛ watchdog پایش می‌کند | تونل فعال می‌ماند؛ بدون وابستگی به UI |
| کرش پردازش UI | PID/زمان شروع از بین رفته یا heartbeat کهنه | اگر تونل سالم: adopt به `DetachedObserved`؛ اگر ناسالم: cleanup | قطع ناخواسته سالم رخ نمی‌دهد؛ تونل خراب پاک می‌شود |
| هنگ UI | process heartbeat تازه اما monitor heartbeat کهنه > ۱۲۰ث | مثل owner-lost؛ adopt یا cleanup بر اساس سلامت | UI هنگ مانع بازیابی نمی‌شود |
| توقف ناگهانی سرویس تونل | سرویس Stopped/غیرموجود یا آداپتور Gone | مالک زنده: مانیتور مالک reconnect؛ مالک detached/lost: دو tick ناسالمی → cleanup | بدون reconnect خودکار watchdog؛ resources تمیز می‌شوند |
| state.json خراب (بدون تونل) | JSON نامعتبر، منابع وجود ندارند | قرنطینه فایل، بدون لمس شبکه | فایل خراب بایگانی می‌شود؛ اینترنت دست‌نخورده |
| state.json خراب (با تونل فعال) | JSON نامعتبر + سرویس/آداپتور PIAConfigTunnel | cleanup مبتنی بر منابع/lease، قرنطینه state پس از موفقیت | فقط منابع PIAConfig تمیز می‌شوند |
| cleanup نیمه‌کاره (kill حین disconnect) | lease/state مانده و منابع ناقص | tick بعدی watchdog با mutex و cleanup idempotent دوباره اجرا می‌کند | cleanup کامل می‌شود؛ بدون حلقه سریع |
| شکست ساخت تسک هنگام connect | verify تسک موفق نشد | حذف تسک ناقص، abort اتصال پیش از ساخت سرویس (پیشنهادی) | تونل بدون watchdog ساخته نمی‌شود |
| تسک ناقص/تکراری یا حذف‌شده هنگام تونل فعال | بررسی دوره‌ای مالک + tick watchdog | تکمیل/بازسازی idempotent؛ حذف نسخه ناقص؛ جلوگیری با mutex | فقط یک تسک/یک tick فعال |
| uninstall در حال اتصال | uninstaller جریان disconnect را اجرا می‌کند | cleanup تونل، حذف تسک، سپس حذف فایل‌ها | سرویس/آداپتور/تسک/فایل‌ها پاک؛ اینترنت بازمی‌گردد |
| نبود state/lease هر دو با منابع موجود | حالت یتیم | cleanup منابع PIAConfig؛ endpoint /32 فقط در صورت اثبات tuple؛ در غیر این صورت log و رهاکردن محافظه‌کارانه | عدم حذف route بی‌ربط؛ حداکثر residue گزارش می‌شود |

## 7. ماتریس تست (برای پیاده‌سازی آینده)

وضعیت فعلی: این پیاده‌سازی هنوز وجود ندارد؛ بنابراین همه ردیف‌های مربوط به watchdog/lease در آینده **NOT TESTED** هستند. آزمون‌های Phase 0 فعلی که روی build فعلی اجرا شدند (watchdog self-test به‌صورت SYSTEM، state گم‌شده/خراب بدون تونل، state کهنه، startup tray برای state کهنه و not-tested بودن state خراب در startup) در گزارش `desktop/phase0/results/PHASE0-RECOVERY-REPORT.md` ثبت شده‌اند.

| # | سناریو | نوع تست | نتیجه انتظاری |
|---|---|---|---|
| 1 | خروج عادی tray با قطع اتصال | Windows real tunnel + بدون credential | cleanup کامل، حذف state/lease/تسک |
| 2 | بستن پنجره اصلی در حال اتصال | Windows no-credential / real tunnel | تونل فعال، تسک و watchdog passive |
| 3 | خروج عمدی tray بدون قطع اتصال | Windows real tunnel | تونل سالم دست‌نخورده؛ lease=DetachedIntentional؛ حذف نشدن تسک |
| 4 | کرش UI با تونل سالم | Windows real tunnel | adopt به DetachedObserved؛ عدم قطع تونل؛ log |
| 5 | کرش UI با تونل ناسالم | Windows real tunnel | cleanup PIAConfig-only و بازگشت اینترنت |
| 6 | هنگ UI (توقف monitor heartbeat) | Windows real tunnel | تشخیص unresponsive؛ adopt/cleanup طبق سلامت |
| 7 | توقف ناگهانی سرویس/آداپتور تونل | Windows real tunnel | مالک زنده: reconnect مالک؛ مالک detached/lost: cleanup بعد از grace |
| 8 | state.json گم‌شده (بدون تونل) | Windows no-credential | exit 0، بدون cleanup شبکه، حذف/قرنطینه امن |
| 9 | state.json خراب (بدون تونل) | Windows no-credential | قرنطینه فایل، routes/DNS بدون تغییر |
| 10 | state.json خراب + منابع PIAConfig | Windows no-credential (منابع ساختگی) و real tunnel | cleanup فقط PIAConfig-owned؛ حفظ routes/DNS بی‌ربط |
| 11 | ifIndex کهنه روی آداپتور فیزیکی | Windows no-credential | هیچ route آداپتور فیزیکی حذف نشود |
| 12 | cleanup نیمه‌کاره (kill حین cleanup) | Windows real tunnel/no-credential | retry idempotent در tick بعدی؛ state/lease پس از موفقیت پاک |
| 13 | ساخت/حذف ناقص تسک | Windows no-credential | abort مطمئن/پاک‌سازی ناقص؛ stale task self-remove |
| 14 | اجرای هم‌زمان watchdog/connect/disconnect | Windows integration | mutex از رقابت جلوگیری کند؛ نتیجه یکسان |
| 15 | تلاش کاربر عادی برای تغییر تسک/lease/state/mutex | Windows security test | تغییر توسط کاربر عادی رد شود؛ ACL درست |
| 16 | مسیر/آرگومان نامعتبر در تعریف تسک | unit/integration | رد شدن مسیر ناامن/آرگومان غیرثابت |
| 17 | uninstall در حال اتصال | Windows real tunnel | حذف تونل، تسک، فایل‌ها؛ اینترنت/DNS سالم |
| 18 | lease/state هر دو خراب با منابع موجود | Windows integration | cleanup محافظه‌کارانه؛ عدم حذف route نامعلوم؛ log |
| 19 | انطباق CLI disconnect با tray startup recovery | Windows no-credential | رفتار یکسان برای state گم‌شده/خراب/کهنه |
| 20 | مسیر برنامه در Program Files بررسی ACL | Windows security test | فقط Administrator/SYSTEM می‌توانند exe را عوض کنند |

## 8. محدودیت آزمون تونل واقعی و روش اجرای محلی ایمن

secretهای `PIA_USER` و `PIA_PASS` طبق تصمیم شما حذف شده‌اند و **بدون اجازه شما برنمی‌گردند**. بنابراین تمام آزمون‌های نیازمند تونل واقعی در وضعیت **NOT TESTED** می‌مانند تا محیط محلی PIA فراهم شود.

آزمون‌های نیازمند محیط PIA محلی:
- اتصال/قطع واقعی و بررسی بازگشت routes/DNS
- کرش/هنگ UI با تونل فعال، خروج عمدی UI بدون قطع، `connect` CLI
- توقف ناگهانی سرویس/آداپتور تونل و cleanup نیمه‌کاره
- state خراب در حال تونل فعال و اگر آداپتور/ifIndex تغییر کرده باشد
- نصب/حذف Setup در حال اتصال واقعی (نسخه 0.7.0)
- هر آزمون IPv6 (فاز ۱، پس از تأیید)

روش اجرای ایمن محلی بدون افشای credential:
1. روی یک ویندوز 10/11 x64 آزمایشی (VM با snapshot قابل بازگردانی) با دسترسی Administrator و اینترنت IPv4 انجام شود.
2. ورود PIA فقط به‌صورت تعاملی از خود برنامه (`PiaConfig.exe login` از stdin/کنسول یا فرم ورود پنجره) انجام شود؛ credential در repo، خط فرمان، متغیر محیطی مشترک، اسکرین‌شات یا log نوشته نشود. اگر از اسکریپت محلی استفاده می‌شود، ورودی را با `Read-Host -AsSecureString`/ورودی کنسول بگیرد و هرگز echo نکند.
3. قبل از هر تونل آزمایشی، مطابق قانون ایمنی، یک watchdog مستقل SYSTEM Scheduled Task حدود ۶۰ ثانیه‌ای ساخته شود و ابتدا بدون تونل self-test شود؛ فقط سرویس‌های `PIAConfig*` لمس شوند.
4. نتیجه‌ها به‌صورت sanitized (فقط boolean/شماره نسخه/IP عمومی تست که مایل به انتشارش هستید؛ بدونtoken/password/private key) در گزارش محلی ثبت شوند؛ `diagnose` و logها از نظر نبود secret بررسی شوند.
5. پس از پایان، با `disconnect`/uninstall داده‌های تست پاک یا `%ProgramData%\PiaConfig` با حذف `/DELETEDATA=1` جمع‌آوری شود؛ VM به snapshot اولیه برگردد.
6. هیچ secretی در GitHub Actions یا فایل‌های مخزن اضافه نشود مگر با تأیید صریح شما.

## 9. ریسک‌ها و سوالات باز (نیاز به تصمیم شما پیش از پیاده‌سازی)

1. **رفتار کرش با تونل سالم:** پیشنهاد ما adopt به `DetachedObserved` و نگه‌داشتن تونل سالم است؛ گزینه سخت‌گیرانه‌تر «cleanup در هر owner-lost حتی با تونل سالم» است. کدام را می‌خواهید؟
2. **آستانه‌ها:** tick ۶۰ ثانیه، heartbeat پردازش ۴۵ ثانیه، monitor heartbeat ۱۲۰ ثانیه، دو tick ناسالمی پیش از cleanup. آیا این اعداد تأیید می‌شوند؟
3. **معنای «abandoned»:** آیا صرف ازدست‌رفتن مالک (کرش) بدون ناسالم بودن تونل باید cleanup کند یا adopt کافی است؟
4. **مسیر توسعه/portable:** آیا نصب watchdog باید فقط برای مسیر `%ProgramFiles%\PiaConfig` مجاز باشد یا برای هر exe با ACL امن؟ پیشنهاد: فقط مسیر نصب استاندارد؛ در غیر این صورت connect هشدار دهد یا watchdog نصب نکند تا مسیر کاربری exe قابل جایگزینی توسط کاربر عادی نباشد.
5. **خطای ساخت تسک:** آیا connect باید در صورت عدم امکان ساخت تسک abort کند (پیشنهاد ما) یا با هشدار ادامه دهد؟
6. **حذف endpoint /32 هنگام corrupt بودن state و lease:** چون Windows route tagging ندارد، اگر lease هم خراب باشد tuple قابل اثبات نیست؛ پیشنهاد می‌کنیم route رها شود و log شود. آیا قابل قبول است یا باید مکانیزم ownership دیگری (مثل نگهداری دو نسخه از lease) طراحی شود؟
7. **جزئیات ACL تسک و mutex:** پیاده‌سازی با Task Scheduler COM API و security descriptor صریح انجام شود یا با `schtasks.exe`؟ پیشنهاد: API/XML با DACL صریح، و تست دسترسی کاربر عادی.
8. **uninstaller فعلی:** حذف تسک watchdog باید به `PiaConfig.iss` و `build-setup.ps1` اضافه شود (پس از تأیید، در فاز پیاده‌سازی watchdog)؛ اکنون فقط طراحی ثبت شده است.
9. **تداخل با مانیتور tray:** قفل عملیات مشترک و rule «مالک زنده = watchdog passive» باید در تست‌های integration هم‌زمانی تأیید شود؛ بدون آن ریسک رقابت cleanup و reconnect وجود دارد.
10. **TCP/شبکه در زمان cleanup:** probe خروجی عمومی در watchdog می‌تواند در قطعی اینترنت false positive ایجاد کند؛ با دو tick پیاپی و پذیرش cleanup (که فقط اینترنت عادی را برمی‌گرداند) مدیریت می‌شود، ولی نیاز به تأیید دارد.
11. **محدودیت واقعی:** تا زمانی که محیط PIA محلی فراهم نشود، همه آزمون‌های تونل واقعی NOT TESTED هستند و نباید PASS گزارش شوند.

## 10. تأیید محدوده

- فقط مستندات `desktop/phase0` به‌روزرسانی/اضافه شده‌اند (همین فایل، اشاره در `WATCHDOG-DESIGN.md` و `README.md`).
- هیچ تغییری در `desktop/src`، `desktop/tests`، `.github/workflows`، `PiaConfig.csproj`، installer، UI، IPv6، چرخه اتصال یا قابلیت‌های سرور انجام نشد.
- نسخه `0.7.0` بدون تغییر است؛ `main`، تگ‌ها، `stable/*` و گزارش‌های تاریخی دست‌نخورده‌اند؛ merge/release انجام نشد.
