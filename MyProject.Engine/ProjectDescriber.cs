using System.Collections.Generic;
using System.Linq;
using System.Text;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Projenin kısa metin özeti (LLM ve insan için). Biçim bağlayıcıdır; sayılar InvariantCulture.</summary>
    internal static class ProjectDescriber
    {
        public static string Describe(ProjectDocument doc, IEffectSource effects)
        {
            var sb = new StringBuilder();
            string media = "yok";
            if (doc.Media != null)
                media = System.IO.Path.GetFileName(doc.Media.Path) + " (" + Suggest.Seconds(doc.Media.DurationMs) + " sn, " + doc.Media.Width + "x" + doc.Media.Height + ")";
            sb.Append("Proje · v").Append(doc.SchemaVersion).Append(" · ").Append(doc.Fps).Append(" fps · medya: ").Append(media);

            List<EffectItem> items = doc.AllItems().ToList();
            sb.Append('\n');
            if (items.Count == 0) sb.Append("Efekt zinciri (0): —");
            else
            {
                sb.Append("Efekt zinciri (").Append(items.Count).Append("):");
                // Kod sütunu en uzun koda göre genişler ("user/dalga" hizayı bozmasın); kısa kodlarda en az 10
                int codeWidth = System.Math.Max(10, items.Max(x => x.Effect.Length));
                for (int i = 0; i < items.Count; i++)
                {
                    EffectItem it = items[i];
                    long end = it.StartMs + it.Envelope.TotalMs;
                    sb.Append("\n  ").Append(i + 1).Append(". ").Append(it.Id).Append(' ')
                      .Append(it.Effect.PadRight(codeWidth)).Append(' ')
                      .Append(Suggest.Seconds(it.StartMs)).Append('–').Append(Suggest.Seconds(end)).Append(" sn  ");
                    string prms = ParamsText(it, effects);
                    if (prms.Length > 0) sb.Append(prms).Append("  ");
                    sb.Append("int=").Append(Suggest.Num(it.Intensity))
                      .Append(" mix=").Append(Suggest.Num(it.Mix))
                      .Append(" seed=").Append(it.Seed);
                }
            }

            sb.Append('\n');
            if (doc.Markers.Count == 0) sb.Append("İşaretler (0): —");
            else
            {
                sb.Append("İşaretler (").Append(doc.Markers.Count).Append("):");
                foreach (Marker m in doc.Markers)
                {
                    sb.Append("\n  ").Append(m.Id).Append(' ').Append(Suggest.Seconds(m.AtMs)).Append(" sn");
                    if (m.Label != null) sb.Append(" \"").Append(m.Label).Append('"');
                }
            }
            return sb.ToString();
        }

        /// <summary>Parametreler efektteki sırayla; efekt çözülemezse belgedeki sırayla.</summary>
        private static string ParamsText(EffectItem it, IEffectSource effects)
        {
            EffectDescriptor d = effects.Resolve(it.Effect);
            IEnumerable<string> names = d != null ? d.Params.Select(p => p.Name).Where(n => it.Params[n] != null)
                                                  : it.Params.Properties().Select(p => p.Name);
            return string.Join(" ", names.Select(n => n + "=" + Suggest.TokenText(it.Params[n])));
        }
    }
}
