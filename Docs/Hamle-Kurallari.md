# Cube Shift: bir hamlenin kuralları

Bir yön seçtiğinde küp o yöne **90° yuvarlanır**. Hareket eden yüzü planlamak için yalnızca renge güvenmen gerekmez: beyaz **1**, mavi **2**, kırmızı **3**, sarı **4**, yeşil **5**, mor **6** noktalıdır. Belirli bir yüz isteyen düğme ve plakalar aynı noktaları taşır. Eşleşme hareketten **sonra**, zemine değen yüz üzerinden yapılır.

Oyun kumandasında **yön tuşları veya sol çubuk** hareket ettirir; **Start** duraklatır.

**Süre ve derece.** Süre, bölümü açarken değil ilk kabul edilen yön komutunda başlar. İlk deneme düşüşle sonuçlansa bile düşünerek geçirdiğin aktif oyun süresi sayılmaya devam eder. Duraklatma, rehber ve uygulamanın arka planda kaldığı süre sayılmaz. Geri almak süreyi geri sarmaz; çıkışa indiğinde saat durur. Yeniden başlatmak yeni bir denemedir. **S derecesi hıza değil hamle sayısına bağlıdır.**

**Art arda yön vermek.** Olağan bir zemine yuvarlanışın son 80 milisaniyesinde klavyeye veya bir yön düğmesine yeniden basarsan ya da sol çubuğu nötrden itersen, oyun tek bir sonraki yönü kabul edebilir. Bitiş hücresinin yanında güvenli bir ilk adım olmalıdır. Her iki komut ayrı ayrı geri alınır. Basılı tutma veya kaydırma otomatik bir komut saklamaz; boşluğa yönelmek istersen mevcut hamlen bitince o yönü seçebilirsin. Buz, sıçrama, döner tabla, düşüş, geri alma veya menü geçişlerinden sonra saklanan yön çalışmaz.

**Z**, **Backspace**, kumandadaki **LB / sol omuz** veya ekrandaki **Geri al / Undo** son oyuncu komutunu geri alır. Buzda dört kare gitmen yine tek komuttur. Düşersen kısa düşüş animasyonundan sonra o komutun başlangıcına dönersin: önceki doğru hamlelerin, açtığın eski kapılar ve geri alma geçmişin silinmez. Sonuç ekranına ulaştıktan sonra tamamlanmış oyunu geriye sarmak yerine bölümü yeniden oynayabilirsin.

![Oyunda kullanılan karo işaretleri ve altı yüzün nokta düzeni](Karo-Isaretleri.svg)

| İşaret / karo | Etki |
|---|---|
| Kare düğme, kapı | Gerekliyse doğru alt yüzle düğmeye in. Aynı devredeki kapılar açılır. Kapalı kapıdan geçiş bir hamle sayılmaz. |
| Halka plaka, köprü | Plaka, bağlı köprüleri açabilir, kapatabilir veya tersine çevirebilir. Bazıları tek kullanımlıktır. Köprü hedefi, düğmeye basınca değil **açık köprünün üstüne indiğinde** tamamlanır. Kapalı köprü geçişi engeller. |
| Kar tanesi / buz | Son hareket yönünde bir kare daha yuvarlanırsın. Buz sürüyorsa zincir devam eder. Kapalı bir yüzeye varmadan durursun; destek bulunmayan kareye kayarsan düşersin. |
| Çift şevron / sıçrama | Geldiğin yönde iki kare daha ilerlersin. Aradaki boşluğu aşabilir ve ara karoyu tetiklemeden geçebilirsin; son karede destek gerekir. Kapalı kapı/köprü veya bir adımdan yüksek bir basamak varsa fırlatma hiç başlamaz. |
| Kırık çizgi / kırmızı karo | Üzerine inince çatlar; plan yaparken ayağının altında kaybolmaz. Çıkınca kalan otomatik adımlar ve sonraki bir oyuncu hamlesi boyunca boşluktur. Sonra döner. Beklemek süreyi doldurmaz. |
| Kum saati / tek kullanımlık karo | İlk gelişte hazırlanır, **ayrılınca** kalıcı olarak çöker. Çıkışa doğrudan adım atıyorsan hedef aynı hamlede sayılır. Geri alma zemini de geri getirir. |
| Dairesel ok / döner tabla | Gerçek bir inişte küpü yukarıdan bakıldığında saat yönünde 90° döndürür. Üst ve alt yüzler değişmez; eski ön yüz sağa gelir. Ek hamle sayılmaz. Sıçrayarak üzerinden geçmek onu çalıştırmaz. |
| Asma kilit / çift baklava | Kilit, eksik bölüm hedefi olduğunu gösterir. Hedefler tamamlandığında işaret değişir. Kazanmak için çıkışın **üstüne inmek** gerekir; yakınına gelmek veya üzerinden atlamak yetmez. |

