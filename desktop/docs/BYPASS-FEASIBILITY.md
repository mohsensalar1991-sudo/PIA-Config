# گزارش امکان سنجی Bypass برنامه ها (WireSock، sing-box، WFP)

این سند فقط تحقیق و امکان سنجی است؛ هیچ کدی پیاده سازی نشده است. هدف بررسی سه راه برای
عبور دادن انتخابی برنامه ها از تونل (یا خارج کردن آن ها از تونل) در PiaConfig روی ویندوز است.
تاریخ بررسی: 2026-12. همه ادعاهای دارای منبع با لینک مشخص شده اند و حدس ها جداگانه آمده اند.

## 1. خلاصه اجرایی

| معیار | WireSock Secure Connect | sing-box با TUN و process_name | راه مبتنی بر WFP |
|---|---|---|---|
| سازگاری با سرورهای AWG پیا | خوب در حد مستندات: S1-S4، H1-H4، Jc/Jmin/Jmax و تنظیمات AWG 3.x پشتیبانی می شوند؛ I1-I5 پذیرفته ولی ارسال نمی شوند. تست واقعی با سرور پیا لازم است. | نامشخص/احتمالا ضعیف: outbound رسمی WireGuard در مستندات فقط WireGuard استاندارد است و پارامترهای AmneziaWG را ندارد. | به موتور تونل فعلی وابسته است؛ خود WFP تونل نمی سازد. |
| مجوز توزیع | نرم افزار اختصاصی (closed source)؛ رایگان فقط برای استفاده شخصی/آموزشی/غیرانتفاعی، نسخه PRO تجاری per-seat. توزیع داخل Setup.exe نیاز به بررسی EULA و احتمالا لایسنس تجاری دارد. | GPL-3.0 (با بند نام/وابستگی)؛ توزیع باینری تغییر یافته تعهدات کد منبع دارد. | کد خودمان؛ اما نیاز به درایور kernel-mode امضا شده دارد. |
| درایور | Windows Packet Filter (درایور شخص ثالث NT Kernel) + BoringTun؛ نصب درایور لازم است (مستندات می گوید built on Windows Packet Filter). | TUN با Wintun (نیاز به تایید مستندات رسمی؛ کتابخانه sing-tun برای ویندوز است)؛ نیاز به Administrator. | درایور WFP callout در kernel-mode؛ امضای درایور و نصب سرویس. |
| تداخل با Hiddify | متوسط تا زیاد: Hiddify از TUN/default route استفاده می کند؛ WireSock در حالت transparent با درایور بسته ها را می گیرد یا در حالت virtual adapter آداپتور می سازد؛ هر دو default route را مدیریت کنند تداخل مسیر/DNS محتمل است. | زیاد در صورت جایگزینی موتور: دو TUN و دو مدیریت مسیر/DNS؛ Hiddify هم مبتنی بر sing-box است (حدس/نیاز به تایید) و process_name فقط ترافیک عبوری از همان نمونه sing-box را می بیند. | متوسط/زیاد: چند callout می توانند همزمان یک flow را redirect کنند و مستندات مایکروسافت صراحتا هشدار می دهد؛ WFP با فایروال های دیگر هم لایه مشترک دارد. |
| حجم کار | متوسط: جایگزینی یا همزیستی با موتور تونل، تولید کانفیگ، مدیریت مسیر/DNS و تست AWG؛ اما split tunneling آماده است. | زیاد: بازنویسی موتور یا پروکسی محلی؛ ناسازگاری احتمالی AWG؛ تعهدات GPL. | بسیار زیاد: درایور C/C++، callout، امضا، تست کرنل و تست روی VM واقعی. |
| توصیه | بهترین گزینه میان مدت برای تست عملی، مشروط به بررسی لایسنس و تست I1-I5. | فقط اگر پشتیبانی AWG در sing-box یا fork آن تایید شود و حاضر به تعویض موتور باشیم. | برای فاز بعدی و نه کوتاه مدت. |

## 2. منابع بررسی شده

- WireSock Secure Connect (صفحه رسمی): <https://wiresock.net/>
- WireSock Network Settings (split tunneling و DPI): <https://wiresock.net/documentation/wiresock-secure-connect/network-settings.html>
- WireSock Connection Profiles: <https://wiresock.net/documentation/wiresock-secure-connect/connection-profiles.html>
- WireSock Advanced Parameters: <https://wiresock.net/documentation/wiresock-secure-connect/advanced-parameters.html>
- WireSock Licensing: <https://wiresock.net/wiresock-secure-connect/licensing>
- sing-box README و مجوز GPL-3.0: <https://github.com/SagerNet/sing-box>
- sing-box Route Rule (process_name/process_path): <https://sing-box.sagernet.org/en/docs/configuration/route/rule/>
- sing-box Route (find_process): <https://sing-box.sagernet.org/en/docs/configuration/route/>
- sing-box WireGuard outbound: <https://sing-box.sagernet.org/en/docs/configuration/outbound/wireguard/>
- sing-box Tun inbound: <https://sing-box.sagernet.org/en/docs/configuration/inbound/tun/>
- sing-tun (کتابخانه TUN): <https://github.com/SagerNet/sing-tun>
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
- لایسنس: رایگان برای استفاده شخصی/آموزشی/غیرانتفاعی؛ PRO تجاری per-seat با اشتراک پشتیبانی و
  به روزرسانی؛ فایل لایسنس امضاشده offline (منبع: licensing). EULA رایگان و PRO لینک شده است
  ولی متن کامل آن در این بررسی خوانده نشده است.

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

