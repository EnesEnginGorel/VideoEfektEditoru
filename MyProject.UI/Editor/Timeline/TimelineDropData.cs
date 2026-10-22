using System;

namespace MyProject.UI.Editor
{
    public enum TimelineDropKind { Effect, Preset, Pack }

    /// <summary>
    /// Kütüphane panelinden (G10b) zaman çizgisine sürüklenen öğe. Alan adları bağlayıcıdır.
    /// Effect: EffectRef dolu; Preset: PresetId dolu; Pack: PackId dolu.
    /// </summary>
    [Serializable]
    public sealed class TimelineDropData
    {
        public TimelineDropKind Kind;
        public string EffectRef;
        public int PresetId;
        public int PackId;
        public string Title;
    }

    /// <summary>Bırakma isteği: bileşen kendisi eklemez, ne ekleneceğine form karar verir.</summary>
    public sealed class TimelineDropEventArgs : EventArgs
    {
        public TimelineDropData Data;
        /// <summary>Bırakılan an (ms, ≥ 0).</summary>
        public long AtMs;
        /// <summary>Bırakılan satır (0 tabanlı; LaneCount = en alta, yeni satır).</summary>
        public int Lane;
    }
}
