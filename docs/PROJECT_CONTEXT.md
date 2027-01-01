# زمینه پروژه PiaConfig

این سند نقطه شروع هر ایجنت تازه است. اول این را بخوان، سپس `AGENTS.md` و
`DEVELOPMENT_WORKFLOW.md` و `docs/ARCHITECTURE.md`.

## هدف

PiaConfig یک برنامه دسکتاپ ویندوز برای اتصال به سرورهای AmneziaWG سرویس Private Internet
Access (PIA) با حساب کاربری خود کاربر است. برنامه غیررسمی و مستقل است و وابسته به PIA نیست.
فناوری: C# و WPF روی .NET 10 LTS، انتشار self-contained برای win-x64، نصب با `Setup.exe`
(Inno Setup). کد در `desktop/src/PiaConfig/` است و همان EXE با کلید `/service` سرویس تونل را
اجرا می کند.

## نسخه

- نسخه فعلی: `2.3.1` (منبع: `desktop/src/PiaConfig/PiaConfig.csproj`،
  `desktop/src/PiaConfig/app.manifest` و مقدار پیش فرض `desktop/setup/PiaConfig.iss`)؛ پیش انتشار
  `v2.3.1-beta.1` (release id `506586235`، منتشرشده در `2027-01-01T15:03:33Z`) و پیش انتشار
  قبلی `v2.3.0-beta.1` (release id `506493438`) منتشر شده اند؛ نسخه پایدار منتشر شده `2.0.0` است.
- نسخه در رابط از `AppPaths.Version` خوانده می شود و در کد UI ثابت نوشته نمی شود.

## شاخه ها و مرجع های محافظت شده

- شاخه کاری: `dev/desktop-app`.
- `main` با fast-forward به وضعیت انتشار 2.0.0 (کامیت `1e4de32`) رسیده و برنامه دسکتاپ نسخه
  2.0.0 را دارد (برنامه قدیمی Python/PowerShell در تاریخچه قبلی `main` است).
