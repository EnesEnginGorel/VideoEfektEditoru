using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // Şema 2 komutları (G37): medya havuzu, klip, iz, yazı, grup, tuval, kamera, dönüşüm, maske, keyframe. Biçim: docs\PROJE_BICIMI.md.
    public static partial class CommandRegistry
    {
        private static JObject BoolSchema(string description)
        {
            return new JObject { ["type"] = "boolean", ["description"] = description };
        }

        private static void AddTimelineCommands()
        {
            Add("addMedia",
                "Medya havuzuna dosya ekler (video, ses ya da görüntü). Süre ve boyutu çağıran verir (ffprobe / MediaImporter). Zaman çizgisine koymaz: ardından addClip. Kimlik (md_N) sonuçta döner. PNG dizisi (şeffaf animasyon) için {\"path\":\"…/kare_0001.png\",\"sequence\":true,\"fps\":30}: süre/boyut verilmez, komut diziyi kendisi çevirir.",
                S.Obj(new JObject
                {
                    ["path"] = S.Str("Dosyanın yolu (editörde çalışma kopyası)."),
                    ["kind"] = S.Enum("Medya türü; verilmezse uzantıdan anlaşılır.", MediaRef.Kinds),
                    ["sourcePath"] = S.Str("İsteğe bağlı: kullanıcının açtığı orijinal dosya."),
                    ["durationMs"] = S.Int("Süre, ms (video ve seste zorunlu).", 1),
                    ["width"] = S.Int("Genişlik, piksel (video ve görüntüde zorunlu; döndürme uygulanmış).", 2),
                    ["height"] = S.Int("Yükseklik, piksel (video ve görüntüde zorunlu).", 2),
                    ["hasAudio"] = new JObject { ["type"] = "boolean", ["description"] = "Videoda ses var mı (bilinmiyorsa vermeyin)." },
                    ["sequence"] = BoolSchema("true: 'path' bir PNG dizisinin karesi (kare_0001.png, kare_0002.png …). Dizi ilk numaradan ilk deliğe kadar alınır; şeffaflık korunur."),
                    ["fps"] = S.Any("Yalnız sequence=true iken: dizinin kare hızı, 1–240 (30, 12.5 ya da \"30000/1001\"). Varsayılan 30.")
                }, new[] { "path" }, null),
                TimelineCommands.AddMedia, null);

            Add("addClip",
                "Havuzdaki bir medyayı zaman çizgisine klip olarak koyar: kaynağın [inMs, outMs) aralığı startMs'ten başlar. 'track' verilmezse aynı türde (video/görüntü ya da ses) aralığı boş MEVCUT iz (en üstteki) kullanılır, hiçbirinde yer yoksa YENİ iz açılır. Aynı izde klipler üst üste binemez (hata ipucunda en yakın boş yer). Kimlik (cl_N) döner.",
                S.Obj(new JObject
                {
                    ["track"] = S.Str("İsteğe bağlı iz kimliği (video/görüntü → \"video\" izi, ses → \"audio\" izi)."),
                    ["media"] = S.Str("Medya kimliği, ör. \"md_2\"."),
                    ["startMs"] = S.Int("Zaman çizgisinde başladığı an, ms.", 0),
                    ["inMs"] = S.Int("Kaynakta başlangıç, ms (varsayılan 0; görüntüde yok).", 0),
                    ["outMs"] = S.Int("Kaynakta bitiş (dahil değil), ms (varsayılan medya süresi; görüntüde yok).", 1),
                    ["durationMs"] = S.Int("Yalnız görüntü klibi: ekranda kalma süresi, ms (varsayılan 3000).", 1)
                }, new[] { "media", "startMs" }, null),
                TimelineCommands.AddClip, null);

            Add("moveClip",
                "Klibi (ya da yazıyı) zamanda başka ana ve isteğe bağlı aynı türde başka ize taşır. Üst üste binerse reddedilir; ipucunda en yakın boş yer yazar.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip ya da yazı kimliği, ör. \"cl_2\"."),
                    ["startMs"] = S.Int("Yeni başlangıç, ms.", 0),
                    ["track"] = S.Str("İsteğe bağlı hedef iz kimliği.")
                }, new[] { "id", "startMs" }, null),
                TimelineCommands.MoveClip,
                a => a["id"] != null ? "moveClip|" + (string)a["id"] : null);

            Add("trimClip",
                "Klibin kaynak aralığını değiştirir (kes/kırp): inMs ve/veya outMs. startMs değişmez. Görüntü klibinde yalnız durationMs.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip kimliği."),
                    ["inMs"] = S.Int("Yeni kaynak başlangıcı, ms.", 0),
                    ["outMs"] = S.Int("Yeni kaynak bitişi (dahil değil), ms.", 1),
                    ["durationMs"] = S.Int("Yalnız görüntü klibi: yeni süre, ms.", 1),
                    ["keepContentAnimation"] = BoolSchema("Baş kırpmada (inMs değişirken) klibin keyframe'leri ve klip içi efektleri kaynak içeriğe göre yerinde kalsın (yerel zamanları kayar). Varsayılan false = anahtarlar dokunulmaz. Çağıran, startMs'i aynı kadar (Δkaynak/hız) kaydırmak için ayrıca moveClip yollar.")
                }, new[] { "id" }, null),
                TimelineCommands.TrimClip,
                a => a["id"] != null ? "trimClip|" + (string)a["id"] : null);

            Add("splitAt",
                "Klibi ya da yazıyı zaman çizgisindeki atMs anında ikiye böler: sol parça eski kimliği korur, sağ parça yeni kimlik alır (sonuçta döner). Keyframe'ler ve klip efektleri zamana göre bölünür/kopyalanır. " +
                "Yazıda giriş animasyonu solda, çıkış animasyonu sağda kalır; kelime zamanları kendi parçasına gider (kesime denk gelen kelime solda kalır).",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip ya da yazı kimliği, ör. \"cl_1\", \"tx_1\"."),
                    ["atMs"] = S.Int("Kesim anı, zaman çizgisinde ms (klibin ya da yazının içinde olmalı).", 1)
                }, new[] { "id", "atMs" }, null),
                TimelineCommands.SplitAt, null);

            Add("replaceClipMedia",
                "Klibin DOSYASINI değiştirir; klip aynı klip olarak kalır: kimlik, yer, geçiş, efekt, keyframe, dönüşüm, grup korunur. Ekrandaki süre elden geldiğince aynıdır; yeni dosya kısaysa klip kısalır, " +
                "arkasındakiler kaymaz (kısalan klibin sonundaki geçiş ve dışında kalan klip efekti kalkar). Görüntüye geçince hız, ters oynatma ve ses ayarı düşer. Eski dosya havuzda kalır (removeMedia ile çıkarılır). " +
                "Yeni dosyayı önce addMedia ile havuza ekleyin. Sonuçta \"replacedClips\": eski ve yeni süre. Tek geri al adımı.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip kimliği, ör. \"cl_1\"."),
                    ["media"] = S.Str("Yeni medyanın kimliği, ör. \"md_3\"."),
                    ["keepRange"] = BoolSchema("true: kaynak aralığı (inMs/outMs) korunur; aynı videonun başka kopyası verildiğinde. false (varsayılan): yeni dosya başından oynar.")
                }, new[] { "id", "media" }, null),
                ClipMediaCommands.Replace, null);

            Add("removeMedia",
                "Hiçbir klipte kullanılmayan medyayı havuzdan çıkarır; diskteki dosyaya dokunmaz. Kullanılıyorsa hata, hangi kliplerde olduğu yazar. Kimliği bir daha kullanılmaz.",
                S.Obj(new JObject { ["id"] = S.Str("Medya kimliği, ör. \"md_2\".") }, new[] { "id" }, null),
                ClipMediaCommands.Remove, null);

            Add("setClip",
                "Klibin hızını, ses düzeyini ve ses yumuşak giriş/çıkışını değiştirir. Hız klibin zaman çizgisindeki süresini değiştirir ((out−in)/hız).",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip kimliği."),
                    ["speed"] = TimelineCommands.Range("Oynatma hızı (1 = normal, 2 = iki kat hızlı; geri sarma yok)", "speed"),
                    ["volume"] = TimelineCommands.Range("Ses düzeyi çarpanı (1 = orijinal, 0 = sessiz)", "volume"),
                    ["fadeInMs"] = S.Int("Sesin sıfırdan yükselme süresi, ms.", 0),
                    ["fadeOutMs"] = S.Int("Sesin sıfıra inme süresi, ms.", 0),
                    ["blend"] = S.Enum("Karışım modu (video/görüntü klibi): " + string.Join(", ", BlendModes.Names) + ". normal = örter; add/screen ışık gibi toplanır/aydınlatır; multiply karartır.", BlendModes.Names)
                }, new[] { "id" }, null),
                TimelineCommands.SetClip,
                a => a["id"] != null ? "setClip|" + (string)a["id"] : null);

            Add("setTransform",
                "Video/görüntü klibinin ya da yazının tuvaldeki yerini değiştirir: x,y (merkez, 0–1), scale (1 = tuvale sığar), rotationDeg, opacity; klipte ayrıca flipH, flipV, crop, anchorX/anchorY (ölçek ve dönmenin çevresinde olduğu odak noktası, ör. yüz). Verilmeyenler değişmez.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip ya da yazı kimliği."),
                    ["x"] = TimelineCommands.Range("Merkezin yatay yeri, tuvale oran", "transform.x"),
                    ["y"] = TimelineCommands.Range("Merkezin dikey yeri, tuvale oran", "transform.y"),
                    ["scale"] = TimelineCommands.Range("Boyut çarpanı", "transform.scale"),
                    ["rotationDeg"] = TimelineCommands.Range("Dönme, derece (saat yönü)", "transform.rotationDeg"),
                    ["anchorX"] = S.Num("Yalnız klip: odak noktasının yatay yeri, klibin kendi içinde (0 = sol, 0.5 = orta, 1 = sağ). Ölçek ve dönme değişirken bu nokta yerinde kalır.", 0, 1),
                    ["anchorY"] = S.Num("Yalnız klip: odak noktasının dikey yeri, klibin kendi içinde (0 = üst, 0.5 = orta, 1 = alt).", 0, 1),
                    ["flipH"] = new JObject { ["type"] = "boolean", ["description"] = "Yatay aynala." },
                    ["flipV"] = new JObject { ["type"] = "boolean", ["description"] = "Dikey aynala." },
                    ["opacity"] = TimelineCommands.Range("Opaklık", "transform.opacity"),
                    ["crop"] = TimelineCommands.CropSchema()
                }, new[] { "id" }, null),
                TimelineCommands.SetTransform,
                a => a["id"] != null ? "setTransform|" + (string)a["id"] : null);

            Add("setCanvas",
                "Çıktı tuvalinin boyutunu ve arka plan rengini ayarlar. Hazır oranlar (1080 tabanlı): \"9:16\" = 1080x1920, \"16:9\" = 1920x1080, \"1:1\" = 1080x1080, \"4:5\" = 1080x1350. Boyutlar çift sayı olmalı.",
                S.Obj(new JObject
                {
                    ["aspect"] = S.Enum("Hazır oran (width/height yerine).", "9:16", "16:9", "1:1", "4:5"),
                    ["width"] = S.Int("Genişlik, piksel (çift sayı).", 2, 8192),
                    ["height"] = S.Int("Yükseklik, piksel (çift sayı).", 2, 8192),
                    ["background"] = S.Str("Arka plan rengi \"#RRGGBB\" (videonun kaplamadığı yerler).")
                }, null, null),
                TimelineCommands.SetCanvas, null);

            Add("setCamera",
                "Tüm tuvale uygulanan kamerayı ayarlar: x,y (bakılan nokta, 0–1), zoom (1 = olduğu gibi), rotationDeg, shake {amp, freq, seed}. Verilmeyenler değişmez.",
                S.Obj(new JObject
                {
                    ["x"] = TimelineCommands.Range("Bakılan noktanın yatay yeri", "x"),
                    ["y"] = TimelineCommands.Range("Bakılan noktanın dikey yeri", "y"),
                    ["zoom"] = TimelineCommands.Range("Yakınlaştırma", "zoom"),
                    ["rotationDeg"] = TimelineCommands.Range("Dönme, derece", "rotationDeg"),
                    ["shake"] = S.Obj(new JObject
                    {
                        ["amp"] = TimelineCommands.Range("Titreme genliği, tuvalin kısa kenarına oran", "shake.amp"),
                        ["freq"] = TimelineCommands.Range("Titreme sıklığı, Hz", "shake.freq"),
                        ["seed"] = S.Int("Titreme tohumu.", 0, 16777215)
                    }, null, "Kamera titremesi; verilmeyen alanlar değişmez.")
                }, null, null),
                TimelineCommands.SetCamera,
                a => "setCamera");

            Add("setMotionBlur",
                "Hareket bulanıklığı: x, y, ölçek ya da dönme (kamerada zoom ve sarsıntı da) keyframe/modülatörle değişirken görüntü gerçek kameradaki gibi iz bırakır; durunca kendiliğinden keskinleşir, ayrı bulanıklık efekti gerekmez. " +
                "'id' yoksa bütün projenin varsayılanı; 'id' verilirse o klip, yazı ya da kamera kendi değeriyle ezer. Hareket etmeyen öğede etkisi yoktur.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Klip (cl_), yazı (tx_) ya da \"camera\". Verilmezse projenin varsayılanı."),
                    ["amount"] = S.Num("Deklanşörün açık kaldığı pay: 0 = yok, 0.5 = film (180°), 1 = en uzun iz (360°).", 0, 1),
                    ["inherit"] = BoolSchema("true: öğenin kendi değeri silinir, projenin varsayılanı geçerli olur ('amount' yerine).")
                }, null, null),
                TimelineCommands.SetMotionBlur,
                a => a["amount"] != null ? "setMotionBlur|" + (string)a["id"] : null);

            Add("setMask",
                "Efekt öğesine ya da video/görüntü klibine maske koyar (yalnız o bölgeye uygulanır) ya da null ile kaldırır. Şekiller: rect, ellipse. Maske değişince eski mask.* keyframe'leri silinir.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Efekt ya da klip kimliği."),
                    ["mask"] = S.Any("{\"shape\":\"rect|ellipse\",\"x\":0.5,\"y\":0.5,\"w\":1,\"h\":1,\"feather\":0,\"invert\":false} (0–1; feather 0–0.5) ya da null.")
                }, new[] { "id", "mask" }, null),
                TimelineCommands.SetMask, null);

            Add("setKeyframe",
                "Bir sayı alanına zaman anahtarı koyar (aynı tMs varsa değiştirir). tMs öğenin KENDİ başlangıcına göredir (kamerada proje başından). ease = bu anahtardan sonraki parçanın eğrisi. Yol örnekleri: \"intensity\", \"params.amplitude\", \"transform.x\", \"transform.crop.l\", \"mask.w\", \"speed\", \"volume\"; kamerada id \"camera\", yol \"zoom\", \"shake.amp\".",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Öğe kimliği (fx_/cl_/tx_) ya da \"camera\"."),
                    ["path"] = S.Str("Alan yolu, ör. \"params.amplitude\"."),
                    ["tMs"] = S.Int("Anahtarın anı, öğenin başına göre ms.", 0),
                    ["v"] = S.Num("O andaki değer (alanın aralığında)."),
                    ["ease"] = S.Str("Sonraki parçanın eğrisi (varsayılan linear). " + EffectCommands.CurveHelp)
                }, new[] { "id", "path", "tMs", "v" }, null),
                TimelineCommands.SetKeyframe,
                a => a["id"] != null && a["path"] != null && a["tMs"] != null ? "setKeyframe|" + (string)a["id"] + "|" + (string)a["path"] + "|" + a["tMs"].ToString() : null);

            Add("setKeyframes",
                "Bir öğeye tek komutta birçok zaman anahtarı koyar (vuruşta zoom dizisi, kayarak giriş gibi). Anahtarlar farklı alanlarda olabilir; aynı alan ve anda anahtar varsa değişir, ötekiler kalır. " +
                "Hepsi ya da hiçbiri uygulanır, tek geri al adımıdır; hatalar hangi anahtarda olduğunu yazar (keys[3].v). Kurallar setKeyframe ile aynı.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Öğe kimliği (fx_/cl_/tx_) ya da \"camera\"."),
                    ["keys"] = S.Arr(S.Obj(new JObject
                    {
                        ["path"] = S.Str("Alan yolu, ör. \"transform.scale\"."),
                        ["tMs"] = S.Int("Anahtarın anı, öğenin başına göre ms.", 0),
                        ["v"] = S.Num("O andaki değer (alanın aralığında)."),
                        ["ease"] = S.Str("Sonraki parçanın eğrisi (varsayılan linear). Adlar setKeyframe'deki gibi.")
                    }, new[] { "path", "tMs", "v" }, null), "Anahtarlar, ör. [{\"path\":\"transform.scale\",\"tMs\":0,\"v\":1.4,\"ease\":\"outExpo\"},{\"path\":\"transform.scale\",\"tMs\":300,\"v\":1}]", 1)
                }, new[] { "id", "keys" }, null),
                TimelineCommands.SetKeyframes, null);

            Add("removeKeyframe",
                "Bir anahtarı siler. Son anahtar silinince alan düz sayıya döner (o anahtarın değeriyle).",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Öğe kimliği ya da \"camera\"."),
                    ["path"] = S.Str("Alan yolu."),
                    ["tMs"] = S.Int("Silinecek anahtarın anı.", 0)
                }, new[] { "id", "path", "tMs" }, null),
                TimelineCommands.RemoveKeyframe, null);

            Add("clearKeyframes",
                "Bir alanın bütün anahtarlarını siler; alan ilk anahtarın değerinde sabit kalır.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Öğe kimliği ya da \"camera\"."),
                    ["path"] = S.Str("Alan yolu.")
                }, new[] { "id", "path" }, null),
                TimelineCommands.ClearKeyframes, null);

            Add("addText",
                "Zaman çizgisine yazı ekler. 'track' verilmezse yeni yazı izi açılır. text düz metindir; style serbest nesnedir (olduğu gibi saklanır). Kimlik (tx_N) döner.",
                S.Obj(new JObject
                {
                    ["track"] = S.Str("İsteğe bağlı yazı izi kimliği."),
                    ["text"] = S.Str("Yazı (düz metin; {…} yer tutucuları olduğu gibi saklanır)."),
                    ["startMs"] = S.Int("Başlangıç, ms.", 0),
                    ["durationMs"] = S.Int("Ekranda kalma süresi, ms.", 1),
                    ["transform"] = TimelineCommands.TextTransformSchema(),
                    ["style"] = S.FreeObj("Yazı stili (font, sizePx, color, stroke, shadow, box, align, in/out…; alanlar setTextStyle'da). Doğrulanır; verilmeyen alan varsayılan."),
                    ["words"] = new JObject { ["type"] = "array", ["description"] = "İsteğe bağlı kelime zamanları (kopyalama için): [{\"text\",\"startMs\",\"durationMs\"}], zamanlar yazının başına göre; artan, örtüşmeyen, süre içinde. Normalde splitWords + setWord kullanılır." }
                }, new[] { "text", "startMs", "durationMs" }, null),
                TimelineCommands.AddText, null);

            Add("setText",
                "Yazının metnini, zamanını ya da biçimini değiştirir. Yeri için setTransform.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Yazı kimliği, ör. \"tx_1\"."),
                    ["text"] = S.Str("Yeni metin."),
                    ["startMs"] = S.Int("Yeni başlangıç, ms.", 0),
                    ["durationMs"] = S.Int("Yeni süre, ms.", 1),
                    ["style"] = S.FreeObj("Yeni stil nesnesi (TÜMÜYLE değiştirir; birleştirmek için setTextStyle, hazır stil için applyTextStyle)."),
                    ["blend"] = S.Enum("Karışım modu: " + string.Join(", ", BlendModes.Names) + ".", BlendModes.Names)
                }, new[] { "id" }, null),
                TimelineCommands.SetText,
                a => a["id"] != null ? "setText|" + (string)a["id"] : null);

            Add("groupItems",
                "Öğeleri (efekt/klip/yazı) bir grupta birlikte tutar (kombo). Öğeler yerinde kalır; bir öğe en fazla bir grupta olur. Kimlik (gr_N) döner.",
                S.Obj(new JObject
                {
                    ["ids"] = S.Arr(S.Str("Öğe kimliği."), "Gruplanacak öğeler.", 1),
                    ["label"] = S.Str("İsteğe bağlı grup adı.")
                }, new[] { "ids" }, null),
                TimelineCommands.GroupItems, null);

            Add("ungroup",
                "Grubu çözer; öğeler yerinde kalır.",
                S.Obj(new JObject { ["id"] = S.Str("Grup kimliği, ör. \"gr_1\".") }, new[] { "id" }, null),
                TimelineCommands.Ungroup, null);

            Add("addTrack",
                "Boş iz ekler. Video izi son video izinin hemen üstüne, diğerleri en üste konur (iz listesi ALTTAN ÜSTE çizim sırasıdır; effects izi kendinden önceki her şeye uygulanır). Kimlik döner.",
                S.Obj(new JObject
                {
                    ["kind"] = S.Enum("İz türü.", ProjectDocument.TrackKinds),
                    ["index"] = S.Int("İsteğe bağlı: iz listesindeki yeri (0 = en alt, iz sayısı = en üst). Verilmezse yukarıdaki kural.", 0)
                }, new[] { "kind" }, null),
                TimelineCommands.AddTrack, null);

            Add("setTrack",
                "Video ya da ses izinin ses ayarı: volume (0–2 çarpan, 1 = olduğu gibi, 0,5 = −6 dB), muted (iz susar), solo (solo olmayan izler susar). Verilmeyen alan değişmez. Klip düzeyi ses için setClip.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Video ya da ses izinin kimliği, ör. \"trk_a1\"."),
                    ["volume"] = S.Num("İz ses düzeyi çarpanı (0..2; 1 = olduğu gibi).", 0.0, 2.0),
                    ["muted"] = new JObject { ["type"] = "boolean", ["description"] = "true = iz sessiz." },
                    ["solo"] = new JObject { ["type"] = "boolean", ["description"] = "true = yalnız solo izler duyulur." },
                    ["locked"] = new JObject { ["type"] = "boolean", ["description"] = "true = iz kilitli: öğeleri seçilir ama değiştiren komutlar TRACK_LOCKED ile reddedilir (G43-c)." },
                    ["hidden"] = new JObject { ["type"] = "boolean", ["description"] = "true = iz gizli (video/yazı/efekt izi): önizlemede ve dışa aktarmada çizilmez; sesi etkilenmez (G43-c)." }
                }, new[] { "id" }, null),
                TimelineCommands.SetTrack,
                // Yalnız ses düzeyi sürüklemesi birleşir; Sessiz/Solo tıklaması her zaman kendi geri al adımıdır
                a => a["id"] != null && a["volume"] != null && a["muted"] == null && a["solo"] == null ? "setTrack|" + (string)a["id"] + "|volume" : null);

            Add("removeTrack",
                "Boş izi siler. Doluysa hata (önce öğelerini removeItem ile silin); belgedeki son efekt izi silinmez.",
                S.Obj(new JObject { ["id"] = S.Str("İz kimliği, ör. \"trk_a2\".") }, new[] { "id" }, null),
                TimelineCommands.RemoveTrack, null);

            Add("moveKeyframe",
                "Anahtarı zamanda taşır; değer ve eğri korunur. 'path' verilmezse o anda (fromMs) anahtarı olan bütün yollar birlikte taşınır. Hedef ms'de aynı yolda anahtar varsa hata. Zamanlar öğenin kendi başlangıcına göredir (kamerada proje başından).",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Öğe kimliği (fx_/cl_/tx_) ya da \"camera\"."),
                    ["path"] = S.Str("İsteğe bağlı alan yolu; yoksa fromMs'deki bütün yollar."),
                    ["fromMs"] = S.Int("Taşınacak anahtarın şimdiki anı, ms.", 0),
                    ["toMs"] = S.Int("Yeni an, ms.", 0)
                }, new[] { "id", "fromMs", "toMs" }, null),
                TimelineCommands.MoveKeyframe, null);

            Add("moveTrack",
                "İzi listede başka sıraya taşır (0 = en alttaki). Sıra çizim sırasıdır: üstteki iz alttakinin üstüne çizilir, effects izi yalnız altındakileri etkiler.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("İz kimliği."),
                    ["index"] = S.Int("Yeni sıra, 0 tabanlı.", 0)
                }, new[] { "id", "index" }, null),
                TimelineCommands.MoveTrack, null);

            Add("moveToLayer",
                "Öğeleri (iz efekti, klip, yazı, ses) başka katmana taşır; isteğe bağlı zamanda da kaydırır. Hedef olarak track, newTrackAt, direction'dan TAM BİRİ verilir. " +
                "Yer doluysa öğe reddedilmez: hemen yanına aynı türde yeni iz açılır. Hiçbir öğe silinmez ya da kısalmaz; keyframe, maske, modülatör, grup ve kimlik aynen kalır. " +
                "Aynı izden gelen öğeler birlikte kalır, seçilenlerin alt/üst sırası korunur. Boşalan iz kalkar (son effects/video izi, kilitli, gizli ya da ses ayarı değişmiş iz kalır). " +
                "Efekt yalnız altındaki katmanları etkiler: videonun üstüne alınca onu da etkiler, altına alınca etkilemez. createdIds: açılan izler. Tek geri al adımı.",
                S.Obj(MoveToLayerCommand.Props(), new[] { "ids" }, null),
                MoveToLayerCommand.Apply, null);
        }

        /// <summary>
        /// listCurves SORGUSU (belgeyi değiştirmez, geri al adımı açmaz; bu yüzden komut listesinde değil):
        /// [{ "name", "family", "kind": "in|out|inOut|classic|custom", "description" }]. LLM/MCP eğri adlarını buradan öğrenir;
        /// cubic-bezier(x1, y1, x2, y2) örneği son satırdır.
        /// </summary>
        public static JArray ListCurves()
        {
            var arr = new JArray();
            foreach (MyProject.Effects.EasingInfo i in MyProject.Effects.Easing.Catalog)
                arr.Add(new JObject { ["name"] = i.Name, ["family"] = i.Family, ["kind"] = i.Kind, ["description"] = i.Description });
            arr.Add(new JObject
            {
                ["name"] = "cubic-bezier(0.25, 0.1, 0.25, 1)",
                ["family"] = "custom",
                ["kind"] = "custom",
                ["description"] = MyProject.Effects.Easing.Describe("cubic-bezier(0.25, 0.1, 0.25, 1)") + " Yazım: cubic-bezier(x1, y1, x2, y2); x1, x2 0..1; y1, y2 -1..2. Bu örnek CSS 'ease'tir."
            });
            return arr;
        }

        public static string ListCurvesJson()
        {
            return ListCurves().ToString(Newtonsoft.Json.Formatting.Indented);
        }
    }
}
