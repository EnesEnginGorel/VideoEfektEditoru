using System;
using System.Drawing;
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
        private int _dropLane;
        private bool _dropIsFiles;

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
            DropDataOf(e);
            TimelineDropData td = DropDataOf(e);
            if (td != null && td.Kind == TimelineDropKind.Transition) { TransitionDragOver(e, td); return; }   // G53
            e.Effect = DragDropEffects.Copy;
            Point p = PointToClient(new Point(e.X, e.Y));
            _dropActive = true;
            _dropIsFiles = files;
            _dropMs = Math.Max(0, MsAtX(p.X));
            if (files)
            {
                // dosya: bırakılan satır; yakalama (snap) bırakılan ana uygulanır (Alt basılıysa kapalı)
                _dropRow = RowAtY(p.Y);
                long guide;
                _dropMs = Math.Max(0, Snap(_dropMs, 0, true, false, null, out guide));
                _guideMs = guide;
            }
            else
            {
                _dropLane = DropLaneAt(p.Y);
                _dropRow = _session != null ? RowOf(_session.Document.EffectsTrack) : null;
            }
            Invalidate();
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            TransitionDragLeave();   // G53
            _dropActive = false;
            _guideMs = -1;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            TimelineDropData data = DropDataOf(e);
            string[] files = data == null ? FilesOf(e) : null;
            _dropActive = false;
            _guideMs = -1;
            Invalidate();
            if (_session == null) return;
            Point p = PointToClient(new Point(e.X, e.Y));
            if (data != null && data.Kind == TimelineDropKind.Transition) { TransitionDrop(p, data); return; }   // G53
            if (data != null)
            {
                var handler = DropRequested;
                if (handler != null)
                    handler(this, new TimelineDropEventArgs { Data = data, AtMs = Math.Max(0, MsAtX(p.X)), Lane = DropLaneAt(p.Y) });
                return;
            }
            if (files == null || files.Length == 0) return;
            RowInfo row = RowAtY(p.Y);
            long at = Math.Max(0, MsAtX(p.X));
            long guide;
            at = Math.Max(0, Snap(at, 0, true, false, null, out guide));
            var fh = FilesDropped;
            if (fh != null)
                fh(this, new TimelineFilesDropEventArgs { Files = files, AtMs = at, TrackId = row != null && row.Track != null ? row.Track.Id : null });
        }

        /// <summary>Bırakılan efekt satırı (0 tabanlı; LaneCount = en alta, yeni satır).</summary>
        private int DropLaneAt(int y)
        {
            if (_session == null) return 0;
            RowInfo row = RowOf(_session.Document.EffectsTrack);
            if (row == null) return 0;
            int lane = (int)Math.Floor((y - AbsY(row.Top)) / (double)LaneHeight);
            return Math.Max(0, Math.Min(LaneCount, lane));
        }
    }
}
