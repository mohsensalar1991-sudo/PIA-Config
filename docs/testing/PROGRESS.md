# وضعیت تست PiaConfig

وضعیت‌ها: PASS / FAIL / BLOCKED / NOT RUN (طبق `docs/TESTER.md`). جزئیات و شاهد هر مورد در گزارش مربوط در `desktop/testing/reports/` است.

## موج 2.1 — نسخه 2.1.0 / v2.1.0-beta.1

برنامهٔ تست: `docs/testing/PLAN-2.1.md` — وضعیت: **PARTIAL / در حال انجام** (اجرای ۲۰۲۶-۱۲-۳۱ روی 2.1.1/v2.1.1-beta.1؛ گزارش: `desktop/testing/reports/فاز11-2026-12-31.md`).

| # | مورد | وضعیت | تابع/شاهد |
|---|---|---|---|
| 1 | تمدید خودکار توکن | PASS (۱-الف، ۱-ب، ۱-و) / NOT RUN (۱-ج، ۱-د، ۱-ه) | token.dat حذف → بازسازی در ۸٫۹۳s + PC-2010 auto token renewal succeeded؛ توکن تازه بدون renewal؛ دکمهٔ دستی PC-2010 token refreshed |
| 2 | یادآوری انتخاب خروج | NOT RUN | منوی tray با اتوماسیون باز نشد؛ فقط exitChoice="ask" در settings پس از ارتقا مشاهده شد |
| 3 | مدت اتصال در tooltip | NOT RUN | خواندن tooltip آیکون tray انجام نشد |
| 4 | تست سلامت علاقه‌مندی‌ها | PARTIAL | دکمهٔ «تست پینگ» فعال + کلیک → server-health.json در +۳٫۷۸s ذخیره شد؛ بقیه زیرموارد NOT RUN |
| 5 | مقایسه چندسرور | PARTIAL | دیالوگ «مقایسه سرورها» با ۸ سرور صعودی بر اساس تاخیر و «اتصال به بهترین»/«بستن»؛ حالت بدون نتیجه/Esc/تم و مقیاس NOT RUN |
| 6 | لینک صفحه حساب PIA | PASS (مسیر اصلی) / NOT RUN (مسیر خطا) | پیام «صفحه رسمی حساب PIA در مرورگر باز شد.» + اجرای Firefox؛ نشان «صفحه رسمی» |
| 7 | رگرسیون و نصب | PARTIAL | نصب مجدد/حذف/نصب بی‌صدا PASS، حفظ داده و exitChoice=ask، test1 سه چرخه با watchdog ایمنی PASS، اسکن diagnose/لاگ بدون رمز/توکن PASS؛ ورود با رمز، نصب تعاملی، DELETEDATA، تونل/مانیتور/UI NOT RUN |
