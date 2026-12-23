using System.Collections.Generic;
using System.Linq;
using System.Text;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Projenin kısa metin özeti (LLM ve insan için). Biçim bağlayıcıdır; sayılar InvariantCulture.
    /// Sıra: başlık · medya havuzu · izler (alttan üste) · efekt zinciri (effects izleri) · keyframe'li alanlar · gruplar · işaretler.
    /// Boş bölümler (havuzda tek medya, gruplar yok, keyframe yok, kamera varsayılan) kısa tutulur.
    /// </summary>
    internal static class ProjectDescriber
    {
        public static string Describe(ProjectDocument doc, IEffectSource effects)
        {
            effects = GeneratorEffectSource.Wrap(effects);   // G59: üretici öğelerinin tanımı da çözülsün (listeler değişmez)
            var sb = new StringBuilder();
            string media = "yok";
            if (doc.Media != null)
                media = System.IO.Path.GetFileName(doc.Media.Path) + " (" + Suggest.Seconds(doc.Media.DurationMs) + " sn, " + doc.Media.Width + "x" + doc.Media.Height + ")";
            sb.Append("Proje · v").Append(doc.SchemaVersion).Append(" · ").Append(doc.Fps).Append(" fps · tuval ")
              .Append(doc.Canvas.Width).Append('x').Append(doc.Canvas.Height).Append(' ').Append(doc.Canvas.Background)
              .Append(" · medya: ").Append(media);

            if (doc.MediaPool.Count > 1 || (doc.MediaPool.Count == 1 && doc.Media == null))
            {
                sb.Append("\nMedya (").Append(doc.MediaPool.Count).Append("):");
                foreach (MediaRef m in doc.MediaPool)
                {
                    sb.Append("\n  ").Append(m.Id).Append(' ').Append(m.Kind).Append(' ').Append(System.IO.Path.GetFileName(m.Path));
                    if (m.HasDuration) sb.Append(' ').Append(Suggest.Seconds(m.DurationMs)).Append(" sn");
                    if (m.HasSize) sb.Append(' ').Append(m.Width).Append('x').Append(m.Height);
                }
            }

            if (doc.Canvas.MotionBlur.HasValue) sb.Append("\nHareket bulanıklığı (proje): ").Append(Suggest.Num(doc.Canvas.MotionBlur.Value));   // G101
            if (!doc.Camera.IsDefault)
                sb.Append("\nKamera: x=").Append(Suggest.Num(doc.Camera.X)).Append(" y=").Append(Suggest.Num(doc.Camera.Y))
                  .Append(" zoom=").Append(Suggest.Num(doc.Camera.Zoom)).Append(" rot=").Append(Suggest.Num(doc.Camera.RotationDeg))
                  .Append(" shake=").Append(Suggest.Num(doc.Camera.Shake.Amp)).Append('@').Append(Suggest.Num(doc.Camera.Shake.Freq)).Append("Hz")
                  .Append(doc.Camera.MotionBlur.HasValue ? " hareketBulanıklığı=" + Suggest.Num(doc.Camera.MotionBlur.Value) : "");

            sb.Append("\nİzler (alttan üste, ").Append(doc.Tracks.Count).Append("):");
            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track t = doc.Tracks[ti];
                sb.Append("\n  ").Append(ti + 1).Append(". ").Append(t.Id).Append(' ').Append(t.Kind);
                if (t.Kind == ProjectDocument.EffectsKind) { sb.Append(" (").Append(t.Items.Count).Append(" efekt)"); continue; }
                if (t.Clips.Count == 0 && t.Texts.Count == 0) { sb.Append(": —"); continue; }
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Generator != null) AppendGenerator(sb, c, effects);   // G59
                    else sb.Append("\n     ").Append(c.Id).Append(' ').Append(c.Media).Append(' ')
                      .Append(Suggest.Seconds(c.StartMs)).Append('–').Append(Suggest.Seconds(Timeline.ClipEndMs(c))).Append(" sn");
                    if (!c.IsImage)
                        sb.Append("  kaynak ").Append(Suggest.Seconds(c.InMs)).Append('–').Append(Suggest.Seconds(c.OutMs))
                          .Append(" hız=").Append(AnimatedPathText(c, "speed", c.Speed));
                    if (c.Reverse) sb.Append(" ters");   // G68
                    if (c.FreezeAtMs.HasValue) sb.Append("  donmuş kare @ kaynak ").Append(Suggest.Seconds(c.FreezeAtMs.Value)).Append(" sn");   // G68
                    if (c.Volume != 1 || c.Animations.ContainsKey("volume")) sb.Append(" ses=").Append(AnimatedPathText(c, "volume", c.Volume));
                    if (c.Effects != null && c.Effects.Count > 0) sb.Append("  efektler: ").Append(string.Join(", ", c.Effects.Select(e => e.Id + " " + e.Effect)));
                    if (c.Mask != null) sb.Append("  maske=").Append(c.Mask.Shape);
                    if (c.MotionBlur.HasValue) sb.Append("  hareketBulanıklığı=").Append(Suggest.Num(c.MotionBlur.Value));
                }
                foreach (TransitionItem tr in t.Transitions)   // G53: geçişler (yoksa hiçbir şey yazılmaz: eski çıktı aynı)
                    sb.Append("\n     ⇄ ").Append(tr.Id).Append(' ').Append(tr.Transition).Append(' ').Append(tr.FromClip).Append("→").Append(tr.ToClip)
                      .Append(' ').Append(tr.DurationMs).Append(" ms ").Append(tr.Align);
                foreach (TextItem x in t.Texts)
                    sb.Append("\n     ").Append(x.Id).Append(" \"").Append(x.Text).Append("\" ")
                      .Append(Suggest.Seconds(x.StartMs)).Append('–').Append(Suggest.Seconds(x.StartMs + x.DurationMs)).Append(" sn")
                      .Append(x.MotionBlur.HasValue ? "  hareketBulanıklığı=" + Suggest.Num(x.MotionBlur.Value) : "");
            }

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
                    sb.Append("int=").Append(AnimatedPathText(it, "intensity", it.Intensity))
                      .Append(" mix=").Append(AnimatedPathText(it, "mix", it.Mix))
                      .Append(" seed=").Append(it.Seed);
                    if (it.Mask != null) sb.Append(" maske=").Append(it.Mask.Shape);
                }
            }

            // G57-A: zincirdeki efektlerin v3 özellikleri (seçim, tamsayı, gelişmiş grup, tutamak, hızlı stil). Eski efektlerde satır çıkmaz.
            foreach (string code in items.Select(x => x.Effect).Distinct())
            {
                string traits = EffectTraits(effects.Resolve(code));
                if (traits.Length > 0) sb.Append("\n  ").Append(code).Append(" → ").Append(traits);
            }

            var animated = new List<string>();
            foreach (EffectItem e in doc.AllEffectItems()) AddAnimated(animated, e.Id, e);
            foreach (Track t in doc.Tracks)
            {
                foreach (ClipItem c in t.Clips) AddAnimated(animated, c.Id, c);
                foreach (TextItem x in t.Texts) AddAnimated(animated, x.Id, x);
            }
            AddAnimated(animated, CameraData.Id, doc.Camera);
            if (animated.Count > 0)
            {
                sb.Append("\nKeyframe'li alanlar (").Append(animated.Count).Append("):");
                foreach (string a in animated) sb.Append("\n  ").Append(a);
            }

            if (doc.Groups.Count > 0)
            {
                sb.Append("\nGruplar (").Append(doc.Groups.Count).Append("):");
                foreach (ItemGroup g in doc.Groups)
                {
                    sb.Append("\n  ").Append(g.Id);
                    if (g.Label != null) sb.Append(" \"").Append(g.Label).Append('"');
                    sb.Append(": ").Append(string.Join(", ", g.Items));
                    if (g.SourcePackId.HasValue) sb.Append(" (paket ").Append(g.SourcePackId.Value).Append(')');
                    if (g.Recipe != null) sb.Append(" (vuruş grubu: placeOnBeats replaceGroup ile yeniden dizilir)");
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

        /// <summary>
        /// G59: "cl_4 · üretici Gradyan (Doğrusal) · 0.000–5.000 sn · screen · fx_7 gradient kind=0(Doğrusal) …" (karışım normal değilse yazılır;
        /// sonrasındaki parametreler üretici öğesinin: setParam/setKeyframe fx_N ile).
        /// </summary>
        private static void AppendGenerator(StringBuilder sb, ClipItem c, IEffectSource effects)
        {
            EffectItem g = c.Generator;
            sb.Append("\n     ").Append(c.Id).Append(" · üretici ").Append(GeneratorLibrary.DisplayName(GeneratorLibrary.Resolve(effects, g.Effect), g.Params))
              .Append(" · ").Append(Suggest.Seconds(c.StartMs)).Append('–').Append(Suggest.Seconds(Timeline.ClipEndMs(c))).Append(" sn");
            if (c.Blend != null && c.Blend != BlendModes.Normal) sb.Append(" · ").Append(c.Blend);
            sb.Append(" · ").Append(g.Id).Append(' ').Append(g.Effect);
            string prms = ParamsText(g, effects);
            if (prms.Length > 0) sb.Append(' ').Append(prms);
            sb.Append(" seed=").Append(g.Seed);
        }

        /// <summary>"fx_1 params.amplitude: 0→0 sn 0, 0.5 sn 40 (smooth)" biçiminde satırlar.</summary>
        private static void AddAnimated(List<string> lines, string id, IAnimatable owner)
        {
            foreach (string path in AnimPaths.AnimatedPaths(owner))
                lines.Add(id + " " + path + ": " + string.Join(", ", owner.Animations[path].Select(k =>
                    Suggest.Seconds(k.TMs) + " sn=" + Suggest.Num(k.V) + (k.Ease != Animatable.DefaultEase ? " " + k.Ease : ""))));
        }

        private static string AnimatedPathText(IAnimatable owner, string path, double baseValue)
        {
            return AnimPaths.IsAnimated(owner, path) ? "keyframe" : Suggest.Num(baseValue);
        }

        /// <summary>Parametreler efektteki sırayla; efekt çözülemezse belgedeki sırayla. Keyframe'li parametre "ad=keyframe".</summary>
        private static string ParamsText(EffectItem it, IEffectSource effects)
        {
            EffectDescriptor d = effects.Resolve(it.Effect);
            IEnumerable<string> names = d != null ? d.Params.Select(p => p.Name).Where(n => it.Params[n] != null)
                                                  : it.Params.Properties().Select(p => p.Name);
            return string.Join(" ", names.Select(n => n + "=" + (AnimPaths.IsAnimated(it, "params." + n) ? "keyframe" : ParamValueText(d, n, it.Params[n]))));
        }

        /// <summary>"seçim kind=[0=Kıvılcım|1=Konfeti] · tamsayı count=8..64 · gelişmiş: spread · tutamak: point(cx,cy) · stil: Kaynak ateşi, Kar yağışı"; hiçbiri yoksa boş.</summary>
        private static string EffectTraits(EffectDescriptor d)
        {
            if (d == null) return "";
            var parts = new List<string>();
            foreach (EffectParam p in d.Params.Where(x => x.Choices != null))
                parts.Add("seçim " + p.Name + "=[" + string.Join("|", p.Choices.Select((o, i) => i + "=" + o)) + "]");
            foreach (EffectParam p in d.Params.Where(x => x.IsInt))
                parts.Add("tamsayı " + p.Name + "=" + Suggest.Num(p.Min) + ".." + Suggest.Num(p.Max));
            var adv = d.Params.Where(x => x.Group == "advanced").Select(x => x.Name).ToList();
            if (adv.Count > 0) parts.Add("gelişmiş: " + string.Join(", ", adv));
            if (d.Handles.Count > 0)
                parts.Add("tutamak: " + string.Join(", ", d.Handles.Select(h => h.Kind == EffectHandle.Point ? "point(" + h.X + "," + h.Y + ")" : h.Kind + "(" + h.Param + ")")));
            if (d.Styles.Count > 0) parts.Add("stil: " + string.Join(", ", d.Styles.Select(s => s.Name)));
            return string.Join(" · ", parts);
        }

        /// <summary>Seçim parametresi "1(Konfeti)" diye yazılır (sıra + ad: LLM ikisini de görür); gerisi olduğu gibi.</summary>
        private static string ParamValueText(EffectDescriptor d, string name, JToken value)
        {
            EffectParam p = d == null ? null : d.Params.FirstOrDefault(x => x.Name == name);
            if (p != null && p.Choices != null && value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float))
            {
                int idx = (int)System.Math.Floor((double)value + 1e-4);
                if (idx >= 0 && idx < p.Choices.Length) return idx + "(" + p.Choices[idx] + ")";
            }
            return Suggest.TokenText(value);
        }
    }
}
