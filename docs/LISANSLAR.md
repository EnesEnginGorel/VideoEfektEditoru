# Bu projeye alınan açık kaynaklar

Bu dosya, **kendi yazmadığımız ama matematiğini/algoritmasını C#'a çevirip projeye aldığımız** açık kaynak işleri listeler.
İkisi de **MIT** lisanslıdır: kopyalamak, değiştirmek, kullanmak serbesttir; tek koşul telif satırının ve lisans metninin kalmasıdır.
Alınan kod, ilgili kaynak dosyanın başında tek satır `// Kaynak: <depo>, MIT (docs\LISANSLAR.md)` ile işaretlidir.
(Paket olarak eklenen kütüphaneler — SkiaSharp, Newtonsoft.Json — NuGet üzerinden gelir ve kendi lisanslarıyla dağıtılır; burada değildir.)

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
