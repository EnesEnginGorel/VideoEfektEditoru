using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Sfx;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Combos
{
    /// <summary>Kombonun içindekilerden biri: "Zoom", "Flaş", "Bas sesi", "Yazı". Renk yalnız türü anlatır (efekt kategorisi, yazı, ses).</summary>
    public sealed class ComboChip
    {
        public string Text;
        public Color Color;
    }

    /// <summary>
    /// G89: kombo içeriğinin (ComboContent JSON'u) ekrandaki hali: içindekiler çipleri, önerilen ad ve eski preset listesi kombolarının kart içeriği.
    /// Kütüphane kartı, kaydetme penceresi ve Kütüphanem aynı çipleri çizer.
    /// </summary>
    public static class ComboChips
    {
        public const int ChipHeight = UiTheme.Space4 + UiTheme.Space1;

        /// <summary>İçindekiler, içerikteki sırayla; aynı ad tekrar ederse "Zoom ×2". Silinmiş efekt kendi koduyla ve soluk renkle görünür.</summary>
        public static IList<ComboChip> Of(JObject content, IEffectSource effects)
        {
            var chips = new List<ComboChip>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            JArray items = content == null ? null : content["items"] as JArray;
            foreach (JObject item in (items ?? new JArray()).OfType<JObject>())
            {
                ComboChip chip = ChipOf(item, effects);
                if (chip == null) continue;
                int n;
                if (!counts.TryGetValue(chip.Text, out n)) chips.Add(chip);
                counts[chip.Text] = n + 1;
            }
            foreach (ComboChip c in chips) if (counts[c.Text] > 1) c.Text = UiText.F("combo.chipCount", c.Text, counts[c.Text]);
            return chips;
        }

        private static ComboChip ChipOf(JObject item, IEffectSource effects)
        {
            switch ((string)item["type"])
            {
                case ComboContent.EffectType:
                    string code = (string)item["effect"] ?? "";
                    EffectDescriptor d = effects == null ? null : effects.Resolve(code);
                    return new ComboChip
                    {
                        Text = d != null ? EffectText.Name(d) : UiText.F("combo.chipMissing", code.StartsWith("user/", StringComparison.Ordinal) ? code.Substring(5) : code),
                        Color = d != null ? UiTheme.CategoryColor(d.Meta.Category) : UiTheme.MutedText
                    };
                case ComboContent.TextType: return new ComboChip { Text = UiText.T("combo.chipText"), Color = UiTheme.TextItemColor };
                case ComboContent.SfxType:
                    string kind = item["synth"] is JObject ? (string)item["synth"]["kind"] : null;
                    bool known = kind != null && MyProject.Engine.Audio.Sfx.SfxLibrary.Find(kind) != null;
                    return new ComboChip { Text = known ? SfxText.Name(kind) : UiText.T("combo.chipSound"), Color = UiTheme.SoundItemColor };
                default: return null;
            }
        }

        /// <summary>Önerilen ad: ilk iki içindekiler ("Zoom + Flaş"); o adda kombo varsa "Zoom + Flaş 2".</summary>
        public static string SuggestName(JObject content, IEffectSource effects, Func<string, bool> taken)
        {
            string stem = string.Join(" + ", Of(content, effects).Take(2).Select(c => c.Text));
            if (stem.Length == 0) stem = UiTerms.Combo;
            if (stem.Length > 90) stem = stem.Substring(0, 90);
            string name = stem;
            for (int n = 2; n < 1000 && taken != null && taken(name); n++) name = stem + " " + n;
            return name;
        }

        /// <summary>İçindekiler tek satırda ("Zoom · Flaş · Bas sesi"): ipucu ve ekran okuyucu için.</summary>
        public static string Line(IEnumerable<ComboChip> chips)
        {
            return string.Join(" · ", (chips ?? new ComboChip[0]).Select(c => c.Text));
        }

        /// <summary>
        /// Eski preset listesi kombosunun (placePack argümanları) kart içeriği: yalnız GÖRÜNTÜ için bellekte kurulur, veritabanına yazılmaz.
        /// Eksik ayar ve zarf efektin varsayılanından tamamlanır.
        /// </summary>
        public static JObject FromPlacement(JObject placement, IEffectSource effects)
        {
            var source = placement == null ? null : placement["items"] as JArray;
            if (source == null || source.Count == 0) return null;
            var items = new JArray();
            foreach (JObject it in source.OfType<JObject>())
            {
                EffectDescriptor d = effects == null ? null : effects.Resolve((string)it["effect"] ?? "");
                JObject envelope = d != null ? EnvelopeOf(d) : new JObject { ["attackMs"] = 40, ["holdMs"] = 0, ["decayMs"] = 300, ["curve"] = "exp" };
                if (it["envelope"] is JObject) envelope.Merge(it["envelope"]);
                items.Add(new JObject
                {
                    ["type"] = ComboContent.EffectType, ["lane"] = 0, ["effect"] = it["effect"], ["startMs"] = it["offsetMs"] ?? 0, ["seed"] = it["seed"] ?? 1,
                    ["intensity"] = it["intensity"] ?? 1, ["mix"] = it["mix"] ?? 1, ["params"] = it["params"] is JObject ? it["params"].DeepClone() : new JObject(), ["envelope"] = envelope
                });
            }
            return new JObject { ["schemaVersion"] = ComboContent.CurrentSchemaVersion, ["lanes"] = new JArray(new JObject { ["kind"] = ProjectDocument.EffectsKind }), ["items"] = items };
        }

        private static JObject EnvelopeOf(EffectDescriptor d)
        {
            EnvelopeSpec e = d.Meta.Envelope;
            return new EnvelopeData
            {
                AttackMs = e.AttackMs, HoldMs = e.HoldMs, DecayMs = e.DecayMs, Curve = e.Curve,
                AttackCurve = e.AttackCurve, HoldPulse = e.HoldPulse, HoldEndLevel = e.HoldEndLevel, HoldCurve = e.HoldCurve
            }.ToJson();
        }

        // ---------------------------------------------------------------- Çizim

        public static int WidthOf(string text)
        {
            return TextRenderer.MeasureText(text, UiTheme.BodyFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + UiTheme.Space2 * 3;
        }

        /// <summary>
        /// Çipleri tek satıra dizer: en çok "most" tane; sığmayan ya da fazlası sonda "+2" olur. İlk çip her zaman görünür (gerekirse kısaltılır).
        /// Dönen: tam görünen çip sayısı.
        /// </summary>
        public static int DrawLine(Graphics g, Rectangle bounds, IList<ComboChip> chips, int most, Color surface)
        {
            if (chips == null || chips.Count == 0) return 0;
            int shown = Math.Min(most, chips.Count);
            // Dar kartta (editör paneli) çipin zemini çizilmez: "● Zoom ● Flaş +2" aynı yere daha çok ad sığdırır
            if (bounds.Width < CompactBelow) return DrawCompact(g, bounds, chips, shown);
            while (shown > 1 && Widths(chips, shown) + MoreWidth(chips.Count - shown) > bounds.Width) shown--;
            int x = bounds.X, moreW = MoreWidth(chips.Count - shown);
            for (int i = 0; i < shown; i++)
            {
                int w = Math.Min(WidthOf(chips[i].Text), bounds.Right - x - moreW);
                Draw(g, new Rectangle(x, bounds.Y, w, ChipHeight), chips[i], surface);
                x += w + UiTheme.Space1;
            }
            if (chips.Count > shown)
                TextRenderer.DrawText(g, "+" + (chips.Count - shown), UiTheme.BodyFont, new Rectangle(x, bounds.Y, bounds.Right - x, ChipHeight), UiTheme.MutedText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return shown;
        }

        private const int CompactBelow = 200, Dot = UiTheme.Space2 - 1;

        private static int DrawCompact(Graphics g, Rectangle bounds, IList<ComboChip> chips, int shown)
        {
            // Parantezli açıklama dar yere sığmaz: "Parıltı (Bloom)" → "Parıltı" (tam adı ipucunda)
            Func<int, string> name = i => { int p = chips[i].Text.IndexOf(" (", StringComparison.Ordinal); return p > 0 ? chips[i].Text.Substring(0, p) : chips[i].Text; };
            Func<int, int> width = i => Dot + UiTheme.Space1 + TextRenderer.MeasureText(name(i), UiTheme.BodyFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            while (shown > 1 && Enumerable.Range(0, shown).Sum(width) + (shown - 1) * UiTheme.Space2 + MoreWidth(chips.Count - shown) > bounds.Width) shown--;
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            // Tek ad görünecekse ama kısa olan tam, uzun olan en az %70'iyle sığıyorsa ikisi de yazılır.
            // Yoksa tek ad kalır: "Zoo… RGB…" hiçbir şey anlatmaz.
            int room = bounds.Width - MoreWidth(chips.Count - 2) - UiTheme.Space2;
            bool squeezed = shown == 1 && chips.Count > 1 && room - Math.Min(width(0), width(1)) >= Math.Max(width(0), width(1)) * 0.7;
            if (squeezed) shown = 2;
            int x = bounds.X, moreW = MoreWidth(chips.Count - shown);
            int firstMax = squeezed ? Math.Max((bounds.Width - moreW - UiTheme.Space2) / 2, bounds.Width - moreW - UiTheme.Space2 - width(1)) : bounds.Width;
            for (int i = 0; i < shown; i++)
            {
                int w = Math.Min(Math.Min(width(i), i == 0 ? firstMax : bounds.Width), bounds.Right - x - moreW);
                using (var b = new SolidBrush(chips[i].Color)) g.FillEllipse(b, x, bounds.Y + (ChipHeight - Dot) / 2f, Dot, Dot);
                TextRenderer.DrawText(g, name(i), UiTheme.BodyFont, new Rectangle(x + Dot + UiTheme.Space1, bounds.Y, w - Dot - UiTheme.Space1, ChipHeight), UiTheme.MutedText, flags);
                x += w + UiTheme.Space2;
            }
            if (chips.Count > shown)
                TextRenderer.DrawText(g, "+" + (chips.Count - shown), UiTheme.BodyFont, new Rectangle(x - UiTheme.Space1, bounds.Y, bounds.Right - x + UiTheme.Space1, ChipHeight), UiTheme.MutedText, flags);
            return shown;
        }

        private static int Widths(IList<ComboChip> chips, int count)
        {
            return chips.Take(count).Sum(c => WidthOf(c.Text)) + (count - 1) * UiTheme.Space1;
        }

        private static int MoreWidth(int hidden)
        {
            return hidden <= 0 ? 0 : UiTheme.Space1 + TextRenderer.MeasureText("+" + hidden, UiTheme.BodyFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        }

        public static void Draw(Graphics g, Rectangle r, ComboChip chip, Color surface)
        {
            RoundRect.Fill(g, r, ChipHeight / 2f, UiTheme.Blend(surface, UiTheme.Text, 0.10));
            int dot = UiTheme.Space2 - 1;
            using (var b = new SolidBrush(chip.Color)) g.FillEllipse(b, r.X + UiTheme.Space2 - 1, r.Y + (r.Height - dot) / 2f, dot, dot);
            var text = new Rectangle(r.X + UiTheme.Space2 * 2 + 1, r.Y, r.Width - UiTheme.Space2 * 3 + 3, r.Height);
            TextRenderer.DrawText(g, chip.Text, UiTheme.BodyFont, text, UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
