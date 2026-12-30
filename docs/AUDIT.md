# بازرسی ساختار مخزن

این سند وضعیت فعلی ساختار پس از پاکسازی را ثبت می کند. در این مرحله هیچ کد برنامه یا پرچمی
تغییر نکرد.

## حذف ها و انتقال های انجام شده

- حذف شد: `.github/workflows/release.yml`، `.github/workflows/make-flags.yml`،
  `.github/workflows/phase0.yml`، `.github/workflows/phase1.yml`،
  `.github/workflows/setup-integration.yml`، `desktop/tools/make-flags.cjs`،
  `desktop/design/PiaConfig-Design-v6.html`، `desktop/docs/design1-mockup.html`،
  `desktop/phase0/TunnelStub.cs` (و بخش ساخت آن از `prepare_binaries.ps1` حذف شد)،
  `desktop/phase0/experiment1.py`، `experiment2.ps1`، `experiment3.ps1`،
  `compose_report.py`، `read_tunnel_log.py`، `run-trigger.txt`، پوشه `desktop/phase1/`،
  `desktop/setup/integration-uninstall-test.ps1`، `desktop/setup/compose_report.py` و
  `desktop/setup/run-trigger.txt`.
- منتقل شد به `desktop/build/`: `prepare_binaries.ps1`، `ca.rsa.4096.crt`،
  `verify-phase0.ps1`، `compose_recovery_report.py`، `watchdog.ps1`، `verify-trigger.txt` و
  `results/` (نتیجه تایید بازیابی).
- منتقل شد به `docs/`: `USER-GUIDE-FA.md` و `BYPASS-FEASIBILITY.md`.
- منتقل شد به `docs/history/`: طرح ها و گزارش های قدیمی `desktop/docs/` (در
  `docs/history/desktop-docs/`)، اسناد طراحی و گزارش قدیمی `desktop/phase0/` (در
  `docs/history/phase0/`) و گزارش های قدیمی نصب (در `docs/history/setup/`).
- باقی ماند: `desktop/testing/reports/` (گزارش های تست ویندوز واقعی)، `desktop/design/`
  (مرجع طراحی v6_1، سند تحویل و ایده ها)، `desktop/tools/make-icon.ps1`.

## ساختار فعلی

| مسیر | کاربرد | ارجاع ها | وضعیت |
|---|---|---|---|
| `.github/workflows/ci.yml` | بررسی syntax، dry-run phase4، smoke ایمنی، فایل های لازم و فایل های حساس | CI | فعال |
| `.github/workflows/desktop-build.yml` | build، تست واحد، شبکه بومی، اسکرین شات و smoke tray | push تغییرات src/tests | فعال |
| `.github/workflows/desktop-setup-build.yml` | ساخت `Setup.exe`، اسکن Defender و smoke نصب/حذف | push تغییرات setup/src/build | فعال |
| `.github/workflows/phase0-verify.yml` | اجرای `desktop/build/verify-phase0.ps1` و commit نتیجه در `desktop/build/results/` | تغییر فایل های build یا dispatch | فعال |
| `.github/workflows/make-icon.yml` | تولید `app.ico` و بنرهای نصب | تغییر `make-icon.ps1` یا dispatch | فعال |
| `desktop/build/` | `prepare_binaries.ps1`، `ca.rsa.4096.crt`، `verify-phase0.ps1`، `compose_recovery_report.py`، `watchdog.ps1`، `verify-trigger.txt`، `results/` | `PiaConfig.csproj`، `PiaConfig.Tests.csproj`، `build-setup.ps1`، workflowها | لازم |
| `desktop/setup/` | `PiaConfig.iss`، `Farsi.isl`، `build-setup.ps1`، `installer-test.ps1`، بنرها | workflow ساخت نصب | لازم |
| `desktop/testing/` | ابزار تست دستی، `phase4/` (CI dry-run و smoke)، `reports/` | `ci.yml`، اسناد تست | لازم/مدرک |
| `desktop/docs/` | — | دیگر وجود ندارد؛ محتوا به `docs/` و `docs/history/` منتقل شد | حذف/خالی |
| `desktop/phase0/` | — | دیگر وجود ندارد؛ ابزار به `desktop/build` و اسناد به `docs/history/phase0` منتقل شد | حذف/خالی |
| `desktop/phase1/` | — | حذف شد (فقط workflowهای رازدار استفاده می کردند) | حذف |
| `docs/` | اسناد جاری: `PROJECT_CONTEXT.md`، `ARCHITECTURE.md`، `BUGS.md`، `TESTING.md`، `AUDIT.md`، `USER-GUIDE-FA.md`، `BYPASS-FEASIBILITY.md` | ارجاع در `AGENTS.md` و `README.md` | جاری |
| `docs/history/` | `PHASE0.2C-DESIGN.md`، `desktop-docs/`، `phase0/`، `setup/` | تاریخچه | آرشیو |
| `desktop/design/PiaConfig-Design-v6_1.html` | مرجع طراحی فعلی | `desktop-build.yml` (اسکرین شات طراحی) | لازم |
| `desktop/design/PiaConfig-HANDOFF.md` و `FEATURE-IDEAS.md` | سند تحویل و ایده ها | اسناد | آرشیو طراحی |
| `desktop/tools/make-icon.ps1` | ساخت آیکون و بنرها | `make-icon.yml`، `build-setup.ps1` | لازم |
| `desktop/build/results/` | گزارش تایید بازیابی | `phase0-verify.yml` | تولید خودکار |

## موردهای نامطمئن باقی مانده

- منبع و مجوز پرچم های فعلی `desktop/src/PiaConfig/Flags/` اکنون در `desktop/THIRDPARTY.md` ثبت شده
  است: `https://github.com/catamphetamine/country-flag-icons` با مجوز MIT و متن کامل مجوز. ابزار
  `make-flags` و workflow تولید پرچم در مخزن وجود ندارند (قبلا حذف شده بودند).
- `desktop/design/FEATURE-IDEAS.md` و `PiaConfig-HANDOFF.md` اسناد طراحی/تاریخی هستند و در
  build/workflow ارجاعی ندارند؛ نگه داشته شدند.
- `desktop/docs/` پس از انتقال خالی شد و در گیت وجود ندارد.
