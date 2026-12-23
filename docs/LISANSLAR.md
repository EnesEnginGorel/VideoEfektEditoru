# Bu projeye alınan açık kaynaklar

Bu dosya, **kendi yazmadığımız ama matematiğini/algoritmasını C#'a çevirip projeye aldığımız** açık kaynak işleri listeler.
İkisi de **MIT** lisanslıdır: kopyalamak, değiştirmek, kullanmak serbesttir; tek koşul telif satırının ve lisans metninin kalmasıdır.
Alınan kod, ilgili kaynak dosyanın başında tek satır `// Kaynak: <depo>, MIT (docs\LISANSLAR.md)` ile işaretlidir.
(Paket olarak eklenen kütüphaneler ve ffmpeg en alttaki "Dağıtım paketi" bölümündedir.)

| Ne | Nereden | Projede nerede | Ne için |
|---|---|---|---|
| Penner eğri formülleri (sine, quad, cubic, quart, quint, expo, circ, back, elastic, bounce × in/out/inOut) | glsl-easings — https://github.com/glslify/glsl-easings (Robert Penner'ın easing denklemlerinin GLSL sürümü) | `MyProject.Effects\Easing.cs` | Zarf yükseliş/sönüm ve keyframe eğrileri |
| Kübik Bezier çözücü (`cubic-bezier(x1, y1, x2, y2)`: örnek tablosu + Newton–Raphson + ikiye bölme) | bezier-easing — https://github.com/gre/bezier-easing | `MyProject.Effects\CubicBezier.cs` | Özel (CSS tarzı) eğriler |

Formüller aynı matematiktir; C#'a çevirirken ad verme, sabit yineleme sayısı (belirlenimlilik), Türkçe "gözle ne yapar" yorumları ve
`1 − (1−x)²` gibi eski sonuçlarla **bit bit uyum** için ifade düzeni bize aittir.

> Not (telif satırları): 2026-11-04'te depolardaki LICENSE dosyalarıyla karşılaştırıldı (BM). bezier-easing'in telif satırı birebir aynı.
> glsl-easings'in `LICENSE.md` dosyasında telif satırı YOK (yalnız "This software is released under the MIT license:" + MIT metni);
> yazar `package.json`'dan alındı. Aşağıdaki lisans metinleri depodakiyle aynıdır.

> Esinlenme (kod alınmadı): ışık efektleri v2'nin (flaş, ışık sızıntısı, şok halkası, kıvılcım, strobe) fikirleri — lineer toplama, yumuşak tavan, sıcaklık rampası,
> iki genişlikli hale — öğrencinin VFX Factory ders notlarından esinlenmiştir; hiçbir dış kod kopyalanmamıştır.

---

## glsl-easings

Depo: https://github.com/glslify/glsl-easings
Lisans: MIT
Yazar: Hugh Kennedy (`package.json` "author"; LICENSE dosyasında ayrı telif satırı yok)

```
This software is released under the MIT license:

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

## Robert Penner'ın easing denklemleri (teşekkür)

glsl-easings'teki formüller Robert Penner'ın özgün easing denklemlerinin GLSL'e çevrilmiş hâlidir.
Özgün denklemler: Copyright © 2001 Robert Penner, BSD lisansı (http://robertpenner.com/easing/). Denklemler matematiktir; adlar
(`inQuad`, `outElastic`…) ve aile düzeni ondan gelir. Teşekkürler.

## bezier-easing

Depo: https://github.com/gre/bezier-easing
Lisans: MIT
Telif: Copyright (c) 2014 Gaëtan Renaudeau

```
The MIT License (MIT)

