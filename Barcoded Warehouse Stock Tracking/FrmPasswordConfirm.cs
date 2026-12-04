using System;
using System.Drawing;
using System.Windows.Forms;
using Guna.UI2.WinForms;

namespace Barcoded_Warehouse_Stock_Tracking
{
    public class FrmPasswordConfirm : Form
    {
        private Guna2TextBox _txtPassword;
        private Guna2Button _btnConfirm;
        private Guna2Button _btnCancel;
        private Label _lblError;

        public FrmPasswordConfirm()
        {
            InitializeUI();
        }

        private void InitializeUI()
        {
            this.Text = "Güvenlik Doğrulaması — Şifre Onayı";
            this.ClientSize = new Size(460, 275);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.AutoScaleMode = AutoScaleMode.None;
            this.Font = new Font("Segoe UI", 9.5f);
            this.BackColor = UiTheme.MainBackground;

            var pnlCard = new Guna2Panel
            {
                Location = new Point(15, 15),
                Size = new Size(430, 245),
                BorderRadius = 14,
                FillColor = UiTheme.Surface
            };
            this.Controls.Add(pnlCard);

            var lblTitle = new Label
            {
                Text = "⚠️  Yönetici Giriş Şifrenizi Doğrulayın",
                ForeColor = UiTheme.Danger,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                Location = new Point(20, 16),
                AutoSize = true
            };
            pnlCard.Controls.Add(lblTitle);

            string userHint = string.IsNullOrEmpty(Session.Username) ? "yönetici" : $"'{Session.Username}'";
            var lblDesc = new Label
            {
                Text = $"Tüm içerik ve ayarlar sıfırlanacaktır. Bu kritik işlemi onaylamak için lütfen {userHint} giriş şifrenizi girin:",
                ForeColor = UiTheme.TextMuted,
                Font = new Font("Segoe UI", 9f),
                Location = new Point(20, 48),
                Size = new Size(390, 36)
            };
            pnlCard.Controls.Add(lblDesc);

            _txtPassword = new Guna2TextBox
            {
                PlaceholderText = "Giriş Şifreniz",
                UseSystemPasswordChar = true,
                PasswordChar = '●',
                Location = new Point(20, 92),
                Size = new Size(390, 40),
                BorderRadius = 8,
                FillColor = UiTheme.SurfaceMuted,
                BorderColor = UiTheme.InputBorder,
                ForeColor = UiTheme.TextPrimary,
                Font = new Font("Segoe UI", 10f),
                TextOffset = new Point(6, 0)
            };
            pnlCard.Controls.Add(_txtPassword);

            _lblError = new Label
            {
                Text = "",
                ForeColor = UiTheme.Danger,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(20, 138),
                Size = new Size(390, 20),
                AutoSize = false
            };
            pnlCard.Controls.Add(_lblError);

            _btnCancel = new Guna2Button
            {
                Text = "İptal",
                Location = new Point(20, 172),
                Size = new Size(180, 42),
                BorderRadius = 8,
                FillColor = Color.FromArgb(226, 232, 240),
                ForeColor = UiTheme.TextPrimary,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Animated = true
            };
            _btnCancel.HoverState.FillColor = Color.FromArgb(203, 213, 225);
            _btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            pnlCard.Controls.Add(_btnCancel);

            _btnConfirm = new Guna2Button
            {
                Text = "🗑️  Onayla ve Sıfırla",
                Location = new Point(210, 172),
                Size = new Size(200, 42),
                BorderRadius = 8,
                FillColor = UiTheme.Danger,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Animated = true
            };
            _btnConfirm.HoverState.FillColor = Color.FromArgb(180, 30, 45);
            _btnConfirm.Click += BtnConfirm_Click;
            pnlCard.Controls.Add(_btnConfirm);

            this.AcceptButton = _btnConfirm;
            this.CancelButton = _btnCancel;

            this.Shown += (s, e) => { _txtPassword.Focus(); };
        }

        private void BtnConfirm_Click(object sender, EventArgs e)
        {
            string pass = _txtPassword.Text;
            if (string.IsNullOrWhiteSpace(pass))
            {
                _lblError.Text = "Lütfen şifrenizi girin.";
                _txtPassword.Focus();
                return;
            }

            bool ok = Database.VerifyCurrentPassword(Session.UserId, Session.Username, pass);
            if (!ok)
            {
                _lblError.Text = "Hatalı şifre! Lütfen giriş şifrenizi doğru girin.";
                _txtPassword.Clear();
                _txtPassword.Focus();
                return;
            }

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }
}
