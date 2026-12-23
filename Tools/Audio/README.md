# Contact Atlas / ses ve hareket efektleri

Oyun için sıfırdan yazılmış bir saat mekanizması müziği ve temas sesleri. Bir ses kütüphanesi, harici servis, örnekleme kaydı veya üçüncü taraf müzik kullanılmaz. Bölümü açmak için Python, .NET SDK ya da ağ bağlantısı gerekmez.

- Aynı **100 BPM / sekiz ölçülük** formda üç kayıt vardır: keçe tokmak ve bas yatağı (*Room*), dişli ritmi (*Escapement*) ve cam tınılı cevap cümlesi (*Beacon*). Menüde melodi, oyun sırasında mekanik vuruş öne çıkar; hedefler tamamlandıkça melodi açılır. Duraklatma ve sonuç ekranı kendi dengelerine yumuşakça geçer. Oyun içi yeniden deneme ölçüyü başa sarmaz.
- 15 ayrı efekt: üç farklı köşe teması, üç arayüz sesi, düşme, çözüm, buz, sıçrama, çatlama, mandal, ret, geri sarma ve döner platformun çift mandalı. Aynı anda en fazla üç efekt çalar. Küpün yuvarlanma sesi bitiş melodisini kesemez. Eşzamanlı efektler ortak bir ses bütçesini paylaşır; müzik ve efekt ayarları yalnızca birer kez uygulanır.
- Görsel kaynaklar her hamlede değil, ilk etkinleştirmede **dört sabit yayıcı** olarak kurulur: zemine temas, seramik kırığı, düğme ve hedefin etrafında oluşan çift halka. Dört yayıcının toplam kapasitesi 110 parçacıktır. Temas ve dış zafer halkası, o bölümün Atlas rengini taşır. *Reduced Effects* etkinleştiği an mevcut parçalar temizlenir, dört yayıcı da durur. Bu tercih açık başlatılırsa parçacık shader'ı, malzemesi ve havuzu kurulmaz. Sesli ipuçları çalışmayı sürdürür.
- Var olan `CubeShiftAudio.Instance` çağrıları, isteğe bağlı Inspector klipleri/mikser grupları ve eski ses tercihlerinin anahtarları korunur. Kayıt okunurken geçersiz sayılar önce geçerli Inspector değerine, o da geçersizse ürün varsayılanına döner; sınır dışındaki sonlu değerler 0–1'e çekilir. Arayüzden gelen geçersiz sayı mevcut ses düzeyini değiştirmez. Batch/önizleme oturumları gerçek kullanıcının tercihlerini değil, ortak geçici tercih deposunu kullanır.

## Kaynak ve bellek

