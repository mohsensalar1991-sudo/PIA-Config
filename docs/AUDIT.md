# بازرسی فایل ها و پوشه های اضافه یا مشکوک

این سند فقط بازرسی است؛ هیچ فایلی در این مرحله جابه جا، حذف یا تغییر داده نشد. شواهد از
`search_files` روی ارجاع ها، workflowها، `desktop/THIRDPARTY.md` و خواندن فایل ها آمده است.

ستون «پیشنهاد»: بماند / جابه جا (در آینده با اجازه مالک) / حذف (پیشنهاد، اجرا نشده) / نامطمئن.

## جدول بازرسی

| مسیر | کاربرد | ارجاع ها (build/workflow/code) | پیشنهاد | شواهد و نکته |
|---|---|---|---|---|
| `desktop/phase0/` | ابزار امکان سنجی و نتایج اولیه | `phase0.yml`، `phase0-verify.yml`، `desktop-setup-build.yml`، `setup-integration.yml`، `phase1.yml` | بماند | `prepare_binaries.ps1` در ساخت نصب و phase1 استفاده می شود؛ `ca.rsa.4096.crt` در `PiaConfig.csproj` و تست ها Copy می شود؛ `watchdog.ps1` در تست های phase1 و setup-integration استفاده می شود. |
| `desktop/phase0/prepare_binaries.ps1` | ساخت `tunnel.dll` و دانلود باینری های ثابت با هش | `desktop-setup-build.yml`، `setup-integration.yml`، `phase1.yml`، `setup/build-setup.ps1` (هش ها) | بماند | `THIRDPARTY.md` و README به آن ارجاع می دهند. |
| `desktop/phase0/ca.rsa.4096.crt` | گواهی CA پیا | `PiaConfig.csproj` (Link/Copy)، `PiaConfig.Tests.csproj`، `build-setup.ps1` (بررسی هش) | بماند | تنها منبع CA همراه برنامه است. |
| `desktop/phase0/TunnelStub.cs` | stub تست experiment2 | `prepare_binaries.ps1` خط 111 آن را با csc می سازد | بماند | فقط build-time فاز 0؛ در برنامه استفاده نمی شود. |
| `desktop/phase0/experiment1.py`، `experiment2.ps1`، `experiment3.ps1`، `compose_report.py`، `read_tunnel_log.py` | آزمایش های Phase 0 و گزارش | `phase0.yml` | بماند | اجرای `phase0.yml` نیازمند رازهای `PIA_USER/PIA_PASS` است که حذف شده اند؛ فعلا اجرا نمی شود. |
| `desktop/phase0/verify-phase0.ps1`، `compose_recovery_report.py` | تایید بازیابی/watchdog/lease بدون رمز | `phase0-verify.yml` | بماند | گزارش `PHASE0-RECOVERY-REPORT.md` از آن ساخته شده و بخشی از موارد BLOCKED است. |
| `desktop/phase0/run-trigger.txt`، `verify-trigger.txt` | ماشه اجرای workflow | `phase0.yml`، `phase0-verify.yml` (paths) | بماند | عمدا محتوای ماشه هستند. |
| `desktop/phase0/README.md`، `PHASE0.1-DESIGN-FA.md`، `WATCHDOG-DESIGN.md`، `STATE-SCHEMA.md` | اسناد طراحی/طرح | `desktop/README.md`، `phase0/README.md` و اسناد دیگر به آن ها ارجاع می دهند؛ build/workflow استفاده نمی کند | جابه جا (در آینده به `docs/history` یا `desktop/docs/archive`) | `WATCHDOG-DESIGN.md` خودش می گوید جایگزین جزئی شده است. |
| `desktop/phase0/PHASE0.2C-DESIGN.md` | طرح طراحی/تست Phase 0.2C (0.7.0) | هیچ ارجاع build/workflow ندارد؛ سه گزارش UI-FIX می گویند untracked بوده | بماند (کپی در `docs/history` ثبت شد) | محتوای حساس بررسی شد: رمز/توکن/مسیر شخصی ندارد؛ فقط نام `secrets.PIA_USER/PIA_PASS` و ساختار تست دارد. نسخه اصلی هنوز untracked است؛ تصمیم درباره حذف/نگه داشتن بعدی با مالک. |
| `desktop/phase0/results/PHASE0-REPORT.md`، `phase0-results.json` | نتیجه قدیمی Phase 0 | `phase0.yml` در `desktop/phase0/results` commit می کند | بماند (آرشیو تاریخی) | مدرک نسخه فعلی نیست؛ فقط تاریخچه است. |
| `desktop/phase0/results/PHASE0-RECOVERY-REPORT.md`، `phase0-recovery.json` | گزارش تایید بازیابی 0.8.0 | `phase0-verify.yml` | بماند | توسط workflow تولید و commit می شود؛ تاریخ 0.8.0 و دارای موارد BLOCKED. |
| `desktop/phase1/` | تست یکپارچه تونل واقعی و نتایج | `phase1.yml`، `desktop-setup-build.yml` (paths) | بماند | نیازمند رازها؛ اجرای فعلی ندارد. |
| `desktop/phase1/integration-test.ps1`، `compose_report.py` | اجرای 20 چرخه اتصال/قطع و گزارش | `phase1.yml` | بماند | تست واقعی است و جایگزین دیگری ندارد. |
| `desktop/phase1/run-trigger.txt` | ماشه | `phase1.yml` | بماند | — |
| `desktop/phase1/results/PHASE1-REPORT.md`، `phase1-results.json` | نتیجه تاریخی Phase 1 | `phase1.yml`، `THIRDPARTY.md` | بماند (آرشیو) | مربوط به نسخه/تاریخ قدیمی؛ برای نسخه فعلی مدرک نیست. |
| `desktop/setup/results/SETUP-REPORT.md` و `setup-results.json` | گزارش نسخه 0.3.0 | `desktop/README.md` و `desktop/GUIDE.md` برای بررسی SHA-256 به `SETUP-REPORT.md` ارجاع می دهند؛ `setup-integration.yml` در همین پوشه commit می کند | نامطمئن (نیازمند به روزرسانی ارجاع سند) | خود `setup/README.md` می گوید این ها تاریخی 0.3.0 هستند و برای نسخه های بعد مدرک نیستند؛ ولی README/GUIDE هنوز SHA-256 را از آن می خواهند. این تناقض مستند است. |
| `desktop/setup/results/SETUP-REPORT-0.7.0.md` | گزارش تاریخی 0.7.0 | `setup/README.md`، `desktop/README.md` | بماند (آرشیو) | — |
| `desktop/setup/run-trigger.txt` | ماشه | `setup-integration.yml` | بماند | — |
| `desktop/setup/setup-banner.png`، `setup-small.png` | تصاویر نصب | `PiaConfig.iss`، `build-setup.ps1`، `make-icon.yml` | بماند | با `make-icon.ps1` تولید و با workflow commit می شوند. |
| `desktop/testing/` (اسکریپت های دستی) | ابزار تست دستی و ایمنی | `desktop/testing/README.md`؛ `ci.yml` فقط فایل های phase4 و phase4-common/safe-process | بماند | `network-snapshot`/`compare`/`hold-mutex` فقط در README و گزارش فاز ۱ ارجاع دارند؛ ابزار دستی هستند. |
| `desktop/testing/phase4/` | تست های تونل واقعی و تسک ایمنی | `ci.yml` (dry-run و safety smoke)، `phase4/README.md`، `PHASE0.2C-DESIGN.md` | بماند | CI با stub اجرا می کند؛ تست واقعی نیازمند ویندوز/راز. |
| `desktop/testing/reports/فاز*.md` | گزارش های ۷ فاز تست ویندوز واقعی | هیچ ارجاع build/workflow ندارد؛ در `docs/TESTING.md` و `docs/BUGS.md` به آن ها استناد شده | بماند (مدرک اصلی) | تنها شاهد تونل واقعی؛ نباید حذف شوند. |
| `desktop/docs/` (گزارش ها و طرح ها) | مستندات داخلی و گزارش های دوره ای | در build/workflow ارجاعی ندارند؛ `desktop/README.md` و اسناد دیگر به برخی ارجاع می دهند | بماند / در آینده زیر `desktop/docs/archive` یا `docs/history` | شامل `FEATURE-STATUS`، `FINAL-ROADMAP-REPORT`، `UI-PARITY`، `UI-REWRITE-PLAN`، `DESIGN-GAP`، `REVIEW-0.8.2`، `HOME-PAGE-DESIGNS`، `PROPOSALS`، `BYPASS-FEASIBILITY`، `USER-GUIDE-FA`، گزارش های UI-FIX و `UI-FIX-PROGRESS`؛ بعضی نقطه ای/قدیمی هستند (مثلا FEATURE-STATUS تا 0.10.0). |
| `desktop/docs/design1-mockup.html` | ماکاپ استاتیک طرح 1 | هیچ ارجاع build/workflow ندارد؛ در `HOME-PAGE-DESIGNS`/گزارش ها ذکر شده | بماند یا آرشیو | فایل سند/ماکاپ است، کد برنامه نیست. |
| `desktop/design/PiaConfig-Design-v6_1.html` | مرجع طراحی فعلی | `desktop-build.yml` (اسکرین شات طراحی از همین فایل تولید می شود) | بماند | حذف/جابه جایی آن CI را می شکند. |
| `desktop/design/PiaConfig-Design-v6.html` | مرجع طراحی قدیمی تر | ارجاع build/workflow ندارد؛ فقط در اسناد آمده | نامطمئن | با v6_1 جایگزین شده؛ نگه داشتن برای تاریخچه بی ضرر است. |
| `desktop/design/PiaConfig-HANDOFF.md`، `FEATURE-IDEAS.md` | سند تحویل و ایده ها | `AGENTS.md`/README/UI-REWRITE-PLAN به آن ها ارجاع می دهند؛ build استفاده نمی کند | بماند | مرجع تصمیم های طراحی. |
| `.github/workflows/release.yml` | Release روی push tag `v*` | مسیر tag؛ از پروژه قدیمی Python مانده و zip کل مخزن (از جمله desktop) را می سازد | نامطمئن | طبق `DEVELOPMENT_WORKFLOW.md` تا v2.0.0 نباید tag ساخته شود؛ اگر tag قدیمی push شود این workflow اجرا می شود. تصمیم با مالک. |
| `.github/workflows/make-flags.yml` | تولید خودکار پرچم ها از flag-icons | در این مرحله غیرفعال شد (فقط `workflow_dispatch` و `if: ${{ false }}`) چون می توانست پرچم های مالک را بازنویسی و commit کند | حذف (پیشنهاد، اجرا نشده) | پرچم های فعلی `desktop/src/PiaConfig/Flags/` را مالک مستقیما در گیت اضافه کرده (`247a851` تا `1243ebe`)؛ اجرای این workflow با `make-flags.cjs` آن ها را با نسخه 48x36 قدیمی بازنویسی می کرد. |
| `desktop/tools/make-flags.cjs` | ابزار build-time تولید پرچم | فقط توسط `make-flags.yml` (غیرفعال) صدا زده می شد؛ ارجاع build/code دیگری ندارد | حذف (پیشنهاد، اجرا نشده) یا نگه داشتن فقط برای تاریخچه | خروجی آن 48x36 از flag-icons بود؛ با مجموعه فعلی مالک (119 کشور + neutral با ابعاد بالاتر) همخوان نیست. `THIRDPARTY.md` منبع/مجوز پرچم های فعلی را نامشخص ثبت کرده است. |
| `desktop/src/PiaConfig/Flags/` | پرچم های جاسازی شده | `PiaConfig.csproj` (`Flags\*.png`)، `FlagIconProvider.cs`، تست `TestFlagIcons` | بماند (مالکیت مالک) | 120 فایل PNG (119 کشور + `neutral.png`)؛ در کامیت های `247a851` تا `1243ebe` توسط مالک جایگزین شده اند؛ منبع و مجوز در مخزن ثبت نشده (نامشخص). تست `FlagIconProvider neutral icon loads for unknown codes` روی CI شکست خورد چون `neutral.png` جدید ابعاد 48x36 مورد انتظار تست را ندارد (تست ضعیف نشد). |
| `docs/` (ریشه) و `DEVELOPMENT_WORKFLOW.md` | اسناد جاری درخواست این مرحله | درخواست کاربر؛ ارجاع در `AGENTS.md` | بماند | قبلا در ریشه فقط README/LICENSE/AGENTS/… بود؛ طبق درخواست این مرحله `docs/` و `DEVELOPMENT_WORKFLOW.md` اضافه شدند و `AGENTS.md` به روز شد. |
| `docs/history/PHASE0.2C-DESIGN.md` | کپی ثبت شده طرح Phase 0.2C | commit در همان مسیر | بماند | کپی بایت به بایت از `desktop/phase0/PHASE0.2C-DESIGN.md` (که untracked است). |

