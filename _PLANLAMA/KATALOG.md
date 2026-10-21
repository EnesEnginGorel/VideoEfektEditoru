# KATALOG — Efektler ve Editör Araçları

> CapCut, Alight Motion, Premiere, After Effects, DaVinci Resolve gibi araçlardaki efekt ve özelliklerin listesi,
> bizim motorda **nasıl** yapılacağı ve **hangi taşa** girdiği. Yeni efekt eklemek = bu listeden seçip `.sksl` + `.json` yazmak.
>
> **Teknik tür** (motorun neye ihtiyacı var):
> - **T1** tek geçiş: tek shader, şimdiki motor yeter (G05). Çoğu efekt bu.
> - **T2** çok geçiş: önce bir shader, sonucu başka shader'a (blur, glow, bloom). Motora "passes" desteği gerekir.
> - **TK** çok kare: önceki karelere ihtiyaç var (iz, yankı, datamosh). Motora kare geçmişi (`uPrev`) gerekir.
> - **İK** iki kaynak: iki görüntü arasında (geçişler). Motora ikinci girdi (`image2`) gerekir.
> - **ÜR** üreten: girdi kareye ihtiyaç duymaz, kendi pikselini üretir (parçacık, halka, ışık) → overlay (K-011).
> - **AN** analiz: görüntüyü anlamak gerekir (takip, sabitleme, yüz, otomatik altyazı). **Kapsam dışı** ya da çok sonra.
>
> **Taş:** M1 (ilk gösterim) · M2 (Kasım sonu) · M3 (Aralık) · S (sonra/belki) · ✗ (kapsam dışı)
> **Tür:** B = bozan (alttaki görüntüyü değiştirir, tarif olarak saklanır) · Ü = üreten (pişirilebilir overlay) — bkz. F-004

---

## A. Efektler

### A1. Darbe ve kamera hareketi
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Shake (sarsıntı) | `p += A·sin(2πft)·uEnv` (x/y farklı frekans) | T1 | B | **M1** ✅ G05 |
| Zoom punch | `p = c + (p−c)/(1+s·uEnv)` — bir an içeri zıplama | T1 | B | **M1** |
| Rotate shake | `p = c + rot(θ·sin(2πft)·uEnv)·(p−c)` | T1 | B | M2 |
| Kamera sekmesi (bounce) | dikey ofset, sönümlü yay: `sin·e^(−kt)` sadece y | T1 | B | M2 |
| Wiggle / el kamerası | düşük frekanslı gürültü (`noise(t)`) ile sürekli hafif kayma | T1 | B | M2 |
| Squash & stretch | x'i ölçekle, y'yi ters ölçekle (hacim korunur) | T1 | B | M2 |
| Whip pan (hızlı kaydırma) | büyük yatay kayma + yön blur'u | T2 | B | M3 |
| Dolly zoom hissi | merkez zoom + kenar bükmesi | T1 | B | S |

### A2. Işık
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Flash | `mix(c, renk, uEnv)` | T1 | B | **M1** ✅ G05 |
| Exposure pulse | `c *= 1 + k·uEnv` (parlaklık vuruşu) | T1 | B | **M1** |
| Strobe | kare sayısına göre aç/kapa: `step(0.5, fract(t·hz))` | T1 | B | M2 |
| Glow / Bloom | parlak pikselleri eşikle → bulanıklaştır → `add` | T2 | B | M2 |
| Light leak | yumuşak renkli lekeler (düşük frekans gürültü) + `screen` | ÜR | Ü | M2 |
| Lens flare | merkezden ışık kaynağına eksen üzerinde halkalar/yuvarlaklar | ÜR | Ü | M3 |
| God rays (ışık huzmesi) | ışık kaynağına doğru radyal örnekleme toplamı | T1 (çok örnek) | B | M3 |
| Şok halkası | SDF halka `abs(length(p−c)−r(t)) < w` + sönüm (VFX Factory) | ÜR | Ü | M2 |

