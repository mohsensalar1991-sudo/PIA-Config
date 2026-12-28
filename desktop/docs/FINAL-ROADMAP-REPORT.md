# گزارش نهایی نقشه راه PiaConfig 0.10.0

شاخه `dev/desktop-app`؛ بدون merge به `main`، بدون tag و release؛ `main` دست نخورده است. هسته
اتصال، watchdog و پاک سازی تغییر نکرد و فقط باگ های تاییدشده رابط/پردازش پس زمینه رفع شدند. تست
واقعی تونل اجرا نشد. نسخه نهایی 0.10.0 است.

## ۱. کامیت هر فاز و نتیجه CI

| فاز | کامیت ها | نتیجه CI |
|---|---|---|
| ۱. آنتی ویروس | `adafd52`، `9fa9fda`، `f097b57` (پیش از این دور) و `2d7997a` (جایگزینی PowerShell و schtasks با API بومی) | Desktop setup build (build و smoke) و check سبز. Desktop build برای `2d7997a` اجرا نشد چون فقط فایل های setup تغییر کرد؛ آخرین اجرای Desktop build پیش از آن سبز بود. |
| ۲. حذف رابط قدیم | `43889a7` (حذف MainWindow و پرچم newUi) و رفع خطاهای تست `4074ea1` و `aed2433` | `43889a7` در تست واحد خطای pack URI خورد؛ با دو کامیت رفع شد و `aed2433` سبز شد (Desktop build و check). |
| ۳. کیفیت بصری | `f7ef076` (اندازه گیری 600 سرور قبل)، `18f6d6d` (تغییرات بصری، اسکرین شات دو تم و طراحی، DESIGN-GAP)، `d293850` (رفع XAML) | `18f6d6d` با خطای XAML (`TextTrimming` روی ContentPresenter) شکست خورد؛ با `d293850` هر ۴ بررسی CI سبز شد: Desktop build، Desktop setup build، smoke و check. مرحله «Render design reference screenshots» و آپلود artifact `MiniHomeScreenshots` (28 تصویر WPF و 28 تصویر طراحی در دو تم) سبز بود. |
| ۴. کارهای باقی مانده، باگ ها و نسخه 0.10.0 | `61195df` و رفع تست `45f872e` | `61195df` یک تست جدید را شکست داد؛ با `45f872e` Desktop build و check سبز شد (تست ها، اسکرین شات ها، native network integration و tray smoke). |
| بسته بندی نهایی | `2a6d37e` (توجه سند نصب به گزارش نهایی) | Desktop setup build شماره 104 (run id `52311746018`) و check سبز؛ build و smoke هر دو موفق؛ خروجی `Setup.exe` با SHA-256 زیر. Desktop build برای `45f872e` (آخرین تغییر کد برنامه) سبز بود. |

## ۲. کارهای انجام شده و انجام نشده

انجام شده در این دوره:

- **آنتی ویروس:** حذف `-ExecutionPolicy Bypass` از نصب کننده و `Ps.cs`؛ حذف کامل PowerShell و
  `schtasks.exe` از `Setup.exe` و جایگزینی با Task Scheduler COM، خواندن رجیستری با APIهای
  Inno و `pnputil /remove-device` فقط برای دستگاه Wintun دقیق `PIAConfigTunnel`؛ تکمیل
  `AppCopyright` و اطلاعات نسخه. `taskkill`، `sc` و `pnputil` که کار لازم انجام می دهند باقی
  ماندند.
- **حذف رابط قدیم:** جدول برابری کامل در `desktop/docs/UI-PARITY.md`؛ حذف `MainWindow.cs`
  (3221 خط)، دکمه های «رابط تازه (آزمایشی)» و «رابط قبلی»، پرچم `featureFlags.newUi`، مسیرهای
  تم قدیم در `UiTheme`/`AppDialog`/`AppToast` و `SwitchToNewUi`/`OpenClassicPanel`؛
  `MiniHomeWindow` تنها پنجره است. کلیدهای قبلی `settings.json` و رمز/توکن DPAPI حفظ شدند و
  تست های سازگاری سبزند.
