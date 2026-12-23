# Cube Shift: gerçek cihaz sürüm kabul kontrolü

Bu liste tamamlanmış bir cihaz testi raporu değildir. Kaynak derlemesi, çözücü testleri ve sanal ses ölçümleri tek başına Unity Player, gerçek GPU, dokunmatik, hoparlör ya da mağaza kabulü anlamına gelmez.

## 1. Derleme önkoşulları

- Depoyu Git ile aç, `git lfs install --local` ardından `git lfs pull` çalıştır. **Unity 6000.4.9f1** ve ilgili lisans; Android için aynı sürümün Android Build Support, SDK/NDK ve OpenJDK modülleri gerekir. Paketler internet üzerinden ilk kez çözülür; çalışma zamanı çevrimdışı oyun farklı bir konudur.
- Önce Windows masaüstü Development Build (MainMenu → Level_01…Level_50); sonra ARM64 Android Development APK. Unity Console, Player Log ve Android `adb logcat` içinde istisna/eksik kaynak/derleme hatası olmamalı.
- Android yapılandırması ARM64 + IL2CPP, min API 26, hedef API Auto, Vulkan / OpenGLES3, Mobile URP profili; hedef API, gerçek Gradle çıktısı ve imzalama mağazaya gönderimden önce doğrulanmalı. Deneme APK'sı için Unity'deki debug imzayı, dağıtım için yalnızca sahibinin gerçek uygulama anahtarını kullan. Projeye özel orijinal imza yolu başka makinelerde geçerli olmayabilir. Anahtar/parola ekleme veya depoya koyma.
- **iOS bu sürümde hazırlanmış değil:** mevcut iOS paket kimliği ve reklam uygulama kimliği/signing tamamlanmadan iOS dağıtımını deneme. Reklam sağlayıcısının iOS paket işlemcisi boş uygulama kimliğinde derlemeyi iptal eder.

### Windows / PowerShell ile yerel doğrulama

Git LFS, Python 3.10+ ve .NET 10 SDK kurulu olmalı. Projeyi tercihen kısa bir konuma klonla; örneğin `C:\Dev\Cube Shift`. PowerShell'i depo kökünde aç. Kodlama kontrolü Türkçe ANSI (CP1254) ve CRLF koşullarını geçici dosyalarda sınar; gerçek Windows/Unity cihaz testi yerine geçmez.

```powershell
git lfs install --local
git lfs pull
py -3 -X utf8 -B Tools/Release/check_portability.py
py -3 -X utf8 -B Tools/Release/verify.py --report "$env:TEMP\cube-shift-check.json"
```

