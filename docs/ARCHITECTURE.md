# معماری PiaConfig (نسخه 2.3.1)

این سند از خواندن کد، `desktop/README.md`، `AGENTS.md`، `docs/history/phase0/PHASE0.1-DESIGN-FA.md`،
`docs/history/PHASE0.2C-DESIGN.md` (طرح قدیمی 0.7.0)، `desktop/setup/PiaConfig.iss` و گزارش
های تست نوشته شده است. هر جا فقط از نام/اعلان کلاس فهمیده شده و پیاده سازی دیده نشده، همان
طور ذکر شده است.

## نمای کلی و مسیرها

- یک EXE به نام `PiaConfig.exe` (WPF، .NET 10، manifest با `requireAdministrator`).
- حالت های اجرا (`Program.cs`، `Cli.cs`):
  - بدون آرگومان: رابط tray/WPF (`TrayApp.Run`)؛ اگر کنسول مخصوص خودش باشد پنهان می شود.
  - `/service <conf> <name>`: سرویس تونل؛ متن کانفیگ را می خواند و `WireGuardTunnelService`
    را از `tunnel.dll` صدا می زند.
  - دستورها: `login`، `servers`، `connect <region>`، `disconnect`، `watchdog` (بدون آرگومان
    اضافه)، `status`، `diagnose`، `help`.
- مسیر داده: `%ProgramData%\PiaConfig` (`AppPaths.cs`) با ACL محدود به SYSTEM و Administrators
  (`icacls`، `EnsureDataDir`/`RestrictAcl`). فایل ها: `state.json`، `tunnel-lease.json`،
  `watchdog-state.json`، `session.conf`، `credentials.dat`، `token.dat`، `settings.json`،
  `usage.json`، `serverlist-v7.json` و `.meta.json`، `logs\pia-config.log`، پوشه موقت `health`.
- تک نمونه بودن tray با mutex `Local\PiaConfigTrayInstance` و نمایش پنجره موجود با رویداد
  `Local\PiaConfigShowWindow` (طبق طرح Phase 0.2C و کد TrayApp).
- mutexهای سراسری: `Global\PiaConfigTunnelOperationMutex` (عملیات تونل)،
  `Global\PiaConfigTunnelWatchdogMutex` (تیک watchdog) و `Global\PiaConfigLeaseMutex` (فایل
  lease) (`NamedMutexGuard.cs`، `TunnelLease.cs`).

## جریان اتصال

منبع: `desktop/README.md` (بخش Design)، `ConnectionManager.cs`، گزارش های فاز ۷/۸ (کدهای
`PC-3200` و مراحل).

1. `ConnectionManager.ConnectAsync`: قفل درون پردازشی + mutex عملیات با مهلت 30 ثانیه، بررسی
   Administrator بودن، پاک کردن باقیمانده اتصال قبلی با `DisconnectCoreAsync`، بررسی وجود
   اعتبارنامه ذخیره شده (DPAPI).
2. فهرست سرورهای AWG از serverlist v7 (`PiaApi.GetServerListAsync`): کش تازه تا ۱ ساعت فورا
   استفاده و در پس زمینه تازه می شود؛ URL مستقیم و در صورت خطا پراکسی سیستم؛ اگر IP سرور از کش
   شکست بخورد، فهرست از شبکه دوباره گرفته می شود (`5864804`). توکن PIA از کش رمزنگاری شده تا
   20 ساعت یا از نشست کلاینت PIA.
3. گرفتن snapshot شبکه پایه (مسیرها، DNS، آداپتورها، IPv6)، IP عمومی پایه، مسیر پیش فرض IPv4،
   گواهی CA همراه برنامه (`ca.rsa.4096.crt`)، جفت کلید X25519 (`X25519.cs`).
4. انتخاب حداکثر 3 کاندید سرور از منطقه (`TunnelLogic.SelectConnectCandidates`) و برای هر
   کاندید:
   - دریافت کلید AWG از API پیا روی TLS با بررسی گواهی در برابر CA و `cn` سرور،
   - نوشتن `session.conf` با ACL محدود (`ConfigBuilder.cs` با `Table = off`)،
   - ذخیره `state.json` با وضعیت `connecting` و lease با حالت `Connecting`،
   - نصب تسک SYSTEM watchdog (`WatchdogTaskManager.EnsureInstalled`)،
   - افزودن مسیر endpoint `/32` از gateway فیزیکی، نصب و راه اندازی سرویس دستی
     `PIAConfigTunnel` (همین EXE با `/service`)، انتظار برای Up شدن آداپتور Wintun،
   - اعمال مسیرهای `0.0.0.0/1` و `128.0.0.0/1` با metric 0، مسیرهای مسدودکننده IPv6
     (`::/1` و `8000::/1`) و DNS روی آداپتور تونل و متریک اینترفیس 1 (فقط IPv4)،
   - بررسی اتصال: probe IP عمومی از چند سرویس IPv4 (ipify، cloudflare trace، icanhazip،
     amazonaws، ipsb، ifconfigme، ipinfo)، بررسی HTTP/DNS از داخل تونل و آمار UAPI
     (`TunnelStats.cs`). اگر probe IP عمومی شکست بخورد ولی هندشیک تازه و دریافت داده یا مسیر
     داده HTTP/DNS سالم باشد، تونل با هشدار «exit IP unverified» پذیرفته می شود
     (`TunnelLogic.ShouldAcceptConnectAsUnverified`)؛ در غیر این صورت تلاش ناموفق پاک می شود.
   - در موفقیت: `state.json` وضعیت `connected` با IP خروج و baseline؛ lease برای CLI
     `DetachedIntentional` (reason `cli-connect`) و برای tray `OwnedActive` (reason
     `connected`)؛ شروع heartbeat و مانیتور؛ ثبت زمان هر مرحله با `PC-3200`.
5. تلاش ناموفق: حذف سرویس/آداپتور/مسیرها/DNS و `session.conf`، بررسی برگشت baseline، و نگه
   داشتن یا حذف state/lease/task بر اساس نتیجه `DisconnectCoreAsync`؛ لغو کاربر (`PC-3098`)
   پاک سازی کامل را اجرا می کند.
- نکته تاریخی: طرح `PHASE0.2C-DESIGN.md` (0.7.0) یک ایراد invariant-13 ثبت کرده بود که شکست
  probe IP عمومی نباید تونل سالم را پاک کند؛ در کد/README فعلی (0.8.x به بعد) پذیرش unverified
  با شاهد هندشیک/مسیر داده اضافه شده و در گزارش فاز ۶/۷/۸ تایید شده است.

## جریان قطع اتصال

منبع: `ConnectionManager.DisconnectAsync/DisconnectCoreAsync`، `desktop/README.md`،
`STATE-SCHEMA.md`، گزارش های فاز ۶ تا ۸.

- mutex عملیات با مهلت 30 ثانیه و بررسی Administrator.
- بررسی `state.json` و `tunnel-lease.json`؛ فایل خراب یا نامعتبر به `state.corrupt-<UTC>.json`
  یا `tunnel-lease.corrupt-<UTC>.json` منتقل می شود (حداکثر 5 فایل، بایت ها حفظ می شود، کد
  `PC-8144`/`PC-8202`).
- توقف و حذف فقط سرویس `PIAConfigTunnel` (انتظار برای توقف/حذف)، حذف دستگاه PnP جامانده دقیق
  `SWD\Wintun` با نام اتصال `PIAConfigTunnel` وقتی سرویس وجود ندارد (`WintunPnpDevice.cs`،
  `PC-4022`/`PC-4023`). علاوه بر آن `PC-4024` در بازرسی شروع و مسیرهای پاکسازی همه دستگاه های
  `SWD\Wintun` را با نام، InstanceId و مالکیت PiaConfig لاگ می کند (فقط تشخیصی؛ شرط حذف عوض نشده
  و دستگاه VPN دیگر حذف نمی شود).
- حذف مسیر endpoint `/32` فقط با metadata معتبر lease و تطابق دقیق tuple
  `endpointIp/32 | nextHop | ifIndex`؛ حذف مسیرهای `/1` و مسیرهای مسدودکننده IPv6 فقط روی
  ifIndex فعلی آداپتور `PIAConfigTunnel`؛ حذف `session.conf`.
- گرفتن snapshot نهایی و بررسی: سرویس رفته، آداپتور زنده نیست، مسیرها/DNS به baseline برگشته یا
  باقی مانده روی آداپتور تونل نیست. اگر همه کامل باشد (`Fully`)، `state.json`، lease،
  `watchdog-state.json` و تسک watchdog حذف می شوند؛ در غیر این صورت فایل های بازیابی و تسک
  نگه داشته می شوند و خروجی `PC-4020` «incomplete» می دهد (خروج 1).
- تغییر IP عمومی فقط تشخیصی است و باعث ناقص شدن پاک سازی نمی شود (طرح Phase 0.2C).
- در قطع تمیز خارجی (مثلا CLI) مانیتور tray متوجه حذف state/lease می شود و به جای اتصال مجدد
  متوقف می شود.

