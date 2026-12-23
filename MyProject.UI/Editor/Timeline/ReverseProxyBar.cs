using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G68: ters oynatılan kliplerin çalışma kopyasını ARKA PLANDA hazırlar ve küçük bir şeritte ilerlemeyi gösterir
    /// ("⟲ Ters kopya hazırlanıyor… %40" + İptal). Hazırlık iş parçacığı havuzunda çalışır, arayüz donmaz; belge değişip kopya
    /// gereksizleşirse (geri al, ters kapatıldı) iş sessizce iptal edilir. Kopyayı üretme kuralı arayüzde değildir:
    /// <see cref="ReverseSources"/> (hangi kopya eksik) ve <see cref="ReverseProxy"/> (nasıl üretilir).
    /// </summary>
    public sealed class ReverseProxyBar : Control, IThemeContainer
    {
        public enum BarState { Idle, Working, Cancelled, Failed }

        public static string CancelText { get { return UiText.T("common.abort"); } }
        public static string RetryText { get { return UiText.T("proxy.retry"); } }

        private sealed class Job
        {
            public ReverseSource Source;
            public CancellationTokenSource Cancel = new CancellationTokenSource();
            public bool ByUser;
        }

        private readonly RoundButton _button = new RoundButton { Text = CancelText, Kind = ButtonKind.Secondary };
        private readonly HashSet<string> _blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // iptal edilen / başarısız kopyalar
        private ProjectDocument _doc;
        private Job _job;
        private double _progress;
        private string _text = "";

        /// <summary>Durum çubuğuna yazılacak ileti (metin, hata mı).</summary>
        public event Action<string, bool> Message;
        /// <summary>Bir kopya hazır oldu.</summary>
        public event EventHandler Ready;

        public BarState State { get; private set; }
        /// <summary>0–1.</summary>
        public double Progress { get { return _progress; } }
        public string StatusText { get { return _text; } }
        /// <summary>İptal / Yeniden dene düğmesi.</summary>
        public RoundButton Button { get { return _button; } }

        public ReverseProxyBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(UiTheme.ButtonWidth * 4, UiTheme.ControlHeight + UiTheme.Space2 * 2);
            AccessibleName = UiText.T("proxy.title");
            _button.Size = new Size(UiTheme.ButtonWidth + UiTheme.Space5, UiTheme.ControlHeight);
            _button.Click += (s, e) => { if (State == BarState.Working) CancelByUser(); else Retry(); };
            Controls.Add(_button);
            Visible = false;
        }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>Belge değişti: eksik kopya varsa hazırlığı başlatır; süren iş gereksizleştiyse iptal eder.</summary>
        public void Sync(ProjectDocument doc)
        {
            _doc = doc;
            if (doc == null || IsDisposed) return;
            Control host = Parent;
            if (host == null || !host.IsHandleCreated) return;   // tutamak yokken sonuç arayüze döndürülemez; tutamak gelince yeniden çağrılır

            List<ReverseSource> missing;
            try { missing = ReverseSources.Missing(doc); }
            catch (Exception ex) { Show(BarState.Failed, UiText.F("proxy.checkFailed", ex.Message)); return; }

            if (_job != null)
            {
                if (!missing.Any(m => string.Equals(m.Path, _job.Source.Path, StringComparison.OrdinalIgnoreCase))) _job.Cancel.Cancel();   // artık istenmiyor
                return;
            }
            if (missing.Count == 0) { _blocked.Clear(); Show(BarState.Idle, ""); return; }
            ReverseSource next = missing.FirstOrDefault(m => !_blocked.Contains(m.Path));
            if (next != null) Start(next);
            else if (State == BarState.Idle) Show(BarState.Cancelled, CancelledText(NameOf(missing[0].ClipId)));
        }

        /// <summary>Düğmedeki "İptal": süren hazırlık durur, yarım dosyalar silinir; "Yeniden dene" ile yeniden başlar.</summary>
        public void CancelByUser()
        {
            if (_job == null) return;
            _job.ByUser = true;
            _job.Cancel.Cancel();
        }

        public void Retry()
        {
            _blocked.Clear();
            State = BarState.Idle;
            Sync(_doc);
        }

        private void Start(ReverseSource source)
        {
            var job = new Job { Source = source };
            _job = job;
            _progress = 0;
            Show(BarState.Working, WorkingText(NameOf(source.ClipId), 0));
            var progress = new Sink(v => Post(() =>
            {
                if (_job != job) return;
                _progress = v;
                _text = WorkingText(NameOf(source.ClipId), v);
                Invalidate();
            }));
            Task.Run(() => ReverseProxy.Ensure(source.Request, progress, job.Cancel.Token))
                .ContinueWith(t => Post(() => Finished(job, t)), TaskScheduler.Default);
        }

        private void Finished(Job job, Task<string> task)
        {
            if (_job != job) return;
            _job = null;
            ReverseSource s = job.Source;
            if (job.Cancel.IsCancellationRequested)
            {
                if (job.ByUser)
                {
                    foreach (ReverseSource m in ReverseSources.Missing(_doc)) _blocked.Add(m.Path);
                    Show(BarState.Cancelled, CancelledText(NameOf(s.ClipId)));
                    Report(UiText.T("proxy.cancelled"), false);
                }
                else State = BarState.Idle;
            }
            else if (task.IsFaulted)
            {
                _blocked.Add(s.Path);
                string why = task.Exception != null ? task.Exception.GetBaseException().Message : UiText.T("proxy.unknownError");
                Show(BarState.Failed, UiText.F("proxy.failedShort", NameOf(s.ClipId)));
                Report(UiText.F("proxy.failed", NameOf(s.ClipId), why), true);
            }
            else
            {
                State = BarState.Idle;
                Report(UiText.F("proxy.ready", NameOf(s.ClipId)), false);
                var h = Ready;
                if (h != null) h(this, EventArgs.Empty);
            }
            if (State == BarState.Idle) Visible = false;
            Sync(_doc);
        }

        private void Post(Action a)
        {
            // Arka plan iş parçacığından arayüze dönüş; pencere kapanmışsa sessizce vazgeç
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(a);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void Report(string text, bool error)
        {
            var h = Message;
            if (h != null) h(text, error);
        }

        /// <summary>Klibin dosya adı; belgeden kalktıysa boş (iç kimlik gösterilmez).</summary>
        private string NameOf(string clipId)
        {
            return _doc == null ? "" : InspectorHeader.ClipName(_doc, _doc.FindClip(clipId));
        }

        private static string WorkingText(string clipId, double v)
        {
            return UiText.F("proxy.working", clipId, ((int)Math.Round(v * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private static string CancelledText(string clipId)
        {
            return UiText.F("proxy.none", clipId);
        }

        private void Show(BarState state, string text)
        {
            State = state;
            _text = text;
            _button.Text = state == BarState.Working ? CancelText : RetryText;
            Visible = state != BarState.Idle;
            if (Visible)
            {
                if (!IsHandleCreated) { IntPtr unused = Handle; }   // arka plandan BeginInvoke için tutamak şimdi oluşsun
                BringToFront();
            }
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            _button.Location = new Point(Width - _button.Width - UiTheme.Space2, (Height - _button.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiTheme.SurfaceRaised);
            using (var pen = new Pen(UiTheme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            int textWidth = Math.Max(0, _button.Left - UiTheme.Space2 * 2);
            var text = new Rectangle(UiTheme.Space2, 0, textWidth, Height - UiTheme.Space2);
            TextRenderer.DrawText(g, _text, UiTheme.CaptionFont, text, State == BarState.Failed ? UiTheme.Danger : UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (State != BarState.Working) return;
            var track = new Rectangle(UiTheme.Space2, Height - UiTheme.Space2 - UiTheme.Space1 / 2, textWidth, UiTheme.Space1);
            using (var b = new SolidBrush(UiTheme.Border)) g.FillRectangle(b, track);
            using (var b = new SolidBrush(UiTheme.Accent)) g.FillRectangle(b, track.X, track.Y, (int)(track.Width * Math.Max(0.0, Math.Min(1.0, _progress))), track.Height);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _job != null) { _job.Cancel.Cancel(); _job = null; }
            base.Dispose(disposing);
        }

        private sealed class Sink : IProgress<double>
        {
            private readonly Action<double> _report;
            public Sink(Action<double> report) { _report = report; }
            public void Report(double value) { _report(value); }
        }
    }
}