Copyright (c) 2014 Gaëtan Renaudeau

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```


---

## ShaderToy ilk parti (`st_*` yerleşik efektleri)

Öğrencinin ShaderToy arşivinden (`C:\VFX_Referans\shadertoy\ham`) **yalnız dosyasının kendi yorumunda tüm shader için MIT ya da CC0 yazanlar**
dikkate alındı (ShaderToy'un varsayılan lisansı CC BY-NC-SA 3.0'dır; o lisanslılar ve lisans yazmayanlar alınmadı). Kütüphaneye giren her efektin
`.sksl` üst bilgisinde `source`, `license` ve `author` (telif satırı birebir) vardır. İki efekt orijinal shader'dan **uyarlandı** (fonksiyon alınıp
video efektine çevrildi; ayrıntı efekt dosyasının yorumunda); aşağıdaki lisans metinleri arşiv dosyalarındakiyle aynıdır.

| Efekt kodu | Kaynak (arşiv dosyası) | Yazar / telif satırı | Lisans | Ne alındı |
|---|---|---|---|---|
| `st_gokkusagi` | ShaderToy "Smooth HSV" — `s241_smooth_hsv.txt` | Copyright © 2014 Inigo Quilez | MIT | `hsv2rgb_smooth()` (yumuşatılmış HSV→RGB) |
| `st_palet` | ShaderToy "Palettes" — `s174_palettes.txt` | Copyright © 2015 Inigo Quilez | MIT | `pal()` kosinüs paleti ve 7 palet katsayısı |

Arşivdeki öteki MIT/CC0 işaretli dosyalar (çok ağır, video için anlamsız, çok geçişli ya da kaynak zinciri belirsiz) kütüphaneye ALINMADI; gerekçeleri G33 görev raporundadır.

### Inigo Quilez — "Smooth HSV" (`st_gokkusagi`)

```
The MIT License
Copyright © 2014 Inigo Quilez

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

### Inigo Quilez — "Palettes" (`st_palet`)

```
The MIT License
Copyright © 2015 Inigo Quilez

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

---

## shaders.com (G52 · `MyProject.Effects\BuiltIn\sc_*.sksl` ve `BuiltIn\Transitions\sc_*.sksl`)

Depo: https://github.com/shader-effects-inc/shaders · commit `1f71d113ee17c23d77e95ee46a98c3f4fcbef75a` (yerel klondan okundu) · Lisans: MIT · Telif: Copyright (c) 2026 Shader Effects Inc.

Kaynaktaki TypeScript/WGSL bileşenlerinin **matematiği** okunup kendi biçimimizde SkSL olarak yeniden yazıldı (dil farklı; hız için bazı adımlar sadeleştirildi, ayrıntı her dosyanın
yorumunda). Her dosyanın üst bilgisinde `source`, `license`, `author` vardır. **Alınmayanlar:** sitedeki preset/koleksiyon/Pro içerik; `FilmStock` bileşeninin renk tablosu verisi
(`stockLuts.ts`, CC BY-SA 4.0 — MIT değil) — `sc_filmbaski`'nin 10 renk görünümü bize ait formüllerdir, kaynaktan yalnız halasyon ve projektör titremesi fikri taşındı.

| Bizim kod | Onların bileşeni (`packages/core/src/shaders/<Ad>/index.ts`) |
|---|---|
| `sc_solarize` | Solarize |
| `sc_tritone` | Tritone |
| `sc_vibrance` | Vibrance |
| `sc_filmbaski` | FilmStock (LUT verisi hariç) |
| `sc_donmebulanik` | AngularBlur |
| `sc_bokeh` | BokehBlur |
| `sc_kanalbulanik` | ChannelBlur |
| `sc_kademelibulanik` | ProgressiveBlur |
| `sc_dagitma` | DiffuseBlur |
| `sc_oluklucam` | FlutedGlass |
| `sc_camkaro` | GlassTiles |
| `sc_kurelestir` | Spherize |
| `sc_cubukkayma` | BarShift |
| `sc_egme` | Bend |
| `sc_halkadondur` | ConcentricSpin |
| `sc_kutupsal` | PolarCoordinates + RectangularCoordinates |
| `sc_uzatma` | Stretch |
| `sc_perspektif` | Perspective |
| `sc_kosesabit` | CornerPin |
| `sc_ascii` | Ascii |
| `sc_karatahta` | Chalkboard |
| `sc_sikistirma` | CompressionArtifacts |
| `sc_konturlar` | ContourLines |
| `sc_gravur` | Engraving |
| `sc_kagit` | Paper |
| `sc_isilti` | Sparkle |
| `sc_kabartmadoku` | Stone + Wool |
| `sc_suluboya` | Watercolor |
| `sc_yansima` | ReflectivePlane |
| `sc_kapi` (geçiş) | BarnDoors |
| `sc_jaluzi` (geçiş) | VenetianBlinds |
| `sc_dilim` (geçiş) | SliceWipe |
| `sc_saat` (geçiş) | RadialWipe |
| `sc_halka` (geçiş) | RippleWipe |
| `sc_elmas` (geçiş) | DiamondWipe |
| `sc_dama` (geçiş) | CheckerWipe |
| `sc_blok` (geçiş) | BlockDissolve |
| `sc_cubuk` (geçiş) | RandomBars |
| `sc_gurultu` (geçiş) | NoiseDissolve |
| `sc_sayfa` (geçiş) | PagePeel |

```
MIT License

