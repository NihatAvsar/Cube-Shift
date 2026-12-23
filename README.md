# Cube Shift · Atlas

![Cube Shift Atlas: Döner Güverte bölümünün izometrik planı](Docs/cover.svg)

Alt yüzü planla. Devreyi tamamla.

Cube Shift, her yuvarlanışta dörtte bir tur dönen bir küple oynanan **3B mantık bulmacası**. Dönüş sırası ve yaklaşma yönü, aynı kareye vardığında yere hangi yüzün değeceğini değiştirir. Bu yüzden doğru yere ulaşmak yetmez: doğru yüzle, doğru sırada gitmek gerekir.

**50 bölüm · 5 kısım · Unity 6000.4.9f1 · İngilizce ve Türkçe**

## Oyun içi ekran görüntüleri

Unity'de oynanırken alınan gerçek ekran görüntüleri.

### 17. bölüm — Stepwell

![Stepwell: farklı yüksekliklerdeki karolar ve küp](Docs/screenshots/17-stepwell.png)

### 26. bölüm — Second Shift

![Second Shift: renkli düğmeler, köprü ve kilitli hedef](Docs/screenshots/26-second-shift.png)

## Oyundan tasarım önizlemeleri

Aşağıdaki çizimler projenin gerçek bölüm verilerinden ve C# ile oluşturulan oyun geometrilerinden üretilmiştir; Unity Play Mode ekran görüntüsü değildir.

### Beş farklı dünya

![Cube Shift dünyalarının gerçek 3B çevre motifleri](Docs/atlas-worlds.svg)

### Etkileşimli karo ve renk mekanikleri

![Cube Shift karo türleri ve oyun içi işaretleri](Docs/Karo-Isaretleri.svg)

[50 bölümün spoiler içermeyen planlarını incele](Docs/campaign-atlas.svg).

## Oynamaya başla

1. **Kaynak ZIP** aldıysan arşivi çıkar; yazı tipleri ve eklentileri dahil doğrulanmış pakette Git gerekmez. **GitHub’dan alıyorsan** Git LFS kurup depoyu klonla, depo klasöründe `git lfs install --local` ve `git lfs pull` çalıştır. GitHub’ın genel “Download ZIP” düğmesi LFS dosyalarının içeriğini vermeyebilir.
2. Unity Hub’da **Add → Add project from disk** ile, `Assets`, `Packages` ve `ProjectSettings` klasörlerini içeren kökü seç. Önerilen Editor sürümü **6000.4.9f1**. İlk açılış paketleri indirebilir.
3. Unity’de **Play**’e bas. Ana menüden ilk bölümü başlat. Oyun İngilizce açılır; ayarlardan Türkçeye geçebilirsin.

| Eylem | Kontrol |
|---|---|
| Yuvarlan | WASD / yön tuşları, oyun kumandasında yön tuşları veya sol çubuk; dokunmatikte kaydırma veya ekrandaki yönler |
| Son gönüllü hamleyi geri al | Z / Backspace, kumandada sol omuz tuşu veya geri al düğmesi |
| Ara ver / ayarlar | Esc, kumandada Start veya duraklatma düğmesi |
| Bölümün kuralını hatırla | H / bölüm notları; hamle yapmadan önce de açabilirsin |
| Bütün tahtayı görmek | Tab veya RB/R1’i basılı tut: üstten bak; bırak: oyuna dön. Dokunmatikte Duraklat → Tahtanın genel görünümü. Bu sırada süre durur |

Süre sınırı yok. **S derecesi için gereken sayı**, bölümün bağımsız olarak hesaplanan en kısa *gönüllü hamle* sayısı. Buzda otomatik kayma, yaylı karo ve döner tablanın dönüşü ikinci bir girdi sayılmaz. Bir hamleyi geri aldığında küpün yüzleri, karo durumları, devreler, ilerleme koşulları ve hamle sayacı birlikte geri döner.

## Atlas

