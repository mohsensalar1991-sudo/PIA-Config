# گزارش امکان سنجی Bypass برنامه ها (WireSock، sing-box، WFP)

این سند فقط تحقیق و امکان سنجی است؛ هیچ کدی پیاده سازی نشده است. هدف بررسی سه راه برای
عبور دادن انتخابی برنامه ها از تونل (یا خارج کردن آن ها از تونل) در PiaConfig روی ویندوز است.
تاریخ بررسی: 2026-12. همه ادعاهای دارای منبع با لینک مشخص شده اند و حدس ها جداگانه آمده اند.
این سند مشاوره حقوقی نیست.

## 1. خلاصه اجرایی

| معیار | WireSock Secure Connect | sing-box با TUN و process_name | راه مبتنی بر WFP |
|---|---|---|---|
| سازگاری با سرورهای AWG پیا | خوب در حد مستندات: S1-S4، H1-H4، Jc/Jmin/Jmax و تنظیمات AWG 3.x پشتیبانی می شوند؛ I1-I5 پذیرفته ولی ارسال نمی شوند. تست واقعی با سرور پیا لازم است. | sing-box رسمی AWG ندارد؛ اما چند فورک فعال AWG 1.x/2.x/3.x را پشتیبانی می کنند (amnezia-box، sing-box-lx، sing-box-extended، hiddify-sing-box، awgm-box). سازگاری با پیا به نسخه AWG سرور و تست واقعی وابسته است؛ spoofi/sing-box-awg آرشیو شده و فقط AWG 2.0 را تبلیغ می کند. | به موتور تونل فعلی وابسته است؛ خود WFP تونل نمی سازد. |
| مجوز توزیع | نرم افزار اختصاصی (closed source). EULA رایگان اجازه استفاده شخصی/آموزشی/غیرانتفاعی و ساخت/توزیع نسخه کامل با همراه داشتن EULA و اعلان ها را می دهد؛ قرار دادن در محصول خودی فقط اگر فروخته نشود و قصد منفعت از طریق قرار دادن در بسته نباشد. SDK محدودتر است. PRO تجاری per-seat. | فورک ها GPL-3.0-or-later به همراه بند عدم استفاده از نام/عدم القای وابستگی دارند؛ توزیع باینری تغییر یافته تعهدات کد منبع و اعلان دارد. سازگاری مجوز PiaConfig باید بررسی شود. | کد خودمان؛ اما نیاز به درایور kernel-mode امضا شده دارد. |
| درایور | Windows Packet Filter (درایور شخص ثالث NT Kernel) + BoringTun؛ نصب درایور لازم است (مستندات می گوید built on Windows Packet Filter). | TUN با Wintun (نیاز به تایید مستندات رسمی؛ کتابخانه sing-tun برای ویندوز است)؛ نیاز به Administrator. | درایور WFP callout در kernel-mode؛ امضای درایور و نصب سرویس. |
| تداخل با Hiddify | متوسط تا زیاد: Hiddify از TUN/default route استفاده می کند؛ WireSock در حالت transparent با درایور بسته ها را می گیرد یا در حالت virtual adapter آداپتور می سازد؛ هر دو default route را مدیریت کنند تداخل مسیر/DNS محتمل است. | زیاد در صورت جایگزینی موتور: دو TUN و دو مدیریت مسیر/DNS؛ Hiddify هم مبتنی بر فورک sing-box است و process_name فقط ترافیک عبوری از همان نمونه sing-box را می بیند. | متوسط/زیاد: چند callout می توانند همزمان یک flow را redirect کنند و مستندات مایکروسافت صراحتا هشدار می دهد؛ WFP با فایروال های دیگر هم لایه مشترک دارد. |
| حجم کار | متوسط: جایگزینی یا همزیستی با موتور تونل، تولید کانفیگ، مدیریت مسیر/DNS و تست AWG؛ اما split tunneling آماده است. | زیاد: بازنویسی موتور یا پروکسی محلی؛ اما فورک های دارای AWG کار انتقال پارامترها را ممکن کرده اند؛ تعهدات GPL. | بسیار زیاد: درایور C/C++، callout، امضا، تست کرنل و تست روی VM واقعی. |
| توصیه | بهترین گزینه میان مدت برای تست عملی، مشروط به بررسی لایسنس و تست I1-I5. برای دادن رایگان به دوستان (غیرتجاری) متن EULA رایگان ظاهرا اجازه می دهد، با رعایت شرایط بخش 3.4. | برای بازنویسی آینده هسته یا اگر حاضر به تعویض موتور با یکی از فورک های دارای AWG هستیم؛ ابتدا باید تست اتصال به سرور پیا و بررسی تعهدات GPL انجام شود. | برای فاز بعدی و نه کوتاه مدت. |

## 2. منابع بررسی شده

- WireSock Secure Connect (صفحه رسمی): <https://wiresock.net/>
- WireSock Network Settings (split tunneling و DPI): <https://wiresock.net/documentation/wiresock-secure-connect/network-settings.html>
- WireSock Connection Profiles: <https://wiresock.net/documentation/wiresock-secure-connect/connection-profiles.html>
- WireSock Advanced Parameters: <https://wiresock.net/documentation/wiresock-secure-connect/advanced-parameters.html>
- WireSock Licensing: <https://wiresock.net/wiresock-secure-connect/licensing>
- WireSock Free EULA: <https://wiresock.net/license/wiresock_eula>
- WireSock SDK EULA: <https://wiresock.net/license/wiresock_sdk_eula>
- WireSock Terms of Service: <https://wiresock.net/about/terms-of-service>
- sing-box README و مجوز: <https://github.com/SagerNet/sing-box> و <https://github.com/SagerNet/sing-box/blob/testing/LICENSE>
- sing-box Route Rule (process_name/process_path): <https://sing-box.sagernet.org/en/docs/configuration/route/rule/>
- sing-box Route (find_process): <https://sing-box.sagernet.org/en/docs/configuration/route/>
- sing-box WireGuard outbound: <https://sing-box.sagernet.org/en/docs/configuration/outbound/wireguard/>
- sing-box Tun inbound: <https://sing-box.sagernet.org/en/docs/configuration/inbound/tun/>
- sing-tun (کتابخانه TUN): <https://github.com/SagerNet/sing-tun>
- درخواست های AWG در sing-box رسمی:
  - issue 4045: <https://github.com/SagerNet/sing-box/issues/4045>
  - issue 3159: <https://github.com/SagerNet/sing-box/issues/3159>
  - issue 1928: <https://github.com/SagerNet/sing-box/issues/1928>
  - issue 4728: <https://github.com/SagerNet/sing-box/issues/4728>
  - PR 2670: <https://github.com/SagerNet/sing-box/pull/2670>
