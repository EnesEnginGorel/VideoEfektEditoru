using System;
using System.Diagnostics;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// "Göster" süpürmesi: bir parametreyi en küçükten en büyüğe ve geri, kendi kendine gezdirir ki kullanıcı ne işe yaradığını görsün.
    ///
    /// FORMÜL: v(t) = min + (max − min) · (1 − cos(2π·t / T)) / 2, T = 2000 ms.
    /// (1 − cos)/2, t = 0'da 0, t = T/2'de 1, t = T'de yine 0 olan yumuşak bir dalgadır. Kosinüsün eğimi uçlarda sıfıra yaklaştığı için
    /// değer en küçük ve en büyük değerin YAKININDA yavaşlar, ortadan hızla geçer: göz uç değerleri (en çok ayırt edilen hâlleri)
    /// daha uzun görür. Doğrusal (üçgen) gidip gelseydi uçlarda ani dönüş olur, uç hâller bir an görünüp kaybolurdu.
    ///
    /// BELGEYE YAZILMAZ: hiçbir EditorSession komutu gönderilmez (geri al geçmişi ve "kaydedilmedi" durumu değişmez). Her tikte
    /// oturumun belgesinin KOPYASINDA yalnız o parametre değiştirilip önizleme oynatıcısına verilir; durunca gerçek belge geri verilir.
    /// Oynatma kafası öğenin etkisinin göründüğü yerde değilse başta öğenin zarf tepesine (başlangıç + yükseliş) gidilir, sonda geri dönülür.
    /// </summary>
    public sealed class ParamSweep : IDisposable
    {
        private readonly EditorSession _session;
        private readonly PreviewPlayer _player;
        private readonly Func<long> _playheadMs;
        private readonly Action<long> _seekMs;
        private readonly Timer _timer = new Timer();
        private readonly Stopwatch _clock = new Stopwatch();

        private string _itemId;
        private string _paramName;
        private double _min, _max;
        private Action<double> _onValue;
        private long _returnToMs = -1;     // süpürme kafayı taşıdıysa durunca dönülecek konum
        private int _documentsSent;
        private double _lastValue = double.NaN;

        /// <summary>Test için saat (ms): null = gerçek zaman.</summary>
        public Func<double> ClockOverride;

        public ParamSweep(EditorSession session, PreviewPlayer player, Func<long> playheadMs, Action<long> seekMs)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (player == null) throw new ArgumentNullException("player");
            _session = session;
            _player = player;
            _playheadMs = playheadMs ?? (() => 0L);
            _seekMs = seekMs ?? (ms => { });
            _timer.Interval = UiTheme.SweepIntervalMs;
            _timer.Tick += (s, e) => Tick();
        }

        /// <summary>Süpürme durdu (kullanıcı, Esc, seçim değişimi ya da öğe silindi): satır görünümü eski hâline döner.</summary>
        public event EventHandler Stopped;

        public bool IsRunning { get { return _paramName != null; } }
        public string ItemId { get { return _itemId; } }
        public string ParamName { get { return _paramName; } }

        /// <summary>Bu süpürmede oynatıcıya verilen belge kopyası sayısı.</summary>
        public int DocumentsSent { get { return _documentsSent; } }

        /// <summary>Son verilen değer (NaN: yok).</summary>
        public double LastValue { get { return _lastValue; } }

        /// <summary>v(t) = min + (max − min)·(1 − cos(2π·t/T))/2: t = 0 → min, t = T/2 → max, t = T → min.</summary>
        public static double ValueAt(double min, double max, double tMs)
        {
            double phase = 2 * Math.PI * tMs / UiTheme.SweepPeriodMs;
            return min + (max - min) * (1 - Math.Cos(phase)) / 2;
        }

        /// <summary>Başlatır (başka bir süpürme sürüyorsa önce onu durdurur). onValue her tikte gösterilen değerle çağrılır.</summary>
        public void Start(string itemId, string paramName, double min, double max, Action<double> onValue)
        {
            Stop();
            EffectItem item = _session.Document.FindItem(itemId);
            if (item == null || string.IsNullOrEmpty(paramName)) return;
            _itemId = itemId;
            _paramName = paramName;
            _min = min;
            _max = max;
            _onValue = onValue;
            _documentsSent = 0;
            _lastValue = double.NaN;
            MoveToPeakIfInvisible(item);
            _clock.Restart();
            Tick();
            _timer.Start();
        }

        /// <summary>Durdurur: oynatıcıya oturumun gerçek belgesi verilir, kafa taşındıysa eski yerine döner. Sürmüyorsa false.</summary>
        public bool Stop()
        {
            if (_paramName == null) return false;
            _timer.Stop();
            _clock.Stop();
            _paramName = null;
            _itemId = null;
            _onValue = null;
            _player.SetDocument(_session.Snapshot());
            if (_returnToMs >= 0) { _seekMs(_returnToMs); _returnToMs = -1; }
            var h = Stopped;
            if (h != null) h(this, EventArgs.Empty);
            return true;
        }

        /// <summary>
        /// Kafa öğenin etki aralığının dışında ya da zarf o anda ~0 ise efekt görünmez: kafayı zarf tepesine (başlangıç + yükseliş) götür.
        /// </summary>
        private void MoveToPeakIfInvisible(EffectItem item)
        {
            _returnToMs = -1;
            long now = _playheadMs();
            EnvelopeData env = item.Envelope;
            var spec = new EnvelopeSpec { AttackMs = env.AttackMs, HoldMs = env.HoldMs, DecayMs = env.DecayMs, Curve = env.Curve };
            long local = now - item.StartMs;
            bool inside = local >= 0 && local <= env.TotalMs;
            if (inside && spec.Evaluate(local) >= UiTheme.SweepVisibleEnvelope) return;
            _returnToMs = now;
            _seekMs(item.StartMs + env.AttackMs);
        }

        private void Tick()
        {
            if (_paramName == null) return;
            ProjectDocument copy = _session.Snapshot();
            EffectItem item = copy.FindItem(_itemId);
            if (item == null) { Stop(); return; }   // öğe silindi (ör. Geri Al)
            double t = ClockOverride != null ? ClockOverride() : _clock.Elapsed.TotalMilliseconds;
            double v = ValueAt(_min, _max, t);
            item.Params[_paramName] = v;   // yalnız KOPYA değişir; oturumun belgesi aynen kalır
            _lastValue = v;
            _documentsSent++;
            _player.SetDocument(copy);
            var cb = _onValue;
            if (cb != null) cb(v);
        }

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
        }
    }
}
