using System.Collections.Generic;
using MyProject.Effects;

namespace MyProject.Engine
{
    /// <summary>
    /// Uyarı toplayıcı (G87): eski metin listesini (<see cref="Texts"/>) ve yanındaki anahtarlı listeyi (<see cref="Items"/>)
    /// BİRLİKTE doldurur, ikisi hep aynı sıra ve uzunlukta kalır.
    /// </summary>
    internal sealed class WarningList
    {
        public readonly List<string> Texts;
        public readonly List<MessageText> Items;

        public WarningList() : this(new List<string>(), new List<MessageText>()) { }

        public WarningList(List<string> texts, List<MessageText> items)
        {
            Texts = texts;
            Items = items;
        }

        public int Count { get { return Texts.Count; } }

        public void Add(MessageText warning)
        {
            Texts.Add(warning.Text);
            Items.Add(warning);
        }

        /// <summary>Anahtarsız (çevrilmeyen) hazır metinler.</summary>
        public void AddRange(IEnumerable<string> warnings)
        {
            foreach (string w in warnings) Add(w);
        }

        public void Insert(int index, MessageText warning)
        {
            Texts.Insert(index, warning.Text);
            Items.Insert(index, warning);
        }

        public void RemoveRange(int index, int count)
        {
            Texts.RemoveRange(index, count);
            Items.RemoveRange(index, count);
        }

        public bool Contains(MessageText warning)
        {
            return Texts.Contains(warning.Text);
        }
    }
}