- tag `v2.0.0` روی کامیت `4d30cf5` (همان بیلد تست شده 2.0.0، Desktop setup build #160) ساخته شده
  است؛ tagهای قدیمی `v1.0.0` و `v1.1.0` مربوط به برنامه قدیمی هستند و دست نخورده اند.
- شاخه های قدیمی `dev/connect-detection`، `dev/layout-and-setup-fix`، `dev/panel-security`،
  `dev/portable-paths`، `dev/robustness`، `stable/v1.0.0`، `stable/v1.1.0` و `backup/pre-cleanup`
  پس از تایید قرار داشتن نوکشان در `main` حذف شدند. `main`، `dev/desktop-app` و همه tagها باقی
  مانده اند.
- `main`، `dev/desktop-app` و tagها محافظت شده اند؛ بدون اجازه مالک به آن ها دست نزن، merge نکن،
  tag یا Release نساز و تاریخچه را بازنویسی نکن.

## وضعیت فعلی (از گزارش ها و کد)

- رابط XAML/MVVM (`MiniHomeWindow`) تنها رابط است؛ پنجره قدیم در نسخه 0.10.0 حذف شد.
- آخرین نسخه تست شده روی تونل واقعی PIA: `2.2.0` (گزارش فاز ۱۲، ۲۰۲۷-۰۱-۰۱؛ `desktop/testing/reports/فاز12-2027-01-01.md`، موج 2.2 قبول شد؛ `PC-BUG-0023` تایید شد و چند زیرمورد تست نشده باز است). نسخه `2.0.0` در فاز ۱۰ همه ۶ مورد PASS
  شد (از جمله BUG-001 در ۵/۵ چرخه، test1 با `tr`، توقف سرویس و اتصال مجدد خودکار، حذف و بازسازی
  lease، ارتقا/حذف در حالت متصل و IP واقعی بعد از قطع). نسخه `0.11.2` هم در فاز ۹ PASS شده بود.
- CI فعلی روی `windows-latest` این ها را اجرا می کند:
  `ci.yml` (بررسی syntax پایتون/PowerShell، dry-run فاز ۴، smoke ایمنی، فایل های لازم و فایل های
  حساس)، `desktop-build.yml` (build، تست واحد، شبکه بومی، اسکرین شات ها، اندازه گیری زمان باز شدن
  پنجره و smoke tray)، `desktop-setup-build.yml` (ساخت `Setup.exe`، اسکن Defender و smoke
  نصب/حذف) و `phase0-verify.yml` (تایید بازیابی بدون رمز از `desktop/build/`). `desktop-build` و
  `desktop-setup-build` روی `main` و `dev/**` اجرا می شوند. `make-icon.yml` هم برای تولید آیکون
  باقی است.
- workflowهای نیازمند رازهای `PIA_USER`/`PIA_PASS` (`phase0.yml`، `phase1.yml`،
  `setup-integration.yml`) و ابزارهای فقط آن ها حذف شدند؛ تست تونل واقعی اکنون اجرای دستی روی
  ویندوز با watchdog ایمنی است.
- ساختار پوشه ها تمیز شد: ابزارهای ساخت/تایید در `desktop/build/`، گزارش ها و طرح های قدیمی در
  `docs/history/` و گزارش های تست ویندوز واقعی در `desktop/testing/reports/` هستند.
- پرچم های فعلی `desktop/src/PiaConfig/Flags/` (119 کشور + `neutral.png`) از منبع
  `https://github.com/catamphetamine/country-flag-icons` با مجوز MIT هستند؛ منبع، مجوز و متن کامل
  مجوز در `desktop/THIRDPARTY.md` ثبت شده است. تست ابعاد پرچم ها با 320x213 هماهنگ است. ابزار
  `make-flags` و workflow تولید پرچم حذف شده اند تا پرچم ها بازنویسی نشوند.
- طرح `PHASE0.2C-DESIGN.md` در `docs/history/PHASE0.2C-DESIGN.md` نگهداری می شود.
- تغییرات `2.0.0`: رفع BUG-001 (`PC-BUG-0021`، جلوگیری از lease یتیم در قطع هم زمان)، نمایش IP
  عمومی فعلی با کوئری تازه بعد از قطع اتصال، اندازه گیری و کاهش کارهای شروع پیش از نمایش پنجره
  (`PC-8300`) و اجرای workflowهای دسکتاپ روی `main` و `dev/**`؛ گزارش فاز ۹ و فاز ۱۰ هم در
  `docs/TESTING.md` و `docs/BUGS.md` ثبت شد و تست تونل واقعی 2.0.0 در فاز ۱۰ PASS شد.
- تغییرات `2.1.0` (موج 2.1 در شاخه `dev/desktop-app`): تمدید خودکار و بی صدای توکن با آستانه
  ۱۸ ساعت و backoff 429، یادآوری انتخاب خروج، مدت اتصال در tooltip، تست سلامت علاقه مندی ها،
  مقایسه چندسرور و لینک واقعی صفحه حساب PIA؛ جزئیات در `docs/CHANGELOG.md` و برنامه تست در
  `docs/testing/PLAN-2.1.md`. تست ویندوز واقعی این نسخه هنوز اجرا نشده است.
- تغییرات `2.1.1`: بسته و اسکریپت به روزرسانی کوچک (Hot Update) در `desktop/tools/` و artifact
  `PiaConfig-HotUpdate` در `desktop-setup-build.yml` (manifest با hash همه فایل های publish،
  بررسی سازگاری ساختار، قطع امن تونل، پشتیبان و برگشت خودکار، DryRun و Rollback، خروجی ها و
  تست های smoke/منفی/DryRun)، ثابت کردن SDK دات نت CI روی `10.0.405`، قاعده bump نسخه در
  `AGENTS.md` و Pre-release `v2.1.1-beta.1` (release id `505337977`) با هر دو فایل `Setup.exe`
  و `PiaConfig-HotUpdate.zip` (tag روی `5371e88` با همان درخت کد commit ساخت `cdcdf24`)؛ جزئیات
  در `docs/CHANGELOG.md` و `docs/reports/2026-12-31-2.1.1-beta.1.md` ثبت شده است.
- تغییرات `2.1.2` (اصلاحات رابط، بدون تغییر هسته اتصال/تونل/watchdog): نشانگر انتخاب/اتصال و
  نشان «متصل» در ردیف سرور، حذف پسوند Stream+ از نام کارت سرور، فهرست مجازی تک صفحه ای
  رویدادها تا ۱۵۰ رویداد با حفظ اسکرول و به روزرسانی بدون بازسازی، اولویت آخرین سرور در اتصال
  سریع و ارسال IP آخرین سرور در tray، انتخاب چندتایی/کیبورد استاندارد فهرست سرورها و دکمه
  «تست فیلترشده»، حذف چیپ های preset بازی/دانلود، حذف tooltipهای تکراری، گوشه های شفاف پاپ آپ
  ها، کارت های ۶ ستونه با ۱۲ جایگاه علاقه مندی و ۶ سرور اخیر، و حذف حاشیه/برش اضافه پرچم ها؛
  CI روی `f17a621` (Desktop build #203، ۱۴۶۴ تست، ۶۲ اسکرین شات، شبکه بومی و smoke tray) و
  Desktop setup build #174 روی `b1ae34f` سبز شد؛ Pre-release `v2.1.2-beta.1` (release id
  `505724920`، tag روی `c15105b`) با `Setup.exe` (SHA-256
  `6c1093842ce0876ef92baa645beb1133ade9068e500dd547dc28014437f00e23`) و
  `PiaConfig-HotUpdate.zip` (SHA-256
  `90b77d4c1fc995e6d9b282f4c6a4962e34f5339b23ec1222ecb5a88b8eb545ae`) منتشر شد؛ گزارش با
  تصاویر در `docs/reports/2026-12-31-2.1.2-beta.1.md` و `docs/reports/2.1.2-screenshots/` و
  جزئیات تغییرات در `docs/CHANGELOG.md` ثبت شده است. تست دستی ویندوز واقعی 2.1.2 هنوز اجرا
  نشده است.
- تغییرات `2.2.0` (موج 2.2 در `dev/desktop-app`): تست سلامت و سرعت سرورهای دیگر در حالت اتصال
  از مسیر مستقیم بیرون از تونل با مسیر موقت `/32` از gateway فیزیکی (ref-count، ثبت در
  `temporary-routes.json`، عدم حذف مسیر از قبل موجود، پاکسازی پس از خطا/لغو/کرش و شروع/خروج
  برنامه، پیام `PC-6011` در نبود gateway) و تست سرور متصل از داخل تونل؛ رفع `PC-BUG-0023` با
  بازبینی وضعیت تحت mutex عملیات قبل از اتصال مجدد و بررسی مجدد `_monitorActive` بعد از
  `PC-8148`؛ برنامه تست ویندوز واقعی `docs/testing/PLAN-2.2.md`. CI روی `00ea708` (CI #313،
  Desktop build #204، Desktop setup build #175) سبز شد؛ `Setup.exe` (SHA-256
  `6c1ca9758ecc553e666cee4cd5e62a57b7ef5a2b7ca9d1e41df8d27dc94f08d1`) و
  `PiaConfig-HotUpdate.zip` (SHA-256
  `e03052d97c99fba782fcbaa259aa94e0ac8ae49593f788c429467d5f3c442e7c`) ساخته و Pre-release
  `v2.2.0-beta.1` (release id `506140642`، tag روی `d6853d1`) منتشر شد؛ گزارش با جزئیات در
  `docs/reports/2026-12-31-2.2.0-beta.1.md` ثبت شده است؛ تست ویندوز واقعی این نسخه در فاز ۱۲
  (۲۰۲۷-۰۱-۰۱، `desktop/testing/reports/فاز12-2027-01-01.md`) انجام و موج 2.2 **قبول شد**؛
  `PC-BUG-0023` روی ویندوز واقعی تایید شد. موارد تست نشده همچنان باز است: تست سرعت سرور متصل/دیگر
  و تست سرور متصل از داخل تونل با UIA (NOT VERIFIED)، نبود gateway روی ویندوز واقعی (NOT RUN) و
  منوی tray واقعی/429 واقعی.

- تغییرات `2.3.0` (موج 2.3 در `dev/desktop-app`): توقف موقت Snooze با مدت ۵/۳۰/۱۲۰ دقیقه و
  وضعیت/شمارش معکوس در Home و tray و بازیابی پس از خروج/ریاستارت/خواب؛ اتصال خودکار هنگام اجرا
  و بازگردانی اتصال قبلی با ۳ تلاش ۵/۱۰/۲۰ ثانیه و پیام واضح در نبود ورود/سرور یا شکست؛
  بروزرسانی و تست خودکار زمان بندی شده فهرست/علاقه مندی ها با mutex تست پس زمینه؛ پرچم های
  `snooze`/`autoConnectOnLaunch`/`scheduledRefresh` پیش فرض خاموش و قابل روشن/خاموش در تنظیمات؛
  ابزار `Update-PiaConfig.cmd` با ارتقای امن/پیام لغو UAC/خروج 6 و برچسب نسخه قبلی از فایل نصب
  شده و لاگ تشخیصی Wintun `PC-4024`؛ برنامه تست `docs/testing/PLAN-2.3.md`. CI روی `176dead`
  (CI #322، Desktop build #207، Desktop setup build #178) سبز شد؛ `Setup.exe` (SHA-256
  `be20404493ba295323a207d1e37f6e99653eda927b2f932cfabdd85a52bcdcd4`) و
  `PiaConfig-HotUpdate.zip` (SHA-256
  `f509680e3f34869bb3916c35ce48cc2fbc81bcc0228a693ca9bae9d84d84b585`) ساخته و Pre-release
  `v2.3.0-beta.1` (release id `506493438`، tag روی `cb427cd`) منتشر شد؛ تست ویندوز واقعی این
  نسخه هنوز اجرا نشده است.

- تغییرات `2.3.1` (در `dev/desktop-app`): تشخیص آداپتور VPN بالادست روی مسیر پیش فرض
  (`NetworkOps.ActiveUpstreamTunnel`) و ثبت رویداد `PC-1021` با نام آداپتور برای نمایش در صفحه
  رویدادها؛ متن راهنمای `PC-3006` برای VPN بالادست TUN؛ اصلاح برچسب های تست سرور به «از مسیر
  پیش فرض سیستم» و «از داخل تونل PiaConfig»؛ رفع ارتقای UAC ابزار به روزرسانی (اجرای مستقیم
  `powershell.exe` با `-NoExit -File` به جای ارتقای `.cmd`)، صبر کوتاه برای حذف آداپتور پس از
  `disconnect` و zip پیش فرض کنار cmd؛ هسته اتصال/مسیرها/DNS/تنظیمات بدون تغییر؛ مستندات تست
  میدانی در `docs/field-tests/upstream-tunnel.md` و برنامه تست `docs/testing/PLAN-2.3.1.md`. CI
  روی `27b2f3c` (CI #326، Desktop build #208، Desktop setup build #179) سبز شد؛ `Setup.exe`
  (SHA-256 `54542e3acbfe03cc045ad468e9aa2cf37e4568f07f070c3d5e2a203a2775ed1b`) و
  `PiaConfig-HotUpdate.zip` (SHA-256
  `3ebd2534d6dc786bab099abf6b8e4d33c6a77ed4cd9cc2ae8d723473913962dc`) ساخته و Pre-release
  `v2.3.1-beta.1` (release id `506586235`، tag روی `7c36ba3`) منتشر شد؛ تست ویندوز واقعی این
  نسخه هنوز اجرا نشده است.

## محدودیت ها

- فقط ویندوز 10/11 x64؛ برنامه با دسترسی Administrator اجرا می شود.
- kill-switch وجود ندارد و تونل فقط IPv4 است؛ IPv6 با مسیرهای `::/1` و `8000::/1` مسدود می شود
  (تونل IPv6 ندارد). نصب/اجرای هم زمان با VPN دیگر تست نشده و تداخل مسیر/DNS ممکن است.
- `Setup.exe` و `PiaConfig.exe` امضای Authenticode ندارند؛ SmartScreen و هشدار احتمالی آنتی ویروس
  و reputation وجود دارد.
- تست تونل واقعی فقط روی ویندوز و با watchdog ایمنی طبق `AGENTS.md` انجام می شود و چون workflowهای
  آن حذف شده اند، اجرای آن دستی است. CI ویندوز سرور است، نه ویندوز 10/11 کاربر.
- تست با حساب کاربر استاندارد (غیر Administrator)، دیالوگ تعاملی حذف، منوی tray واقعی و تایید
  چشمی تصاویر در محیط ایجنت انجام نشده است.
- ۲۲ پرچم `FeatureFlags` در `settings.json` پیش فرض `false` هستند؛ قابلیت های «نیازمند هسته» و
  «نیازمند تحقیق» غیرفعال با نشان و tooltip هستند (جزئیات در `docs/history/desktop-docs/FEATURE-STATUS.md`).
- رابط فقط فارسی و راست به چپ است؛ زبان انگلیسی پیاده نشده است.
- **محدودیت شناخته‌شده (باگ نیست):** گاهی سرورهای PIA از مسیر عادی پاسخ نمی‌دهند و اتصال مستقیم
  با `PC-3006` و `rx_bytes=0` (در حالی که `tx_bytes` حدود ۲KB و `add-awg-key` موفق است) متوقف
  می‌شود. در تست میدانی، کلاینت رسمی PIA هم با OpenVPN (UDP/TCP 443)، WireGuard و Shadowsocks
  وصل نشد؛ روش جواب‌دهنده این بود که اول یک VPN بالادست در حالت TUN با ترنسپورت TCP-محور وصل
  شود و بعد PiaConfig؛ خروجی نهایی IP سرور PIA است. قطع VPN بالادست اتصال را قطع می‌کند، سرعت
  به هر دو لایه محدود می‌شود (~۱٫۶Mbps در تست)، VPN بالادست باید قبل از Connect وصل باشد و
  حالت proxy-only یا UDP-محور کار نکرد. جزئیات: `docs/field-tests/upstream-tunnel.md`.
- باگ باز: قطع اتصال هنگام دانلود حدود 1GB (علت نامعلوم)، متریک IPv6 آداپتور تونل 1 نمی شود
  (گزارش فاز ۸)، کندی باز شدن پنجره در اجرای سرد (~۳٫۸ ثانیه در 2.0.0 در برابر ~۰٫۹ ثانیه 0.9.3؛
  `PC-BUG-0022`)؛ `PC-BUG-0023` در 2.2.0 اصلاح و در فاز ۱۲ روی ویندوز واقعی تایید شد — جزئیات در
  `docs/BUGS.md`.

## کارهای بعدی (ثبت شده در گزارش ها)

- رفع و تست دوباره باگ باز فاز ۱۰ (`PC-BUG-0022` کندی شروع) و اجرای اسکریپت های phase4/تست
  تونل واقعی (فاز ۱۰ روی 2.0.0 و فاز ۱۲ روی 2.2.0 انجام شد).
- اجرای طرح تست `docs/history/PHASE0.2C-DESIGN.md` (گروه های A تا F؛ بخشی نیازمند VM و برخی
  BLOCKED است).
- تایید چشمی رابط در مقیاس 100/125/150 درصد و بررسی دیالوگ ها، منوها و پاپ آپ ها.
- امضای Authenticode برای `Setup.exe` و `PiaConfig.exe` برای رفع دائمی SmartScreen/آنتی ویروس.
- قابلیت های «نیازمند هسته» (مثل kill-switch، DNS دلخواه، Bypass و split tunneling، تست آپلود،
  Windows Notification با دکمه) و موارد «نیازمند تحقیق» طبق
  `docs/history/desktop-docs/FEATURE-STATUS.md` و `desktop/design/PiaConfig-HANDOFF.md`.
- موارد کوچک باقی مانده: تنظیمات سریع Home (HD3)، خط وضعیت
  با پروتکل/IP (HD11)، چرخش علاقه مندی ها (HD12)، یادآوری انتخاب خروج (G12/A13)، مقایسه چندسروره
  (B7)، راهنمای اولین اجرا (U4)، کلید Esc، زبان انگلیسی و چند مورد جزئی دیگر.
- منبع/مجوز پرچم های فعلی در `desktop/THIRDPARTY.md` ثبت شده است (`country-flag-icons`، MIT).

## کارهای غیرمجاز (بدون درخواست صریح مالک)

- تغییر کد، پرچم ها، installer یا workflow بدون درخواست.
- merge به `main`، ساخت tag یا GitHub Release، حذف یا بازنویسی tag/Release/شاخه stable، force push.
- commit مستقیم روی `main` یا شاخه های `stable/*`.
- حذف، جابه جایی یا تغییر نام فایل ها، شاخه ها و tagها بدون درخواست.
- نوشتن رمز، توکن، کلید خصوصی، `.conf`، `account.json` یا فایل های manifest در گیت، لاگ یا گزارش.
- اجرای تست تونل واقعی بدون watchdog ایمنی مستقل، و دست زدن به سرویس/آداپتور VPNهای دیگر
  (فقط سرویس ها و آداپتورهای با پیشوند دقیق `PIAConfig`).
- تغییر هسته اتصال، watchdog و پاک سازی مگر این که درخواست صریح باشد.
- افزودن وابستگی، پکیج، فریمورک یا ابزار ساخت جدید بدون نیاز و بدون ثبت در `desktop/THIRDPARTY.md`.
- نقض قواعد رابط (RTL کامل، عدم آینه شدن آیکون/پرچم/نمودار، بدون `MessageBox` سیستمی، فونت
  Vazirmatn، متن فارسی بدون نیم فاصله/اعراب/حروف عربی).

## فهرست سندها

| سند | محتوا |
|---|---|
| `AGENTS.md` | قواعد کار ایجنت ها، شاخه ها، امنیت، تست ایمنی، سبک UI |
| `DEVELOPMENT_WORKFLOW.md` | روند توسعه، نقطه بازیابی، pre-release و انتشار پایدار |
| `README.md` | معرفی، امکانات، نصب، ساختار مخزن (برنامه دسکتاپ) |
| `docs/PROJECT_CONTEXT.md` | همین سند: زمینه برای ایجنت تازه |
| `docs/ARCHITECTURE.md` | جریان اتصال/قطع/مانیتور/watchdog/پاک سازی/نصب و جدول فایل ها |
| `docs/BUGS.md` | فهرست باگ ها با شناسه، علت، اصلاح و وضعیت |
| `docs/TESTING.md` | چک لیست تست دستی و سابقه تست های CI/ایجنت/کاربر/ادعای کد |
| `docs/CHANGELOG.md` | تاریخچه تغییرات برنامه دسکتاپ (از `2.0.0`) |
| `docs/AUDIT.md` | بازرسی فایل ها و پوشه ها و ساختار فعلی |
| `docs/TEAM.md` | نقش ها، مرزها و قواعد همکاری تیم |
| `docs/TESTER.md` | قواعد تست ویندوز واقعی و چک لیست رگرسیون ثابت |
| `docs/PROMPTS.md` | سه پرامپت آماده برای شروع کار |
| `docs/ROADMAP.md` | نقشه راه موج های 2.1 تا 2.5 و موارد بعدا |
| `docs/reports/` | گزارش های تحویل و تست با کامیت، CI، build و SHA-256 |
| `docs/testing/` | برنامه تست هر موج (`PLAN-2.1.md`، `PLAN-2.2.md`، `PLAN-2.3.md`، `PLAN-2.3.1.md`) و پیشرفت تست (`PROGRESS.md`) |
| `docs/field-tests/` | خلاصه‌های فنی خنثی تست‌های میدانی (از جمله `upstream-tunnel.md`) |
| `docs/USER-GUIDE-FA.md` | راهنمای ساده فارسی برای کاربران |
| `docs/BYPASS-FEASIBILITY.md` | گزارش امکان سنجی Bypass |
| `docs/history/` | طرح ها، گزارش ها و اسناد قدیمی (شامل `PHASE0.2C-DESIGN.md`، `desktop-docs/`، `phase0/`، `setup/`) |
| `desktop/README.md` | توضیح کامل برنامه، دستورها، طراحی شبکه و تست ها |
| `desktop/GUIDE.md` | راهنمای فارسی کاربر |
| `desktop/THIRDPARTY.md` | باینری ها و دارایی های شخص ثالث با نسخه، هش و مجوز |
| `desktop/setup/README.md` | ساخت `Setup.exe`، نصب، حذف، SmartScreen و تست ها |
| `desktop/build/` | `prepare_binaries.ps1`، `ca.rsa.4096.crt`، `verify-phase0.ps1`، `compose_recovery_report.py`، `watchdog.ps1`، `verify-trigger.txt` و `results/` |
| `desktop/testing/README.md` | ابزارهای تست دستی (snapshot شبکه، mutex، watchdog ایمنی) |
| `desktop/testing/phase4/README.md` | تست های تونل واقعی فاز ۴ و تسک ایمنی |
| `desktop/testing/reports/فاز*.md` | گزارش تست های ویندوز واقعی فازهای ۱ تا ۱۰ |
| `desktop/design/PiaConfig-HANDOFF.md` و `FEATURE-IDEAS.md` | سند تحویل طراحی و فهرست ایده ها/وضعیت |
| `desktop/design/PiaConfig-Design-v6_1.html` | مرجع طراحی فعلی (CI از آن اسکرین شات می سازد) |
| `docs/history/desktop-docs/` | گزارش ها و طرح های قدیمی رابط (FEATURE-STATUS، FINAL-ROADMAP-REPORT، UI-PARITY، UI-REWRITE-PLAN، DESIGN-GAP، UI-FIX-*، REVIEW-0.8.2، HOME-PAGE-DESIGNS، PROPOSALS) |
| `docs/history/phase0/` | اسناد قدیمی Phase 0 (README، STATE-SCHEMA، PHASE0.1-DESIGN-FA، WATCHDOG-DESIGN، PHASE0-REPORT و results) |
| `docs/history/setup/` | گزارش های قدیمی نصب 0.3.0 و 0.7.0 |