## کد بی استفاده در `desktop/src/PiaConfig/`

- با جستجوی نام کلاس های اصلی همه فایل های `desktop/src/PiaConfig/*.cs` در کد، XAML، تست ها و
  اسناد، هیچ فایل کد کاملی پیدا نشد که هیچ ارجاعی نداشته باشد. برای نمونه `MiniCardLayout`،
  `MessageCenter`، `ServerColumns`، `OperationTimer`، `StatusBanner`، `ProbeDiagnostics`،
  `DnsProbe`، `X25519`، `ConfigBuilder`، `Socks5Http`، `WireproxySpeedTester` همه در
  `MiniHomeWindow`/سرویس‌ها/تست ها استفاده می شوند.
- موارد مشکوک/قدیمی که «کد برنامه» نیستند ولی کنار کد هستند:
  - `desktop/phase0/TunnelStub.cs`: فقط برای build-time آزمایش 2 استفاده می شود (در برنامه
    کاربردی ندارد).
  - `desktop/phase0/PHASE0.2C-DESIGN.md`: سند طرح قدیمی 0.7.0؛ بخشی از یافته های آن (مثل
    invariant-10 حذف بی قید تسک watchdog در نصب کننده و نقض invariant-13 در 0.7.0) با کد فعلی
    0.11.2 همخوان نیست و باید به عنوان تاریخچه خوانده شود.