### 3.3 مجوز، درایور، تداخل و حجم کار

- توزیع: اگر PiaConfig رایگان/تجاری توزیع شود، استفاده از نسخه رایگان WireSock که فقط برای
  استفاده شخصی/آموزشی/غیرانتفاعی است ممکن است کافی نباشد؛ باید متن EULA و امکان توزیع مجدد
  CLI/SDK بررسی شود. درایور Windows Packet Filter مجوز و شرایط توزیع جدا دارد (نیاز به بررسی
  سایت NT Kernel و THIRDPARTY).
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

## 4. sing-box با TUN و process_name

### 4.1 ادعاهای مستند (منبع دار)

- مجوز GPL-3.0 (به علاوه بند عدم استفاده از نام/وابستگی) (منبع: README در GitHub).
- outbound از نوع WireGuard در مستندات رسمی فقط WireGuard استاندارد را توصیف می کند:
  server/server_port، private_key، peer_public_key، pre_shared_key، peers، allowed_ips،
  reserved، workers، mtu، network (منبع: outbound/wireguard). در این صفحه پارامتری برای
  AmneziaWG (Jc/Jmin/Jmax، S1-S4، H1-H4، HeaderProtectionKey و غیره) دیده نمی شود.
- Route Rule شامل فیلدهای `process_name`، `process_path`، `process_path_regex` است (منبع:
  configuration/route/rule). در Route، `find_process` جستجوی مسیر پردازش را فعال می کند و
  مستندات می گوید در صورت وجود قوانین process_name/process_path خودکار فعال می شود (منبع:
  configuration/route).
- TUN inbound گزینه های interface_name، address، mtu، auto_route، dns_mode (disabled/native/hijack)،
  strict_route، route_address، route_exclude_address، include/exclude_interface را دارد؛
  `auto_redirect` مخصوص Linux است و در Windows اعمال نمی شود (منبع: inbound/tun). در مستندات
  Windows آمده strict_route از نشت DNS ناشی از رفتار multihomed ویندوز جلوگیری می کند و
  DNS روی پورت 53 اینترفیس های غیر TUN را می بندد (منبع: inbound/tun).
- برای TUN روی ویندوز نیاز به دسترسی Administrator و یک آداپتور TUN است؛ کتابخانه sing-tun برای
  Linux/Windows/macOS/iOS معرفی شده (منبع: sing-tun README). نام درایور (Wintun) در صفحه TUN
  صراحتا نیامده است.

### 4.2 تطبیق با PIA AWG و معماری فعلی

- برای اتصال به سرورهای AWG پیا باید پارامترهای obfuscation ارسال شوند. outbound رسمی
  WireGuard در sing-box (طبق مستندات) این پارامترها را ندارد؛ بنابراین یا باید fork/نسخه
  دارای پشتیبانی AmneziaWG استفاده شود، یا PIA سرور را با WireGuard استاندارد تست کرد (فعلا
  نامشخص؛ نیاز به تست). این مهم ترین ریسک سازگاری است.
- اگر sing-box جایگزین موتور شود، باید TUN، auto_route، DNS، اتصال به API پیا، تولید کلید،
  watchdog/lease و UI دوباره طراحی شوند. اگر sing-box فقط برای bypass برنامه ها کنار موتور
  فعلی اجرا شود، دو TUN/default route/DNS وجود خواهد داشت و process_name فقط ترافیکی را
  می بیند که وارد همان TUN شود؛ ترافیک تونل فعلی PiaConfig وارد TUN دوم نمی شود مگر با
  مسیردهی/پروکسی خاص.
- برای bypass با process_name در sing-box: یک TUN با auto_route همه ترافیک سیستم را وارد
  sing-box می کند و route rules می توانند بر اساس process_name به outbound `direct` یا
  `wireguard` مسیردهی کنند (مستندات Route Rule و Route). این از نظر معماری تمیز است ولی فقط
  وقتی کار می کند که کل تونل توسط sing-box مدیریت شود.

### 4.3 مجوز، درایور، تداخل و حجم کار

