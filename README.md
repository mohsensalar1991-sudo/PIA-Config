# PiaConfig

برنامه دسکتاپ ویندوز برای اتصال به سرورهای **AmneziaWG** سرویس **Private Internet Access (PIA)** با
همان حساب کاربری PIA و بدون نیاز به کلاینت رسمی PIA.

PiaConfig یک برنامه غیررسمی و مستقل است و وابسته به Private Internet Access یا تاییدشده توسط آن نیست.

- مخزن: `https://github.com/mohsensalar1991-sudo/PIA-Config` (خصوصی)
- شاخه کاری: `dev/desktop-app`
- پلتفرم: Windows 10/11 x64
- فناوری: C# و WPF روی .NET 10 LTS، انتشار self-contained برای win-x64 (بدون نیاز به Python،
  ‎.NET Runtime، AmneziaWG یا کلاینت PIA روی سیستم کاربر)
- نسخه فعلی: از فایل `desktop/src/PiaConfig/PiaConfig.csproj` خوانده می شود

## امکانات

- پنجره اصلی فارسی و راست به چپ با تم روشن و تیره، فونت Vazirmatn همراه برنامه و دکمه های استاندارد ویندوز
- ورود با نام کاربری و رمز PIA با ذخیره امن DPAPI، ورود با نشست کلاینت PIA و خروج از حساب
- فهرست سرورهای AWG از serverlist v7 با کش یک ساعته، جستجو، فیلتر کشور، مرتب سازی، علاقه مندی ها و
  پرچم کشورها
- اتصال و قطع اتصال، لغو اتصال، نمایش IP عمومی و خروج، آمار ترافیک تونل و رویدادهای مهم
- تست سلامت با همزمانی 4 و تست سرعت تک سرور و چندسروره (از تونل یا wireproxy بدون قطع اتصال)
- آیکون tray رنگی بر اساس وضعیت، منوی سریع فارسی و اتصال مجدد خودکار همان منطقه پس از قطع تونل
- CLI داخلی: `login`، `servers`، `connect <region>`، `disconnect`، `status`، `diagnose`
- نصب و حذف تمیز با `Setup.exe` (Inno Setup)

## نصب

1. فایل `Setup.exe` و فایل `setup-artifact.json` را از آخرین اجرای موفق workflow «Desktop setup
   build» (artifact با نام `PiaConfig-Setup`) دانلود کنید.
2. چون فایل امضای دیجیتال ندارد، SHA-256 فایل `Setup.exe` را با مقدار `setup_sha256` در
   `setup-artifact.json` مقایسه کنید و سپس اجرا کنید.
3. پس از نصب با نام کاربری و رمز PIA خودتان وارد شوید.

راهنمای گام به گام فارسی: [desktop/GUIDE.md](desktop/GUIDE.md)

## ساخت و تست

```powershell
dotnet build desktop/src/PiaConfig/PiaConfig.csproj -c Release --nologo
dotnet run --project desktop/tests/PiaConfig.Tests/PiaConfig.Tests.csproj -c Release
```

برای انتشار self-contained و ساخت `Setup.exe` به [desktop/README.md](desktop/README.md) و
[desktop/setup/README.md](desktop/setup/README.md) مراجعه کنید. باینری‌های شخص ثالث (`tunnel.dll`،
`wintun.dll`، `wireproxy-awg.exe`) در زمان ساخت با نسخه و هش ثابت آماده می شوند و در
[desktop/THIRDPARTY.md](desktop/THIRDPARTY.md) ثبت شده اند.

## ساختار مخزن

```
PIA-Config/
├─ README.md · LICENSE · AGENTS.md · DEVELOPMENT_WORKFLOW.md · .gitignore · .gitattributes
├─ docs/                           سندهای جاری، راهنمای کاربر، امکان سنجی Bypass و history
├─ .github/workflows/              ci.yml · desktop-build.yml · desktop-setup-build.yml · phase0-verify.yml · make-icon.yml
└─ desktop/
   ├─ src/PiaConfig/               کد برنامه (WPF، سرویس تونل در همان EXE با کلید /service)
   ├─ tests/PiaConfig.Tests/       تست های واحد (بدون پکیج NuGet)
   ├─ setup/                       اسکریپت Inno Setup، ساخت و تست نصب و حذف
   ├─ build/                       ساخت و تایید: باینری های ثابت، CA، verify-phase0 و نتایج آن
   ├─ design/                      مرجع طراحی v6_1 و سند تحویل
   ├─ testing/                     تست های ایمنی و گزارش های تست
   ├─ tools/                       ابزار ساخت آیکون
   └─ README.md · GUIDE.md · THIRDPARTY.md
```

## امنیت

- رمز عبور PIA با Windows DPAPI ذخیره می شود و فقط برای Administrators و SYSTEM قابل خواندن است.
- توکن، رمز و کلید خصوصی هرگز در گیت، لاگ یا گزارش نوشته نمی شود.
- فایل موقت `session.conf` فقط برای Administrators و SYSTEM قابل خواندن است و پس از قطع اتصال حذف می شود.
- فایل های محرمانه (`*.conf`، `*.msi`، `account.json` و فایل های manifest) هرگز در گیت ذخیره نمی شوند؛
  workflow CI این فایل ها را بررسی می کند.
- تست تونل واقعی فقط روی ویندوز و با watchdog مستقل طبق [AGENTS.md](AGENTS.md) انجام می شود.

## مستندات

- [docs/PROJECT_CONTEXT.md](docs/PROJECT_CONTEXT.md) — زمینه پروژه برای ایجنت تازه
- [DEVELOPMENT_WORKFLOW.md](DEVELOPMENT_WORKFLOW.md) — روند توسعه و انتشار
- [desktop/README.md](desktop/README.md) — توضیح کامل برنامه، دستورها، طراحی شبکه و تست ها
- [desktop/GUIDE.md](desktop/GUIDE.md) — راهنمای کاربر
- [desktop/setup/README.md](desktop/setup/README.md) — ساخت و تست Setup.exe
- [desktop/THIRDPARTY.md](desktop/THIRDPARTY.md) — باینری ها و دارایی های شخص ثالث
- [AGENTS.md](AGENTS.md) — قواعد کار برای توسعه دهندگان و ایجنت ها
