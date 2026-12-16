# Açık kaynak efekt ve kod kaynakları — alınabilecekler listesi (tek yer)

> 2026-11-03, BM. Lisanslar GitHub API'den ve sitelerin lisans sayfalarından **doğrulandı** (tahmin değil). Öğrenci: "alınabilecekleri yaz bir yere, unutmayalım".
> Ayrıntılı gerekçe: MIMARI_ONERI_v2 §6c; eksik listesi: EKSIKLER C15, C17, C18. Kararlar: K-012, K-036, K-037.

## Kurallar (her görev promptuna taşınır)
1. **Yalnız izinli lisans:** MIT, BSD, Zlib, Apache-2.0 (NOTICE ile), Unlicense, CC0. GPL / NC / "lisans yok" kodu KOPYALANMAZ.
2. **Her alınan dosyaya** efekt üst bilgisinde `source` (depo + dosya yolu + commit) ve `license` alanı; lisans metni `docs\LISANSLAR.md`'ye (ilk alımda oluşturulur); README'de teşekkür.
3. **Lisanssız / kısıtlı kaynak** (271 ShaderToy, 36 CC BY-NC-SA, LYGIA…): kod alınmaz; tekniği öğrenip KENDİ efektimiz yazılır (K-037, öğrenci izni). VFX Factory'nin 97 teknik kartı bunun için.
4. **Seçerek al:** her efekt 1080p CPU hız kapısından (100 ms; ağır bulanıklık 250 ms) ve bizdeki eşiyle kıyastan geçer. Bizdekinden iyi değilse alınmaz.
5. **Uygun olmayanlar:** fare/imleç etkileşimli, önceki kareye bağlı (durumlu: boids, reaction-diffusion, afterimage), 3B derinlik isteyen (SSAO, SSR, DOF). Belirlenimlilik ve 2B video modelimize uymaz.

## Liste