- **کیفیت بصری:** پالت و متغیرهای طراحی v6.1، پس زمینه گرادیانی تم تیره (`UiBgGradientBrush`)،
  سایه و گوشه گرد برای دیالوگ، Toast، Tooltip، ContextMenu و ComboBox (بدون سایه روی ردیف ها)،
  هاله دکمه Power، حلقه چرخان 270 درجه با دوره 1 ثانیه، انیمیشن 150 میلی ثانیه ای فلش کارت ها و
  محو باز شدن کارت/پنل و ورود Toast، استایل کامل ComboBox/منو/Tooltip/ScrollBar/CheckBox/
  ProgressBar و دیالوگ، آیکون های خطی ستاره/فلش/منو، نشانگر انتخاب/اتصال 3 پیکسلی، فاصله ها و
  شعاع ها و قلم ها. `desktop/docs/DESIGN-GAP.md` همه تفاوت های باقی مانده را ثبت کرده است.
- **سرعت:** تست `RunServerListPerformanceBenchmark` با 600 سرور در CI: باز شدن فهرست از 60 به
  67 میلی ثانیه، 40 پرش اسکرول از میانگین 14.63 به 21.29 میلی ثانیه، ردیف های ساخته شده در هر
  دو حالت 11 (مجازی سازی با Recycling حفظ شد، بدون سایه روی ردیف ها).
- **کارهای باقی مانده بدون هسته که تکمیل شد:** اعلان روشن/خاموش و صدای اعلان در `AppToast`،
  بستن پنجره به tray، شروع فقط در tray، انتخاب رفتار کلیک tray (باز کردن پنجره یا اتصال/قطع)،
  میانبرهای Ctrl+F و F5، منوی راست کلیک ردیف سرور (کپی IP، کپی نام، اتصال، علاقه مندی). همه در
  تنظیمات » عمومی رابط دارند و settings جدید با پیش فرض امن در تست ها پوشش داده شدند.
- **بازبینی باگ های از 0.9.4:**
  - کار روی UI thread: `RefreshView` هر ثانیه `settings.json` و فایل اعتبارنامه را از دیسک
    می خواند؛ حالا کش 5 ثانیه ای دارد (`MainLogic.ShouldReloadLocalFiles` و تست دارد) و
    بروزرسانی IP/ترافیک هم از کش استفاده می کند. `TrayController` هر 4 ثانیه
    `GetQuickStatus` را روی UI thread می خواند؛ حالا `RefreshStatusAsync` در Task.Run انجام و
    نتیجه با Dispatcher اعمال می شود.
  - لغو تست ها هنگام بستن: بستن پنجره `CancellationTokenSource` تست سلامت و سرعت را لغو می کرد
    که نمی شد؛ حالا `CancelActiveTests` در Closing/Closed اجرا می شود و تست دارد.
  - تایمر ها و حافظه: تایمرهای پنجره هنگام مخفی شدن در tray متوقف و هنگام نمایش دوباره روشن
    می شوند (تست دارد)؛ بستن پنجره hook کلید میانبر، رویدادها و تایمرها را آزاد می کند.
  - کلید میانبر سراسری: `RegisterHotKey` بدون `MOD_NOREPEAT` بود و نگه داشتن کلید اتصال را پشت
    سر هم قطع/وصل می کرد؛ ثابت `ModNoRepeat` و `EffectiveModifiers` اضافه و تست شد؛ ذخیره شدن
    تنظیم پس از تغییر (کامیت قبلی) حفظ شد.
  - شروع با ویندوز (Administrator): XML تسک، RunLevel HighestAvailable، InteractiveToken و
    اعتبارسنجی تست دارند؛ باگ تسک قدیمی وقتی تنظیم خاموش است رفع شد (`TrayApp` تسک نصب شده را
    حذف می کند)؛ ثبت واقعی Task Scheduler در CI تست نمی شود.
  - بررسی بروزرسانی: endpoint عددی بدون نام حساب، خطای شبکه و لغو تست دارند؛ تست لغو اضافه شد.
  - پنجره تکراری/تک نمونه: mutex و رویداد نمایش پنجره و مسیر CloseForShutdown بررسی و با تست
    بستن به tray سازگار شد.