## مانیتور tray و اتصال مجدد

منبع: `TrayController.cs`، `TunnelLogic.cs`، `TunnelStats.cs`، `DnsProbe.cs`، `README` و
گزارش های فاز ۶ تا ۸.

- تایمر 4 ثانیه ای وضعیت سرویس/آداپتور/state را با `GetQuickStatus` بررسی می کند؛ در 0.10.0
  این بررسی به `Task.Run` منتقل شد و نتیجه با Dispatcher اعمال می شود.
- مانیتور برای اتصال از tray، تونل متصل هنگام شروع برنامه و اتصال CLI وقتی tray باز است فعال
  می شود؛ تایمر طبق کد فعلی `HealthyProbeInterval = 12s` و `RetryProbeDelay = 5s` دارد.
- هر بررسی: probe IP عمومی از مسیر پیش فرض + بررسی مسیر داده تونل (HTTP به example/neverssl و
  DNS مستقیم UDP به DNS تونل) + آمار UAPI (آخرین handshake و بایت های rx/tx).
- حکم ها (`TunnelLogic.EvaluateMonitorHealth`): `Healthy`، `ProbeFailedTunnelAlive` (probe
  شکست ولی مسیر داده یا rx پیشرفت دارد)، `ProbeFailedUnknown` و `DeadServer`. آستانه
  `DeadServerFailureThreshold = 3` و پنجره مشاهده 12 ثانیه است؛ فقط rx (نه tx) پیشرفت واقعی
  دریافت محسوب می شود.
- روی `DeadServer`: لاگ `PC-8112` و `PC-8120`، سپس اتصال مجدد خودکار به همان منطقه با حذف IP
  سرور قبلی از 3 کاندید اول (منطقه تک سرور به همان سرور برمی گردد). در موفقیت `PC-8122`؛ در
  شکست، پاک سازی کامل با `DisconnectAsync` و تلاش مجدد با backoff (`RetryFailedReconnectCleanupAsync`)
  و توقف مانیتور در صورت شکست.
- رویداد `NetworkChange` و `PowerModeChanged` (Resume) بررسی مانیتور را حدود 2 ثانیه بعد زمان
  بندی می کنند.
- رفع `PC-BUG-0023`: وقتی `GetQuickStatus` وضعیت قطع با state متصل نشان می دهد، مانیتور تصمیم
  را بدون بازبینی نمی گیرد؛ ابتدا mutex عملیات تونل را با مهلت کوتاه می گیرد و وضعیت را دوباره
  می خواند (`TunnelLogic.DecideMonitorLossAfterRecheck`). اگر عملیات دیگری (مثلا
  `disconnect` از CLI) در جریان باشد یا بازبینی ممکن نشود، reconnect به تیک بعد موکول می شود؛
  اگر بعد از عملیات state حذف شده باشد، خاموشی خارجی تشخیص داده می شود و اتصال مجدد رخ نمی دهد.
  بعد از `TryReclaimLeaseOwnership` هم `_monitorActive` دوباره بررسی می شود تا `PC-8148` مانیتور
  را در همان تیک نخواباند و ادامه کار با وضعیت کهنه انجام نشود.
- هر 60 ثانیه تسک watchdog بازبینی/تضمین می شود و heartbeat مالکیت lease دوباره برقرار می شود.
- خروج tray سه گزینه دارد (قطع کند / قطع نکند / انصراف)؛ در «قطع نکند»، lease با
  `MarkDetachedIntentional("user-exit")` به حالت `DetachedIntentional` می رود و فقط پس از گرفتن
  موفق mutex عملیات تغییر می کند (رفع A18). گزینه «همیشه همین انتخاب را انجام بده» در دیالوگ
  وجود دارد و انتخاب در `settings.json` (`exitChoice`: `ask`/`disconnect`/`keep`) ذخیره و از
  تنظیمات » عمومی قابل بازنشانی است؛ `TrayLogic` مقدارها را نرمال می کند.

## تست سرورها بیرون از تونل (2.2.0)

- در حالت اتصال، تست سلامت و تست سرعت هر سروری که با سرور متصل یکی نیست از مسیر مستقیم بیرون
  از تونل انجام می شود: `TemporaryRouteManager` پیش از `add-awg-key` یک مسیر موقت `/32` برای IP
  همان سرور از gateway فیزیکی (default route فیزیکی) با متریک ۱ می سازد و پس از تست، خطا یا لغو
  آن را آزاد می کند تا بسته های TLS و UDP سرور هدف وارد تونل فعلی نشوند. ref-count برای
  routeهای مشترک (چند استفاده هم زمان از یک IP) حفظ می شود و هر مسیر ساخته شده در فایل
  `%ProgramData%\PiaConfig\temporary-routes.json` ثبت می شود تا `CleanupStaleRoutes` در شروع و
  خروج برنامه مسیرهای جامانده از کرش/بستن ناگهانی را حذف کند. مسیر `/32` از قبل موجود حذف یا
  بازنویسی نمی شود و فقط مسیرهایی که خود این قابلیت ساخته و ثبت کرده پاک می شوند.
- اگر gateway فیزیکی پیدا نشود، تست سرور بیرون از تونل با `PC-6011` و پیام واضح متوقف می شود
  (نه تست از داخل تونل). سرور متصل همچنان از داخل تونل تست می شود: تست سرعت آن با `SpeedTester`
  روی تونل فعلی و تست سلامت آن با probe مستقیم HTTP از روی تونل فعلی انجام می شود.
- تست های واحد `TestTemporaryRouteManager` و `TestOutsideTunnelTestRoutes` ساخت/ref-count/فایل،
  عدم حذف مسیر از قبل موجود، پاکسازی پس از خطا/لغو/کرش و نبود gateway را پوشش می دهند؛ تست
  ویندوز واقعی در `docs/testing/PLAN-2.2.md` است.

## توقف موقت، اتصال خودکار و بروزرسانی زمان بندی شده (2.3.0)

- پرچم های `snooze`، `autoConnectOnLaunch` و `scheduledRefresh` در `FeatureFlags` پیش فرض خاموش
  هستند و در `Settings » Connection` به صورت چک باکس فعال/خاموش می شوند (دیگر ردیف «نیازمند هسته»
  یا «به زودی» نیستند). بازه های بروزرسانی فهرست (`scheduledListRefreshHours` با مقادیر 6/12/24)
  و تست سلامت علاقه مندی ها (`scheduledHealthTestHours` با مقادیر 1/6/24) در `settings.json`
  ذخیره و در `SettingsStore.Sanitize` نرمال می شوند. `AutomationLogic` تصمیم های خالص (انتخاب
  اتصال شروع، تاخیر تلاش دوباره، مدت ها و شمارش معکوس Snooze و زمان بندی) را نگه می دارد و
  `AutomationStateStore` فایل `%ProgramData%\PiaConfig\automation-state.json` (بدون راز، نوشتن
  اتمی و ACL محدود) را برای پایان Snooze/منطقه/سرور و زمان های بعدی زمان بندی نگه می دارد.
- **Snooze (A9):** با پرچم روشن و اتصال فعال، دکمه «توقف موقت» در Home انتخابگر 5/30/120 دقیقه
  (`AppDialog.PickSnoozeMinutes`) را باز می کند. `TrayController.StartSnoozeAsync` ابتدا قصد
  Snooze (زمان پایان، منطقه/سرور) را در state ذخیره و سپس با مسیر عادی
  `DisconnectWithUiAsync(automatedSnooze: true)` اتصال را تمیز قطع می کند؛ اگر قطع کامل نشد
  state پاک و پیام خطا نمایش داده می شود. Home حالت `Snoozed` با متن «توقف موقت»، شمارش معکوس
  و دکمه «ادامه اتصال» (Power/میانبر هم ادامه می دهد) نشان می دهد؛ tooltip tray و منوی tray
  وضعیت و زمان باقی مانده و گزینه «ادامه اتصال» را دارند (`TrayLogic.SnoozeTooltip/SnoozeMenuLabel`،
  `TrayMenuAction.ResumeSnooze`). در پایان زمان (یا پس از Sleep/ریاستارت/خروج و بازگشایی اگر
  زمان گذشته باشد) `ResumeSnoozeAsync` اتصال به همان منطقه/سرور را با تلاش دوباره انجام می دهد؛
  اگر هنوز زمان باقی است state بازیابی و شمارش ادامه می یابد. اتصال دستی/خروجی/کلیک Power در
  طول Snooze آن را لغو می کند (`PC-4102`/`PC-4106`)؛ خطای ادامه یا ناموفق بودن تلاش ها با
  پنجره باز و پیام واضح اطلاع داده می شود (`PC-4103`/`PC-4134`).