**Yönler ve yükseklik.** Çözüm kayıtlarında U/R/D/L sırasıyla dünya +Z/+X/−Z/−X yönleridir. Normal veya otomatik bir yuvarlanma bir yükseklik birimi çıkabilir ya da inebilir. Normal ve açık hücreler arasında hamleler basamak yüksekliğine göre değerlendirilir, üstteki dekorun boyutuna göre değil.

**Çıkmaz uyarısı.** Dört komşu hücrenin hiçbiri ilk güvenli adımı karşılamıyorsa geri almayı ya da yeniden başlamayı önerir. Bu bir çözüm yardımcısı değildir: ilk karesi güvenli olan ama devamında boşluğa çıkan bir buz zincirini önceden çözmez.

## Geliştirici notları

- Gerçek bölüm kaynağı `LevelData` varlığıdır. Başlangıçta karolar buradan kurulur; aynı konumda ikinci bir fiziksel sahne kopyası kullanılmaz. `LevelCircuitBinder`, tek bir bağlantı kimliği birden çok kapıyı veya köprüyü kontrol ettiğinde hepsini bağlar.
- `CubeTurnHistory` varsayılan **96** tamamlanmış komut başlangıcı ve ayrı bir bekleyen işlem tutar. Başarısız bir giriş, dolu halkadaki en eski geçerli geri almayı silmez. Engellenen komut sayılmaz. Düşüş ve geri alma giriş kilidini, yönü, fiziksel dönüşü, altı mantıksal yüzü, hareket sayısını, hedef bitlerini ve değişken karoları geri yükler. Eski geçen süre ve kalıcı tamamlanma kaydı geri alınmaz.
- Karoları geri yüklemek giriş/çıkış olaylarını yeniden oynatmaz. Kapı animasyonu mantıksal durumuna oturur; düğmenin geçici ret rengi iptal edilir; köprünün görünümü değişirken algılama alanı küçülmez. SFX, parçacıklar ve geçici süsler geri sarılmaz.
- `Turntable` türü **16**, hedef biti **128**'dir. Gerçek inişte ön=eski sol, sağ=eski ön, arka=eski sağ, sol=eski arka olur. Azaltılmış efektlerde ara dönüş animasyonu yerine doğrudan aynı son duruma geçilir.
- [Kaynak C# regresyonlarını çalıştır](../Tools/TurnQA/README.md) · [Bölüm çözümlerinin bağımsız kontrolü](../Tools/CampaignQA/README.md).

**Kişisel rota.** Bir bölümü bitirdikten sonra aynı bölümü yeniden açıp duraklama menüsündeki rehberden kendi en iyi rotanı adım adım inceleyebilirsin. Çizim her oyuncu komutunun son hücresini ve alt yüzünü gösterir; otomatik hareketler ek komut değildir. Geri aldığın ve düştüğün hamleler çizime girmez. Bu bir çözüm ipucu veya kayıtlı oyunu geri yükleme özelliği değildir. 512 hamleyi aşan bitiriş yine puanlanır; o uzunluğun kişisel rota çizimi kaydedilmez.

<details>
<summary>Geliştirici ve cihaz denemesi: belirli bölümlerde dört kısa kontrol (rota ipucu içerir)</summary>

Yönler klavyedeki oklar veya kumandanın yön tuşları içindir. Bunlar yapılmış donanım testi iddiası değil, gerçek cihazda karşılaştırılacak beklentilerdir. [Tam cihaz kabul listesi](Cihaz-Kontrolu.md).

| Bölüm | Dene | Beklenen |
|---|---|---|
| 01 | Başlamadan önce bekle. **Sağ** yuvarlan, alt yüzü kontrol et; **Geri al** ile başlangıca dön. Sonra **Sağ, Sağ, Yukarı, Yukarı**. | Sağdan sonraki alt yüz sarı 4, başlangıçtaki beyaz 1. Sonuç 4 hamle ve S; ilk hamleden önceki bekleyiş sonuç süresine girmez. |
| 09 | Başlangıçtan **Aşağı, Aşağı, Sağ, Sağ**. Kırmızı zemin az önce arkanda kayboldu. Bekle, sonra **Sol** dene. | Beklemek zemini getirmez. Düşüşten sonra dördüncü hamlenin bitişinde (2,0) kalırsın. Buradan **Yukarı** gerçek bir sonraki hamledir; eski kırmızı karo artık geri gelir. |
| 28 | Başlangıçta yüzleri not et. Bir **Sağ**, sonra **Geri al** ve tekrar **Sağ**. | İlk komut hem yuvarlanmayı hem saat yönünde bir tabla dönüşünü içerir. Yalnızca 1 hamle sayılır; geri almada küpün tüm yüzleri ve tabla hedefi başlangıçtaki hâline döner. |
| 47 | Başlangıçtan **Aşağı, Aşağı, Sağ**. Çıkışı olmayan kare uyarısına bak ve **Geri al**. | Dört ilk adım da güvensiz ya da kapalıdır; uyarı yerindedir. Bir geri alma önceki oynanabilir hücreye döndürür; bölümü sıfırlamak gerekmez. |

</details>