### A3. Renk
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Parlaklık / Kontrast / Doygunluk | `(c−0.5)·k+0.5`, gri ile `mix` | T1 | B | **M1** |
| Ton kaydırma (hue shift) | RGB→HSV, h += Δ, geri | T1 | B | **M1** |
| Siyah-beyaz / Sepya | luma `dot(c, (0.299,0.587,0.114))`, sepya matrisi | T1 | B | **M1** |
| Ters çevir (invert) | `1 − c` (zarfla karışım → "negatif flaş") | T1 | B | **M1** |
| Sıcaklık / Tint | R ve B kanalını zıt ölçekle | T1 | B | M2 |
| Duotone / Gradient map | luma → iki/çok renkli rampa | T1 | B | M2 |
| Posterize | `floor(c·n)/n` | T1 | B | M2 |
| Eşik (threshold) | `step(e, luma)` | T1 | B | M2 |
| Renk düzeltme (lift/gamma/gain) | 3 renk tekerleği formülü | T1 | B | M3 |
| LUT (.cube) | 3B renk tablosu doku olarak, `image.eval` ile bak | T1 + doku | B | M3 |
| Seçici renk (tek renk kalsın) | hue uzaklığına göre gri ile karıştır | T1 | B | M3 |

### A4. Glitch ve bozuk dijital
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| RGB kayma | R ve B'yi zıt yöne kaydır | T1 | B | **M1** ✅ G05 |
| Blok glitch | `hash(floor(y/şerit), floor(t·hız))` ile yatay şerit kaydır + kanal ayır | T1 | B | **M1** |
| Scanline | `sin(y·π/aralık)` ile karartma şeritleri | T1 | B | **M1** |
| VHS | yatay titreme + renk kanaması + gürültü + üst/alt bozukluk | T1 | B | M2 |
| CRT | ekran bükmesi + scanline + RGB maske + vinyet | T1 | B | M2 |
| Dijital gürültü | `hash(p, kare)` ile parazit | T1 | B | M2 |
| Pixel sort | parlaklık sırasına göre piksel kaydırma (gerçek sıralama GPU'da zor; yaklaşık) | T2 | B | S |
| Datamosh | hareket vektörleriyle kareleri "akıtmak" | TK + AN | B | ✗ |

### A5. Bükme (distortion)
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Dalga (wave) | `p.x += A·sin(p.y·f + t·hız)` | T1 | B | **M1** |
| Ripple (su halkası) | merkezden uzaklığa göre radyal sinüs | T1 | B | M2 |
| Swirl (girdap) | açı `+= güç·(1−r/R)²` | T1 | B | M2 |
| Bulge / Pinch | `r' = r^k` (k<1 şişir, k>1 sık) | T1 | B | M2 |
| Fisheye / Lens bozulması | `r' = r·(1 + k·r²)` | T1 | B | M2 |
| Sıcak hava (heat haze) | gürültü tabanlı küçük ofset | T1 | B | M2 |
| Ayna (mirror) | `p.x = abs(p.x − c.x) + c.x` | T1 | B | M2 |
| Kaleydoskop | açıyı dilime katla: `mod(θ, 2π/n)` | T1 | B | M3 |
| Kutupsal (polar) | kartezyen ↔ kutupsal koordinat | T1 | B | S |

### A6. Bulanıklık ve keskinlik
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Gaussian blur | ayrık 2 geçiş (yatay + dikey) — ya da Skia'nın `SKImageFilter.CreateBlur` | T2 / Skia | B | M2 |
| Yön blur'u (motion blur) | bir yön boyunca N örnek ortalaması | T1 (çok örnek) | B | M2 |
| Radyal / zoom blur | merkeze doğru N örnek | T1 (çok örnek) | B | M2 |
| Tilt-shift | yüksekliğe göre değişen blur + doygunluk | T2 | B | M3 |
| Keskinleştir (unsharp) | `c + k·(c − blur(c))` | T2 | B | M3 |
| Bokeh | disk çekirdekli blur | T2 | B | S |

### A7. Stilize
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Vinyet | `c *= 1 − |uv−0.5|²·güç` | T1 | B | **M1** |
| Pikselleştir / Mozaik | `p = floor(p/boyut)·boyut + boyut/2` | T1 | B | **M1** |
| Film greni | zamanla değişen `hash` gürültüsü, luma'ya göre | T1 | B | **M1** |
| Letterbox (sinema bandı) | üst/alt siyah bant, zarfla açılıp kapanabilir | T1 | B | **M1** |
| Halftone | ızgara + nokta yarıçapı = luma | T1 | B | M2 |
| Kenar / çizim (sketch) | Sobel operatörü (komşu 8 piksel) | T1 | B | M2 |
| Emboss | yönlü fark | T1 | B | M2 |
| Dither | Bayer matrisi ile eşik | T1 | B | M2 |
| ASCII | hücre luma'sı → karakter dokusundan seç | T1 + doku | B | M3 |
| Toon / Cartoon | posterize + kenar çizgisi | T1 | B | M3 |
| Yağlı boya (Kuwahara) | 4 bölgenin en düşük varyanslısının ortalaması | T1 (çok örnek) | B | S |

### A8. Zaman (çok kare)
| Efekt | Formül özü / nasıl | Tek. | Tür | Taş |
|---|---|---|---|---|
| Echo / iz (trail) | `c = max(c, prev·sönüm)` ya da karışım | TK | B | M3 |
| Frame blend | son N kare ortalaması | TK | B | M3 |
| Stutter / kare tekrar | belirli aralıkta aynı kareyi tut | TK | B | M3 |
| Freeze frame | kareyi dondur (editör aracı da olabilir) | TK | B | M2 |
| Time displacement | satıra göre farklı zamandaki kare | TK | B | S |

### A9. Üreten öğeler (overlay; siyah zemin + add/screen — K-011)
| Öğe | Nasıl | Tek. | Taş |
|---|---|---|---|
| Hız çizgileri (anime speed lines) | merkezden radyal, rastgele açılı ince çizgiler, `hash(açı dilimi, kare)` | ÜR | M2 |
| Kıvılcım / parçacık patlaması | belirlenimli parçacıklar: konum = f(tohum, t) (simülasyon yok, formül) | ÜR | M2 |
| Konfeti | aynı parçacık formülü + dönen dikdörtgenler | ÜR | M3 |
| Yağmur / kar | katmanlı, `fract(y + t·hız)` ile tekrar eden damlalar | ÜR | M3 |
| SDF şekiller (daire, halka, yıldız) | VFX Factory `shapes.glsl` → SkSL (R-10) | ÜR | M2 |
| Gürültü / fraktal arka plan | fbm gürültü | ÜR | M3 |

### A10. Geçişler (iki klip arası)
| Geçiş | Nasıl | Tek. | Taş |
|---|---|---|---|
| Crossfade (çapraz geçiş) | `mix(a, b, progress)` | İK | M3 |
| Dip to black / white | a → renk → b | İK | M3 |
| Wipe / Slide / Push | eşik çizgisi / kaydırma | İK | M3 |
| Zoom geçişi | a büyür + blur → b küçülerek gelir | İK | M3 |
| Circle reveal | SDF daire maske büyür | İK | M3 |
| Glitch geçişi | geçiş anında blok glitch + RGB kayma | İK | M3 |
| Noise dissolve / Luma wipe | gürültü/luma eşiği ile | İK | M3 |
| ~100 hazır geçiş | gl-transitions kütüphanesi (MIT) → SkSL dönüştürme | İK | M3 |

### A11. Anahtarlama ve birleştirme
| Özellik | Nasıl | Taş |
|---|---|---|
| Karışım modları (normal, add, screen, multiply, overlay) | `SKBlendMode` ya da shader | M2 |
| Chroma key (yeşil ekran) | renk uzaklığı → alfa, `smoothstep` ile yumuşak kenar + yeşil taşma bastırma | M3 |
| Luma key | parlaklığa göre alfa | M3 |
| Maske (dikdörtgen, elips, gradyan) | SDF maske ile efekti bölgeye sınırla | M3 |

### A12. Yazı animasyonları
| Animasyon | Nasıl | Taş |
|---|---|---|
| Başlık / alt yazı (statik) | Skia ile metin çizimi, overlay | M2 |
| Daktilo (typewriter) | karakter sayısı = f(t) | M3 |
| Pop / bounce | ölçek zarfı (zoom punch'ın yazıya uygulanmışı) | M3 |
| Dalga yazı | harf başına y ofseti `sin(i + t)` | M3 |
| Glitch yazı | yazıya blok glitch + RGB kayma | M3 |

### A13. Ses efektleri (Faz/M3 — F-006)
| Ses | Nasıl | Taş |
|---|---|---|
| Vuruş (impact / kick) | sinüs + hızla düşen frekans + üstel zarf | M3 |
| Whoosh | gürültü → band geçiren filtre, frekansı kayan | M3 |
| Riser (yükselen gerilim) | frekansı yükselen testere/gürültü | M3 |
| Glitch sesi | kesik kare dalga parçaları | M3 |
| Bip / UI sesi | kısa sinüs + zarf | M3 |
| Ses ses seviyesi, fade in/out, ducking | kazanç zarfı | M3 |

---

## B. Editör araçları (efekt değil, düzenleme işlevi)

| Araç | Ne | Taş |
|---|---|---|
| Video aç, oynat/durdur, zaman kaydırıcısı | temel önizleme | **M1** (G06) |
| Kare kare ileri/geri (← →), J/K/L kısayolları | hassas konumlama | **M1** |
| Zaman çizgisinde paket işaretleri | "şu saniyede bu paket" | **M1** (G10) |
| Dışa aktarma (Movie Maker tarzı) + ilerleme + iptal | kare kare yazım | **M1** (G11) |
| Çözünürlük/en-boy ön ayarları (16:9, 9:16 dikey, 1:1) | sosyal medya çıktıları | M2 |
| Anlık kare kaydet (PNG) | kapak/küçük resim | **M1** |
| Geri al / yinele (undo/redo) | komut deseni | M2 |
| Proje kaydet/aç | `Projects`, `TimelineEvents` | M2 |
| Kes (split), kırp (trim), sil | klip düzenleme | M2 |
| Hız değiştir, ters oynat, hız rampası | zaman yeniden eşleme | M3 |
| Dönüşüm: konum, ölçek, döndürme, opaklık + keyframe | AE/Alight Motion'ın temeli | M3 |
| Kırpma (crop), çevirme (flip) | basit dönüşüm | M2 |
| Çok izli zaman çizgisi (video + overlay + ses) | katmanlar | M3 |
| Yazı / başlık aracı | metin overlay | M2 |
| Sticker / görsel overlay (PNG) | üst katman | M3 |
| Ses dalga formu gösterimi | zaman çizgisinde | M3 |
| Vuruş (beat) algılama → paketleri vuruşa hizala | ses enerjisi tepe tespiti; "darbe" fikrimizle çok uyumlu | S |
| GIF dışa aktarma | ffmpeg palette | M2 |
| Proxy (düşük çözünürlüklü çalışma kopyası) | büyük videolarda hız | S |
| Görüntü sabitleme, hareket takibi, yüz algılama, otomatik altyazı | AN türü | ✗ |
| Arka plan silme (AI) | model gerekir | ✗ |

---

## C. Motorun büyümesi gereken yerler (tablolardan çıkan sonuç)

| İhtiyaç | Hangi efektler açılır | Ne zaman |
|---|---|---|
| **Çok örnek döngüsü** (T1 içinde sabit sınırlı `for`) | yön/radyal blur, god rays, Kuwahara | M2 — motor değişikliği yok, sadece shader |
| **Doku girdisi** (`uniform shader tex`) | LUT, ASCII, VFX Factory dokuları | M2 |
| **Çok geçiş** (`passes` şemada) | Gaussian blur, glow/bloom, tilt-shift, keskinleştir | M2 |
| **Overlay + karışım modu** (`blend: add/screen`) | tüm ÜR öğeleri, ışık sızıntısı, şok halkası | M2 |
| **Kare geçmişi** (`uPrev`) | echo, frame blend, stutter | M3 |
| **İkinci kaynak** (`image2`) | tüm geçişler | M3 |
| **Alfa ve katmanlar** | chroma key, maske, sticker, pişirme | M3 |

**Öneri:** M1 yalnızca T1 efektlerle gider (motor G05'teki haliyle yeter). Bu katalogdaki **M1** satırları
(13 efekt) tek tek `.sksl` + `.json` dosyası; her biri ~20 satır shader. G13 bunları toplu yazacak.
