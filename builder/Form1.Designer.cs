
namespace builder
{
    partial class Form1
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Three stacked group boxes — connection, payload, metadata — and one action button.
        /// Standard Windows metrics: Segoe UI 9pt, white background, default group box borders.
        /// </summary>
        private void InitializeComponent()
        {
            this.grpConnection = new System.Windows.Forms.GroupBox();
            this.lblToken = new System.Windows.Forms.Label();
            this.txtToken = new System.Windows.Forms.TextBox();
            this.btnTestToken = new System.Windows.Forms.Button();
            this.chkShowToken = new System.Windows.Forms.CheckBox();
            this.lblGuild = new System.Windows.Forms.Label();
            this.txtGuild = new System.Windows.Forms.TextBox();
            this.grpPayload = new System.Windows.Forms.GroupBox();
            this.lblOutput = new System.Windows.Forms.Label();
            this.txtOutput = new System.Windows.Forms.TextBox();
            this.chkSpoof = new System.Windows.Forms.CheckBox();
            this.btnRandomize = new System.Windows.Forms.Button();
            this.chkBypassVm = new System.Windows.Forms.CheckBox();
            this.chkEncrypt = new System.Windows.Forms.CheckBox();
            this.grpMetadata = new System.Windows.Forms.GroupBox();
            this.lblFileDescription = new System.Windows.Forms.Label();
            this.txtFileDescription = new System.Windows.Forms.TextBox();
            this.lblProductName = new System.Windows.Forms.Label();
            this.txtProductName = new System.Windows.Forms.TextBox();
            this.lblCompanyName = new System.Windows.Forms.Label();
            this.txtCompanyName = new System.Windows.Forms.TextBox();
            this.lblLegalCopyright = new System.Windows.Forms.Label();
            this.txtLegalCopyright = new System.Windows.Forms.TextBox();
            this.lblOriginalFilename = new System.Windows.Forms.Label();
            this.txtOriginalFilename = new System.Windows.Forms.TextBox();
            this.lblFileVersion = new System.Windows.Forms.Label();
            this.txtFileVersion = new System.Windows.Forms.TextBox();
            this.lblProductVersion = new System.Windows.Forms.Label();
            this.txtProductVersion = new System.Windows.Forms.TextBox();
            this.btnBuild = new System.Windows.Forms.Button();
            this.statusStrip = new System.Windows.Forms.StatusStrip();
            this.lblStatus = new System.Windows.Forms.ToolStripStatusLabel();
            this.btnUpdate = new System.Windows.Forms.ToolStripButton();
            this.grpConnection.SuspendLayout();
            this.grpPayload.SuspendLayout();
            this.grpMetadata.SuspendLayout();
            this.SuspendLayout();
            // 
            // grpConnection
            // 
            this.grpConnection.Controls.Add(this.lblToken);
            this.grpConnection.Controls.Add(this.txtToken);
            this.grpConnection.Controls.Add(this.btnTestToken);
            this.grpConnection.Controls.Add(this.chkShowToken);
            this.grpConnection.Controls.Add(this.lblGuild);
            this.grpConnection.Controls.Add(this.txtGuild);
            this.grpConnection.Location = new System.Drawing.Point(12, 10);
            this.grpConnection.Name = "grpConnection";
            this.grpConnection.Size = new System.Drawing.Size(426, 104);
            this.grpConnection.TabIndex = 0;
            this.grpConnection.TabStop = false;
            this.grpConnection.Text = "Connection";
            // 
            // lblToken
            // 
            this.lblToken.AutoSize = true;
            this.lblToken.Location = new System.Drawing.Point(12, 25);
            this.lblToken.Name = "lblToken";
            this.lblToken.Size = new System.Drawing.Size(61, 15);
            this.lblToken.TabIndex = 0;
            this.lblToken.Text = "Bot token";
            // 
            // txtToken
            // 
            this.txtToken.Location = new System.Drawing.Point(100, 22);
            this.txtToken.MaxLength = 200;
            this.txtToken.Name = "txtToken";
            this.txtToken.Size = new System.Drawing.Size(200, 23);
            this.txtToken.TabIndex = 1;
            this.txtToken.UseSystemPasswordChar = true;
            // 
            // btnTestToken
            // 
            this.btnTestToken.Location = new System.Drawing.Point(306, 21);
            this.btnTestToken.Name = "btnTestToken";
            this.btnTestToken.Size = new System.Drawing.Size(100, 25);
            this.btnTestToken.TabIndex = 2;
            this.btnTestToken.Text = "Test Token";
            this.btnTestToken.UseVisualStyleBackColor = true;
            this.btnTestToken.Click += new System.EventHandler(this.btnTestToken_Click);
            // 
            // chkShowToken
            // 
            this.chkShowToken.AutoSize = true;
            this.chkShowToken.Location = new System.Drawing.Point(100, 50);
            this.chkShowToken.Name = "chkShowToken";
            this.chkShowToken.Size = new System.Drawing.Size(87, 19);
            this.chkShowToken.TabIndex = 3;
            this.chkShowToken.Text = "Show token";
            this.chkShowToken.UseVisualStyleBackColor = true;
            this.chkShowToken.CheckedChanged += new System.EventHandler(this.chkShowToken_CheckedChanged);
            // 
            // lblGuild
            // 
            this.lblGuild.AutoSize = true;
            this.lblGuild.Location = new System.Drawing.Point(12, 77);
            this.lblGuild.Name = "lblGuild";
            this.lblGuild.Size = new System.Drawing.Size(53, 15);
            this.lblGuild.TabIndex = 4;
            this.lblGuild.Text = "Guild ID";
            // 
            // txtGuild
            // 
            this.txtGuild.Location = new System.Drawing.Point(100, 74);
            this.txtGuild.MaxLength = 20;
            this.txtGuild.Name = "txtGuild";
            this.txtGuild.Size = new System.Drawing.Size(300, 23);
            this.txtGuild.TabIndex = 5;
            this.txtGuild.KeyPress += new System.Windows.Forms.KeyPressEventHandler(this.txtGuild_KeyPress);
            // 
            // grpPayload
            // 
            this.grpPayload.Controls.Add(this.lblOutput);
            this.grpPayload.Controls.Add(this.txtOutput);
            this.grpPayload.Controls.Add(this.chkSpoof);
            this.grpPayload.Controls.Add(this.btnRandomize);
            this.grpPayload.Controls.Add(this.chkBypassVm);
            this.grpPayload.Controls.Add(this.chkEncrypt);
            this.grpPayload.Location = new System.Drawing.Point(12, 120);
            this.grpPayload.Name = "grpPayload";
            this.grpPayload.Size = new System.Drawing.Size(426, 132);
            this.grpPayload.TabIndex = 1;
            this.grpPayload.TabStop = false;
            this.grpPayload.Text = "Payload";
            // 
            // lblOutput
            // 
            this.lblOutput.AutoSize = true;
            this.lblOutput.Location = new System.Drawing.Point(12, 27);
            this.lblOutput.Name = "lblOutput";
            this.lblOutput.Size = new System.Drawing.Size(80, 15);
            this.lblOutput.TabIndex = 0;
            this.lblOutput.Text = "Output name";
            // 
            // txtOutput
            // 
            this.txtOutput.Location = new System.Drawing.Point(100, 24);
            this.txtOutput.MaxLength = 64;
            this.txtOutput.Name = "txtOutput";
            this.txtOutput.Size = new System.Drawing.Size(180, 23);
            this.txtOutput.TabIndex = 1;
            this.txtOutput.Text = "SystemUpdate.exe";
            // 
            // chkSpoof
            // 
            this.chkSpoof.AutoSize = true;
            this.chkSpoof.Location = new System.Drawing.Point(100, 54);
            this.chkSpoof.Name = "chkSpoof";
            this.chkSpoof.Size = new System.Drawing.Size(137, 19);
            this.chkSpoof.TabIndex = 2;
            this.chkSpoof.Text = "Spoof file metadata";
            this.chkSpoof.UseVisualStyleBackColor = true;
            this.chkSpoof.CheckedChanged += new System.EventHandler(this.chkSpoof_CheckedChanged);
            // 
            // btnRandomize
            // 
            this.btnRandomize.Enabled = false;
            this.btnRandomize.Location = new System.Drawing.Point(243, 52);
            this.btnRandomize.Name = "btnRandomize";
            this.btnRandomize.Size = new System.Drawing.Size(160, 25);
            this.btnRandomize.TabIndex = 3;
            this.btnRandomize.Text = "Randomize Metadata";
            this.btnRandomize.UseVisualStyleBackColor = true;
            this.btnRandomize.Click += new System.EventHandler(this.btnRandomize_Click);
            // 
            // chkBypassVm
            // 
            this.chkBypassVm.AutoSize = true;
            this.chkBypassVm.Location = new System.Drawing.Point(100, 80);
            this.chkBypassVm.Name = "chkBypassVm";
            this.chkBypassVm.Size = new System.Drawing.Size(219, 19);
            this.chkBypassVm.TabIndex = 4;
            this.chkBypassVm.Text = "Bypass VM check (RAT_ALLOW_VM)";
            this.chkBypassVm.UseVisualStyleBackColor = true;
            // 
            // chkEncrypt
            // 
            this.chkEncrypt.AutoSize = true;
            this.chkEncrypt.Location = new System.Drawing.Point(100, 106);
            this.chkEncrypt.Name = "chkEncrypt";
            this.chkEncrypt.Size = new System.Drawing.Size(219, 19);
            this.chkEncrypt.TabIndex = 5;
            this.chkEncrypt.Text = "Encrypt payload (anti-analysis)";
            this.chkEncrypt.UseVisualStyleBackColor = true;
            // 
            // grpMetadata
            // 
            this.grpMetadata.Controls.Add(this.lblFileDescription);
            this.grpMetadata.Controls.Add(this.txtFileDescription);
            this.grpMetadata.Controls.Add(this.lblProductName);
            this.grpMetadata.Controls.Add(this.txtProductName);
            this.grpMetadata.Controls.Add(this.lblCompanyName);
            this.grpMetadata.Controls.Add(this.txtCompanyName);
            this.grpMetadata.Controls.Add(this.lblLegalCopyright);
            this.grpMetadata.Controls.Add(this.txtLegalCopyright);
            this.grpMetadata.Controls.Add(this.lblOriginalFilename);
            this.grpMetadata.Controls.Add(this.txtOriginalFilename);
            this.grpMetadata.Controls.Add(this.lblFileVersion);
            this.grpMetadata.Controls.Add(this.txtFileVersion);
            this.grpMetadata.Controls.Add(this.lblProductVersion);
            this.grpMetadata.Controls.Add(this.txtProductVersion);
            this.grpMetadata.Enabled = false;
            this.grpMetadata.Location = new System.Drawing.Point(12, 258);
            this.grpMetadata.Name = "grpMetadata";
            this.grpMetadata.Size = new System.Drawing.Size(426, 200);
            this.grpMetadata.TabIndex = 2;
            this.grpMetadata.TabStop = false;
            this.grpMetadata.Text = "Version resource";
            // 
            // lblFileDescription
            // 
            this.lblFileDescription.AutoSize = true;
            this.lblFileDescription.Location = new System.Drawing.Point(12, 25);
            this.lblFileDescription.Name = "lblFileDescription";
            this.lblFileDescription.Size = new System.Drawing.Size(88, 15);
            this.lblFileDescription.TabIndex = 0;
            this.lblFileDescription.Text = "File description";
            // 
            // txtFileDescription
            // 
            this.txtFileDescription.Location = new System.Drawing.Point(110, 22);
            this.txtFileDescription.MaxLength = 200;
            this.txtFileDescription.Name = "txtFileDescription";
            this.txtFileDescription.Size = new System.Drawing.Size(292, 23);
            this.txtFileDescription.TabIndex = 1;
            // 
            // lblProductName
            // 
            this.lblProductName.AutoSize = true;
            this.lblProductName.Location = new System.Drawing.Point(12, 49);
            this.lblProductName.Name = "lblProductName";
            this.lblProductName.Size = new System.Drawing.Size(81, 15);
            this.lblProductName.TabIndex = 2;
            this.lblProductName.Text = "Product name";
            // 
            // txtProductName
            // 
            this.txtProductName.Location = new System.Drawing.Point(110, 46);
            this.txtProductName.MaxLength = 200;
            this.txtProductName.Name = "txtProductName";
            this.txtProductName.Size = new System.Drawing.Size(292, 23);
            this.txtProductName.TabIndex = 3;
            // 
            // lblCompanyName
            // 
            this.lblCompanyName.AutoSize = true;
            this.lblCompanyName.Location = new System.Drawing.Point(12, 73);
            this.lblCompanyName.Name = "lblCompanyName";
            this.lblCompanyName.Size = new System.Drawing.Size(91, 15);
            this.lblCompanyName.TabIndex = 4;
            this.lblCompanyName.Text = "Company name";
            // 
            // txtCompanyName
            // 
            this.txtCompanyName.Location = new System.Drawing.Point(110, 70);
            this.txtCompanyName.MaxLength = 200;
            this.txtCompanyName.Name = "txtCompanyName";
            this.txtCompanyName.Size = new System.Drawing.Size(292, 23);
            this.txtCompanyName.TabIndex = 5;
            // 
            // lblLegalCopyright
            // 
            this.lblLegalCopyright.AutoSize = true;
            this.lblLegalCopyright.Location = new System.Drawing.Point(12, 97);
            this.lblLegalCopyright.Name = "lblLegalCopyright";
            this.lblLegalCopyright.Size = new System.Drawing.Size(86, 15);
            this.lblLegalCopyright.TabIndex = 6;
            this.lblLegalCopyright.Text = "Legal copyright";
            // 
            // txtLegalCopyright
            // 
            this.txtLegalCopyright.Location = new System.Drawing.Point(110, 94);
            this.txtLegalCopyright.MaxLength = 200;
            this.txtLegalCopyright.Name = "txtLegalCopyright";
            this.txtLegalCopyright.Size = new System.Drawing.Size(292, 23);
            this.txtLegalCopyright.TabIndex = 7;
            // 
            // lblOriginalFilename
            // 
            this.lblOriginalFilename.AutoSize = true;
            this.lblOriginalFilename.Location = new System.Drawing.Point(12, 121);
            this.lblOriginalFilename.Name = "lblOriginalFilename";
            this.lblOriginalFilename.Size = new System.Drawing.Size(92, 15);
            this.lblOriginalFilename.TabIndex = 8;
            this.lblOriginalFilename.Text = "Original filename";
            // 
            // txtOriginalFilename
            // 
            this.txtOriginalFilename.Location = new System.Drawing.Point(110, 118);
            this.txtOriginalFilename.MaxLength = 200;
            this.txtOriginalFilename.Name = "txtOriginalFilename";
            this.txtOriginalFilename.Size = new System.Drawing.Size(292, 23);
            this.txtOriginalFilename.TabIndex = 9;
            // 
            // lblFileVersion
            // 
            this.lblFileVersion.AutoSize = true;
            this.lblFileVersion.Location = new System.Drawing.Point(12, 145);
            this.lblFileVersion.Name = "lblFileVersion";
            this.lblFileVersion.Size = new System.Drawing.Size(68, 15);
            this.lblFileVersion.TabIndex = 10;
            this.lblFileVersion.Text = "File version";
            // 
            // txtFileVersion
            // 
            this.txtFileVersion.Location = new System.Drawing.Point(110, 142);
            this.txtFileVersion.MaxLength = 32;
            this.txtFileVersion.Name = "txtFileVersion";
            this.txtFileVersion.Size = new System.Drawing.Size(292, 23);
            this.txtFileVersion.TabIndex = 11;
            // 
            // lblProductVersion
            // 
            this.lblProductVersion.AutoSize = true;
            this.lblProductVersion.Location = new System.Drawing.Point(12, 169);
            this.lblProductVersion.Name = "lblProductVersion";
            this.lblProductVersion.Size = new System.Drawing.Size(88, 15);
            this.lblProductVersion.TabIndex = 12;
            this.lblProductVersion.Text = "Product version";
            // 
            // txtProductVersion
            // 
            this.txtProductVersion.Location = new System.Drawing.Point(110, 166);
            this.txtProductVersion.MaxLength = 32;
            this.txtProductVersion.Name = "txtProductVersion";
            this.txtProductVersion.Size = new System.Drawing.Size(292, 23);
            this.txtProductVersion.TabIndex = 13;
            // 
            // btnBuild
            // 
            this.btnBuild.Location = new System.Drawing.Point(12, 466);
            this.btnBuild.Name = "btnBuild";
            this.btnBuild.Size = new System.Drawing.Size(426, 32);
            this.btnBuild.TabIndex = 3;
            this.btnBuild.Text = "Build Payload";
            this.btnBuild.UseVisualStyleBackColor = true;
            this.btnBuild.Click += new System.EventHandler(this.btnBuild_Click);
            // 
            // statusStrip
            // 
            this.statusStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.lblStatus,
            this.btnUpdate});
            this.statusStrip.Location = new System.Drawing.Point(0, 502);
            this.statusStrip.Name = "statusStrip";
            this.statusStrip.SizingGrip = false;
            this.statusStrip.Size = new System.Drawing.Size(450, 22);
            this.statusStrip.TabIndex = 4;
            // 
            // lblStatus
            // 
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Spring = true;
            this.lblStatus.Text = "Ready";
            this.lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // btnUpdate
            // 
            this.btnUpdate.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            this.btnUpdate.Name = "btnUpdate";
            this.btnUpdate.Visible = false;
            this.btnUpdate.Click += new System.EventHandler(this.btnUpdate_Click);
            // 
            // Form1
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.BackColor = System.Drawing.Color.White;
            this.ClientSize = new System.Drawing.Size(450, 524);
            this.Controls.Add(this.statusStrip);
            this.Controls.Add(this.btnBuild);
            this.Controls.Add(this.grpMetadata);
            this.Controls.Add(this.grpPayload);
            this.Controls.Add(this.grpConnection);
            this.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.Name = "Form1";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "Discord RAT Reborn - builder";
            this.grpConnection.ResumeLayout(false);
            this.grpConnection.PerformLayout();
            this.grpPayload.ResumeLayout(false);
            this.grpPayload.PerformLayout();
            this.grpMetadata.ResumeLayout(false);
            this.grpMetadata.PerformLayout();
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.GroupBox grpConnection;
        private System.Windows.Forms.Label lblToken;
        private System.Windows.Forms.TextBox txtToken;
        private System.Windows.Forms.Button btnTestToken;
        private System.Windows.Forms.CheckBox chkShowToken;
        private System.Windows.Forms.Label lblGuild;
        private System.Windows.Forms.TextBox txtGuild;
        private System.Windows.Forms.GroupBox grpPayload;
        private System.Windows.Forms.Label lblOutput;
        private System.Windows.Forms.TextBox txtOutput;
        private System.Windows.Forms.CheckBox chkSpoof;
        private System.Windows.Forms.Button btnRandomize;
        private System.Windows.Forms.CheckBox chkBypassVm;
        private System.Windows.Forms.CheckBox chkEncrypt;
        private System.Windows.Forms.GroupBox grpMetadata;
        private System.Windows.Forms.Label lblFileDescription;
        private System.Windows.Forms.TextBox txtFileDescription;
        private System.Windows.Forms.Label lblProductName;
        private System.Windows.Forms.TextBox txtProductName;
        private System.Windows.Forms.Label lblCompanyName;
        private System.Windows.Forms.TextBox txtCompanyName;
        private System.Windows.Forms.Label lblLegalCopyright;
        private System.Windows.Forms.TextBox txtLegalCopyright;
        private System.Windows.Forms.Label lblOriginalFilename;
        private System.Windows.Forms.TextBox txtOriginalFilename;
        private System.Windows.Forms.Label lblFileVersion;
        private System.Windows.Forms.TextBox txtFileVersion;
        private System.Windows.Forms.Label lblProductVersion;
        private System.Windows.Forms.TextBox txtProductVersion;
        private System.Windows.Forms.Button btnBuild;
        private System.Windows.Forms.StatusStrip statusStrip;
        private System.Windows.Forms.ToolStripStatusLabel lblStatus;
        private System.Windows.Forms.ToolStripButton btnUpdate;
    }
}