- فورک های دارای AmneziaWG:
  - amnezia-vpn/amnezia-box: <https://github.com/amnezia-vpn/amnezia-box>
    - README: <https://github.com/amnezia-vpn/amnezia-box/blob/master/README.md>
    - LICENSE: <https://github.com/amnezia-vpn/amnezia-box/blob/master/LICENSE>
    - option/awg.go: <https://github.com/amnezia-vpn/amnezia-box/blob/master/option/awg.go>
    - maintenance doc: <https://github.com/amnezia-vpn/amnezia-box/blob/master/docs/amnezia/maintenance.md>
    - go.mod: <https://github.com/amnezia-vpn/amnezia-box/blob/master/go.mod>
  - Leadaxe/sing-box-lx: <https://github.com/Leadaxe/sing-box-lx>
    - README: <https://github.com/Leadaxe/sing-box-lx/blob/lx/README.md>
    - LICENSE: <https://github.com/Leadaxe/sing-box-lx/blob/lx/LICENSE>
    - protocols-transports: <https://github.com/Leadaxe/sing-box-lx/blob/lx/docs-lx/protocols-transports.md>
    - amneziawg-explained: <https://github.com/Leadaxe/sing-box-lx/blob/lx/docs-lx/amneziawg-explained.md>
  - shtorm-7/sing-box-extended: <https://github.com/shtorm-7/sing-box-extended>
    - README: <https://github.com/shtorm-7/sing-box-extended/blob/extended/README.md>
    - option/wireguard.go: <https://github.com/shtorm-7/sing-box-extended/blob/extended/option/wireguard.go>
    - issue 18: <https://github.com/shtorm-7/sing-box-extended/issues/18>
    - issue 55: <https://github.com/shtorm-7/sing-box-extended/issues/55>
  - hiddify/hiddify-sing-box: <https://github.com/hiddify/hiddify-sing-box>
    - مستند AmneziaWG: <https://github.com/hiddify/hiddify-sing-box/blob/v5/docs/hiddify/features/protocols/amneziawg.en.md>
  - hoaxisr/awgm-box: <https://github.com/hoaxisr/awgm-box>
    - README: <https://github.com/hoaxisr/awgm-box/blob/awg-1.15.0-alpha.17/README.md>
    - option/awg.go: <https://github.com/hoaxisr/awgm-box/blob/awg-1.15.0-alpha.17/option/awg.go>
  - spoofi/sing-box-awg: <https://github.com/spoofi/sing-box-awg>
    - README: <https://github.com/spoofi/sing-box-awg/blob/main/README.md>
- WFP overview: <https://learn.microsoft.com/en-us/windows/win32/fwp/windows-filtering-platform-start-page>
- WFP callout drivers: <https://learn.microsoft.com/en-us/windows-hardware/drivers/network/introduction-to-windows-filtering-platform-callout-drivers>
- ALE و شناسه برنامه: <https://learn.microsoft.com/en-us/windows/win32/fwp/application-layer-enforcement--ale->
- FwpmGetAppIdFromFileName0: <https://learn.microsoft.com/en-us/windows/win32/api/fwpmu/nf-fwpmu-fwpmgetappidfromfilename0>
- Using Bind or Connect Redirection: <https://learn.microsoft.com/en-us/windows-hardware/drivers/network/using-bind-or-connect-redirection>
- کد فعلی PiaConfig: `desktop/src/PiaConfig/ConfigBuilder.cs` (نگاشت کلیدهای obfuscation پیا)، `ConnectionManager.cs`، `ServiceManager.cs`.

## 3. WireSock Secure Connect

### 3.1 ادعاهای مستند (منبع دار)

- کلاینت WireGuard ویندوز برای x64/x86/ARM64، ساخته شده روی Windows Packet Filter و BoringTun
  (منبع: صفحه اصلی wiresock.net).
- Split tunneling بر اساس برنامه: Tunneled applications و Non-tunneled applications با نام
  پردازش، مسیر کامل exe یا مسیر پوشه؛ در فایل conf با `AllowedApps` و `DisallowedApps` و پیشوند
  `#@ws:` (منبع: advanced-parameters و connection-profiles). در حالت مدخل/خروج ترکیبی،
  Tunneled apps اولویت دارد. اگر برنامه با Administrator اجرا نشود فقط برنامه های همان کاربر را
  می تواند شامل/خارج کند؛ برای پوشش همه کاربران/سرویس ها باید Run as administrator فعال باشد
  (منبع: network-settings).
- Split tunneling بر اساس شبکه/آدرس: `AllowedIPs` و `DisallowedIPs` (منبع: advanced-parameters).
- حالت Transparent (پیش فرض، بدون آداپتور مجازی، intercept در سطح بسته) و Virtual Adapter Mode
  (آداپتور مجازی اختصاصی) (منبع: network-settings).
- پشتیبانی AmneziaWG: Jc/Jmin/Jmax، S1-S4، H1-H4، و تنظیمات AWG 3.0/3.1 شامل
  HeaderProtectionKey، ContentPaddingAddition، RandomTrailers، RekeyAfterTime، RekeyTimeout،
  RejectAfterTime، KeepaliveTimeout، MaxHandshakeAttempts، DisableCookies (منبع:
  advanced-parameters). پارامترهای I1-I5 پذیرفته می شوند ولی ارسال نمی شوند و به جای آن ها
  protocol masking پیشنهاد شده است (منبع: advanced-parameters و network-settings).
- در مستندات WireSock ذکر شده magic headers باید در کلاینت و سرور یکسان باشند و با سرور
  WireGuard استاندارد سازگار نیستند (منبع: advanced-parameters).
- CLI و اجرای config با `wiresock-client.exe run -config ...` و نصب/سرویس در مستندات/بحث ها
  اشاره شده است (منبع: advanced-parameters و صفحه اصلی؛ جزئیات CLI نیاز به بررسی مستقیم دارد).

### 3.2 تطبیق با کد فعلی PiaConfig

- `ConfigBuilder.cs` کلیدهای obfuscation پاسخ `add-awg-key` پیا را به این نام ها نگاشت می کند:
  `Jc, Jmin, Jmax, S1..S4, H1..H4, I1..I5, HeaderProtectionKey, ContentPaddingAddition,
  RekeyAfterTime, RekeyTimeout, RejectAfterTime, KeepaliveTimeout, MaxHandshakeAttempts,
  RandomTrailers, DisableCookies`.