- **اتصال خودکار هنگام اجرا و بازگردانی اتصال قبلی (A6/HD2):** `TrayApp.RunStartupRecoveryAsync`
  پیش از پاکسازی، `StartupRecoveryOutcome` را از `RecoveryInspector.Inspect` می سازد (سرویس/آداپتور
  فعال، state متصل یا lease معتبر = اتصال قبلی فعال، همراه منطقه/سرور state). پس از پایان
  بازیابی، `TrayController.RunLaunchAutomation` تنظیمات و state را می خواند و با
  `AutomationLogic.DecideLaunchAutoConnect` تصمیم می گیرد: خاموش/از قبل متصل/بدون ورود/بدون
  سرور/اتصال. اتصال قبلی فعال بر آخرین سرور ذخیره شده اولویت دارد؛ در غیر این صورت آخرین سرور
  (`LastRegion/LastServer*`) استفاده می شود. اتصال از همان `ConnectWithUiAsync(silent: true,
  automated: true)` عبور می کند و lease/hb/watchdog را مثل اتصال معمولی می سازد؛ هسته اتصال،
  lease و watchdog تغییر نکرده اند. تا 3 تلاش با تاخیر 5/10/20 ثانیه انجام می شود
  (`PC-4135`)؛ لغو کاربر (`code 2`) تلاش ها را متوقف می کند (`PC-4133`)؛ موفقیت `PC-4130`/`PC-4131`
  و پیام موفقیت؛ شکست نهایی یا نبود ورود/سرور با باز شدن پنجره و پیام واضح
  (`ShowAutoConnectNotice`, `PC-4134`/`PC-4136`) تا کاربر بی خبر نماند. خروج یا اقدام دستی
  کاربر تلاش ها را لغو می کند (`CancelPendingLaunchAutomation`). Sleep/Resume با زمان واقعی
  ادامه می یابد و در ریاستارت/کرش، پاکسازی شروع طبق رفتار قبلی اول انجام می شود.
- **بروزرسانی و تست خودکار زمان بندی شده (HD7):** `OnAutomationTickAsync` در تیک 4 ثانیه ای
  مانیتور (حتی وقتی تونل قطع است) اجرا می شود. `EnsureScheduledRefreshState` زمان بعدی فهرست و
  تست سلامت را در state ذخیره می کند (`PC-4147`) و با تغییر پرچم/بازه در تنظیمات
  (`TrayController.OnAutomationSettingsChanged`) یا خاموش شدن پرچم آن را به روز/پاک می کند.
  در سررسید: فهرست با `PiaApi.GetServerListAsync()` در پس زمینه تازه می شود
  (`PC-4140`/`PC-4141`/`PC-4142` و رویداد `ScheduledListRefreshed` برای به روزرسانی پنجره در
  صورت وجود)؛ تست سلامت فقط روی سرورهای علاقه مندی با `HealthTester` اجرا و نتیجه در
  `server-health.json` ذخیره و رویداد `HealthResultsChanged` برای پنجره ارسال می شود
  (`PC-4143`/`PC-4144`/`PC-4145`). هیچ گاه دو تست هم زمان اجرا نمی شود: تست های دستی پنجره و
  تست خودکار از `Global\PiaConfigBackgroundTestMutex` استفاده می کنند؛ اگر در دسترس نبود تست
  خودکار رد و 5 دقیقه بعد دوباره زمان بندی می شود (`PC-4146`) و تست دستی پیام «تست خودکار پس
  زمینه در حال اجراست» می گیرد. در نبود علاقه مندی/ورود، تست با `PC-4146` رد می شود؛ خطاهای
  شبکه در لاگ ثبت و 15 دقیقه بعد دوباره تلاش می شود؛ تونل فعال حین اجرای زمان بندی شده قطع
  نمی شود (تست سرور دیگر از مسیر موقت `/32` استفاده می کند که پس از تست آزاد می شود).
- **رویدادها و متن ها:** کدهای `PC-4100`/`PC-4101`/`PC-4103`..`PC-4105`، `PC-4131`/`PC-4134`/
  `PC-4136`، `PC-4141`/`PC-4142`/`PC-4144`/`PC-4145` در `ImportantEvents` با متن فارسی ثبت
  شده اند؛ متن های UI جدید بدون نیم فاصله/حروف عربی هستند و شمارنده/زمان ها با `MainLogic.Ltr`
  جدا می شوند.

## تشخیص VPN بالادست و متن های تونل (2.3.1)

- `NetworkOps.ActiveUpstreamTunnel(adapters, defaultRoute)` آداپتور TUN فعال غیر از
  `PiaConfigTunnel` را که مسیر پیش فرض IPv4 روی آن است برمی گرداند؛ تشخیص روی همان
  `baseline.DefaultRoute` و `baseline.Adapters` گرفته شده هنگام اتصال است تا با مسیر endpoint
  (`PC-3005`) هم مبنا باشد. `OtherTunnels` بدون تغییر استفاده می شود.
- در `ConnectionManager` بلافاصله پس از `PC-3005`، اگر VPN بالادست فعال باشد کد `PC-1021` با متن
  `via upstream VPN adapter=<name> ifIndex=<n>` ثبت می شود و در صفحه رویدادها با متن
  «اتصال از داخل VPN دیگر (<name>)» نمایش داده می شود (`ImportantEvents`). بدون VPN بالادست
  هیچ خط یا تغییر رفتاری نیست.
- متن `PC-3006` در `UserMessages` راهنمای VPN بالادست TUN را اضافه می کند؛ منطق تشخیص/تلاش دوباره
  تغییر نکرده است.
- برچسب های تست سرور (`MiniHomeWindow`، `TemporaryRouteManager`، `MainWindowService`) به
  «از مسیر پیش فرض سیستم» / «از داخل تونل PiaConfig» اصلاح شدند تا با VPN بالادست ادعای نادرست
  «بیرون از تونل» نداشته باشند؛ رفتار تست سرور عوض نشده است.
- تست واحد `TestUpstreamTunnelDetection` و بررسی های `ImportantEvents`/`UserMessages` اضافه شدند؛
  تست ویندوز واقعی در `docs/testing/PLAN-2.3.1.md` است. تحلیل تغییر ifIndex/مسیر در حین اتصال
  (فقط گزارش، بدون تغییر کد) در `docs/reports/2027-01-01-2.3.1-beta.1.md` آمده است.

## watchdog مستقل

منبع: `WatchdogRunner.cs`، `WatchdogLogic.cs`، `WatchdogLiveness.cs`، `WatchdogTaskManager.cs`،
`TunnelLease.cs`، `LeaseHeartbeat.cs`، `docs/history/phase0/PHASE0.1-DESIGN-FA.md` و گزارش `desktop/build/results/PHASE0-RECOVERY-REPORT.md`.

- تسک زمان بندی `PIAConfigTunnelWatchdog` با کاربر `SYSTEM`، بالاترین دسترسی، مخفی، هر 1 دقیقه
  (`PT1M`)، `MultipleInstancesPolicy=IgnoreNew`، محدودیت 2 دقیقه، بدون رمز در XML؛ action:
  `"<install path>\PiaConfig.exe" watchdog`. ساخت/اعتبارسنجی/حذف با COM (`Schedule.Service`) و
  در نصب کننده هم با COM (`2d7997a`).
- هر تیک یک پردازش کوتاه است: mutex watchdog با مهلت 0 (تکرار همزمان رد می شود `PC-8200`)،
  mutex عملیات با مهلت 2000ms (اگر عملیات تونل در جریان باشد رد می شود `PC-8201`)، سپس ثبت
  `PC-8229`/`PC-8230`.
- ورودی ها: `state.json`، `tunnel-lease.json`، سرویس و آداپتور واقعی، مسیرهای `/1` و DNS روی
  ifIndex آداپتور، وجود `session.conf`؛ اگر گرفتن snapshot شبکه شکست بخورد تصمیم مخرب انجام نمی
  شود (`PC-8231`).
- مالکیت: `ProcessIdentity.IsOwnerAlive` با PID، زمان شروع پردازش (تحمل 2 ثانیه) و session
  بررسی می شود؛ heartbeat پردازش بعد از 45 ثانیه کهنه -> `Lost`، heartbeat مانیتور بعد از
  120 ثانیه کهنه -> `Unresponsive` (`WatchdogLogic.EvaluateOwner`).
- سیاست بازیابی فقط پاک سازی است؛ watchdog هرگز خودش وصل نمی کند. تونل سالم با lease گم یا
  heartbeat کهنه پاک نمی شود:
  - مالک زنده: passive.
  - مالک مرده/بی پاسخ و تونل سالم: پذیرش به `DetachedObserved` (`PC-8210`/`PC-8211`/`PC-8212`).
  - نامعتبر و ناسالم: شمارش دو تیک متوالی با کلید `connectionId` (یا `orphan` وقتی lease نیست)
    و سپس `DisconnectCoreAsync` (`PC-8213`، `PC-8214`/`PC-8215`/`PC-8216`).
  - lease/state خراب: قرنطینه و در صورت نیاز ادامه.
  - هیچ چیزی موجود نیست: حذف تسک (`PC-8217`/`PC-8203`).
