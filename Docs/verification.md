# Atlas: doğrulananlar ve kalan gerçek cihaz kontrolleri

**50 bölümün çözülebilirliği yalnızca tasarımcının yazdığı rotaya dayanmaz.** Bir Python çözücüsü, Unity'nin seri hale getirilmiş tahta ve prefablarını okur; her bölüm için en az gönüllü hamle sayısını bağımsız olarak bulur. Ayrı bir C# testi gerçek oyuncu, yüz, karo, devre, geri alma ve bitirme sınıflarını derleyip bu sonuçlarla karşılaştırır. İkincisi Unity motorunun kendisi değildir: saat, sahne, donanım ve görüntü sınırları testte kontrol altındadır.

## Tek komut

Kök klasör: `Assets/`, `Packages/`, `ProjectSettings/` ve `Tools/` aynı yerde olmalı. Python 3.10+, Git LFS ile indirilmiş varlıklar, C# kapıları için .NET 10 SDK gerekir. Aşağıdakiler Unity kurmaz, hesap/anahtar istemez, proje kaydına veya gerçek oyuncu ilerlemesine yazmaz. .NET yalnızca görmezden gelinen derleme çıktılarını üretir.

```sh
# Windows'ta "python3" yerine "py -3" kullanabilirsin.
python3 -B Tools/Release/verify.py
# Tüm gözlenebilir tahta durumlarını sıfırdan üret + dört yöndeki bütün geçişleri dene:
python3 -B Tools/Release/verify.py --deep --report ../atlas-dogrulama.json
# Sadece Python varsa; bu çıktı C# veya Unity doğrulaması SAYILMAZ:
python3 -B Tools/Release/verify.py --python-only
```

Kaynak doğrulama raporları otomatik olarak yeniden yazılmaz. Bilinçli bir bölüm tasarımı değişikliği yaptığında [atölye rehberini](../Tools/Content/README.md) izle: referansları tekrar üretip farkı görmeden kabul etme.

## Üç ayrı kanıt düzeyi

| Kapı | Neyi kontrol eder? | Neyi söylemez? |
|---|---|---|
| **Bağımsız model** | Gerçek varlıklardan 50 farklı bölüm, tüm S minimumları, 100 A/B yolu; simetriler, zorunlu yüz/mekanik öğretimi, kontrollü çıkmazlar. | Bir cihazda nasıl hissettirdiği veya gerçek render. |
| **Üretim C# kodu + kontrollü test ortamı** | Gerçek sınıflara girdi vererek tur sayacı, küp yönelimi, buz/yay zinciri, devreler, geri alma/düşme, derece/kayıt, menü matematiği, ses örnekleri ve geometri. | Native Unity import, ekran dokunması, GPU performansı, hoparlör. |
| **Unity referanslarına karşı kod derlemesi** | 6000.4.9f1'in gerçek yönetilen kütüphaneleri, gerçek Input System ve uGUI/TMP ile Editor, masaüstü ve Android koşullu kodun C# derlenmesi. | Çalışan bir Unity Editor oturumu, tamamlanmış IL2CPP derlemesi, APK/EXE. |

**Bu sürümde bulutta:** Tam eşleşen Unity Editor çalıştırıldı; lisans istemcisi başlatma sırasında oturumu kapattı. Bu nedenle Unity Play Mode, paketlenmiş oyuncu ve telefon/GPU testleri **doğrulanmadı**. Buradaki sayılar gerçek cihaz performans ölçümü değildir. Kişisel lisans ya da imzalama anahtarı depoya eklenmez.

### Son 50 tahta için bazı sonuçlar

