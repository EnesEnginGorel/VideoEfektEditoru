using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Entities;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// Efektlerim penceresi: G47'den beri İNCE KABUK. Bütün içerik (liste, ayrıntı kartı, düğmeler, iş akışı) EffectManagerView
    /// UserControl'ündedir; Kütüphanem penceresinin "Efektler" sekmesi de aynı görünümü barındırır. Eski çağıranlar ve testler
    /// bu sınıfın üyelerini aynen kullanmaya devam eder (hepsi görünüme iletilir).
    /// </summary>
    public class EffectManagerForm : Form
    {
        private readonly EffectManagerView _view = new EffectManagerView();

        public EffectManagerForm()
        {
            Text = UiText.T("menu.effects");
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(UiTheme.SidePanelWidth * 3 + UiTheme.LabelWidth, UiTheme.SidePanelWidth * 2);
            MinimumSize = new Size(UiTheme.SidePanelWidth * 3, UiTheme.SidePanelWidth * 2 - UiTheme.LabelWidth);
            Controls.Add(_view);
            UiTheme.Apply(this);
        }

        /// <summary>İçerik görünümü (Kütüphanem'deki sekmeyle aynı sınıf).</summary>
        public EffectManagerView View { get { return _view; } }

        public Func<string, bool> Confirm { get { return _view.Confirm; } set { _view.Confirm = value; } }
        public Func<IList<EffectDefinition>, string> PickBuiltIn { get { return _view.PickBuiltIn; } set { _view.PickBuiltIn = value; } }

        public int RowCount { get { return _view.RowCount; } }
        public string StatusText { get { return _view.StatusText; } }
        public string DetailName { get { return _view.DetailName; } }
        public string DetailCode { get { return _view.DetailCode; } }
        public int DetailParamCount { get { return _view.DetailParamCount; } }
        public string DetailWeightText { get { return _view.DetailWeightText; } }
        public string DetailWeightKind { get { return _view.DetailWeightKind; } }
        public int DetailFrameCount { get { return _view.DetailFrameCount; } }
        public string DetailMessage { get { return _view.DetailMessage; } }

        public void ReloadList(string search = null) { _view.ReloadList(search); }
        public void SelectById(int effectId) { _view.SelectById(effectId); }

        public static string BuildDeleteConfirmText(string effectName, IList<string> presetNames)
        {
            return EffectManagerView.BuildDeleteConfirmText(effectName, presetNames);
        }

        public Result DeleteSelected() { return _view.DeleteSelected(); }
        public ShaderEditorForm OpenNewEditor() { return _view.OpenNewEditor(); }
        public ShaderEditorForm OpenEditEditor() { return _view.OpenEditEditor(); }
        public ShaderEditorForm OpenCopyEditor(string builtInCode) { return _view.OpenCopyEditor(builtInCode); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            _view.Shutdown();   // ShowDialog ile açıldıysa Dispose gecikebilir: render iş parçacığı hemen dursun
        }
    }
}
