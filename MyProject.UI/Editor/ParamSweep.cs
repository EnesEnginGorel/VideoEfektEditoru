using System;
using System.Diagnostics;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// "Göster" ile gezdirilecek tek bir değer: neyin, hangi aralıkta, belgenin KOPYASINA nasıl yazılacağı ve görünmesi için
    /// oynatma kafasının nereye gitmesi gerektiği. Denetçiler yalnız bunu kurar; gezdirme mantığı <see cref="ParamSweep"/>'te tektir.
    /// </summary>
    public sealed class SweepTarget
    {
        /// <summary>Öğe kimliği (fx_, cl_, tx_, tr_ ya da "camera").</summary>
        public string ItemId;
        /// <summary>Alan adı: parametre adı ya da yol ("transform.x", "style.sizePx"). Aynı öğe + ad = aynı düğme.</summary>
        public string Name;
        public double Min, Max;
        /// <summary>(belge kopyası, değer, oynatma kafası ms) → gösterilecek belge. null = hedef artık yok (süpürme durur).</summary>
        public Func<ProjectDocument, double, long, ProjectDocument> Apply;
        /// <summary>(belge, oynatma kafası ms) → değişiklik şu anda görünmüyorsa gidilecek an (ms); görünüyorsa null.</summary>
        public Func<ProjectDocument, long, long?> MoveTo;

        /// <summary>Efekt (ya da üretici) öğesinin bir parametresi.</summary>
        public static SweepTarget EffectParam(string itemId, string paramName, double min, double max)
        {
            return new SweepTarget
            {
                ItemId = itemId, Name = paramName, Min = min, Max = max,
                Apply = (doc, v, head) =>
                {
                    EffectItem item = doc.FindItem(itemId);
                    if (item == null) return null;
                    item.Params[paramName] = v;   // yalnız KOPYA değişir
                    return doc;
                },
                MoveTo = (doc, now) =>
                {
                    EffectItem item = doc.FindItem(itemId);
                    if (item == null) return null;
                    // Üretici bütün klip boyunca sürer: klibin ortası giriş/çıkış animasyonlarından da uzaktır
                    ClipItem generatorClip = doc.FindGeneratorClip(itemId);
                    if (generatorClip != null)
                        return OutsideRange(now, generatorClip.StartMs, Timeline.ClipEndMs(generatorClip));
                    EnvelopeData env = item.Envelope;
                    long origin = doc.OriginOf(item);   // klip efektinde startMs KLİBE göredir
                    long local = now - origin;
                    bool inside = local >= 0 && local <= env.TotalMs;
                    if (inside && env.ToSpec().Evaluate(local) >= UiTheme.SweepVisibleEnvelope) return null;
                    return origin + env.AttackMs;
                }
            };
        }

        /// <summary>Geçişin bir parametresi.</summary>
        public static SweepTarget TransitionParam(string transitionId, string paramName, double min, double max)
        {
            return new SweepTarget
            {
                ItemId = transitionId, Name = paramName, Min = min, Max = max,
                Apply = (doc, v, head) =>
                {
                    Track track;
                    TransitionItem tr = TransitionRules.Find(doc, transitionId, out track);
                    if (tr == null) return null;
                    tr.Params[paramName] = v;
                    return doc;
                },
                MoveTo = (doc, now) =>
                {
                    Track track;
                    TransitionItem tr = TransitionRules.Find(doc, transitionId, out track);
                    TransitionWindow w = tr == null ? null : TransitionRules.Window(track, tr);
                    if (w == null) return null;
                    // Geçişin başında ve sonunda iki görüntüden biri neredeyse tektir: ortadaki %60'ta değilse tam ortaya git
                    long edge = w.DurationMs / 5;
                    if (now >= w.StartMs + edge && now < w.EndMs - edge) return null;
                    return w.StartMs + w.DurationMs / 2;
                }
            };
        }

        /// <summary>
        /// Klip, kamera ve yazı alanları: kaydırıcının göndereceği komutlar (build) geçici bir oturumda belge KOPYASINA uygulanır.
        /// Asıl oturuma hiçbir şey gitmediği için geri al adımı oluşmaz; anahtarlı alanda da o anki karede tam v görünür.
        /// </summary>
        public static SweepTarget Commands(IEffectSource effects, string itemId, string name, double min, double max,
            Func<ProjectDocument, double, long, JArray> build, Func<ProjectDocument, long, long?> moveTo)
        {
            return new SweepTarget
            {
                ItemId = itemId, Name = name, Min = min, Max = max, MoveTo = moveTo,
                Apply = (doc, v, head) =>
                {
                    JArray commands = build(doc, v, head);
                    if (commands == null || commands.Count == 0) return null;
                    var scratch = new EditorSession(doc, effects);
                    scratch.ExecuteBatch(commands);   // reddedilirse (kilitli iz) scratch.Document değişmeden kalır
                    return scratch.Document;
                }
            };
        }

        /// <summary>Klip ya da yazı: kafa öğenin üstünde değilse ortasına git. Kamera her an etkilidir (null).</summary>
        public static long? MoveIntoItem(ProjectDocument doc, string id, long now)
        {
            IAnimatable owner = doc.FindAnimatable(id);
            var clip = owner as ClipItem;
            if (clip != null) return OutsideRange(now, clip.StartMs, Timeline.ClipEndMs(clip));
            var text = owner as TextItem;
            if (text != null) return OutsideRange(now, text.StartMs, text.StartMs + text.DurationMs);
            return null;
        }

        /// <summary>Kafa [from, to) dışındaysa aralığın ortası, içindeyse null.</summary>
        public static long? OutsideRange(long now, long fromMs, long toMs)
        {
            if (now >= fromMs && now < toMs) return null;
            return fromMs + (toMs - fromMs) / 2;
        }
    }

    /// <summary>
    /// "Göster" süpürmesi: bir değeri en küçükten en büyüğe ve geri, kendi kendine gezdirir ki kullanıcı ne işe yaradığını görsün.
    ///
    /// FORMÜL: v(t) = min + (max − min) · (1 − cos(2π·t / T)) / 2, T = 2000 ms.
    /// (1 − cos)/2, t = 0'da 0, t = T/2'de 1, t = T'de yine 0 olan yumuşak bir dalgadır. Kosinüsün eğimi uçlarda sıfıra yaklaştığı için
    /// değer en küçük ve en büyük değerin YAKININDA yavaşlar, ortadan hızla geçer: göz uç değerleri (en çok ayırt edilen hâlleri)
    /// daha uzun görür. Doğrusal (üçgen) gidip gelseydi uçlarda ani dönüş olur, uç hâller bir an görünüp kaybolurdu.
    ///
    /// BELGEYE YAZILMAZ: asıl oturuma hiçbir komut gönderilmez (geri al geçmişi ve "kaydedilmedi" durumu değişmez). Her tikte
    /// oturumun belgesinin KOPYASINDA yalnız o değer değiştirilip önizleme oynatıcısına verilir; durunca gerçek belge geri verilir.
    /// Oynatma kafası değişikliğin göründüğü yerde değilse başta oraya gidilir, sonda geri dönülür.
    /// Bir editörde TEK örnek vardır (denetçiler paylaşır): biri başlayınca öteki durur.
    /// </summary>
    public sealed class ParamSweep : IDisposable
    {
        private readonly EditorSession _session;
        private readonly PreviewPlayer _player;
        private readonly Func<long> _playheadMs;
        private readonly Action<long> _seekMs;
        private readonly Timer _timer = new Timer();
        private readonly Stopwatch _clock = new Stopwatch();

        private SweepTarget _target;
        private Action<double> _onValue;
        private long _returnToMs = -1;     // süpürme kafayı taşıdıysa durunca dönülecek konum
        private bool _waitingForPause;     // başlarken oynatma sürüyordu: "oynatma başladı" denetimi duraklayana kadar beklenir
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

        /// <summary>Süpürme durdu (kullanıcı, Esc, seçim değişimi, oynatma ya da öğe silindi): satır görünümü eski hâline döner.</summary>
        public event EventHandler Stopped;

        public bool IsRunning { get { return _target != null; } }
        public string ItemId { get { return _target == null ? null : _target.ItemId; } }
        public string ParamName { get { return _target == null ? null : _target.Name; } }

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

        /// <summary>Düğme davranışı: aynı hedef sürüyorsa yalnız durdurur, değilse (varsa öncekini durdurup) başlatır.</summary>
        public void Toggle(SweepTarget target, Action<double> onValue)
        {
            if (target == null) return;
            bool same = _target != null && _target.ItemId == target.ItemId && _target.Name == target.Name;
            Stop();
            if (!same) Start(target, onValue);
        }

        /// <summary>Efekt parametresi için kısa yol.</summary>
        public void Start(string itemId, string paramName, double min, double max, Action<double> onValue)
        {
            if (string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(paramName)) return;
            Start(SweepTarget.EffectParam(itemId, paramName, min, max), onValue);
        }

        /// <summary>Başlatır (başka bir süpürme sürüyorsa önce onu durdurur). onValue her tikte gösterilen değerle çağrılır.</summary>
        public void Start(SweepTarget target, Action<double> onValue)
        {
            Stop();
            if (target == null) return;
            _target = target;
            _onValue = onValue;
            _documentsSent = 0;
            _lastValue = double.NaN;
            _waitingForPause = _player.IsPlaying;
            if (_waitingForPause) _player.Pause();
            MoveToVisible(target);
            _clock.Restart();
            Tick();
            if (_target != null) _timer.Start();
        }

        /// <summary>Durdurur: oynatıcıya oturumun gerçek belgesi verilir, kafa taşındıysa eski yerine döner. Sürmüyorsa false.</summary>
        public bool Stop()
        {
            return Stop(true);
        }

        private bool Stop(bool seekBack)
        {
            if (_target == null) return false;
            _timer.Stop();
            _clock.Stop();
            _target = null;
            _onValue = null;
            _player.SetDocument(_session.Snapshot());
            if (seekBack && _returnToMs >= 0) _seekMs(_returnToMs);
            _returnToMs = -1;
            var h = Stopped;
            if (h != null) h(this, EventArgs.Empty);
            return true;
        }

        private void MoveToVisible(SweepTarget target)
        {
            _returnToMs = -1;
            if (target.MoveTo == null) return;
            long now = _playheadMs();
            long? to = target.MoveTo(_session.Document, now);
            if (!to.HasValue) return;
            _returnToMs = now;
            _seekMs(to.Value);
        }

        private void Tick()
        {
            SweepTarget target = _target;
            if (target == null) return;
            // Oynatma başladı (boşluk, ▶): değer eski hâline döner; kafa oynatmanın olduğu yerde kalır
            if (!_player.IsPlaying) _waitingForPause = false;
            else if (!_waitingForPause) { Stop(false); return; }

            double t = ClockOverride != null ? ClockOverride() : _clock.Elapsed.TotalMilliseconds;
            double v = ValueAt(target.Min, target.Max, t);
            ProjectDocument shown = target.Apply(_session.Snapshot(), v, _playheadMs());
            if (shown == null) { Stop(); return; }   // öğe silindi (ör. Geri Al)
            _lastValue = v;
            _documentsSent++;
            _player.SetDocument(shown);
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
