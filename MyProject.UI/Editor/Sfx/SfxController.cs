using System;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Sfx
{
    /// <summary>T2b: "Ses efekti ekle…" akışı: pencereyi açar, seçimi addSfx komutuna çevirir (tek geri al adımı), sonucu durum satırına yazar.</summary>
    public sealed class SfxController
    {
        private readonly Form _owner;
        private readonly Func<EditorSession> _session;
        private readonly Func<PreviewPlayer> _player;
        private readonly Func<long> _playhead;
        private readonly Action<string, bool> _status;
        private readonly Random _seeds = new Random();   // yalnız "hangi çeşit" seçimi; tohum belgeye yazılır, ses ondan üretilir

        /// <summary>Test için: pencereyi kullanıcı yerine yanıtlayan kanca (null = gerçek pencere).</summary>
        public Func<SfxChoice> DialogOverride { get; set; }

        public SfxController(Form owner, Func<EditorSession> session, Func<PreviewPlayer> player, Func<long> playhead, Action<string, bool> status)
        {
            _owner = owner;
            _session = session;
            _player = player;
            _playhead = playhead;
            _status = status;
        }

        public void Open()
        {
            PausePreview();   // pencere açıkken kafa yürümesin: düğmede yazan an ile eklenen an aynı olsun
            long at = Math.Max(0, _playhead());
            SfxChoice choice;
            if (DialogOverride != null) choice = DialogOverride();
            else
                using (var dlg = new SfxDialog(SfxDialog.Seconds(at), _seeds.Next(1, 1000000), PreviewPlayer.DefaultAudioOutput, PausePreview))
                    choice = dlg.ShowDialog(_owner) == DialogResult.OK ? dlg.Choice : null;
            if (choice != null) Add(choice, at);
        }

        private void PausePreview()
        {
            PreviewPlayer p = _player();
            if (p != null && p.IsPlaying) p.Pause();
        }

        private void Add(SfxChoice choice, long atMs)
        {
            var prms = new JObject();
            foreach (SfxParam sp in SfxLibrary.Find(choice.Kind).Params)
            {
                double v;
                if (!choice.Params.TryGetValue(sp.Name, out v)) continue;
                if (sp.IsInt) prms[sp.Name] = (long)Math.Round(v); else prms[sp.Name] = v;
            }
            CommandResult r = _session().Execute("addSfx", new JObject { ["kind"] = choice.Kind, ["atMs"] = atMs, ["params"] = prms, ["seed"] = choice.Seed });
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            _status(UiText.F("sfx.added", SfxText.Name(choice.Kind), SfxDialog.Seconds(atMs)), false);
        }
    }
}
