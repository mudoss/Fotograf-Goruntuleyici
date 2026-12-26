using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FotografGoruntuleyici
{
    internal enum UiStyle { Win10, Win11 }

    internal static class Theme
    {
        public static readonly Color Canvas = Color.FromArgb(22, 22, 22);
        public static readonly Color Back   = Color.FromArgb(32, 32, 32);
        public static readonly Color Panel  = Color.FromArgb(43, 43, 43);
        public static readonly Color Hover  = Color.FromArgb(66, 66, 66);
        public static readonly Color Border = Color.FromArgb(78, 78, 78);
        public static readonly Color Fore   = Color.FromArgb(255, 255, 255);
        public static readonly Color Dim    = Color.FromArgb(150, 150, 150);

        public static readonly Font UI = new Font("Segoe UI", 9f);

        // ------------------------------------------------------------ style

        public static UiStyle Style = UiStyle.Win10;
        public static bool Win11 { get { return Style == UiStyle.Win11; } }

        /// <param name="choice">0 = match the OS (Windows 11 build 22000+ gets the Windows 11 look), 1 = Windows 10, 2 = Windows 11</param>
        public static void Init(int choice)
        {
            if (choice == 1) Style = UiStyle.Win10;
            else if (choice == 2) Style = UiStyle.Win11;
            else Style = Environment.OSVersion.Version.Build >= 22000 ? UiStyle.Win11 : UiStyle.Win10;
            RefreshAccent();
        }

        public static Color MenuBack   { get { return Win11 ? Color.FromArgb(44, 44, 44) : Color.FromArgb(43, 43, 43); } }
        public static Color MenuBorder { get { return Win11 ? Color.FromArgb(67, 67, 67) : Color.FromArgb(78, 78, 78); } }
        public static Color MenuHover  { get { return Win11 ? Color.FromArgb(61, 61, 61) : Color.FromArgb(66, 66, 66); } }
        public static Color BarBack    { get { return Win11 ? Color.FromArgb(32, 32, 32) : Color.FromArgb(43, 43, 43); } }

        // ----------------------------------------------------------- accent

        static Color accentBase = Color.FromArgb(0, 120, 215);
        static Color accentLight = Color.FromArgb(76, 194, 255);

        /// <summary>Fill colour for accented controls: Windows 11 uses "Accent Light 2" in dark mode, Windows 10 the base accent.</summary>
        public static Color Accent { get { return Win11 ? accentLight : Visible(accentBase); } }
        /// <summary>Readable accent for icons and text on a dark surface.</summary>
        public static Color AccentText { get { return accentLight; } }
        public static Color AccentFore { get { return Luma(Accent) > 0.5f ? Color.Black : Color.White; } }
        public static Color AccentHover { get { return Blend(Accent, Color.White, 0.14f); } }

        public static float Luma(Color c) { return (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f; }

        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static Color Visible(Color c)
        {
            // a nearly black accent would vanish on a dark UI
            return Luma(c) < 0.16f ? Blend(c, Color.White, 0.30f) : c;
        }

        /// <summary>Reads the accent colour the user picked in Windows (Settings > Personalization > Colors).</summary>
        public static void RefreshAccent()
        {
            Color b = Color.FromArgb(0, 120, 215);
            Color l = Blend(b, Color.White, 0.35f);
            try
            {
                bool found = false;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (k != null)
                    {
                        // 8 swatches of R,G,B,A: [1] = Light 2, [3] = the accent itself
                        byte[] pal = k.GetValue("AccentPalette") as byte[];
                        if (pal != null && pal.Length >= 16)
                        {
                            l = Color.FromArgb(pal[4], pal[5], pal[6]);
                            b = Color.FromArgb(pal[12], pal[13], pal[14]);
                            found = true;
                        }
                        else if (k.GetValue("AccentColorMenu") is int)
                        {
                            b = FromAbgr((int)k.GetValue("AccentColorMenu"));
                            l = Blend(b, Color.White, 0.35f);
                            found = true;
                        }
                    }
                }
                if (!found)
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                    {
                        if (k != null && k.GetValue("AccentColor") is int)
                        {
                            b = FromAbgr((int)k.GetValue("AccentColor"));
                            l = Blend(b, Color.White, 0.35f);
                        }
                    }
                }
            }
            catch { }
            accentBase = b;
            accentLight = l;
        }

        static Color FromAbgr(int v)
        {
            uint u = unchecked((uint)v);
            return Color.FromArgb(255, (int)(u & 0xFF), (int)((u >> 8) & 0xFF), (int)((u >> 16) & 0xFF));
        }

        // ------------------------------------------------------------ helpers

        static float dpi;
        public static int S(int v)
        {
            if (dpi == 0)
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            }
            return (int)Math.Round(v * dpi);
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Icon icon;
        public static Icon AppIcon()
        {
            if (icon == null)
            {
                try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            }
            return icon;
        }

        public static Button Btn(string text, int x, int y, int w, int h, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, y, w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                b.BackColor = Accent;
                b.ForeColor = AccentFore;
                b.FlatAppearance.BorderColor = Accent;
                b.FlatAppearance.MouseOverBackColor = AccentHover;
                b.FlatAppearance.MouseDownBackColor = Blend(Accent, Color.Black, 0.15f);
            }
            else
            {
                b.BackColor = Color.FromArgb(58, 58, 58);
                b.ForeColor = Fore;
                b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 70);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(72, 72, 72);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(92, 92, 92);
            }
            return b;
        }
    }

    // ------------------------------------------------------------------ menus

    internal class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.MenuBack; } }
        public override Color MenuBorder { get { return Theme.MenuBorder; } }
        public override Color MenuItemBorder { get { return Theme.MenuHover; } }
        public override Color ImageMarginGradientBegin { get { return Theme.MenuBack; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.MenuBack; } }
        public override Color ImageMarginGradientEnd { get { return Theme.MenuBack; } }
        public override Color SeparatorDark { get { return Theme.MenuBorder; } }
        public override Color SeparatorLight { get { return Theme.MenuBorder; } }
    }

    /// <summary>Renders menus and the top bar in the active style (Windows 10: square, Windows 11: rounded, accent colour from the system).</summary>
    internal class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        static void Fill(Graphics g, Rectangle r, int radius, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                if (radius <= 0) { g.FillRectangle(b, r); return; }
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath gp = Theme.RoundRect(r, radius)) g.FillPath(b, gp);
                g.SmoothingMode = SmoothingMode.Default;
            }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            ToolStripDropDown dd = e.ToolStrip as ToolStripDropDown;
            Color c = dd != null ? Theme.MenuBack : e.ToolStrip.BackColor;
            using (SolidBrush b = new SolidBrush(c)) e.Graphics.FillRectangle(b, e.AffectedBounds);

            if (dd != null)
            {
                // Windows 11 rounds popup windows through DWM; Windows 10 keeps square corners
                string tag = Theme.Win11 ? "rc11" : "rc10";
                if (!(dd.Tag is string) || (string)dd.Tag != tag)
                {
                    Native.RoundCorners(dd.Handle, Theme.Win11);
                    dd.Tag = tag;
                }
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown)
            {
                using (Pen p = new Pen(Theme.MenuBorder))
                    e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
            else if (!Theme.Win11)
            {
                using (Pen p = new Pen(Theme.Border))
                    e.Graphics.DrawLine(p, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripItem item = e.Item;
            if (!item.Enabled || !(item.Selected || item.Pressed)) return;
            Rectangle r = Theme.Win11
                ? new Rectangle(Theme.S(4), Theme.S(2), item.Width - Theme.S(8), item.Height - Theme.S(4))
                : new Rectangle(2, 0, item.Width - 4, item.Height);
            Fill(e.Graphics, r, Theme.Win11 ? Theme.S(4) : 0, Theme.MenuHover);
        }

        Rectangle BarCell(ToolStripItem item)
        {
            return Theme.Win11
                ? new Rectangle(Theme.S(1), Theme.S(2), item.Width - Theme.S(2), item.Height - Theme.S(4))
                : new Rectangle(0, 1, item.Width, item.Height - 2);
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripButton btn = e.Item as ToolStripButton;
            bool on = btn != null && btn.Checked;
            bool hot = e.Item.Enabled && (e.Item.Selected || e.Item.Pressed);
            int rad = Theme.Win11 ? Theme.S(6) : 0;
            if (on) Fill(e.Graphics, BarCell(e.Item), rad, hot ? Theme.AccentHover : Theme.Accent);
            else if (hot) Fill(e.Graphics, BarCell(e.Item), rad, Theme.MenuHover);
        }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Enabled && (e.Item.Selected || e.Item.Pressed))
                Fill(e.Graphics, BarCell(e.Item), Theme.Win11 ? Theme.S(6) : 0, Theme.MenuHover);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int inset = Theme.Win11 ? Theme.S(10) : 6;
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(Theme.MenuBorder)) e.Graphics.DrawLine(p, inset, y, e.Item.Width - inset, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            Color c = e.Item.Enabled ? Theme.Fore : Theme.Dim;
            ToolStripButton b = e.Item as ToolStripButton;
            if (b != null && b.Checked && b.Enabled) c = Theme.AccentFore;
            e.TextColor = c;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item.Enabled ? Theme.Fore : Theme.Dim;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = e.ImageRectangle;
            if (!Theme.Win11)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(72, 72, 72))) g.FillRectangle(b, r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
            using (Pen p = new Pen(Theme.Win11 ? Theme.AccentText : Theme.Fore, 1.7f))
                g.DrawLines(p, new Point[] { new Point(cx - 4, cy), new Point(cx - 1, cy + 3), new Point(cx + 4, cy - 3) });
            g.SmoothingMode = SmoothingMode.Default;
        }
    }

    // ------------------------------------------------------------------ forms

    internal class DarkForm : Form
    {
        public DarkForm()
        {
            Font = Theme.UI;
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Icon ic = Theme.AppIcon();
            if (ic != null) Icon = ic;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitleBar(Handle);
        }
    }

    internal static class DarkMsg
    {
        /// <summary>Dark message box; returns the index of the pressed button.</summary>
        public static int Show(IWin32Window owner, string text, string title, int cancelIndex, params string[] buttons)
        {
            using (MsgForm f = new MsgForm(text, title, cancelIndex, buttons))
            {
                f.ShowDialog(owner);
                return f.Result;
            }
        }
    }

    internal class MsgForm : DarkForm
    {
        public int Result;

        public MsgForm(string text, string title, int cancelIndex, string[] buttons)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = title;
            Result = cancelIndex;

            int pad = Theme.S(22);
            Size ts = TextRenderer.MeasureText(text, Font, new Size(Theme.S(380), 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int bw = Theme.S(88), bh = Theme.S(30), gap = Theme.S(8), vpad = Theme.S(12);
            int btnsW = buttons.Length * bw + (buttons.Length - 1) * gap;
            int contentW = Math.Max(Math.Max(ts.Width, btnsW), Theme.S(240));
            int footerH = bh + 2 * vpad;

            Label lbl = new Label();
            lbl.Text = text;
            lbl.UseMnemonic = false;
            lbl.AutoSize = false;
            lbl.ForeColor = Theme.Fore;
            lbl.BackColor = Color.Transparent;
            lbl.SetBounds(pad, pad, contentW, ts.Height + Theme.S(4));

            ClientSize = new Size(contentW + 2 * pad, pad + lbl.Height + pad + footerH);

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = footerH;
            footer.BackColor = Theme.Win11 ? Color.FromArgb(38, 38, 38) : Theme.Panel;
            Controls.Add(lbl);
            Controls.Add(footer);

            int x = ClientSize.Width - pad - btnsW;
            Button first = null, cancel = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                int idx = i;
                Button b = Theme.Btn(buttons[i], x + i * (bw + gap), vpad, bw, bh, i == 0);
                b.Click += delegate { Result = idx; Close(); };
                footer.Controls.Add(b);
                if (i == 0) first = b;
                if (i == cancelIndex) cancel = b;
            }
            AcceptButton = first;
            CancelButton = cancel;
        }
    }
}
