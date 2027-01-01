# گزارش باگ ارتقای UAC ابزار به روزرسانی (`Update-PiaConfig.cmd`)

- تاریخ: ۲۰۲۷-۰۱-۰۱
- نسخه مبنا: `2.3.0` (`176dead`)، شاخه `dev/desktop-app` (پایه گزارش: `42bde5f`)
- گزارش از: ایجنت دسکتاپ (تست روی ویندوز واقعی)
- اصلاح در: کامیت `fix: elevate hot update directly and wait for adapter cleanup` همین شاخه؛ گزارش
  تحویل `2.3.1` شامل کامیت/CI/هش است.

## نشانه و بازتولید

- اجرای `Update-PiaConfig.cmd` با drag & drop یا آرگومان zip از مسیری که فاصله دارد، در حالت
  غیرادمین: پنجره ارتقا باز می شد ولی مسیر zip به اسکریپت نمی رسید، پنجره اول سریع بسته می شد و
  به روزرسانی اعمال نمی شد.
- در ابزار قدیمی محلی (پوشه ابزار نسخه `2026-12-31` که با `Setup.exe` به روز نمی شود) اجرا بدون
  `-ZipPath` بود و `hot-update.log` خط `zip path is missing` (خروج 5) داشت.
- در نسخه مخزن، لاگ فقط `elevation requested: cmd=...` داشت و به `package validated` نمی رسید؛
  اجرای مستقیم با دسترسی Administrator موفق بود (`package validated ... changed=0`).
- کاوش روی ویندوز واقعی نشان داد در batch ارتقایافته با `Start-Process -Verb RunAs`، مقدار `%1`
  در اولین فاصله بریده می شود (مثلا `%1 = E:\My` در حالی که `%*` کل رشته را دارد).

## علت

- ارتقای خود فایل `.cmd` با `Start-Process -Verb RunAs` (ShellExecute) آرگومان های batch را خراب
  می کند؛ وقتی مسیر zip فاصله دارد، batch ارتقایافته مسیر بریده یا خالی می بیند.

## اصلاح

- `Invoke-ElevationRequest` در `desktop/tools/Update-PiaConfig.ps1` اکنون `powershell.exe` را
  مستقیما ارتقا می دهد (نه `.cmd`):
  `Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoExit -NoProfile -ExecutionPolicy Bypass -File "<ps1>" -ZipPath "<zip>"'`
  با quoting امن مسیرها؛ `-NoExit` باعث می ماند در خطا پنجره باز بماند. مسیر اسکریپت از کنار
  `-CmdPath` یا در نبود آن از `$PSCommandPath` خوانده می شود.
- `Stop-TunnelIfNeeded`: اگر `disconnect` با خروج 0 تمام شود ولی منابع تونل (مثل آداپتور) هنوز
  دیده شوند، تا حدود ۵ ثانیه (۱۰ بار هر ۵۰۰ms) دوباره بررسی می کند و بعد خطای خروج 4 می دهد؛
  این رفع رقابت حذف ناهم زمان آداپتور است (`remaining=adapter:PIAConfigTunnel` دیده شده بود).
- `Update-PiaConfig.cmd`: اگر آرگومانی داده نشود و فایل `PiaConfig-HotUpdate.zip` کنار cmd باشد،
  همان به عنوان zip پیش فرض استفاده می شود.
- تست CI `desktop/tools/test-update-cmd.ps1` با سناریوهای جدید: zip پیش فرض کنار cmd و بررسی
  mock `Start-Process` که `powershell.exe` با `RunAs`، `-NoExit`، `-File` و `-ZipPath` با مسیرهای
  دارای فاصله و `'` فراخوانی شود.

## تست گزارش شده توسط ایجنت دسکتاپ روی ویندوز واقعی

- با اصلاح بالا و drag & drop بسته رسمی `2.3.0` از مسیر دارای فاصله، ارتقای `2.2.0` به `2.3.0`
  در حدود ۶ ثانیه انجام شد؛ هش فایل های نصب با manifest مطابقت داشت،
  `hot-update-state` روی `2.3.0`/`176dead2` ثبت شد و پشتیبان در
  `hot-update-backup\2.3.0-20270101-135953869` ساخته شد.

## یادداشت های تکمیلی

- پوشه ابزار کنار نصب کاربر قدیمی است و `Setup.exe` آن را به روز نمی کند؛ پیش از تست باید ابزار
  همین کامیت جایگزین شود (در `docs/testing/PLAN-2.3.1.md` ثبت شده است).
- تست واقعی بسته نهایی `2.3.1` (UAC، drag & drop، لغو UAC، صبر حذف آداپتور و Hot Update
  2.3.0→2.3.1) هنوز اجرا نشده و در `docs/testing/PLAN-2.3.1.md` آمده است؛ تست های CI فقط شاخه
  های ابزار و mock `Start-Process` را پوشش می دهند و UAC واقعی را اجرا نمی کنند.
