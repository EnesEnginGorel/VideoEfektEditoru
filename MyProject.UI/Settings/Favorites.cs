using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Settings
{
    /// <summary>
    /// G81: kütüphane favorileri. Kart anahtarıyla ("efektler|shake", "presetler|3", "gecis|fade") ayar dosyasında "favorites" dizisinde
    /// durur (bu bilgisayarın tercihi; DB'ye gitmez). Kütüphanede artık bulunmayan kod dosyada kalır ama hiçbir yerde gösterilmez.
    /// </summary>
    internal static class Favorites
    {
        private const string SettingsKey = "favorites";

        /// <summary>Bir yıldız değişti: açık listeler kendini yeniden dizer (abone olan Dispose'da bırakır).</summary>
        public static event EventHandler Changed;

        public static HashSet<string> Load()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            var arr = UserSettings.LoadValue(SettingsKey) as JArray;
            if (arr == null) return set;
            foreach (JToken t in arr)
                if (t.Type == JTokenType.String) set.Add((string)t);
            return set;
        }

        public static bool Contains(string key)
        {
            return key != null && Load().Contains(key);
        }

        /// <summary>Favoriyi aç/kapat. Dosyaya yazılamazsa yine Changed tetiklenir: ekran dosyadaki gerçek durumu gösterir.</summary>
        public static void Toggle(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            var arr = UserSettings.LoadValue(SettingsKey) as JArray ?? new JArray();
            bool removed = false;
            for (int i = arr.Count - 1; i >= 0; i--)
                if (arr[i].Type == JTokenType.String && (string)arr[i] == key) { arr.RemoveAt(i); removed = true; }
            if (!removed) arr.Add(key);
            UserSettings.SaveValue(SettingsKey, arr);
            var handler = Changed;
            if (handler != null) handler(null, EventArgs.Empty);
        }
    }

    /// <summary>G81: kütüphanede katlanmış grup başlıkları ("efektler|Darbe"), ayar dosyasında "collapsedCategories" dizisinde.</summary>
    internal static class CollapsedGroups
    {
        private const string SettingsKey = "collapsedCategories";

        public static HashSet<string> Load()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            var arr = UserSettings.LoadValue(SettingsKey) as JArray;
            if (arr == null) return set;
            foreach (JToken t in arr)
                if (t.Type == JTokenType.String) set.Add((string)t);
            return set;
        }

        public static void Toggle(string key)
        {
            var arr = UserSettings.LoadValue(SettingsKey) as JArray ?? new JArray();
            bool removed = false;
            for (int i = arr.Count - 1; i >= 0; i--)
                if (arr[i].Type == JTokenType.String && (string)arr[i] == key) { arr.RemoveAt(i); removed = true; }
            if (!removed) arr.Add(key);
            UserSettings.SaveValue(SettingsKey, arr);
        }
    }
}