- اثبات کامل «کد بی استفاده» نیاز به تحلیلگر مرده کد (compiler warnings/Roslyn) دارد که در این
  محیط در دسترس نیست؛ بنابراین «هیچ کد بی استفاده ای نیست» یک نتیجه قطعی نیست و برای بخش
  متدها/فیلدها **تاییدنشده** است.

## ساختار پوشه پیشنهادی (بدون اجرا در این مرحله)

```
/
├─ README.md · LICENSE · AGENTS.md · DEVELOPMENT_WORKFLOW.md · .gitignore · .gitattributes
├─ docs/
│  ├─ PROJECT_CONTEXT.md · ARCHITECTURE.md · BUGS.md · TESTING.md · AUDIT.md
│  ├─ CHANGELOG.md            (از اولین تغییر کد بعدی)
│  └─ history/                (طرح ها و گزارش های قدیمی)
├─ .github/workflows/
└─ desktop/
   ├─ README.md · GUIDE.md · THIRDPARTY.md
   ├─ src/PiaConfig/          (کد برنامه، منابع، تم، پرچم، فونت)
   ├─ tests/PiaConfig.Tests/  (تست های آفلاین)
   ├─ setup/                  (iss · Farsi.isl · اسکریپت ها · تصاویر · results/)
   ├─ docs/                   (اسناد فنی؛ پیشنهاد: زیرپوشه reports/ برای گزارش های دوره ای)
   ├─ design/                 (مرجع طراحی v6_1 و اسناد تحویل)
   ├─ phase0/                 (ابزار build باینری ها، CA، ابزار Phase 0، results/)
   ├─ phase1/                 (ابزار تست تونل واقعی، results/)
   ├─ testing/                (ابزار تست دستی، phase4/، reports/)
   └─ tools/                  (ابزار build-time آیکون و پرچم)
```

نکته ها:
- فایل `desktop/setup/results/SETUP-REPORT.md` و ارجاع SHA-256 در `README.md`/`GUIDE.md` باید در
  یک تغییر مستند جدا (با اجازه مالک) با گزارش نسخه فعلی هماهنگ شود.
- انتقال `desktop/docs/` یا گزارش های قدیمی به `docs/history/` فقط پس از اجازه مالک و با به روز
  کردن ارجاع های اسناد انجام شود.
