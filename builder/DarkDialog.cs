using System.Drawing;
using System.Windows.Forms;

namespace builder
{
    /// <summary>
    /// Dark message window. Replaces <see cref="MessageBox"/>, whose system dialog flashes
    /// white over the form and cannot be repainted.
    /// </summary>
    internal static class DarkDialog
    {
        /// <summary>Shows a modal message with one OK button, centred over the owner.</summary>
        internal static void Show(IWin32Window owner, string title, string message)
        {
            using (Form dialog = new Form())
            {
                dialog.Text = title;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.BackColor = Color.FromArgb(18, 18, 22);
                dialog.ForeColor = Color.FromArgb(224, 224, 224);
                dialog.ClientSize = new Size(400, 150);

                Label body = new Label();
                body.AutoSize = false;
                body.Location = new Point(20, 20);
                body.Size = new Size(360, 70);
                body.ForeColor = Color.FromArgb(224, 224, 224);
                body.Text = message;

                Button ok = new Button();
                ok.Text = "OK";
                ok.Location = new Point(305, 110);
                ok.Size = new Size(75, 23);
                ok.BackColor = Color.FromArgb(139, 0, 0);
                ok.ForeColor = Color.FromArgb(224, 224, 224);
                ok.FlatStyle = FlatStyle.Flat;
                ok.FlatAppearance.BorderSize = 1;
                ok.FlatAppearance.BorderColor = Color.FromArgb(43, 43, 54);
                ok.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 0, 0);
                ok.UseVisualStyleBackColor = false;
                ok.DialogResult = DialogResult.OK;

                dialog.Controls.Add(body);
                dialog.Controls.Add(ok);
                dialog.AcceptButton = ok;
                dialog.CancelButton = ok;
                dialog.ShowDialog(owner);
            }
        }
    }
}