- liveness تونل جداشده (از 0.8.2، `WatchdogLiveness.cs`): هر تیک مسیر داده فعال (HTTP/DNS) و
  آمار UAPI را بررسی می کند؛ اگر اینترنت فیزیکی نباشد یا خطای گذرا باشد شمارنده صفر/محتاطانه
  است؛ مرگ سرور فقط با 3 تیک متوالی ناموفق و ثابت ماندن `rx` و نبود handshake تازه اثبات و با
  `PC-8241` فقط پاک سازی می شود (بدون اتصال مجدد). probe IP عمومی در این تصمیم نقشی ندارد.
  خواب طولانی (فاصله بیش از 150 ثانیه) با یک تیک مبنای تازه رد می شود.
- lease (`TunnelLease.cs`): فیلدهای `connectionId`، `mode` (Connecting/OwnedActive/
  DetachedIntentional/DetachedObserved)، `reason`، owner PID/start/session،
  `processHeartbeatUtc` (هر 10 ثانیه در `LeaseHeartbeat`) و `monitorHeartbeatUtc` (حداکثر هر
  5 ثانیه)، `updatedAtUtc`، سرویس/آداپتور ثابت، metadata endpoint و `exePath`. نوشتن اتمی
  (فایل `.tmp` + move) و همه تغییرها با mutex lease و fail-closed در صورت خطای mutex؛
  قرنطینه حداکثر 5 فایل.

## پاک سازی، بازیابی و امنیت

- در شروع برنامه، `RecoveryInspector`/`RecoveryLogic` وضعیت state، lease، سرویس، آداپتور، دستگاه
  PnP جامانده و `session.conf` را می بیند: تونل فعال و سالم حفظ می شود (state/lease خراب
  قرنطینه می شود)؛ اگر تونل فعال نیست ولی باقیمانده وجود دارد پاک سازی با `DisconnectAsync`؛
  در غیر این صورت کاری انجام نمی شود (`PC-8140` تا `PC-8145`). علاوه بر این،
  `TemporaryRouteManager.CleanupStaleRoutes()` در شروع برنامه و خروج تمیز برنامه اجرا می شود تا
  مسیرهای `/32` موقت ثبت شده در `temporary-routes.json` از تست های قطع شده/کرش کرده حذف شوند
  (فقط مسیرهایی که خود این قابلیت ساخته و در فایل ثبت کرده است؛ مسیر از قبل موجود حذف نمی شود).
- فایل های حساس: `credentials.dat` و `token.dat` با DPAPI؛ `session.conf` فقط برای SYSTEM و
  Administrators و پس از قطع حذف؛ کانفیگ های موقت تست سلامت در `health` هم همان ACL را دارند و
  در پایان هر تست و شروع/حذف برنامه پاک می شوند.
- هیچ password/token/private key در لاگ، خروجی `status`/`diagnose`، خروجی تست ها یا گیت
  نمی رود؛ CI فایل های `*.conf`، `*.msi`، `account.json`، `manifest.json|csv`،
  `build-progress.json` و `cert-pins.json` را بررسی می کند.
- kill-switch وجود ندارد؛ در قطع ناگهانی ترافیک می تواند مستقیم برود.

## نصب و حذف

- باینری های شخص ثالث با `desktop/build/prepare_binaries.ps1` با نسخه/کامیت/هش ثابت ساخته یا
  دانلود می شوند (`tunnel.dll` از amneziawg-windows با Go 1.25.0 و llvm-mingw، `wintun.dll`
  0.14.1، `wireproxy-awg.exe` v1.0.18) و هش آن ها در `build-setup.ps1` دوباره بررسی می شود.
- publish: `dotnet publish ... -c Release -r win-x64 --self-contained true -p:DebugType=None
  -p:DebugSymbols=false -p:PublishReadyToRun=true`؛ `ca.rsa.4096.crt`، فونت ها، پرچم ها و
  `GUIDE.md` داخل خروجی/برنامه هستند.
- `build-setup.ps1`: نسخه را از csproj می خواند، پوشش PDB و فایل های اعتبارنامه را بررسی
  می کند، متن فارسی و `Farsi.isl` را بدون نیم فاصله/حروف عربی پاک می کند، با ISCC (Inno Setup
  6.7.1) `Setup.exe` و `setup-artifact.json` (نسخه، اندازه، SHA-256) می سازد.
- `PiaConfig.iss`: نصب per-machine در `{autopf}\PiaConfig`، زبان فارسی RTL، میانبر Start Menu
  و میانبر اختیاری دسکتاپ، ورودی حذف در Settings؛ کپی بدون PDB و بدون اطلاعات سازنده/حساب.
  ارتقا: ابتدا `taskkill /IM PiaConfig.exe /F /T`، اگر فایل/سرویس/دستگاه Wintun جامانده باشد
  `PiaConfig.exe disconnect`، fallback با `sc stop/delete PIAConfigTunnel` و حذف دستگاه PnP
  دقیق با `pnputil`؛ در پاک سازی ناقص نصب/ارتقا متوقف می شود و فایل های بازیابی و تسک حفظ می
  شوند. حذف: سوال تعاملی حذف/نگه داشتن داده (`%ProgramData%\PiaConfig`) یا در حالت بی صدا
  نگه داشتن داده مگر `/DELETEDATA=1`؛ حذف `session.conf`، پوشه `health`، تسک watchdog و تسک
  شروع با ویندوز، و سپس فایل های نصب.
- `Setup.exe` و `PiaConfig.exe` امضای دیجیتال ندارند.

## به روزرسانی کوچک (Hot Update)

- workflow `desktop-setup-build.yml` کنار `Setup.exe` از همان پوشه publish بسته `PiaConfig-HotUpdate.zip`
  را می سازد و artifact `PiaConfig-HotUpdate` (نگهداری ۷ روز) را آپلود می کند؛ `PiaConfig-Setup` و
  `setup-artifact.json` دست نمی خورند. manifest شامل `manifest_version=1`، `app_version`،
  `commit_sha`، `run_id`، `run_number`، `built_at_utc`، `setup_sha256`، `setup_size_bytes` و فهرست
  کامل فایل های publish با `path/size/sha256/in_payload` است. `files/` فقط شامل فایل های برنامه
  (`PiaConfig.dll`، `PiaConfig.exe`، `PiaConfig.deps.json`، `PiaConfig.runtimeconfig.json`،
  `GUIDE.md`، `ca.rsa.4096.crt` در صورت وجود) است؛ بدون `.pdb` و فایل credential-like.
- `desktop/tools/Update-PiaConfig.ps1` (سازگار با PowerShell 5.1، UTF-8 با BOM) و
  `Update-PiaConfig.cmd` (drag & drop، self-elevate با UAC): عضویت Administrator با
  `WindowsPrincipal` بررسی می شود (نه `net session`)؛ اگر آرگومان zip نباشد و
  `PiaConfig-HotUpdate.zip` کنار cmd باشد همان استفاده می شود. در حالت غیرادمین،
  `Update-PiaConfig.ps1 -Elevate -CmdPath <cmd> -ZipPath <zip>` خود `powershell.exe` را مستقیما با
  `Start-Process -Verb RunAs` و آرگومان های
  `-NoExit -NoProfile -ExecutionPolicy Bypass -File "<ps1>" -ZipPath "<zip>"` اجرا می کند (نه
  ارتقای خود `.cmd`، چون batch ارتقایافته `%1` را در اولین فاصله می برد)؛ quoting فاصله و `'` در
  مسیرها حفظ می شود و `-NoExit` پنجره خطا را باز نگه می دارد. مسیر ps1 از کنار `-CmdPath` یا در
  نبود آن از `$PSCommandPath` خوانده می شود. در لغو UAC یا خطای ارتقا، پنجره اصلی با پیام واضح باز
  می ماند و خروج 6 برمی گردد (بدون تغییر فایل ها). برچسب «نسخه قبلی» همیشه از منبع نسخه
  `PiaConfig.exe` نصب شده خوانده می شود (نه از `hot-update-state.json` قدیمی؛ state فقط برای
  commit قبلی استفاده می شود). اعتبارسنجی manifest و hashها،
  بررسی سازگاری (همه فایل های غیر payload باید hash یکسان با نصب فعلی داشته باشند وگرنه exit 3
  «Setup.exe همین run را نصب کن»)، قطع امن تونل با `PiaConfig.exe disconnect` و بررسی پاکسازی
  مطابق StopTunnelAndApp (اگر disconnect با خروج 0 تمام شود ولی آداپتور/منابع هنوز دیده شوند تا
  ۱۰ بار هر ۵۰۰ms صبر می شود؛ در نبود پاکسازی، exit 4 بدون تغییر فایل ها)، توقف tray app، پشتیبان در
  `%ProgramData%\PiaConfig\hot-update-backup\<version>-<timestamp>\` (نگهداری ۳ نسخه)، کپی فقط
  فایل های متفاوت و تأیید hash مقصد، برگشت خودکار از پشتیبان در خطای کپی، و اجرای مجدد عادی
  `PiaConfig.exe` (چون requireAdministrator است، نه روش غیرادمین). `-DryRun` فقط بررسی و فهرست
  تغییرات است؛ `-Rollback` آخرین پشتیبان را برمی گرداند. نام سرویس/آداپتور و تسک ها از کد است
  (`PIAConfigTunnel`، `PIAConfigTunnelWatchdog`، `PiaConfigStartup`) و تسک ها تغییر نمی کنند.
- خروجی ها: 0 اعمال شد، 2 از قبل به روز، 3 نیاز به Setup.exe، 4 پاکسازی تونل ناقص، 5 خطای
  manifest/hash یا خطای دیگر، 6 لغو/خطای ارتقای UAC. لاگ انگلیسی در
  `%ProgramData%\PiaConfig\logs\hot-update.log`.
- تست CI ابزار: `desktop/tools/test-update-cmd.ps1` در `ci.yml` (Windows PowerShell 5.1) شاخه های
  ادمین/ارتقا/خطای ارتقا، zip پیش فرض کنار cmd، حفظ مسیرهای دارای فاصله و `'` و ماندن پنجره در
  خطا را با stub و `Update-PiaConfig.ps1 -Elevate` واقعی بررسی می کند؛ در سناریوی mock
  `Start-Process` بررسی می شود که `powershell.exe` با `RunAs`، `-NoExit`، `-File` و `-ZipPath` با
  مسیرهای quoted فراخوانی شود.
