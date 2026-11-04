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
