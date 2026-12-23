using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>"+" ile ekleme isteği. Bileşen kendisi eklemez: dosya seçmek ve efekt listesi formun işidir.</summary>
    public sealed class TimelineAddEventArgs : EventArgs
    {
        /// <summary>Eklenecek katman (yer doluysa hemen üstüne yeni katman).</summary>
        public string TrackId;
        /// <summary>Katmanın türü: video | audio | text | effects.</summary>
        public string Kind;
        public long AtMs;
        /// <summary>Menü açılacaksa yeri (denetim koordinatı).</summary>
        public Point Anchor;
    }

    // G96-D: katman başlığındaki "+", boş katmandaki davet, son klibin sağındaki "+ Ekle", en alttaki "+ Katman ekle"; hepsinin klavyesi ve erişilebilir adı.
    public partial class TimelineView
    {
        private const TextFormatFlags PillText = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;
        private static readonly HeaderPart[] ButtonParts = { HeaderPart.Mute, HeaderPart.Solo, HeaderPart.Delete, HeaderPart.Lock, HeaderPart.Hide, HeaderPart.Add };

        private int _addRowTop;                // "+ Katman ekle" satırı (içerik koordinatı)
        private Invite _pressedInvite;         // fare "+ …" kutusuna basıldı (sürüklenirse dikdörtgen seçime döner)
        private string _hoverInvite;

        /// <summary>Bir katmanın "+"sına, boş katman davetine ya da "+ Ekle"ye basıldı.</summary>
        public event EventHandler<TimelineAddEventArgs> AddRequested;

        private int AddRowHeight { get { return UiTheme.RowHeight + UiTheme.SmallGap; } }

        // ---------------------------------------------------------------- Davetler (boş katman, son klibin sağı)

        private sealed class Invite
        {
            public RowInfo Row;
            public Rectangle Bounds;
            public string Text;
            public long AtMs;
            /// <summary>Boş projenin henüz katmanı olmayan satırı (Row = null): video, yazı ya da ses.</summary>
            public string BlankKind;
            public string Key { get { return Row != null ? Row.Track.Id : "bos:" + BlankKind; } }
        }

        // ---------------------------------------------------------------- Boş proje: Yazı / Video / Ses yerleri

        /// <summary>
        /// Boş projede henüz açılmamış katmanların yeri (G98 Aşama 2): "+ Yazı ekle", "+ Video ya da görsel ekle", "+ Müzik ya da ses ekle". Yalnız çizimdir;
        /// belgede katman yoktur, basılınca ekleme kendi katmanını açar. İlk öğe eklenince hepsi kalkar.
        /// </summary>
        private sealed class BlankRow { public string Kind; public int Top, Height; }
        private readonly List<BlankRow> _blankRows = new List<BlankRow>();

        private int AddBlankRow(ProjectDocument doc, string kind, int y)
        {
            if (doc.Tracks.Any(t => t.Kind == kind)) return y;
            int h = kind == ProjectDocument.VideoKind ? VideoTrackHeight : kind == ProjectDocument.AudioKind ? GetTrackHeight("audio") : GetTrackHeight("text");
            _blankRows.Add(new BlankRow { Kind = kind, Top = y, Height = h });
            return y + h;
        }

        private Rectangle BlankBounds(BlankRow row)
        {
            return new Rectangle(ContentLeft + UiTheme.Gap, AbsY(row.Top) + UiTheme.SmallGap / 2, Math.Max(0, CanvasWidth - ContentLeft - 2 * UiTheme.Gap), row.Height - UiTheme.SmallGap);
        }

        /// <summary>Test için: boş projedeki "+ … ekle" yeri (tür: video, text, audio); yoksa Empty.</summary>
        public Rectangle GetBlankBounds(string kind)
        {
            EnsureLayout();
            BlankRow row = _blankRows.FirstOrDefault(b => b.Kind == kind);
            return row == null ? Rectangle.Empty : BlankBounds(row);
        }

        private static string BlankText(string kind) { return kind == ProjectDocument.AudioKind ? UiText.T("timeline.blankAddAudio") : AddText(kind); }

        private static string KindName(string kind)
        {
            return kind == ProjectDocument.VideoKind ? UiText.T("timeline.blankVideo") : kind == ProjectDocument.AudioKind ? UiText.T("timeline.blankAudio") : UiText.T("timeline.blankText");
        }

        private void DrawBlankRows(Graphics g)
        {
            if (_mode != DragMode.None && _dragStarted) return;
            g.SetClip(new Rectangle(ContentLeft, HeaderHeight, Math.Max(0, CanvasWidth - ContentLeft), ViewHeight));
            foreach (BlankRow row in _blankRows)
            {
                Rectangle r = BlankBounds(row);
                bool hot = _hoverInvite == "bos:" + row.Kind;
                SmoothingMode old = g.SmoothingMode;
                RoundRect.Smooth(g);
                if (hot) RoundRect.Fill(g, r, UiTheme.RadiusSmall, UiTheme.Blend(UiTheme.Accent, UiTheme.TimelineLane, 0.8));
                using (GraphicsPath path = RoundRect.Path(RoundRect.Inset(r, 0.5f), UiTheme.RadiusSmall))
                using (var pen = new Pen(hot ? UiTheme.Accent : UiTheme.Blend(UiTheme.TimelineRulerText, UiTheme.TimelineLane, 0.6), 1f) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
                g.SmoothingMode = old;
                TextRenderer.DrawText(g, BlankText(row.Kind), UiTheme.BodyFont, r, hot ? UiTheme.Text : UiTheme.TimelineRulerText, PillText);
            }
            g.ResetClip();
        }

        private static string AddText(string kind)
        {
            return kind == ProjectDocument.VideoKind ? UiText.T("timeline.addVideo") : kind == ProjectDocument.AudioKind ? UiText.T("timeline.addAudio") : kind == ProjectDocument.TextKind ? UiText.T("timeline.addText") : UiText.T("timeline.addEffect");
        }

        /// <summary>
        /// Satırdaki davet kutusu: boş katmanda ne ekleneceğini söyler ("+ Yazı ekle", oynatma kafasına), dolu video/ses katmanında son klibin
        /// hemen sağında durur ("+ Ekle", klibin bittiği ana). Görünür alana sığmıyorsa ya da katman kilitliyse yok.
        /// </summary>
        private Invite InviteOf(RowInfo row)
        {
            if (row == null || row.Track == null || row.Track.Locked) return null;
            Track t = row.Track;
            bool empty = TrackIsEmpty(t);
            if (!empty && !t.HasAudioSettings) return null;
            string text = empty ? AddText(t.Kind) : UiText.T("timeline.addAfter");
            int w = InviteWidth(text);
            long at = empty ? PlayheadNow : t.Clips.Max(c => Timeline.ClipEndMs(c));
            int barH = (t.Kind == ProjectDocument.VideoKind ? VideoTrackHeight : t.Kind == ProjectDocument.AudioKind ? GetTrackHeight("audio") : row.Height) - UiTheme.SmallGap;
            int h = Math.Min(barH, UiTheme.RowHeight);
            int x = empty ? ContentLeft + UiTheme.Gap : XAtMs(at) + UiTheme.SmallGap;
            if (x < ContentLeft || x + w > CanvasWidth) return null;
            return new Invite { Row = row, Text = text, AtMs = at, Bounds = new Rectangle(x, AbsY(row.Top) + UiTheme.SmallGap / 2 + (barH - h) / 2, w, h) };
        }

        private static int InviteWidth(string text)
        {
            return TextRenderer.MeasureText(text, UiTheme.CaptionFont, Size.Empty, PillText).Width + UiTheme.Gap * 2;
        }

        private Invite InviteAt(Point p)
        {
            if (p.X < ContentLeft || p.Y < HeaderHeight || p.Y >= CanvasHeight) return null;
            EnsureLayout();
            foreach (BlankRow b in _blankRows)
                if (BlankBounds(b).Contains(p)) return new Invite { BlankKind = b.Kind, Text = BlankText(b.Kind), AtMs = 0, Bounds = BlankBounds(b) };
            Invite i = InviteOf(RowAtY(p.Y));
            return i != null && i.Bounds.Contains(p) ? i : null;
        }

        /// <summary>Test için: katmandaki "+ …" davetinin yeri; yoksa Empty.</summary>
        public Rectangle GetInviteBounds(string trackId)
        {
            Track t = _session == null ? null : _session.Document.FindTrack(trackId);
            Invite i = t == null ? null : InviteOf(RowOf(t));
            return i == null ? Rectangle.Empty : i.Bounds;
        }

        private void DrawInvite(Graphics g, RowInfo row)
        {
            if (_mode != DragMode.None && _dragStarted) return;   // sürüklerken bırakma yerini kapatmasın
            Invite i = InviteOf(row);
            if (i == null) return;
            bool hot = i.Key == _hoverInvite;
            SmoothingMode old = g.SmoothingMode;
            RoundRect.Smooth(g);
            if (hot) RoundRect.Fill(g, i.Bounds, UiTheme.RadiusSmall, UiTheme.Blend(UiTheme.Accent, UiTheme.TimelineLane, 0.8));
            using (GraphicsPath path = RoundRect.Path(RoundRect.Inset(i.Bounds, 0.5f), UiTheme.RadiusSmall))
            using (var pen = new Pen(hot ? UiTheme.Accent : UiTheme.TimelineRulerText, 1f) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
            g.SmoothingMode = old;
            TextRenderer.DrawText(g, i.Text, UiTheme.CaptionFont, i.Bounds, hot ? UiTheme.Text : UiTheme.TimelineRulerText, PillText);
            if (row.Track.Kind != ProjectDocument.EffectsKind) return;
            // boş efekt katmanı: ikinci yol da yazılı dursun (sürükle)
            var hint = new Rectangle(i.Bounds.Right + UiTheme.Gap, i.Bounds.Y, Math.Max(0, CanvasWidth - i.Bounds.Right - UiTheme.Gap * 2), i.Bounds.Height);
            TextRenderer.DrawText(g, UiText.T("timeline.emptyEffects"), UiTheme.CaptionFont, hint, UiTheme.TimelineRulerText, LeftText | TextFormatFlags.PreserveGraphicsClipping);
        }

        private void RequestAdd(Invite i)
        {
            var anchor = new Point(i.Bounds.Left, i.Bounds.Bottom);
            if (i.Row != null) { RequestAdd(i.Row.Track, i.AtMs, anchor); return; }
            var h = AddRequested;
            if (h != null) h(this, new TimelineAddEventArgs { Kind = i.BlankKind, AtMs = 0, Anchor = anchor });
        }

        private void RequestAdd(Track t, long atMs, Point anchor)
        {
            if (t.Locked) { Report(UiText.T("timeline.dropLocked"), true); return; }
            var h = AddRequested;
            if (h != null) h(this, new TimelineAddEventArgs { TrackId = t.Id, Kind = t.Kind, AtMs = Math.Max(0, atMs), Anchor = anchor });
        }

        // ---------------------------------------------------------------- En alttaki "+ Katman ekle"

        /// <summary>"+ Katman ekle" düğmesinin yeri (denetim koordinatı).</summary>
        public Rectangle AddLayerBounds
        {
            get
            {
                EnsureLayout();
                return new Rectangle(UiTheme.SmallGap * 2, AbsY(_addRowTop) + UiTheme.SmallGap, ContentLeft - UiTheme.SmallGap * 4, AddRowHeight - UiTheme.SmallGap * 2);
            }
        }

        /// <summary>"+ Katman ekle" menüsü: video · yazı · efekt · ses.</summary>
        public ContextMenuStrip BuildAddLayerMenu()
        {
            ContextMenuStrip menu = NewMenu();
            AddLayerItems(menu.Items);
            return menu;
        }

        private void DrawAddLayer(Graphics g)
        {
            Rectangle r = AddLayerBounds;
            if (r.Bottom < HeaderHeight || r.Top > CanvasHeight) return;
            if (_hoverInvite == AddLayerKey) FillBar(g, r, UiTheme.SurfaceHover);
            TextRenderer.DrawText(g, UiText.T("timeline.addLayer"), UiTheme.CaptionFont, r, _hoverInvite == AddLayerKey ? UiTheme.Text : UiTheme.TimelineRulerText, LeftText);
        }

        private const string AddLayerKey = "+";

        // ---------------------------------------------------------------- Klavye: Tab ile başlıklara girilir

        private sealed class HeaderFocus
        {
            /// <summary>null = "+ Katman ekle".</summary>
            public string TrackId;
            public HeaderPart Part;
        }

        private HeaderFocus _headerFocus;

        /// <summary>Test için: klavye odağının durduğu başlık düğmesinin adı; odak başlıkta değilse null.</summary>
        public string FocusedHeaderName { get { return _headerFocus == null ? null : HeaderName(_headerFocus); } }

        /// <summary>Bütün başlık düğmeleri, yukarıdan aşağıya ve soldan sağa; sonda "+ Katman ekle".</summary>
        private List<HeaderFocus> HeaderButtons()
        {
            EnsureLayout();
            var list = new List<HeaderFocus>();
            foreach (RowInfo row in _rows.Where(r => r.Track != null))
                list.AddRange(ButtonParts.Where(p => !HeaderButton(row, p).IsEmpty).OrderBy(p => HeaderButton(row, p).X).Select(p => new HeaderFocus { TrackId = row.Track.Id, Part = p }));
            list.Add(new HeaderFocus { Part = HeaderPart.Add });
            return list;
        }

        private Rectangle HeaderBounds(HeaderFocus f)
        {
            if (f.TrackId == null) return AddLayerBounds;
            Track t = _session.Document.FindTrack(f.TrackId);
            return t == null ? Rectangle.Empty : HeaderButton(RowOf(t), f.Part);
        }

        /// <summary>Düğmenin okunur adı: "Video 2: Kilitle…". Fare ipucu da ekran okuyucu da bunu kullanır.</summary>
        private string HeaderName(HeaderFocus f)
        {
            if (f.TrackId == null) return UiText.T("timeline.addLayerName");
            Track t = _session.Document.FindTrack(f.TrackId);
            return t == null ? "" : UiText.F("timeline.headerButtonName", TrackName(t), HeaderPartTip(t, f.Part));
        }

        private static string HeaderPartTip(Track t, HeaderPart part)
        {
            switch (part)
            {
                case HeaderPart.Mute: return UiText.T("timeline.muteTip");
                case HeaderPart.Solo: return UiText.T("timeline.soloTip");
                case HeaderPart.Lock: return t.Locked ? UiText.T("menu.unlock") : UiText.T("timeline.lockTip");
                case HeaderPart.Hide: return t.Hidden ? UiText.T("timeline.showTip") : UiText.T("timeline.hideTip");
                case HeaderPart.Add: return UiText.T("timeline.addHereTip");
                default: return UiText.T("timeline.deleteEmptyTip");
            }
        }

        private void SetHeaderFocus(HeaderFocus f)
        {
            _headerFocus = f;
            if (f != null)
            {
                Rectangle r = HeaderBounds(f);   // görünür alana kaydır
                if (r.Top < HeaderHeight + 2) ScrollTracksBy(r.Top - HeaderHeight - UiTheme.Gap);
                else if (r.Bottom > CanvasHeight - 2) ScrollTracksBy(r.Bottom - CanvasHeight + UiTheme.Gap);
                int index = HeaderButtons().FindIndex(x => x.TrackId == f.TrackId && x.Part == f.Part);
                AccessibilityNotifyClients(AccessibleEvents.Focus, index);
            }
            Invalidate();
        }

        /// <summary>
        /// Tab: zaman çizgisinden başlık düğmelerine girer; oklar düğmeler ve katmanlar arasında gezer; Enter/Boşluk basar; Esc ya da Shift+Tab
        /// öğelere döner; ikinci Tab sonraki kontrole geçer. Form kısayollarından (ok = kare atla, boşluk = oynat) önce bakılır.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_session == null || !Focused || _mode != DragMode.None) return base.ProcessCmdKey(ref msg, keyData);
            if (_headerFocus == null)
            {
                if (keyData != Keys.Tab) return base.ProcessCmdKey(ref msg, keyData);
                SetHeaderFocus(HeaderButtons()[0]);
                return true;
            }
            List<HeaderFocus> all = HeaderButtons();
            int at = Math.Max(0, all.FindIndex(x => x.TrackId == _headerFocus.TrackId && x.Part == _headerFocus.Part));
            switch (keyData)
            {
                case Keys.Tab: SetHeaderFocus(null); return base.ProcessCmdKey(ref msg, keyData);
                case Keys.Shift | Keys.Tab:
                case Keys.Escape: SetHeaderFocus(null); return true;
                case Keys.Left: SetHeaderFocus(all[Math.Max(0, at - 1)]); return true;
                case Keys.Right: SetHeaderFocus(all[Math.Min(all.Count - 1, at + 1)]); return true;
                case Keys.Up:
                case Keys.Down:
                    int step = keyData == Keys.Up ? -1 : 1;
                    int i = at;
                    while (i >= 0 && i < all.Count && all[i].TrackId == all[at].TrackId) i += step;
                    if (i < 0 || i >= all.Count) return true;
                    // komşu katmanda aynı düğme; yoksa o katmanın ilk düğmesi
                    string track = all[i].TrackId;
                    SetHeaderFocus(all.FirstOrDefault(x => x.TrackId == track && x.Part == all[at].Part) ?? all.First(x => x.TrackId == track));
                    return true;
                case Keys.Enter:
                case Keys.Space: PressHeader(all[at]); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void PressHeader(HeaderFocus f)
        {
            Rectangle r = HeaderBounds(f);
            if (r.IsEmpty) return;
            if (f.TrackId == null) { ShowMenu(BuildAddLayerMenu(), new Point(r.Left, r.Bottom)); return; }
            HeaderClick(_session.Document.FindTrack(f.TrackId), f.Part, new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (_headerFocus != null && OpenMenu == null) { _headerFocus = null; Invalidate(); }
        }

        private void DrawHeaderFocus(Graphics g)
        {
            if (_headerFocus == null || !Focused) return;
            Rectangle r = HeaderBounds(_headerFocus);
            if (r.IsEmpty) return;
            g.SetClip(new Rectangle(0, HeaderHeight, ContentLeft, ViewHeight));
            RoundRect.FocusRing(g, r, UiTheme.RadiusSmall);
            g.ResetClip();
        }

        // ---------------------------------------------------------------- Ekran okuyucu

        protected override AccessibleObject CreateAccessibilityInstance() { return new TimelineAccessible(this); }

        /// <summary>Çizilen başlık düğmelerini (ve gerçek alt kontrolleri) ekran okuyucuya tek tek düğme olarak verir.</summary>
        private sealed class TimelineAccessible : ControlAccessibleObject
        {
            private readonly TimelineView _view;
            public TimelineAccessible(TimelineView view) : base(view) { _view = view; }

            private List<HeaderFocus> Buttons { get { return _view._session == null ? new List<HeaderFocus>() : _view.HeaderButtons(); } }
            public override int GetChildCount() { return Buttons.Count + _view.Controls.Count; }

            public override AccessibleObject GetChild(int index)
            {
                List<HeaderFocus> buttons = Buttons;
                if (index >= 0 && index < buttons.Count) return new HeaderAccessible(_view, this, buttons[index]);
                index -= buttons.Count;
                return index >= 0 && index < _view.Controls.Count ? _view.Controls[index].AccessibilityObject : null;
            }

            public override AccessibleObject GetFocused()
            {
                return _view._headerFocus != null && _view.Focused ? new HeaderAccessible(_view, this, _view._headerFocus) : base.GetFocused();
            }
        }

        private sealed class HeaderAccessible : AccessibleObject
        {
            private readonly TimelineView _view;
            private readonly AccessibleObject _parent;
            private readonly HeaderFocus _button;
            public HeaderAccessible(TimelineView view, AccessibleObject parent, HeaderFocus button) { _view = view; _parent = parent; _button = button; }

            public override AccessibleObject Parent { get { return _parent; } }
            public override AccessibleRole Role { get { return AccessibleRole.PushButton; } }
            public override string Name { get { return _view.HeaderName(_button); } set { } }
            public override Rectangle Bounds { get { return _view.RectangleToScreen(_view.HeaderBounds(_button)); } }
            public override string DefaultAction { get { return UiText.T("timeline.press"); } }
            public override void DoDefaultAction() { _view.PressHeader(_button); }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates s = AccessibleStates.Focusable;
                    HeaderFocus f = _view._headerFocus;
                    if (f != null && f.TrackId == _button.TrackId && f.Part == _button.Part && _view.Focused) s |= AccessibleStates.Focused;
                    Track t = _button.TrackId == null ? null : _view._session.Document.FindTrack(_button.TrackId);
                    if (t != null && (_button.Part == HeaderPart.Mute && t.Muted || _button.Part == HeaderPart.Solo && t.Solo || _button.Part == HeaderPart.Lock && t.Locked || _button.Part == HeaderPart.Hide && t.Hidden)) s |= AccessibleStates.Pressed;
                    return s;
                }
            }
        }
    }
}
