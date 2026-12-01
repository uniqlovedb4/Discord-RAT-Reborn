using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace builder
{
    /// <summary>
    /// The single palette and control set every window in this application draws with.
    /// No system chrome leaks through: forms, buttons, inputs, dialogs and scrollbars all
    /// paint from these colours.
    /// </summary>
    internal static class Theme
    {
        internal static readonly Color WindowBg = Color.FromArgb(0x12, 0x12, 0x16);
        internal static readonly Color ControlBg = Color.FromArgb(0x18, 0x18, 0x1f);
        internal static readonly Color ControlHover = Color.FromArgb(0x1e, 0x1e, 0x28);
        internal static readonly Color Border = Color.FromArgb(0x2b, 0x2b, 0x36);
        internal static readonly Color BorderFocus = Color.FromArgb(0x3d, 0x3d, 0x4d);
        internal static readonly Color TextPrimary = Color.FromArgb(0xe0, 0xe0, 0xe0);
        internal static readonly Color TextSecondary = Color.FromArgb(0xa0, 0xa0, 0xb0);
        internal static readonly Color Accent = Color.FromArgb(0x8b, 0x00, 0x00);
        internal static readonly Color AccentHover = Color.FromArgb(0xff, 0x00, 0x00);
        internal static readonly Color Success = Color.FromArgb(0x3f, 0xb9, 0x50);
        internal static readonly Color Error = Color.FromArgb(0xf8, 0x51, 0x49);

        internal static readonly Font Body;
        internal static readonly Font Heading;
        internal static readonly Font Helper;
        internal static readonly Font TitleText;

        static Theme()
        {
            string family = PickFamily();
            Body = new Font(family, 11f, FontStyle.Regular);
            Heading = new Font(family, 13f, FontStyle.Bold);
            Helper = new Font(family, 10f, FontStyle.Regular);
            TitleText = new Font(family, 10f, FontStyle.Regular);
        }

        /// <summary>
        /// Segoe UI Variable when the shell ships it, Segoe UI otherwise. Win10 has no
        /// Variable family, so the fallback is not optional. Probing with a throwaway Font is
        /// far cheaper than walking InstalledFontCollection at startup.
        /// </summary>
        private static string PickFamily()
        {
            string[] wanted = { "Segoe UI Variable Text", "Segoe UI Variable", "Segoe UI" };
            foreach (string name in wanted)
            {
                using (Font probe = new Font(name, 9f))
                {
                    if (string.Equals(probe.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return name;
                    }
                }
            }
            return "Segoe UI";
        }

    }

    /// <summary>Borderless form with a 32px dark title bar, resize grips and a 1px border.</summary>
    internal class DarkForm : Form
    {
        private const int TitleHeight = 32;
        private const int GripSize = 6;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private readonly Panel titleBar = new Panel();
        private readonly Label titleLabel = new Label();
        private readonly TitleButton minimizeButton = new TitleButton(TitleButtonKind.Minimize);
        private readonly TitleButton closeButton = new TitleButton(TitleButtonKind.Close);

        internal DarkForm()
        {
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.None;
            // WinForms forms are opaque; AllowsTransparency has no equivalent and is not wanted.
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.WindowBg;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Body;
            DoubleBuffered = true;
            Padding = new Padding(1);
            Resizable = true;

            titleLabel.AutoSize = false;
            titleLabel.BackColor = Theme.WindowBg;
            titleLabel.ForeColor = Theme.TextSecondary;
            titleLabel.Font = Theme.TitleText;
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            titleLabel.Location = new Point(12, 0);
            titleLabel.Size = new Size(200, TitleHeight);

            closeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            minimizeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            titleBar.BackColor = Theme.WindowBg;
            titleBar.Dock = DockStyle.Top;
            titleBar.Height = TitleHeight;
            titleBar.Controls.Add(titleLabel);
            titleBar.Controls.Add(minimizeButton);
            titleBar.Controls.Add(closeButton);
            titleBar.MouseDown += DragWindow;

            minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            closeButton.Click += delegate { Close(); };

            Controls.Add(titleBar);
        }

        /// <summary>Title shown in the custom bar. Mirrors <see cref="Form.Text"/>.</summary>
        internal void SetTitleText(string text)
        {
            Text = text;
            titleLabel.Text = text;
        }

        /// <summary>Hide the minimize glyph on dialogs that must not leave a taskbar entry.</summary>
        internal bool ShowMinimize
        {
            get { return minimizeButton.Visible; }
            set { minimizeButton.Visible = value; }
        }

        /// <summary>Enables the eight-way resize grip. Dialogs turn this off.</summary>
        internal bool Resizable { get; set; }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            closeButton.Size = new Size(38, TitleHeight);
            closeButton.Location = new Point(titleBar.Width - closeButton.Width, 0);
            minimizeButton.Size = new Size(38, TitleHeight);
            minimizeButton.Location = new Point(closeButton.Left - minimizeButton.Width, 0);
            titleLabel.Width = Math.Max(40, minimizeButton.Left - titleLabel.Left - 8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(Theme.Border))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && Resizable && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                int screenX = unchecked((short)(long)m.LParam);
                int screenY = unchecked((short)((long)m.LParam >> 16));
                Point p = PointToClient(new Point(screenX, screenY));
                int x = p.X;
                int y = p.Y;
                bool left = x <= GripSize;
                bool right = x >= ClientSize.Width - GripSize;
                bool top = y <= GripSize;
                bool bottom = y >= ClientSize.Height - GripSize;
                if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                else if (left) m.Result = (IntPtr)HTLEFT;
                else if (right) m.Result = (IntPtr)HTRIGHT;
                else if (top) m.Result = (IntPtr)HTTOP;
                else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                return;
            }
            base.WndProc(ref m);
        }
    }

    internal enum TitleButtonKind
    {
        Minimize,
        Close
    }

    /// <summary>Minimize and close glyphs drawn with GDI so no icon font is required.</summary>
    internal class TitleButton : Control
    {
        private readonly TitleButtonKind kind;
        private bool hover;

        internal TitleButton(TitleButtonKind kind)
        {
            this.kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.WindowBg;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush background = new SolidBrush(hover ? (kind == TitleButtonKind.Close ? Theme.Accent : Theme.ControlHover) : Theme.WindowBg))
            {
                g.FillRectangle(background, ClientRectangle);
            }
            Color glyph = hover && kind == TitleButtonKind.Close ? Color.White : Theme.TextSecondary;
            using (Pen pen = new Pen(glyph, 1.6f))
            {
                int cx = Width / 2;
                int cy = Height / 2;
                if (kind == TitleButtonKind.Minimize)
                {
                    g.DrawLine(pen, cx - 5, cy, cx + 5, cy);
                }
                else
                {
                    g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                    g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
                }
            }
        }
    }

    /// <summary>Flat button. Accent mode is the primary action colour and lightens on hover.</summary>
    internal class DarkButton : Button
    {
        private bool hover;
        private bool pressed;

        internal DarkButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Theme.ControlBg;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Body;
            Height = 36;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
        }

        internal bool Accent { get; set; }

        /// <summary>Palette role for the current visual state.</summary>
        private Color BackForState()
        {
            if (!Enabled)
            {
                return Theme.ControlBg;
            }
            if (Accent)
            {
                return hover ? Theme.AccentHover : Theme.Accent;
            }
            return hover || pressed ? Theme.ControlHover : Theme.ControlBg;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.Clear(BackForState());
            if (!Accent)
            {
                using (Pen pen = new Pen(hover ? Theme.BorderFocus : Theme.Border))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(0, 0, Width, Height),
                Enabled ? Theme.TextPrimary : Theme.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Bordered text input. Masked mode hides the value, <see cref="Invalid"/> paints the
    /// error underline the guild id field uses for live validation.
    /// </summary>
    internal class DarkTextBox : Control
    {
        private readonly TextBox box = new TextBox();
        private bool focused;
        private bool invalid;

        internal DarkTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.ControlBg;
            Height = 38;

            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.ControlBg;
            box.ForeColor = Theme.TextPrimary;
            box.Font = Theme.Body;
            box.TabStop = true;
            box.TextChanged += delegate { OnValueChanged(EventArgs.Empty); };
            box.GotFocus += delegate { focused = true; Invalidate(); };
            box.LostFocus += delegate { focused = false; Invalidate(); };
            box.KeyDown += delegate(object sender, KeyEventArgs e) { OnKeyDown(e); };
            Controls.Add(box);
        }

        internal event EventHandler ValueChanged;

        /// <summary>Current text, without the mask.</summary>
        internal string Value
        {
            get { return box.Text; }
            set { box.Text = value; }
        }

        /// <summary>Hides the value behind the system password character while true.</summary>
        internal bool Masked
        {
            get { return box.UseSystemPasswordChar; }
            set { box.UseSystemPasswordChar = value; }
        }

        /// <summary>Draws the error underline and red border while true.</summary>
        internal bool Invalid
        {
            get { return invalid; }
            set
            {
                if (invalid == value)
                {
                    return;
                }
                invalid = value;
                Invalidate();
            }
        }

        internal int MaxLength
        {
            get { return box.MaxLength; }
            set { box.MaxLength = value; }
        }

        /// <summary>Blocks editing without greying the control, which would break the palette.</summary>
        internal bool ReadOnly
        {
            get { return box.ReadOnly; }
            set { box.ReadOnly = value; }
        }

        internal void SelectAllText()
        {
            box.SelectAll();
        }

        private void OnValueChanged(EventArgs e)
        {
            EventHandler handler = ValueChanged;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            box.Location = new Point(12, (Height - box.Height) / 2);
            box.Width = Math.Max(10, Width - 24);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Color border = invalid ? Theme.Error : (focused ? Theme.BorderFocus : Theme.Border);
            using (SolidBrush fill = new SolidBrush(Theme.ControlBg))
            {
                g.FillRectangle(fill, 1, 1, Width - 2, Height - 2);
            }
            using (Pen pen = new Pen(border))
            {
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
            if (invalid)
            {
                using (Pen pen = new Pen(Theme.Error, 2f))
                {
                    g.DrawLine(pen, 1, Height - 2, Width - 2, Height - 2);
                }
            }
        }
    }

    /// <summary>Rotating accent arc shown on the build button while a build runs.</summary>
    internal class Spinner : Control
    {
        private readonly Timer timer = new Timer();
        private float angle;

        internal Spinner()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.WindowBg;
            Size = new Size(18, 18);
            timer.Interval = 55;
            timer.Tick += delegate
            {
                angle = (angle + 30f) % 360f;
                Invalidate();
            };
        }

        /// <summary>Starts or stops the rotation. Never allocates on the tick beyond the paint.</summary>
        internal bool Active
        {
            get { return timer.Enabled; }
            set
            {
                if (value)
                {
                    timer.Start();
                }
                else
                {
                    timer.Stop();
                }
                Visible = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!timer.Enabled)
            {
                return;
            }
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle bounds = new Rectangle(2, 2, Width - 4, Height - 4);
            using (Pen track = new Pen(Theme.Border, 2f))
            {
                g.DrawEllipse(track, bounds);
            }
            using (Pen arc = new Pen(Theme.AccentHover, 2f))
            {
                arc.StartCap = LineCap.Round;
                arc.EndCap = LineCap.Round;
                g.DrawArc(arc, bounds, angle, 100f);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal enum DialogKind
    {
        Info,
        Success,
        Error
    }

    /// <summary>Replaces MessageBox. The system dialog flashes white and cannot be themed.</summary>
    internal static class DarkDialog
    {
        internal static void Show(IWin32Window owner, string title, string message, DialogKind kind)
        {
            using (DarkForm dialog = new DarkForm())
            {
                Size textSize = TextRenderer.MeasureText(message, Theme.Body, new Size(400, 1000), TextFormatFlags.WordBreak);
                int bodyHeight = Math.Max(48, Math.Min(320, textSize.Height + 8));
                int dialogHeight = bodyHeight + 132;

                dialog.SetTitleText(title);
                dialog.ShowMinimize = false;
                dialog.Resizable = false;
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Width = 460;
                dialog.Height = dialogHeight;

                Color tint = kind == DialogKind.Success ? Theme.Success : (kind == DialogKind.Error ? Theme.Error : Theme.TextSecondary);

                Panel bar = new Panel();
                bar.BackColor = tint;
                bar.Location = new Point(1, 33);
                bar.Size = new Size(4, dialogHeight - 34);
                dialog.Controls.Add(bar);

                Label body = new Label();
                body.AutoSize = false;
                body.Location = new Point(22, 48);
                body.Size = new Size(410, bodyHeight);
                body.Font = Theme.Body;
                body.ForeColor = Theme.TextPrimary;
                body.Text = message;
                dialog.Controls.Add(body);

                DarkButton ok = new DarkButton();
                ok.Text = "OK";
                ok.Accent = true;
                ok.Width = 110;
                ok.Location = new Point(322, dialogHeight - 62);
                ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                ok.Click += delegate { dialog.Close(); };
                dialog.Controls.Add(ok);

                dialog.ShowDialog(owner);
            }
        }
    }

    /// <summary>Dark folder picker. The Win32 shell dialog is light and cannot be repainted.</summary>
    internal static class DarkFolderBrowser
    {
        internal static string Browse(IWin32Window owner, string initial)
        {
            using (DarkForm form = new DarkForm())
            {
                form.SetTitleText("Select output folder");
                form.ShowMinimize = false;
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.CenterParent;
                form.Width = 580;
                form.Height = 440;
                form.MinimumSize = new Size(440, 320);

                DarkTextBox path = new DarkTextBox();
                path.Location = new Point(18, 48);
                path.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                path.Width = form.ClientSize.Width - 36;
                form.Controls.Add(path);

                DarkListBox list = new DarkListBox();
                list.Location = new Point(18, 96);
                list.Size = new Size(form.ClientSize.Width - 36, form.ClientSize.Height - 160);
                list.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
                form.Controls.Add(list);

                DarkButton up = new DarkButton();
                up.Text = "Up";
                up.Width = 90;
                up.Location = new Point(18, form.ClientSize.Height - 52);
                up.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                form.Controls.Add(up);

                DarkButton cancel = new DarkButton();
                cancel.Text = "Cancel";
                cancel.Width = 90;
                cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                cancel.Location = new Point(form.ClientSize.Width - 108, form.ClientSize.Height - 52);
                cancel.Click += delegate { form.DialogResult = DialogResult.Cancel; form.Close(); };
                form.Controls.Add(cancel);

                DarkButton select = new DarkButton();
                select.Text = "Select folder";
                select.Accent = true;
                select.Width = 120;
                select.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                select.Location = new Point(cancel.Left - 132, form.ClientSize.Height - 52);
                select.Click += delegate { form.DialogResult = DialogResult.OK; form.Close(); };
                form.Controls.Add(select);

                form.AcceptButton = null;
                form.CancelButton = null;

                string result = null;
                form.Load += delegate
                {
                    string start = Directory.Exists(initial) ? initial : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    path.Value = start;
                    Load(list, path.Value);
                };

                Action<string> load = delegate(string target)
                {
                    if (!Directory.Exists(target))
                    {
                        return;
                    }
                    path.Value = target;
                    Load(list, target);
                };

                up.Click += delegate
                {
                    DirectoryInfo parent = new DirectoryInfo(path.Value).Parent;
                    if (parent != null)
                    {
                        load(parent.FullName);
                    }
                };

                list.ItemActivated += delegate
                {
                    if (list.SelectedPath != null)
                    {
                        load(list.SelectedPath);
                    }
                };

                select.Click += delegate
                {
                    result = list.SelectedPath ?? (Directory.Exists(path.Value) ? path.Value : null);
                };

                return form.ShowDialog(owner) == DialogResult.OK ? result : null;
            }
        }

        private static void Load(DarkListBox list, string target)
        {
            list.Clear();
            DirectoryInfo info = new DirectoryInfo(target);
            try
            {
                foreach (DirectoryInfo child in info.GetDirectories())
                {
                    if ((child.Attributes & FileAttributes.System) == FileAttributes.System)
                    {
                        continue;
                    }
                    list.Add(child.Name);
                }
            }
            catch (UnauthorizedAccessException)
            {
                list.Add("(access denied)");
            }
            catch (IOException)
            {
                list.Add("(unreadable)");
            }
            list.SetRoot(target);
        }
    }

    /// <summary>Vertical scrollbar matching the palette. Native bars keep the system look.</summary>
    internal class DarkScrollBar : Control
    {
        private int minimum;
        private int maximum = 100;
        private int value;
        private int largeChange = 10;
        private bool dragging;
        private int dragOffset;

        internal DarkScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Width = 8;
            BackColor = Theme.ControlBg;
            Cursor = Cursors.Default;
        }

        internal int Minimum
        {
            get { return minimum; }
            set { minimum = value; Invalidate(); }
        }

        internal int Maximum
        {
            get { return maximum; }
            set { maximum = Math.Max(minimum + 1, value); Invalidate(); }
        }

        internal int LargeChange
        {
            get { return largeChange; }
            set { largeChange = Math.Max(1, value); Invalidate(); }
        }

        /// <summary>Current thumb position. Fires <see cref="ValueChanged"/> when moved by the user.</summary>
        internal int Value
        {
            get { return value; }
            set
            {
                int clamped = Math.Max(minimum, Math.Min(maximum, value));
                if (clamped == this.value)
                {
                    return;
                }
                this.value = clamped;
                Invalidate();
                EventHandler handler = ValueChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        internal event EventHandler ValueChanged;

        /// <summary>Thumb rectangle for the current range. Kept a minimum of 24px so it stays grabbable.</summary>
        private Rectangle Thumb()
        {
            int track = Height - 2;
            int span = maximum - minimum;
            int size = Math.Max(24, (int)(track * (largeChange / (double)span)));
            size = Math.Min(size, track);
            int travel = track - size;
            int offset = span - largeChange <= 0 ? 0 : (int)((value - minimum) / (double)(span - largeChange) * travel);
            return new Rectangle(1, 1 + offset, Width - 2, size);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Rectangle thumb = Thumb();
            if (thumb.Contains(e.Location))
            {
                dragging = true;
                dragOffset = e.Y - thumb.Top;
            }
            else
            {
                Value = value + (e.Y < thumb.Top ? -largeChange : largeChange);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                int track = Height - 2;
                int size = Thumb().Height;
                int travel = Math.Max(1, track - size);
                double ratio = (e.Y - dragOffset - 1) / (double)travel;
                Value = minimum + (int)(ratio * (maximum - largeChange - minimum));
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.WindowBg);
            using (SolidBrush track = new SolidBrush(Theme.ControlBg))
            {
                g.FillRectangle(track, 2, 0, Width - 4, Height);
            }
            using (SolidBrush brush = new SolidBrush(dragging ? Theme.BorderFocus : Theme.Border))
            {
                Rectangle thumb = Thumb();
                g.FillRectangle(brush, 1, thumb.Top, Width - 2, thumb.Height);
            }
        }
    }

    /// <summary>Owner-drawn directory list. Uses <see cref="DarkScrollBar"/> so no system bar appears.</summary>
    internal class DarkListBox : Control
    {
        private readonly List<string> items = new List<string>();
        private readonly DarkScrollBar scroll = new DarkScrollBar();
        private int selected = -1;
        private int top;

        internal DarkListBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.ControlBg;
            Font = Theme.Body;
            scroll.Dock = DockStyle.Right;
            scroll.ValueChanged += delegate { top = scroll.Value; Invalidate(); };
            Controls.Add(scroll);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
        }

        internal event Action ItemActivated;

        /// <summary>Absolute path the list is showing. Set by <see cref="SetRoot"/>.</summary>
        internal string Root { get; private set; }

        /// <summary>Full path of the highlighted entry, or null when nothing is highlighted.</summary>
        internal string SelectedPath
        {
            get
            {
                if (Root == null || selected < 0 || selected >= items.Count)
                {
                    return null;
                }
                string name = items[selected];
                if (name.StartsWith("(", StringComparison.Ordinal))
                {
                    return null;
                }
                return Path.Combine(Root, name);
            }
        }

        internal void SetRoot(string root)
        {
            Root = root;
            selected = -1;
            top = 0;
            SyncScroll();
            Invalidate();
        }

        internal void Clear()
        {
            items.Clear();
            selected = -1;
            top = 0;
            SyncScroll();
            Invalidate();
        }

        internal void Add(string item)
        {
            items.Add(item);
            SyncScroll();
            Invalidate();
        }

        private int RowHeight
        {
            get { return 28; }
        }

        private int VisibleRows
        {
            get { return Math.Max(1, (Height - 2) / RowHeight); }
        }

        private void SyncScroll()
        {
            scroll.Visible = items.Count > VisibleRows;
            scroll.LargeChange = VisibleRows;
            scroll.Maximum = Math.Max(VisibleRows, items.Count);
            scroll.Value = Math.Min(top, Math.Max(0, items.Count - VisibleRows));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncScroll();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int index = top + (e.Y - 1) / RowHeight;
            if (index >= 0 && index < items.Count)
            {
                selected = index;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            Action handler = ItemActivated;
            if (handler != null && SelectedPath != null)
            {
                handler();
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && selected < items.Count - 1)
            {
                selected++;
                EnsureVisible();
                Invalidate();
            }
            else if (e.KeyCode == Keys.Up && selected > 0)
            {
                selected--;
                EnsureVisible();
                Invalidate();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                Action handler = ItemActivated;
                if (handler != null && SelectedPath != null)
                {
                    handler();
                }
            }
            base.OnKeyDown(e);
        }

        private void EnsureVisible()
        {
            if (selected < top)
            {
                top = selected;
            }
            else if (selected >= top + VisibleRows)
            {
                top = selected - VisibleRows + 1;
            }
            scroll.Value = top;
            SyncScroll();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.ControlBg);
            using (Pen border = new Pen(Theme.Border))
            {
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            }
            for (int i = top; i < items.Count && i < top + VisibleRows; i++)
            {
                Rectangle row = new Rectangle(2, 1 + (i - top) * RowHeight, Width - scroll.Width - 6, RowHeight);
                if (i == selected)
                {
                    using (SolidBrush fill = new SolidBrush(Theme.ControlHover))
                    {
                        g.FillRectangle(fill, row);
                    }
                }
                TextRenderer.DrawText(
                    g,
                    items[i],
                    Font,
                    new Rectangle(row.X + 8, row.Y, row.Width - 8, row.Height),
                    Theme.TextPrimary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