- En kısa 50 çözüm toplamda **845 gönüllü hamle / 943 fiziksel yuvarlanma**. Gönüllü hamle yalnızca oyuncunun verdiği komuttur; geçerli buz/yay devamı ek hamle değildir. Her bölümün S alt sınırı ve bir kazanan rotası [sertifikada](../Tools/CampaignQA/proof.md) (**çözüm içerir**).
- 51 sahne ve 5 dinamik kaynak anahtarından başlayan bağımlılık taraması, 170 erişilen dosyada 562 sınıflandırılmış dış başvuruyu ve oyun nesnelerindeki 240 bağlı bileşeni doğruladı. Dalların çocuğu ve ebeveyni iki yönde uyuşuyor. Sahne zincirindeki 10 kimliğe iki ön işlem hattı türü eklendi: dış paketlere ait bu 12 kimlik, sabitlenen URP, uGUI/TMP ve Input System sürümlerinin gerçek .meta dosyalarına karşı da sınandı. Mobil ve masaüstü URP varlıklarında hem katı hem şeffaf çizim oyuncu/zemin katmanlarını içerir. Mobil yapılandırma içeride ekrandaki çözünürlüğün %80 ölçeğinde çizer; kadraj ölçüsü gerçek GPU örnek/performans sayısı değildir. Bu metin denetimi, Unity ithalatının kendisi değildir.
- Üretim denetleyicisinin iki hız/efekt ayarında 1.690 S-route girdisi; her puanlanmamış ara hamlede geri al/yeniden oyna; ayrıca 300 bağımsız alternatif girdi vakası. Bir hedefi atlayıp kazanma yok.
- Tüm gözlenebilir durum kapısı: **159.223 bitmemiş durum × 4 yön = 636.892 gerçek C# hareket denemesi**. 6.203 doğrudan engel, 213.707 düşüş ve tam geri dönüş, 416.413 ilerleme ve ardından karşılaştırmalı geri alma, 569 kazandıran geçiş; 509 ayrı sonuç durumu. Kontrolsüz hücreye ışınlama yoktur. Bu, geçmiş uzunluğu/saatin tüm değerleri değil; konum, altı yüz, geliş yönü, hedef bitleri ve değişken karo durumlarıdır.
- 36 bölümde her erişilebilir karar durumundan hâlâ ileri bir çözüm var. 14 bölümde tek kullanımlık zemin/tek yönlü geçiş gibi bilinçli seçimler sonraki çözümü kapatabilir; **Geri al veya Yeniden başlat** yeniden yol açar. İlk dokuz öğretim bölümünde çözümü kapatan dal yok.
- Eski 25 bölümün GUID ve erişim ilerlemesi korunur. Yeniden tasarlanan zeminde eski rekor yeni rekor sayılmaz. Dil, ses ve erişilebilirlik ayarları kayıt sıfırlamadan etkilenmez. İzole Editor önizlemeleri ve batch kontrolleri gerçek kayıt dosyasına yazmaz.
- 50 bölüm × 11 ekran/güvenli alan × 2 açı: **1.100** duraklatılmış genel bakışta **156.464** geometri noktası kontrol şeritlerinin arasında. Ayrı bir normal oyun kamerası denetimi, **1.100** kadrajda sıradaki komşu yüzeylerin **210.568** köşesini sınadı. Küçük odalarda kamera sabit kalır; uzun odalar oyuncuyu izler. 568 × 320 örneğinde başlangıç odası yaklaşık 16,8 yerine 36,9 piksel/birimdir. Bunlar izdüşüm ölçüleridir; telefon ekran görüntüsü değildir. [Çevre motifleri](atlas-worlds.svg) oyundaki üçgenlerden oluşturulmuş tasarım paftasıdır.
- Girdi günlüğünün 512 gönüllü hamle sınırı, geri alma, bozuk/eski kayıt, daha iyi bitişle değiştirme ve daha yavaş tekrarda korunma bağımsız kontrollerde sınandı; 102.400 giriş/geri alma adımı, 109.847 son konum denetimi. Test rehberde çözüm kaydı açmaz: oyuncu kendisi bitirmeden rota yayımlanmaz.
- Döşemeler bölüm başına aynı 44 üçgenlik pahlı örgüyü paylaşır; kutu çarpışma alanı değişmez. Küpün altındaki yumuşak temas gölgesi tek şeffaf çizimdir: görünür zemin sınırlarına kırpılır ve kapalı köprüye, boşluğa ya da küpten yüksek zemine çizilmez. 7.000 değişken konum/yükseklik dizisinde 285.833 alıcı adayı denetlendi; sabit 9'lu kapasiteyi aşan durum yok. Bunlar geometri testidir, GPU kare hızı veya gerçek telefondaki görüntü değildir.
- [Ses kaynağı ve ölçümler](../Tools/Audio/README.md): 18 klip, üç eşzamanlı katman, 15 efekt, tekrar üretilebilir kaynak. Beş kısım farklı 32 ölçülük düzen kullanır. [Karo işaretleri](Karo-Isaretleri.svg) ve [hamle kuralları](Hamle-Kurallari.md) oynanışa yönelik ayrı referanslardır.

