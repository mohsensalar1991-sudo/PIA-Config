# جدول برابری رابط کاربری قدیم و تازه

مبنا: بخش ۲ سند `desktop/docs/UI-REWRITE-PLAN.md` (نسخه 0.9.2) و کد رابط تازه تا نسخه 0.10.0.
در نسخه 0.10.0 پنجره قدیم `MainWindow`، دکمه های «رابط تازه (آزمایشی)» و «رابط قبلی» و پرچم
`featureFlags.newUi` حذف شدند و `MiniHomeWindow` تنها و پیش فرض است. کلیدهای `settings.json`
(از جمله علاقه مندی ها، آخرین سرور، تم، چیدمان کارت ها، جای پنجره و اندازه های قدیمی) دست نخورده
خوانده و ذخیره می شوند؛ کلید ناشناخته `featureFlags.newUi` در فایل قدیمی نادیده گرفته می شود.

وضعیت ها: «کامل» یعنی همان رفتار در رابط تازه هست؛ «جایگزین» یعنی طرح تازه عمدا شکل دیگری داده
و داده یا رفتار اصلی حفظ شده است؛ «جزئی» یعنی بخشی از قابلیت قدیم در رابط تازه نیست؛ «کمبود» یعنی
در رابط تازه معادل مستقیم ندارد.