- همه این کلیدها به جز I1-I5 در WireSock پشتیبانی می شوند (منبع بالا). بنابراین اگر سرور پیا
  برای اتصال به I1-I5 نیاز داشته باشد، WireSock آن ها را نمی فرستد و دست دادن ممکن است شکست
  بخورد؛ این باید روی سرور واقعی تست شود (تست تونل واقعی در این مرحله ممنوع است).
- PiaConfig در حال حاضر `Table = off` می نویسد و مسیرها/DNS را خودش مدیریت می کند
  (`ConfigBuilder.cs` و `ConnectionManager.cs`). اگر WireSock جایگزین موتور شود، مدیریت
  مسیر/DNS و watchdog و lease باید با رفتار WireSock هماهنگ یا جایگزین شود؛ همچنین
  `AllowedIPs` فعلی `0.0.0.0/1, 128.0.0.0/1` است در حالی که نمونه های WireSock از
  `0.0.0.0/0, ::/0` استفاده می کنند.
- مسیر جایگزین: نگه داشتن موتور فعلی PiaConfig و استفاده از WireSock فقط برای bypass برنامه ها
  به صورت موازی، ساده نیست چون هر دو باید default route را مدیریت کنند و ترافیک را بگیرند.

### 3.3 شرایط لایسنس WireSock (متن مستند)

