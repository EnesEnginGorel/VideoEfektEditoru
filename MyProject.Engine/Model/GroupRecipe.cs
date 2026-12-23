using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G95 tarif: grubu hangi komut hangi argümanlarla üretti ("her 2 vuruşa flaş"). Bununla grup sonradan yeniden dizilir (placeOnBeats replaceGroup).
    /// Yalnız placeOnBeats "layer":"free" yazar; tarifi olmayan grup düz gruptur.
    /// </summary>
    public sealed class GroupRecipe
    {
        public const string BeatCommand = "placeOnBeats";

        public string Command { get; internal set; }
        /// <summary>Verilen argümanlar ("replaceGroup" ve "dryRun" hariç). Salt okunur kullanın.</summary>
        public JObject Args { get; internal set; }
        /// <summary>
        /// Konan parçalar: öğe kimliği → konduğu andaki içeriğinin parmak izi. "Elle değişti mi" sorusu bununla cevaplanır: müzik sonradan kayarsa ya da
        /// efektin varsayılanı değişirse, dokunulmamış parçalar yanlışlıkla "elle değişmiş" görünmez.
        /// </summary>
        public JObject Placed { get; internal set; }

        internal JObject ToJson()
        {
            return new JObject { ["command"] = Command, ["args"] = Args.DeepClone(), ["placed"] = Placed.DeepClone() };
        }

        /// <summary>Tarifi okur. Bozuk ya da tanınmayan tarifte null ve nedeni (belge yine açılır; grup düz grup sayılır).</summary>
        internal static GroupRecipe Read(JToken token, out string problem)
        {
            problem = null;
            var o = token as JObject;
            var command = o == null ? null : o["command"] as JValue;
            var args = o == null ? null : o["args"] as JObject;
            JToken placed = o == null ? null : o["placed"];
            if (o == null) problem = "recipe";
            else if (command == null || command.Type != JTokenType.String || (string)command != BeatCommand) problem = "recipe.command";
            else if (args == null) problem = "recipe.args";
            else if (placed != null && (!(placed is JObject) || ((JObject)placed).Properties().Any(x => x.Value.Type != JTokenType.String))) problem = "recipe.placed";
            else
            {
                var errors = new List<EngineError>();
                ArgsValidator.Validate(args, CommandRegistry.Find(BeatCommand).Info.ArgsSchema, "recipe.args", errors);
                if (errors.Count > 0) problem = errors[0].Path;
            }
            if (problem != null) return null;
            // 'placed' yoksa (elle yazılmış tarif) hangi parçanın değiştiği bilinemez: hepsi değişmiş sayılır, silinmeden önce haber verilsin
            return new GroupRecipe { Command = BeatCommand, Args = (JObject)args.DeepClone(), Placed = placed == null ? new JObject() : (JObject)placed.DeepClone() };
        }

        /// <summary>
        /// Tarif + yeni verilenler. Verilmeyen argüman tariften gelir; params ve envelope alan alan birleşir. Başka bir efekt/paket/preset verilirse
        /// eskisine ait ayarlar (params, envelope…) düşer, vuruş seçimi (every, aralık…) kalır.
        /// </summary>
        internal JObject Merge(JObject given)
        {
            var merged = (JObject)Args.DeepClone();
            string source = new[] { "effect", "pack", "preset" }.FirstOrDefault(n => given[n] != null);
            if (source != null && !(source == "effect" && (string)merged["effect"] == (string)given["effect"]))
            {
                foreach (string n in new[] { "effect", "pack", "preset", "params", "envelope" }) merged.Remove(n);
                if (source != "effect") { merged.Remove("intensity"); merged.Remove("mix"); }   // preset ve paket kendi şiddetini taşır
            }
            foreach (JProperty x in given.Properties())
            {
                var into = x.Name == "params" || x.Name == "envelope" ? merged[x.Name] as JObject : null;
                if (into == null) merged[x.Name] = x.Value.DeepClone();
                else foreach (JProperty field in ((JObject)x.Value).Properties()) into[field.Name] = field.Value.DeepClone();
            }
            merged.Remove("replaceGroup");
            merged.Remove("dryRun");
            merged["layer"] = LayerPicker.Free;
            return merged;
        }

        /// <summary>Grubun izi: efektlerinin çoğunun durduğu effects izi (eşitlikte en alttaki). Efekti yoksa null.</summary>
        internal static Track TrackOf(ProjectDocument doc, ItemGroup group)
        {
            var ids = new HashSet<string>(group.Items, StringComparer.Ordinal);
            return doc.Tracks.Where(t => t.Items.Any(x => ids.Contains(x.Id))).OrderByDescending(t => t.Items.Count(x => ids.Contains(x.Id))).FirstOrDefault();
        }

        /// <summary>Konduğundan beri elle değiştirilen parça sayısı: ayarı/zamanı/keyframe'i değişmiş, silinmiş ya da grubun izinden başka ize alınmış olanlar.</summary>
        internal int EditedCount(ProjectDocument doc, ItemGroup group)
        {
            Track home = TrackOf(doc, group);
            var members = new HashSet<string>(group.Items, StringComparer.Ordinal);
            int untouched = home == null ? 0 : home.Items.Count(x => members.Contains(x.Id) && Placed[x.Id] != null && (string)Placed[x.Id] == Fingerprint(x));
            return members.Union(Placed.Properties().Select(x => x.Name)).Count() - untouched;
        }

        /// <summary>Öğenin kimlik dışındaki bütün içeriğinin özeti (FNV-1a 64).</summary>
        internal static string Fingerprint(EffectItem item)
        {
            JObject o = ProjectDocument.EffectJson(item);
            o.Remove("id");
            if (item.UntilEnd) o["envelope"]["holdMs"] = 0;   // "sona kadar" efektin tutması proje uzayınca kendiliğinden değişir: elle değişiklik değil
            ulong h = 14695981039346656037UL;
            foreach (byte b in Encoding.UTF8.GetBytes(o.ToString(Formatting.None))) unchecked { h = (h ^ b) * 1099511628211UL; }
            return h.ToString("x16");
        }

        /// <summary>Parçanın tohumu: grup + vuruş + paketteki sıra. 2 → 4 → 2 yeniden dizilince aynı vuruştaki parça yine aynı görünür.</summary>
        internal static int SeedFor(string groupId, long beatMs, int index)
        {
            uint h = 2166136261;
            foreach (byte b in Encoding.UTF8.GetBytes(groupId + "|" + beatMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + index.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                unchecked { h = (h ^ b) * 16777619; }
            unchecked { h ^= h >> 16; h *= 0x85EBCA6B; h ^= h >> 13; }   // komşu vuruşların tohumları birbirine benzemesin
            return (int)(h % 16777215) + 1;
        }
    }
}