| حوزه | قابلیت قدیم | جایگاه در رابط تازه | وضعیت |
|---|---|---|---|
| ورود و حساب | ورود با نام کاربری و رمز ذخیره شده با DPAPI | `AccountPanelViewModel` و صفحه حساب در `MiniHomeWindow` با `CredentialStore` و `PiaSession` | کامل |
| ورود و حساب | ورود با نشست کلاینت PIA و پیام خطای آن | `AccountPanelViewModel` و `MiniHomeWindow.SessionLoginAsync` با `PiaClientSession` | کامل |
| ورود و حساب | خروج از حساب، پاک کردن رمز و توکن | `AccountPanelViewModel` با `CredentialStore.Clear` و `TokenStore.Delete` | کامل |
| ورود و حساب | نمایش وضعیت ورود، نام کاربری و فرم ورود | `AccountPanelViewModel.SyncLogin` و فرم صفحه حساب | کامل |
| اتصال | اتصال به سرور انتخاب شده یا آخرین سرور | `MiniHomeWindow.ConnectQuickAsync` و `ConnectSelectedAsync` با `MiniHomeService.SelectQuickTarget` | کامل |
| اتصال | قطع اتصال و لغو اتصال در حال انجام | `MiniHomeViewModel.PowerCommand` و `ConnectSelectedAsync`/`CancelConnectAsync`/`DisconnectAsync` | کامل |
| اتصال | نمایش وضعیت قطع / در حال اتصال / متصل / باقیمانده و رنگ وضعیت | `MiniHomeViewModel.Update` و `MainWindowService.BuildStatusDisplay` با `StatusTone` و `MiniConnectionState` | کامل |
| اتصال | IP عمومی و IP خروج و مقایسه با IP پایه | `MiniHomeWindow.RefreshPublicIpAsync` و کارت IP | کامل |
| اتصال | ترافیک دانلود و آپلود تونل از UAPI | `MiniHomeWindow.RefreshTunnelStatsAsync`، کارت ترافیک و `Sparkline` | کامل |
| اتصال | اتصال مجدد خودکار همان منطقه پس از مرگ سرور | `TrayController.TriggerAutoReconnectAsync` و `TunnelLogic` (کد مشترک) | کامل |
| اتصال | بررسی دست دادن و پذیرش unverified فقط با شاهد تازه | `ConnectionManager` (کد مشترک، بدون تغییر) | کامل |
| اتصال | اعمال مسیرهای `/1`، endpoint، DNS و IPv6 | `NetworkOps` و `NativeNetwork` (کد مشترک) | کامل |
| اتصال | هشدارهای IPv6، DNS، VPN دیگر و kill-switch خاموش | کارت محافظت و `MiniHomeCardsService.BuildProtectionToolTip`؛ هشدار آداپتور VPN/TUN دیگر فقط در لاگ PC-1020 و `diagnose` می ماند | جزئی |
| اتصال | باقیمانده اتصال قبلی و دکمه بازگرداندن اینترنت | متن وضعیت «قطع — باقیمانده اتصال قبلی» و `TrayController`/`ConnectionManager` مشترک | کامل |
| اتصال | تلاش مجدد خودکار پاک سازی ناقص | `TrayController.RetryFailedReconnectCleanupAsync` (مشترک) | کامل |
| Home | دکمه بزرگ Power، دکمه قطع در حین اتصال و وضعیت | Mini Home و `PowerCommand` | کامل |
| Home | آخرین سرور متصل، ۴ میان بر علاقه مندی و اندازه پنجره مستقل Home | کارت های Selected، Recent و Favorites؛ کارت آخرین سرور طبق تصمیم با کارت Selected جایگزین و اندازه مستقل Home حذف شد | جایگزین |
| سرورها | سرورلیست v7 با کش یک ساعته، بروزرسانی پس زمینه و تلاش شبکه | `PiaApi` و `ServerListCache` با `MiniHomeWindow.RefreshTargetsAsync` | کامل |
| سرورها | نمایش زمان بروزرسانی و نشان نسخه ذخیره شده | `ServerPanelViewModel.SetListMeta` و صفحه سرورها | کامل |
| سرورها | جستجو با IP، نام سرور، منطقه، کشور و نام انگلیسی/فارسی | `ServerPanelViewModel.SearchText` و `MainLogic.FilterServerTargets` | کامل |
| سرورها | فیلتر کشور با فهرست جستجوپذیر و «همه کشورها» | انتخابگر کشور در `ServerPanelViewModel` (`CountrySearchText`، `CountryOptions`) | کامل |
| سرورها | فیلتر علاقه مندی ها و ستاره کردن | `ToggleFavoritesOnlyCommand` و `ServerRowFavorite_Click` | کامل |
| سرورها | مرتب سازی پیش فرض، تاخیر، سرعت، کشور، منطقه، علاقه، سرور و آخرین تست | `ServerPanelService.SortTargets` سه حالت نام، تاخیر و سرعت دارد؛ فیلترها و ترتیب پیش فرض الفبایی/سلامت جایش را گرفته اند | جزئی |
| سرورها | مرتب سازی صعودی/نزولی با کلیک عنوان و نشانگر جهت | `SortNameCommand`، `SortLatencyCommand`، `SortSpeedCommand` و `BuildSortHeader` | کامل |
| سرورها | عرض و ترتیب ستون ها با کشیدن و ذخیره در settings | فهرست پیوسته ستون قابل کشیدن ندارد؛ کلیدهای `ColumnWidths` و `ColumnOrder` خوانده و حفظ می شوند | جایگزین |
| سرورها | فهرست مجازی با ارتفاع ردیف ثابت و اسکرول نرم | `VirtualizingStackPanel` با `VirtualizationMode=Recycling` در صفحه سرورها | کامل |
| سرورها | منوی راست کلیک: اتصال، قطع، علاقه، انتخاب تست سرعت، پینگ، تست سرعت، کپی IP | دکمه های ردیف برای اتصال، علاقه، سرعت و پینگ و انتخاب چندگانه با Ctrl؛ منوی راست کلیک و «کپی آدرس سرور» نیست | جزئی |
| سرورها | نام گذاری کشور/شهر/شماره سرور و برچسب Stream+ | `ServerNaming` و ردیف های `ServerPanel` | کامل |
| سرورها | وضعیت سالم/ناموفق/تست نشده با مکث ۳۰ دقیقه و رنگ تاخیر | `ServerHealthLogic` و `ServerPanelService` | کامل |
| سرورها | پرچم کشور برای همه کدها و نشان خنثی | `FlagIconProvider` و `FlagConverter` در ردیف ها | کامل |
| تست ها | تست پیش فرض و تست همه با تایید، همزمانی ۴، نوار پیشرفت و لغو | `ServerPanelViewModel` و `MiniHomeWindow.RunHealthDefaultAsync`/`RunHealthAllAsync`/`CancelHealthTest` | کامل |
| تست ها | ذخیره نتایج سلامت و نگه داشتن سرعت قبلی و زمان تست | `MainWindowService.ApplyHealthResults` (مشترک) | کامل |
| تست ها | تست سرعت تک سرور از تونل یا wireproxy، حجم ۵ تا ۵۰۰ مگ | `SpeedTester`، `WireproxySpeedTester` و `ServerPanelViewModel` | کامل |
| تست ها | تست سرعت چندسروره با تایید مصرف، پیشرفت، لغو و خلاصه | `MiniHomeWindow.RunGroupSpeedTestAsync` و `ServerPanelViewModel` | کامل |
| تست ها | ذخیره سرعت در `server-health.json` و خطاهای PC-600x | `MainWindowService.ApplySpeedResults`/`DescribeSpeedError` | کامل |
| رویدادها | فهرست رویدادهای مهم، بروزرسانی و کپی همه | `EventsPanelViewModel` و صفحه رویدادها | کامل |
| Tray | آیکون قفل رنگی وضعیت و پرش Connecting | `TrayIconFactory`، `TrayController.UpdateVisuals` و `UpdateWindowIcon` | کامل |
| Tray | منوی کامل: هدر، اتصال آخرین منطقه، قطع، علاقه مندی ها، خروج | `TrayController.BuildMenu` (مشترک) | کامل |
| Tray | خروج با سه انتخاب و نگه داشتن تونل detached | `TrayController.ExitAsync` (مشترک) | کامل |
| Tray | اعلان های Toast و دیالوگ ها با UiTheme | `AppToast` و `AppDialog` با پالت v6؛ حالت تم قدیم حذف شد | کامل |
| پایش | مانیتور ۱۲/۵ ثانیه با DeadServer و سه شکست | `TrayController` و `TunnelLogic` (مشترک) | کامل |
| پایش | واکنش به تغییر شبکه، تغییر آدرس و بیداری | `TrayController` (مشترک) | کامل |
| پایش | Lease heartbeat و reclaim مالکیت و watchdog | `LeaseHeartbeat` و `WatchdogTaskManager` (مشترک) | کامل |
| پایش | بازیابی startup، پاک سازی و قرنطینه فایل خراب | `TrayApp.RunStartupRecoveryAsync` و `RecoveryLogic` (مشترک) | کامل |
| پنجره | عنوان سفارشی با دکمه های استاندارد کوچک کردن، بزرگ کردن و بستن | نوار عنوان `MiniHomeWindow` با `WindowChrome` | کامل |
| پنجره | ذخیره جای و اندازه پنجره و محدود کردن به صفحه | `MiniWindowLeft`/`MiniWindowTop` و چیدمان ثابت Mini/کارت/پنل با clamp به صفحه | کامل |
| پنجره | کلید میانبر Ctrl+F برای جستجو و F5 برای بروزرسانی | در پنجره تازه میانبر صفحه کلید نیست؛ جستجو با کادر جستجو و بروزرسانی با دکمه صفحه سرورها انجام می شود | کمبود |
| پنجره | تب اصلی و تب رویدادها و حفظ تب انتخاب شده | پنل با تب های سرورها/حساب/تنظیمات/رویدادها؛ طبق تصمیم پنل بسته شروع می شود و تب ذخیره نمی شود | جایگزین |
| دیالوگ ها | دیالوگ اطلاعات/هشدار/خطا/تایید/سه گزینه و پیام فارسی | `AppDialog` با یک قالب v6 | کامل |
| تنظیمات | ذخیره آخرین منطقه، آخرین سرور متصل و علاقه مندی ها | `SettingsStore` با همان کلیدهای camelCase | کامل |
| تنظیمات | ذخیره جستجو، فیلتر کشور، فقط علاقه مندی، مرتب سازی، حجم تست سرعت | `ServerPanelViewModel` و `SettingsPanelViewModel` روی همان کلیدهای `settings.json` | کامل |
| تنظیمات | `FeatureFlags` با ۲۲ کلید، همه خاموش پیش فرض | `FeatureFlags` بدون `newUi`، دقیقا ۲۲ کلید | کامل |
| داده و امنیت | رمز و توکن DPAPI، ACL، حذف conf موقت، لاگ بدون رمز/توکن | `CredentialStore`، `TokenStore`، `AppPaths` و `AppLog` (مشترک) | کامل |
| داده و امنیت | `state.json`، `tunnel-lease.json`، `watchdog-state.json` و بازیابی خرابی | `StateStore`، `LeaseStore` و `WatchdogStateStore` (مشترک) | کامل |
| CLI | login، servers، connect، disconnect، status، diagnose با خروجی بدون توکن | `Cli.cs` (مشترک، بدون تغییر) | کامل |
| نصب | Setup.exe با Inno Setup، نسخه، حذف تمیز و بررسی هش | `desktop/setup/PiaConfig.iss` و CI | کامل |
| تم | پالت روشن و تیره، فونت Vazirmatn و استایل های پایه | `Themes/ThemeColors*.xaml`، `ThemeBase.xaml` و `UiTheme` | کامل |

