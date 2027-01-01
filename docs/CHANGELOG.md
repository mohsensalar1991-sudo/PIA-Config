# تغییرات PiaConfig دسکتاپ

تاریخچه تغییرات برنامه دسکتاپ از نسخه `2.0.0`. تاریخچه برنامه قدیمی Python/PowerShell در
`CHANGELOG.md` ریشه (شاخه `main`) است.

## 2.3.1 — 2027-01-01 (پیش انتشار `v2.3.1-beta.1`)

### قابلیت ها و بهبودها
- **VPN بالادست (عبور از تونل دیگر):** `NetworkOps.ActiveUpstreamTunnel` آداپتور TUN فعال غیر از
  `PiaConfigTunnel` را که مسیر پیش فرض IPv4 روی آن است تشخیص می دهد (روی همان
  `baseline.DefaultRoute`/`baseline.Adapters` اتصال). در `ConnectionManager` بلافاصله پس از
  `PC-3005` خط `PC-1021` با متن `via upstream VPN adapter=<name> ifIndex=<n>` ثبت می شود و در
  صفحه رویدادها با متن «اتصال از داخل VPN دیگر (<name>)» نمایش داده می شود؛ بدون VPN بالادست
  هیچ خط یا تغییر رفتاری نیست. هسته اتصال، انتخاب مسیر، DNS و تنظیمات تغییر نکرده اند.
- **راهنمای خطای اتصال:** متن `PC-3006` در `UserMessages` به «تایید اتصال تونل ناموفق بود و
  پاسخی از تونل دریافت نشد. اگر VPN دیگری روشن است، مطمئن شوید در حالت TUN وصل است و دوباره
  تلاش کنید.» تغییر کرد؛ منطق تشخیص/تلاش دوباره عوض نشده است.
- **برچسب های تست سرور:** عبارت «بیرون از تونل» در دیالوگ تست چند سرور و پیام های `PC-6011`/
  `PC-6012` به «از مسیر پیش فرض سیستم» و برچسب تست سرور متصل به «از داخل تونل PiaConfig» اصلاح
  شد تا با VPN بالادست ادعای نادرست نکنند؛ رفتار تست سرور تغییر نکرده است.
- **تست ها و مستندات:** تست واحد `TestUpstreamTunnelDetection` (Ethernet، `tun0`،
  `PiaConfigTunnel`، چند TUN فعال، آداپتور غیرفعال و ورودی خالی)، بررسی رویداد `PC-1021`، متن
  جدید `PC-3006` و برچسب ها اضافه شدند؛ نتایج تست میدانی در `docs/field-tests/upstream-tunnel.md`،
  قاعده تست میدانی در `docs/TEAM.md`، راهنمای کاربر در `docs/USER-GUIDE-FA.md` و برنامه تست
  ویندوز واقعی در `docs/testing/PLAN-2.3.1.md` ثبت شدند.

### ابزار و تشخیص
- **رفع ارتقای UAC ابزار به روزرسانی:** `Update-PiaConfig.ps1 -Elevate` اکنون `powershell.exe`
  را مستقیما (نه `.cmd`) با `-NoExit -NoProfile -ExecutionPolicy Bypass -File <ps1> -ZipPath <zip>`
  اجرا می کند تا مسیر zip دارای فاصله در UAC بریده نشود؛ پنجره خطا باز می ماند. `Update-PiaConfig.cmd`
  در نبود آرگومان از `PiaConfig-HotUpdate.zip` کنار خودش استفاده می کند. `Stop-TunnelIfNeeded`
  اگر پس از خروج 0 آداپتور/منابع هنوز دیده شوند تا ۱۰ بار هر ۵۰۰ms صبر می کند (رفع رقابت حذف
  ناهم زمان آداپتور). تست CI `test-update-cmd.ps1` سناریوهای zip پیش فرض و mock فراخوانی مستقیم
  `powershell.exe` با `RunAs` را پوشش می دهد. گزارش باگ: `docs/reports/2027-01-01-hot-update-cmd-elevation-bug.md`.