## Lisanslı makinede gerçek kapılar

Önce [cihaz kabul listesini](Cihaz-Kontrolu.md) oku. İzole bir klonda güncel varlıklar ve **6000.4.9f1** ile çalış. `--unity` olmadan araç Editor bulsa bile açmaz. Gerçek tekrar ve sonuç ekranı kontrolü bitmeden süreçten çıkmaması için dahili Play Mode komutlarına ayrıca `-quit` ekleme.

```sh
python3 -B Tools/Release/verify.py --unity "/path/to/Unity" --deep
# Uygun masaüstü build modülü ve lisans varsa:
python3 -B Tools/Release/verify.py --unity "/path/to/Unity" --build windows
```

Oyun motoru kapısının kendisi menüyü, ayarları, atlası, tüm stage kayıtlarını ve bitişten sonra ana menüye dönmeyi gerçek sahnelerle gezer. [Komut seçenekleri / ayrıca tek bölüm](../Tools/CampaignQA/README.md). GPU, ses çıkışı, platform tuşları, kesintiler, telefon güvenli alanları, reklamsız/çevrimdışı çalışma ve pil/akışkanlık için [elle cihaz kontrolü](Cihaz-Kontrolu.md) ayrıca gerekir. Lisanslı kapılar benzersiz bir günlükte açık başarı işareti arar; kısmi 50 bölüm koşusu geçmez. Build kapısı ayrıca gerçek x64 çalıştırılabilir biçimi, motor kütüphanesi ve oyuncu verisini arar. Bunlar bile paketin bir cihazda oynandığı anlamına gelmez. Build burada üretilmiş değil; `Builds/Windows` ve `Builds/Linux` yerel ve Git dışında.

Resmî paket kimliklerini kendi kurulumundan karşılaştırmak için `Tools/Release/check_asset_graph.py --unity-data <Editor/Data> --input-package <paket-kökü>` kullanabilirsin.

Çalışma zamanı kanıtını ayrıca sınamak istersen Unity'nin Linux x86-64 ile gelen Mono sanal makinesini kullanarak gerçek C# kuralları ve taklit Unity hizmetleriyle aynı denemeleri çalıştırabilirsin: `python3 -B Tools/Release/run_mono_acceptance.py --help`. Bu yöntem Unity Editor, Play Mode veya cihaz çalıştırmaz.

SDK referans denetimini ayrıca yapmak istersen `Tools/Release/compile_sources.py --help` komutu exact Editor `Data`, bağımlılık kaynakları ve geçici çıktı dizini girişlerini listeler. Bu araç Unity lisans akışına müdahale etmez, motorun çalıştığı iddiasında bulunmaz.


### Sıkı yerel girdi kapısı