`clockwork.py` notaları, özgün ses tasarımını ve kayıt düzenini içerir. Standart Python ile oluşturulan `Assets/Audio/Resources/CubeShiftSound/contact-atlas.bytes` normal Git nesnesidir, LFS gerekmez. Her ses ayrı 4 bit fark kodlamasıyla saklanır: **756.756 bayt**, 24 kHz mono, üç eş uzunlukta 460.800 örneklik müzik katmanı ve 15 kısa efekt. Nihai PCM veri yükü 1.512.912 adet 32 bit örnektir (yaklaşık 5,77 MiB; Unity'nin kendi ses aygıtı giderleri hariç).

Beş bölüm aynı partisyonu farklı oranlarda kullanır: **The Relay Yard** dengeli, **Switchworks** ritim ağırlıklı, **Prism Exchange** melodik karşılıklı cümleler, **The Glassway** saydam vuruşlar, **Last Light** alçak ve sıcak açılış. Atlas sayfaları seçilen bölümün dengesini hafifçe tanıtır; notalar, tempo ve taşıma saati değişmez.

### Uzun düzen

Aynı notalar beş bölümde dört ayrı orkestrasyonla 32 ölçü (76,8 saniye) boyunca değişir: **4 ölçü açılış → 12 ölçü hareketli bölüm → 4 ölçü dinlenme → 12 ölçü melodik dönüş**. Yeni katman hedefi yalnızca ortak ses aygıtı saatindeki ölçü sınırında değişir; devam eden ses kliplerinin imleci kaydırılmaz, eski/yeni hedefler yumuşakça karışır. Hedef başarısı, duraklatma, zafer ve menü geçişleri hâlâ kendi tepkilerini öncelikli verir. Aynı bölümde yeniden deneme/sonraki rota düzeni baştan başlatmaz; başka bölüme girince açılış dengesi gelir, kaynak klipler yine aynı taşıma saatinde kalır. Ses aygıtı değişince son gözlenen mutlak örnek imleci korunarak katmanlar yeniden birlikte planlanır. Bu **beş bağımsız müzik kaydı değil**, tek özgün temanın beş farklı, daha uzun düzenidir.

Banka açılışta okunur; kısa klipler bir kez yüklenir. Müzik hazırlığı karelere bölünür; iş bittiğinde paylaşılan yaklaşık 1,76 MiB yükleme tamponu ve sıkıştırılmış kopya bırakılır. Üç ses aynı DSP anına planlanır. Ses aygıtı değişirse Unity'nin geçici PCM kayıtları yeniden oluşturulur. Müzik hazırlığı Web ses arka uçları için kaydın tamamını `SetData(..., 0)` ile aktarır. [Unity ses yapılandırması](https://docs.unity3d.com/6000.4/Documentation/ScriptReference/AudioSettings.OnAudioConfigurationChanged.html).

## Doğrulama / yeniden üretim

Projenin kök dizininden:

```sh
python3 -B Tools/Audio/clockwork.py verify
python3 -B Tools/Audio/clockwork.py reproduce
dotnet run -c Release --project Tools/Audio/Tests/SoundChecks.csproj
```

İlk komut mevcut dosyayı değiştirmeden her sesin seviyesini, DC bileşenini ve döngü birleşimini ölçer. İkincisi kaynak notalardan yeniden kodlayıp bayt bayt karşılaştırır. Notayı değiştirirken `build` kullanılır. C# test projesi (.NET 10, ek paket yok), **oyunda kullanılan gerçek** çözücü, katman ve ses önceliği kodunu bağlar. Referans PCM sağlama değerlerini yalnızca bilinçli bir kompozisyon değişikliğinden sonra güncelle.

- Kontrol: 18 klip ve 1.512.912 PCM örneği, tek sayılılar dahil beş blok genişliğinde bağımsız Python çıktısıyla aynı; en yüksek örnek **0,9077**, en büyük müzik döngüsü sınır farkı **0,00272**.
- Kontrol: sekiz hedef bitiyle beş bölümde 47.185.920 bölüm/orkestrasyon/hedef durum bileşimi, 100.000 kesişen geçiş, 5.000 ses önceliği/paylaşım durumu. Tam ölçekli girişlerle bile varsayılan doğrudan yönlendirmede toplam sınır **0,97**. İsteğe bağlı harici mikser eklentilerinin sonradan ekleyebileceği kazanç bu hesaba dahil değildir.
- Kontrol: 144 bozuk/sınır dışı ayar ve geçiş girdi çifti, sonlu olmayan miks vektörleri, hatalı aç/kapa ve durum değerleri test edildi.
- Kontrol: sekiz tam uzun düzen boyunca 256 DSP ölçü sınırı (sınırın hemen öncesi/sonrası), ses aygıtı yeniden planlama, aynı/yeni bölüm ve 45 yumuşak bölüm geçişi. Menü/duraklatma/zafer önceliği korunur.
- Kontrol: kodu çözülen gerçek seslerden beş bölümün hedef ilerlemeleri ve menü/atlas/duraklatma/sonuç dengeleri için **520 referans stereo/mono hesabı**. Katmanlar arası azami mutlak korelasyon 0,0431; katmanlar birbirini genel olarak söndürmüyor, en düşük çapraz enerji katkısı +0,028 dB. İki simetrik sanal pan yasasında stereo→mono kaybı en fazla 0,050 dB, sol/sağ enerji farkı en fazla 1,58 dB. Varsayılan ses düzeyinde 200 Hz birinci dereceden yüksek geçiren basit telefon-hoparlörü benzetimi en fazla 4,45 dB enerji kaybı ve en az −36,27 dBFS RMS veriyor. Bu, gerçek Unity/FMOD çıkışı, belirli bir telefon ya da kulaklıkta dinleme testi değildir.
- Kontrol: ısınmış .NET testinde 100.000 durum/öncelik işlemi ve üç katmanın tüm bloklarını çözerken ölçülen yönetilen tahsis **0 bayt**. Bu bir Unity cihaz profili değil; gerçek cihaz doğrulaması aşağıdadır.
- Varsayılan ayarlı 27 saniyelik mono referans miksini istenen konuma çıkarmak: `python3 -B Tools/Audio/clockwork.py preview --output contact-atlas-preview.wav`. Bu, oyundan kaydedilmiş ses değil, aynı notaların ve kısa örnek olaylarının referans gösterimidir; uzun düzenin bütün çalışmasını veya gerçek ses aygıtı davranışını taklit etmez. FFmpeg EBU R128 ölçümü: **−27,1 LUFS**, **−8,4 dBTP** (cihaz, stereo pan, gerçek oyuncu ritmi ve aygıt seviyesi farklı olabilir).

### Unity 6000.4: gerçek bileşen kontrolü

1. **Tools → Cube Shift → QA → Validate imported sound resources** ile Unity'nin bankayı ve URP parçacık shader'ını gerçekten bulduğunu kontrol et.
2. Ayrı bir test oturumu için Unity Editor'ü `-batchmode -projectPath <proje> -executeMethod CubeShift.Audio.Editor.ContactAtlasCheck.RunBatch` ile çalıştır. **`-quit` ekleme**: yardımcı Play Mode'a girer ve kendi sonuç koduyla çıkar. Kontrol 18 Unity `AudioClip`'ini geri okur, ses seviyesini/döngü sınırını, DSP işaretçilerini, geçiş sırasında sessize almayı, geçersiz girişlerin engellenmesini, ses sürgüsünün doğrusal çalışmasını ve 512 yoğun hamlede kaynak sayısının sabit kalmasını sınar. Azaltılmış efektlerin var olan parçaları temizlediğini kontrol eder. Gerçek oyuncu ayarlarına dokunmamak için yalnızca yalıtılmış batch veya önizleme oturumuna izin verir; sahne kaydetmez.
3. Derleyici ve offline PCM doğrulamaları gerçekleştirilmiştir. Yukarıdaki Unity/Play Mode sınaması için lisanslı ve çalışabilir bir Editor gerekir; gerçek GPU olmadan parçacık görünürlüğü veya hoparlör olmadan fiziksel ses doğrulanmış sayılmaz.
