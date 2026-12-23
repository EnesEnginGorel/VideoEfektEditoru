using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine.Audio.Music;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// T5-1: addMusic — KODLA üretilen arka plan müziği (phonk / trap). addSfx ile aynı kalıp: parça önbelleğe WAV olarak üretilir,
    /// medya havuzuna "synth" tarifiyle girer (dosya silinirse/başka makinede yeniden üretilir) ve ses izine klip konur. TEK geri al adımı.
    /// Parçanın yanına kesin analiz de yazılır: "beats", "placeOnBeats", "beat:8" hemen çalışır (ayrı analyze gerekmez).
    /// </summary>
    internal static class MusicCommands
    {
        public const int MaxSeed = SfxCommands.MaxSeed;

        internal static JObject AddProps()
        {
            return new JObject
            {
                ["style"] = S.Str("Tarz: " + string.Join(", ", MusicCatalog.Codes) + " (açıklamalar ve tempo aralıkları: vfxcli music list)."),
                ["atMs"] = S.Int("Müziğin zaman çizgisinde BAŞLADIĞI an, ms (varsayılan 0).", 0),
                ["bpm"] = S.Int("Tempo. Varsayılan 140; aralık tarza göre (phonk 110..170, trap 110..180)."),
                ["key"] = S.Str("Ton, yalnız minör: \"Am\", \"F#\", \"Bbm\"… Verilmezse tohumdan seçilir."),
                ["seed"] = S.Int("Tohum: aynı tarz + ayar + tohum = aynı parça; farklı tohum = başka bir parça. Verilmezse rastgele seçilir ve belgede saklanır.", 1, MaxSeed),
                ["durationMs"] = S.Int("Parça süresi, ms (" + MusicCatalog.MinDurationMs + ".." + MusicCatalog.MaxDurationMs + "; en az 8 ölçü). Verilmezse atMs'ten zaman çizgisinin sonuna kadar (çizgi boşsa " + MusicCatalog.DefaultDurationMs + ")."),
                ["energy"] = S.Num("Enerji 0..1: hat rulosu sıklığı, 808 distorsiyonu (varsayılan " + MusicCatalog.DefaultEnergy.ToString(CultureInfo.InvariantCulture) + ").", 0, 1),
                ["volume"] = S.Num("Klip ses düzeyi çarpanı (1 = olduğu gibi).", 0, 4),
                ["track"] = S.Str("İsteğe bağlı ses izi kimliği. Verilmezse aralığı boş MEVCUT ses izi, yoksa yeni iz açılır.")
            };
        }

        /// <summary>Zaman çizgisindeki içeriğin sonu (klip + yazı), ms; boşsa 0.</summary>
        private static long ContentEndMs(ProjectDocument doc)
        {
            long end = 0;
            foreach (Track t in doc.Tracks)
            {
                foreach (ClipItem cl in t.Clips) end = Math.Max(end, Timeline.ClipEndMs(cl));
                foreach (TextItem x in t.Texts) end = Math.Max(end, x.StartMs + x.DurationMs);
            }
            return end;
        }

        public static void AddMusic(CommandContext c, JObject a, string p)
        {
            string style = (string)a["style"];
            EngineError bad = MusicCatalog.Validate(style, null, p);
            if (bad != null) { c.Errors.Add(bad); return; }

            var prms = new Dictionary<string, double>(StringComparer.Ordinal);
            if (a["bpm"] != null) prms["bpm"] = CommandContext.Long(a, "bpm");
            if (a["energy"] != null) prms["energy"] = CommandContext.Double(a, "energy");
            if (a["key"] != null)
            {
                int? key = MusicCatalog.ParseKey((string)a["key"]);
                if (key == null)
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.music.couldNotReadTheKey", "Ton anlaşılamadı: '{0}'. Yalnız minör tonlar vardır.", (string)a["key"]), Msg.T("engine.music.eGAmFBbm", "ör. \"Am\", \"F#\", \"Bbm\""), p + ".key");
                    return;
                }
                prms["key"] = key.Value;
            }
            long atMs = a["atMs"] != null ? CommandContext.Long(a, "atMs") : 0;
            int bpm = prms.ContainsKey("bpm") ? (int)prms["bpm"] : MusicCatalog.Find(style).DefaultBpm;
            if (a["durationMs"] != null) prms["durationMs"] = CommandContext.Long(a, "durationMs");
            else
            {
                bad = MusicCatalog.Validate(style, prms, p);   // önce bpm geçerli mi (süre hesabı ona bağlı)
                if (bad != null && bad.Code != ErrorCodes.OutOfRange) { c.Errors.Add(bad); return; }
                long rest = ContentEndMs(c.Doc) - atMs;
                if (rest > 0) prms["durationMs"] = Math.Min(MusicCatalog.MaxDurationMs, Math.Max(MusicCatalog.MinDurationFor(Math.Max(1, bpm)), rest));
            }
            bad = MusicCatalog.Validate(style, prms, p);
            if (bad != null) { c.Errors.Add(bad); return; }

            int seed = a["seed"] != null ? (int)CommandContext.Long(a, "seed") : c.Rng.Next(1, MaxSeed + 1);
            SortedDictionary<string, double> full = MusicCatalog.Resolve(style, prms, seed);
            MessageText error;
            string path = MusicFiles.TryEnsure(style, full, seed, out error);
            if (path == null)
            {
                c.Err(ErrorCodes.RenderFailed, error, Msg.T("engine.music.checkThatTheCacheFolderIs", "önbellek klasörü yazılabilir mi kontrol edin: {0}", Audio.Sfx.SfxFiles.CacheDirectory), p);
                return;
            }

            var spec = new SynthSpec { Kind = style, Seed = seed, Params = full };
            MediaRef media = c.Doc.MediaPool.FirstOrDefault(m => m.Kind == MediaRef.AudioKind && m.Synth != null && m.Synth.SameAs(spec) && m.Path == path);
            if (media == null)
            {
                var ma = new JObject { ["path"] = path, ["kind"] = MediaRef.AudioKind, ["durationMs"] = (long)full["durationMs"] };
                if (!SfxCommands.Run(c, "addMedia", ma, p)) return;
                media = c.Doc.FindMedia(c.Created[c.Created.Count - 1]);
                media.Synth = spec;
            }
            var ca = new JObject { ["media"] = media.Id, ["startMs"] = atMs };
            if (a["track"] != null) ca["track"] = a["track"].DeepClone();
            if (!SfxCommands.Run(c, "addClip", ca, p)) return;
            if (a["volume"] != null)
            {
                ClipItem clip = c.Doc.FindClip(c.Created[c.Created.Count - 1]);
                if (clip != null) clip.Volume = Suggest.ToDouble(a["volume"]);
            }
            c.HistorySummary = Msg.T("engine.history.music", "{0} müzik {1} BPM, {2}", MusicCatalog.Find(style).Name, (int)full["bpm"], MusicCatalog.KeyName((int)full["key"]));
        }
    }
}
