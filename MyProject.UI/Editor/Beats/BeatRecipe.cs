using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>
    /// G97 §C: placeOnBeats argümanlarının arayüzdeki karşılığı (soldaki ayar sayfası ve sağdaki sonuç paneli aynı yerden okur): okunur ad, "hangi vuruşlar"
    /// çipi, Güç ve konan yerler. Vuruş hesabı YOK: hangi vuruşların seçildiğini motorun planı söyler.
    /// </summary>
    internal static class BeatRecipe
    {
        public const string Accents = "vurgulu";

        public static IEnumerable<KeyValuePair<string, string>> EveryChips()
        {
            yield return new KeyValuePair<string, string>("1", UiText.T("beats.everyBeat"));
            yield return new KeyValuePair<string, string>("2", UiText.T("beats.every2Short"));
            yield return new KeyValuePair<string, string>("4", UiText.T("beats.every4Short"));
            yield return new KeyValuePair<string, string>(Accents, UiText.T("beats.accentedShort"));
        }

        public static string EveryOf(JObject args)
        {
            return (bool?)args["accentsOnly"] == true ? Accents : ((int?)args["every"] ?? 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Çipin argümanları; accentsOnly hep yazılır, yoksa yeniden dizmede eski tariften gelirdi.</summary>
        public static void SetEvery(JObject args, string chip)
        {
            args["accentsOnly"] = chip == Accents;
            args["every"] = chip == Accents ? 1 : int.Parse(chip, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static JArray PackItems(JObject args)
        {
            var pack = args["pack"] as JObject;
            return pack == null ? null : pack["items"] as JArray;
        }

        /// <summary>Konan efektin kodu; komboda ilk efektinki (başlıktaki renk için).</summary>
        public static string EffectOf(JObject args)
        {
            JArray items = PackItems(args);
            if (items != null) return items.Count == 0 ? null : (string)items[0]["effect"];
            return (string)args["effect"] ?? (args["preset"] == null ? null : (string)args["preset"]["effect"]);
        }

        /// <summary>"Flaş", kayıtlı ayarın ya da kombonun adı.</summary>
        public static string NameOf(IEffectSource effects, JObject args, string groupLabel)
        {
            if (!string.IsNullOrEmpty(groupLabel)) return groupLabel;
            string label = (string)args["label"] ?? (string)(args["preset"] ?? args["pack"] ?? new JObject())["label"];
            if (!string.IsNullOrEmpty(label)) return label;
            string code = EffectOf(args);
            var d = code == null || effects == null ? null : effects.Resolve(code);
            return d == null ? code ?? "" : EffectText.Name(d);
        }

        /// <summary>"Flaş, her 2. vuruş".</summary>
        public static string Title(string name, JObject args)
        {
            switch (EveryOf(args))
            {
                case Accents: return UiText.F("beats.titleAccents", name);
                case "2": return UiText.F("beats.title2", name);
                case "4": return UiText.F("beats.title4", name);
                default: return UiText.F("beats.title1", name);
            }
        }

        /// <summary>Şimdiki Güç (1 = %100). Komboda en güçlü efektinki; ötekiler ona oranlı değişir.</summary>
        public static double PowerOf(JObject args)
        {
            JArray items = PackItems(args);
            if (items != null) return items.Count == 0 ? 1 : items.Max(i => (double?)i["intensity"] ?? 1);
            return (double?)args["intensity"] ?? (args["preset"] == null ? null : (double?)args["preset"]["intensity"]) ?? 1;
        }

        /// <summary>
        /// change'e yeni gücü yazar. Komboda ortak "intensity" motorda hatadır: her efektin kendi değeri aynı oranda büyütülüp pack.items içinde gönderilir.
        /// </summary>
        public static void SetPower(JObject change, JObject args, double power)
        {
            JArray items = PackItems(args);
            if (items == null) { change["intensity"] = Math.Round(power, 3); return; }
            double was = PowerOf(args);
            var pack = (JObject)args["pack"].DeepClone();
            foreach (JObject item in (JArray)pack["items"])
                item["intensity"] = Math.Round(was <= 0 ? power : ((double?)item["intensity"] ?? 1) / was * power, 3);
            change["pack"] = pack;
        }

        public static IEnumerable<ItemGroup> Groups(ProjectDocument doc) { return doc.Groups.Where(g => g.Recipe != null && g.Items.Count > 0); }

        /// <summary>
        /// Grubun parçalarının ŞU ANKİ yerleri, vuruş anı olarak (kaydırma geri alınmış), sıralı. Elle taşınan parça yeni yerinde, silinen yok;
        /// kombonun aynı vuruştaki efektleri tek yerdir.
        /// </summary>
        public static List<long> PlacesOf(ProjectDocument doc, ItemGroup g)
        {
            JObject args = g.Recipe.Args;
            JArray items = PackItems(args);
            int per = items == null ? 1 : Math.Max(1, items.Count);
            long offset = (long?)args["offsetMs"] ?? PlaceOnBeatsChoice.DefaultOffsetMs;
            var order = g.Recipe.Placed.Properties().Select((x, i) => new { x.Name, i }).ToDictionary(x => x.Name, x => x.i, StringComparer.Ordinal);
            var seen = new HashSet<int>();
            var places = new List<long>();
            foreach (string id in g.Items)
            {
                int i;
                EffectItem fx = doc.FindItem(id);
                if (fx == null || !order.TryGetValue(id, out i) || !seen.Add(i / per)) continue;
                long inner = items == null ? 0 : (long?)items[i % per]["offsetMs"] ?? 0;
                long start = fx.StartMs - inner;
                places.Add(start <= 0 ? 0 : Math.Max(0, start - offset));
            }
            places.Sort();
            return places;
        }

        /// <summary>Seçim tam olarak bir vuruş grubuysa o grup.</summary>
        public static ItemGroup Selected(ProjectDocument doc, IReadOnlyList<string> ids)
        {
            if (ids.Count == 0) return null;
            ItemGroup g = doc.GroupOf(ids[0]);
            return g != null && g.Recipe != null && g.Items.Count == ids.Count && ids.All(g.Items.Contains) ? g : null;
        }
    }
}
