using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace FotografGoruntuleyici
{
    internal class NaturalComparer : IComparer<string>
    {
        public int Compare(string a, string b)
        {
            return Native.StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b));
        }
    }

    internal class ViewerForm : DarkForm
    {
        readonly ImageCanvas canvas;
        readonly ContextMenuStrip ctx;
        readonly ToolStripMenuItem miSharpen, miInfo, miStyle10, miStyle11;
        readonly System.Windows.Forms.Timer slideTimer = new System.Windows.Forms.Timer();
        readonly List<string> files = new List<string>();
        readonly string startPath;
        int index = -1;
        int loadId;
        LoadedImage cur;

        bool full, slideshow, slideEnteredFull;
        FormWindowState prevState;
        FormBorderStyle prevBorder;
        Rectangle prevBounds;

        public ViewerForm(string path)
        {
            startPath = path;
            if (startPath != null) Opacity = 0;
            Text = L.T("Fotoğraf Görüntüleyici");
            ClientSize = new Size(Theme.S(1100), Theme.S(720));
            MinimumSize = new Size(Theme.S(640), Theme.S(400));
            AllowDrop = true;

            // ---- picture surface
            canvas = new ImageCanvas();
            canvas.Dock = DockStyle.Fill;
            canvas.AllowDrop = true;
            canvas.ShowInfo = Settings.ShowInfo;
            canvas.Sharpen = Settings.Sharpen;
            canvas.Command += OnCommand;
            canvas.DragEnter += OnDragEnter;
            canvas.DragDrop += OnDragDrop;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            Controls.Add(canvas);

            // ---- right-click menu
            miSharpen = Mi("Sharpen", "S", delegate { SetSharpen(!canvas.Sharpen); });
            miInfo = Mi("Show info", "I", delegate { ToggleInfo(); });
            miStyle11 = Mi("Windows 11", "", delegate { SetStyle(2); });
            miStyle10 = Mi("Windows 10", "", delegate { SetStyle(1); });
            ToolStripMenuItem miStyle = new ToolStripMenuItem(L.T("Style"));
            miStyle.DropDownItems.AddRange(new ToolStripItem[] { miStyle11, miStyle10 });
            ctx = new ContextMenuStrip();
            ctx.Font = Theme.UI;
            ToolStripMenuItem miWith = new ToolStripMenuItem(L.T("Open with"));
            miWith.DropDownItems.AddRange(new ToolStripItem[] {
                Mi("Paint", "", delegate { OpenWithPaint(); }),
                Mi("Choose another app...", "", delegate { ChooseApp(); })
            });
            ToolStripMenuItem miZoom = new ToolStripMenuItem(L.T("Zoom"));
            miZoom.DropDownItems.AddRange(new ToolStripItem[] {
                Mi("Zoom in", "+", delegate { canvas.ZoomStep(1.25f); }),
                Mi("Zoom out", "-", delegate { canvas.ZoomStep(0.8f); }),
                Mi("Fit to window", "0", delegate { canvas.Fit(); }),
                Mi("Actual size", "1", delegate { canvas.ActualSize(); })
            });
            ctx.Items.AddRange(new ToolStripItem[] {
                Mi("Open...", "Ctrl+O", delegate { OpenDialog(); }),
                Mi("Copy", "Ctrl+C", delegate { CopyImage(); }),
                Mi("Open file location", "", delegate { ShowInExplorer(); }),
                miWith,
                Mi("Print...", "Ctrl+P", delegate { PrintImage(); }),
                new ToolStripSeparator(),
                miZoom,
                Mi("Rotate right", "R", delegate { Rotate(true); }),
                Mi("Rotate left", "Shift+R", delegate { Rotate(false); }),
                new ToolStripSeparator(),
                miSharpen,
                Mi("Full screen", "F", delegate { ToggleFull(); }),
                Mi("Slideshow", "F11", delegate { ToggleSlideshow(); }),
                miInfo,
                miStyle,
                new ToolStripSeparator(),
                Mi("Delete", "Del", delegate { DeleteCurrent(); })
            });
            ctx.Opening += delegate
            {
                miSharpen.Checked = canvas.Sharpen;
                miInfo.Checked = canvas.ShowInfo;
                miStyle11.Checked = Theme.Win11;
                miStyle10.Checked = !Theme.Win11;
            };
            canvas.ContextMenuStrip = ctx;
            miSharpen.Checked = canvas.Sharpen;

            slideTimer.Interval = 4000;
            slideTimer.Tick += delegate { Step(1); };

            RestyleAll();
            ApplyPlacement();
            if (startPath == null) canvas.ShowMessage(L.T("Drop an image here or press Ctrl+O"));

            Shown += delegate
            {
                canvas.PerformLayout();
                canvas.Focus();
                if (startPath != null)
                {
                    // keep the window hidden until the first picture is on screen, so the load does not flash
                    Opacity = 0;
                    OpenPath(startPath);
                }
            };
        }

        static ToolStripMenuItem Mi(string text, string shortcut, EventHandler click)
        {
            ToolStripMenuItem mi = new ToolStripMenuItem(L.T(text));
            mi.ShortcutKeyDisplayString = shortcut;
            mi.Click += click;
            return mi;
        }

        void ApplyPlacement()
        {
            bool ok = Settings.W >= 300 && Settings.H >= 200;
            Rectangle r = new Rectangle(Settings.X, Settings.Y, Settings.W, Settings.H);
            if (ok)
            {
                ok = false;
                foreach (Screen sc in Screen.AllScreens)
                {
                    Rectangle inter = Rectangle.Intersect(sc.WorkingArea, r);
                    if (inter.Width >= 100 && inter.Height >= 50) ok = true;
                }
            }
            if (ok) { StartPosition = FormStartPosition.Manual; Bounds = r; }
            else StartPosition = FormStartPosition.CenterScreen;
            if (Settings.Maximized) WindowState = FormWindowState.Maximized;
        }

        string CurPath { get { return (index >= 0 && index < files.Count) ? files[index] : null; } }

        // ================================================================ opening

        void OpenDialog()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = ImageLoader.OpenFilter();
                d.CheckFileExists = true;
                string cp = CurPath;
                if (cp != null)
                {
                    try { d.InitialDirectory = Path.GetDirectoryName(cp); } catch { }
                }
                if (d.ShowDialog(this) == DialogResult.OK) OpenPath(d.FileName);
            }
        }

        void OpenPath(string path)
        {
            try { path = Path.GetFullPath(path); } catch { }

            if (Directory.Exists(path))
            {
                BuildList(path);
                if (files.Count == 0) { ClearView(L.T("No images in this folder")); return; }
                ShowIndex(0);
                return;
            }
            if (!File.Exists(path))
            {
                ClearView(string.Format(L.T("Cannot find {0}"), path));
                return;
            }

            BuildList(Path.GetDirectoryName(path));
            int i = files.FindIndex(delegate (string f) { return string.Equals(f, path, StringComparison.OrdinalIgnoreCase); });
            if (i < 0) { files.Add(path); i = files.Count - 1; }   // unknown extension: still try to open it
            ShowIndex(i);
        }

        void BuildList(string dir)
        {
            files.Clear();
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                    if (ImageLoader.IsImage(f)) files.Add(f);
            }
            catch { }
            files.Sort(new NaturalComparer());
        }

        void ClearView(string message)
        {
            StopSlideshow();
            loadId++;
            LoadedImage old = canvas.Replace(null);
            if (old != null) old.Dispose();
            cur = null;
            canvas.CanNavigate = false;
            if (Opacity < 1) Opacity = 1;
            canvas.ShowMessage(message);
            Text = L.T("Fotoğraf Görüntüleyici");
        }

        void ShowIndex(int i)
        {
            if (i < 0 || i >= files.Count) return;
            index = i;
            string path = files[i];
            int id = ++loadId;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LoadedImage li = null;
                Exception err = null;
                try { li = ImageLoader.Load(path); }
                catch (Exception ex) { err = ex; }
                try
                {
                    BeginInvoke(new Action(delegate { OnLoaded(id, path, li, err); }));
                }
                catch (Exception)
                {
                    if (li != null) li.Dispose();   // window already closed
                }
            });
        }

        void OnLoaded(int id, string path, LoadedImage li, Exception err)
        {
            if (id != loadId || IsDisposed)
            {
                if (li != null) li.Dispose();
                return;
            }
            string name = Path.GetFileName(path);
            LoadedImage old = canvas.Replace(li);
            if (old != null) old.Dispose();
            cur = li;
            if (Opacity < 1) Opacity = 1;
            canvas.CanNavigate = files.Count > 1;
            Text = name + " - " + L.T("Fotoğraf Görüntüleyici");

            if (li == null)
            {
                canvas.ShowMessage(string.Format(L.T("This file can't be opened:\r\n{0}"), name));
                return;
            }
            RefreshInfo();
        }

        void RefreshInfo()
        {
            if (cur == null || CurPath == null) return;
            canvas.InfoPrefix = string.Format(CultureInfo.CurrentCulture, "{0}   {1}/{2}   {3} \u00D7 {4}   {5}",
                Path.GetFileName(CurPath), index + 1, files.Count, cur.Width, cur.Height, FormatSize(cur.FileSize));
        }

        static string FormatSize(long b)
        {
            if (b < 1024) return b + " B";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " KB";
            return (b / 1048576.0).ToString("0.#", CultureInfo.CurrentCulture) + " MB";
        }

        void Step(int dir)
        {
            if (files.Count < 2) return;
            ShowIndex(((index < 0 ? 0 : index) + dir + files.Count) % files.Count);
        }

        void GoTo(int i)
        {
            if (files.Count == 0) return;
            ShowIndex(Math.Max(0, Math.Min(files.Count - 1, i)));
        }

        // ================================================================ commands

        void OnCommand(string id, Rectangle r)
        {
            switch (id)
            {
                case "sharp": SetSharpen(!canvas.Sharpen); break;
                case "prev": Step(-1); break;
                case "next": Step(1); break;
                case "slide": ToggleSlideshow(); break;
                case "rotl": Rotate(false); break;
                case "rotr": Rotate(true); break;
                case "delete": DeleteCurrent(); break;
            }
        }

        /// <summary>Switches between the Windows 10 and Windows 11 look and remembers the choice.</summary>
        void SetStyle(int choice)
        {
            Settings.Style = choice;
            Theme.Init(choice);
            RestyleAll();
        }

        /// <summary>Re-applies style and accent colour to everything that is drawn or laid out per style.</summary>
        void RestyleAll()
        {
            canvas.RestyleBar();
            canvas.Invalidate();
        }

        // the user can change the accent colour or theme while the viewer is open
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0320 /* WM_DWMCOLORIZATIONCOLORCHANGED */ || m.Msg == 0x001A /* WM_SETTINGCHANGE */ || m.Msg == 0x031A /* WM_THEMECHANGED */)
            {
                Theme.RefreshAccent();
                if (Settings.Style == 0) Theme.Init(0);
                if (canvas != null) RestyleAll();
            }
        }

        void SetSharpen(bool on)
        {
            canvas.Sharpen = on;
            Settings.Sharpen = on;
            miSharpen.Checked = on;
        }

        void ToggleInfo()
        {
            canvas.ShowInfo = !canvas.ShowInfo;
            Settings.ShowInfo = canvas.ShowInfo;
            canvas.Invalidate();
        }

        void Rotate(bool cw)
        {
            if (cur == null || cur.Animated) return;
            try
            {
                cur.Rotate(cw ? RotateFlipType.Rotate90FlipNone : RotateFlipType.Rotate270FlipNone);
                canvas.ImageChanged();
                RefreshInfo();
                canvas.ResetFit();
            }
            catch { }
        }

        void CopyImage()
        {
            if (cur == null) return;
            try { Clipboard.SetImage(cur.Img); } catch { }
        }

        void ShowInExplorer()
        {
            string p = CurPath;
            if (p == null) return;
            try { Process.Start("explorer.exe", "/select,\"" + p + "\""); } catch { }
        }

        void OpenWithPaint()
        {
            string p = CurPath;
            if (p == null) return;
            try { Process.Start("mspaint.exe", "\"" + p + "\""); } catch { }
        }

        void ChooseApp()
        {
            string p = CurPath;
            if (p == null) return;
            try { Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + p); } catch { }
        }

        void PrintImage()
        {
            LoadedImage li = cur;
            string p = CurPath;
            if (li == null || p == null) return;
            using (PrintDocument pd = new PrintDocument())
            {
                if (!pd.PrinterSettings.IsValid)
                {
                    DarkMsg.Show(this, L.T("No printer is installed."), L.T("Fotoğraf Görüntüleyici"), 0, L.T("OK"));
                    return;
                }
                pd.DocumentName = Path.GetFileName(p);
                pd.DefaultPageSettings.Landscape = li.Width > li.Height;
                pd.PrintPage += delegate (object s, PrintPageEventArgs e)
                {
                    RectangleF a = e.MarginBounds;
                    float sc = Math.Min(a.Width / li.Width, a.Height / li.Height);
                    float w = li.Width * sc, h = li.Height * sc;
                    e.Graphics.DrawImage(li.Img, a.Left + (a.Width - w) / 2f, a.Top + (a.Height - h) / 2f, w, h);
                    e.HasMorePages = false;
                };
                using (PrintDialog dlg = new PrintDialog())
                {
                    dlg.Document = pd;
                    dlg.UseEXDialog = true;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    try { pd.Print(); }
                    catch (Exception ex)
                    {
                        DarkMsg.Show(this, string.Format(L.T("Cannot print {0}"), Path.GetFileName(p)) + "\r\n\r\n" + ex.Message,
                                     L.T("Fotoğraf Görüntüleyici"), 0, L.T("OK"));
                    }
                }
            }
        }

        void DeleteCurrent()
        {
            string p = CurPath;
            if (p == null) return;
            int r = DarkMsg.Show(this, string.Format(L.T("Move this file to the Recycle Bin?\r\n\r\n{0}"), p),
                                 L.T("Fotoğraf Görüntüleyici"), 1, L.T("Delete"), L.T("Cancel"));
            if (r != 0) return;
            if (!Native.Recycle(Handle, p))
            {
                DarkMsg.Show(this, string.Format(L.T("Cannot delete {0}"), p), L.T("Fotoğraf Görüntüleyici"), 0, L.T("OK"));
                return;
            }
            files.RemoveAt(index);
            if (files.Count == 0) { index = -1; ClearView(L.T("No images in this folder")); return; }
            if (index >= files.Count) index = 0;
            ShowIndex(index);
        }

        // ================================================================ full screen / slideshow

        void ToggleFull()
        {
            if (!full)
            {
                prevState = WindowState;
                prevBorder = FormBorderStyle;
                prevBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                full = true;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                full = false;
                FormBorderStyle = prevBorder;
                WindowState = prevState;
                if (prevState == FormWindowState.Normal) Bounds = prevBounds;
            }
            canvas.AutoHideChrome = full;
            canvas.ShowChrome();
            canvas.Focus();
        }

        void ToggleSlideshow()
        {
            if (slideshow) StopSlideshow(); else StartSlideshow();
        }

        void StartSlideshow()
        {
            if (files.Count < 2 || cur == null) return;
            slideshow = true;
            slideEnteredFull = !full;
            if (!full) ToggleFull();
            canvas.SlideshowOn = true;
            slideTimer.Start();
            canvas.Invalidate();
        }

        void StopSlideshow()
        {
            if (!slideshow) return;
            slideshow = false;
            slideTimer.Stop();
            canvas.SlideshowOn = false;
            if (slideEnteredFull && full) ToggleFull();
            slideEnteredFull = false;
            canvas.Invalidate();
        }

        // ================================================================ input

        void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped == null || dropped.Length == 0) return;
            string f = dropped[0];
            BeginInvoke(new Action(delegate { OpenPath(f); }));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Left: case Keys.PageUp: case Keys.Back: Step(-1); return true;
                case Keys.Right: case Keys.PageDown: case Keys.Space: Step(1); return true;
                case Keys.Home: GoTo(0); return true;
                case Keys.End: GoTo(files.Count - 1); return true;

                case Keys.Up: case Keys.Oemplus: case Keys.Add: case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add:
                    canvas.ZoomStep(1.25f); return true;
                case Keys.Down: case Keys.OemMinus: case Keys.Subtract: case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract:
                    canvas.ZoomStep(0.8f); return true;
                case Keys.D0: case Keys.NumPad0: case Keys.Control | Keys.D0: case Keys.Control | Keys.NumPad0:
                    canvas.Fit(); return true;
                case Keys.D1: case Keys.NumPad1: case Keys.Control | Keys.D1: case Keys.Control | Keys.NumPad1:
                    canvas.ActualSize(); return true;

                case Keys.R: case Keys.Control | Keys.R: Rotate(true); return true;
                case Keys.Shift | Keys.R: case Keys.Control | Keys.Shift | Keys.R: Rotate(false); return true;

                case Keys.S: SetSharpen(!canvas.Sharpen); return true;
                case Keys.I: ToggleInfo(); return true;
                case Keys.F11: ToggleSlideshow(); return true;
                case Keys.F: ToggleFull(); return true;
                case Keys.Escape:
                    if (slideshow) { StopSlideshow(); return true; }
                    if (full) { ToggleFull(); return true; }
                    break;
                case Keys.Delete: DeleteCurrent(); return true;
                case Keys.Control | Keys.C: CopyImage(); return true;
                case Keys.Control | Keys.O: OpenDialog(); return true;
                case Keys.Control | Keys.P: PrintImage(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            slideTimer.Stop();
            Rectangle b = full ? prevBounds : (WindowState == FormWindowState.Normal ? Bounds : RestoreBounds);
            Settings.X = b.X; Settings.Y = b.Y; Settings.W = b.Width; Settings.H = b.Height;
            Settings.Maximized = full ? prevState == FormWindowState.Maximized : WindowState == FormWindowState.Maximized;
            Settings.Save();
            loadId++;
            LoadedImage old = canvas.Replace(null);
            if (old != null) old.Dispose();
        }
    }
}
