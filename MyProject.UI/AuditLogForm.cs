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
            _auditService = new AuditService();
            cmbFilter.SelectedIndex = 0; // "Tümü"
            LoadLogs();
            UiTheme.ApplyColorsOnly(this);
        }

        /// <summary>Test/önizleme: verilen kayıtları gösterir, veritabanına gitmez (ThemeUiSandbox iki temada ekran görüntüsü alır).</summary>
        internal AuditLogForm(List<Entities.AuditLog> logs)
        {
            InitializeComponent();
            _fixedLogs = logs;
            cmbFilter.SelectedIndex = 0; // "Tümü"
            LoadLogs();
            UiTheme.ApplyColorsOnly(this);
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
                    dgvLogs.Columns["CreatedAt"].HeaderText = "Tarih / Saat";
                    dgvLogs.Columns["CreatedAt"].DefaultCellStyle.Format = "yyyy-MM-dd HH:mm:ss";
                    dgvLogs.Columns["CreatedAt"].FillWeight = 90;
                }
                if (dgvLogs.Columns["EventType"] != null)
                {
                    dgvLogs.Columns["EventType"].HeaderText = "Olay Türü";
                    dgvLogs.Columns["EventType"].FillWeight = 90;
                }
                if (dgvLogs.Columns["UserEmail"] != null)
                {
                    dgvLogs.Columns["UserEmail"].HeaderText = "Kullanıcı E-Posta";
                    dgvLogs.Columns["UserEmail"].FillWeight = 110;
                }
                if (dgvLogs.Columns["UserId"] != null)
                {
                    dgvLogs.Columns["UserId"].HeaderText = "Kullanıcı ID";
                    dgvLogs.Columns["UserId"].FillWeight = 50;
                }
                if (dgvLogs.Columns["Description"] != null)
                {
                    dgvLogs.Columns["Description"].HeaderText = "Açıklama";
                    dgvLogs.Columns["Description"].FillWeight = 160;
                }
            }
            catch (UnauthorizedAccessException uex)
            {
                MessageHelper.Error("Yetkisiz Erişim: " + uex.Message);
                this.Close();
            }
            catch (Exception ex)
            {
                MessageHelper.Error("Loglar yüklenirken hata oluştu: " + ex.Message);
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
    }
}