Copyright (c) 2026 Shader Effects Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

---

## Üretici katman shader'ları (G59 · `MyProject.Effects\BuiltIn\Generators\`)

`gradient`, `meshgrad`, `pattern`, `noise`, `plasma`, `aurora`, `lensflare`, `solid` — sekizi de bu proje için **sıfırdan yazıldı**; üçüncü taraf kaynak kodu alınmadı
(shaders.com klonu dahil). Kullanılan matematik (doğrusal karışım, değer gürültüsü + oktav toplamı, en yakın hücre uzaklığı, sinüs plazması) yaygın ders kitabı yöntemidir; bu yüzden ayrı telif satırı yoktur.

---

## Yazı tipleri (G44 · `MyProject.Engine\Fonts\`)

Ekrana yazı çizimi **sistem yazı tipi kullanmaz**: yazı tipi makineden makineye değişir, "aynı belge = bayt bayt aynı kare" sözü tutmazdı.
Aşağıdaki dört aile projeyle gelir (`MyProject.Engine.dll` içine gömülü), **hepsi SIL Open Font License 1.1 (OFL)** ile dağıtılır ve **değiştirilmeden** kullanılır
(OFL: serbestçe kullan/dağıt/gömmek serbest; yazı tipi tek başına satılamaz; lisans metni ve telif satırı korunur — tam metinler `MyProject.Engine\Fonts\OFL-*.txt`).
Dosyalar yazı tiplerinin kendi resmî depolarından ya da `github.com/google/fonts` `ofl/` klasöründen indirildi.

