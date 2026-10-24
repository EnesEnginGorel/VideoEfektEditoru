using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    public sealed class MediaRef
    {
        /// <summary>Çalışma kopyası (önizleme/render bunu okur).</summary>
        public string Path { get; set; }
        /// <summary>Kullanıcının açtığı ORİJİNAL video (isteğe bağlı; yoksa null). Çalışma kopyası silinirse buradan yeniden üretilir.</summary>
        public string SourcePath { get; set; }
        public long DurationMs { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public sealed class EnvelopeData
    {
        public int AttackMs { get; set; }
        public int HoldMs { get; set; }
        public int DecayMs { get; set; }
        public string Curve { get; set; }

        public long TotalMs { get { return (long)AttackMs + HoldMs + DecayMs; } }

        public EnvelopeData Clone()
        {
            return new EnvelopeData { AttackMs = AttackMs, HoldMs = HoldMs, DecayMs = DecayMs, Curve = Curve };
        }
    }

    public sealed class EffectItem
    {
        public string Id { get; set; }
        /// <summary>Efekt kodu: "shake" ya da kullanıcının "user/&lt;code&gt;".</summary>
        public string Effect { get; set; }
        public string Label { get; set; }
        public long StartMs { get; set; }
        public int Seed { get; set; }
        public double Intensity { get; set; } = 1.0;
        public double Mix { get; set; } = 1.0;
        /// <summary>Parametre adı → sayı ("#RRGGBB" için metin). Eksiksiz tutulur: belge kendi kendine yeter.</summary>
        public JObject Params { get; set; } = new JObject();
        public EnvelopeData Envelope { get; set; }
        public int? SourcePackId { get; set; }
    }

    public sealed class Track
    {
        public string Id { get; set; }
        /// <summary>M1'de yalnız "effects".</summary>
        public string Kind { get; set; }
        /// <summary>Sıra = efekt zincirinin sırası (zamana göre değil).</summary>
        public List<EffectItem> Items { get; set; } = new List<EffectItem>();
    }

    public sealed class Marker
    {
        public string Id { get; set; }
        public long AtMs { get; set; }
        public string Label { get; set; }
    }

    /// <summary>
    /// Proje belgesi: videonun üstüne konan efektlerin tam, kendi kendine yeten tanımı. UI, DB, render bilmez.
    /// Değişiklik yalnız <see cref="EditorSession"/> komutlarıyla yapılır; dışarıya verilen kopya için <c>Clone()</c> kullanılır.
    /// JSON biçimi (alan adları camelCase) ProjectDocument.Json.cs'tedir.
    /// </summary>
    public sealed partial class ProjectDocument
    {
        public const int CurrentSchemaVersion = 1;
        public const string EffectsKind = "effects";

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        /// <summary>FrameRate metni ("30/1", "30000/1001"); belgede double YOK.</summary>
        public string Fps { get; set; }
        public MediaRef Media { get; set; }
        public List<Track> Tracks { get; set; } = new List<Track>();
        public List<Marker> Markers { get; set; } = new List<Marker>();
        /// <summary>Önek ("fx", "mk") → verilmiş en son numara. Kimlikler ASLA yeniden kullanılmaz.</summary>
        public Dictionary<string, int> IdCounters { get; set; } = new Dictionary<string, int>();

        public static ProjectDocument CreateEmpty(FrameRate fps)
        {
            var doc = new ProjectDocument { Fps = fps.ToString() };
            doc.Tracks.Add(new Track { Id = "trk_1", Kind = EffectsKind });
            doc.IdCounters["fx"] = 0;
            doc.IdCounters["mk"] = 0;
            return doc;
        }

        /// <summary>Derin kopya (JSON gidiş-dönüşü).</summary>
        public ProjectDocument Clone()
        {
            var r = Parse(ToJson());
            if (!r.Success)
                throw new InvalidOperationException("Belge kopyalanamadı (belge geçersiz durumda): " + string.Join("; ", r.Errors.Select(e => e.ToString())));
            return r.Document;
        }

        /// <summary>M1'de efektlerin konduğu tek iz.</summary>
        public Track EffectsTrack
        {
            get { return Tracks.FirstOrDefault(t => t.Kind == EffectsKind); }
        }

        public IEnumerable<EffectItem> AllItems()
        {
            return Tracks.SelectMany(t => t.Items);
        }

        public EffectItem FindItem(string id)
        {
            return AllItems().FirstOrDefault(i => i.Id == id);
        }

        public Marker FindMarker(string id)
        {
            return Markers.FirstOrDefault(m => m.Id == id);
        }

        /// <summary>Sayacı artırıp "fx_N" verir. Sayaç belgenin parçasıdır; geri al onu da geri alır.</summary>
        internal string NextId(string prefix)
        {
            int n;
            IdCounters.TryGetValue(prefix, out n);
            n++;
            IdCounters[prefix] = n;
            return prefix + "_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public sealed class ProjectLoadResult
    {
        public bool Success { get { return Document != null && Errors.Count == 0; } }
        public ProjectDocument Document { get; internal set; }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        public List<string> Warnings { get; } = new List<string>();
    }
}
