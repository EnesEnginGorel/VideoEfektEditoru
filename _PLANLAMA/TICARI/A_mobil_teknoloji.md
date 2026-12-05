# A — Mobil teknoloji yığını araştırması (2026-12-06)

Not: Web aramaları sınırlı sonuç verdi. Kaynağı olmayan her şey "doğrulanamadı" ya da "çıkarım" diye işaretlidir. Kıyaslama sayıları (fps, dışa aktarma hızı) hiçbir kaynakta bulunamadı; bunlar prototipte ölçülmeli.

## 1. Bulgular (kaynaklı)

**React Native + react-native-skia**
- Shopify belgeleri RuntimeEffect'i (SkSL) `Skia.RuntimeEffect.Make` ile destekler; shader `RuntimeShader`/`Shader` ile uygulanır. Kaynak: https://shopify.github.io/react-native-skia/docs/image-filters/runtime-shader
- Video karesi Skia görüntüsü sayılır (Image, ImageShader, Atlas'ta kullanılır). Belgede dosyaya kodlama yok; "ffmpeg ya da react-native-skia-video'ya bak" deniyor. Kaynak: https://www.mintlify.com/shopify/react-native-skia/images/video
- `@azzapp/react-native-skia-video`: `useVideoPlayer`, `useVideoCompositionPlayer` (önizleme), `exportVideoComposition` (kare çizen worklet + bitRate/frameRate/width/height ile dosyaya yazar). README: "hâlâ beta, çok kararsız", kompozisyonda SES YOK, iOS desteği açıkça belirtilmemiş. Kaynak: https://unpkg.com/@azzapp/react-native-skia-video@0.8.3/README.md
- SkSL mevcut .sksl dosyalarının büyük kısmı doğrudan taşınır (aynı dil). Çıkarım: RN'de SkSL "image.eval" yerine child shader/`uniform shader` yazımı aynı; proje kuralları (uniform adı kısıtları) geçerli.
- whisper.rn: whisper.cpp bağlaması; Silero VAD, gerçek zamanlı çeviri, iOS Core ML desteği var. Kaynak: https://www.mintlify.com/mybigday/whisper.rn . Cihazda gerçek hız (RTF) verisi doğrulanamadı.
- AdMob: `react-native-google-mobile-ads` (Invertase) hem eski hem yeni mimariyi destekliyor; Expo SDK 54 + yeni mimaride config plugin hatası bildirimi var. Google'ın kendi RN SDK'sı ayrıca çıkmış (RN 0.85+ ister). Kaynaklar: https://www.npmjs.com/package/react-native-google-mobile-ads , https://developers.google.com/admob/react-native/quick-start . Android için "Next-Gen SDK" 6 Temmuz 2026'da tercih edilen SDK ilan edildi (https://developers.google.com/ads/blog/posts/2026/07/announcing-google-mobile-ads-next-gen); Invertase'in bunu benimseyip benimsemediği doğrulanamadı.

**Flutter**
- Shader'lar GLSL `.frag` (SkSL değil); derleme zamanında arka uca çevrilir. Sadece fragment shader; `sampler2D` ile doku. Impeller Android API 29+'da varsayılan, aksi halde OpenGL'e düşer. Kaynak: https://docs.flutter.dev/ui/design/graphics/fragment-shaders — Sonuç: 127 SkSL dosyası (94+25+8) elle GLSL'e çevrilmeli (SkSL `half4 main(float2)` → GLSL `out vec4`, `eval` → `texture`); yeniden yazım.
- FFmpegKit resmen emekli (README "Temmuz 2026" başlığı); devam: FFmpegKitNext (yalnız kaynak, yazarın); Flutter/RN için topluluk çatalları (`ffmpeg_kit_flutter_new*`, FFmpeg 8.1.x). Resmi son sürümler Eylül 2023. Kaynaklar: https://raw.githubusercontent.com/arthenica/ffmpeg-kit/main/README.md , https://pub.dev/documentation/ffmpeg_kit_flutter_new_min_gpl/latest/ . GPL kodekler (x264) -gpl paketinde; ticari uygulamada GPL lisans riski var (çıkarım — hukuk danışmanlığı gerekir).
- Flutter'da video karesine shader + kodlama için olgun bir yol bulunamadı (doğrulanamadı).

**.NET MAUI / SkiaSharp**
- SkiaSharp 3.0'da MAUI için `SKGLView` (GPU) eklendi; Android/iOS destekli. SkiaSharp 4.0 Preview 1 (28 Nisan 2026, Skia m147); Uno Platform ortak bakımcı oldu. Kaynaklar: https://mono.github.io/SkiaSharp/docs/releases/3.0.0.html , https://devblogs.microsoft.com/dotnet/welcome-to-skia-sharp-40-preview1/
- Mobilde `SKRuntimeEffect` desteği: aramalarda doğrulanamadı. Çıkarım: aynı yerel Skia olduğundan çalışması beklenir, ama GPU yolunda (Ganesh/GL) davranış ve belirlenimlilik ayrıca denenmeli. Video çözme/kodlama için hazır, bakımlı bir MAUI kütüphanesi bulunamadı; MediaCodec/VideoToolbox için Android/iOS bağlama kodu elle yazılır (Xamarin/MAUI "binding").
- Kurtarılan C#: Engine (proje belgesi, komutlar, geri al), Effects (.sksl), müzik/vuruş analizi. Kurtarılamayan: Video (ffmpeg süreci), UI (WinForms).

**Yerel Android (Kotlin)**
- Media3 Transformer: kenarda GL shader programı zinciri; özel `GlShaderProgram`, `MatrixTransformation`; efektler ExoPlayer önizlemesinde de çalışır (`setVideoEffects`). Kaynak: https://developer.android.com/media/media3/transformer/transformations . Donanım MediaCodec kodlama içinde.
- AGSL `RuntimeShader` API 33+ (Android 13); GLSL ES 1.0'a yakın, SkSL'in Android uyarlaması (koordinat başlangıcı sol üst, `eval()` ile child). Kaynak: https://developer.android.com/guide/topics/graphics/agsl . Media3'ün AGSL/RuntimeShader'ı doğrudan efekt olarak desteklediği doğrulanamadı; güvenli yol: kendi GL shader'ı (SkSL→GLSL çevirisi) veya Skia'yı Android'de GL dokusuna çizen özel efekt.
- Android 13+ pazar payı doğrulanamadı (Google dağılım panosuna bakın).

**KMP / Compose Multiplatform**
- Compose iOS 1.8.0 (Mayıs 2025) ile kararlı. Shader: Android AGSL (API 33+), iOS/masaüstü Skia (Skiko, SkSL RuntimeEffect); Skiko Skia m150 (CMP 1.12). Kaynaklar: https://blog.jetbrains.com/kotlin/2025/05/compose-multiplatform-1-8-0-released-compose-multiplatform-for-ios-is-stable-and-production-ready/ , https://proandroiddev.com/how-to-implement-shaders-in-compose-multiplatform-android-ios-desktop-web-c86a36dd9666 . Video çözme/kodlama yine platforma özel (Media3 / AVFoundation) `expect/actual` ile.

## 2. Karşılaştırma tablosu (değerlendirme = benim çıkarımım, ölçülmedi)

| Ölçüt | RN + Skia | Flutter | MAUI + SkiaSharp | Yerel Kotlin+Swift | KMP/Compose MP |
|---|---|---|---|---|---|
| .sksl yeniden kullanım | Doğrudan (aynı dil) | Yok (GLSL'e çevir) | Doğrudan (beklenen, doğrulanamadı) | Android: AGSL ≈SkSL (API33+, küçük uyarlama); iOS: MSL'e yeniden yaz | Android AGSL, iOS SkSL; uyarlama ufak |
| Video çözme/kodlama | Kararsız beta lib + kendi native modülü | FFmpegKit çatalları (GPL/bakım riski) | Elle native bağlama | Media3/AVFoundation: en iyi, donanım kodlayıcı | Platforma özel actual'lar |
| Önizleme/export hız | Orta-iyi (GPU Skia) | İyi UI, video+shader belirsiz | Belirsiz | En iyi | İyi |
| Uygulama boyutu | Orta (~Skia + Hermes) | Orta | Büyük (.NET runtime) | Küçük | Orta |
| Cihaz AI (whisper/VAD) | whisper.rn (Silero VAD dahil) | Topluluk paketleri | Elle bağlama | whisper.cpp JNI/Swift doğrudan | Elle bağlama |
| AdMob | Olgun (Invertase) | Resmi eklenti | Topluluk | Resmi | Resmi, ortak yok |
| LLM ajan başarısı | Çok yüksek (TS) | Yüksek | Orta (MAUI hataları) | Yüksek (Kotlin/Swift ayrı) | Orta |
| Tek kod tabanı | Evet | Evet | Evet | Hayır (2 uygulama) | Evet (mantık+UI) |
| Mevcut C# kurtarma | Yok (yeniden yaz) | Yok | En yüksek | Yok | Yok |

## 3. Masaüstü sürümü ve motor paylaşımı
- C# motoru mobilde ancak MAUI ile yeniden kullanılır; ama video katmanı zaten atılacak ve MAUI'de hazır video kodlama yok. Efektlerin değeri .sksl dosyalarında (dil bağımsız, taşınır) ve belge/komut biçimindedir (JSON, `docs\`); C# kodunun kendisinde değil.
- Önerim (çıkarım): Windows sürümünü bakım moduna al (okul projesi, tanıtım/portföy). Ticari ürün ayrı kod tabanı olsun; paylaşılan şey sözleşmedir: .sksl efektleri + proje JSON şeması + komut adları + test vektörleri (C# motoru "altın referans" üretici olarak kalır: aynı belge → aynı kareler, mobil çıktıyı doğrulamak için).
- Motoru TypeScript'e yeniden yazmak: ~58 komut, geri al/yinele, zaman çizgisi saf mantık; LLM ajanlarıyla makul iş. Ses analizi (vuruş/BPM, LUFS, sessizlik) ise native/WASM ya da basit TS portu gerektirir.

## 4. Öneri

**Yığın: React Native (Expo dev-client, TypeScript) + @shopify/react-native-skia + kendi ince yerel video modülleri (Android: MediaCodec/Media3, sonra iOS: AVFoundation/VideoToolbox) + whisper.rn.**

Neden:
1. SkSL aynı dil: 127 efekti yeniden yazmadan taşırsın; en büyük varlık korunur.
2. Tek kod tabanı Android+iOS; TS'de LLM ajanları en başarılı (çıkarım).
3. AdMob ve cihaz-AI bağlamaları (whisper.rn + Silero VAD) hazır.
4. Yerel Kotlin daha hızlı/güvenli ama iOS'u ikinci kez yazdırır ve shader'ı GLSL'e çevirmeyi gerektirir; tek öğrenci için yük.

Alternatif (daha düşük riskli ama yavaş büyüme): Önce yalnız Android, Kotlin + Media3 + Compose, shader'ı AGSL ile. Skia yolu belirsiz çıkarsa fallback budur.

**MVP mimarisi**
- UI: React Native + Expo (dev-client), Reanimated; zaman çizgisi sade (tek video, kes, altyazı, müziğe senkron otomatik edit).
- Çekirdek (TS paketi): proje JSON şeması (mevcut `schemaVersion`, ms tamsayı), komut/geri al, efekt kaydı.
- Render: react-native-skia `RuntimeEffect` + video kare dokusu; önizleme GPU'da.
- Dışa aktarma: kare kare Skia→`MediaCodec` surface kodlayıcı (kendi native modül; `react-native-skia-video`'nun `exportVideoComposition`'ı ilk deney için, beta ve sessiz); ses ayrı iz olarak mux (MediaMuxer). Kare ham kopyalardan kaçın (GPU doku → kodlayıcı yüzeyi).
- Ses/AI: whisper.rn (tiny/base kuantize; kelime zaman damgaları), Silero VAD ile sessizlik/dolgu kesme, vuruş bulma için küçük native (C++) modül ya da JS'e port.
- Para: react-native-google-mobile-ads (banner + dışa aktarmada interstitial/ödüllü), tek seferlik IAP ile reklamsız (react-native-iap ya da RevenueCat — doğrulanmadı).
- Test: masaüstü C# motoru altın referans; aynı proje → mobil çıktı karşılaştırması.

## 5. Bilinen riskler
1. **Skia→kodlayıcı dışa aktarma yolu:** RN-Skia'da resmi kodlama yok; mevcut lib beta, sessiz (ses yok), iOS belirsiz. Bu en büyük teknik risk; ilk 2 hafta prototiple (1080p30, orta Android) ölç.
2. **Orta seviye telefonda performans:** masaüstü CPU 100 ms/kare kapısı mobil GPU'da farklı davranır; ağır shader'lar (çok örnekli bulanıklık, noise) düşürülmeli. Belirlenimlilik (bayt bayt aynı) GPU'da bırakılmalı. Ölçüm yok.
3. **Bağımlılık/bakım:** FFmpegKit emekli (çatallar, GPL) — kullanma, donanım kodlayıcı + MediaMuxer'a güven; RN yeni mimari + Expo + AdMob eklenti uyumsuzlukları; Apple/Google mağaza politikaları ve reklam politikası (çocuk, izin) incelenmedi.
4. Ek: rekabet (CapCut vb.) ve YouTuber pazarı bu araştırmada ele alınmadı.

## Doğrulanamayanlar
- SkiaSharp'ın Android/iOS'ta `SKRuntimeEffect`/GPU davranışı.
- Media3'ün AGSL `RuntimeShader` efektini doğrudan desteklemesi.
- RN-Skia'da GPU doku → MediaCodec yüzeyi için resmi yol; `react-native-skia-video` iOS durumu ve güncel bakımı.
- whisper.cpp telefon hızları (RTF), Android 13+ pazar payı, Invertase'in Next-Gen AdMob SDK'ya geçişi.
- Flutter'da video karesi + shader + export için olgun paket.

## Kaynaklar
- https://shopify.github.io/react-native-skia/docs/image-filters/runtime-shader
- https://www.mintlify.com/shopify/react-native-skia/images/video
- https://unpkg.com/@azzapp/react-native-skia-video@0.8.3/README.md
- https://raw.githubusercontent.com/arthenica/ffmpeg-kit/main/README.md
- https://pub.dev/documentation/ffmpeg_kit_flutter_new_min_gpl/latest/
- https://docs.flutter.dev/ui/design/graphics/fragment-shaders
- https://devblogs.microsoft.com/dotnet/welcome-to-skia-sharp-40-preview1/
- https://mono.github.io/SkiaSharp/docs/releases/3.0.0.html
- https://developer.android.com/media/media3/transformer/transformations
- https://developer.android.com/guide/topics/graphics/agsl
- https://blog.jetbrains.com/kotlin/2025/05/compose-multiplatform-1-8-0-released-compose-multiplatform-for-ios-is-stable-and-production-ready/
- https://proandroiddev.com/how-to-implement-shaders-in-compose-multiplatform-android-ios-desktop-web-c86a36dd9666
- https://www.mintlify.com/mybigday/whisper.rn
- https://www.npmjs.com/package/react-native-google-mobile-ads
- https://developers.google.com/admob/react-native/quick-start
- https://developers.google.com/ads/blog/posts/2026/07/announcing-google-mobile-ads-next-gen