- **CI، artifact و انتشار:** `CI` روی `27b2f3c` (run `53154800107`، #326)، `Desktop build`
  (run `53154800034`، #208) و `Desktop setup build` (run `53154800054`، #179) همه سبز شدند؛
  `Setup.exe` 57,024,143 بایت با SHA-256
  `54542e3acbfe03cc045ad468e9aa2cf37e4568f07f070c3d5e2a203a2775ed1b` و
  `PiaConfig-HotUpdate.zip` 2,364,539 بایت با SHA-256
  `3ebd2534d6dc786bab099abf6b8e4d33c6a77ed4cd9cc2ae8d723473913962dc`؛ Pre-release
  `v2.3.1-beta.1` (release id `506586235`) روی tag با هدف
  `7c36ba3ede8ac70fc77e53bff3b6a91a94852912` از artifactهای Desktop setup build #179 ساخته شد؛
  workflow موقت انتشار (run `53155810517`) پس از موفقیت حذف شد؛ گزارش کامل تست شده/تست نشده در
  `docs/reports/2027-01-01-2.3.1-beta.1.md` است و Releaseهای قبلی تغییر نکردند.

## 2.3.0 — 2027-01-01 (پیش انتشار `v2.3.0-beta.1`)

### قابلیت ها و بهبودها
- **توقف موقت (Snooze / A9):** پرچم `snooze` (پیش فرض خاموش) و چک باکس آن در تنظیمات » اتصال؛
  با روشن بودن و اتصال فعال، دکمه «توقف موقت» در Home انتخابگر 5/30/120 دقیقه را باز می کند،
  اتصال را تمیز قطع می کند و پس از پایان زمان خودکار به همان سرور وصل می شود. وضعیت و شمارش
  معکوس در Home و tooltip/منوی tray با گزینه «ادامه اتصال» نمایش داده می شود؛ ادامه دستی، Power
  یا میانبر Snooze را لغو می کند. state در `automation-state.json` نگه داشته می شود تا پس از
  خروج/ریاستارت/خواب، زمان باقی مانده بازیابی یا اتصال منقضی از سر گرفته شود؛ خطای قطع یا ادامه
  با پیام واضح و بدون رها کردن کاربر بی خبر مدیریت می شود (`PC-4100` تا `PC-4106`).
- **اتصال خودکار هنگام اجرا و بازگردانی اتصال قبلی (A6/HD2):** پرچم `autoConnectOnLaunch`
  (پیش فرض خاموش) و چک باکس تنظیمات؛ پس از بازیابی شروع، اگر تونل از قبل متصل باشد adopt می شود،
  در غیر این صورت اتصال قبلی فعال (state/lease/سرویس) یا آخرین سرور ذخیره شده انتخاب و تا 3 بار
  با تاخیر 5/10/20 ثانیه با همان مسیر عادی اتصال (lease/heartbeat/watchdog بدون تغییر) تلاش می
  شود. لغو کاربر تلاش ها را متوقف می کند؛ نبود ورود/سرور یا شکست نهایی پنجره را باز و پیام واضح
  نشان می دهد تا کاربر بدون VPN و بی خبر نماند؛ خروج یا اقدام دستی تلاش ها را لغو می کند
  (`PC-4130` تا `PC-4136`).
- **بروزرسانی و تست خودکار زمان بندی شده (HD7/`scheduledRefresh`):** پرچم و چک باکس تنظیمات با
  بازه فهرست 6/12/24 ساعت و بازه تست سلامت علاقه مندی ها 1/6/24 ساعت؛ زمان بندی در
  `automation-state.json` ذخیره و در پس زمینه تیک مانیتور اجرا می شود. بروزرسانی فهرست با
  `PiaApi.GetServerListAsync` و تست سلامت فقط روی علاقه مندی ها با `HealthTester` و ذخیره در
  `server-health.json` انجام می شود؛ تونل قطع نمی شود، مسیرهای موقت `/32` آزاد می شوند و
  پنجره در صورت وجود به روز می شود. تست های خودکار و دستی با
  `Global\PiaConfigBackgroundTestMutex` سریال می شوند؛ نبود علاقه مندی/ورود یا شبکه با skip/تلاش
  دوباره امن مدیریت می شود (`PC-4140` تا `PC-4148`).
- **رابط و تنظیمات:** سه قابلیت در تنظیمات » اتصال قابل روشن/خاموش هستند و دیگر با «به زودی» یا
  «نیازمند هسته» غیرفعال نیستند؛ فیلدهای `scheduledListRefreshHours`/`scheduledHealthTestHours`
  در `settings.json` نرمال می شوند؛ دیالوگ انتخاب مدت Snooze با تم و RTL؛ رویدادهای جدید در
  صفحه رویدادها با متن فارسی.
- **تست ها:** `TestAutomationLogic` (تصمیم اتصال شروع، بازگردانی اتصال قبلی، تاخیر تلاش دوباره،
  Snooze و شمارش معکوس، بازه های زمان بندی، منوی/tooltip tray و رویدادها)، `TestAutomationStateStore`
  (round-trip، پاکسازی، فایل خراب)، تست های SettingsStore/SettingsPanel/ViewModel/Window برای
  پرچم ها و کنترل های جدید و تست `BuildDiagnosticLine` Wintun؛ برنامه تست ویندوز واقعی
  `docs/testing/PLAN-2.3.md` (شامل بررسی دستگاه های Wintun قبل/بعد).
- **CI، artifact و انتشار:** `CI` روی `176dead` (run `53139580360`، #322)، `Desktop build`
  (run `53139580330`، #207) و `Desktop setup build` (run `53139580385`، #178) همه سبز شدند؛
  `Setup.exe` 57,019,921 بایت با SHA-256
  `be20404493ba295323a207d1e37f6e99653eda927b2f932cfabdd85a52bcdcd4` و
  `PiaConfig-HotUpdate.zip` 2,364,080 بایت با SHA-256
  `f509680e3f34869bb3916c35ce48cc2fbc81bcc0228a693ca9bae9d84d84b585`؛ Pre-release
  `v2.3.0-beta.1` (release id `506493438`) روی tag با هدف
  `cb427cdc02be971a833a86031948867605dc8e4f` از artifactهای Desktop setup build #178 ساخته شد؛
  workflow موقت انتشار (run `53143936161`) پس از موفقیت حذف شد؛ گزارش کامل تست شده/تست نشده در
  `docs/reports/2027-01-01-2.3.0-beta.1.md` است و Releaseهای قبلی تغییر نکردند.

### ابزار و تشخیص
- **ابزار `Update-PiaConfig.cmd`:** بررسی ادمین با `WindowsPrincipal` (به جای `net session`)،
  ارتقای امن از طریق `Update-PiaConfig.ps1 -Elevate` با quoting مسیرهای دارای فاصله و `'`؛ در لغو
  UAC یا خطای ارتقا پنجره با پیام واضح باز می ماند و خروج 6 برمی گردد. تست CI با
  `desktop/tools/test-update-cmd.ps1` (Windows PowerShell 5.1) اضافه شد؛ خروجی 6 در
  `desktop/setup/README.md` و `docs/ARCHITECTURE.md` ثبت شد. فراخوانی PowerShell با `call` انجام
  می شود تا خروجی و ادامه اجرای cmd درست باشد.
- **برچسب «نسخه قبلی» ابزار به روزرسانی:** همیشه از VersionInfo فایل `PiaConfig.exe` نصب شده
  خوانده می شود (اول ProductVersion سپس FileVersion) و `hot-update-state.json` قدیمی دیگر برچسب
  را تعیین نمی کند؛ state فقط برای commit قبلی استفاده می شود. smoke نصب در CI یک state کهنه
  می نویسد و بررسی می کند برچسب DryRun نسخه فایل نصب شده را نشان می دهد.
- **لاگ تشخیصی دستگاه های Wintun:** `WintunPnpDevice.LogWintunDiagnostics` (کد `PC-4024`) در
  بازرسی شروع و مسیرهای پاکسازی همه دستگاه های `SWD\Wintun` را با نام اتصال، InstanceId و
  `belongs_to_pia_config` ثبت می کند. هیچ شرایط حذف یا دست زدن به دستگاهی تغییر نکرد؛ تست واحد
  `BuildDiagnosticLine` اضافه شد.

## 2.2.0 — 2026-12-31 (پیش انتشار `v2.2.0-beta.1`)

### قابلیت ها و بهبودها
- **تست سرور بیرون از تونل:** در حالت اتصال، تست سلامت و تست سرعت سرورهای دیگر از مسیر مستقیم
  بیرون از تونل انجام می شود؛ برای هر سرور پیش از `add-awg-key` یک مسیر موقت `/32` از gateway
  فیزیکی ساخته می شود. `TemporaryRouteManager` ref-count مسیرهای مشترک را نگه می دارد، هر مسیر
  ساخته شده را در `temporary-routes.json` ثبت می کند، مسیر `/32` از قبل موجود را حذف نمی کند و
  مسیرهای خودش را پس از تست/خطا/لغو و در cleanup شروع/خروج برنامه (پس از کرش یا بستن ناگهانی)
  پاک می کند. در نبود gateway پیام واضح `PC-6011` نمایش داده می شود و تست از داخل تونل انجام
  نمی شود؛ سرور متصل همچنان از داخل تونل تست می شود.
- **رفع `PC-BUG-0023`:** مانیتور tray پیش از تصمیم اتصال مجدد، وضعیت را زیر mutex عملیات تونل
  دوباره بررسی می کند؛ اگر عملیات دیگری (مثل `disconnect` از CLI) در جریان باشد یا بازبینی
  ممکن نشود، به تیک بعد موکول می شود و اگر بعد از عملیات state حذف شده باشد، خاموشی خارجی تشخیص
  داده می شود. بررسی دوباره `_monitorActive` بعد از `TryReclaimLeaseOwnership` نیز رقابت
  `PC-8148` را می بندد. تست بازتولید `TestBug0023MonitorDisconnectRace` و تست های پاکسازی
  مسیر موقت پس از خطا/لغو/کرش اضافه شدند؛ تست ویندوز واقعی در `docs/testing/PLAN-2.2.md` است.
- **نسخه و مستندات:** نسخه به `2.2.0` ارتقا یافت (`PiaConfig.csproj`، `app.manifest`،
  `PiaConfig.iss` و تست ها)؛ موج 2.1 در `docs/TESTING.md`، `docs/BUGS.md` و
  `docs/testing/PROGRESS.md` پذیرفته شد و نکته اندازه گیری tooltip (پیشوند نام UIA) در
  `docs/TESTER.md` ثبت شد؛ `docs/testing/PLAN-2.2.md`، `docs/ARCHITECTURE.md`، `docs/BUGS.md` و
  `docs/PROJECT_CONTEXT.md` به روز شدند.
- **CI، artifact و انتشار:** `CI` روی `00ea708` (run `53031709570`، #313)، `Desktop build`
  (run `53031709495`، #204) و `Desktop setup build` (run `53031709516`، #175) همه سبز شدند؛
  `Setup.exe` 56,986,393 بایت با SHA-256
  `6c1ca9758ecc553e666cee4cd5e62a57b7ef5a2b7ca9d1e41df8d27dc94f08d1` و
  `PiaConfig-HotUpdate.zip` 2,311,851 بایت با SHA-256
  `e03052d97c99fba782fcbaa259aa94e0ac8ae49593f788c429467d5f3c442e7c`؛ Pre-release
  `v2.2.0-beta.1` (release id `506140642`) روی tag با هدف
  `d6853d12761a6bd451d58f0df9a2c028b5af1e73` از artifactهای Desktop setup build #175 ساخته شد؛
  workflow موقت انتشار (run `53091227275`) پس از موفقیت حذف شد؛ گزارش کامل تست شده/تست نشده در
  `docs/reports/2026-12-31-2.2.0-beta.1.md` است و Releaseهای قبلی تغییر نکردند.

## 2.1.2 — 2026-12-31 (پیش انتشار `v2.1.2-beta.1`)

### قابلیت ها و بهبودها
- **ردیف های فهرست سرور:** نوار انتخاب/اتصال سمت راست با ارتفاع ۲۰ و عرض ۳، پس زمینه انتخاب و
  اتصال، نشان «متصل» و رنگ جدید `UiSuccessSoftBrush` در تم روشن/تیره؛ ترتیب triggerها hover،
  انتخاب سرعت، اتصال، انتخاب؛ ارتفاع ردیف ۴۰ و ستون ها و hover و انتخاب سرعت و درخت حفظ شد.
- **کارت سرور انتخاب شده:** حذف پسوند Stream+ از نام کارت و نمایش Stream+ فقط به صورت badge؛
  برگشت به نام اصلی اگر حذف پسوند خالی کند؛ سرورهای غیر Streaming بدون تغییر؛
  `ServerNaming.Describe/BuildNames` دست نخورده.
- **صفحه رویدادها:** فهرست مجازی تک صفحه ای (بدون صفحه بندی ۸ تایی) جدیدترین اول تا سقف ۱۵۰
  رویداد با حفظ اسکرول در به روزرسانی، ساخت مجدد نکردن در داده یکسان و خواندن لاگ دوره ای در
  `Task.Run` با اعمال روی Dispatcher.
- **اتصال سریع و tray:** اولویت «آخرین سرور متصل» (`ResolveLastConnectedTarget`، منبع `last`)
  سپس «سریع ترین سالم» (`fastest`) سپس `none`؛ متن/تولتیپ «اتصال به آخرین سرور» برای last؛
  ارسال `LastServerIp` به عنوان `preferredServerIp` از منوی tray و کلیک اتصال tray فقط وقتی
  `LastServerRegion` با منطقه برابر یا خالی باشد؛ حذف سرور قبلی از اتصال مجدد خودکار و هسته
  اتصال/تونل/watchdog بدون تغییر.
- **اصلاحات رابط (۱):** عنوان `PiaConfig` ۱۵ Bold در کارت ها/پنل و ۱۳٫۵ Bold در Mini Home،
  وسط نوار ۴۶ پیکسلی با خط جداکننده ۱ پیکسلی؛ حذف چیپ ها/فرمان های preset بازی و دانلود؛
  انتخاب استاندارد با Ctrl/Shift click، anchor، Ctrl+A روی فیلتر فعلی، جهت ها،
  Home/End/PageUp/PageDown، Space/Ctrl+Space/Esc و tooltip میانبر گروهی؛ دکمه/فرمان
  «تست فیلترشده» با تایید، تعداد و برچسب؛ متن `ConnectMenuLabel` بدون کاراکترهای جداسازی و
  بررسی نبود isolate در همه آیتم های منوی tray.
- **اصلاحات رابط (۲):** notify نکردن `UpdateCards` و `UpdateEvents` در داده بدون تغییر؛ حذف
  tooltipهای تکراری ردیف سرور، کارت انتخاب شده، tooltip سرعت، ردیف رویداد، خلاصه سلامت، ۸ چک
  باکس تنظیمات، چیپ های اندازه سرعت و انتخابگر علاقه مندی؛ حاشیه شفاف بیرونی برای tooltip،
  ContextMenu، زیرمنو، ComboBox و پاپ آپ انتخاب کشور؛ کارت های ۶ ستونه با ۱۲ جایگاه علاقه مندی
  و ۶ سرور اخیر؛ حذف برش/حاشیه اضافه از `FlagIcon` با حفظ ابعاد و عدم آینه شدن در RTL.
- **نسخه و مستندات:** نسخه به `2.1.2` ارتقا یافت (`PiaConfig.csproj`، `app.manifest`،
  `PiaConfig.iss` و تست ها)؛ `docs/ARCHITECTURE.md`، `docs/BUGS.md`، `docs/PROJECT_CONTEXT.md`،
  `docs/TESTING.md` و `desktop/README.md` به روز شدند؛ گزارش با تصاویر واقعی CI در
  `docs/reports/2026-12-31-2.1.2-beta.1.md` و `docs/reports/2.1.2-screenshots/` ثبت شد.
- **CI و artifact (run `53018324962`، Desktop build #203 و run `53017553284`، Desktop setup
  build #174):** تست واحد ۱۴۶۴ بررسی، شبکه بومی، ۶۲ اسکرین شات Mini Home، smoke tray و smoke
  نصب/حذف سبز؛ `Setup.exe` 56,959,861 بایت با SHA-256
  `6c1093842ce0876ef92baa645beb1133ade9068e500dd547dc28014437f00e23` و
  `PiaConfig-HotUpdate.zip` 2,287,091 بایت با SHA-256
  `90b77d4c1fc995e6d9b282f4c6a4962e34f5339b23ec1222ecb5a88b8eb545ae`؛ تست دستی ویندوز
  واقعی 2.1.2 هنوز اجرا نشده است.
- **انتشار:** Pre-release `v2.1.2-beta.1` (release id `505724920`) روی tag با هدف
  `c15105ba7bb8c9ea73c8381d61d74d51eb520388` (commit مستندات پس از commitهای `f17a621` سبز تست
  و `b1ae34f` مبنای ساخت Setup؛ درخت کد برنامه یکسان) با هر دو فایل `Setup.exe` و
  `PiaConfig-HotUpdate.zip` از artifactهای Desktop setup build #174 ساخته شد؛ workflow موقت
  انتشار (run `53020060707`) پس از موفقیت حذف شد. گزارش کامل تست شده/تست نشده در
  `docs/reports/2026-12-31-2.1.2-beta.1.md` است و Releaseهای قبلی تغییر نکردند.

## 2.1.1 — 2026-12-31 (به روزرسانی کوچک / Hot Update)

### قابلیت ها و بهبودها
- **بسته به روزرسانی کوچک (`PiaConfig-HotUpdate`):** در `desktop-setup-build.yml` از همان پوشه
  publish ساخت `Setup.exe`، فایل `PiaConfig-HotUpdate.zip` ساخته و به عنوان artifact با نگهداری ۷
  روز آپلود می شود. zip شامل `manifest.json` (نسخه، commit، run id/number، زمان ساخت، SHA-256 و
  اندازه `Setup.exe`، فهرست کامل فایل های publish با `path/size/sha256/in_payload`) و `files/`
  با فقط فایل های برنامه است؛ بدون `.pdb` و فایل credential-like. artifact
  `PiaConfig-Setup` و `setup-artifact.json` بدون تغییر ماندند.
- **اسکریپت `Update-PiaConfig.ps1` و `Update-PiaConfig.cmd`:** سازگار با PowerShell 5.1 (UTF-8 با
  BOM)، drag & drop و self-elevate با UAC. اعتبارسنجی manifest و SHA-256 همه فایل های payload،
  بررسی سازگاری ساختار نصب (فایل های غیر payload باید hash یکسان داشته باشند وگرنه exit 3 با
  پیام «Setup.exe همین run را نصب کن»)، قطع امن تونل با `PiaConfig.exe disconnect` و بررسی
  پاکسازی مطابق `StopTunnelAndApp` (وگرنه exit 4 بدون تغییر فایل)، توقف tray app، پشتیبان در
  `%ProgramData%\PiaConfig\hot-update-backup\<version>-<timestamp>\` با نگهداری ۳ نسخه، کپی فقط
  فایل های تغییرکرده با تأیید hash مقصد، برگشت خودکار از پشتیبان در خطای وسط کپی، اجرای مجدد
  عادی `PiaConfig.exe` (برنامه requireAdministrator است)، `-DryRun`، `-Rollback`، `-InstallDir`
  و `-NoRestart`. خروجی فارسی، لاگ انگلیسی در `%ProgramData%\PiaConfig\logs\hot-update.log` و
  exit codeهای 0/2/3/4/5. نام سرویس/آداپتور و تسک ها از کد خوانده شد
  (`PIAConfigTunnel`، `PIAConfigTunnelWatchdog`، `PiaConfigStartup`) و تسک ها تغییر نمی کنند.
- **تست های CI:** در smoke بعد از نصب `Setup.exe` تست منفی manifest با hash متفاوت فایل runtime
  (exit 3 و بدون تغییر فایل)، DryRun، برگشت خودکار در خطای کپی، اعمال واقعی با بررسی همه hashها
  و اجرای برنامه، Rollback، اعمال مجدد، exit 2 برای نسخه به روز و سپس uninstall سالم اجرا می
  شود؛ حجم zip کمتر از ۲٫۵ مگابایت بررسی می شود.
- **نسخه گذاری:** نسخه به `2.1.1` ارتقا یافت (`PiaConfig.csproj`، `app.manifest`،
  `PiaConfig.iss` و تست ها) و قاعده «هر تغییر قابل مشاهده، bump نسخه» در `AGENTS.md` ثبت شد.
- **CI پایدار:** نسخه SDK دات نت در `desktop-setup-build.yml` روی `10.0.405` ثابت شد تا فایل های
  پایه publish بی دلیل عوض نشوند.
- **مستندات:** بخش Hot update در `desktop/setup/README.md`، `docs/ARCHITECTURE.md`،
  `docs/BUGS.md` و `docs/PROJECT_CONTEXT.md` به روز شد؛ گزارش تحویل در
  `docs/reports/2026-12-31-2.1.1-beta.1.md` ثبت شد.
- **CI و artifact (run `52961823106`، Desktop setup build #173):** `Setup.exe` با SHA-256
  `73d2a843c88dca5514f4d48ba476974ebdc77f99ff7c20f6bf48e43fd0283774` و
  `PiaConfig-HotUpdate.zip` با حجم 2,278,990 bytes و SHA-256
  `66579729aed373186126f8900e6ae8f5c4bf8ad2afb637ab10a1691bc3865e8f`؛ تست ویندوز واقعی
  2.1.1 هنوز اجرا نشده است.
- **انتشار:** Pre-release `v2.1.1-beta.1` (release id `505337977`) روی tag با هدف
  `5371e88733711dc1998d0ef72cfb3f65d6d97584` (commit مستندات پس از commit ساخت
  `cdcdf24166c3f6942ecc55a9b5fd53b0b2f81b09`؛ درخت کد برنامه یکسان) با هر دو فایل `Setup.exe`
  و `PiaConfig-HotUpdate.zip` ساخته شد؛ workflow موقت انتشار (run `52964927002`) پس از موفقیت
  حذف شد و Releaseهای قبلی (`v2.0.0` و `v2.1.0-beta.1`) تغییر نکردند.

## 2.1.0 — 2026-12-31 (پیش انتشار `v2.1.0-beta.1`)

### قابلیت ها و بهبودها
- **تمدید خودکار توکن:** پس از نمایش پنجره و سپس هر ساعت، اگر توکن وجود نداشته باشد یا سن آن
  بیش از ۱۸ ساعت باشد، توکن در پس زمینه و بی صدا تمدید می شود. منطق تمدید با دکمه دستی مشترک
  است (`SessionRenewalService`)، با عملیات اتصال/قطع سریال می شود (قفل درون پردازشی + mutex
  عملیات) و در خطای 429 با backoff نمایی (۵، ۱۰، ۲۰، ۴۰ و حداکثر ۶۰ دقیقه) دوباره تلاش می
  کند. در نبود رمز و نشست کلاینت PIA فقط راهنما در صفحه حساب نمایش داده می شود و رمز/توکن در
  لاگ نوشته نمی شود. `PiaApi.GetTokenAsync` وضعیت rate limit را تشخیص می دهد و در
  `PiaStepException.RateLimited` گزارش می کند. تست ها: `TestAutoTokenRenewal`.
- **یادآوری انتخاب خروج (G12/A13):** دیالوگ خروج گزینه «همیشه همین انتخاب را انجام بده» دارد؛
  انتخاب در `settings.json` (`exitChoice`) ذخیره می شود و دفعه های بعد دیالوگ نمایش داده نمی
  شود. در تنظیمات » عمومی دکمه «بازنشانی انتخاب خروج» این انتخاب را پاک می کند. تست ها:
  `TrayLogic` و `SettingsStore` و بررسی وجود دکمه در `TestMiniHomeWindow`.
- **مدت اتصال در tooltip (A11):** tooltip آیکون tray در حالت متصل نام سرور، IP سرور و مدت
  اتصال (`HH:MM:SS`) را نمایش می دهد؛ متن در محدودیت ۶۳ کاراکتری tray با کوتاه کردن نام سرور
  نگه داشته می شود و IP و مدت حذف نمی شوند. تست ها: `TrayLogic.TrayTooltip` در `TestTrayLogic`.
- **تست سلامت علاقه مندی ها (C4):** دکمه «تست پینگ» در کارت علاقه مندی ها فعال شد و همه
  علاقه مندی های قابل یافتن را با همان مسیر تست سلامت پیش فرض (`HealthTester`) تست می کند و
  نتیجه را در `server-health.json` ذخیره می کند؛ با نبود علاقه مندی پیام کوتاه می دهد.
  تست ها: `ServerHealthLogic.SelectFavoriteTargets` در `TestHealthLogic` و بررسی دکمه در
  `TestMiniHomeWindow`.
- **مقایسه چندسرور (B7):** دکمه «مقایسه» در فوتر فهرست سرورها دیالوگ «مقایسه سرورها» را باز می
  کند: حداکثر ۸ سرور تست شده بر اساس تاخیر سالم مرتب می شوند (ناموفق ها آخر)، تاخیر و سرعت
  کنار هم نمایش داده می شود، بهترین سرور مشخص می شود و دکمه «اتصال به بهترین» یا در نبود نتیجه
  سالم «تست پیش فرض» ارائه می شود. منطق خالص در `ServerComparisonLogic` و ظاهر در
  `AppDialog.ShowServerComparison` است. تست ها: `TestServerComparison` و بررسی دکمه در
  `TestMiniHomeWindow`.
- **پیوند واقعی صفحه حساب PIA (F6):** دکمه «باز کردن صفحه حساب PIA» نشانی رسمی
  `https://www.privateinternetaccess.com/account/client-sign-in` را در مرورگر پیش فرض باز می
  کند (فقط https و میزبان `privateinternetaccess.com`)، پیام باز شدن/خطا در صفحه حساب نمایش
  داده می شود و نشان کارت از «در حال تحقیق» به «صفحه رسمی» تغییر کرد. تست ها: بخش حساب
  `TestPanelPages` و بررسی دکمه در `TestSessionRenewal`.

### انتشار و زیرساخت
- نسخه به `2.1.0` ارتقا یافت (`PiaConfig.csproj`، `app.manifest`، `PiaConfig.iss` و تست ها).
- Pre-release `v2.1.0-beta.1` روی کامیت `b3fd5a6` با فایل `Setup.exe` از artifact
  `PiaConfig-Setup` اجرای `Desktop setup build` #167 (run `52948839157`) ساخته شد؛
  SHA-256: `64d197ca94ccbd531d91aee0971777644b0fdd3697927d9c819923999986f0d6`.
- CI روی `b3fd5a6` سبز شد (`CI` #278، `Desktop build` #199، `Desktop setup build` #167 و smoke
  نصب). workflow موقت انتشار ساخته و سپس حذف شد. گزارش تحویل:
  `docs/reports/2026-12-31-2.1.0-beta.1.md`. تست ویندوز واقعی این نسخه هنوز اجرا نشده
  (`docs/testing/PLAN-2.1.md`).

## 2.0.0 — 2026-12-30

### رفع اشکال
- **BUG-001 / PC-BUG-0021:** در `TrayController.EnsureLeaseHeartbeat` وضعیت سرویس تونل پس از
  گرفتن mutex عملیات دوباره بررسی می شود و اگر سرویس تونل وجود نداشته یا در حال اجرا نباشد،
  lease تازه ساخته نمی شود و heartbeat و مانیتور متوقف می شوند؛ در نتیجه قطع هم زمان از پروسه
  دیگر lease یتیم باقی نمی گذارد. تونل سالم با state/lease ناموجود یا خراب هم همچنان adopt می شود
  (lease خراب قرنطینه می شود). (`c4552e8`)
- **IP بعد از قطع اتصال:** با گذار از متصل به قطع، آخرین IP عمومی نمایش داده می شود و کوئری
  تازه بدون تاخیر ۱۵ ثانیه ای و با اولویت اجرا می شود؛ نتیجه تازه جای مقدار قبلی را می گیرد و
  به جای «—» نمایش داده می شود. (`1d14d97`)
- **سرعت باز شدن پنجره:** کارهای شروع پیش از نمایش پنجره (مهاجرت علاقه مندی ها از کش، ساخت فونت
  و پالت منوی tray) به بعد از نمایش پنجره یا اولین باز شدن منو منتقل شدند، بارگذاری محلی تکراری
  در اولین فعال شدن پنجره حذف شد و زمان شروع با خط `PC-8300` و بررسی CI زمان تا پنجره اندازه
  گیری می شود. اندازه گیری CI نشان داد بخش اصلی زمان صرف ساخت اولین پنجره WPF پیش از رویداد
  `SourceInitialized` می شود و کارهای سمت برنامه (کنترلر، ساخت پنجره و رویدادها) حدود ۱ ثانیه است.
  (`c3d2a61`، `b3557f9`)

### زیرساخت و انتشار
- workflowهای `desktop-build` و `desktop-setup-build` روی `main` و `dev/**` با push اجرا می شوند.
- بررسی زمان باز شدن پنجره WPF در smoke تست tray به `desktop-build` اضافه شد.
- انتشار `v2.0.0`: شاخه `main` با fast-forward به وضعیت انتشار رسید، tag `v2.0.0` روی کامیت
  `4d30cf5` (بیلد تست شده 2.0.0، Desktop setup build #160) ساخته شد و شاخه های قدیمی پس از تایید
  ادغام در `main` حذف شدند.

### مستندات
- گزارش فاز ۹ (0.11.2، ۲۰۲۶-۱۲-۳۰) در `docs/TESTING.md` و `docs/BUGS.md` ثبت شد.
- گزارش فاز ۱۰ (2.0.0، ۲۰۲۶-۱۲-۳۱) در `docs/TESTING.md` ثبت شد: همه ۶ مورد PASS (از جمله
  BUG-001 در ۵/۵ چرخه و IP واقعی بعد از قطع)؛ دو مورد باز ثبت شد: کندی شروع حدود ۳٫۸ ثانیه
  (`PC-BUG-0022`) و اتصال مجدد خودکار یک بار پس از `disconnect` از CLI (`PC-BUG-0023`).
- `docs/PROJECT_CONTEXT.md`، `docs/ARCHITECTURE.md` و `DEVELOPMENT_WORKFLOW.md` با نسخه `2.0.0`
  به روز شدند.
- منبع پرچم ها به `https://github.com/catamphetamine/country-flag-icons` (MIT) با متن کامل مجوز
  در `desktop/THIRDPARTY.md` ثبت شد، ورودی قدیمی `flag-icons` حذف شد، متن «درباره» برنامه به
  `country-flag-icons` تغییر کرد و کندی باز شدن پنجره به عنوان باگ باز `PC-BUG-0022` ثبت شد.