| Ad (`style.font`) | Dosyalar | Kaynak | Telif satırı (OFL.txt'nin ilk satırı, birebir) | Lisans |
|---|---|---|---|---|
| Inter (`Inter`) | `Inter-Regular.ttf`, `Inter-Bold.ttf` (Inter 4.0) | github.com/rsms/inter, sürüm v4.0, `extras/ttf/` | Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter) | SIL OFL 1.1 |
| Noto Sans (`NotoSans`) | `NotoSans-Regular.ttf`, `NotoSans-Bold.ttf` (2.008) | github.com/googlefonts/noto-fonts, `hinted/ttf/NotoSans/`; lisans metni github.com/google/fonts `ofl/notosans/OFL.txt` | Copyright 2022 The Noto Project Authors (https://github.com/notofonts/latin-greek-cyrillic) — yazı tipi dosyasının içindeki satır: Copyright 2015-2021 Google LLC. All Rights Reserved. | SIL OFL 1.1 |
| Anton (`Anton`) | `Anton-Regular.ttf` | github.com/google/fonts `ofl/anton/` | Copyright 2020 The Anton Project Authors (https://github.com/googlefonts/AntonFont.git) | SIL OFL 1.1 |
| Bebas Neue (`BebasNeue`) | `BebasNeue-Regular.ttf` (2.000) | github.com/google/fonts `ofl/bebasneue/` | Copyright © 2010 by Dharma Type. — yazı tipi dosyasının içindeki satır: Copyright 2019 The Bebas Neue Project Authors (https://github.com/dharmatype/Bebas-Neue) | SIL OFL 1.1 |

SHA-256 (dosya bütünlüğü; G44 raporunda da yazılı):

| Dosya | SHA-256 |
|---|---|
| `Inter-Regular.ttf` | `64f8be6e55c37e32ef03da99714bf3aa58b8f2099bfe4f759a7578e3b8291123` |
| `Inter-Bold.ttf` | `0cb1bc1335372d9e3a0cf6f5311c7cce87af90d2a777fdeec18be605a2a70bc1` |
| `NotoSans-Regular.ttf` | `b85c38ecea8a7cfb39c24e395a4007474fa5a4fc864f6ee33309eb4948d232d5` |
| `NotoSans-Bold.ttf` | `c976e4b1b99edc88775377fcc21692ca4bfa46b6d6ca6522bfda505b28ff9d6a` |
| `Anton-Regular.ttf` | `a4ba3a92350ebb031da0cb47630ac49eb265082ca1bc0450442f4a83ab947cab` |
| `BebasNeue-Regular.ttf` | `08e4623805102d819f58601e46e345648846075e363b2ceb23313c2d1c83ec73` |

Her dosyada `ğüşıöçĞÜŞİÖÇ` glifleri vardır (RenderSandbox G44 denetler). Anton ve Bebas Neue tek kalınlıktadır: `weight: bold` istenince normal dosya kullanılır
(yapay kalınlaştırma yok). Noto Sans'ın değişken yazı tipi (variable) sürümü yerine sabit Regular/Bold dosyaları alındı: Skia'nın bu sürümü değişken eksen seçemiyor.

---

## Dağıtım paketi (G108 · `tools\paket\paketle.ps1`)

Kurulum paketinde uygulamayla birlikte dağıtılan, bize ait olmayan dosyalar. Lisans metinleri paketin `lisanslar\` ve `ffmpeg\` klasörlerindedir.

| Ne | Dosyalar | Lisans | Kaynak |
|---|---|---|---|
| ffmpeg, ffprobe ("full" derleme, gyan.dev) | `ffmpeg\ffmpeg.exe`, `ffmpeg\ffprobe.exe` | **GPL v3** (`ffmpeg\LICENSE.txt`) | Derleme: https://www.gyan.dev/ffmpeg/builds/ · kaynak kodunun tam sürümü `ffmpeg\KAYNAK.txt` içinde |
| SkiaSharp 3.116.1 | `SkiaSharp*.dll`, `libSkiaSharp.dll` | MIT | https://github.com/mono/SkiaSharp |
| Newtonsoft.Json 13.0.3 | `Newtonsoft.Json.dll` | MIT | https://github.com/JamesNK/Newtonsoft.Json |
| OpenTK 3.1.0, OpenTK.GLControl 3.1.0 | `OpenTK*.dll` | Open Toolkit lisansı (MIT türü) | https://github.com/opentk/opentk/blob/master/License.txt |
| .NET yardımcı kitaplıkları | `System.Memory.dll`, `System.Buffers.dll`, `System.Numerics.Vectors.dll`, `System.Runtime.CompilerServices.Unsafe.dll` | MIT | https://github.com/dotnet/corefx |

ffmpeg uygulamanın koduna bağlanmaz: ayrı bir program olarak, **değiştirilmeden** çalıştırılır. GPL, ffmpeg'i dağıtanın lisans metnini ve
kaynak koduna giden yolu vermesini ister; paket script'i bu iki dosyayı bulamazsa paket üretmez.
