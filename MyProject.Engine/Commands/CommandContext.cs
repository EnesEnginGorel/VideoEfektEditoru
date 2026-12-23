using System;
using System.Collections.Generic;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Bir komutun çalıştığı ortam: ÇALIŞMA KOPYASI belge (başarısızsa atılır) + hata/sonuç listeleri.</summary>
    internal sealed class CommandContext
    {
        public ProjectDocument Doc;
        public IEffectSource Effects;
        public Random Rng;
        public List<EngineError> Errors;
        public WarningList Warnings;
        public List<string> Created;
        /// <summary>G67: komutun geçmiş satırı için isteğe bağlı özeti (örn. niyet komutlarında "32 efekt"); null = HistoryLabels'ın bugünkü özeti.</summary>
        public MessageText HistorySummary;
        /// <summary>G67: komut "belgeyi değiştirmedim" diyor (dryRun): belge de gerçekten aynıysa EditorSession geri al adımı açmaz.</summary>
        public bool NoChange;
        /// <summary>G95: placeOnBeats'in planı (dryRun ya da tek grup); sonuçta "beatPlans" olarak döner.</summary>
        public BeatPlan BeatPlan;
        /// <summary>G99: setTempo'nun sonucu; "tempos" olarak döner.</summary>
        public TempoChange Tempo;
        /// <summary>G106: replaceClipMedia'nın sonucu; "replacedClips" olarak döner.</summary>
        public ClipMediaChange ClipMedia;

        public void Err(string code, MessageText message, MessageText hint, string path)
        {
            Errors.Add(new EngineError(code, message, hint, path));
        }

        public static long Long(JObject a, string name)
        {
            return Convert.ToInt64(((JValue)a[name]).Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        public static double Double(JObject a, string name)
        {
            return Suggest.ToDouble(a[name]);
        }
    }

    /// <summary>Komut tanımı: tanıtım bilgisi + uygulama + (varsa) birleştirme anahtarı.</summary>
    internal sealed class CommandDef
    {
        public CommandInfo Info;
        /// <summary>Doğrulanmış argümanlarla çalışma kopyasını değiştirir; hata varsa c.Errors'a yazar. p = hata yolu öneki ("args" / "batch[2].args").</summary>
        public Action<CommandContext, JObject, string> Apply;
        /// <summary>Art arda aynı anahtarlı komutlar tek geri alma adımında birleşir (kaydırıcı sürüklemek); null = birleşmez.</summary>
        public Func<JObject, string> CoalesceKey;
    }
}
