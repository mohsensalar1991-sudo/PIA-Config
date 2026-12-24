# PIA-Config

ابزار و مستندات اتصال به **PIA VPN** روی ویندوز با روش **AmneziaWG (AWG)** — با همان اکانت PIA و بدون نیاز به باز بودن برنامه PIA.

- مخزن: `https://github.com/mohsensalar1991-sudo/PIA-Config` (خصوصی)
- نسخه: **1.1.0** (فایل `VERSION`) · تاریخچه: [docs/CHANGELOG.md](docs/CHANGELOG.md)
- زبان: Python 3.12 (فقط stdlib) + PowerShell + `.cmd` · پلتفرم: Windows 10/11 x64
- وضعیت: ✅ کار می‌کند — تست موفق US-Texas (Dallas)، US-California (Los Angeles)، Greenland (Tasiilaq)

---

## شروع سریع (ویندوز جدید)

1. **PIA را نصب و یک بار لاگین کنید** (توکن اکانت در `C:\Program Files\Private Internet Access\data\account.json` ذخیره می‌شود).
2. `Setup.cmd` را دابل‌کلیک کنید (UAC → Yes): نصب‌کننده AmneziaWG را نصب/دانلود می‌کند، کانفیگ‌های همه‌ی مناطق را می‌سازد و presets را آماده می‌کند.
3. `PIA-GUI.cmd` را دابل‌کلیک کنید: پنل فارسی در `http://127.0.0.1:8765` باز می‌شود → منطقه را انتخاب کنید → **اتصال**.

بدون پنل: `AWG-US-Texas.cmd` · `AWG-US-California.cmd` · `AWG-Greenland.cmd` · `AWG-Disconnect.cmd`

> ⚠️ فایل‌های `.conf` (کلید خصوصی) و `account.json` هرگز در گیت ذخیره نمی‌شوند — [docs/SECURITY.md](docs/SECURITY.md) و `.gitignore`.

## مستندات

همهٔ مستندات در پوشهٔ `docs/` هستند:

| فایل | برای چه کسی |
|---|---|
| [docs/Guide.html](docs/Guide.html) | راهنمای کاربر (فارسی، راست‌چین، بخش‌بندی‌شده: چه بکنم / چه نکنم) |
| [docs/TECHNICAL-MANIFEST.md](docs/TECHNICAL-MANIFEST.md) | سند فنی کامل — برای ایجنت بعدی یا بازسازی از صفر |
| [docs/PROGRESS.md](docs/PROGRESS.md) | چک‌پوینت مرحله‌به‌مرحله‌ی کارها |
| [docs/CHANGELOG.md](docs/CHANGELOG.md) | تاریخچه‌ی نسخه‌ها |
| [docs/SECURITY.md](docs/SECURITY.md) | قواعد امنیتی و مدیریت کلیدها |
| [docs/DEVELOPMENT_WORKFLOW.md](docs/DEVELOPMENT_WORKFLOW.md) | سیاست دائمی توسعه، بکاپ، برنچ‌ها و انتشار (برای ایجنت/توسعه‌دهنده) |

## ساختار مخزن

روت مخزن فقط فایل‌های اجرایی (`.cmd`) و فایل‌های اصلی مخزن (README / LICENSE / AGENTS / VERSION) را دارد؛ بقیه در پوشه‌ها هستند:

```
PIA-Config/
├─ Setup.cmd                       نصب و راه‌اندازی خودکار روی ویندوز جدید
├─ PIA-GUI.cmd                     اجرای پنل گرافیکی (سرور محلی 127.0.0.1:8765؛ خودش UAC می‌گیرد)
├─ AWG-US-Texas.cmd / AWG-US-California.cmd / AWG-Greenland.cmd / AWG-Disconnect.cmd
├─ README.md · LICENSE · AGENTS.md · VERSION · .gitignore · .gitattributes
├─ scripts\                        موتورهای PowerShell: Setup-AWG.ps1 · AWG-Connect.ps1 · AWG-Disconnect.ps1 · Start-PIA-GUI.ps1
├─ docs\                           Guide.html · TECHNICAL-MANIFEST.md · PROGRESS.md · CHANGELOG.md · SECURITY.md · DEVELOPMENT_WORKFLOW.md · github-workflows\
├─ GUI\                            PIA-GUI.py · ui.html
├─ AWG\                            example.conf.template + configs\README.md + presets\README.md (کانفیگ‌ها در گیت نیستند)
├─ tools\                          awg_build_all.py · finalize_manifest.py · test_awg_build_all.py
├─ installer\                      README.md + SHA256SUMS.txt (نصب‌کنندهٔ AmneziaWG 3.1.0)
├─ legacy-pia-client\              روش قدیمی (PIA client + Shadowsocks) + ریست PIA
└─ .github\workflows\              ci.yml · release.yml (فعال)
```

## نسخه‌بندی، ریلیز و برگشت به نسخه‌ی قبل

- **نسخه‌بندی معنایی** (`MAJOR.MINOR.PATCH`): فایل `VERSION` + تگ git با پیشوند `v` (مثل `v1.0.0`) + GitHub Release.
- **ساخت ریلیز جدید:** نسخه را در `VERSION` و `docs/CHANGELOG.md` به‌روز کنید و تگ `vX.Y.Z` را push کنید؛
  ورک‌فلو `release.yml` خودش زیپ سورس (بدون `.conf`) را به Release ضمیمه می‌کند.
  (از API گیت‌هاب هم می‌شود: ایجاد Release با `tag_name=vX.Y.Z` روی `main`.)
- **برگشت به نسخه‌ی قبل:**
  - در گیت: `git checkout v1.0.0` (یا `git reset --hard v1.0.0` / `git revert <commit>`),
  - یا از صفحه‌ی Releases همان نسخه را دانلود کنید: `Source code (zip)`.
- **فایل‌های محرمانه در تاریخچه نیستند؛** بعد از checkout/دانلود کافی است `Setup.cmd` را اجرا کنید تا کانفیگ‌ها دوباره ساخته شوند.

## چرا AWG؟

کلاینت PIA ویندوز 3.8.0 نسخه‌ی ساده‌ی WireGuard-NT دارد و AmneziaWG ندارد؛ روی این اینترنت WireGuard/OpenVPN ساده بلاک‌اند و
OpenVPN روی Shadowsocks هم ناپایدار بود. اما سرورهای PIA در ۲۱۵ منطقه سرور AWG روی UDP/1338 دارند و با توکن اکانت
می‌شود از `https://<server>:1338/add-awg-key` کلید و پارامترهای مبهم‌سازی گرفت → کلاینت رسمی AmneziaWG ویندوز 3.1.0 → اتصال پایدار.

## امنیت

- `.conf`ها کلید خصوصی دارند؛ در گیت نیستند و باید در `AWG\configs\` و `AWG\presets\` محلی بمانند.
- `account.json` (توکن PIA) بیرون از مخزن است و هرگز کپی نشود.
- گواهی TLS سرورهای PIA (self-signed) در `awg_build_all.py` بدون verify زنجیره است، اما fingerprint گواهی هر سرور در `AWG\cert-pins.json` pin و قبل از ارسال توکن چک می‌شود؛ فقط کلید عمومی تازه + توکن ارسال می‌شود.
