using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Tam ekran önizleme: kenarlıksız, formun bulunduğu ekranı kaplar, siyah zemin; görüntü en-boy oranı korunarak sığar.
    /// Editörün PreviewPlayer'ının karelerini çizer (ikinci oynatıcı YOK): kapanınca editör aynı konumdan sürer.
    /// Alt şerit editördeki TransportBar'ın aynısıdır; fare 2 sn kıpırdamazsa şerit ve imleç gizlenir.
    /// Esc / F / çift tık → çık; Boşluk oynat/durdur, ←/→ kare (TransportBar.HandleKey).
    /// </summary>
    public class FullscreenPreviewForm : Form
    {
        private const int IdleHideMs = 2000;
        private const int IdlePollMs = 200;

        private readonly PreviewView _view = new PreviewView { Borderless = true };
        private readonly TransportBar _bar = new TransportBar();
        private readonly Timer _idleTimer = new Timer { Interval = IdlePollMs };
        private readonly System.Diagnostics.Stopwatch _idle = System.Diagnostics.Stopwatch.StartNew();
        private Point _lastCursor;
        private bool _cursorHidden;

        public FullscreenPreviewForm(PreviewPlayer player, FrameRate fps, Screen screen)
        {
            if (player == null) throw new ArgumentNullException("player");
            Text = UiText.T("editor.fullscreenTitle");
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            KeyPreview = true;
            Bounds = (screen ?? Screen.PrimaryScreen).Bounds;

            _view.Dock = DockStyle.Fill;
            _bar.FullscreenExitMode = true;   // tam ekran simgesi yerine "Pencereye dön (Esc)"
            Controls.Add(_view);
            Controls.Add(_bar);
            _bar.BringToFront();   // şerit görüntünün ÜSTÜNDE yüzer: gizlenip görününce görüntü kıpırdamaz

            UiTheme.Apply(this);
            BackColor = UiTheme.PreviewBackground;

            _view.Attach(player);
            _bar.Fps = fps;
            _bar.Attach(player);
            _bar.FullscreenRequested += (s, e) => Close();
            _view.SurfaceDoubleClick += (s, e) => Close();

            _lastCursor = Cursor.Position;
            _idleTimer.Tick += (s, e) => CheckIdle();
            _idleTimer.Start();
        }

        public PreviewView View { get { return _view; } }
        public TransportBar Transport { get { return _bar; } }
        /// <summary>Alt şerit görünüyor mu (fare 2 sn durunca gizlenir).</summary>
        public bool BarVisible { get { return _bar.Visible; } }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            // Şerit alt kenarda, tam genişlikte; görüntü bütün formu kaplar (Dock = Fill şeridi saymaz, şerit üstte yüzer)
            _bar.SetBounds(0, ClientSize.Height - _bar.Height, ClientSize.Width, _bar.Height);
            _view.SendToBack();
        }

        /// <summary>Fare hareket etmezse şerit + imleç gizlenir, hareket edince görünür. Kaydırıcı sürüklenirken gizlenmez.</summary>
        private void CheckIdle()
        {
            Point now = Cursor.Position;
            if (now != _lastCursor || _bar.Slider.IsDragging || _bar.VolumeSlider.IsDragging)
            {
                _lastCursor = now;
                _idle.Restart();
                SetChromeVisible(true);
            }
            else if (_idle.ElapsedMilliseconds >= IdleHideMs) SetChromeVisible(false);
        }

        private void SetChromeVisible(bool visible)
        {
            if (_bar.Visible != visible) _bar.Visible = visible;
            if (visible && _cursorHidden) { Cursor.Show(); _cursorHidden = false; }
            else if (!visible && !_cursorHidden && ContainsFocus) { Cursor.Hide(); _cursorHidden = true; }
        }

        /// <summary>Test/tanı: fareyi beklemeden şeridi gizle/göster (gerçek kullanımda CheckIdle yapar).</summary>
        public void SimulateIdle(bool idle)
        {
            if (idle) SetChromeVisible(false);
            else { _idle.Restart(); SetChromeVisible(true); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == Keys.F) { Close(); return true; }
            if (_bar.HandleKey(keyData))
            {
                _idle.Restart();
                SetChromeVisible(true);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _idleTimer.Stop();
            if (_cursorHidden) { Cursor.Show(); _cursorHidden = false; }
            _view.Attach(null);
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _idleTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
