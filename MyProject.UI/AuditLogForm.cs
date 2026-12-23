using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Helpers;

namespace MyProject.UI
{
    public partial class AuditLogForm : Form
    {
        private readonly AuditService _auditService;
        /// <summary>Doluysa veritabanı yerine bu liste gösterilir (test/önizleme).</summary>
        private readonly List<Entities.AuditLog> _fixedLogs;

        public AuditLogForm()
        {
            InitializeComponent();
            ApplyTexts();
            _auditService = new AuditService();
            ShowFilterNames();
            cmbFilter.SelectedIndex = 0; // "Tümü"
            LoadLogs();
            UiTheme.ApplyColorsOnly(this);
        }

        /// <summary>Test/önizleme: verilen kayıtları gösterir, veritabanına gitmez (ThemeUiSandbox iki temada ekran görüntüsü alır).</summary>
        internal AuditLogForm(List<Entities.AuditLog> logs)
        {
            InitializeComponent();
            ApplyTexts();
            _fixedLogs = logs;
            ShowFilterNames();
            cmbFilter.SelectedIndex = 0; // "Tümü"
            LoadLogs();
            UiTheme.ApplyColorsOnly(this);
        }

        // Süzgeç değeri ("Tümü") servise gider ve değişmez; yalnız listede yazılan ad çevrilir
        private void ShowFilterNames()
        {
            cmbFilter.Format += (s, e) => { if (Equals(e.ListItem, "Tümü")) e.Value = UiText.T("audit.all"); };
        }

        private void LoadLogs()
        {
            try
            {
                string selectedFilter = cmbFilter.SelectedItem?.ToString();
                var logs = _fixedLogs ?? _auditService.GetAuditLogs(300, selectedFilter);

                dgvLogs.DataSource = null;
                dgvLogs.DataSource = logs;

                // Başlıklar ve biçimlendirme
                if (dgvLogs.Columns["AuditLogId"] != null)
                {
                    dgvLogs.Columns["AuditLogId"].HeaderText = "ID";
                    dgvLogs.Columns["AuditLogId"].FillWeight = 40;
                }
                if (dgvLogs.Columns["CreatedAt"] != null)
                {
                    dgvLogs.Columns["CreatedAt"].HeaderText = UiText.T("audit.colDate");
                    dgvLogs.Columns["CreatedAt"].DefaultCellStyle.Format = "yyyy-MM-dd HH:mm:ss";
                    dgvLogs.Columns["CreatedAt"].FillWeight = 90;
                }
                if (dgvLogs.Columns["EventType"] != null)
                {
                    dgvLogs.Columns["EventType"].HeaderText = UiText.T("audit.colEvent");
                    dgvLogs.Columns["EventType"].FillWeight = 90;
                }
                if (dgvLogs.Columns["UserEmail"] != null)
                {
                    dgvLogs.Columns["UserEmail"].HeaderText = UiText.T("audit.colUserEmail");
                    dgvLogs.Columns["UserEmail"].FillWeight = 110;
                }
                if (dgvLogs.Columns["UserId"] != null)
                {
                    dgvLogs.Columns["UserId"].HeaderText = UiText.T("audit.colUserId");
                    dgvLogs.Columns["UserId"].FillWeight = 50;
                }
                if (dgvLogs.Columns["Description"] != null)
                {
                    dgvLogs.Columns["Description"].HeaderText = UiText.T("audit.colDescription");
                    dgvLogs.Columns["Description"].FillWeight = 160;
                }
            }
            catch (UnauthorizedAccessException uex)
            {
                MessageHelper.Error(UiText.F("audit.unauthorized", KnownText.Localize(uex.Message)));
                this.Close();
            }
            catch (Exception ex)
            {
                MessageHelper.Error(UiText.F("audit.loadFailed", ex.Message));
            }
        }

        private void cmbFilter_SelectedIndexChanged(object sender, EventArgs e)
        {
            LoadLogs();
        }

        private void btnRefresh_Click(object sender, EventArgs e)
        {
            LoadLogs();
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        // Tasarımcıdaki metinler arayüz dilinde yeniden yazılır (Türkçesi birebir aynı)
        private void ApplyTexts()
        {
            Text = UiText.T("audit.title");
            lblFilter.Text = UiText.T("audit.filter");
            btnRefresh.Text = UiText.T("users.refresh");
            btnClose.Text = UiText.T("users.close");
        }
    }
}