- صفحه Licensing می گوید WireSock Secure Connect برای استفاده شخصی (غیرتجاری)، آموزشی و
  سازمان های غیرانتفاعی رایگان است، بدون محدودیت زمانی و با همه قابلیت های اصلی VPN؛ نسخه PRO
  برای استفاده تجاری per-seat، دائمی و همراه با یک سال پشتیبانی و به روزرسانی است (منبع:
  <https://wiresock.net/wiresock-secure-connect/licensing>).
- EULA رایگان:
  - نرم افزار رایگان برای استفاده شخصی (غیرتجاری) یا آموزشی (شامل سازمان غیرانتفاعی) است؛
    «It may not be distributed for profit, nor may it be included in products or otherwise
    distributed by commercial entities to their clients or customers without the prior
    written permission of the author.»
  - اجازه نصب و استفاده از تعداد نامحدود نسخه و ساخت/توزیع تعداد نامحدود نسخه داده شده، مشروط
    بر این که هر نسخه یک کپی درست و کامل شامل اعلان های کپی رایت/علامت تجاری باشد و EULA
    همراه آن باشد.
  - نسخه ها می توانند جداگانه توزیع شوند یا همراه محصول خود شخص باشند، به شرطی که «Software
    Product» فروخته نشود و در محصول/بسته ای قرار نگیرد که «intends to receive benefits through
    inclusion»؛ همچنین می تواند در هر بسته یا محصول رایگان یا غیرانتفاعی قرار بگیرد.
  - مهندسی معکوس، decompile و disassemble ممنوع است؛ انتقال با موافقت گیرنده مجاز است.
  - نسخه رایگان گزارش خطای Sentry را به صورت پیش فرض فعال دارد که در تنظیمات قابل غیرفعال
    کردن است؛ نسخه PRO گزارش Sentry ندارد.
  - فهرست اجزای شخص ثالث شامل Windows Packet Filter، boringtun، FluentScheduler، NLog،
    Task Scheduler Managed Wrapper، Flexible WPF ToggleSwitch و Hardcodet NotifyIcon است.
  (منبع: <https://wiresock.net/license/wiresock_eula>)
- SDK EULA: مجوز SDK غیرانحصاری، غیرقابل انتقال، قابل لغو و بدون حق امتیاز فقط برای استفاده
  شخصی/آموزشی/تحقیقاتی/غیرتجاری است؛ استفاده تجاری، استفاده داخلی کسب و کار، SaaS/میزبانی/
  مدیریت/VPN سرویس، و محصولات توزیع شده به مشتریان/اشخاص ثالث در ازای وجه را شامل نمی شود.
  توزیع مجدد SDK بدون اجازه کتبی مجاز نیست. برنامه های ساخته شده با SDK فقط در صورت غیرتجاری
  بودن و عدم ارائه SDK به صورت کامپوننت قابل استفاده مجدد/جداگانه قابل توزیع هستند.
  گزارش خطا در SDK رایگان همیشه فعال است. استفاده تجاری نیاز به توافق کتبی جدا دارد (منبع:
  <https://wiresock.net/license/wiresock_sdk_eula>).
- Terms of Service سایت: محتوای سایت فقط برای استفاده از سایت لایسنس داده شده و کپی/توزیع/
  کار مشتق بدون اجازه کتبی قبلی ممنوع است (منبع:
  <https://wiresock.net/about/terms-of-service>).

### 3.4 ارزیابی «دادن برنامه به دوستان» (تطبیق EULA با سناریو)

- **نتیجه مستند:** اگر PiaConfig به صورت رایگان و برای استفاده شخصی/غیرتجاری به دوستان داده شود
  و WireSock نسخه رایگان به صورت کپی کامل و بدون تغییر، همراه با EULA و اعلان های کپی رایت/
  علامت تجاری و بدون فروش و بدون قرار گرفتن در محصول/بسته ای که قصد منفعت از آن دارد توزیع
  شود، متن EULA رایگان این کار را پوشش می دهد (منبع: بندهای Grant و redistribution در
  <https://wiresock.net/license/wiresock_eula> و صفحه
  <https://wiresock.net/wiresock-secure-connect/licensing>).
- شرایطی که باید رعایت شود:
  - کپی WireSock باید کامل و بدون تغییر باشد و EULA و اعلان های کپی رایت/علامت تجاری همراه
    آن باشد، و گیرنده EULA را بپذیرد (منبع: همان EULA).
  - PiaConfig نباید فروخته شود و نباید در بسته/محصولی قرار گیرد که «قصد دریافت منفعت از طریق
    قرار گرفتن در آن» را دارد؛ اگر دوستان مشتری/مشتریان یک شرکت تجاری باشند، بند «distributed
    by commercial entities to their clients or customers» نیازمند اجازه کتبی قبلی نویسنده
    است (منبع: همان EULA).
  - I1-I5 را می توان به عنوان محدودیت فنی دانست؛ اما اگر I1-I5 در WireSock ارسال نمی شود و
    سرور پیا به آن نیاز دارد، اتصال با WireSock ممکن است برقرار نشود (منبع: advanced-parameters).
  - اگر به جای کپی مستقل از SDK استفاده شود، محدودیت های سخت گیرانه تر SDK EULA اعمال می شود:
    استفاده صرفا غیرتجاری، عدم توزیع مجدد SDK، عدم ارائه SDK به صورت کامپوننت جداگانه و
    فعال بودن همیشگی گزارش خطا (منبع: SDK EULA بالا). این سند مشخص نمی کند PiaConfig از SDK
    استفاده خواهد کرد یا CLI/برنامه مستقل؛ این تصمیم پیاده سازی است.
  - اجزای شخص ثالث (از جمله Windows Packet Filter) ممکن است شرایط مجوز جداگانه داشته باشند؛
    فهرست آن ها در EULA آمده ولی متن مجوز هر کدام در این بررسی خوانده نشده است (منبع فهرست:
    <https://wiresock.net/license/wiresock_eula>).
- **حدس/نیاز به بررسی حقوقی:** تفسیر «قصد دریافت منفعت از طریق قرار گرفتن در محصول» و این که
  PiaConfig رایگان آیا «Software Product» است یا خیر، نیاز به بررسی حقوقی دارد. همچنین ممکن
  است EULA بعدا تغییر کند؛ متن تاریخ بررسی باید ثبت و قبل از توزیع دوباره خوانده شود. نسخه
  تجاری/فروش برنامه یا توزیع توسط شرکت تجاری به مشتریان، به اجازه کتبی قبلی نویسنده نیاز دارد
  (طبق متن EULA). این سند مشاوره حقوقی نیست.

### 3.5 مجوز، درایور، تداخل و حجم کار

- درایور: نصب درایور شخص ثالث در Setup.exe (مثل wintun/tunnel.dll فعلی) نیاز به امضا/اعتماد و
  تست روی سیستم تمیز دارد؛ PiaConfig همین حالا wintun.dll و tunnel.dll را توزیع می کند ولی
  درایور WPF (Windows Packet Filter) درایور دیگری است.
- تداخل با Hiddify: Hiddify معمولا یک آداپتور TUN با default route و DNS خود می سازد؛ WireSock
  در حالت transparent بسته ها را در سطح درایور می گیرد و در حالت virtual adapter یک آداپتور
  دیگر می سازد. همزمانی دو default route/DNS بدون قاعده مشخص، احتمال قطعی یا نشت دارد. این
  بخش حدس/نیاز به تست است.
- حجم کار: متوسط تا زیاد. تولید کانفیگ از پاسخ فعلی پیا ساده است، ولی جایگزینی سرویس تونل،
  مسیرها، DNS، watchdog، lease و رفتار reconnect در PiaConfig کار قابل توجهی است؛ اگر فقط
  bypass اضافه شود و موتور فعلی بماند، باید تعامل دو موتور حل شود.

## 4. sing-box و فورک های دارای AmneziaWG

### 4.1 وضعیت sing-box رسمی

- sing-box رسمی در حال حاضر AmneziaWG ندارد:
  - issue #4045 در 2026-04-30 با وضعیت closed/not_planned بسته شده (منبع:
    <https://github.com/SagerNet/sing-box/issues/4045>).
  - issue #3159 در 2025-07-08 بسته شده (not_planned) (منبع:
    <https://github.com/SagerNet/sing-box/issues/3159>).
  - issue #1928 در 2024-07-09 بسته شده (not_planned) (منبع:
    <https://github.com/SagerNet/sing-box/issues/1928>).
  - issue #4728 تا تاریخ 2026-12-02 باز است و پشتیبانی اختیاری از فیلدهای AWG 1.x/3.0/3.1 را
    درخواست می کند (منبع: <https://github.com/SagerNet/sing-box/issues/4728>).
  - PR #2670 در 2025-03-03 ساخته و در 2025-03-05 بسته شده و merge نشده است (منبع:
    <https://github.com/SagerNet/sing-box/pull/2670>).
- مستندات رسمی outbound WireGuard فقط WireGuard استاندارد را توصیف می کند: server/server_port،
  private_key، peer_public_key، pre_shared_key، peers، allowed_ips، reserved، workers، mtu،
  network؛ پارامتری برای AmneziaWG (Jc/Jmin/Jmax، S1-S4، H1-H4، HeaderProtectionKey و غیره)
  در آن صفحه دیده نمی شود (منبع:
  <https://sing-box.sagernet.org/en/docs/configuration/outbound/wireguard/>).
- مجوز رسمی: GPL-3.0 یا نسخه های بعد (GPL-3.0-or-later) به علاوه جمله «no derivative work may
  use the name or imply association with this application without prior consent» (منبع:
  <https://github.com/SagerNet/sing-box/blob/testing/LICENSE> و README).
- Route Rule شامل `process_name`، `process_path`، `process_path_regex` است؛ در Route،
  `find_process` جستجوی مسیر پردازش را فعال می کند و در صورت وجود قوانین process_name/
  process_path خودکار فعال می شود (منبع: <https://sing-box.sagernet.org/en/docs/configuration/route/rule/>
  و <https://sing-box.sagernet.org/en/docs/configuration/route/>).
- TUN inbound گزینه های interface_name، address، mtu، auto_route، dns_mode (disabled/native/
  hijack)، strict_route، route_address، route_exclude_address، include/exclude_interface را دارد؛
  `auto_redirect` مخصوص Linux است و در Windows اعمال نمی شود. مستندات Windows می گوید
  strict_route از نشت DNS ناشی از رفتار multihomed ویندوز جلوگیری می کند و DNS روی پورت 53
  اینترفیس های غیر TUN را می بندد (منبع:
  <https://sing-box.sagernet.org/en/docs/configuration/inbound/tun/>).
- کتابخانه sing-tun برای Linux/Windows/macOS/iOS معرفی شده است (منبع:
  <https://github.com/SagerNet/sing-tun>). نام درایور (Wintun) در صفحه TUN صراحتا نیامده است.

### 4.2 مقایسه فورک های دارای AmneziaWG (بر اساس GitHub API در 2026-12-26)

| فورک | وضعیت و آخرین فعالیت | قالب پارامتر AWG | پوشش فیلدهای PiaConfig | نگهداری | مجوز |
|---|---|---|---|---|---|
| amnezia-vpn/amnezia-box | ساخته 2025-11-14، آخرین push 2026-09-10، 33 ستاره، issues غیرفعال، default branch `master` | endpoint نوع `awg` با آبجکت `awg` در `option/awg.go`؛ نیاز به build tag `with_awg` | همه کلیدهای PIA: AWG1 (jc/jmin/jmax, s1-s4, h1-h4, i1-i5) و AWG3 (header_protection_key و timers و random_trailers/disable_cookies) | فورک رسمی Amnezia، همگام با upstream v1.12.12، مستند maintenance دارد؛ توسعه در `dev` | GPL-3.0-or-later + بند نام/وابستگی |
| Leadaxe/sing-box-lx | ساخته 2026-04-28، آخرین push 2026-12-26، 348 ستاره، default branch `lx` | فیلدهای AWG روی ریشه endpoint استاندارد `wireguard`؛ doc رسمی فورک؛ نیاز به `with_awg` | همه کلیدهای PIA در AWG1/2/3 + masquerade `ip/id/ib`؛ بازه ای برای Hها و timers | فعال؛ همگام سازی دستی با upstream، هرگز force-push نمی کند؛ submodule تلفیق شده wireguard-go | GPL-3.0 + بند نام/وابستگی (طبق README/LICENSE) |
| shtorm-7/sing-box-extended | ساخته 2025-05-24، آخرین push 2026-12-18، 617 ستاره، 2 issue باز، default branch `extended` | آبجکت تو در توی `amnezia` داخل endpoint `wireguard` در `option/wireguard.go` | همه کلیدهای PIA در AWG1/2/3 (H به صورت Range، I1-I5، header_protection_key، timers، random_trailers، disable_cookies) | فعال؛ دو issue قبلی #18 و #55 (باگ H4 در داده) رفع و بسته شده؛ README «Amnezia 3.1» را تبلیغ می کند | GPL-3.0-or-later + بند نام/وابستگی |
| hiddify/hiddify-sing-box | ساخته 2023-05-14، آخرین push 2026-12-26، 79 ستاره، issues غیرفعال، default branch `v5` | endpoint نوع `awg` با آبجکت `awg`؛ مستندات کامل در repo؛ نیاز به `with_awg` | همه کلیدهای PIA در AWG1/2/3 + masquerade `ip/id/ib`؛ پشتیبانی از منبع amneziawg-go فورک Hiddify | فعال؛ مستندات فنی کامل؛ issue tracker غیرفعال است | GPL-3.0-or-later + بند نام/وابستگی |
| hoaxisr/awgm-box | ساخته 2025-12-17، آخرین push 2026-12-24، 90 ستاره، default branch `awg-1.15.0-alpha.17` | endpoint و outbound نوع AWG؛ فورک amnezia-box برای روترها؛ Entware | فیلدهای AWG1/2/3 در `option/awg.go`؛ masquerade در بررسی دیده نشد | فعال؛ تمرکز روی روتر و awg-manager، نسخه ها با build counter | GPL-3.0-or-later + بند نام/وابستگی |
| spoofi/sing-box-awg | ساخته 2026-04-21، آخرین push 2026-09-15، 11 ستاره، **archived**، 8 issue باز، default branch `main` | فورک زنجیره ای amnezia-box/hoaxisr؛ AWG 2.0 (H ranges, S3/S4, I1-I5)؛ نیاز به `with_awg` | AWG1/2 پوشش داده شده؛ فیلدهای AWG3 در README ذکر نشده اند | آرشیو شده؛ PRهای همگام با upstream باز و دارای تعارض هستند (#8 تا #15) | GPL-3.0-or-later + بند نام/وابستگی |

### 4.3 نگاشت پارامترهای PiaConfig به فورک ها

`ConfigBuilder.cs` کلیدهای obfuscation پیا را به این نام های config تبدیل می کند (منبع: فایل محلی
`desktop/src/PiaConfig/ConfigBuilder.cs`):
`Jc, Jmin, Jmax, S1..S4, H1..H4, I1..I5, HeaderProtectionKey, ContentPaddingAddition,
RekeyAfterTime, RekeyTimeout, RejectAfterTime, KeepaliveTimeout, MaxHandshakeAttempts,
RandomTrailers, DisableCookies`. کلیدهای API پیا (با حروف کوچک) تقریبا همان نام های JSON
فورک ها هستند، اما قالب config و نوع مقادیر بین فورک ها متفاوت است و باید تبدیل و اعتبارسنجی
شود (حدس/کار پیاده سازی؛ نیاز به تست).

| فیلد | amnezia-box | sing-box-lx | sing-box-extended | hiddify-sing-box | awgm-box | spoofi/sing-box-awg |
|---|---|---|---|---|---|---|
| jc, jmin, jmax | بله (`option/awg.go`) | بله (ریشه wireguard) | بله (`amnezia` تودرتو) | بله (`awg`) | بله | بله (AWG 2.0) |
| s1..s4 | بله | بله | بله | بله | بله | بله (S3/S4 جزو AWG 2.0) |
| h1..h4 (عدد یا بازه) | بله (Range) | بله (بازه) | بله (Range) | بله (عدد یا `min-max`) | بله (Range) | بله (H1-H4 ranges) |
| i1..i5 | بله | بله | بله | بله | بله | بله |
| header_protection_key | بله | بله | بله | بله | بله | در README ذکر نشده |
| content_padding_addition | بله | بله | بله | بله | بله | در README ذکر نشده |
| rekey_after_time / rekey_timeout / reject_after_time / keepalive_timeout / max_handshake_attempts | بله | بله (بازه) | بله | بله | بله | در README ذکر نشده |
| random_trailers / disable_cookies | بله | بله | بله | بله | بله | در README ذکر نشده |
| masquerade ip/id/ib | ذکر نشده | بله (`ip`, `id`, `ib`) | ذکر نشده | بله (`ip`, `id`, `ib`) | ذکر نشده | ذکر نشده |
| build tag با AWG | `with_awg` | `with_awg` | در README ذکر نشده (بررسی نشده) | `with_awg` | در README/بررسی ذکر نشده (بررسی نشده) | `with_awg` |

نکته: PiaConfig فعلی config را به فرمت WireGuard INI (mihomo/wireguard) می سازد؛ برای هر فورک
باید یک converter به JSON sing-box نوشته شود. تفاوت نام endpoint (`wireguard` در برابر `awg`)
و محل قرارگیری فیلدها (`amnezia` تودرتو، `awg` تودرتو یا ریشه) یعنی config فعلی مستقیما قابل
استفاده نیست. نوع H1-H4 در بعضی فورک ها Range/عدد است و PiaConfig مقادیر را به صورت رشته از
پاسخ پیا می گیرد؛ اعتبارسنجی نوع و بازه باید در converter انجام شود (حدس/نیاز به تست).

### 4.4 جزئیات هر فورک (مستند)

- **amnezia-vpn/amnezia-box**: فورک رسمی Amnezia با endpoint `awg`؛ README می گوید stable
  branch `master` و توسعه در `dev` است و از `Makefile.amnezia` برای build استفاده می شود
  (منبع: <https://github.com/amnezia-vpn/amnezia-box/blob/master/README.md>). فایل
  `option/awg.go` فیلدهای `jc/jmin/jmax`، `s1-s4`، `h1-h4`، `i1-i5`،
  `header_protection_key`، `content_padding_addition`، timerها، `random_trailers` و
  `disable_cookies` را دارد (منبع:
  <https://github.com/amnezia-vpn/amnezia-box/blob/master/option/awg.go>). طبق مستند maintenance،
  baseline upstream `SagerNet/sing-box v1.12.12` است و ادغام upstream با merge معمولی انجام
  می شود و rebase/force-push ممنوع است؛ build tag `with_awg` و وابستگی
  `github.com/amnezia-vpn/amneziawg-go/v3` دارد (منبع:
  <https://github.com/amnezia-vpn/amnezia-box/blob/master/docs/amnezia/maintenance.md> و
  <https://github.com/amnezia-vpn/amnezia-box/blob/master/go.mod>). مجوز: GPL-3.0-or-later +
  بند نام (منبع: <https://github.com/amnezia-vpn/amnezia-box/blob/master/LICENSE>).
- **Leadaxe/sing-box-lx**: فیلدهای AWG را روی ریشه endpoint استاندارد `wireguard` قرار می دهد
  و برای build به `with_awg` نیاز دارد؛ مستندات فورک AWG1/2/3، بازه ای بودن Hها و timers،
  masquerade `ip/id/ib`، بودجه MTU (`mtu <= 1500 - 28 - 32 - s4`) و عدم fallback بی صدا را
  توضیح می دهند و می گویند wire format با amneziawg-go v3.1 (`b5928ef`، 2026-08-28) مطابقت
  دارد (منبع: <https://github.com/Leadaxe/sing-box-lx/blob/lx/docs-lx/protocols-transports.md>
  و <https://github.com/Leadaxe/sing-box-lx/blob/lx/docs-lx/amneziawg-explained.md>). README
  از نگهداری فعال، تگ های `vX.Y.Z-lx.N`، ادغام دستی upstream و عدم force-push می گوید و
  مصرف کننده هایی مثل برنامه ها/اندروید/روترها را فهرست می کند (منبع:
  <https://github.com/Leadaxe/sing-box-lx/blob/lx/README.md>). مجوز GPL-3.0 + بند نام/وابستگی
  (منبع: <https://github.com/Leadaxe/sing-box-lx/blob/lx/LICENSE>).
- **shtorm-7/sing-box-extended**: فیلدهای AWG در آبجکت `amnezia` داخل endpoint `wireguard`
  تعریف شده اند؛ README «Amnezia 3.1» را در بخش obfuscation فهرست می کند (منبع:
  <https://github.com/shtorm-7/sing-box-extended/blob/extended/option/wireguard.go> و
  <https://github.com/shtorm-7/sing-box-extended/blob/extended/README.md>). دو issue مربوط به
  باگ H4 در داده (#18 و #55) گزارش و بسته شده اند که نشان دهنده اصلاح تدریجی سازگاری
  پارامترهاست (منبع: <https://github.com/shtorm-7/sing-box-extended/issues/18> و
  <https://github.com/shtorm-7/sing-box-extended/issues/55>). مجوز GPL-3.0-or-later + بند نام.
- **hiddify/hiddify-sing-box**: endpoint `awg` با آبجکت `awg`؛ مستندات تمام فیلدهای AWG1/2/3
  (از جمله بازه Hها، `header_protection_key`، timerها، `random_trailers`، `disable_cookies`) و
  masquerade `ip/id/ib` را با جدول نوع/پیش فرض/معنا توضیح می دهد؛ از کتابخانه amneziawg-go
  از طریق فورک Hiddify استفاده می کند، build tag `with_awg` لازم است و در صورت نبود آن خطا
  می دهد؛ همچنین به Leadaxe/sing-box-lx برای فیلدهای masquerade و به shtorm-7/sing-box-extended
  به عنوان پروژه مرتبط اعتبار می دهد (منبع:
  <https://github.com/hiddify/hiddify-sing-box/blob/v5/docs/hiddify/features/protocols/amneziawg.en.md>).
  issues غیرفعال است (منبع: GitHub API/ریپو). مجوز GPL-3.0-or-later + بند نام.
- **hoaxisr/awgm-box**: فورک amnezia-box برای روترها و awg-manager؛ README از endpoint و
  outbound AWG 3.x و بیلدهای Entware برای `mipsel-3.4`، `mips-3.4` و `aarch64-3.10` می گوید
  (منبع: <https://github.com/hoaxisr/awgm-box/blob/awg-1.15.0-alpha.17/README.md>). فایل
  `option/awg.go` فیلدهای AWG1/2/3 را دارد (منبع:
  <https://github.com/hoaxisr/awgm-box/blob/awg-1.15.0-alpha.17/option/awg.go>). مجوز
  GPL-3.0-or-later + بند نام.
- **spoofi/sing-box-awg**: فورک زنجیره ای از amnezia-box و hoaxisr/amnezia-box؛ README
  AWG 2.0 (H ranges, S3/S4, I1-I5) و build tag `with_awg` را فهرست می کند و فیلدهای AWG3 را
  ذکر نمی کند (منبع: <https://github.com/spoofi/sing-box-awg/blob/main/README.md>). مخزن
  archived است و 8 issue باز دارد (منبع: GitHub API/ریپو).

### 4.5 نگهداری و مجوز فورک ها (ارزیابی)

- **تعهدات GPL:** همه فورک ها متن GPL-3.0-or-later به همراه جمله «no derivative work may use
  the name or imply association with this application without prior consent» را حمل می کنند
  (منبع: LICENSE هر فورک در بخش 2). اگر باینری sing-box فورک در Setup.exe PiaConfig توزیع شود،
  باید کد منبع متناظر (نسخه دقیق باینری)، متن مجوز، اعلان کپی رایت و تغییرات، و روش دسترسی به
  کد منبع ارائه شود و نباید نام PiaConfig را وابسته به SagerNet/sing-box نشان داد (منبع:
  <https://github.com/SagerNet/sing-box/blob/testing/LICENSE>). این تعهدات باید با مجوز خود
  PiaConfig بررسی و هماهنگ شود (نیاز به بررسی؛ در این سند مجوز PiaConfig بررسی نشده است).
- **نگهداری (واقعیت های بررسی شده):** hiddify، Leadaxe و shtorm-7 در دسامبر 2026 push داشته
  اند و issue tracker فعال تری دارند (Hiddify غیرفعال است اما مستندات و فعالیت commit دارد)؛
  amnezia-box فورک رسمی Amnezia است ولی آخرین push آن 2026-09-10 بوده و issues غیرفعال است؛
  awgm-box فعال است ولی تمرکز آن روتر/Entware است؛ spoofi آرشیو شده و همگام سازی upstream آن
  با تعارض PRها متوقف است (منابع: GitHub API و README هر فورک در بخش 2).
- **حدس/نیاز به تست:** از نظر «کدام فورک برای PiaConfig روی ویندوز بهتر است» نمی توان فقط با
  مستندات تصمیم گرفت. همه فورک ها باید در مقابل سرور واقعی AWG پیا تست شوند؛ به ویژه این که
  سرور پیا از چه نسخه ای از AWG (1.x/2.x/3.x) و چه مجموعه پارامتری استفاده می کند و آیا
  `header_protection_key`/`random_trailers`/I1-I5 را لازم دارد یا نه. همچنین پایداری هر فورک
  در حالت TUN روی ویندوز 10/11 و رفتار آن با DNS و default route باید در VM واقعی تست شود.

### 4.6 تطبیق با PIA AWG و معماری فعلی

- برای اتصال به سرورهای AWG پیا باید پارامترهای obfuscation ارسال شوند. outbound رسمی
  WireGuard در sing-box این پارامترها را ندارد؛ بنابراین باید از فورک دارای AWG استفاده شود
  یا PIA سرور را با WireGuard استاندارد تست کرد (نامشخص؛ نیاز به تست).
- اگر sing-box جایگزین موتور شود، باید TUN، auto_route، DNS، اتصال به API پیا، تولید کلید،
  watchdog/lease و UI دوباره طراحی شوند. اگر sing-box فقط برای bypass برنامه ها کنار موتور
  فعلی اجرا شود، دو TUN/default route/DNS وجود خواهد داشت و process_name فقط ترافیکی را
  می بیند که وارد همان TUN شود؛ ترافیک تونل فعلی PiaConfig وارد TUN دوم نمی شود مگر با
  مسیردهی/پروکسی خاص.
- برای bypass با process_name در sing-box: یک TUN با auto_route همه ترافیک سیستم را وارد
  sing-box می کند و route rules می توانند بر اساس process_name به outbound `direct` یا
  `wireguard` (یا endpoint AWG فورک) مسیردهی کنند (مستندات Route Rule و Route). این از نظر
  معماری تمیز است ولی فقط وقتی کار می کند که کل تونل توسط sing-box مدیریت شود.
- درایور TUN ویندوز احتمالا از Wintun استفاده می کند (کتابخانه sing-tun؛ نیاز به تایید در
  کد/مستندات). PiaConfig از قبل wintun.dll دارد؛ ولی دو آداپتور Wintun همزمان با دو مدیر
  مسیر/DNS مشکل ساز است.

## 5. راه مبتنی بر WFP (Windows Filtering Platform)

### 5.1 ادعاهای مستند (منبع دار)

- WFP مجموعه API و سرویس های ویندوز برای فیلتر و تغییر بسته های شبکه است و API آن شامل
  user-mode و kernel-mode است (منبع: WFP overview).
- ALE لایه های kernel-mode برای فیلتر stateful هستند و تنها لایه های WFP هستند که می توانند
  ترافیک را بر اساس هویت برنامه (نام فایل نرمال شده) و هویت کاربر فیلتر کنند (منبع:
  ALE overview). `FwpmGetAppIdFromFileName0` شناسه برنامه را از نام فایل می گیرد (منبع:
  FwpmGetAppIdFromFileName0).
- تغییر مسیر/redirect یک اتصال در WFP با callout driver در لایه های ALE انجام می شود؛
  Using Bind or Connect Redirection می گوید این امکان از ویندوز 7 به بعد برای TCP، UDP،
  Raw UDPv4 و Raw ICMP در دسترس است و برای redirect یک اتصال، driver باید writable layer data
  را تغییر دهد و از توابع FwpsAcquireWritableLayerDataPointer0/FwpsApplyModifiedLayerData0
  استفاده کند. مستندات تاکید می کند چند callout می توانند همزمان یک flow را redirect کنند و
  driver باید وضعیت redirect را بررسی کند (منبع: Using Bind or Connect Redirection).
- درایورهای callout افزونه WFP برای بازرسی عمیق، تغییر بسته، stream modification و ... هستند
  (منبع: Introduction to WFP Callout Drivers).

### 5.2 تطبیق با نیاز Bypass برنامه ها

- WFP به خودی خود مسیردهی بسته را بر اساس برنامه عوض نمی کند؛ افزودن یک filter ساده
  permit/block نمی تواند به برنامه بگوید از اینترفیس فیزیکی برود. برای bypass واقعی برنامه ها
  یا باید با callout در لایه ALE_CONNECT_REDIRECT اتصال برنامه را به یک پروکسی محلی redirect
  کرد (نیاز به proxy و مدیریت redirect records)، یا با callout و تغییر/بازتزریق بسته یا
  bind به اینترفیس فیزیکی هدایت کرد. بخشی از این کار نیازمند درایور kernel-mode و امضای درایور
  است.
- مزیت: بر اساس هویت برنامه در ALE تصمیم می گیرد و برای کاربر/برنامه خاص قابل تنظیم است؛
  اما پیچیدگی UDP/DNS و چند callout همزمان بالاست.
- محدودیت/نیاز: امضای درایور kernel-mode برای نصب روی ویندوز 10/11 (حدس/نیاز به بررسی روش
  امضا و هزینه گواهی)، نصب/حذف درایور در Setup، تست crash/BSOD روی VM واقعی، و نگهداری با
  به روزرسانی های ویندوز.

### 5.3 تداخل با Hiddify و حجم کار

- تداخل: WFP لایه مشترک با فایروال ویندوز و سایر درایورهای فیلتر دارد؛ Hiddify/sing-box
  معمولا از TUN/routes استفاده می کند و فیلتر WFP روی ترافیک قبل از مسیردهی اثر می گذارد؛
  در صورت redirect شدن ترافیک به proxy یا اینترفیس دیگر، ممکن است با TUN و DNS آن تداخل کند.
  مستندات مایکروسافت هشدار می دهد چند callout ممکن است یک flow را تغییر دهند و باید وضعیت را
  بررسی کنند؛ بنابراین تداخل با هر VPN دیگری که درایور WFP/callout دارد ممکن است (حدس).
- حجم کار: بسیار زیاد؛ PiaConfig در حال حاضر هیچ کد native/C++ یا درایوری ندارد؛ نوشتن و
  امضا و تست callout driver یک پروژه مستقل است.

## 6. جداسازی ادعاهای مستند از حدس ها و موارد نیازمند تست

### مستند و منبع دار

- WireSock: پشتیبانی S1-S4/H1-H4/Jc/Jmin/Jmax/AWG 3.x، عدم ارسال I1-I5، split tunneling
  برنامه/شبکه، حالت transparent/virtual adapter، لایسنس رایگان شخصی/PRO تجاری، شرایط
  توزیع نسخه رایگان در EULA و محدودیت های SDK (لینک های بخش 2).
- sing-box رسمی: GPL-3.0-or-later + بند نام، Route Rule با process_name/process_path،
  find_process، TUN با auto_route/strict_route/dns_mode، WireGuard outbound استاندارد بدون
  پارامتر AWG، نبود پشتیبانی AWG در upstream تا زمان بررسی (لینک های بخش 2).
- فورک های sing-box: پشتیبانی AWG1/2/3 و فیلدهای PIA در amnezia-box، sing-box-lx،
  sing-box-extended، hiddify-sing-box و awgm-box؛ آرشیو بودن و AWG 2.0 بودن spoofi؛ قالب
  config متفاوت هر فورک؛ مجوز GPL-3.0-or-later + بند نام (لینک های بخش 2 و 4).
- WFP: ALE و شناسه برنامه، نیاز به callout برای redirect، پشتیبانی TCP/UDP/Raw ICMP، هشدار
  چند callout و redirect loop (لینک های بخش 2).
- PiaConfig: ConfigBuilder کلیدهای I1-I5 و AWG 3.x را نگاشت می کند؛ Table=off و مدیریت
  مسیر/DNS در خود برنامه است (`ConfigBuilder.cs`, `ConnectionManager.cs`).

### حدس ها و موارد نیازمند تست یا بررسی حقوقی

- سازگاری WireSock با سرورهای AWG پیا در عمل (خصوصا اگر سرور به I1-I5 نیاز داشته باشد) تست
  واقعی لازم دارد؛ در این مرحله تست تونل واقعی انجام نشده است.
- سازگاری فورک های sing-box با سرور پیا در عمل تست واقعی لازم دارد؛ پارامترهای PIA از نظر نام
  به فیلدهای فورک ها نزدیک هستند اما قالب JSON، نوع Hها/timers و build flags باید در converter
  و تست واقعی بررسی شود. مشخص نیست سرور پیا به کدام نسخه AWG (1.x/2.x/3.x) یا کدام فیلدها
  وابسته است.
- این که sing-box یا فورک های آن روی ویندوز دقیقا از Wintun استفاده می کنند یا چه درایوری
  نصب می کنند در مستندات TUN بررسی شده صراحتا نیامده؛ باید در کد/مستندات sing-tun/نسخه هدف
  تایید شود.
- میزان تداخل WireSock/sing-box با Hiddify و با سایر VPNها روی ویندوز 10/11 تست واقعی دارد.
- تفسیر حقوقی EULA رایگان WireSock برای «دادن برنامه به دوستان» (مفهوم «منفعت از قرار دادن
  در محصول» و این که دوستان مشتری شرکت تجاری محسوب می شوند یا نه) و بررسی مجوز اجزای شخص
  ثالث مثل Windows Packet Filter نیاز به بررسی حقوقی/متن مجوز آن ها دارد. این سند مشاوره
  حقوقی نیست.
- مجوز خود PiaConfig و سازگاری آن با GPL-3.0 در صورت توزیع sing-box باید بررسی شود.
- نیاز به امضای درایور kernel-mode WFP و هزینه/فرآیند آن یک تخمین مهندسی است.
- حجم کار و زمان بندی تخمینی است و بر اساس تعداد فایل های فعلی PiaConfig و نبود کد native
  در آن بیان شده است.

## 7. نتیجه گیری

- برای اضافه کردن bypass برنامه ها در کوتاه ترین زمان، **WireSock** نزدیک ترین راه است چون
  split tunneling برنامه را آماده دارد و بخش بزرگی از پارامترهای AmneziaWG پیا را می شناسد؛
  اما قبل از هر پیاده سازی باید سه چیز روشن شود: (1) تست اتصال واقعی به سرور AWG پیا با
  تنظیمات فعلی PiaConfig (به ویژه I1-I5)، (2) شرایط EULA برای توزیع به دوستان و در صورت
  تجاری بودن، اجازه کتبی، (3) نحوه همزیستی با مدیریت مسیر/DNS/watchdog فعلی یا جایگزینی آن.
- برای دادن رایگان برنامه به دوستان: متن EULA رایگان WireSock توزیع تعداد نامحدود نسخه کامل
  با همراه داشتن EULA و اعلان ها و بدون فروش/قصد منفعت را مجاز می کند؛ اگر PiaConfig رایگان و
  غیرتجاری بماند و از SDK با محدودیت های آن استفاده نشود، این مسیر ظاهرا سازگار است، ولی
  تفسیر نهایی نیازمند بررسی حقوقی و بررسی مجوز درایور/اجزای شخص ثالث است.
- **sing-box** رسمی AWG ندارد، اما فورک های دارای AWG (amnezia-box، sing-box-lx،
  sing-box-extended، hiddify-sing-box، awgm-box) فیلدهای AWG 1/2/3 و تقریبا همه کلیدهای
  PiaConfig را پوشش می دهند و چند تای آن ها در دسامبر 2026 فعال هستند. اگر موتور PiaConfig
  به یکی از این فورک ها منتقل شود، سازگاری پارامتری ممکن است، اما باید converter config
  نوشته شود، اتصال واقعی به سرور پیا تست شود و تعهدات GPL-3.0 (کد منبع، اعلان، بند نام)
  رعایت شود. spoofi/sing-box-awg به دلیل آرشیو بودن و نداشتن AWG3 گزینه اصلی نیست.
- **WFP** از نظر کنترل و کیفیت ایده آل است ولی هزینه و ریسک درایور kernel-mode و امضا و تست
  آن برای این پروژه زیاد است؛ برای فاز بعد از تثبیت هسته فعلی مناسب تر است.
هیچ کدی در این مرحله پیاده سازی نشده است.