- GPL-3.0: توزیع باینری sing-box در Setup.exe نیاز به ارائه کد منبع متناظر، متن مجوز و
  اطلاع رسانی تغییرات دارد و نباید نام PiaConfig را وابسته به SagerNet نشان داد (منبع:
  README). این تعهدات باید با لایسنس خود PiaConfig هماهنگ شود.
- درایور: TUN ویندوز احتمالا از Wintun استفاده می کند (کتابخانه sing-tun؛ نیاز به تایید در
  کد/مستندات). PiaConfig از قبل wintun.dll دارد؛ ولی دو آداپتور Wintun همزمان با دو مدیر
  مسیر/DNS مشکل ساز است.
- تداخل با Hiddify: Hiddify هم هسته sing-box را استفاده می کند (عمومی/نیاز به تایید نسخه)؛
  همزمانی دو نمونه sing-box/TUN با auto_route تداخل جدی مسیر و DNS دارد. WFP/فیلترهای دیگر هم
  ممکن است روی ترافیک خارج از TUN اثر بگذارند.
- حجم کار: زیاد (تعویض موتور) یا متوسط به بالا با ریسک سازگاری AWG.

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
  برنامه/شبکه، حالت transparent/virtual adapter، لایسنس رایگان شخصی/PRO تجاری (لینک های بخش 2).
- sing-box: GPL-3.0، Route Rule با process_name/process_path، find_process، TUN با auto_route/
  strict_route/dns_mode، WireGuard outbound استاندارد بدون پارامتر AWG (لینک های بخش 2).
- WFP: ALE و شناسه برنامه، نیاز به callout برای redirect، پشتیبانی TCP/UDP/Raw ICMP، هشدار
  چند callout و redirect loop (لینک های بخش 2).
- PiaConfig: ConfigBuilder کلیدهای I1-I5 و AWG 3.x را نگاشت می کند؛ Table=off و مدیریت
  مسیر/DNS در خود برنامه است (`ConfigBuilder.cs`, `ConnectionManager.cs`).

### حدس ها و موارد نیازمند تست یا بررسی حقوقی

- سازگاری WireSock با سرورهای AWG پیا در عمل (خصوصا اگر سرور به I1-I5 نیاز داشته باشد) تست
  واقعی لازم دارد؛ در این مرحله تست تونل واقعی انجام نشده است.
- میزان تداخل WireSock/sing-box با Hiddify و با سایر VPNها روی ویندوز 10/11 تست واقعی دارد.
- این که sing-box روی ویندوز دقیقا از Wintun استفاده می کند یا چه درایوری نصب می کند در
  مستندات TUN بررسی شده صراحتا نیامده؛ باید در کد/مستندات sing-tun/نسخه هدف تایید شود.
- امکان توزیع مجدد CLI/SDK رایگان WireSock داخل Setup.exe و شرایط لایسنس درایور Windows Packet
  Filter باید در EULA و وب سایت NT Kernel بررسی شود؛ در این سند متن EULA خوانده نشده است.
- نیاز به امضای درایور kernel-mode WFP و هزینه/فرآیند آن یک تخمین مهندسی است.
- GPL بودن Hiddify و استفاده آن از sing-box در این سند از دانش عمومی/حدس است و باید با
  مخزن Hiddify تایید شود.
- حجم کار و زمان بندی تخمینی است و بر اساس تعداد فایل های فعلی PiaConfig و نبود کد native
  در آن بیان شده است.

## 7. نتیجه گیری

- برای اضافه کردن bypass برنامه ها در کوتاه ترین زمان، **WireSock** نزدیک ترین راه است چون
  split tunneling برنامه را آماده دارد و بخش بزرگی از پارامترهای AmneziaWG پیا را می شناسد؛
  اما قبل از هر پیاده سازی باید سه چیز روشن شود: (1) تست اتصال واقعی به سرور AWG پیا با
  تنظیمات فعلی PiaConfig (به ویژه I1-I5)، (2) لایسنس توزیع و درایور، (3) نحوه همزیستی با
  مدیریت مسیر/DNS/watchdog فعلی یا جایگزینی آن.
- **sing-box** فقط در صورتی منطقی است که یا پشتیبانی AmneziaWG در آن/فورک آن تایید شود و
  موتور PiaConfig به کلی عوض شود، یا از آن به عنوان هسته ای برای بازنویسی آینده استفاده شود؛
  در غیر این صورت سازگاری با AWG پیا ریسک اصلی است.
- **WFP** از نظر کنترل و کیفیت ایده آل است ولی هزینه و ریسک درایور kernel-mode و امضا و تست
  آن برای این پروژه زیاد است؛ برای فاز بعد از تثبیت هسته فعلی مناسب تر است.
هیچ کدی در این مرحله پیاده سازی نشده است.