- smoke در `desktop-setup-build.yml` بسته را روی همان نصب Setup.exe آزمایش می کند: تست منفی
  (hash متفاوت فایل runtime → exit 3 بدون تغییر فایل)، DryRun (با `hot-update-state.json` کهنه و
  بررسی اینکه برچسب نسخه قبلی از فایل نصب شده می آید)، برگشت خودکار در خطای کپی، اعمال
  واقعی با بررسی hashها و اجرای برنامه، Rollback و اعمال مجدد، و سپس مسیرهای قبلی uninstall.

## جدول کد برنامه (`desktop/src/PiaConfig/`)

ستون نسخه برای همه فایل های برنامه `2.3.1` (همراه برنامه) است و در جدول تکرار نشده است.

| فایل | چیست | چه می کند | وابسته به |
|---|---|---|---|
| `Program.cs` | نقطه ورود | مسیر `/service` با `tunnel.dll`، اجرای tray بدون آرگومان، CLI | `TrayApp`, `Cli`, `ConnectionManager`, `tunnel.dll` |
| `Cli.cs` | دستورهای خط فرمان | login, servers, connect, disconnect, watchdog, status, diagnose, help | `ConnectionManager`, `WatchdogRunner`, `PiaApi`, `PiaSession`, `CredentialStore` |
| `ConnectionManager.cs` | هسته اتصال/قطع/وضعیت/تشخیص | جریان اتصال، بررسی و پذیرش، قطع و بازیابی، اتصال مجدد و probeهای عمومی | `PiaApi`, `PiaSession`, `ServiceManager`, `NetworkOps`, `NativeNetwork`, `StateStore`, `TunnelLease`, `WatchdogTaskManager`, `WintunPnpDevice`, `TunnelLogic`, `TunnelStats`, `HttpFactory`, `OperationTimer` |
| `AppPaths.cs` | مسیرها و ACL | مسیرهای `%ProgramData%\PiaConfig`، محدود کردن ACL با `icacls`، خواندن نسخه برنامه | فایل سیستم، `icacls.exe` |
| `AppLog.cs` | لاگ برنامه | نوشتن لاگ چرخشی با کد `PC-xxxx` در `logs\pia-config.log` | `AppPaths` |
| `AppDialog.cs` | دیالوگ تم دار | جایگزین `MessageBox` سیستمی، انتخابگر علاقه مندی، مقایسه سرورها، انتخابگر مدت Snooze (5/30/120) و دیالوگ سه گزینه ای با چک باکس «همیشه همین انتخاب» | `UiTheme`, `MessageCenter`, `ServerComparison` |
| `AppToast.cs` | اعلان toast | نمایش اعلان درون برنامه با رنگ/آیکون تم | `UiTheme`, `MessageCenter` |
| `UiTheme.cs` | تم | اعمال تم روشن/تیره و منابع رنگ | `Themes/*.xaml` |
| `MessageCenter.cs` | مرکز پیام | نگه داشتن آخرین پیام های برنامه برای نمایش | `AppToast`, `AppDialog` |
| `StatusBanner.cs` | بنر وضعیت | نمایش بنر با نوار لهجه هم راستا با گوشه ها | `UiTheme` |
| `NoMirror.cs` | کمک RTL | جلوگیری از آینه شدن محتوا در RTL | — |
| `IconPath.cs` | کنترل آیکون | شکل خطی آیکون با `NoMirror` | `NoMirror` |
| `FlagIcon.cs` | کنترل پرچم | کشیدن پرچم کشور با نسبت درست، بدون حاشیه/برش اضافه (گوشه های گرد داخل خود PNG) و بدون آینه | `FlagIconProvider`, `NoMirror` |
| `FlagIconProvider.cs` | منابع پرچم | بارگذاری PNGهای جاسازی شده `Flags/*.png` و کد ناشناخته -> `neutral` | منابع برنامه |
| `Sparkline.cs` | نمودار کوچک | رسم نمودار ترافیک زنده | — |
| `StackedBar.cs` | نوار پیشرفت | نوار چندبخشی وضعیت تست/سرعت | — |
| `MainLogic.cs` | منطق مشترک UI | نام کشورها، `Ltr`، فیلتر/جستجو، کلید و مهاجرت علاقه مندی پایدار، قالب زمان | `ServerNaming`, `SettingsStore` |
| `MainWindowService.cs` | منطق نمایش | ساخت متن/رنگ وضعیت، وضعیت دکمه اتصال، فیلتر و حالت UI سرعت | `ServerHealth`, `MainLogic` |
| `MiniHomeWindow.xaml` | پنجره اصلی WPF | Mini Home، کارت ها، پنل سرورها/حساب/تنظیمات/رویدادها، منابع تم | `Themes/*`, `ServerColumns` |
| `MiniHomeWindow.xaml.cs` | کد پنجره اصلی | tray، اتصال/قطع/لغو، تست ها، تنظیمات، رویدادها، تایمرها، میانبر سراسری، taskbar، جای پنجره | همه ViewModelها و هسته |
| `MiniHomeViewModel.cs` | ViewModel صفحه اصلی | وضعیت اتصال، دکمه Power، سرور انتخاب شده، IP، ترافیک، فرمان ها | `MainWindowService`, `MiniHomeCards` |
| `MiniHomeCards.cs` | سرویس کارت ها | ساخت داده کارت های محافظت/سرور/اخیر/IP/ترافیک/علاقه مندی (۶ سرور اخیر و ۱۲ جایگاه علاقه مندی)، حذف پسوند Stream+ از نام کارت سرور، انتخاب IP و VPN IP، مبدل پرچم | `StateStore`, `ServerHealth`, `MainLogic`, `ServerNaming` |
| `MiniCardLayout.cs` | چیدمان کارت ها | تعریف کارت ها، ترتیب/نمایش و ارتفاع تخمینی | `SettingsStore` |
| `ServerPanel.cs` | ViewModel/سرویس سرورها | فهرست مجازی/درختی، فیلتر کشور/وضعیت/علاقه مندی/سریع/Stream+/اخیر، مرتب سازی، انتخاب چندتایی و کیبورد (Ctrl/Shift/Home/End/Page/Space/Esc/Ctrl+A)، تست سلامت پیش فرض/همه/فیلترشده و تست سرعت، ویرایش ردیف | `ServerHealth`, `HealthTester`, `SpeedTester`, `PiaApi`, `MainLogic` |
| `AccountPanel.cs` | صفحه حساب | ورود با رمز یا نشست PIA، وضعیت/تمدید/خروج، پیام ها و پیوند صفحه رسمی حساب PIA | `CredentialStore`, `PiaSession`, `PiaClientSession`, `TokenStore` |
| `SessionRenewal.cs` | تمدید خودکار توکن | سیاست آستانه ۱۸ ساعت و backoff 429، منطق مشترک تمدید دستی/پس زمینه و سریال سازی با mutex عملیات | `AccountPanelService`, `TokenStore`, `PiaSession`, `PiaClientSession`, `NamedMutexGuard` |
| `AutomationLogic.cs` | منطق موج 2.3 | تصمیم اتصال خودکار شروع/بازگردانی، تاخیر تلاش دوباره (5/10/20s، سقف 3 تلاش)، انتخاب مدت Snooze و شمارش معکوس، نرمال سازی و زمان بندی بازه های فهرست/تست سلامت | — |
| `AutomationState.cs` | state خودکارسازی | خواندن/نوشتن اتمی `automation-state.json` (Snooze تا/منطقه/سرور و زمان های بعدی/بازه ها)، پاکسازی مقادیر نامعتبر، بدون راز | `AppPaths` |
| `ServerComparison.cs` | مقایسه سرورها | ساخت ردیف های مقایسه تست ها (مرتب بر اساس تاخیر، ناموفق ها آخر، سقف ۸) و انتخاب بهترین سرور | `ServerHealth`, `MainLogic`, `ServerNaming` |
| `EventsPanel.cs` | صفحه رویدادها | فهرست مجازی تک صفحه ای (بدون صفحه بندی) با جدیدترین رویداد اول، کپی/حذف رویدادهای مهم و به روزرسانی بدون بازسازی در صورت تغییر نکردن داده | `ImportantEvents`, `AppLog` |
| `SettingsPanel.cs` | صفحه تنظیمات | تب های ظاهر/کارت ها، اتصال (چک باکس های اتصال خودکار، توقف موقت، بروزرسانی زمان بندی شده و بازه ها)، Bypass، عمومی، مصرف، داده، درباره؛ پرچم ها و ذخیره | `SettingsStore`, `UsageStats`, `DataMaintenance`, `UpdateChecker`, `StartupTaskManager` |
| `ServerColumns.cs` | تعریف ستون ها | عرض/ترتیب مشترک ستون های سرور برای XAML و تست | — |
| `SettingsStore.cs` | settings.json | خواندن/نوشتن/پاکسازی تنظیمات، `FeatureFlags`، بازه های زمان بندی (`scheduledListRefreshHours`/`scheduledHealthTestHours`)، مهاجرت علاقه مندی با backup | `MainLogic`, `ServerListCache`, `AutomationLogic` |
| `StateStore.cs` | state.json | خواندن/نوشتن اتمی، تشخیص خراب/نامعتبر، قرنطینه | `StateValidation`, `AppPaths` |
| `StateValidation.cs` | اعتبارسنجی state | قواعد معنایی `STATE-SCHEMA.md` | — |
| `TunnelLease.cs` | lease و watchdog state | مدل/اعتبارسنجی/ذخیره اتمی lease با mutex و قرنطینه، هویت پردازش، `WatchdogStateStore` | `NamedMutexGuard`, `AppPaths` |
| `LeaseHeartbeat.cs` | heartbeat | به روزرسانی دوره ای heartbeat پردازش (10s) و مانیتور (حداکثر 5s) | `TunnelLease` |
| `NamedMutexGuard.cs` | mutex سراسری | گرفتن/رهاسازی mutex با مهلت و گزارش خطا؛ شامل `Global\PiaConfigBackgroundTestMutex` برای سریال سازی تست های خودکار/دستی | — |
| `RecoveryLogic.cs` | بازیابی شروع | تصمیم حفظ/پاکسازی بر اساس state/lease/سرویس/آداپتور/Wintun | `StateStore`, `TunnelLease`, `ServiceManager`, `NetworkOps`, `WintunPnpDevice` |
| `WatchdogLogic.cs` | تصمیم watchdog | مالک زنده/کهنه/بی پاسخ، سلامت ساختاری، جدول تصمیم دو تیک | `TunnelLease`, `ProcessIdentity` |
| `WatchdogLiveness.cs` | liveness جداشده | تصمیم مرگ سرور تونل جداشده با 3 تیک، rx ثابت و هندشیک تازه | `TunnelStats`, `WatchdogState` |
| `WatchdogRunner.cs` | یک تیک watchdog | mutexها، بررسی وضعیت، تصمیم، قرنطینه، پاکسازی، حذف تسک | `WatchdogLogic`, `WatchdogLiveness`, `ConnectionManager`, `WatchdogTaskManager`, `ServiceManager`, `NetworkOps` |
| `WatchdogTaskManager.cs` | تسک watchdog | ساخت/اعتبارسنجی/حذف تسک SYSTEM با COM و XML | Task Scheduler COM |
| `ServiceManager.cs` | سرویس تونل | نصب/حذف/پرس و جو و انتظار سرویس `PIAConfigTunnel` (SCM و PowerShell) | `sc.exe`, PowerShell |
| `NetworkOps.cs` | عملیات شبکه | snapshot مسیرها/DNS/آداپتورها/IPv6، اعمال/حذف مسیرها و DNS، تشخیص VPN دیگر و `ActiveUpstreamTunnel` (آداپتور TUN روی مسیر پیش فرض) | `NativeNetwork`, `Ps` (PowerShell fallback) |
| `NativeNetwork.cs` | شبکه بومی | خواندن/اعمال آداپتور، مسیر، DNS و متریک با API ویندوز و گزارش خطا | iphlpapi/NetworkInterface |
| `NativeRoutePlan.cs` | برنامه مسیرها | ساخت برنامه حذف/ایجاد/متریک برای اعمال بومی | `NetworkOps` |
| `WintunPnpDevice.cs` | دستگاه جامانده | یافتن/حذف دقیق دستگاه `SWD\Wintun` با نام اتصال `PIAConfigTunnel` با `pnputil`؛ لاگ تشخیصی `PC-4024` از همه دستگاه های Wintun (نام، InstanceId و مالکیت PiaConfig) بدون تغییر شرایط حذف | `ServiceManager`, `Ps` |
| `TunnelAdapterClassifier.cs` | تشخیص آداپتور | تفکیک آداپتور زنده از دستگاه PnP جامانده (ifIndex=0 و Disconnected) | `AdapterInfo` |
| `TunnelLogic.cs` | منطق مانیتور | حکم سلامت مانیتور، آستانه 3 خطا/12 ثانیه، پذیرش unverified، انتخاب کاندید، تصمیم پس از بازبینی قطع/اتصال (`DecideMonitorLossAfterRecheck`) | `TunnelStats`, `ProbeDiagnostics` |
| `TunnelStats.cs` | آمار تونل | خواندن آمار UAPI (آخرین handshake، rx/tx) | سرویس/آداپتور تونل |
| `DnsProbe.cs` | بررسی DNS | پرس و جوی مستقیم UDP به DNSهای تونل با تلاش و تشخیص خطا | — |
| `ProbeDiagnostics.cs` | خلاصه probe | متن خلاصه خطاهای probe/DNS برای لاگ | — |
| `HttpFactory.cs` | HTTP | ساخت HttpClient با ترجیح IPv4 و fallback پراکسی سیستم | — |
| `PiaApi.cs` | API پیا | serverlist v7، توکن (با تشخیص 429/rate limit و backoff)، کلید AWG، بررسی گواهی/CA و cn، کش فهرست | `HttpFactory`, `ServerListCache`, `ca.rsa.4096.crt` |
| `PiaSession.cs` | نشست و توکن | گرفتن توکن PIA و کش رمزنگاری شده 20 ساعته (TokenStore) | DPAPI |
| `PiaClientSession.cs` | نشست کلاینت PIA | خواندن `account.json` کلاینت PIA نصب شده | `Program Files\Private Internet Access` |
| `CredentialStore.cs` | اعتبارنامه | ذخیره/خواندن/پاک کردن نام کاربری و رمز با DPAPI | `Dpapi`, `AppPaths` |
| `Dpapi.cs` | رمزنگاری | رمزنگاری/رمزگشایی DPAPI | — |
| `ConfigBuilder.cs` | کانفیگ AWG | ساخت متن کانفیگ با `Table = off` و پارامترهای سرور | `AwgKeyResponse` |
| `X25519.cs` | رمزنگاری | تولید جفت کلید X25519 | — |
| `ServerHealth.cs` | سلامت/سرعت سرور | مدل/ذخیره `server-health.json`، مرتب سازی/فیلتر، وضعیت تست، انتخاب علاقه مندی ها برای تست سریع | `AppPaths`, `MainLogic` |
| `HealthTester.cs` | تست سلامت | تست همزمان (4) از طریق `wireproxy-awg.exe` SOCKS5، پیشرفت/لغو؛ در حالت متصل برای سرورهای دیگر route موقت `/32` از gateway فیزیکی پیش از `add-awg-key` می گیرد و سرور متصل را از داخل تونل تست می کند | `Socks5Http`, `ConfigBuilder`, `PiaApi`, `ServerHealth`, `TemporaryRouteManager` |
| `SpeedTester.cs` | تست سرعت | دانلود/تست سرعت سرور متصل یا چندسروره با پیشرفت/لغو | `WireproxySpeedTester`, `ServerHealth` |
| `WireproxySpeedTester.cs` | تست سرعت userspace | اجرای wireproxy موقت برای تست بدون قطع اتصال؛ در حالت متصل برای سرور غیر متصل route موقت `/32` می گیرد و سرور متصل را به `SpeedTester` داخل تونل می سپارد | `ConfigBuilder`, `Socks5Http`, `TemporaryRouteManager` |
| `TemporaryRouteManager.cs` | مسیر موقت تست | ساخت/آزادسازی routeهای `/32` از gateway فیزیکی با ref-count، ثبت در `%ProgramData%\PiaConfig\temporary-routes.json`، عدم حذف route از قبل موجود، پاکسازی پس از کرش/خروج؛ کد `PC-6011`/`PC-6012` | `NetworkOps`, `NativeNetwork`, `AppPaths` |
| `Socks5Http.cs` | HTTP از SOCKS5 | درخواست HTTP از طریق پروکسی SOCKS5 | — |
| `ServerListCache.cs` | کش فهرست | ذخیره/خواندن serverlist v7 و زمان دریافت، عمر تازه 1 ساعت | `AppPaths` |
| `ServerNaming.cs` | نام سرورها | نام کشور/شهر/شماره، Stream+، شماره پایدار، کلید پایدار علاقه مندی | `MainLogic` |
| `HotkeySpec.cs` | میانبر و taskbar | تحلیل/ثبت میانبر سراسری (پیش فرض Ctrl+Alt+Q) و منطق نوار پیشرفت taskbar | user32 |
| `StartupTaskManager.cs` | شروع با ویندوز | ساخت/حذف تسک Task Scheduler با RunLevel HighestAvailable | Task Scheduler COM |
| `UpdateChecker.cs` | بررسی بروزرسانی | بررسی نسخه جدید از endpoint عددی مخزن و مقایسه نسخه | `HttpFactory` |
| `UsageStats.cs` | آمار مصرف | ثبت/ذخیره آمار روزانه/هفتگی/ماهانه و بازنشانی | `AppPaths` |
| `DataMaintenance.cs` | داده ها | پشتیبان/بازگردانی/بازنشانی تنظیمات و داده (با حفظ اعتبارنامه) و گزارش تشخیصی JSON | `SettingsStore`, `AppPaths` |
| `ImportantEvents.cs` | رویدادهای مهم | تشخیص خطوط مهم لاگ برای نمایش در صفحه رویدادها (شامل `PC-1021` VPN بالادست) | `AppLog` |
| `UserMessages.cs` | پیام خطا | متن فارسی کدهای `PC-xxxx` (شامل راهنمای VPN بالادست TUN در `PC-3006`) | — |
| `OperationTimer.cs` | زمان سنج | اندازه گیری زمان مراحل عملیات (کدهای `PC-3200`/`PC-4200`) | — |
| `Ps.cs` | اجرای PowerShell | اجرای اسکریپت/JSON PowerShell با خروجی و کد خطا | `powershell.exe` |
| `TrayApp.cs` | راه اندازی tray | WPF Application، تک نمونه، رویداد نمایش پنجره، بازیابی شروع با `StartupRecoveryOutcome` برای اتصال خودکار، پاکسازی routeهای موقت تست و فایل های موقت سلامت، مهاجرت علاقه مندی بعد از نمایش پنجره، لاگ زمان بندی شروع `PC-8300` | `TrayController`, `RecoveryLogic`, `TemporaryRouteManager`, `SettingsStore`, `StartupTiming`, `AutomationLogic` |
| `StartupTiming.cs` | زمان بندی شروع | ثبت یک بار مراحل شروع برای لاگ `PC-8300` و بررسی CI زمان تا پنجره | — |
| `TrayController.cs` | کنترل tray | آیکون/منو، مانیتور با بازبینی وضعیت تحت mutex عملیات پیش از اتصال مجدد، اتصال/قطع/لغو/اتصال مجدد، خروج، heartbeat، usage؛ منوی tray شامل وضعیت/ادامه Snooze | همه سرویس های مربوط |
| `TrayController.Automation.cs` | خودکارسازی موج 2.3 | Snooze (شروع/لغو/ادامه/بازیابی پس از خروج)، اتصال خودکار شروع با تلاش دوباره و پیام خطا، زمان بند بروزرسانی فهرست و تست سلامت علاقه مندی ها با mutex تست پس زمینه، رویدادهای به روزرسانی پنجره | `AutomationLogic`, `AutomationState`, `TrayController`, `HealthTester`, `PiaApi`, `CredentialStore` |
| `TrayMenu.cs` | منوی tray | مدل/سازنده منوی tray و رندر پالت تم؛ ردیف وضعیت Snooze و اقدام «ادامه اتصال» | `TrayLogic`, `ServerNaming`, `AutomationLogic` |
| `TrayLogic.cs` | وضعیت tray | متن/رنگ/حالت آیکون، tooltip (سرور، IP، مدت اتصال یا Snooze با سقف ۶۳ کاراکتر)، برچسب منوی Snooze، انتخاب خروج و انتخاب IP آخرین سرور برای اتصال tray | — |
| `TrayIconFactory.cs` | آیکون tray | ساخت آیکون رنگی بر اساس وضعیت/تم | `Drawing` |
| `PiaConfig.csproj` | پروژه | تنظیمات build، نسخه 2.3.1، منابع فونت/پرچم/آیکون/CA/GUIDE | .NET 10 WPF |
| `app.manifest` | manifest | `requireAdministrator`، نسخه 2.3.1.0، supportedOS | — |
| `Themes/ThemeBase.xaml` | منابع استایل | استایل کنترل ها و پنجره WPF | `ThemeColors*` |
| `Themes/ThemeColorsLight.xaml` | رنگ تم روشن | متغیرهای رنگ تم روشن | — |
| `Themes/ThemeColorsDark.xaml` | رنگ تم تیره | متغیرهای رنگ تم تیره | — |
| `app.ico` | آیکون | آیکون برنامه و نصب کننده (تولید با `make-icon.ps1`) | — |
| `Fonts/Vazirmatn-*.ttf` و `OFL.txt` | فونت | فونت فارسی همراه برنامه (v33.003، SIL OFL) | — |
| `Flags/*.png` | پرچم ها | 119 پرچم کشور + `neutral.png` از `country-flag-icons` (MIT)، ابعاد 320x213 | — |

