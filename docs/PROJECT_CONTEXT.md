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

- نسخه فعلی: `0.11.2` (منبع: `desktop/src/PiaConfig/PiaConfig.csproj`،
  `desktop/src/PiaConfig/app.manifest` و مقدار پیش فرض `desktop/setup/PiaConfig.iss`).
- نسخه در رابط از `AppPaths.Version` خوانده می شود و در کد UI ثابت نوشته نمی شود.

## شاخه ها و مرجع های محافظت شده

- شاخه کاری: `dev/desktop-app` (آخرین کامیت کد در زمان این سند: `f7ce0b6`).
- `main` روی کامیت `4c85f66` است و برنامه قدیمی Python/PowerShell نسخه 1.1.0 را دارد؛ کد برنامه
  دسکتاپ هنوز به `main` merge نشده است. (طبق `git log` و `git show 4c85f66`.)
- شاخه `stable/v1.0.0` روی `9cf613e` و شاخه `stable/v1.1.0` روی `4c85f66` هستند.
- شاخه های `dev/connect-detection`، `dev/layout-and-setup-fix`، `dev/panel-security`،
  `dev/portable-paths` و `dev/robustness` هم وجود دارند (از `git branch`).
- وجود tagهای `v1.0.0` و `v1.1.0` و GitHub Release آن ها در سند `CHANGELOG.md` شاخه `main`
  آمده است؛ فهرست tag با ابزار این محیط دیده نشد (تأییدنشده از این جهت).
- `main`، همه شاخه های `stable/*` و tagهای موجود محافظت شده اند؛ بدون اجازه مالک به آن ها دست
  نزن، merge نکن، tag یا Release نساز و تاریخچه را بازنویسی نکن.

## وضعیت فعلی (از گزارش ها و کد)

- رابط XAML/MVVM (`MiniHomeWindow`) تنها رابط است؛ پنجره قدیم در نسخه 0.10.0 حذف شد.
- آخرین نسخه تست شده روی تونل واقعی PIA: `0.9.3` (گزارش فاز ۸، ۲۰۲۶-۱۲-۲۸). از 0.9.4 تا
  0.11.2 فقط تست های واحد/رندر/CI/نصب و smoke اجرا شده است (گزارش های 0.10.0 و 0.11.x).
- CI روی `windows-latest` (Windows Server 2025 Datacenter) این ها را اجرا می کند:
  تست های واحد، اتصال شبکه بومی روی آداپتور واقعی، اسکرین شات ها، smoke آیکون tray، ساخت
  `Setup.exe` و نصب/حذف بی صدا، بررسی فایل های حساس و dry-run اسکریپت های تست.
- آخرین وضعیت CI ثبت شده برای 0.11.2 (کامیت `eebcc62`) در
  `desktop/docs/UI-FIX-REPORT-0.11.2.md`: هر چهار بررسی سبز.
- رازهای `PIA_USER` و `PIA_PASS` بعد از آخرین تایید به درخواست کاربر حذف شدند؛ پس workflowهای
  تونل واقعی (`phase0.yml`، `phase1.yml`، `setup-integration.yml`) تا افزودن دوباره آن ها اجرا
  نمی شوند (طبق README و گزارش Phase0).
- فایل `desktop/phase0/PHASE0.2C-DESIGN.md` یک طرح تست/طراحی تاییدنشده و قبلا untracked بود؛ یک
  نسخه از آن در `docs/history/PHASE0.2C-DESIGN.md` ثبت شد.

## محدودیت ها

- فقط ویندوز 10/11 x64؛ برنامه با دسترسی Administrator اجرا می شود.
- kill-switch وجود ندارد و تونل فقط IPv4 است؛ IPv6 با مسیرهای `::/1` و `8000::/1` مسدود می شود
  (تونل IPv6 ندارد). نصب/اجرای هم زمان با VPN دیگر تست نشده و تداخل مسیر/DNS ممکن است.
- `Setup.exe` و `PiaConfig.exe` امضای Authenticode ندارند؛ SmartScreen و هشدار احتمالی آنتی ویروس
  و reputation وجود دارد.
- تست تونل واقعی فقط روی ویندوز و با watchdog ایمنی طبق `AGENTS.md` انجام می شود و الان بدون
  رازهای PIA قابل اجرا نیست. CI ویندوز سرور است، نه ویندوز 10/11 کاربر.
- تست با حساب کاربر استاندارد (غیر Administrator)، دیالوگ تعاملی حذف، منوی tray واقعی و تایید
  چشمی تصاویر در محیط ایجنت انجام نشده است.
- ۲۲ پرچم `FeatureFlags` در `settings.json` پیش فرض `false` هستند؛ قابلیت های «نیازمند هسته» و
  «نیازمند تحقیق» غیرفعال با نشان و tooltip هستند (جزئیات در `desktop/docs/FEATURE-STATUS.md`).
- رابط فقط فارسی و راست به چپ است؛ زبان انگلیسی پیاده نشده است.
- باگ باز: قطع اتصال هنگام دانلود حدود 1GB (علت نامعلوم) و متریک IPv6 آداپتور تونل 1 نمی شود
  (گزارش فاز ۸) — جزئیات در `docs/BUGS.md`.

## کارهای بعدی (ثبت شده در گزارش ها)

- افزودن دوباره رازهای PIA و اجرای دوباره تست تونل واقعی روی نسخه فعلی (0.11.2) و اسکریپت های
  phase4.
