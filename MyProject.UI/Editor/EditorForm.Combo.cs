using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Combos;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G89: kombonun editör içindeki akışı (seç → "Kombo olarak kaydet…" → kart → bırak). Form yalnız bağlar: içeriği motor çıkarır/bırakır, kaydı köprü yapar.
    public partial class EditorForm
    {
        /// <summary>Kaydetme penceresini gösterir. Testte değiştirilebilir (varsayılan ShowDialog).</summary>
        public Func<ComboSaveDialog, DialogResult> ShowComboDialog { get; set; }

        private void WireCombos()
        {
            _timeline.SaveComboRequested += (s, e) => SaveSelectionAsCombo();
            _libraryPanel.SaveComboRequested += (s, e) => SaveSelectionAsCombo();
            _timeline.SelectedItemChanged += (s, e) => _libraryPanel.CanSaveCombo = _timeline.HasComboItems;
        }

        /// <summary>Seçimi kombo olarak kaydeder; kaydedilince Kombo sekmesi açılır ve yeni kart vurgulanır. Belge değişmez.</summary>
        public bool SaveSelectionAsCombo()
        {
            if (_library == null) { ShowStatus(UiTerms.LibraryClosedNoCombo, true); return false; }
            if (_timeline.SelectedIds.Count == 0) { ShowStatus(UiText.T("combo.selectFirst"), true); return false; }
            ComboExtract extract = ComboContent.FromSelection(Session.Document, _timeline.SelectedIds);
            string blocked = null;
            try { if (!_library.CanSaveCombos) blocked = UiText.T("combo.databaseUpdate"); }
            catch (Exception ex) { blocked = UiText.F("combo.saveFailed", ex.Message); }
            if (Player.IsPlaying) Player.Pause();   // pencere açıkken arkada oynamasın

            int packId;
            string name;
            using (var dlg = new ComboSaveDialog(extract, _effects, _thumbs, ThumbnailSourceFor(extract.StartMs), _library.ComboExists,
                (n, overwrite) =>
                {
                    DataResult<int> r = _library.SaveCombo(n, extract.Content, overwrite);
                    return r.Success ? new ComboSaveOutcome { PackId = r.Data } : new ComboSaveOutcome { Error = UiTerms.Localize(r.Message) };
                }, blocked))
            {
                DialogResult answer = ShowComboDialog != null ? ShowComboDialog(dlg) : dlg.ShowDialog(this);
                if (answer != DialogResult.OK) return false;
                packId = dlg.SavedPackId;
                name = dlg.ComboName;
            }
            _libraryPanel.Reload();
            ShowSection(SectionCombos);
            _libraryPanel.RevealCombo(packId);
            ShowStatus(UiText.F("combo.saved", name), false);
            return true;
        }

        /// <summary>Zaman çizgisinden kaydedilen komboyu bırakır: tek komut, tek geri al; bırakılan öğeler seçili kalır.</summary>
        private void PlaceComboContent(JObject args, string title, long atMs)
        {
            CommandResult r = Session.Execute("placeCombo", new JObject(args) { ["layer"] = "free" });
            if (!r.Ok) { ShowStatus(ComboErrorText(r, args), true); return; }
            _timeline.SelectByIds(r.CreatedIds);
            List<string> missing = MissingEffects(args);
            // "Yeni iz oluşturuldu: 'trk_e5'" uyarı değil, beklenen sonuç: katman zaten ekranda görünür
            List<string> warnings = r.Warnings.Where(w => w.IndexOf("'trk_", StringComparison.Ordinal) < 0).ToList();
            string text = UiText.F("combo.placed", title, SecondsShort(atMs), r.CreatedIds.Count);
            if (missing.Count > 0) ShowStatus(text + " " + UiText.F("combo.missingEffects", string.Join(", ", missing)), true);
            else if (warnings.Count > 0) ShowStatus(text + " " + string.Join(" ", warnings), true);
            else ShowStatus(text, false);
        }

        private string ComboErrorText(CommandResult r, JObject args)
        {
            if (r.Errors[0].Code == ErrorCodes.UnknownEffect) return UiText.F("combo.allMissing", string.Join(", ", MissingEffects(args)));
            if (r.Errors[0].Code == ErrorCodes.OutOfRange && r.Errors[0].Path.EndsWith(".atMs", StringComparison.Ordinal)) return UiText.T("combo.beyondEnd");
            return EffectListView.ErrorText(r);
        }

        /// <summary>Komboda geçen ama artık bulunmayan efektler ("user/" öneki olmadan).</summary>
        private List<string> MissingEffects(JObject args)
        {
            return ((JArray)args["content"]["items"]).OfType<JObject>().Where(i => (string)i["type"] == ComboContent.EffectType).Select(i => (string)i["effect"])
                .Where(c => c != null && _effects.Resolve(c) == null).Distinct().Select(c => c.StartsWith("user/", StringComparison.Ordinal) ? c.Substring(5) : c).ToList();
        }

        private static string SecondsShort(long ms)
        {
            return (ms / 1000.0).ToString("0.0#", CultureInfo.CurrentCulture);
        }

        /// <summary>Zaman çizgisinin atMs anındaki video karesi (küçük resim zemini): o anda oynayan en alttaki video klibi; klip yoksa ilk video, o da yoksa null.</summary>
        private ThumbnailSource ThumbnailSourceFor(long atMs)
        {
            MediaRef media = Session.Document.Media;
            if (media == null) return null;
            foreach (Track t in Session.Document.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind && !x.Hidden))
            {
                ClipItem clip = t.Clips.FirstOrDefault(c => c.Generator == null && atMs >= c.StartMs && atMs < MyProject.Engine.Timeline.ClipEndMs(c));
                MediaRef m = clip == null ? null : Session.Document.FindMedia(clip.Media);
                if (m == null) continue;
                media = m;
                // Resim klibinde zaman yoktur: tek karesi alınır
                atMs = clip.IsImage ? 0 : (long)Math.Round(MyProject.Engine.Timeline.SourceMs(clip, atMs));   // klibin KAYNAĞINDAKİ an (G94: eskiden hep ilk videodan okunurdu)
                break;
            }
            // Son kareye yakın bir an istenirse ffmpeg kare bulamayabilir: iki kare payı bırak
            long lastSafe = Math.Max(0, media.DurationMs - 2000L * _transport.Fps.Den / Math.Max(1, _transport.Fps.Num));
            return new ThumbnailSource
            {
                VideoPath = media.Path, Fps = _transport.Fps, AtMs = Math.Max(0, Math.Min(atMs, lastSafe)), MediaWidth = media.Width, MediaHeight = media.Height
            };
        }

        /// <summary>G98: kartların zemini olan video karanlıksa kartlar örnek kareye geçer. Ölçü, zaman çizgisi şeridinin hazır resmindendir.</summary>
        private void UpdateThumbnailDarkness()
        {
            ThumbnailSource source = _libraryPanel.ThumbnailSourceNow;
            if (IsDisposed || source == null) return;
            MediaRef media = Session.Document.MediaPool.FirstOrDefault(m => m.Path == source.VideoPath);
            Bitmap thumb = media == null ? null : _timeline.MediaThumb(media);
            if (thumb != null) _libraryPanel.SourceTooDark = MeanLuma(thumb) < UiTheme.ThumbDarkLimit;
        }

        /// <summary>Resmin ortalama parlaklığı (0 siyah – 255 beyaz): 16×16 noktadan örneklenir, küçük resim için yeterli.</summary>
        private static double MeanLuma(Bitmap b)
        {
            const int n = 16;
            double sum = 0;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color c = b.GetPixel((x * 2 + 1) * b.Width / (2 * n), (y * 2 + 1) * b.Height / (2 * n));
                    sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;   // göz yeşile en duyarlı
                }
            return sum / (n * n);
        }
    }
}
