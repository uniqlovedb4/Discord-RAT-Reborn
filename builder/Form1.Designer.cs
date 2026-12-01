namespace builder
{
    partial class Form1
    {
        /// <summary>Required designer variable.</summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>Clean up any resources being used.</summary>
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
        /// Builds the dark layout. Colours, fonts and paint behaviour come from Theme; this
        /// method only sets geometry and text.
        /// </summary>
        private void InitializeComponent()
        {
            this.headingLabel = new System.Windows.Forms.Label();
            this.subLabel = new System.Windows.Forms.Label();
            this.tokenLabel = new System.Windows.Forms.Label();
            this.tokenBox = new builder.DarkTextBox();
            this.revealButton = new builder.DarkButton();
            this.guildLabel = new System.Windows.Forms.Label();
            this.guildBox = new builder.DarkTextBox();
            this.guildHint = new System.Windows.Forms.Label();
            this.outLabel = new System.Windows.Forms.Label();
            this.outBox = new builder.DarkTextBox();
            this.browseButton = new builder.DarkButton();
            this.statusLabel = new System.Windows.Forms.Label();
            this.buildButton = new builder.DarkButton();
            this.spinner = new builder.Spinner();
            this.SuspendLayout();
            //
            // headingLabel
            //
            this.headingLabel.AutoSize = false;
            this.headingLabel.Font = Theme.Heading;
            this.headingLabel.ForeColor = Theme.TextPrimary;
            this.headingLabel.Location = new System.Drawing.Point(24, 46);
            this.headingLabel.Size = new System.Drawing.Size(600, 26);
            this.headingLabel.Text = "Discord RAT by uniq";
            //
            // subLabel
            //
            this.subLabel.AutoSize = false;
            this.subLabel.Font = Theme.Helper;
            this.subLabel.ForeColor = Theme.TextSecondary;
            this.subLabel.Location = new System.Drawing.Point(24, 74);
            this.subLabel.Size = new System.Drawing.Size(620, 20);
            this.subLabel.Text = "The token and guild id are written into the payload when you build.";
            //
            // tokenLabel
            //
            this.tokenLabel.AutoSize = true;
            this.tokenLabel.Font = Theme.Body;
            this.tokenLabel.ForeColor = Theme.TextPrimary;
            this.tokenLabel.Location = new System.Drawing.Point(24, 112);
            this.tokenLabel.Text = "Bot token";
            //
            // tokenBox
            //
            this.tokenBox.Location = new System.Drawing.Point(24, 134);
            this.tokenBox.Size = new System.Drawing.Size(552, 38);
            this.tokenBox.Masked = true;
            this.tokenBox.MaxLength = 200;
            this.tokenBox.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            //
            // revealButton
            //
            this.revealButton.Location = new System.Drawing.Point(586, 134);
            this.revealButton.Size = new System.Drawing.Size(116, 38);
            this.revealButton.Text = "Show";
            this.revealButton.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            //
            // guildLabel
            //
            this.guildLabel.AutoSize = true;
            this.guildLabel.Font = Theme.Body;
            this.guildLabel.ForeColor = Theme.TextPrimary;
            this.guildLabel.Location = new System.Drawing.Point(24, 182);
            this.guildLabel.Text = "Guild id";
            //
            // guildBox
            //
            this.guildBox.Location = new System.Drawing.Point(24, 204);
            this.guildBox.Size = new System.Drawing.Size(360, 38);
            this.guildBox.MaxLength = 20;
            //
            // guildHint
            //
            this.guildHint.AutoSize = false;
            this.guildHint.Font = Theme.Helper;
            this.guildHint.ForeColor = Theme.TextSecondary;
            this.guildHint.Location = new System.Drawing.Point(394, 213);
            this.guildHint.Size = new System.Drawing.Size(300, 20);
            this.guildHint.Text = "18-20 digits";
            //
            // outLabel
            //
            this.outLabel.AutoSize = true;
            this.outLabel.Font = Theme.Body;
            this.outLabel.ForeColor = Theme.TextPrimary;
            this.outLabel.Location = new System.Drawing.Point(24, 252);
            this.outLabel.Text = "Output folder";
            //
            // outBox
            //
            this.outBox.Location = new System.Drawing.Point(24, 274);
            this.outBox.Size = new System.Drawing.Size(552, 38);
            this.outBox.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            //
            // browseButton
            //
            this.browseButton.Location = new System.Drawing.Point(586, 274);
            this.browseButton.Size = new System.Drawing.Size(116, 38);
            this.browseButton.Text = "Browse";
            this.browseButton.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            //
            // statusLabel
            //
            this.statusLabel.AutoSize = false;
            this.statusLabel.Font = Theme.Helper;
            this.statusLabel.ForeColor = Theme.TextSecondary;
            this.statusLabel.Location = new System.Drawing.Point(24, 404);
            this.statusLabel.Size = new System.Drawing.Size(540, 44);
            this.statusLabel.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left;
            this.statusLabel.Text = "";
            //
            // buildButton
            //
            this.buildButton.Location = new System.Drawing.Point(596, 440);
            this.buildButton.Size = new System.Drawing.Size(130, 42);
            this.buildButton.Text = "Build";
            this.buildButton.Accent = true;
            this.buildButton.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            //
            // spinner
            //
            this.spinner.Location = new System.Drawing.Point(568, 452);
            this.spinner.Size = new System.Drawing.Size(18, 18);
            this.spinner.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            this.spinner.Active = false;
            //
            // Form1
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(750, 500);
            this.MinimumSize = new System.Drawing.Size(640, 420);
            this.Controls.Add(this.spinner);
            this.Controls.Add(this.buildButton);
            this.Controls.Add(this.statusLabel);
            this.Controls.Add(this.browseButton);
            this.Controls.Add(this.outBox);
            this.Controls.Add(this.outLabel);
            this.Controls.Add(this.guildHint);
            this.Controls.Add(this.guildBox);
            this.Controls.Add(this.guildLabel);
            this.Controls.Add(this.revealButton);
            this.Controls.Add(this.tokenBox);
            this.Controls.Add(this.tokenLabel);
            this.Controls.Add(this.subLabel);
            this.Controls.Add(this.headingLabel);
            this.Name = "Form1";
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        #endregion

        private System.Windows.Forms.Label headingLabel;
        private System.Windows.Forms.Label subLabel;
        private System.Windows.Forms.Label tokenLabel;
        private DarkTextBox tokenBox;
        private DarkButton revealButton;
        private System.Windows.Forms.Label guildLabel;
        private DarkTextBox guildBox;
        private System.Windows.Forms.Label guildHint;
        private System.Windows.Forms.Label outLabel;
        private DarkTextBox outBox;
        private DarkButton browseButton;
        private System.Windows.Forms.Label statusLabel;
        private DarkButton buildButton;
        private Spinner spinner;
    }
}
