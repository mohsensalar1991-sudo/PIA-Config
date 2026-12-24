# PROGRESS — پرونده پیشرفت پروژه PIA / AWG

> این فایل برای «ادامه دادن از نقطه‌ی قطع» است. اگر کار نیمه‌کاره ماند یا چت/اتصال قطع شد، از همین‌جا ادامه بده.
> آخرین به‌روزرسانی: ۲۰۲۶-۱۲-۲۴ ~۱۳:۳۰ (وقت محلی)

## وضعیت کلی

**روش کارآمد پیدا و پیاده شد: AmneziaWG (AWG) روی ویندوز با کانفیگ ساخته‌شده از سرورهای PIA با اکانت خود کاربر.**
- تست موفق: US-Texas (Dallas) ✅، US-California (Los Angeles) ✅، Greenland (Tasiilaq) ✅
- همه‌ی کانفیگ‌ها ساخته شد: **۲۱۵ منطقه / ۵۴۲ سرور** در `AWG\configs\` + `AWG\manifest.json|manifest.csv`

## مراحل (Checklist)

| # | کار | وضعیت | خروجی/نکته |
|---|---|---|---|
| 1 | ساخت کانفیگ برای همه‌ی سرورهای AWG | ✅ انجام شد | `tools\awg_build_all.py` (ادمین) → `AWG\configs\` (542 فایل) + `AWG\manifest.json|csv` + `AWG\build-progress.json` |
| 2 | علامت‌گذاری تست‌شده‌ها | ✅ | `TESTED` در `awg_build_all.py` + `tools\finalize_manifest.py` → `tested_ok=6`, `tested_failed=3`, بقیه null (تست‌نشده) |
| 3 | سند فنی | ✅ | `TECHNICAL-MANIFEST.md` |
| 4 | راهنمای HTML راست‌چین | ✅ | `Guide.html` |
| 5 | مرتب‌سازی پوشه‌ها | ✅ | `AWG\` (جدید) / `legacy-pia-client\` (روش قدیمی) / `GUI\` / `tools\` / `installer\` |
| 6 | پنل گرافیکی پایتون | ✅ | `PIA-GUI.cmd` → `GUI\PIA-GUI.py` + `GUI\ui.html` (سرور محلی `http://127.0.0.1:8765`) |
| 7 | README ایندکس | ✅ | `README.md` |
| 8 | تست نهایی GUI + اتصال پایدار | ✅ (۱۲:۵۰) | `POST /api/connect us_south_west` → «اتصال برقرار شد» (تونل `us_south_west-181_214_93_24` RUNNING، IP 181.214.93.146 — Dallas, Texas, US)؛ `POST /api/disconnect` → تونل حذف و اینترنت عادی برگشت؛ اتصال مجدد → موفق؛ google=200. اصلاحات: کش ۸ ثانیه‌ای `ip_info` + fallback به ipinfo + انتظار بیشتر برای هندشیک. |
| 9 | پاسخ پرسش‌ها (سشن PIA / انقضا / گیت‌هاب) | ✅ | بخش ۸ سند فنی |
| 10 | مخزن خصوصی GitHub | ✅ (۱۳:۳۰) | `mohsensalar1991-sudo/PIA-Config` (private) — کدها/اسناد/اسکریپت‌ها آپلود شد؛ تگ `v1.0.0` + GitHub Release |
| 11 | اصلاح فلش‌زدن CMD (چون پنل هر ۵ ثانیه sc.exe/piactl اجرا می‌کرد) | ✅ (۱۳:۰۵) | `creationflags=CREATE_NO_WINDOW` در `GUI\PIA-GUI.py` |

## وضعیت لحظه‌ی قطع (بررسی در ۱۲:۴۵)

- سرویس تونل `AmneziaWGTunnel$*`: وجود نداشت (قطع/حذف شده) — اینترنت معمولی برقرار بود (google 200).
- پنل `PIA-GUI.py`: اجرا نبود → دوباره `PIA-GUI.cmd` اجرا شد (UAC).
- `ip-api.com` از اینترنت مستقیم گاهی تایم‌اوت می‌دهد؛ در `ip_info()` fallback به `https://ipinfo.io/json` اضافه شد.
- در `do_connect()` زمان انتظار قبل از چک IP از ۵ به ۶+۲+۲ ثانیه (۴ تلاش) افزایش یافت.

## قدم بعدی (اگر مجدد قطع شدید)