| # | Kaynak | Ne var | Lisans | Dil | Nasıl alınır | Görev | Durum |
|---|---|---|---|---|---|---|---|
| 1 | **ShaderToy** (C:\VFX_Referans\shadertoy\ham + VFX Factory manifest.json) | 29 izinli shader | 18 MIT + 11 CC0 | GLSL | G33 dönüştürücüsü | G33 (B3) | bekliyor |
| 2 | **gl-transitions** (github gl-transitions/gl-transitions) | **168 geçiş** (silme, çözülme, zoom, kalp, sayfa çevirme…) | 166 MIT + 2 BSD (dosya başına) | GLSL (`from`/`to`) | G33 dönüştürücüsü + klip arası geçiş modeli | G53 (D) | bekliyor (G43'e bağlı) |
| 3 | **pixijs/filters** | 37 filtre: adjustment, advanced-bloom, ascii, bevel, bulge-pinch, color-gradient, color-map, color-overlay, color-replace, convolution, cross-hatch, crt, dot, drop-shadow, emboss, glitch, glow, godray, grayscale, hsl-adjustment, kawase-blur, motion-blur, multi-color-replace, old-film, outline, pixelate, radial-blur, reflection, rgb-split, shockwave, simple-lightmap, simplex-noise, tilt-shift, twist, zoom-blur | MIT | GLSL (.frag) | G33 | G33 (B3) | bekliyor |
| 4 | **three.js** examples/jsm/shaders | ~50: BleachBypass, BrightnessContrast, ColorCorrection, Colorify, DigitalGlitch, DotScreen, Exposure, Film, FreiChen, Halftone, HueSaturation, Kaleido, Luminosity, Mirror, RGBShift, Sepia, SobelOperator, Technicolor, Toon, TriangleBlur, Vignette… (SSAO/SSR/DOF/GTAO/Velocity/Depth UYGUN DEĞİL) | MIT | GLSL | G33 | G33 (B3) | bekliyor |
| 5 | **evanw/glfx.js** | ~20 fotoğraf filtresi: brightness/contrast, curves, denoise, hue/saturation, noise, sepia, unsharp mask, vibrance, vignette, lens blur, tilt shift, triangle/zoom blur, ink, edge work, hexagonal pixelate, dot/color halftone, swirl, bulge/pinch, perspective | MIT | GLSL | G33 | G33 (B3) | bekliyor |
| 6 | **pmndrs/postprocessing** | ~33: ASCII, Bloom, BrightnessContrast, ChromaticAberration, ColorAverage, ColorDepth, DotScreen, Glitch, GodRays, Grid, HueSaturation, **LUT1D/LUT3D**, LensDistortion, Noise, Pixelation, Scanline, Sepia, ShockWave, TiltShift, ToneMapping, Vignette | Zlib | GLSL | G33 | G33 (B3) | bekliyor |
| 7 | **shaders.com** (github shader-effects-inc/shaders) | 200 bileşen; uygun ~150: Adjustments 14, Distortions ~18, Stylize ~25, Blurs 9, Textures 54, Shapes 16 (maske), Transitions 13. Materyaller 23 (yazı/logo gelince). Interactive 16 UYGUN DEĞİL | MIT (motor + bileşenler). **Sitedeki preset/koleksiyon/Pro içerik MIT DEĞİL, ALINMAZ** | TypeScript DSL → WGSL | elle SkSL'e taşıma (dönüştürücü işlemez) | G52 (C) 1. parti ~40 | bekliyor |
| 8 | **gre/bezier-easing** | CSS cubic-bezier çözücü | MIT | JS | algoritma C#'a | G50 (B2) | bekliyor |
| 9 | **glslify/glsl-easings** | Penner eğrileri (~30) | MIT | GLSL | C# + SkSL | G50 (B2) | bekliyor |
| 10 | **stegu/webgl-noise** | simplex/perlin gürültü | MIT | GLSL | prelude'a (ölç: noise2'den hızlı mı) | G41 (B2) | bekliyor |
| 11 | **hughsk/glsl-noise** | gürültü fonksiyonları | MIT | GLSL | prelude adayı | G41 | bekliyor |
| 12 | **Experience-Monks/glsl-fast-gaussian-blur** | hızlı Gauss bulanıklık | MIT | GLSL | bulanıklık efektleri | G52/G33 | bekliyor |
| 13 | **hg_sdf (Mercury)** | SDF şekil/işlem kütüphanesi | MIT | GLSL | maske şekilleri, prelude | G48, G41 | bekliyor |
| 14 | **chr15m/jsfxr** | oyun ses efekti üreteci | Unlicense | JS | C#'a yeniden yazım | Synth (sonra) | bekliyor |
| 15 | **tsparticles** | parçacık hazır ayarları (havai fişek, konfeti, kar…) | MIT | TS | parametre/fikir | G51 (C) | bekliyor |
| 16 | **motion-canvas**, **theatre.js** | kodla animasyon, keyframe/eğri arayüzü | MIT, Apache-2.0 (çekirdek; studio AGPL — alınmaz) | TS | fikir | G43, G50 | — |
| 17 | **Babylon.js** post-process | son işlem shader'ları | Apache-2.0 (NOTICE) | GLSL/TS | G33 | ikincil | — |
| 18 | **halfof8/patterngen-oss** | hareketli desen | MIT | TS/Canvas | fikir + parametre adları | G51 | — |
| 19 | **VFX Factory** (öğrencinin kendi projesi) | flaş/halka overlay'leri, SDF'ler, glow, kıvılcım dersleri, 97 teknik kartı | öğrencinin | GLSL/MD | doğrudan | G41, G51 | bekliyor |
| 20 | Kenney Light Masks / Particle (C:\VFX_Referans\kenney_*) | ışık maskesi + parçacık dokuları | CC0 | PNG | öğretmen/doku (VFX Factory dersi) | G41 | — |
| 21 | **gokayfem/glsl-studies** (+ kardeşi **shader-skills**) | 1000 shader: 40 oyun VFX'i (bıçak savurma, nova, büyü çemberi…), 347 küçük fonksiyon (Oklab, blackbody, filmGrain, ditherTPDF, vinyet, 2B SDF: yıldız/kalp/ay…), LLM ile shader yazma yöntemi (prompt.md, AGENTS.md) | MIT + THIRD_PARTY_NOTICES (Hoskins hash MIT, Quilez MIT) — dağıtımda iki metin de eklenir | GLSL ES 3.00 | doğrudan (port) + yöntem | K1, T4, G78 gerçek deneme | BM 2026-12-16: VFX'ler bağımsız sahne (video girdisi yok) → üretici katmanı + add/screen; döngüler (34–92 adım + gürültü) CPU'da ağır, ölçülecek. Showcase'ler `uint`/PCG hash kullanıyor → hash12/hash31'e çevrilir |

## ALINMAZ (yalnız fikir)
| Kaynak | Neden |
|---|---|
| LYGIA | Prosperity/Patron lisansı: ticari olmayan koşullu, dağıtımda şart |
| Remotion | şirketlere ücretli lisans |
| easings.net | GPL-3.0 (Penner eğrilerini #9'dan al) |
| Kdenlive/MLT, Olive, Shotcut, frei0r | GPL — yalnız davranış fikri |
| shaders.com preset/koleksiyon/Pro | kendi lisans sözleşmesi, yeniden dağıtım yasak |
| ShaderToy "lisans yok" 271 + CC BY-NC-SA 36 | kod alınmaz; teknik öğrenilir → kendi efektimiz (K-037) |
