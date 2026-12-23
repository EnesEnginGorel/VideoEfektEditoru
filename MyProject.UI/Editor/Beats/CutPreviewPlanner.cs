using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>Bir kesme komutunun "uygulasaydık ne olurdu" sonucu.</summary>
    public sealed class CutCommandPreview
    {
        /// <summary>Kapsamdaki kesme sayısı (vuruşa hizalamada).</summary>
        public int Cuts { get; set; }
        /// <summary>Kayacak kesme sayısı.</summary>
        public int Moved { get; set; }
        /// <summary>En büyük kayma, ms.</summary>
        public long MaxShiftMs { get; set; }
        /// <summary>Taşınamayan (vuruş uzak, tutamak yok, klip çok kısalır…) kesme sayısı.</summary>
        public int Skipped { get; set; }
        /// <summary>Eklenecek ses sayısı.</summary>
        public int Sounds { get; set; }
        /// <summary>Motorun uyarıları (atlama nedenleri).</summary>
        public List<string> Warnings { get; } = new List<string>();
        /// <summary>Komut çalışmazsa motorun hatası; yoksa null.</summary>
        public EngineError Error { get; set; }
        /// <summary>Vuruş analizi olmadığı için çalışmıyor.</summary>
        public bool NeedsAnalysis { get { return Error != null && Error.Code == AnalysisAccess.MissingCode; } }
    }

    /// <summary>
    /// T2b: motorda bu komutların "deneme" kipi yok; bu yüzden komut belgenin bir KOPYASINDA çalıştırılıp sonucu sayılır. Canlı belgeye ve
    /// geri al geçmişine dokunulmaz. Kural/hesap yazılmaz: ne olacağına motor karar verir, burası yalnız önce/sonra farkını sayar.
    /// </summary>
    public static class CutPreviewPlanner
    {
        public static CutCommandPreview SnapToBeats(ProjectDocument copy, JObject args)
        {
            var preview = new CutCommandPreview();
            Dictionary<string, long> before = copy.Tracks.SelectMany(t => t.Clips).ToDictionary(c => c.Id, c => c.StartMs, StringComparer.Ordinal);
            preview.Cuts = CutsInScope(copy, args);
            var session = new EditorSession(copy, new BuiltInEffectSource());
            CommandResult r = session.Execute("snapCutsToBeats", (JObject)args.DeepClone());
            preview.Warnings.AddRange(Notes(r));
            if (!r.Ok) { preview.Error = r.Errors[0]; return preview; }
            foreach (ClipItem c in session.Document.Tracks.SelectMany(t => t.Clips))
            {
                long start;
                if (!before.TryGetValue(c.Id, out start) || start == c.StartMs) continue;
                preview.Moved++;
                preview.MaxShiftMs = Math.Max(preview.MaxShiftMs, Math.Abs(c.StartMs - start));
            }
            preview.Skipped = r.WarningItems.Count(EngineText.IsSkippedCut);
            return preview;
        }

        public static CutCommandPreview SfxOnCuts(ProjectDocument copy, JObject args)
        {
            var preview = new CutCommandPreview();
            int before = copy.Tracks.Sum(t => t.Clips.Count);
            var session = new EditorSession(copy, new BuiltInEffectSource());
            CommandResult r = session.Execute("placeSfxOnCuts", (JObject)args.DeepClone());
            preview.Warnings.AddRange(Notes(r));
            if (!r.Ok) { preview.Error = r.Errors[0]; return preview; }
            preview.Sounds = session.Document.Tracks.Sum(t => t.Clips.Count) - before;
            return preview;
        }

        /// <summary>Kullanıcıyı ilgilendiren uyarılar, arayüz dilinde: "yeni iz açıldı" olağan bir bilgidir, atlanır.</summary>
        public static List<string> Notes(CommandResult r)
        {
            return EngineText.Notes(r);
        }

        /// <summary>Kapsamdaki kesmeler: ids verildiyse o kliplerin başındakiler, yoksa kilitsiz video izlerinin hepsi (motorun kapsamıyla aynı).</summary>
        private static int CutsInScope(ProjectDocument doc, JObject args)
        {
            var ids = args["ids"] == null ? null : new HashSet<string>(args["ids"].Select(t => (string)t), StringComparer.Ordinal);
            int n = 0;
            foreach (Track t in doc.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind))
            {
                if (ids == null && t.Locked) continue;
                n += TransitionRules.Cuts(t).Count(cut => ids == null || ids.Contains(cut.Value.Id));
            }
            return n;
        }
    }
}
