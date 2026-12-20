# ULTRA PC GAMERS — Diagnostic, Benchmark & Boot Rescue Suite (v2.5)

منظومة فحص واختبار أداء وصيانة وإنقاذ أجهزة الـ Gaming PC بعلامة **ULTRA PC GAMERS** ([https://ultrapcgamers.com/](https://ultrapcgamers.com/) | `+971 56 510 4010`).

### أبرز المميزات (v2.5):
- **واجهة ثنائية اللغة (عربي / English):** زر تبديل فوري بين العربية (RTL) والإنجليزية (LTR).
- **شاشة رئيسية ببانر وهوية ULTRA PC GAMERS** + رابط الموقع المباشر + ملخص جاهزية الألعاب.
- **مراقبة حرارة 5 مكونات مباشرة (Live):** **المعالج (CPU)**، **كرت الشاشة (GPU + Hotspot)**، **اللوحة الأم (VRM/Chipset)**، **الرامات (RAM)**، وأقراص **NVMe/SSD** — مع دمج مكتبات `LibreHardwareMonitorLib` + دعم تثبيت تعريف `PawnIO` الرسمي المعتمد من مايكروسوفت بضغطة زر.
- **اختبار الأداء والضغط (GPU & CPU Benchmark):**
  - **GPU 3D Shader Benchmark:** اختبار حقيقي ثلاثي الأبعاد عبر OpenGL Raymarching Shader (`1080p High / 1440p Ultra / 4K Extreme Stress`) مع قياس FPS، المتوسط، `1% Low FPS`، والحرارة والذروة.
  - **CPU Single & Multi-Core Benchmark:** اختبار النواة الواحدة وجميع الأنوية + **اختبار الضغط المزدوج (CPU + GPU)** لاختبار الباور سبلاي والتبريد.
- **عارض الأخطاء وكراش الألعاب** + **تثبيت برامج الألعاب الضرورية فقط (Online & Offline USB)** + **التعريفات الأساسية** + **فحص وتحديث الـ BIOS بأمان**.
- **نسخة محمولة (`UltraPCGamers_Portable\`)** بدون تثبيت + **نسخة الإقلاع من البوت لإنقاذ الشاشة الزرقاء (`UltraPCGamers_BootRescue\`)**.

---

## النسخ المتوفرة في هذا المجلد

### 1. النسخة المحمولة بدون تثبيت (`UltraPCGamers_Portable\`)
انسخ مجلد `UltraPCGamers_Portable` بالكامل على فلاشتك (USB) وشغّل `UltraPCGamers_Doctor.exe` مباشرة على أي جهاز عميل (Windows 10/11):
- **بدون تثبيت** وبأيقونة وهوية **ULTRA PC GAMERS** المدمجة داخل الملف التنفيذي.
- حفظ تقارير العملاء HTML بشعار **ULTRA PC GAMERS** داخل مجلد `Reports\`.
- دعم **التثبيت الأوفلاين** لحزم الألعاب (`DirectX`, `Visual C++ 2005–2022`, `.NET`, `OpenAL`, `PhysX`, `Vulkan`, `WebView2`) عبر مجلد `OfflinePackages\`.
- مراقبة مباشرة لدرجات حرارة **كرت الشاشة (GPU)، اللوحة الأم (Motherboard)، الرامات (RAM)، المعالج (CPU)، وأقراص NVMe/SSD** مع رسم بياني مباشر وتنبيهات السخونة.
- عارض وتحليل ذكي لأخطاء الويندوز وكراش الألعاب والهاردوير (`GPU TDR`, `WHEA`, `BSOD`, `Device Manager`).
- فحص التعريفات الأساسية للألعاب فقط + فحص وتحديث الـ **BIOS** بأمان (تحذير Intel 13/14 Gen، فحص BitLocker، أداة تجهيز فلاشة FAT32).

### 2. نسخة الإقلاع من البوت لإنقاذ الأجهزة المتوقفة والشاشة الزرقاء (`UltraPCGamers_BootRescue\`)
تعمل عندما **لا يفتح جهاز العميل** أو يدخل في **شاشة الموت الزرقاء (BSOD)** أو تلف ملفات الإقلاع:
- **`1_Build_Bootable_ISO.bat`**: يبني ملف `UltraPCGamers_Rescue_x64.iso` قابل للإقلاع (UEFI + Legacy) مبني على WinPE الرسمي مع دعم كامل للغة العربية و `.NET` وخلفية **ULTRA PC GAMERS**، ويقلع تلقائياً مباشرة على شاشة **إنقاذ البوت والشاشة الزرقاء (Boot & BSOD Rescue)**.
- **`2_Write_Bootable_To_USB.bat`**: لكتابة نسخة البوت مباشرة على فلاشة USB.
- **قراءة أخطاء الشاشة الزرقاء أوفلاين**: يقرأ ملفات `Minidump\*.dmp` و `System.evtx` من قرص الويندوز المتوقف ويترجم رموز الـ BSOD (`0x116`, `0x1A`, `0x124`, `0x7B`, `0xEF`, `0x3B`, `0xD1`...) للسبب والحل.
- **تعطيل التعريفات المسببة للشاشة الزرقاء (`.sys`)** بضغطة زر.
- **إصلاح الإقلاع والأخطاء بضغطة زر**: `BCDBoot UEFI/BCD`, `DISM RevertPendingActions` (لإلغاء تحديثات ويندوز المسببة للـ BSOD), `Offline SFC`, `CHKDSK /f`, وتفعيل/إلغاء **الوضع الآمن (Safe Mode)**.
- **`UltraRescue_CLI.bat`**: قائمة إنقاذ نصية احتياطية تعمل حتى من أي فلاشة ويندوز عادية عبر `Shift + F10`.

---

## إعادة التجميع (Build)
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