1. `Get-Service | ? { $_.Name -like 'AmneziaWGTunnel*' }` → اگر نبود، یعنی تونل قطع است.
2. `pythonw.exe GUI\PIA-GUI.py` (یا `PIA-GUI.cmd`) → UAC → پنل باز می‌شود.
3. در پنل: دکمه‌ی «اتصال سریع: تگزاس» یا ردیف `us_south_west` ← «اتصال».
4. تأیید: `curl http://ip-api.com/json` → باید `"country":"United States"` بدهد؛ یا `awg.exe show` → `transfer: ... received`.
5. اگر کانفیگ‌ها کار نکردند: `python tools\awg_build_all.py --force --workers 16` (ادمین).
6. بعد از ویندوز جدید: `Setup.cmd` را اجرا کنید (AmneziaWG + کانفیگ‌ها + presets).

## فایل‌های کلیدی

- پنل: `PIA-GUI.cmd` · `GUI\PIA-GUI.py` · `GUI\ui.html`
- اتصال سریع: `AWG-US-Texas.cmd` · `AWG-US-California.cmd` · `AWG-Greenland.cmd` · `AWG-Disconnect.cmd`
- موتور: `scripts\AWG-Connect.ps1` · `scripts\AWG-Disconnect.ps1`
- کانفیگ‌ها: `AWG\presets\*.conf` (تست‌شده) · `AWG\configs\*.conf` (۵۴۲)
- فهرست: `AWG\manifest.json` · `AWG\manifest.csv`
- ابزار ساخت: `tools\awg_build_all.py` · `tools\finalize_manifest.py`
- نصب‌کننده AWG: `installer\amneziawg-amd64-3.1.0.msi` (SHA-256: A1B48EA8699CD347832A3691D832004574EF8AD65BCF887611AC8ACB99B7DE8B)
- سند فنی: `docs\TECHNICAL-MANIFEST.md` · راهنما: `docs\Guide.html` · ایندکس: `README.md`

## اصلاح (۱۲:۵۵–۱۳:۰۵) — فلش‌زدن پنجره‌ی CMD

- نشانه: پنجره‌ی CMD لحظه‌ای مرتب باز/بسته می‌شد.
- علت: پنل `PIA-GUI.py` (که با `pythonw` بدون کنسول اجرا می‌شود) برای `/api/status` هر ۵ ثانیه `sc.exe query ...` و `piactl.exe` را با `subprocess.run` بدون محدودیت پنجره اجرا می‌کرد → ویندوز برای هر کدام یک کنسول جدید (conhost) باز می‌کرد (فلش).
- رفع: در `GUI\PIA-GUI.py` مقدار `NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)` اضافه شد و به تمام `subprocess.run/Popen`ها `creationflags=NO_WINDOW` داده شد. پنل quit و با نسخه‌ی جدید ری‌استارت شد؛ تست: در ۱۴ ثانیه پولینگ، هیچ `conhost` جدیدی ساخته نشد.

## قواعد کلیدی (خلاصه)

- کانفیگ AWG = یک `add-awg-key` روی `https://<ip>:1338/add-awg-key?pubkey=...&pt=<token>`؛ توکن در `data\account.json` (ادمین).
- نام تونل = نام فایل conf → سرویس `AmneziaWGTunnel$<name>`.
- یک تونل هم‌زمان؛ قبل از اتصال جدید، قبلی حذف می‌شود. PIA هم‌زمان وصل نشود.
- فایل‌های `.conf` کلید خصوصی دارند؛ عمومی نشوند.
- توکن GitHub متصل (Composio) اسکوپ `workflow` ندارد → فایل‌های `.github/workflows/*` را نمی‌شود با API نوشت؛ قالب‌ها در `docs\github-workflows\` هستند.



## به‌روزرسانی نهایی — v1.1.0 (2026-12-24)

- ممیزی کامل مخزن انجام و همه‌ی یافته‌ها (۱ تا ۱۳) رفع شد: تشخیص واقعی اتصال (هندشیک + IP)، امنیت پنل (توکن/Origin/Host)، pin گواهی TLS، HTTPS برای IP، مسیرهای قابل‌حمل، `.gitignore` کامل، retry-failed و پاک‌سازی conf، بکاپ ریست PIA، `list_tunnels` مستقل از زبان، `esc()` در UI، تست‌های آفلاین و فعال‌سازی CI/Release.
- روت مخزن تمیز شد: فقط `.cmd`ها + README/LICENSE/AGENTS/VERSION در روت؛ موتورهای PowerShell در `scripts\` و مستندات در `docs\`.
- نسخه‌ی پایدار `v1.1.0` منتشر شد؛ `main` از طریق شاخه‌های `dev/*` فیوست‌فوروارد شد، تگ `v1.1.0` + GitHub Release ساخته شد و برنچ پشتیبان `stable/v1.1.0` ایجاد شد. `v1.0.0` و `stable/v1.0.0` دست‌نخورده ماندند.
