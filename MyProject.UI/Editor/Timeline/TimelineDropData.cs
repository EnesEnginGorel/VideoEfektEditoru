using System;

namespace MyProject.UI.Editor
{
    public enum TimelineDropKind { Effect, Preset, Pack, Transition }

    /// <summary>
    /// Kütüphane panelinden (G10b) zaman çizgisine sürüklenen öğe. Alan adları bağlayıcıdır.
    /// Effect: EffectRef dolu; Preset: PresetId dolu; Pack: PackId dolu; Transition (G53): TransitionCode dolu ("push" gibi).
    /// </summary>
    [Serializable]
    public sealed class TimelineDropData
    {
        public TimelineDropKind Kind;
        public string EffectRef;
        public int PresetId;
        public int PackId;
        /// <summary>G53: Kind = Transition iken geçiş kodu.</summary>
        public string TransitionCode;
        public string Title;
    }

    /// <summary>Bırakma isteği: bileşen kendisi eklemez, ne ekleneceğine form karar verir.</summary>
    public sealed class TimelineDropEventArgs : EventArgs
    {
        public TimelineDropData Data;
        /// <summary>Bırakılan an (ms, ≥ 0).</summary>
        public long AtMs;
        /// <summary>G96: bırakılan efekt katmanı (yer doluysa hemen üstüne yeni katman); belli bir katman değilse null.</summary>
        public string TrackId;
        /// <summary>G96: araya bırakıldıysa yeni katmanın belgedeki sırası; değilse −1. İkisi de boşsa motor boş katman seçer.</summary>
        public int NewTrackAt = -1;
    }
}
