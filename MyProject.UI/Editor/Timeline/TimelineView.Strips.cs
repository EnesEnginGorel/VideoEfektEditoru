using System;
using System.Drawing;
using System.Linq;
using MyProject.Engine;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    // Küçük resim şeritleri ve dalga formları (medya başına önbellek: ClipStripCache). Yükleme arka planda.
    public partial class TimelineView
    {
        private readonly ClipStripCache _strips;

        /// <summary>Şerit/dalga formu arka planda yükleniyor mu (herhangi bir medya için).</summary>
        public bool StripsLoading { get { return _strips.AnyLoading; } }

        /// <summary>İlk video medyasının yüklenen küçük resim sayısı (yoksa 0).</summary>
        public int ThumbnailCount
        {
            get { MediaStripEntry e = PrimaryEntry(); return e != null && e.Thumbs != null ? e.Thumbs.Count : 0; }
        }

        /// <summary>İlk video medyasının dalga formunun kova sayısı (yüklenmediyse −1, ses yoksa 0).</summary>
        public int WaveformBucketCount
        {
            get { MediaStripEntry e = PrimaryEntry(); return e != null && e.Wave != null ? e.Wave.Peaks.Length : -1; }
        }

        /// <summary>İlk video medyasının son yükleme hatası (yoksa null).</summary>
        public string StripsError
        {
            get { MediaStripEntry e = PrimaryEntry(); return e != null ? e.Error : null; }
        }

        /// <summary>Herhangi bir medyanın şerit/dalga formu yüklemesi bitti (başarılı ya da hatalı); UI iş parçacığında.</summary>
        public event EventHandler StripsLoaded;

        private MediaStripEntry PrimaryEntry()
        {
            if (_session == null) return null;
            MediaRef m = _session.Document.Media;
            return m == null ? null : _strips.Find(m.Path);
        }

        private MediaStripEntry EntryOf(MediaRef m)
        {
            return m == null || string.IsNullOrEmpty(m.Path) ? null : _strips.Find(m.Path);
        }

        /// <summary>Belgedeki medyaların şeritlerini hazırlar (yeniler arka planda yüklenir, kalkanlar atılır).</summary>
        private void EnsureStrips()
        {
            if (_session == null) return;
            _strips.Sync(_session.Document, VideoTrackHeight - UiTheme.SmallGap);
        }

        private void OnStripLoaded(MediaStripEntry entry)
        {
            _layoutRevision = -1;   // dosya sessiz çıktıysa ses bölümü kalkar
            SyncScrollBars();
            Invalidate();
            var handler = StripsLoaded;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
