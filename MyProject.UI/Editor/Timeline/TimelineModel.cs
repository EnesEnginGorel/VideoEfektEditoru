using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>Zaman çizgisinde çubuk olarak görünen öğe türleri.</summary>
    internal enum ItemKind
    {
        Effect,
        VideoClip,
        AudioClip,
        ImageClip,
        Text
    }

    /// <summary>
    /// Belgedeki bir öğenin zaman çizgisi görünümü: kim, hangi izde, hangi sırada, hangi zaman aralığında.
    /// Salt-okunur BİR ANLIK GÖRÜNTÜ (belge değişince yeniden alınır); sürükleme başında bir kez alınır.
    /// </summary>
    internal sealed class ItemInfo
    {
        public string Id;
        public ItemKind Kind;
        public Track Track;
        /// <summary>Yalnız efektte: izin içinde kaçıncı alt satırda çizilir (0 = en üst; binen efekt yoksa hep 0). Zincirdeki sıra DEĞİLDİR.</summary>
        public int Lane;
        /// <summary>Yalnız efektte: izdeki uygulama sırası (0 = önce uygulanan). Ekrandaki yerini belirlemez.</summary>
        public int Index;
        /// <summary>Zaman çizgisinde başlangıç (ms).</summary>
        public long Start;
        /// <summary>Zaman çizgisinde süre (ms).</summary>
        public long Length;
        public IAnimatable Anim;
        public EffectItem Effect;
        public ClipItem Clip;
        public TextItem Text;

        public long End { get { return Start + Length; } }
        public bool IsClip { get { return Kind == ItemKind.VideoClip || Kind == ItemKind.AudioClip || Kind == ItemKind.ImageClip; } }
        /// <summary>Video/görüntü klibi aynı türde izlere (video izi), ses klibi ses izine, yazı yazı izine taşınır.</summary>
        public string TrackKind
        {
            get
            {
                switch (Kind)
                {
                    case ItemKind.Effect: return ProjectDocument.EffectsKind;
                    case ItemKind.AudioClip: return ProjectDocument.AudioKind;
                    case ItemKind.Text: return ProjectDocument.TextKind;
                    default: return ProjectDocument.VideoKind;
                }
            }
        }

        public static ItemInfo ForEffect(Track track, int index, EffectItem e, int lane)
        {
            return new ItemInfo
            {
                Id = e.Id, Kind = ItemKind.Effect, Track = track, Index = index, Lane = lane, Effect = e, Anim = e,
                Start = e.StartMs, Length = e.Envelope != null ? e.Envelope.TotalMs : 0
            };
        }

        public static ItemInfo ForClip(ProjectDocument doc, Track track, ClipItem c)
        {
            MediaRef media = doc.FindMedia(c.Media);
            ItemKind kind = track.Kind == ProjectDocument.AudioKind ? ItemKind.AudioClip
                : (c.IsImage || (media != null && media.Kind == MediaRef.ImageKind)) ? ItemKind.ImageClip : ItemKind.VideoClip;
            return new ItemInfo
            {
                Id = c.Id, Kind = kind, Track = track, Clip = c, Anim = c,
                Start = c.StartMs, Length = Timeline.ClipLengthMs(c)
            };
        }

        public static ItemInfo ForText(Track track, TextItem t)
        {
            return new ItemInfo { Id = t.Id, Kind = ItemKind.Text, Track = track, Text = t, Anim = t, Start = t.StartMs, Length = t.DurationMs };
        }
    }

    /// <summary>Zaman çizgisinin bir satır bloğu: bir iz (ya da kamera anahtarlarının ince satırı).</summary>
    internal sealed class RowInfo
    {
        /// <summary>İz; kamera satırında null.</summary>
        public Track Track;
        public bool IsCamera;
        /// <summary>Görünen sıra (0 = en üst).</summary>
        public int Index;
        /// <summary>Başlık altından, kaydırmadan önce y (içerik koordinatı).</summary>
        public int Top;
        public int Height;
        /// <summary>Efekt izinde alt satır sayısı (binen efekt yoksa 1); öteki izlerde 1.</summary>
        public int LaneCount = 1;
        /// <summary>Video izinde: küçük resim şeridinin yüksekliği (altında ses/dalga formu bölümü vardır).</summary>
        public int MainHeight;
        public bool HasAudioPart;
        /// <summary>İlk ses izi satırı: üstünde (Top - SectionGapHeight .. Top) ayırıcı bant var.</summary>
        public bool StartsAudioSection;
        public int Bottom { get { return Top + Height; } }
    }

    /// <summary>Zaman çizgisi başlığındaki küçük düğmeler.</summary>
    internal enum HeaderPart
    {
        None,
        Body,
        Mute,
        Solo,
        Delete,
        Lock,
        Hide,
        /// <summary>"+": bu katmana ekle.</summary>
        Add
    }

    /// <summary>Bir keyframe elması: aynı ms'deki bütün yollar tek elmas.</summary>
    internal sealed class DiamondRef : IEquatable<DiamondRef>
    {
        public string OwnerId;
        public long TMs;

        public bool Equals(DiamondRef other)
        {
            return other != null && other.OwnerId == OwnerId && other.TMs == TMs;
        }

        public override bool Equals(object obj) { return Equals(obj as DiamondRef); }
        public override int GetHashCode() { return (OwnerId ?? "").GetHashCode() * 31 + TMs.GetHashCode(); }
    }

    /// <summary>Bir öğenin bir andaki anahtarları (ipucu ve çizim için).</summary>
    internal sealed class DiamondInfo
    {
        public long TMs;
        public List<string> Paths = new List<string>();
        public List<Keyframe> Keys = new List<Keyframe>();
    }

    /// <summary>Dışarıdan (Explorer) bırakılan dosyalar. Bileşen kendisi eklemez, ne yapılacağına form karar verir (video içe aktarma ilerleme gerektirir).</summary>
    public sealed class TimelineFilesDropEventArgs : EventArgs
    {
        public string[] Files;
        /// <summary>Bırakılan an (ms, ≥ 0).</summary>
        public long AtMs;
        /// <summary>Bırakılan satırdaki izin kimliği (ilk dosyanın türü uymuyorsa ya da boş yere bırakıldıysa null).</summary>
        public string TrackId;
        /// <summary>G96: araya bırakıldıysa yeni katmanın belgedeki sırası; değilse −1.</summary>
        public int NewTrackAt = -1;
    }

    internal static class TimelineItems
    {
        /// <summary>Anahtarları ms'ye göre grupla: aynı ms'de birden çok yol tek elmas olur.</summary>
        public static List<DiamondInfo> Diamonds(IAnimatable owner)
        {
            var map = new SortedDictionary<long, DiamondInfo>();
            foreach (KeyValuePair<string, List<Keyframe>> kv in owner.Animations)
                foreach (Keyframe k in kv.Value)
                {
                    DiamondInfo d;
                    if (!map.TryGetValue(k.TMs, out d)) { d = new DiamondInfo { TMs = k.TMs }; map[k.TMs] = d; }
                    d.Paths.Add(kv.Key);
                    d.Keys.Add(k);
                }
            return map.Values.ToList();
        }
    }
}
