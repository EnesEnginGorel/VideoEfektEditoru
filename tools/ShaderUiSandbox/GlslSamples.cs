namespace ShaderUiSandbox
{
    /// <summary>
    /// GLSL dönüştürücü (G33) test girdileri. HEPSİ bu proje için elle yazıldı (internetten kopya yok — telif).
    /// Her örnek, dönüştürücünün bir özelliğini dener; hepsi derlenmeli; son ikisi ayrıca doğru satırda uyarı vermeli.
    /// </summary>
    internal static class GlslSamples
    {
        /// <summary>1. ShaderToy renk döngüsü: iTime ile dönen renk tonu videonun üstüne karışır.</summary>
        public const string ColorCycle =
@"// Renk döngüsü: kanallar 120° faz farkıyla dönen bir tonla çarpılır
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = fragCoord / iResolution.xy;
    float t = iTime * 0.8;
    vec3 tint = vec3(sin(t), sin(t + 2.094), sin(t + 4.188)) * 0.5 + 0.5;
    vec3 src = texture(iChannel0, uv).rgb;
    fragColor = vec4(mix(src, src * tint * 1.6, 0.7), 1.0);
}
";

        /// <summary>2. ShaderToy UV dalgası: satırlar sin ile yana kayar. amp = 0 iken çıktı girdinin aynısı olmalı (y yönü testi).</summary>
        public const string UvWave =
@"// UV dalgası: her satır yüksekliğine göre yana kayar
const float amp = 0.015;
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = fragCoord / iResolution.xy;
    uv.x += amp * sin(uv.y * 25.0 + iTime * 4.0);
    fragColor = texture(iChannel0, uv);
}
";

        /// <summary>3. ShaderToy vinyet: fragCoord / iResolution ile merkezden uzaklık.</summary>
        public const string Vignette =
@"void mainImage( out vec4 O, in vec2 U )
{
    vec2 uv = U / iResolution.xy;
    vec2 d = uv - 0.5;
    d.x *= iResolution.x / iResolution.y;   // en-boy oranı: daire, elips değil
    float v = smoothstep(0.85, 0.25, length(d));
    vec4 c = texture(iChannel0, uv);
    O = vec4(c.rgb * v, 1.0);
}
";

        /// <summary>4. ISF parlaklık: INPUTS float + color → iki parametre.</summary>
        public const string IsfBrightness =
@"/*{
  ""DESCRIPTION"": ""Parlaklığı artırır ve renk tonuyla boyar."",
  ""CREDIT"": ""G33 test örneği"",
  ""ISFVSN"": ""2"",
  ""CATEGORIES"": [ ""Color"" ],
  ""INPUTS"": [
    { ""NAME"": ""inputImage"", ""TYPE"": ""image"" },
    { ""NAME"": ""brightness"", ""TYPE"": ""float"", ""LABEL"": ""Parlaklık"", ""DEFAULT"": 0.2, ""MIN"": -1.0, ""MAX"": 1.0 },
    { ""NAME"": ""tintColor"", ""TYPE"": ""color"", ""LABEL"": ""Ton"", ""DEFAULT"": [ 1.0, 0.8, 0.6, 1.0 ] }
  ]
}*/
void main() {
    vec4 c = IMG_THIS_PIXEL(inputImage);
    c.rgb = (c.rgb + brightness) * tintColor.rgb;
    gl_FragColor = c;
}
";

        /// <summary>5. ISF bükme: IMG_NORM_PIXEL + isf_FragNormCoord + bool girdi.</summary>
        public const string IsfBend =
@"/*{
  ""DESCRIPTION"": ""Görüntüyü merkezden dışa (ya da içe) büker."",
  ""INPUTS"": [
    { ""NAME"": ""inputImage"", ""TYPE"": ""image"" },
    { ""NAME"": ""amount"", ""TYPE"": ""float"", ""LABEL"": ""Bükme"", ""DEFAULT"": 0.5, ""MIN"": 0.0, ""MAX"": 1.0 },
    { ""NAME"": ""inward"", ""TYPE"": ""bool"", ""LABEL"": ""İçe"", ""DEFAULT"": false }
  ]
}*/
void main() {
    vec2 uv = isf_FragNormCoord;
    vec2 d = uv - vec2(0.5);
    float r = length(d);
    float k = amount * (inward ? -1.0 : 1.0);
    vec2 bent = vec2(0.5) + d * (1.0 + k * r * r);
    gl_FragColor = IMG_NORM_PIXEL(inputImage, bent);
}
";

        /// <summary>6. #define PI 3.14159 + #version/precision satırları (silinmeli) + sabit sınırlı döngü.</summary>
        public const string DefinePi =
@"#version 300 es
precision highp float;
#define PI 3.14159
#define RAYS 6
// Işın: açıya göre cos ile parlak şeritler (vec2 yorumda kalır)
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = fragCoord / iResolution.xy;
    vec2 c = uv - 0.5;
    float a = atan(c.y, c.x);
    float glow = 0.0;
    for (int i = 0; i < RAYS; i++) {
        glow += 0.5 + 0.5 * cos(a * float(i + 3) + iTime);
    }
    glow /= float(RAYS);
    vec3 col = texture(iChannel0, uv).rgb;
    fragColor = vec4(col + glow * max(0.0, 1.0 - 2.0 * length(c)) * 0.3 * sin(PI * 0.5), 1.0);
}
";

        /// <summary>7. iMouse kullanan: uyarı (iMouse satırı) + yine de derlenir.</summary>
        public const string Mouse =
@"// Fare çevresinde aydınlık bir halka
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = fragCoord / iResolution.xy;
    vec2 m = iMouse.xy / iResolution.xy;
    float d = distance(uv, m);
    vec4 c = texture(iChannel0, uv);
    fragColor = c * (1.0 - 0.5 * smoothstep(0.1, 0.4, d));
}
";

        /// <summary>8. texelFetch kullanan: uyarı (texelFetch satırı).</summary>
        public const string TexelFetch =
@"// Kenar: yan yana iki pikselin farkı
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    ivec2 px = ivec2(fragCoord);
    vec4 a = texelFetch(iChannel0, px, 0);
    vec4 b = texelFetch(iChannel0, px + ivec2(4, 0), 0);
    fragColor = vec4(abs(a.rgb - b.rgb) * 4.0, 1.0);
}
";

        /// <summary>Ad, metin, derlenmeli mi.</summary>
        public static readonly object[][] All =
        {
            new object[] { "ShaderToy renk döngüsü", ColorCycle, true },
            new object[] { "ShaderToy UV dalgası", UvWave, true },
            new object[] { "ShaderToy vinyet", Vignette, true },
            new object[] { "ISF parlaklık", IsfBrightness, true },
            new object[] { "ISF bükme", IsfBend, true },
            new object[] { "#define PI", DefinePi, true },
            new object[] { "iMouse", Mouse, true },
            new object[] { "texelFetch", TexelFetch, true }
        };
    }
}
