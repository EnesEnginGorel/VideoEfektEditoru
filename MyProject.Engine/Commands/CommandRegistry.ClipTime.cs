using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G68 klip zamanı komutları (kayıt). Uygulama: ClipTimeCommands.cs. CommandRegistry'nin statik kurucusu AddClipTimeCommands()'ı üretici ve
    // geçiş kancalarından ÖNCE çağırır (yeni komutlar da kilit/üretici koruması ve geçiş tutarlılığı alsın).
    public static partial class CommandRegistry
    {
        private static void AddClipTimeCommands()
        {
            // setClip: "reverse" alanı eklenir (öteki alanların davranışı aynen)
            CommandDef set = Defs.First(d => d.Info.Name == "setClip");
            set.Info.ArgsSchema["properties"]["reverse"] = BoolSchema("Ters oynatma: kaynak [inMs, outMs) aralığı sondan başa oynar (ses de terstir); hız ve hız rampası aynen çalışır. false = düz. Video ve ses klibinde. İlk oynatmada/dışa aktarmada bir kez ters çalışma kopyası hazırlanır.");
            set.Info.Description += " reverse: true klibi ters oynatır.";
            Action<CommandContext, JObject, string> setOriginal = set.Apply;
            set.Apply = (c, a, p) =>
            {
                if (a["reverse"] == null) setOriginal(c, a, p);
                else ClipTimeCommands.SetClipReverse(c, a, p, setOriginal);
            };
            Func<JObject, string> setKey = set.CoalesceKey;
            set.CoalesceKey = a => a["reverse"] != null ? null : setKey(a);   // ters aç/kapat her biri kendi geri al adımı

            // addClip: donmuş parça (freezeAtMs + durationMs) ve ters klip (reverse) — kopyala/yapıştır ve çoğaltma bunlarla kurar
            CommandDef add = Defs.First(d => d.Info.Name == "addClip");
            add.Info.ArgsSchema["properties"]["freezeAtMs"] = S.Int("Yalnız video medyası: DONMUŞ parça — bu kaynak anındaki kare durationMs boyunca gösterilir (inMs/outMs verilmez).", 0);
            add.Info.ArgsSchema["properties"]["reverse"] = BoolSchema("Klip ters oynasın (video/ses).");
            add.Info.Description += " Donmuş parça için video medyasında freezeAtMs + durationMs verin.";
            Action<CommandContext, JObject, string> addOriginal = add.Apply;
            add.Apply = (c, a, p) => ClipTimeCommands.AddClip(c, a, p, addOriginal);

            Add("freezeFrame",
                "KARE DONDURMA: video klibini atMs'te böler, araya o anda ekranda olan kareyi durationMs boyunca gösteren DONMUŞ parça koyar (sesi yok); sağ parça ve aynı izde " +
                "sağdaki her şey durationMs kadar sağa kayar. Klipteki renk/görünüm efektleri donmuş parçaya da konur. createdIds: [donmuş parça, sağ parça]. Tek geri al adımı. " +
                "ripple:false = KAYDIRMADAN: donmuş parça klibin devamının üstüne yazar (klip aynı anda biter; müzik/yazı izi kaymaz); klibin kalan süresinden uzunsa klibin sonunda biter (uyarı), " +
                "altta bir kareden az kalırsa sağ parça olmaz.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Video klibi kimliği, ör. \"cl_1\"."),
                    ["atMs"] = S.Int("Dondurulacak an, zaman çizgisinde ms (klibin içinde).", 1),
                    ["durationMs"] = S.Int("Donmuş karenin süresi, ms (100–10000; sık kullanım 500–1500).", ClipTimeCommands.FreezeMinMs, ClipTimeCommands.FreezeMaxMs),
                    ["ripple"] = BoolSchema("true (varsayılan): sağdaki her şey donma süresi kadar kayar. false: donmuş parça klibin devamının üstüne yazar, hiçbir şey kaymaz.")
                }, new[] { "id", "atMs", "durationMs" }, null),
                ClipTimeCommands.FreezeFrame, null);

            Add("applySpeedRamp",
                "HAZIR HIZ RAMPASI (yavaşla–hızlan): klibin 'speed' anahtarlarını rampayla değiştirir; klip süresi kaynak aynı kalacak şekilde yeniden hesaplanır. ramp: " +
                string.Join("; ", SpeedRamps.All.Select(r => r.Code + " = " + r.Name + " (" + r.Summary + ")")) + "; none = rampayı kaldır (hız 1). " +
                "fromMs/toMs verilirse (zaman çizgisinde) rampa yalnız o aralığa uygulanır, dışı sabit hızda kalır; verilmezse tüm klip. ripple (varsayılan true): " +
                "aynı izde sağdaki her şey süre farkı kadar kayar. Not: rampalı klipte ses henüz çalınmaz. Tek geri al adımı.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Video klibi kimliği."),
                    ["ramp"] = S.Enum("Rampa kodu.", SpeedRamps.Codes.Concat(new[] { SpeedRamps.None }).ToArray()),
                    ["fromMs"] = S.Int("İsteğe bağlı: aralığın başı, zaman çizgisinde ms.", 0),
                    ["toMs"] = S.Int("İsteğe bağlı: aralığın sonu, zaman çizgisinde ms.", 1),
                    ["ripple"] = BoolSchema("Sağdakiler süre farkı kadar kaysın (varsayılan true); false iken üst üste binerse hata.")
                }, new[] { "id", "ramp" }, null),
                ClipTimeCommands.ApplySpeedRamp, null);
        }
    }
}