Lisanslı ve sürümü eşleşen bir Editor ile `verify.py --unity ... --strict-input`,
Tab/RB ile tahtaya bakma ve bırakınca geri dönme akışına ek olarak, gerçek bir
yuvarlanmanın sonunda Unity Input System üzerinden iki bağımsız kumanda girişinin ayrı ayrı
geri alınabildiğini denetler. Görünür kamera alanı ve düzenli kare aralığı
(tercihen en az 60 Hz) gerekir. Kamera yoksa veya zaman aralığı kaçarsa sıkı kapı
başarısız sayılır; bu test gerçek kumanda ve dokunmatik donanımın yerini tutmaz.

### Grafik, kayıt ve performans ayrıntıları

- **Oynanış ile isteğe bağlı efektlerin ayrılması:** Sahte platformda 19 noktada kaybolan ses/
  parçacık/işaret bileşeni sınandı. Geçerli hamle, düğme-kapı bağlantısı, düşüş/geri alma,
  kazanılan sonuç ve rota arızasız koşuyla karşılaştırıldı. Tek arızalı efekt kolu bölümün kalanında
  sessiz kalır; diğerleri ve bulmaca çalışır. Gerçek kural hataları veya beklenmedik programlama
  hataları bu kapıda gizlenmez. Bu, gerçek hoparlör veya GPU arızası benzetimi değildir.
- **Okunabilirlik:** Normal izometrik açıda küp, hemen arkasındaki bazı işaretleri örtebilir.
  Gerçek tahta/engellerin geometrik karşılaştırmasında 780 ulaşılabilir komşu yüz-koşulu durumunun
  129’unda işaret tümüyle örtülürken üstten görünüm 780’ini de açığa çıkardı. Basılı Tab/RB bu yüzden
  geçici olarak üstten gösterir; dokunmatikte duraklatma menüsünde aynı görünüm seçilebilir.
  Hesaplama kamera doğrultusu ve geometri üzerindedir, cihaz ekran görüntüsü değildir.


- Ayrı bir süreçte Türkçe kültür tabloları olmayan çalışma zamanı da denendi. İngilizce açılış, Türkçe **i/ı** büyük harfleri ve sürede ondalık virgül bu şekilde de çalışır; cihazın genel dilini değiştirmez.
- [Üç özel gölgelendiricinin derlenmesi ve sınırları](../Tools/Release/shader-check.md):
  D3D ve Vulkan için derlenmiş ara çıktılar tek başına çizilmiş kare değildir. Ayrı bir çevrimdışı
  Vulkan denemesinde, yazılımsal Mesa lavapipe üzerinde üç gerçek özel shader'a ait vertex ve
  fragment kodlarıyla 40 hedef çizildi; sekiz çizimsiz kontrol eklendi. 1.130.496 RGBA piksel,
  analitik geçiş/karışım değerleriyle karşılaştırıldı. 8 bit kanalda en büyük fark 1,20'den azdı;
  Vulkan doğrulama katmanı hata/uyarı bildirmedi. Bunlar sınama geometrileridir: kampanya
  sahnesinin Unity'de çizilmiş resmi, fiziksel GPU ölçümü veya FP16 donanım testi değildir.
- Depolama kapısında üç olası yerel hata türü, bitiş yazımının bütün anahtar/senkronizasyon
  sınırlarında kesildi. Kaynak testi oturumda yeni bölüme geçebilme, isteğe bağlı yeniden deneme,
  yeniden açma, eski kayıt çakışması ve açık sıfırlamadan sonra ilgisiz tercihlerin korunmasını
  denetler. Unity bir hata bildirmeden veriyi yok sayarsa uygulama bunu bilemez. Bu deney,
  gerçek telefonda dolu disk veya güç kesintisi testi değildir.
- [İsteğe bağlı 100 hamlelik geliştirme ölçümü](Cihaz-Kontrolu.md): arka planda kendiliğinden
  başlamaz, veri göndermez. Gerçek cihaz sonuçlarını yerel olarak alabilirsin; kaynak testi
  burada bir FPS sonucu olarak gösterilmez.