انجام نشده (بدون نیاز به هسته ولی در این دور پیاده نشد؛ همه در `desktop/docs/FEATURE-STATUS.md`):
`HD7` بروزرسانی/تست زمان بندی شده (ردیف flag با «به زودی»)، `HD3` تنظیمات سریع Home، `HD11` خط
وضعیت با پروتکل/IP، `HD12` چرخش علاقه مندی ها، `G12`/`A13` یادآوری انتخاب خروج، `B7` مقایسه
چندسروره، `U4` راهنمای اولین اجرا، کلید `Esc`، زبان انگلیسی و چند مورد جزئی دیگر (C4، C8، D6،
U10). این موارد هسته را تغییر نمی دهند ولی به دلیل محدودیت دامنه این دور اضافه نشدند و در رابط
غیرفعال یا به شکل فعلی مانده اند. همه موارد «نیازمند هسته» و «نیازمند تحقیق» (Kill-switch، DNS
دلخواه، اتصال خودکار، شبکه مورداعتماد، Snooze، سیاست اتصال مجدد، تاخیر زنده/جزئیات، تست آپلود،
مبهم سازی AWG، port forwarding، Dedicated IP، Multi-hop، MACE، پروکسی، انتخاب پروتکل، اعلان
ویندوز با دکمه، Bypass و Split tunneling) با نشان «نیازمند هسته»/«به زودی»/«در حال تحقیق» و
tooltip غیرفعال مانده اند؛ فعال شدن واقعی هیچ flag بدون پیاده سازی هسته انجام نشد.

## ۳. مشکلات پیش آمده

- روی دستگاه iPhone/iPad ابزار shell و build وجود ندارد؛ همه بررسی ها از طریق CI انجام شد و
  چند خطای CI رفع شد: خطای pack URI در تست بدون Application (ثبت XAML در سازنده `UiTheme`)،
  تست تعداد کلیدهای تم قدیم، `TextTrimming` نامعتبر روی ContentPresenter در XAML، و تست
  `IsLoaded` پس از بستن پنجره.
- Defender روی runner بدون RealTimeProtection و بدون cloud (MAPSReporting خالی) است؛ سبز بودن
  اسکن CI اثبات رفع تشخیص ابری/ML نیست.
- VirusTotal صفحه را با بررسی انسانی محافظت می کند و از دسترس agent خارج بود؛ کاربر باید خودش
  `Setup.exe` را بررسی کند.
- تست واقعی تونل طبق قانون انجام نشد؛ همه تست ها unit/smoke/نصب و حذف بودند.
- کد Setup.exe و PiaConfig.exe امضای Authenticode ندارد؛ هش هر بیلد عوض می شود و reputation
  ساخته نمی شود.

## ۴. جدول برابری

جدول کامل ۶۰ ردیفی در `desktop/docs/UI-PARITY.md` است. خلاصه: همه قابلیت های قدیم در رابط تازه
یا در سرویس مشترک جای دارند؛ موارد جایگزین: ستون های قابل تنظیم با فهرست پیوسته، اندازه پنجره
مستقل قدیم با اندازه های Mini/کارت/پنل، ذخیره تب پنل (پنل همیشه بسته شروع می شود)، و
مرتب سازی های کشور/منطقه/آخرین تست با فیلتر و مرتب سازی نام/تاخیر/سرعت. موارد تکمیل شده در
0.10.0: کپی IP و نام سرور در منوی راست کلیک و میانبرهای Ctrl+F و F5. موارد جزئی باقی مانده:
هشدار VPN دیگر فقط در tooltip/لاگ است و منوی راست کلیک کامل (قطع اتصال) و مرتب سازی های قدیم
کامل نیستند ولی قابلیت اصلی از دست نرفته است. ۲۲ پرچم settings دقیقا حفظ و همه false پیش فرض
هستند.

## ۵. یافته های آنتی ویروس

