# Devre sinyalleri

Bir düğmeye veya basınç plakasına geçerli alt yüzle indiğinde, o anda gerçekten kontrol ettiği kapı ve köprülere kısa sinyal çizgileri gider. Uçtaki **halka** açık/geçilebilir durumu, **çarpı** kapalı durumu gösterir. Bir sinyal yeni bir zemin değildir; noktalar arasında fiziksel geçit oluşmaz.

Yüz uyuşmazlığında kart, gereken yüz ile küpün o anda alta getirdiği yüzü renk adı ve 1–6 nokta kimliğiyle ayırır. Kart çeşitli renkleri gösterse de anlamı yalnızca renge dayalı değildir. İngilizce ve Türkçe aynı yüz kimliklerini kullanır. Kısaltılmış efektlerde hareketli çizgi yerine kısa süreli sabit uç işaretleri ve metin kullanılır.

## Geliştirici notu

- `LevelCircuitBinder`, oyunun gerçek alıcı dizilerini hem karonun mevcut açma/değiştirme işlemlerine hem de isteğe bağlı `CircuitFeedbackView`'a verir. Geri bildirim bağlantıyı renkten, yakınlıktan veya nesne adından tahmin etmez.
- Görsel bileşen, bölümün üretilmiş karo grubunun altında yaşar. Her eşleşmiş kaynak/alıcı çifti için iki çizgi önceden ayrılır; tüm çizgiler aynı değiştirilmeyen malzemeyi referans alır. Mevcut 43 devreli bölümde bir odanın üst sınırı beş bağlantı (10 çizgi nesnesi), tek bir aktivasyonun üst sınırı ise iki alıcıdır. Bir karede dizi, malzeme, geçici nesne ya da metin üretimi yoktur.
- Çizgiler ve uç işaretleri zeminin üzerinde durur; çarpışma alanı yoktur. Bilgi kartı dokunma veya fare tıklaması yakalamaz. Alıcı devre dışı bırakılırsa işaret de saklanır. Malzeme cihazda desteklenmiyorsa metin bilgilendirmesi çalışmaya devam eder. İsteğe bağlı sunum bileşeni kurulum veya sinyal sırasında beklenmeyen bir hata verirse uyarı yazar, kendi nesnelerini kapatır ve mevcut hamle/devre mantığını kesmez.
- Geri alma sayacı değiştiğinde, düşüşte, duraklama/uygulama askıya alındığında, bölüm bitişi/geçişinde ve bölüm kökü kapatıldığında geçici görseller silinir. Yanlış yüz kartı yeni kabul edilmiş hamlede de kapanır. Karo durumunun geri yüklenmesi yeni bir aktivasyon tetiklemez.
- Öğrenme amaçlı kısa sinyaller başka bir yüz koşulu, hamle, hedef biti ya da geçilebilirlik kuralı eklemez.

Paket içe aktarıldıktan sonra Unity menüsünde **Tools → Cube Shift → QA → Validate circuit signal material** komutu ortak malzeme ve shader'ı kontrol eder. **Inspect live circuit pool**, Play Mode'da mevcut bölümün gerçek devre kenarlarını ve çizgileri sayar; ortak malzeme, çarpışma alanı ve tıklama engeli kontrollerini yapar. Bunlar herhangi bir oyuncu kaydına yazmaz.

Görsel cihaz kontrolü için örnekler: 03'te yanlış yüzlü inişi ve doğru inişi karşılaştır; 13'te iki parçalı aynı köprüyü izle; 16'da biri açılırken diğeri kapanan köprü çiftini kontrol et. Geri al, düş, duraklat ve efekt ayarını değiştir; eski işaretlerin görünür kalmadığını doğrula. Portre/yatay ekranda kartın kontrol düğmelerini kapatmadığını kontrol et. **Bunlar Unity'de yapılacak doğrulamalardır; yalnızca C# derleyici kontrolü shader'ın veya cihazdaki animasyonun doğru çizildiğini kanıtlamaz.**