- اجرای طرح تست `PHASE0.2C-DESIGN.md` (گروه های A تا F؛ بخشی نیازمند VM و برخی BLOCKED است).
- تایید چشمی رابط در مقیاس 100/125/150 درصد و بررسی دیالوگ ها، منوها و پاپ آپ ها.
- امضای Authenticode برای `Setup.exe` و `PiaConfig.exe` برای رفع دائمی SmartScreen/آنتی ویروس.
- قابلیت های «نیازمند هسته» (مثل kill-switch، DNS دلخواه، اتصال خودکار، Snooze، Bypass و
  split tunneling، تست آپلود، Windows Notification با دکمه) و موارد «نیازمند تحقیق» طبق
  `desktop/docs/FEATURE-STATUS.md` و `desktop/design/PiaConfig-HANDOFF.md`.
- موارد کوچک باقی مانده: بروزرسانی/تست زمان بندی شده (HD7)، تنظیمات سریع Home (HD3)، خط وضعیت
  با پروتکل/IP (HD11)، چرخش علاقه مندی ها (HD12)، یادآوری انتخاب خروج (G12/A13)، مقایسه چندسروره
  (B7)، راهنمای اولین اجرا (U4)، کلید Esc، زبان انگلیسی و چند مورد جزئی دیگر.

## کارهای غیرمجاز (بدون درخواست صریح مالک)

- تغییر کد، تست، installer یا workflow در مرحله مستندسازی/بازرسی.
- merge به `main`، ساخت tag یا GitHub Release، حذف یا بازنویسی tag/Release/شاخه stable، force push.
- commit مستقیم روی `main` یا شاخه های `stable/*`.
- حذف، جابه جایی یا تغییر نام فایل ها، شاخه ها و tagها.
- نوشتن رمز، توکن، کلید خصوصی، `.conf`، `account.json` یا فایل های manifest در گیت، لاگ یا گزارش.
- اجرای تست تونل واقعی بدون watchdog ایمنی مستقل و بدون مجوز، و دست زدن به سرویس/آداپتور
  VPNهای دیگر (فقط سرویس ها و آداپتورهای با پیشوند دقیق `PIAConfig`).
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
| `docs/AUDIT.md` | بازرسی فایل ها و پوشه های اضافه یا مشکوک و ساختار پیشنهادی |
| `docs/history/PHASE0.2C-DESIGN.md` | نسخه ثبت شده طرح طراحی/تست Phase 0.2C |
| `desktop/README.md` | توضیح کامل برنامه، دستورها، طراحی شبکه و تست ها |
| `desktop/GUIDE.md` | راهنمای فارسی کاربر |
| `desktop/THIRDPARTY.md` | باینری ها و دارایی های شخص ثالث با نسخه، هش و مجوز |
| `desktop/setup/README.md` | ساخت `Setup.exe`، نصب، حذف، SmartScreen و تست ها |
| `desktop/testing/README.md` | ابزارهای تست دستی (snapshot شبکه، mutex، watchdog ایمنی) |
| `desktop/testing/phase4/README.md` | تست های تونل واقعی فاز ۴ و تسک ایمنی |
| `desktop/phase0/README.md` | ابزار و نتایج امکان سنجی و تایید بازیابی |
| `desktop/phase0/STATE-SCHEMA.md` | قواعد اعتبارسنجی `state.json` |
| `desktop/phase0/PHASE0.1-DESIGN-FA.md` | طرح مالکیت تونل، lease و watchdog |
| `desktop/phase0/WATCHDOG-DESIGN.md` | طرح اولیه watchdog (جایگزین جزئی شده) |
| `desktop/docs/FEATURE-STATUS.md` | وضعیت واقعی قابلیت ها و پرچم ها تا 0.10.0 |
| `desktop/docs/FINAL-ROADMAP-REPORT.md` | گزارش نهایی 0.10.0 و یافته های آنتی ویروس |
| `desktop/docs/UI-PARITY.md` | جدول برابری رابط قدیم و تازه |
| `desktop/docs/UI-REWRITE-PLAN.md` | برنامه بازنویسی رابط |
| `desktop/docs/DESIGN-GAP.md` | تفاوت های باقی مانده با طراحی v6.1 |
| `desktop/docs/UI-FIX-REPORT.md` و `UI-FIX-REPORT-0.11.1.md` و `UI-FIX-REPORT-0.11.2.md` | گزارش اصلاحات رابط 0.11.x |
| `desktop/docs/UI-FIX-PROGRESS.md` | پیشرفت گروه های اصلاحات 0.11.0 |
| `desktop/docs/REVIEW-0.8.2.md` | بازبینی کد watchdog جداشده و مانیتور 0.8.2 |
| `desktop/docs/HOME-PAGE-DESIGNS.md`، `PROPOSALS.md`، `BYPASS-FEASIBILITY.md`، `USER-GUIDE-FA.md` | طرح ها، پیشنهادها، امکان سنجی و راهنمای ساده |
| `desktop/docs/design1-mockup.html` | ماکاپ استاتیک طرح 1 |
| `desktop/design/PiaConfig-HANDOFF.md` و `FEATURE-IDEAS.md` | سند تحویل طراحی و فهرست ایده ها/وضعیت |
| `desktop/design/PiaConfig-Design-v6_1.html` | مرجع طراحی فعلی (CI از آن اسکرین شات می سازد) |
| `desktop/design/PiaConfig-Design-v6.html` | مرجع طراحی قدیمی تر |
| `desktop/testing/reports/فاز*.md` | گزارش تست های ویندوز واقعی فازهای ۱ تا ۸ |
| `desktop/phase0/results/` و `desktop/phase1/results/` و `desktop/setup/results/` | نتایج خام و گزارش های CI (بخشی تاریخی) |