- هیچ کد مخربی وجود ندارد: از 0.9.6 تا 0.9.8 فقط منطق رابط (صفحه های تازه، GUIDE.md، منطق
  تازه تست/تنظیمات) تغییر کرده و هسته اتصال دست نخورده است. `Setup.exe` بدون امضا با Inno Setup
  6.7.1 ساخته می شود و هر بیلد هش تازه و بدون reputation دارد؛ `!ml` یعنی تشخیص یادگیری
  ماشین/هیوریستیک، نه تطابق امضای بدافزار.
- رفتارهای حساس قدیم در `Setup.exe` و کد: اجرای PowerShell با `-ExecutionPolicy Bypass` در
  نصب/حذف/جستجوی سرویس، `schtasks`، `taskkill`، `sc`، حذف آداپتور با PowerShell
  `Disable/Remove-NetAdapter`، ثبت `RegisterHotKey`، تسک های زمان بندی Startup و Watchdog و
  بررسی بروزرسانی HTTPS به `api.github.com/repositories/1509933922/releases/latest`.
- کارهای قانونی انجام شده (بدون obfuscation یا evasion): حذف `-ExecutionPolicy Bypass` در
  `f097b57`؛ حذف کامل PowerShell و `schtasks` از نصب کننده در `2d7997a` و استفاده از COM تسک
  زمان بندی، رجیستری (`RegGetSubkeyNames`/`RegQueryStringValue`/`RegKeyExists`) و `pnputil`؛
  تکمیل `AppCopyright`؛ باقی ماندن سه دستور لازم `taskkill`، `sc` و `pnputil`.
- اسکن Defender در run 104: هر ۶ فایل (Setup.exe، کپی دانلودی با Zone.Identifier، PiaConfig.exe،
  tunnel.dll، wintun.dll، wireproxy-awg.exe) با `defender_scan_exit=0` و پیام «found no threats»
  اسکن شدند؛ اما runner با `RealTimeProtectionEnabled=False`، `MAPSReporting` خالی و امضای
  `1.469.7.0` بود، بنابراین این نتیجه اثبات رفع تشخیص ابری/ML نیست. توصیه قطعی: امضای Authenticode
  برای `Setup.exe` و `PiaConfig.exe` و در صورت باقی ماندن، ارسال به
  `https://www.microsoft.com/en-us/wdsi/filesubmission`.

## ۶. چه چیزهایی فقط با تست واقعی تایید می شود

- اتصال، قطع، لغو، اتصال مجدد خودکار، تست سلامت و تست سرعت روی تونل واقعی PIA.
- ثبت واقعی تسک «شروع با ویندوز» در Task Scheduler ویندوز با دسترسی Administrator و اجرای پس از
  ورود کاربر.
- اسکن واقعی `Setup.exe` با Defender ابری و SmartScreen و reputation در ماشین کاربر.
- بررسی چشمی تصاویر دو تم در برابر طراحی، مقیاس 125 و 150 درصد، انیمیشن ها و خوانایی فونت.
- تعامل واقعی tray (کلیک، بستن به tray، شروع در tray)، صدای اعلان، ثبت میانبر سراسری و کپی
  کلیپ بورد.
- بررسی بروزرسانی در برابر انتشار واقعی GitHub و باز شدن صفحه نسخه.
- نصب، ارتقا و حذف تعاملی روی ویندوز 10/11 واقعی (سوال حذف داده ها در حالت تعاملی).

## ۷. Desktop setup build نهایی

- Workflow: Desktop setup build شماره 104 (run id `52311746018`)، کامیت `2a6d37e` (کد برنامه و
  نصب یکسان با `45f872e`).
- Setup.exe SHA-256: `7bace4b117950086365b62cb5106ebf2d484daabafe2916b3d3ab2b4faf31ce1`
  (حجم 56,046,283 بایت).
- Artifact: `PiaConfig-Setup` شامل `Setup.exe` و `setup-artifact.json`.
- نتیجه smoke: نصب بی صدا، بررسی فایل ها/هش ها/نسخه/نبود رمز و حساب، diagnose/status/tray،
  حذف و نصب مجدد و حذف با داده ها سبز.
