# İlk incelemeden Atlas’a

Eski incelemedeki temel soru şuydu: **oyuncu doğru yere gitmenin yanı sıra küpün hangi yüzünün aşağı geleceğini de planlıyor mu?** Eski 25 bölümlük kampanyada ikinci bölümün ipucu yüz hazırlamayı anlatırken, ilk gerçek renk koşulu 21. bölümdeydi. Atlas’ta bu fikir ilk üç bölümün içine alındı.

| Önceki sorun | Oynarken şimdi ne değişiyor? |
|---|---|
| 19 bölümde, bazı engeller yok sayılsa bile S sınırı rota için yetmiyordu. Ayrıca üç bölümün kurallı model rotası eski sınırı aşıyordu. | 50 bölümün her biri için en az oyuncu komutu bağımsız olarak hesaplandı. S o seviyede bitirilebiliyor. Yavaş düşünüp aynı sayıda hamleyle bitirmek S’yi düşürmez. Süre ayrı kişisel rekordur; ilk kabul edilen oyuncu hamlesinden önce çalışmaz. |
| Renkli küp, ilk yirmi bölümde çoğunlukla sıradan bir taş gibi kullanılabiliyordu. | 01 kısa bir dönüş; 02 bir sağ yuvarlanmayla sarı 4’ü zemine getirir; 03 aynı yeşil 5’li düğmeye farklı girişleri karşılaştırır. 04’te aynı yere başka yüzle dönmek gerekir. Buz ve yay birer odada ayrı tanıtılır. |
| Aynı renkte görünen plakalar; basınca hangi kapının etkilendiği belirsizdi. | Altı yüzün sabit nokta işaretleri vardır. Yanlış temasta istenen ve gelen yüz renk *ve* sayı ile gösterilir. Düğme/plaka kabul ettiğinde işaret gerçekten bağlı olan kapı/köprüye gider. Azaltılmış efektlerde hareket yerine durağan uç işaretleri kullanılır. |
| Bazı köprülerin kapalı boyutu iki kez küçültülüyor; hedef kapısı eksik işlerle geçilebiliyordu. | Köprünün algılama alanı sabit ve tam boydur; yalnızca güvertesi değişir. Köprü hedefi yalnızca açık güverteye basınca, çıkış yalnızca zorunlu bölüm işleri bitince sayılır. |
| Geri alma konumu düzeltiyor, fakat devreyi, kırık zemini ve sayacı eskide bırakabiliyordu. | Bir komut bir işlemdir. Buz zinciri, sıçrama ve döner tabla aynı işlemin parçasıdır. Düşüşte veya geri almada küp yüzleri, karo durumları, tamamlanan hedefler ve sayaç birlikte döner. Tamamlanmış süre geriye sarılmaz. |
| Bir sonraki “26” sahnesi olmayan eski ilerleme; test sahneleri ürün listesinde. | Ana menü + 01–50 oynanabilir sahne; 50 sonunda final ve bölüm seçimi. Eski 25’i geçmiş oyuncu 26’dan devam edebilir. Eski düzenin kayıtları yeni puanla karşılaştırılmaz. Sıfırlamak ayrı onay ister. |
| Büyük tahtada rota ve yakındaki kareler aynı kamerayla yeterince okunamıyordu. | Küçük odalar sabit, büyük odalar küp ve komşularına yakın kadraj kullanır. Tab/RB basılıyken üstten bakış, küpün arkasındaki işaretleri açığa çıkarır. Duraklatma menüsündeki **Tahtanın genel görünümü** izometrik/üstten seçimi sunar; dönüşte eski kamera yerini korur. |
| Sert ızgara ve aynı arka plan; tekdüze ses ve her inişte yeni ses/efekt üretimi. | 5 kısmın uzakta kalan, üzerinde yürünemeyen özgün çevre kabartmaları var. Her beş bölümde durağan arka plan, kenar ve nötr dolgu ışığı değişir; yüz ve karo işaretlerinin renkleri değişmez. Zemindeki pahlı kenarlar ve boşluğa taşmayan yumuşak temas gölgesi küpü tahtaya oturtur. Üç uyumlu müzik katmanı ve 15 hareket/temas sesi oyun için sentezlendi; klipler ve kısa efekt kaynakları tekrar kullanılır. |
| İki bitirişte bir reklam denemek bulmaca akışını kesiyordu. | Mevcut Android yapılandırması izin veriyorsa yalnızca 10, 20, 30 ve 40’ın **ilk** başarılı bitişinde hazır bir reklam denenebilir. Gecikirse bırakılır; final ve tekrarlar reklam arası değildir. |

## Tasarım tercihleri

- İlk odayı önerilen 6–8 yerine **4 gönüllü hamlede** tuttuk. İlk yüz kilidini bekletmeden ikinci odada göstermek daha önemliydi. Renk koşulu, tek renkli bir kapı süsü değil: küpün gerçek alt yüzüyle sınanıyor.
- S hem süreyi hem hamleyi aynı anda zorlamıyor. Bu sürümde ayrı bir çevrimiçi hız yarışı veya skor tablosu yok. En iyi süre ile en az hamle cihazda ayrı saklanıyor.
- 26–50 yalnızca eski tahtaların büyütülmüş kopyaları değil. Yükseklik, geçici fren, devre durumu ve yönelim geri dönülebilir seçimler olarak birleşiyor. Döner tabla üst/alt yüzü koruyup dört yan yüzü değiştirir; yeni renk sıraları böyle doğar.
- İlerlemeden bir “ipucu satın alma” sistemi yapılmadı. Saha rehberi işaretleri açıklar. Bir bölümü tamamladıktan sonra kendi en iyi rotanı adım adım görürsün; başkasının çözümü otomatik olarak yerleştirilmez.

**Kanıt sınırı:** [doğrulama notları](verification.md) gerçek varlıklardan üretilen çözümleri, bağımsız modelle karşılaştırılan C# hareketlerini ve derleme denetimlerini ayırıyor. [Gerçek cihaz listesi](Cihaz-Kontrolu.md) hâlâ lisanslı Unity ve fiziksel cihaz gerektiren adımlar içindir. Bu notlar mobil FPS ölçümü veya bir mağaza sürümü sözü değildir.