## جدول تست ها، ابزارها و اسکریپت ها

| فایل | چیست | چه می کند | وابسته به | نسخه/وضعیت |
|---|---|---|---|---|
| `desktop/tests/PiaConfig.Tests/Program.cs` | تست های آفلاین | تست واحد/رندر/منطق (بیش از 70 تابع تست بدون پکیج NuGet)، تست های اختیاری با متغیر محیطی برای اتصال شبکه بومی/سلامت/سرعت | پروژه برنامه، `PiaConfig.Tests.csproj` | بدون نسخه؛ با برنامه |
| `desktop/tests/PiaConfig.Tests/PiaConfig.Tests.csproj` | پروژه تست | ارجاع به برنامه و کپی `ca.rsa.4096.crt` | برنامه | — |
| `desktop/setup/PiaConfig.iss` | اسکریپت Inno Setup | نصب/ارتقا/حذف، پاکسازی تونل/دستگاه Wintun/تسک ها، سوال داده ها | Inno Setup 6.7.1 | پیش فرض 2.3.1 |
| `desktop/setup/Farsi.isl` | ترجمه فارسی Inno | متن فارسی نصب کننده | Inno Setup | ترجمه غیررسمی |
| `desktop/setup/build-setup.ps1` | ساخت نصب کننده | بررسی هش/فایل ها، پاکسازی متن فارسی، اجرای ISCC، خروجی `Setup.exe` و `setup-artifact.json` | `prepare_binaries.ps1`, ISCC, `app.ico`, بنرها | — |
| `desktop/setup/installer-test.ps1` | تست smoke نصب | نصب بی صدا، بررسی فایل/هش/رجیستری/میانبر/نبود راز، diagnose/status/tray، حذف با/بدون داده، سناریوهای D11/D12/D13، مقایسه snapshot | `Setup.exe` artifact | — |
| `desktop/setup/setup-banner.png`، `setup-small.png` | تصاویر نصب | بنر و لوگوی کوچک نصب (تولید با `make-icon.ps1`) | — | تولیدشده |
| `desktop/build/prepare_binaries.ps1` | آماده سازی باینری ها | ساخت `tunnel.dll` (کامیت ثابت، Go 1.25.0، llvm-mingw)، دانلود `wintun.dll` و `wireproxy-awg.exe` با هش ثابت | git, Go 1.25.0, curl, llvm-mingw | — |
| `desktop/build/watchdog.ps1` | watchdog ایمنی قدیمی | بعد از تاخیر، فقط سرویس های با الگوی `PIAConfig*` را stop/delete می کند | PowerShell | — |
| `desktop/build/verify-phase0.ps1` | تایید بازیابی | تست های بدون رمز watchdog/lease/قرنطینه/mutex/تسک/بازیابی شروع/نصب کننده روی runner؛ نیازمند Admin | برنامه build شده، `desktop/build/watchdog.ps1` | — |
| `desktop/build/compose_recovery_report.py` | گزارش ساز | ساخت گزارش و JSON پاکسازی شده تایید بازیابی | Python stdlib | — |
| `desktop/build/ca.rsa.4096.crt` | گواهی CA | گواهی رسمی CA پیا برای بررسی TLS | — | MIT |
| `desktop/build/verify-trigger.txt` | ماشه workflow | تغییر آن workflow `phase0-verify.yml` را اجرا می کند | — | — |
| `desktop/build/results/*` | نتایج | گزارش تایید بازیابی (تاریخی، تولید workflow) | workflowها | تاریخی |
| `docs/history/setup/*` | گزارش های قدیمی | گزارش های نصب 0.3.0 و 0.7.0 | — | تاریخی |
| `docs/history/phase0/*` | اسناد قدیمی Phase 0 | README، طرح ها، `STATE-SCHEMA.md` و نتایج قدیمی Phase 0 | — | تاریخی |
| `desktop/testing/network-snapshot.ps1` | snapshot شبکه | گرفتن adapters/routes/DNS/services با ماسک IPv4/IPv6/نام/مسیر | PowerShell | — |
| `desktop/testing/network-compare.ps1` | مقایسه snapshot | مقایسه دو snapshot، خروج 0 فقط اگر برابر باشند | PowerShell | — |
| `desktop/testing/hold-mutex.ps1` | نگه دارنده mutex | نگه داشتن mutexهای Operation/Watchdog/Lease برای تست A18/رقابت | PowerShell | — |
| `desktop/testing/safe-process.ps1` | اجرای امن برنامه | اجرای برنامه خارجی با stdout/stderr جدا و تشخیص موفقیت با exit code | PowerShell 5.1 | — |
| `desktop/testing/tunnel-safety-watchdog.ps1` | watchdog ایمنی دستی | بعد از تاخیر فقط سرویس و آداپتور دقیق `PIAConfigTunnel` را حذف می کند | `safe-process.ps1` | — |
| `desktop/testing/phase4/phase4-common.ps1` | کمک مشترک | توابع مشترک تست های فاز ۴ (تسک ایمنی، محیط، cleanup) | `safe-process.ps1` | — |
| `desktop/testing/phase4/safety-restore.ps1` | تسک ایمنی SYSTEM | بعد از تاخیر disconnect، حذف قوانین `PiaTest*`، watchdog و حذف تسک خود | PowerShell, `tunnel-safety-watchdog.ps1` | — |
| `desktop/testing/phase4/test1.ps1` | تست 1 | 3 چرخه اتصال/قطع و شمارش Checks/PC-3105/3107/3108/3109 | `phase4-common.ps1` | نیازمند ویندوز واقعی |
| `desktop/testing/phase4/test2.ps1` | تست 2 | بستن TCP 80/443 برنامه، بیکاری 10 دقیقه، نبود اتصال مجدد | همان | همان |
| `desktop/testing/phase4/test3.ps1` | تست 3 | تونل جداشده، بیکاری 10 دقیقه، بررسی liveness watchdog | همان | همان |
| `desktop/testing/phase4/test4.ps1` | تست 4 | بستن UDP endpoint، زمان تشخیص DeadServer و اتصال مجدد | همان | همان |
| `desktop/testing/phase4/test5.ps1` | تست 5 | تونل جداشده + UDP مسدود، تشخیص watchdog و بازگشت اینترنت | همان | همان |
| `desktop/testing/phase4/ci-safety-smoke.ps1` | smoke CI | تست چرخه تسک ایمنی و اجرای test1..5 با stub در Windows PowerShell 5.1 | `phase4-common.ps1`, stub | — |
| `desktop/tools/make-icon.ps1` | ابزار ساخت آیکون | تولید `app.ico` و بنرهای نصب با System.Drawing | PowerShell | build-only |
| `desktop/tools/Update-PiaConfig.ps1` | به روزرسانی کوچک | اعتبارسنجی manifest/hash، بررسی سازگاری ساختار، قطع امن تونل با صبر کوتاه برای حذف آداپتور، پشتیبان/برگشت خودکار، کپی فایل های تغییرکرده، DryRun و Rollback؛ ارتقای مستقیم `powershell.exe` با `-NoExit -File`؛ PowerShell 5.1 با BOM | `PiaConfig.exe`, ProgramData | 2.3.1 |
| `desktop/tools/Update-PiaConfig.cmd` | اجرای به روزرسانی | drag & drop، zip پیش فرض کنار cmd، بررسی ادمین با WindowsPrincipal، self-elevate با UAC از طریق `-Elevate`، حفظ پنجره با پیام در لغو/خطای ارتقا | `Update-PiaConfig.ps1` | 2.3.1 |
| `desktop/tools/test-update-cmd.ps1` | تست ابزار به روزرسانی | smoke تست شاخه های cmd/ارتقا، zip پیش فرض، mock ارتقای مستقیم PowerShell و مسیرهای دارای فاصله و `'` در Windows PowerShell 5.1 | `Update-PiaConfig.cmd`, `Update-PiaConfig.ps1` | 2.3.1 |