## موارد افزوده در بازبینی برابری

| مورد | توضیح | وضعیت |
|---|---|---|
| کپی آدرس سرور | در منوی راست کلیک پنجره قدیم بود؛ در رابط تازه دکمه یا منوی مستقلی ندارد | کمبود |
| میانبرهای Ctrl+F و F5 | در پنجره قدیم بود؛ در رابط تازه فقط کادر جستجو و دکمه بروزرسانی صفحه سرورها هست | کمبود |
| هشدار آداپتور VPN/TUN دیگر | در پنجره قدیم در متن هشدار بود؛ الان در لاگ PC-1020 و خروجی `diagnose` ثبت می شود | جزئی |
| مرتب سازی بر اساس آخرین تست و کشور/منطقه | مرتب سازی جدید فقط نام، تاخیر و سرعت دارد؛ فیلتر کشور و سلامت جدا هستند | جزئی |
| ذخیره تب انتخاب شده پنل | طبق تصمیم طراحی پنل همیشه بسته شروع می شود (`ShowLogTab` قدیمی فقط در settings باقی مانده) | جایگزین |
| اندازه و جای پنجره قدیم | `WindowLeft/Top/Width/Height`، `HomeWindowWidth/Height` و `WindowMaximized` برای سازگاری در settings می مانند ولی پنجره تازه از `MiniWindowLeft/Top` استفاده می کند | جایگزین |
