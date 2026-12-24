# PIA VPN / AmneziaWG — Technical Manifest

نسخه: ۲۰۲۶-۱۲-۲۴ — مخزن: `https://github.com/mohsensalar1991-sudo/PIA-Config` (private)

این سند «همه‌ی چیزهایی که کشف شد، ساخته شد و تست شد» را نگه می‌دارد تا اگر ویندوز عوض شد یا کار به
ایجنت/میانجی دیگری سپرده شد، بدون تکرار کارها بتوان مسیر را از نو ساخت یا ادامه داد.

---

## 1. خلاصه در یک نگاه

- هدف: اتصال به PIA VPN روی ویندوز روی اینترنت محدود (ایران) به همان راحتی گوشی.
- نتیجه: کلاینت رسمی PIA ویندوز (3.8.0) روی این شبکه نمی‌تواند وصل شود (WireGuard-NT ساده و OpenVPN بلاک/ناپایدارند).
- راه‌حل نهایی: کلاینت **AmneziaWG ویندوز 3.1.0** + کانفیگ AWG ساخته‌شده از خود سرورهای PIA با همان اکانت.
- وضعیت: ✅ کار می‌کند. تست موفق: آمریکا (US-Texas / US-California) و گرینلند.
- پوشش: **۲۱۵ منطقه** دارای سرور AWG؛ برای **۵۴۲ سرور** کانفیگ ساخته شد (`AWG\configs\`)، ۶ سرور تست واقعی شده (ok) و ۳ سرور ناموفق؛ بقیه «تست‌نشده».
- ابزارها: `tools\` (پایتون، فقط stdlib)، `GUI\` (پنل وب محلی)، `.cmd`های آماده، `legacy-pia-client\` (روش قبلی/کلاینت PIA)، `installer\` (نصب‌کننده AmneziaWG).

---

## 2. چرا AWG و نه مسیرهای خود PIA (خلاصه‌ی تست‌های قبلی)

| مسیر | نتیجه روی این شبکه |
|---|---|
| WireGuard ساده (WireGuard-NT) | ❌ هندشیک جواب نمی‌گیرد (ISP بلاک/DPI). در Greenland: `no handshake after 10.2 sec` |
| OpenVPN UDP | ❌ پکت‌ها می‌روند، جوابی نمی‌آید |
| OpenVPN TCP مستقیم (بدون پروکسی) | ❌ تا AUTH می‌رود و گیر می‌کند (us_california هم تست شد) |
| OpenVPN TCP + پروکسی Shadowsocks (تنها مبهم‌سازی ویندوزی PIA) | ⚠️ ناپایدار: ژاپن یک بار وصل شد (194.5.48.85) و بعد نه؛ هلند/آمریکا هرگز |
| AmneziaWG (پورت 1338) | ✅ کار می‌کند (این پروژه) |

نکته‌ی کلیدی: کلاینت ویندوز PIA 3.8.0 **AmneziaWG ندارد** (متن داخل برنامه: «Windows ships vanilla WireGuard-NT,
which never uses AmneziaWG») ولی سرورهای PIA (همه‌ی ۲۱۵ منطقه) سرور AWG روی UDP/1338 دارند و `pia-service.exe`
هم endpoint ثبت کلید AWG را دارد (`add-awg-key?pubkey=`) — همین دو تکه راه را باز کرد.

---

## 3. کشفیات فنی (برای بازسازی از صفر)

### 3.1 فایل‌های PIA

| فایل | نکته |
|---|---|
| `C:\Program Files\Private Internet Access\data\data.json` | لیست کش‌شده‌ی مناطق: `cachedModernRegionsList.regions[]` با `id`, `name`, `country`, `servers.{awg,wg,ovpntcp,ovpnudp,ikev2,meta}`. هر AWG سرور: `{ip, port:1338}`. هنگام کار: ۲۱۵ منطقه / ۵۴۳ سرور AWG (۵۴۲ کانفیگ ساخته شد؛ لیست وسط کار رفرش شد) |
| `...\data\account.json` | فقط ادمین/SYSTEM خواندنی است. فیلدها: `token` (۱۲۸ کاراکتر — همان `pt`)، `openvpnUsername/openvpnPassword`، `username`، `loggedIn`، `plan`، ... |
| `...\data\settings.json` | تنظیمات کلاینت PIA (method/protocol/location/proxy...) |
| `...\data\daemon.log` | لاگ دیمن؛ در آن درخواست‌های `https://<server>:1337/addKey?pubkey=...&pt=...` هم دیده شد |
| `...\piactl.exe` | CLI: `get connectionstate|region|protocol|vpnip|pubip`، `set region ...`، `connect`، `disconnect` |

### 3.2 endpoint ساخت کانفیگ AWG

```
GET https://<awg_server_ip>:1338/add-awg-key?pubkey=<urlencoded base64>&pt=<token>
Header: User-Agent: PIA/3.8.0   (لازم نیست ولی همین را می‌فرستیم)
```
- گواهی TLS سرورها self-signed است (CN=Server-xxxx) → verify زنجیره خاموش است، ولی fingerprint (SHA-256)
  گواهی هر سرور در `AWG\cert-pins.json` pin می‌شود (TOFU) و **قبل از ارسال توکن** چک می‌شود؛
  اگر عوض شده باشد، آن سرور خطا می‌دهد تا با `--accept-new-certs` تأیید شود.
- پاسخ 200 (نمونه):
```json
{"status":"OK","server_key":"<base64 32B>","server_port":1338,"server_ip":"91.90.120.131",
 "server_vip":"10.88.0.1","peer_ip":"10.88.0.78","peer_pubkey":"<base64 pubkey ما>",
 "dns_servers":["10.0.0.243","10.0.0.242"],
 "obfuscation":{"jc":5,"jmin":25,"jmax":100,"s1":5,"s2":3,
                "h1":1234567891,"h2":1234567892,"h3":1234567893,"h4":1234567894}}
```
- پارامترهای مبهم‌سازی در همه‌ی تست‌ها ثابت بودند (jc=5, jmin=25, jmax=100, s1=5, s2=3, h1..h4 = 1234567891..94).
- کلیدها: منحنی **X25519** (RFC 7748). `priv = 32 بایت تصادفی` (clamp داخل x25519)، `pub = X25519(priv, 9)`؛
  base64 استاندارد با padding. پیاده‌سازی pure-python در `tools\awg_build_all.py` (بدون کتابخانه‌ی خارجی).
- برای هر سرور یک جفت‌کلید جدا ساخته می‌شود؛ `peer_ip` خروجی را سرور به آن کلید می‌دهد.

### 3.3 قالب کانفیگ AWG (فایل‌های `.conf`)

```ini
[Interface]
PrivateKey = <base64 priv>
Address = <peer_ip>/32
DNS = 10.0.0.243, 10.0.0.242
MTU = 1380
Jc = 5
Jmin = 25
Jmax = 100
S1 = 5
S2 = 3
H1 = 1234567891
H2 = 1234567892
H3 = 1234567893
H4 = 1234567894

[Peer]
PublicKey = <server_key>
Endpoint = <server_ip>:1338
AllowedIPs = 0.0.0.0/0
PersistentKeepalive = 25
```

### 3.4 کلاینت AmneziaWG ویندوزی

- منبع: GitHub `amnezia-vpn/amneziawg-windows-client` — release `3.1.0` — فایل `amneziawg-amd64-3.1.0.msi` (۳٫۶۴ MB).
- امضای دیجیتال معتبر: `CN=Privacy Technologies OU, O=Privacy Technologies OU, S=Harjumaa, C=EE`.
- نصب: `msiexec /i amneziawg-amd64-3.1.0.msi /qn` (نیاز به UAC). مسیر نصب: `C:\Program Files\AmneziaWG`
  - `amneziawg.exe` — GUI + CLI تونل‌ها (`/installtunnelservice "<conf>"`, `/uninstalltunnelservice <name>`, `/managerservice`)
  - `awg.exe` — ابزار خط فرمان (مثل `wg.exe`): `awg show` وضعیت interface/peer/transfer/پارامترهای AWG را می‌دهد
  - `wintun.dll` — درایور تونل
  - سرویس ویندوزی: `AmneziaWGManager` (Auto, LocalSystem)
- `/installtunnelservice "<path.conf>"` یک سرویس با نام `AmneziaWGTunnel$<basename-file>` می‌سازد و همان لحظه تونل را بالا می‌آورد.
  - نام تونل = نام فایل بدون `.conf` (مثلاً `us_south_west-181_214_93_24.conf` → `AmneziaWGTunnel$us_south_west-181_214_93_24`).
  - تونل نصب‌شده تا وقتی `/uninstalltunnelservice <name>` صدا زده نشود باقی می‌ماند (بعد از ریبوت هم خودش بالا می‌آید).
- تست سریع صحت اتصال:
  1. `awg.exe show` → خط `transfer: X received, Y sent`؛ اگر `0 B received` بود یعنی هندشیک انجام نشده.
  2. `curl.exe http://ip-api.com/json` → اگر از تونل رد شود `{"status":"success", ... "query":"<ip خروجی>"}` می‌دهد.
  3. برگشت: `/uninstalltunnelservice <name>`.

### 3.5 نتایج تست واقعی (۲۰۲۶-۱۲-۲۴)

| منطقه (region_id) | سرور | نتیجه | توضیح |
|---|---|---|---|
| greenland | 91.90.120.131 | ✅ ok | هندشیک + ترافیک (Tasiilaq, M247 Greenland) |
| greenland | 91.90.120.143 | ✅ ok | هندشیک + ترافیک |
| greenland | 91.90.120.134 | ❌ failed | ۰ بایت دریافت (بی‌جواب) |
| us_california | 136.144.33.12 | ✅ ok | Los Angeles، IP خروجی 136.144.33.55 |
| us_california | 147.90.21.4 | ❌ failed | بی‌جواب |
| us_california | 136.144.33.2 | ❌ failed (API) | `add-awg-key` → SSL EOF؛ کانفیگی ساخته نشد |
| us_south_west | 181.214.93.23 | ✅ ok | Dallas، IP خروجی 181.214.93.34 (سرور قدیمی لیست) |
| us_south_west | 181.214.93.3 | ✅ ok | Dallas (سرور قدیمی لیست) |
| us_south_west | 181.214.93.24 | ✅ ok | بعد از رفرش data.json تست شد؛ Dallas، IP خروجی 181.214.93.146 — **فعال فعلی** |
| hk (Hong Kong) | 69.33.198.13 | ❌ API HTTP 408 | کانفیگ ساخته نشد (تنها سروری که API پاسخ نداد) |
| سایر ۵۳۳ سرور | — | ⬜ تست‌نشده | کانفیگ ساخته شده (`AWG\configs\`) ولی هندشیک تست نشده |

**مهم:** لیست سرورهای PIA در `data.json` به‌روزرسانی می‌شود و IP سرورها عوض می‌شود (مثلاً `us_south_west` وسط کار از
`.47/.23/.3` به `.24/.13/.14` تغییر کرد). اگر روزی همه‌ی سرورهای یک منطقه بی‌جواب بودند: دوباره `tools\awg_build_all.py`
را اجرا کنید (یا `--force`) تا لیست جدید ساخته شود.

---

## 4. ساختار پوشه‌ها

```
PIA-Config\
├─ Setup.cmd / PIA-GUI.cmd / AWG-*.cmd   فقط لانچرهای اجرایی در روت
├─ README.md · LICENSE · AGENTS.md · VERSION · .gitignore · .gitattributes
├─ scripts\
│  ├─ Setup-AWG.ps1            نصب خودکار (AmneziaWG + ساخت کانفیگ‌ها + presets)
│  ├─ AWG-Connect.ps1 / AWG-Disconnect.ps1
│  └─ Start-PIA-GUI.ps1        پیدا کردن Python معتبر و اجرای پنل (از PIA-GUI.cmd)
├─ docs\
│  ├─ Guide.html               راهنمای فارسی (RTL، HTML) — برای استفاده روزمره
│  ├─ TECHNICAL-MANIFEST.md    همین سند
│  ├─ PROGRESS.md              پرونده پیشرفت (چک‌پوینت)
│  ├─ CHANGELOG.md · SECURITY.md · DEVELOPMENT_WORKFLOW.md
│  └─ github-workflows\        نسخهٔ مرجع ci.yml · release.yml · README.md
├─ GUI\  (PIA-GUI.py + ui.html)
├─ AWG\
│  ├─ configs\            کانفیگ همه‌ی سرورها: <region_id>-<ip با _>.conf  (۵۴۲ فایل) + README.md
│  ├─ presets\            Greenland.conf, US-Texas.conf, US-California.conf + README.md
│  ├─ manifest.json       لیست مناطق/سرورها/وضعیت تست/مسیر conf
│  ├─ manifest.csv        همان به‌صورت جدول (UTF-8 BOM)
│  ├─ build-progress.json چک‌پوینت ساخت (resume)
│  ├─ cert-pins.json      fingerprint گواهی TLS هر سرور (TOFU)
│  └─ example.conf.template  قالب کانفیگ (بدون کلید)
├─ tools\  awg_build_all.py · finalize_manifest.py · test_awg_build_all.py (تست‌های آفلاین)
├─ installer\  README.md · SHA256SUMS.txt  (msi با Setup دانلود می‌شود؛ در گیت نیست)
├─ .github\workflows\  ci.yml · release.yml (فعال)
└─ legacy-pia-client\  Japan/Netherlands/US/Reset-Defaults .cmd + Apply-PIA-Config.ps1 + Reset-PIA-Defaults.ps1
```

---

## 5. اسکریپت‌ها و ابزارها

### 5.1 `tools\awg_build_all.py` (ساخت همه‌ی کانفیگ‌ها)

- اجرا: باید Administrator باشد (خواندن `account.json`).
  `python tools\awg_build_all.py [--workers 16] [--force] [--retry-failed] [--accept-new-certs] [--reset-pins]`
- ورودی: `data.json` (مناطق/سرورهای AWG) + `account.json` (توکن).
- برای هر سرور AWG: کلید تازه → `add-awg-key` → اگر 200: `AWG\configs\<region>-<ip با _>.conf`.
- خروجی‌ها: `AWG\manifest.json`, `AWG\manifest.csv`, `AWG\build-progress.json`, `AWG\cert-pins.json`.
- گواهی TLS: fingerprint هر سرور (`ip:port`) در `AWG\cert-pins.json` ذخیره/چک می‌شود؛ mismatch → خطای آن سرور
  (توکن ارسال نمی‌شود) مگر با `--accept-new-certs`؛ `--reset-pins` لیست pins را از صفر می‌گیرد.
- Resume: منطقه‌های موجود در `build-progress.json` رد می‌شوند؛ `--force` از صفر (و فایل‌های `.conf` یتیمِ خارج از manifest را پاک می‌کند).
- `--retry-failed`: فقط سرورهای خطادار یا بدون conf در منطقه‌های ثبت‌شده را دوباره می‌سازد (بدون از صفر کردن همه)؛ نوشتن `.conf` اتمیک است.
- تست‌ها: `python -m unittest discover -s tools -p "test_*.py" -v` (بردارهای RFC 7748 برای X25519 + قالب `make_conf`).
- ThreadPool (پیش‌فرض ۱۶ worker)؛ با ۵۱۹ سرور ≈ ۱۴۴ ثانیه. خطاهای 429 با بک‌آف، بقیه با ۳ تلاش.
- نقشه‌ی `TESTED` داخل اسکریپت = نتایج تست دستی (بخش ۳.۵)؛ بعد از هر تست جدید این نقشه را به‌روز کنید و
  `tools\finalize_manifest.py` را اجرا کنید.

### 5.2 `scripts\AWG-Connect.ps1` و `.cmd`ها

- `scripts\AWG-Connect.ps1 -Name "US-Texas"`:
  1. چک ادمین؛ ۲. حذف همه‌ی `AmneziaWGTunnel$*` موجود؛ ۳. گرفتن IP عمومی قبل از اتصال؛
  ۴. `/installtunnelservice "AWG\presets\<Name>.conf"`؛ ۵. پولینگ تا ۲۴ ثانیه: سرویس RUNNING +
  هندشیک واقعی با `awg.exe show` (خط `latest handshake` یا `transfer: ... received` غیرصفر)؛
  اگر `awg.exe` نبود، تغییر IP عمومی (قبل/بعد) ملاک است؛ ۶. چاپ CONNECTED + IP/کشور/شهر یا
  NOT CONNECTED + دلیل. نتیجه در `%TEMP%\awg-connect-result.txt`.
- `scripts\AWG-Disconnect.ps1`: همه‌ی تونل‌های `AmneziaWGTunnel$*` را uninstall می‌کند و وضعیت گوگل را چاپ می‌کند.
- فایل‌های `.cmd` روت فقط `Start-Process powershell -Verb RunAs ... -File scripts\<ps1> -Name <...>` هستند (مسیر اسکریپت از متغیر محیطی خوانده می‌شود تا مسیرهای دارای فاصله هم کار کنند).

### 5.3 `GUI\PIA-GUI.py` + `ui.html` (پنل گرافیکی)

- `PIA-GUI.cmd` → `scripts\Start-PIA-GUI.ps1` (پیدا کردن Python معتبر؛ مسیرهای پیش‌فرض نصب python.org هم چک می‌شوند) → `GUI\PIA-GUI.py` → اگر ادمین نباشد خودش با UAC دوباره اجرا می‌شود →
  سرور محلی روی `http://127.0.0.1:8765` (اگر اشغال بود 8766..8789) → مرورگر پیش‌فرض را باز می‌کند.
- APIها (همه روی 127.0.0.1):
  - `GET /api/status` → `{admin, tunnels:[{name,state}], ip:{ip,country,city,isp,...}, handshake, pia_state, gui_ok}` (`handshake`: true/false/null — هندشیک AWG با `awg.exe show`)
  - `GET /api/regions` → خلاصه‌ی `manifest.json`
  - `POST /api/connect {region, server?}` → حذف تونل‌های قبلی + گرفتن IP قبل + نصب conf (اولویت: تست‌شده‌ی ok → primary → اول) + پولینگ تأیید با هندشیک `awg.exe show` (یا تغییر IP اگر awg نبود)؛ `ok` فقط در صورت تأیید واقعی true است
  - `POST /api/disconnect` → حذف همه‌ی تونل‌ها
  - `POST /api/reset-pia` → اجرای `legacy-pia-client\Reset-PIA-Defaults.ps1 -NoPause -NoLaunch`
  - `POST /api/quit` → خروج پنل؛ همچنین خاموشی خودکار بعد از ۴۵ دقیقه بی‌کاری
- UI: کارت وضعیت (متصل / در انتظار هندشیک / قطع + IP + موقعیت + ISP + وضعیت برنامه PIA)، دکمه‌های قطع/ریست/خروج،
  دکمه‌های اتصال سریع (تگزاس/کالیفرنیا/گرینلند)، جدول ۲۱۵ منطقه با جستجو و فیلتر (همه/تست‌شده/ناموفق/تست‌نشده).
- `list_tunnels()` نام سرویس‌های `AmneziaWGTunnel$*` را از رجیستری (`winreg`) می‌خواند و وضعیت را با `Get-Service` (نام enum مستقل از زبان) می‌گیرد؛ دیگر به خروجی زبان‌دار `sc.exe` وابسته نیست.
- **نکته‌ی مهم:** همه‌ی `subprocess.run/Popen`ها `creationflags=CREATE_NO_WINDOW` دارند؛ بدون آن، هر ۵ ثانیه پولینگ
  یک پنجره‌ی CMD فلش می‌زد (چون `pythonw` کنسول ندارد و `sc.exe`/`piactl.exe` کنسولی‌اند).
- `ip_info()`: کش ۸ ثانیه‌ای + provider اول `https://ipinfo.io/json` (HTTPS) و در صورت خطا `http://ip-api.com/json` (free tier بدون HTTPS).
- `tunnel_handshake()`: خروجی `awg.exe show` را پارس می‌کند (`latest handshake` یا `transfer: ... received` غیرصفر)؛ true / false / null (null یعنی `awg.exe` در دسترس نیست یا خطا داد).
- امنیت پنل: فقط `127.0.0.1`؛ هدر `Host` باید `127.0.0.1:<port>` یا `localhost:<port>` باشد؛ هر POST به `Content-Type: application/json`، `Origin` مجاز و هدر `X-PIA-Token` (توکن تصادفی هر اجرا که داخل `ui.html` سرو‌شده تزریق می‌شود) نیاز دارد.

### 5.4 `legacy-pia-client\` (روش قبلی — توصیه نمی‌شود)

- ایده: کلاینت PIA → OpenVPN TCP + پروکسی Shadowsocks (ژاپن/هلند/آمریکای‌جنوب‌غربی). نتیجه: ناپایدار/عمدتاً ناموفق.
- `Reset-PIA-Defaults.ps1`: settings.json را (پس از کپی پشتیبان به `settings.json.bak`) به `method=wireguard, protocol=udp, proxyEnabled=false, wireguardObfuscation=false,
  remotePortTCP/UDP=0, location=us_washington_dc, splitTunnelEnabled=false, killswitch=auto` برمی‌گرداند و سرویس را ری‌استارت می‌کند؛ PIA GUI فقط اگر قبلاً باز بوده (و با `-NoLaunch` نه) دوباره باز می‌شود. پنل این اسکریپت را با `-NoPause -NoLaunch` صدا می‌زند.
- `Apply-PIA-Config.ps1 -Region <id> -SS <relay>` برای تست‌های آینده‌ی همان روش.

---

## 6. راه‌اندازی از صفر (ویندوز جدید) — Runbook

1. **PIA را نصب و لاگین کنید** (نسخه ۳٫۸٫۰): مسیر `C:\Program Files\Private Internet Access`. پس از لاگین،
   `data\account.json` ساخته می‌شود (توکن). (بدون لاگین، ساخت کانفیگ ممکن نیست.)
2. **AmneziaWG را نصب کنید**: `installer\amneziawg-amd64-3.1.0.msi` (یا `Setup.cmd` که دانلود و SHA-256 چک می‌کند).
3. **کانفیگ‌ها**: `Setup.cmd` یا دستی `python tools\awg_build_all.py --workers 16` (ادمین) → `AWG\configs\*.conf` + `manifest`.
   (یا پوشه‌ی `AWG\` محلی را کپی کنید؛ کلیدها در سرور PIA ثبت شده‌اند.)
4. **پنل گرافیکی**: `PIA-GUI.cmd` (یا اتصال سریع با `AWG-US-Texas.cmd` / `AWG-US-California.cmd` / `AWG-Greenland.cmd`).
5. **تأیید**: در پنل باید «متصل» + IP آمریکا/گرینلند دیده شود؛ در CLI: `"C:\Program Files\AmneziaWG\awg.exe" show` و `curl http://ip-api.com/json`.
6. **قطع**: دکمه‌ی «قطع اتصال و برگشت به حالت عادی» یا `AWG-Disconnect.cmd`.

نیازمندی‌ها: Windows 10/11 x64، Python 3.12 (فقط برای tools/GUI؛ بدون پکیج خارجی)، اتصال اینترنت.
(نصب‌کننده‌ها Python را از `PATH` یا `py.exe` پیدا می‌کنند؛ Python 3.12 از python.org کافی است.)

---

## 7. عیب‌یابی

| نشانه | علت محتمل | راه‌حل |
|---|---|---|
| `awg show` → `0 B received` | سرور آن IP خاص جواب نمی‌دهد / IP قدیمی شده | سرور دیگری از همان منطقه را امتحان کنید یا `awg_build_all.py --force` تا لیست جدید ساخته شود |
| DNS تایم‌اوت / `Resolving timed out` | تونل هندشیک نشده (traffic نمی‌رود) | اول `awg show` را چک کنید؛ اگر هندشیک OK است، `ipconfig /flushdns` و مجدد تست |
| اینترنت قطع/کند در حین «در حال اتصال» PIA | Kill Switch / فیلتر WFP کلاینت PIA | برنامه PIA را باز/وصل نکنید وقتی AWG فعال است؛ یا QwenWork را در Split Tunnel → Bypass بگذارید |
| `add-awg-key` → 401/403 | توکن منقضی/لاگ‌اوت شده | PIA را باز کنید و دوباره لاگین کنید (account.json تازه شود) |
| `add-awg-key` → HTTP 408/429 | سرور کند/محدودیت نرخ | دوباره اجرا کنید (`awg_build_all.py` ادامه می‌دهد)، یا `--force` |
| پنجره‌ی CMD هر چند ثانیه فلش می‌زند | پنل `pythonw` فرزندان کنسولی را بدون `CREATE_NO_WINDOW` اجرا می‌کند | مطمئن شوید نسخه‌ی جدید `GUI\PIA-GUI.py` (دارای `NO_WINDOW`) اجراست |
| پنل باز نمی‌شود | پورت یا UAC | `PIA-GUI.cmd` را دوباره بزنید؛ UAC را Yes کنید؛ آدرس `http://127.0.0.1:8765` را دستی در مرورگر باز کنید |
| `service not found` بعد از install | UAC رد شده / مسیر conf اشتباه | با ادمین اجرا کنید؛ مسیر `AWG\presets\<Name>.conf` را چک کنید |
| اسکریپت PowerShell اجرا نمی‌شود و پنجره سریع بسته می‌شود | خطای سینتکس/Encoding (کاراکتر غیرASCII مثل …) | فایل‌های ps1 این پروژه ASCII هستند؛ با `[Parser]::ParseFile` چک کنید |

---

## 8. پرسش‌های پرتکرار / محدودیت‌ها

- **آیا دیگر لازم است برنامه PIA باز شود؟** نه. تونل AWG یک سرویس ویندوزی مستقل است و کلاینت PIA فقط برای
  دو کار لازم است: (۱) لاگین اولیه/تازه‌سازی توکن، (۲) اگر خواستید کانفیگ جدید بسازید.
- **سشن PIA چطور کار می‌کند؟ آیا «سشن گرفتیم»؟** نه، ما وارد حساب کاربری PIA نشدیم و سشن/پورتال نگرفتیم؛
  فقط از توکنی که خود کلاینت PIA روی همین سیستم ذخیره کرده بود استفاده کردیم تا سرور AWG کلید عمومی ما را ثبت کند
  (`add-awg-key`). بعد از ثبت، اتصال تونل کاملاً از حساب/برنامه PIA مستقل است (WireGuard stateless است).
- **انقضا:** کلید ثبت‌شده روی سرور به‌طور معمول تا زمانی که حساب فعال است معتبر می‌ماند؛ PIA سیاست رسمی
  «تاریخ انقضای کلید» اعلام نکرده. ریسک‌ها: (۱) اگر PIA سرورها را جابه‌جا/ریست کند یا حساب غیرفعال شود، آن کانفیگ
  هندشیک نمی‌گیرد → راه‌حل: `awg_build_all.py` دوباره؛ (۲) توکن حساب (در `account.json`) ممکن است با لوگ‌اوت/تغییر رمز باطل شود؛
  فقط برای ساخت کانفیگ لازم است، نه برای اتصال. (۳) تست عملی: از امروز ۲۰۲۶-۱۲-۲۴ کار می‌کند؛ رفتار بلندمدت تست نشده.
- **امنیت:** `AWG\configs\*.conf` و `AWG\presets\*.conf` دارای **کلید خصوصی** هستند؛ مثل رمز رفتار کنید.
  `account.json` توکن حساب است (ادمین‌فقط). اسکریپت‌ها گواهی TLS سرور PIA را verify نمی‌کنند (self-signed است).
- **محدودیت‌ها:** فقط IPv4 (`AllowedIPs = 0.0.0.0/0`)؛ DNS داخل تونل `10.0.0.243/242`؛ MTU=1380؛
  یک تونل هم‌زمان (اسکریپت/پنل قبل از اتصال، تونل‌های قبلی را حذف می‌کنند)؛ برنامه PIA هم‌زمان وصل نباشد.
- **گسترش:** هر `region_id` دیگری را می‌شود با همان روش اضافه کرد (manifest همه را دارد). برای «تست‌کردن» یک سرور
  کافی است تونلش را install کنید و `awg show` + `ip-api` بگیرید، بعد نتیجه را در `TESTED` بگذارید و `finalize_manifest.py`.

---

## 9. GitHub (مخزن خصوصی)

- مخزن: `https://github.com/mohsensalar1991-sudo/PIA-Config` (private) — نسخه‌ی پایدار فعلی ۱٫۱٫۰، تگ `v1.1.0` + GitHub Release (نسخه‌های قبلی مثل `v1.0.0` حفظ شده‌اند).
- چه چیزی در مخزن هست: کدها (`tools\`, `GUI\`, `scripts\*.ps1`, `*.cmd` روت)، مستندات در `docs\` (`Guide.html`, `TECHNICAL-MANIFEST.md`, `PROGRESS.md`,
  `CHANGELOG.md`, `SECURITY.md`, `DEVELOPMENT_WORKFLOW.md`)، `README.md`, `LICENSE`, `AGENTS.md`, `VERSION`، `AWG\example.conf.template`،
  `AWG\configs\README.md`، `AWG\presets\README.md`، `installer\README.md` + `SHA256SUMS.txt`، و ورک‌فلوهای `.github\workflows\` + نسخهٔ مرجع در
  `docs\github-workflows\`.
- چه چیزی در مخزن نیست (طبق `.gitignore` و `SECURITY.md`): همه‌ی `*.conf` (کلید خصوصی)، `AWG\manifest.json|csv`،
  `AWG\build-progress.json`، `installer\*.msi` (باینری؛ با `scripts\Setup-AWG.ps1` دانلود و SHA-256 چک می‌شود)، `account.json`.
- بازسازی بعد از clone: PIA لاگین → `Setup.cmd` → `PIA-GUI.cmd`.
- نسخه‌بندی: `VERSION` + `CHANGELOG.md` + تگ `vX.Y.Z`؛ ورک‌فلوهای CI و Release در `.github/workflows/` فعال‌اند
  (نسخهٔ مرجع در `docs\github-workflows\`). اگر توکن متصل اسکوپ `workflow` نداشت، فایل‌ها را از UI گیت‌هاب بسازید/به‌روز کنید.
- برگشت به نسخه‌ی قبل: checkout تگ (`git checkout v1.0.0`) یا دانلود zip از Releases؛ سپس `Setup.cmd`.

---

## 10. تاریخچه‌ی کارهای انجام‌شده (خلاصه‌ی زمانی)

1. بررسی PIA 3.8.0 روی ویندوز: تست WireGuard/OpenVPN/Shadowsocks → همه ناموفق/ناپایدار.
2. کشف `wireguardObfuscation` (Shadowsocks) و ساخت presets قدیمی + اسکریپت Reset → `legacy-pia-client\`.
3. کشف رشته‌ی `add-awg-key` در `pia-service.exe` و توکن در `account.json`.
4. تست موفق `add-awg-key` روی سرورهای AWG → ساخت دستی ۳ کانفیگ → نصب AmneziaWG 3.1.0 → تست موفق Greenland/US-Texas/US-California.
5. ساخت `AWG-Connect.ps1`, `AWG-*.cmd`, `PIA-GUI.py` + `ui.html`, مرتب‌سازی پوشه‌ها.
6. ساخت انبوه کانفیگ برای ۲۱۵ منطقه / ۵۴۲ سرور (`awg_build_all.py` با ۱۶ worker) + `manifest.json/csv`.
7. تست سرور جدید `us_south_west 181.214.93.24` (بعد از رفرش data.json) → ok؛ به‌روزرسانی presets و manifest.
8. رفع فلش‌زدن پنجره‌ی CMD (`CREATE_NO_WINDOW` در پنل) و مستندسازی.
9. ساخت مخزن خصوصی GitHub + نسخه‌بندی/CHANGELOG/SECURITY/Setup + تگ v1.0.0 + Release.