## جدول workflowها (`.github/workflows/`)

| فایل | چیست | ماشه و کار | وابستگی |
|---|---|---|---|
| `ci.yml` | CI عمومی | push به `main`/`dev/**` و PR: بررسی syntax پایتون در `desktop`، syntax همه `.ps1`، smoke `desktop/tools/test-update-cmd.ps1` در Windows PowerShell 5.1، dry-run تست های phase4 و safety-restore، smoke تسک ایمنی، بررسی فایل های لازم، بررسی نبود فایل های حساس/راز | windows-latest, Python 3.12 |
| `desktop-build.yml` | build برنامه | push به `dev/desktop-app` با تغییر src/tests/workflow: build، تست واحد، اتصال شبکه بومی واقعی، اسکرین شات های Mini Home و طراحی HTML، آپلود `MiniHomeScreenshots`، smoke آیکون tray 5 ثانیه | windows-latest, .NET 10, Edge/Chrome |
| `desktop-setup-build.yml` | ساخت و smoke نصب | ساخت باینری ها از `desktop/build`، publish self-contained با ReadyToRun (SDK ثابت `10.0.405`)، build `Setup.exe`، ساخت zip و artifact `PiaConfig-HotUpdate`، اسکن Defender، آپلود `PiaConfig-Setup`، smoke نصب/حذف و به روزرسانی کوچک روی runner تمیز | windows-latest, .NET 10, Inno Setup, `installer-test.ps1`, `Update-PiaConfig.ps1` |
| `phase0-verify.yml` | تایید بازیابی | ماشه تغییر فایل های `desktop/build` یا dispatch: build برنامه و اجرای `desktop/build/verify-phase0.ps1` بدون رمز، گزارش در `desktop/build/results` و commit | windows-latest, .NET 10, Python 3.12 |
| `make-icon.yml` | تولید آیکون | ماشه تغییر `make-icon.ps1` یا dispatch: اجرای ابزار و commit `app.ico` و بنرها | windows-latest |