Lisanslı Editor ve Windows Build Support mevcutsa, kurulu dosya yolunu kullan:

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.4.9f1\Editor\Unity.exe"
py -3 -X utf8 -B Tools/Release/verify.py --unity "$unity" --build windows
```

Test JSON'undaki lisanslı Editor ve Player sonuçlarını ayrı değerlendir. PowerShell'in eski kodlama ile dosyaya yönlendirmesi yerine `--report` seçeneğini kullan.

## 2. Oynanış, UI ve kayıt

| Kontrol | Kabul |
|---|---|
| İlk açılış, Türkçe/İngilizce, Atlas | Beş bölüm ve 50 rota; açılmamış oyunlar kilitli, mevcut haklar görünür, onay olmadan kayıt silinmez. |
| Gerçek klavye/gamepad ve telefon dokunuşları | Yönler doğru, basılı tutma tekrar ediyor fakat kayma/sıçrama/dönüş sırasında aşırı giriş yürümüyor; duraklatmada oyun hamlesi işlenmiyor. |
| 16:9 PC, dar telefon ve çentikli ekran, portre+yatay dönüş | UI çerçeve içinde; hızlı dokunuşlarda yanlış rota veya duraklatma düğmesi tetiklenmiyor; küp, hedef ve yüz pipsleri okunuyor. Ekran çevrilince yeniden başlayan seviye veya kaybolan panel yok. |
| Mekanik, yanlış yüz, geri al, düşme, yeniden başlatma, hedef ve par | Atlas yardımına göre birer örnek çöz; par sayacı dışındaki süre/animasyon hedefi yanlış etkilemiyor. Geri al önceki küp ve yol durumunu geri getiriyor. |
| Oturum devamı | Hamle ortasında Home/Alt+Tab ve Android arka plan/ön plana dönüş; duraklat/yeniden aç, ilerlemeyi bitir ve uygulamayı normal kapat. Tamamlanan seviyeler, dil, ses ve Hareketi azalt seçimleri korunuyor. |
| Uçak modu | Tam kurulumdan sonra interneti kapatıp uygulamayı yeniden aç. Ayrı test kaydında henüz tamamlanmamış bir kısım sonu (10/20/30/40) ve sıradaki rotayı bitir; reklam yoksa dahi sonuç, kayıt ve seviye geçişi çalışmalı. Gerçek kayıt üzerinde zorunlu sıfırlama veya reklam tıklaması yapma. |

## 3. Görüntü/ses ve performans

- Vulkan ve GLES3 ile ayrı deneme; Mobile/PC kalite profilleri. Zemin, kapı/pip işaretleri ve kısa temas/kırılma/zafer efektlerinde pembe (eksik shader) yüzey, gölgede yanlış oynanabilir hücre ya da çizim bozulması olmasın.
- **Hareketi azalt** seçeneğini kullanarak uygulamayı tekrar başlat; titreşim/yanıp sönme/parçacıklar devreden çıkmalı, zorunlu bilgi ve mekanik sesler kalmalı. Aç/kapat ve tekrar hamle yap. Bu seçeneğin etkin olduğu soğuk açılışta parçacık havuzu oluşturulmaz.
- Müzik ve efekt ses düzeylerini ayrı ayrı 0, %50 ve %100 dene; sahne geçişi sırasında Sesi kapat işlemi tüm kaynakları susturmalı. Hoparlör ve kulaklıkta ayrı kontrol; Bluetooth/USB ses çıkışını değiştir, oyun geri açıldığında müzik senkron ve efektler çalışır durumda olmalı. Bir bölümde yaklaşık 90 saniye bekleyerek müzikal geçişleri ve şartlı hedefleri kontrol et; tekrarlanan örneklerde çıtırtı, ani seviye sıçraması ya da duyulmayan hamle sesi olmamalı.
- Düşük/orta segment ARM64 telefonda ≥10 dakika gerçek oyun + tekrar deneme. Unity Profiler/Android GPU Profiler ile kare süresi, render/ses bellek kullanımı, ısınma ve GC tahsisini kaydet. Hedef önerisi: Mobile kalite ayarında oynanabilir 30 FPS (kare başına ~33 ms); 60 FPS ve sürekli düşük p95 ancak gerçek ölçümle kabul edilir. Düzenli sahne geçişlerinde nesne/bellek sayısı sürekli artmamalı, efekt kaynakları en fazla dört yayıcı ve üç SFX sesi kalmalı.
### İsteğe bağlı 100 hamlelik yerel performans kaydı

Bu tanı yalnızca Unity Editor veya **Development Build** içinde derlenir. Normal oyuncu derlemesine tanı bileşeni/hamle olayı girmez; hiçbir sunucu, analiz servisi, cihaz kimliği veya kullanıcı hesabı kullanılmaz. Oyun hamlesi üretmez; kayıtları, kilitleri, reklamları, sesi ya da ayarları değiştirmez.

1. **Editor:** Play'e gir, **Tools → Cube Shift → QA → Start local 100-command performance capture** komutunu seç. İstersen aynı menüden **Stop and save local performance capture** ile erken bitir.
2. **Windows Development Build:** PowerShell'de kendi yerel geliştirme çalıştırılabilir dosyana `-cubeLocalPerf100` argümanını ver (ör. `& ".\Builds\Windows\Cube Shift.exe" -cubeLocalPerf100`). Normal Release Build bu bayrağı kullanmaz.
3. **Telefon:** Yalnızca test için Development Build aç ve aktif Android Build Profile/Player Scripting Define Symbols listesine `CUBESHIFT_LOCAL_PERF` ekle. Bu açık opt-in tanıyı geliştirme oyuncusunun açılışında başlatır; Editor veya normal oyuncu için otomatik başlatmaz. Testten sonra tanı sembolünü kaldır. Uygulamaya ekstra izin, çevrimiçi araç veya debug kullanıcı arayüzü gerekmez.
4. Herhangi bir normal Atlas rotasından oyna; ilerlemeye, yeniden denemeye ve diğer rotalara geçmeye devam edebilirsin. Sadece **kabul edilmiş 100 istemli yön hamlesi** sayılır: otomatik buz/sıçrama adımları, engellenen giriş ve Undo sayılmaz; gerçekten başlayan fakat düşen hamle sayılır. Menü/sonuç/yükleme/duraklatma/arka plan ve ilk geri dönüş karesi alınmaz. 100. hamleden sonraki ilk gözlemlenen kareyle (gerekirse bu kare hariç) biter; tüm son yuvarlanmayı beklemez. Erken durdurma, çıkış, 15 dakika duvar süresi veya en fazla 120.000 kayıtlı kare kısmi rapor üretebilir. Arka plana geçişte elden geldiğince kısmi ara rapor yazılır, dönüşte aynı sayaç devam eder. İşletim sistemi zorla öldürürse son ara rapor dahi olmayabilir.
5. Çıktı yalnızca `Application.persistentDataPath/LocalPerf/100-moves-last.json` konumunda (son raporun üzerine yazılır). Windows'ta bu proje ayarlarıyla `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Cube Shift\LocalPerf\100-moves-last.json`; Android'de uygulamanın kendi dosya dizinindeki `LocalPerf/100-moves-last.json`. Yetkili USB hata ayıklama bağlantısında standart dış depolama yolu için örnek: `adb pull "/sdcard/Android/data/com.NihatAvsar.CubeShift/files/LocalPerf/100-moves-last.json" .` (Android sürümünün dosya erişimi kısıtları geçerlidir). Uygulama verisini veya kayıtları silme.
6. JSON'da tutulan/dışlanan kare sayıları, gerçek Unity `unscaledDeltaTime` aralığının ortalama ve p50/p95/p99/en büyük değerleri, 33,333 ms bütçe aşımı, ≥50 ve ≥100 ms takılma sayıları yer alır. `GC Allocated In Frame` ölçeri geçerli örnek yayımlıyorsa örnekli karelerin toplam/ortalama/en büyük bayt değeri bulunur; desteklenmiyorsa `null` ve `unavailable`, kısmi örneklerse `partial`. Kare aralığı **GPU süre ölçümü, cihaz FPS garantisi veya tek başına kabul testi değildir**.

`dotnet run -c Release --project Tools/PerfQA/PerfQA.csproj` aynı C# sayma/filtre/JSON ve yakalama yaşam döngüsünü sahte saat/sahne/profiler olaylarıyla doğrular (391 doğrulama, 100.000 ısınmış gözlemde 0 yönetilen bayt); gerçek telefon/Windows FPS ölçümü yapmaz. Cihazda oluşan JSON'u model/işletim sistemi/grafik API bilgisiyle ayrı not et.

### Android reklam kabulü

- Yalnızca daha önce tamamlanmamış **10, 20, 30, 40. bölümlerin** başarılı sonucunda, o rota başlarken hazırlanmış reklam gerçekten hazırsa bir gösterim olabilir. 50. bölüm finalinde, normal rotada, eski veya yeniden oynanan tamamlamada reklam yoktur. Kullanıcının açıkça sıfırladığı kayıtta ilk tamamlamalar yeniden oluşabilir. Sonuç ve ilerleme önce kaydedilir; reklam bir ödül, kilit, sonraki bölüm şartı veya oyun puanı değildir.
- Menü/Editor/önizleme/masaüstünde canlı SDK çağrısı yapılmaz. Android'de ilk uygun rotaya girilince, uygulama odakta ve ağ ulaşılabilir görünüyorsa istek hazırlanabilir. Arka plana geçme, odak/bağlantı kaybı, oyun içi duraklatma/ayar paneli, yeniden deneme veya başka sahneye geçiş bekleyen fırsatı iptal eder. Yükleme gecikirse/başarısızsa ya da kapanış sırasında reklam hazır değilse atlanır; sonra ansızın gösterilmez.
- Gerçek Android çevrimiçi reklam testi öncesi cihazı sağlayıcıda **test cihazı** olarak kaydet veya sahibi tarafından onaylı ayrı test birimi kullan; üretim reklamlarını test için tekrarlatıp tıklama. SDK izin/mahremiyet, rıza ve mağaza veri beyanı kontrolleri ayrı dağıtım şartıdır; bunların hazır olduğu iddia edilmez. Mevcut üretim uygulama ve reklam kimliklerine, ödeme/gelir ayarlarına ve vendor eklentisine dokunulmadı.
- `dotnet run -c Release --project Tools/AdQA/AdQA.csproj` gerçek C# bölüm politikası ve Android uyarlayıcısını yalnızca yerel sahte SDK/Unity olaylarıyla sınar; gerçek reklam yüklemez, gösterim üretmez. 3.776 durum ve 22.686 doğrulama geçti. Bu test gerçek SDK, cihaza ulaşan reklam veya Play Store onayı yerine geçmez.

Her cihaz için model, işletim sistemi, grafik API, çözünürlük, hedef SDK, APK sürümü, test sahneleri ve sorunların ekran görüntüsü/logunu kaydet. Mobil cihazda ölçülmeyen maddeler geçilmiş olarak işaretlenmemelidir.


**İçe aktarma günlüğü:** Özgün projedeki kullanılmayan TMP Examples & Extras örnekleri
bazı HDRP/malzeme/örnek doku başvuruları içerir; genel TMP varsayılan sprite alanında da
eksik bir örnek kimliği vardır. Kampanya bu sprite etiketlerini veya örnek odaları kullanmaz.
Doğrulama gerçek 51 sahneden ve üretimde yüklenen kaynaklardan başlar, paketteki her örneği
onarmış sayılmaz. Yerel Editor ve hedef cihaz yapısında Console/Build Report'u denetle.
