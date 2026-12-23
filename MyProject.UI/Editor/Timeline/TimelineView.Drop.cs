using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    // Dışarıdan sürükle-bırak: kütüphane öğesi (efekt/preset/paket → DropRequested) ve Explorer dosyaları (→ FilesDropped).
    public partial class TimelineView
    {
        private bool _dropActive;
        private long _dropMs;
        private RowInfo _dropRow;

        private static TimelineDropData DropDataOf(DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(typeof(TimelineDropData))) return null;
            return e.Data.GetData(typeof(TimelineDropData)) as TimelineDropData;
        }

        private static string[] FilesOf(DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            return e.Data.GetData(DataFormats.FileDrop) as string[];
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect = DropDataOf(e) != null || FilesOf(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            bool library = DropDataOf(e) != null;
            bool files = !library && FilesOf(e) != null;
            if (!library && !files) { e.Effect = DragDropEffects.None; return; }
            TimelineDropData td = DropDataOf(e);
            if (td != null && td.Kind == TimelineDropKind.Transition) { TransitionDragOver(e, td); return; }   // G53
            Point p = PointToClient(new Point(e.X, e.Y));
            double hy = EdgeProximity(p.Y, HeaderHeight, CanvasHeight);
            if (hy != 0) ScrollTracksBy((int)Math.Round(hy * LaneHeight * 0.5));   // çok katmanda kenarda bekleyince kayar
            _dropActive = true;
            _dropMs = Math.Max(0, MsAtX(p.X));
            if (files)
            {
                // dosya: yakalama (snap) bırakılan ana uygulanır (Alt basılıysa kapalı)
                long guide;
                _dropMs = Math.Max(0, Snap(_dropMs, 0, true, false, null, out guide));
                _guideMs = guide;
            }
            LayerDrop drop = files ? FileDropAt(p.Y, FilesOf(e)) : LibraryDropAt(p.Y, td);
            _dropLineY = drop == null ? -1 : drop.LineY;
            _dropRow = drop == null || drop.TrackId == null ? null : RowOf(_session.Document.FindTrack(drop.TrackId));
            bool refused = drop != null && drop.Kind == LayerDropKind.Forbidden;
            e.Effect = refused ? DragDropEffects.None : DragDropEffects.Copy;
            if (refused) { _dropRow = null; _tip.Show(ReasonText(drop.Reason), this, p.X + UiTheme.Gap, p.Y + UiTheme.Gap * 2, 2500); }
            else _tip.Hide(this);
            Invalidate();
        }

        /// <summary>
        /// Kütüphane öğesinin gideceği katman; null = motor boş katman seçer. Kural sürüklemeyle aynı, iki farkla: klibin ya da yazının gövdesine
        /// bırakılan efekt onu etkilesin diye hemen ÜSTÜNE gider (en alttaki görüntüde alt kenar da: onun altında etkileyeceği bir şey yok); satırların altındaki boşluğa bırakılan efekt (altında hiçbir şey olmazdı) boş katmana.
        /// Kombo ve paket birden çok öğe taşır: yerini hep motor seçer.
        /// </summary>
        private LayerDrop LibraryDropAt(int clientY, TimelineDropData data)
        {
            if (_session == null || data == null || data.Kind == TimelineDropKind.Pack) return null;
            List<LayerRow> rows = LayerRows();
            int y = ContentYOf(clientY);
            LayerRow row = rows.FirstOrDefault(r => y >= r.Top && y < r.Bottom);
            if (row == null && rows.Count > 0 && y >= rows[rows.Count - 1].Bottom) return null;
            bool lowest = row != null && !row.Audio && !rows.Skip(rows.IndexOf(row) + 1).Any(r => !r.Audio);
            if (row != null && !row.Audio && row.Kind != ProjectDocument.EffectsKind && (lowest || y < row.Bottom - LayerDropRules.EdgeOf(row.Bottom - row.Top)))
            {
                int above = rows.IndexOf(row) - 1;
                if (y >= row.Top + LayerDropRules.EdgeOf(row.Bottom - row.Top) && above >= 0 && rows[above].Kind == ProjectDocument.EffectsKind && !rows[above].Locked)
                    return new LayerDrop { Kind = LayerDropKind.Into, TrackId = rows[above].TrackId };
                return LayerDropRules.Beside(row, true);
            }
            return LayerDropRules.Resolve(rows, y, ProjectDocument.EffectsKind, null, false, false);
        }

        /// <summary>Dosyanın gideceği katman (ilk dosyanın türüne göre); null = uygun boş katman aranır. Dosya hiçbir yerde geri çevrilmez.</summary>
        private LayerDrop FileDropAt(int clientY, string[] files)
        {
            if (_session == null || files == null || files.Length == 0) return null;
            string kind = MediaFileKinds.KindOf(files[0]);
            if (kind == null) return null;
            LayerDrop drop = LayerDropRules.Resolve(LayerRows(), ContentYOf(clientY), kind == MediaRef.AudioKind ? ProjectDocument.AudioKind : ProjectDocument.VideoKind, null, false, false);
            return drop.Kind == LayerDropKind.Forbidden ? null : drop;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            _tip.Hide(this);
            TransitionDragLeave();   // G53
            _dropActive = false;
            _dropLineY = -1;
            _guideMs = -1;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            TimelineDropData data = DropDataOf(e);
            string[] files = data == null ? FilesOf(e) : null;
            _dropActive = false;
            _dropLineY = -1;
            _guideMs = -1;
            Invalidate();
            if (_session == null) return;
            Point p = PointToClient(new Point(e.X, e.Y));
            if (data != null && data.Kind == TimelineDropKind.Transition) { TransitionDrop(p, data); return; }   // G53
            if (data != null)
            {
                LayerDrop drop = LibraryDropAt(p.Y, data);
                if (drop != null && drop.Kind == LayerDropKind.Forbidden) { Report(ReasonText(drop.Reason), true); return; }
                var handler = DropRequested;
                if (handler != null)
                    handler(this, new TimelineDropEventArgs { Data = data, AtMs = Math.Max(0, MsAtX(p.X)), TrackId = drop == null ? null : drop.TrackId, NewTrackAt = drop == null ? -1 : drop.NewAt });
                return;
            }
            if (files == null || files.Length == 0) return;
            long at = Math.Max(0, MsAtX(p.X));
            long guide;
            at = Math.Max(0, Snap(at, 0, true, false, null, out guide));
            LayerDrop to = FileDropAt(p.Y, files);
            var fh = FilesDropped;
            if (fh != null)
                fh(this, new TimelineFilesDropEventArgs { Files = files, AtMs = at, TrackId = to == null ? null : to.TrackId, NewTrackAt = to == null ? -1 : to.NewAt });
        }
    }
}