## باینری ها، دارایی ها و وابستگی ها

| مورد | چیست | نسخه/هش | استفاده | مجوز/منبع |
|---|---|---|---|---|
| `PiaConfig.exe` | خروجی برنامه | 2.3.1 (build از `PiaConfig.csproj`) | tray/CLI/سرویس `/service` | کد خود پروژه |
| `tunnel.dll` | کتابخانه تونل AmneziaWG | کامیت `e90531d15802cb976773f3b63443bc281f738ca3`، Go 1.25.0، SHA-256 `e1ea685c311bb62f72b2a9a1974fd64925b92fd89f76b0f5759c688ff14cc552` | سرویس تونل با `WireGuardTunnelService` | MIT، amnezia-vpn/amneziawg-windows |
| `wintun.dll` | درایور/کتابخانه TUN ویندوز | 0.14.1 (amd64)، SHA-256 `e5da8447dc2c320edc0fc52fa01885c103de8c118481f683643cacc3220dafce` | آداپتور تونل | Wintun/WireGuard LLC |
| `wireproxy-awg.exe` | پروکسی userspace AWG | v1.0.18، کامیت `84f4795ea76f9c3168a61e478d0fe0e5c3238308`، SHA-256 `3e59b2c518cf2402f8d858caf977205dfa9277703eddb266a34395c93674bbec` | تست سلامت/سرعت بدون قطع تونل | ISC |
| `ca.rsa.4096.crt` | گواهی CA پیا | SHA-256 `32e9b1d1433ea97614f2a14c6e358e3f57c0570cc9f6b2ee812699ba696c66ab` | بررسی TLS سرورهای پیا | MIT، pia-foss/manual-connections |
| فونت های Vazirmatn | فونت رابط | v33.003 (Regular/Medium/Bold) | جاسازی در برنامه | SIL OFL 1.1 |
| `Flags/*.png` | پرچم کشورها | `https://github.com/catamphetamine/country-flag-icons` (119 کشور + neutral، 320x213؛ MIT، متن مجوز در `desktop/THIRDPARTY.md`) | نمایش پرچم | MIT |
| .NET 10 LTS | پلتفرم اجرا | `net10.0-windows`، SDK 10.0.x در CI؛ publish self-contained | build و اجرا | — |
| WPF / WindowsForms | UI | همراه .NET 10 | پنجره و tray | — |
| Inno Setup | ساخت نصب کننده | 6.7.1 (پیش نصب روی windows-latest) | build-time | Inno Setup |
| Go 1.25.0 + llvm-mingw 20201020 | ساخت tunnel.dll | نسخه/هش ثابت در `desktop/build/prepare_binaries.ps1` | build-time | — |
| Python 3.12 | اسکریپت ها و گزارش سازها | stdlib | build/گزارش | — |
| PowerShell 5.1/7 | اسکریپت های نصب/تست/شبکه | سیستم/CI | تست و برخی عملیات شبکه | — |
| GitHub Actions | CI | checkout@v4، setup-dotnet@v4، setup-python@v5، upload/download-artifact@v4 | CI | — |