| Kısım | Bölümler | Ne öğreniyorsun? |
|---|---:|---|
| The Relay Yard | 01–10 | Küp yüzünü renk ve noktalarla okumak, ilk renkli düğme ve geçişler |
| Switchworks | 11–20 | Düğme ve plaka bağlantıları; hangi köprünün ne zaman geçilebilir olduğu |
| Prism Exchange | 21–30 | Renkli kilitlerden geçiş ve sonraki yan yüzü değiştiren döner tabla |
| The Glassway | 31–40 | Tek kullanımlık yolları, buz frenlerini ve yükseklikleri birlikte planlamak |
| Last Light | 41–50 | Birkaç bağımsız devreyi doğru sırayla çalıştırmak ve geri yolu korumak |

[Oyuncu rehberi: yedi örnekle Atlas nasıl okunur?](Docs/Atlas-Rehberi.md) · [Karo işaretleri](Docs/Karo-Isaretleri.svg) · [Beş kısmın 3B çevre motifleri](Docs/atlas-worlds.svg)

[50 bölümün çözümsüz plan paftası](Docs/campaign-atlas.svg) gerçek sahne verisinden çizilir; oyun ekran görüntüsü değildir. Çözümleri görmek istemiyorsan aşağıdaki geliştirici sertifikalarını açmana gerek yok.

[Eski 25 bölümlük incelemeden Atlas’a: ne değişti, neden?](Docs/Analizden-Atlasa.md)

## Kayıt ve erişilebilirlik

- Eski 25 bölümlük sürümde açılan yerler korunur. Eski finali bitirdiysen **26. bölüm** açılır. Yeniden tasarlanan bir bölümün eski rekoru arşivde kalır; yeni kişisel rekor ancak o bölüm yeniden oynanınca başlar.
- Küp yüzlerinde ve etkileşimli zeminlerde işaretler var; renk tek ipucu değil. Ayarlarda azaltılmış efektler, kamera ve ses seçenekleri bulunur.
- Bir bölüm bitince saha rehberinde kendi en iyi rotanı komut komut inceleyebilirsin; rehber bitirmediğin bulmacaların çözümünü göstermez. Düğme ve plakalarda hangi bağlı kapı/köprünün etkilendiği görülebilir; yanlış eşleşmede gereken ve gelen yüzler hem renk hem noktayla yazılır.
- Cihaz kayıt yazma hatası bildirirse sonuç ve sonraki bölüm kilitlenmez: ilerleme oturumda kalır. Uyarıdaki **Kaydı tekrar dene** ile alan açtıktan sonra yeniden kaydedebilirsin. Önceki bir kayıt okunamamışsa oyun onu sessizce ezmez.
- Bir bölümün yalnızca sana ait cihazdaki kayıtları kullanılır. Oyun kaydını silmek ayarlarını silmez. Çevrimiçi hesap veya bir sunucuya kayıt aktarımı yoktur.

## Geliştiriciler için

- **Bir bölüme bak:** Project penceresinde `Assets/Levels/Level_28.asset` gibi bir varlığı seç. Inspector gerçek ızgarayı çizer; bir kareye tıklayarak yüksekliğini, rengini ve bağlantısını gör. **Play this stage · isolated progress** seçeneği oyunu o bölümden, gerçek ilerlemeyi değiştirmeyen bir geçici kayıtla açar. Play Mode’dan çıkınca normal başlangıç menüsü geri gelir.
- **İçerik:** [Bölüm kaynakları](Tools/Content/campaign.txt) okunabilir çizimlerdir. Dışa aktarma ve tekrar üretim için [içerik rehberini](Tools/Content/README.md) kullan. Sahne adları ve eski 25 GUID korunur; 50 sahne aynı oyun düzenini ayrı veriyle kullanır.
- **Doğrulama:** [Test komutları ve sınırlar](Docs/verification.md). [Hamle sertifikaları](Tools/CampaignQA/proof.md) **çözüm içerir**. Python modeli ile gerçek C# denetleyicisinin testleri birbirinden bağımsızdır.
- **Ses:** [Contact Atlas](Tools/Audio/README.md) bu oyun için notalardan ve zarflardan üretilmiştir. Kaynak, tekrar üretim ve seviye ölçümleri depoda; müzik için çevrimiçi servis gerekmez.

Kaynak kod projesidir. Bir Unity Editor/Play Mode çalıştırmasını ya da telefonda oynanışı, yalnızca mantık ve derleme kontrollerine bakarak geçmiş kabul etme.
