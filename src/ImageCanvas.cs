using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace FotografGoruntuleyici
{
    internal class PillButton
    {
        public string Id;
        public Rectangle Rect;
    }

    /// <summary>
    /// The picture surface: zoom (mouse wheel), pan, optional sharpening, and the floating
    /// classic-style control pill (zoom / fit / previous / slideshow / next / rotate / delete).
    /// </summary>
    internal class ImageCanvas : Control
    {
        const float SharpenAmount = 0.55f;

        LoadedImage img;
        string message;
        float zoom = 1f;
        PointF center;                    // image coordinate shown in the middle of the canvas
        bool fitMode = true;
        bool dragging, moved;
        Point dragStart;
        PointF dragCenter;
        readonly Timer anim = new Timer();   // smooth zoom animation
        float targetZoom = 1f;
        Point animAnchor;                    // screen point that stays fixed while zooming
        PointF animAnchorImg;                // ... and the image point under it
        readonly Timer idle = new Timer();
        readonly EventHandler frameHandler;

        bool sharpen;
        // Frame buffers for our own renderer: one for the scaled picture, one for the sharpened result.
        readonly FrameBuffer bufA = new FrameBuffer();
        readonly FrameBuffer bufB = new FrameBuffer();

        // control pill
        readonly List<PillButton> pill = new List<PillButton>();
        Rectangle pillRect;
        int hotBtn = -1, downBtn = -1;
        bool chromeVisible = true;
        DateTime lastMove = DateTime.UtcNow;

        public string InfoPrefix = "";
        double lastDrawMs;                // time the picture took to draw in the last paint, shown with the info label
        public bool ShowInfo;
        public bool CanNavigate;
        public bool SlideshowOn;
        public bool AutoHideChrome;
        public event Action<string, Rectangle> Command;

        public ImageCanvas()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Canvas;
            ForeColor = Theme.Fore;
            Font = Theme.UI;
            TabStop = true;

            anim.Interval = 15;
            anim.Tick += delegate { AnimStep(); };

            idle.Interval = 400;
            idle.Tick += delegate
            {
                if (AutoHideChrome && chromeVisible && (DateTime.UtcNow - lastMove).TotalMilliseconds > 2500)
                {
                    chromeVisible = false;
                    hotBtn = -1;
                    InvalidateChrome();
                }
            };
            idle.Start();

            frameHandler = delegate
            {
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new MethodInvoker(Invalidate)); }
                catch (InvalidOperationException) { }
            };

            // If the control is sized after an image was already fitted (size was 0 at load time),
            // redo the fit now so the picture is not left at a 1:1 (nearest-neighbour, over-sharp) zoom.
            SizeChanged += delegate
            {
                if (img == null || !fitMode) return;
                if (Width < 2 || Height < 2) return;
                StopAnim();
                zoom = FitZoom();
                targetZoom = zoom;
                center = new PointF(img.Width / 2f, img.Height / 2f);
                Clamp();
                Invalidate();
            };
        }

        // ------------------------------------------------------------ properties

        public bool HasImage { get { return img != null; } }
        public int Percent { get { return (int)Math.Round(zoom * 100f); } }
        public bool IsFit { get { return fitMode; } }
        public bool CanFitShrink { get { return img != null && FitZoom() < 0.999f; } }

        public bool Sharpen
        {
            get { return sharpen; }
            set { sharpen = value; Invalidate(); }
        }

        public void ShowChrome()
        {
            lastMove = DateTime.UtcNow;
            if (!chromeVisible) { chromeVisible = true; Invalidate(); }
        }

        // ------------------------------------------------------------ content

        /// <summary>Shows a new image (or none) and returns the previous one so the caller can dispose it.</summary>
        public LoadedImage Replace(LoadedImage n)
        {
            LoadedImage old = img;
            if (old != null && old.Animated && old.Img != null) ImageAnimator.StopAnimate(old.Img, frameHandler);
            img = n;
            message = null;
            if (n != null && n.Animated) ImageAnimator.Animate(n.Img, frameHandler);
            ResetFit();
            return old;
        }

        public void ImageChanged() { Invalidate(); }

        public void ShowMessage(string m) { message = m; Invalidate(); }

        void StopAnim()
        {
            anim.Stop();
            targetZoom = zoom;
        }

        public void ResetFit()
        {
            StopAnim();
            fitMode = true;
            if (img != null)
            {
                zoom = FitZoom();
                targetZoom = zoom;
                center = new PointF(img.Width / 2f, img.Height / 2f);
            }
            Invalidate();
        }

        float FitZoom()
        {
            if (img == null || Width < 2 || Height < 2) return 1f;
            float z = Math.Min((float)Width / img.Width, (float)Height / img.Height);
            return Math.Min(z, 1f);   // like the classic viewer: small images are not enlarged by default
        }

        bool Pannable()
        {
            return img != null && (img.Width * zoom > Width + 0.5f || img.Height * zoom > Height + 0.5f);
        }

        void Clamp()
        {
            if (img == null) return;
            float vw = Width / zoom, vh = Height / zoom;
            if (img.Width <= vw) center.X = img.Width / 2f;
            else center.X = Math.Max(vw / 2f, Math.Min(img.Width - vw / 2f, center.X));
            if (img.Height <= vh) center.Y = img.Height / 2f;
            else center.Y = Math.Max(vh / 2f, Math.Min(img.Height - vh / 2f, center.Y));
        }

        // -------------------------------------------------------------- zoom

        /// <summary>Where the zoom is heading (the current zoom when idle). Successive wheel notches build on this.</summary>
        float TargetZoom { get { return anim.Enabled ? targetZoom : zoom; } }

        /// <summary>Starts a smooth zoom towards newZoom, keeping the picture point under m where it is.</summary>
        public void ZoomAt(Point m, float newZoom)
        {
            if (img == null) return;
            float fit = FitZoom();
            newZoom = Math.Max(Math.Max(fit * 0.25f, 0.01f), Math.Min(32f, newZoom));
            if (Math.Abs(newZoom - fit) < 0.004f) newZoom = fit;
            fitMode = (newZoom == fit);

            float cx = Width / 2f, cy = Height / 2f;
            animAnchor = m;
            animAnchorImg = new PointF(center.X + (m.X - cx) / zoom, center.Y + (m.Y - cy) / zoom);
            targetZoom = newZoom;
            if (!anim.Enabled) anim.Start();
        }

        void AnimStep()
        {
            if (img == null) { anim.Stop(); return; }
            float ratio = targetZoom / zoom;
            bool done = Math.Abs(ratio - 1f) < 0.004f;
            zoom = done ? targetZoom : zoom * (float)Math.Pow(ratio, 0.42);   // ease out, in log space

            float cx = Width / 2f, cy = Height / 2f;
            center = new PointF(animAnchorImg.X - (animAnchor.X - cx) / zoom, animAnchorImg.Y - (animAnchor.Y - cy) / zoom);
            if (done)
            {
                anim.Stop();
                if (fitMode) center = new PointF(img.Width / 2f, img.Height / 2f);
            }
            Clamp();
            Invalidate();
        }

        void Touch()   // used when the zoom changed without animation (window resize)
        {
            Invalidate();
        }

        public void ZoomStep(float factor) { ZoomAt(new Point(Width / 2, Height / 2), TargetZoom * factor); }
        public void ZoomTo(float z) { ZoomAt(new Point(Width / 2, Height / 2), z); }
        public void ActualSize() { ZoomTo(1f); }
        public void Fit() { if (img != null) { ZoomAt(new Point(Width / 2, Height / 2), FitZoom()); fitMode = true; } }

        /// <summary>The fit button / double click: fit to window, or actual size when already fitted.</summary>
        public void ToggleFitActual()
        {
            if (img == null) return;
            if (fitMode && CanFitShrink) ActualSize(); else Fit();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAt(e.Location, TargetZoom * (e.Delta > 0 ? 1.18f : 1f / 1.18f));
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (img == null || e.Button != MouseButtons.Left || HitBtn(e.Location) >= 0) return;
            if (Math.Abs(TargetZoom - 1f) < 0.01f) Fit(); else ZoomAt(e.Location, 1f);
        }

        // ------------------------------------------------------- mouse / pan

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            int b = HitBtn(e.Location);
            if (b >= 0)
            {
                if (EnabledBtn(pill[b].Id)) { downBtn = b; InvalidateChrome(); }
                return;
            }
            StopAnim();
            dragging = true;
            moved = false;
            dragStart = e.Location;
            dragCenter = center;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ShowChrome();
            if (dragging)
            {
                if (Math.Abs(e.X - dragStart.X) + Math.Abs(e.Y - dragStart.Y) > 3) moved = true;
                if (moved && img != null && Pannable())
                {
                    center = new PointF(dragCenter.X - (e.X - dragStart.X) / zoom, dragCenter.Y - (e.Y - dragStart.Y) / zoom);
                    Clamp();
                    Invalidate();
                }
                return;
            }
            int b = HitBtn(e.Location);
            if (b != hotBtn) { hotBtn = b; InvalidateChrome(); }
            Cursor = (b >= 0 && EnabledBtn(pill[b].Id)) ? Cursors.Hand : (Pannable() ? Cursors.SizeAll : Cursors.Default);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.XButton1) { Fire("prev", Rectangle.Empty); return; }
            if (e.Button == MouseButtons.XButton2) { Fire("next", Rectangle.Empty); return; }
            if (e.Button != MouseButtons.Left) return;
            dragging = false;
            if (downBtn >= 0)
            {
                int b = HitBtn(e.Location);
                int d = downBtn;
                downBtn = -1;
                InvalidateChrome();
                if (b == d) Fire(pill[d].Id, pill[d].Rect);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hotBtn != -1) { hotBtn = -1; InvalidateChrome(); }
        }

        /// <summary>The bar, its tooltip and a little margin. Hover changes only need this region repainted.</summary>
        void InvalidateChrome()
        {
            LayoutPill();
            Rectangle r = Rectangle.Union(pillRect, pill.Count > 0 ? pill[0].Rect : pillRect);
            foreach (Rectangle c in containers) r = Rectangle.Union(r, c);
            r = Rectangle.Inflate(r, Theme.S(24), 0);
            r.Y -= Theme.S(70);
            r.Height += Theme.S(70) + Theme.S(24);
            Invalidate(r);
        }

        void Fire(string id, Rectangle r)
        {
            if (Command != null) Command(id, r);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (img == null) return;
            if (fitMode) { StopAnim(); zoom = FitZoom(); targetZoom = zoom; center = new PointF(img.Width / 2f, img.Height / 2f); Touch(); }
            Clamp();
        }

        // -------------------------------------------------------------- paint

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Canvas);

            if (img == null)
            {
                if (!string.IsNullOrEmpty(message))
                    TextRenderer.DrawText(g, message, Font, ClientRectangle, Theme.Dim,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                DrawImage(g, e.ClipRectangle);
                lastDrawMs = sw.Elapsed.TotalMilliseconds;
                if (ShowInfo) DrawInfo(g);
            }
            if (chromeVisible) DrawPill(g);
        }

        void Setup(Graphics g, InterpolationMode mode)
        {
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = mode;
        }

        /// <summary>
        /// Zoomed in: nearest neighbour (crisp pixels, fastest). Zoomed out: plain bilinear from a pre-scaled copy that is at most
        /// ~1.4x larger than what is shown, which looks fine and is cheap. The "high quality" GDI+ modes are avoided on purpose:
        /// they can take 100 ms or more per frame, which is what made zooming out stutter.
        /// Only a small source with no pre-scaled copy yet (so a big reduction) is allowed the better filter, since that is cheap.
        /// </summary>
        InterpolationMode ModeFor(Image src, float kx)
        {
            if (zoom > 1f) return InterpolationMode.NearestNeighbor;
            float reduction = kx / zoom;
            if (reduction > 1.6f && (long)src.Width * src.Height <= 1500000L) return InterpolationMode.HighQualityBilinear;
            return InterpolationMode.Bilinear;
        }

        /// <summary>
        /// When zooming out, draw from the smallest pre-scaled copy that is still at least as big as what is shown.
        /// kx / ky convert full-size image coordinates into coordinates of the returned bitmap.
        /// </summary>
        Image PickLevel(out float kx, out float ky)
        {
            Image best = img.Img;
            if (zoom < 1f && img.Mips != null)
            {
                foreach (Bitmap m in img.Mips)   // largest to smallest
                {
                    if (m.Width / (float)img.Width >= zoom && m.Height / (float)img.Height >= zoom) best = m; else break;
                }
            }
            kx = best.Width / (float)img.Width;
            ky = best.Height / (float)img.Height;
            return best;
        }

        /// <summary>
        /// Draws the visible part of the photo with our own multi-core resampler (nearest neighbour when zoomed in, bilinear from a
        /// pre-scaled copy when zoomed out), sharpens it live if asked, and puts the result on screen with a plain 1:1 copy.
        /// Only the invalidated rectangle is computed, so repainting the control bar does not redo the whole photo.
        /// Animated GIFs and pictures that could not be converted use the GDI+ path.
        /// </summary>
        bool drawing;     // guards against a nested paint while the photo is being rendered

        void DrawImage(Graphics g, Rectangle clip)
        {
            if (drawing) return;
            drawing = true;
            try { DrawImageCore(g, clip); }
            catch (InvalidOperationException) { Invalidate(); }   // a bitmap was busy: simply try again on the next paint
            catch (ArgumentException) { Invalidate(); }           // a bitmap was replaced or disposed while painting
            finally { drawing = false; }
        }

        void DrawImageCore(Graphics g, Rectangle clip)
        {
            float kx, ky;
            Image level = PickLevel(out kx, out ky);
            Bitmap fast = level as Bitmap;
            if (img.Animated || fast == null || fast.PixelFormat != PixelFormat.Format32bppPArgb)
            {
                if (img.Animated) ImageAnimator.UpdateFrames(img.Img);
                DrawFast(g);
                return;
            }

            float left = Width / 2f - center.X * zoom;
            float top = Height / 2f - center.Y * zoom;
            RectangleF dest = new RectangleF(left, top, img.Width * zoom, img.Height * zoom);
            Rectangle vis = Rectangle.Round(RectangleF.Intersect(dest, new RectangleF(0, 0, Width, Height)));
            Rectangle r = Rectangle.Intersect(vis, clip);
            if (r.Width <= 0 || r.Height <= 0) return;

            // While the zoom animation runs, the cheapest settings are used (nearest neighbour, no sharpening); the final
            // frame, drawn when it stops, has the full quality.
            bool moving = anim.Enabled;
            bool sharpNow = sharpen && !moving;

            // sharpening needs one extra pixel around the area so its edges match what a full repaint would show
            Rectangle f = sharpNow ? Rectangle.Intersect(Rectangle.Inflate(r, 1, 1), vis) : r;
            int stride = f.Width * 4;
            bufA.Ensure(stride * f.Height);

            float stepX = kx / zoom, stepY = ky / zoom;
            Scaler.Scale(fast, (f.X - left) * stepX, (f.Y - top) * stepY, stepX, stepY,
                         bufA.Ptr, f.Width, f.Height, stride, zoom > 1f || moving, img.HasAlpha, Theme.Canvas.ToArgb());

            // the picture is handed to GDI+ as a tightly packed bitmap of exactly the area being repainted
            IntPtr result = bufA.Ptr;
            int frameStride = stride;
            long offset = (long)(r.Y - f.Y) * stride + (long)(r.X - f.X) * 4;
            if (sharpNow && f.Width >= 3 && f.Height >= 3)
            {
                frameStride = r.Width * 4;
                bufB.Ensure(frameStride * r.Height);
                Filters.SharpenInto(bufA.Ptr, stride, f.Width, f.Height, bufB.Ptr, r.X - f.X, r.Y - f.Y, r.Width, r.Height, SharpenAmount);
                result = bufB.Ptr;
                offset = 0;
            }

            IntPtr origin = new IntPtr(result.ToInt64() + offset);
            using (Bitmap frame = new Bitmap(r.Width, r.Height, frameStride, PixelFormat.Format32bppPArgb, origin))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.None;
                g.DrawImage(frame, r, 0, 0, r.Width, r.Height, GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
            }
        }

        // Fast path: only the visible part is drawn, from the right mip level, with cheap interpolation.
        void DrawFast(Graphics g)
        {
            float left = Width / 2f - center.X * zoom;
            float top = Height / 2f - center.Y * zoom;
            RectangleF dest = new RectangleF(left, top, img.Width * zoom, img.Height * zoom);
            RectangleF vis = RectangleF.Intersect(dest, new RectangleF(0, 0, Width, Height));
            if (vis.Width <= 0 || vis.Height <= 0) return;

            float kx, ky;
            Image src = PickLevel(out kx, out ky);
            Setup(g, ModeFor(src, kx));
            g.DrawImage(src, Rectangle.Round(vis),
                        (vis.Left - left) / zoom * kx, (vis.Top - top) / zoom * ky,
                        vis.Width / zoom * kx, vis.Height / zoom * ky, GraphicsUnit.Pixel);
        }

        void DrawInfo(Graphics g)
        {
            string t = InfoPrefix + "   " + Percent + "%   " + lastDrawMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms";
            Size ts = TextRenderer.MeasureText(g, t, Font, Size.Empty, TextFormatFlags.NoPrefix);
            Rectangle r = new Rectangle(Theme.S(14), Theme.S(12), ts.Width + Theme.S(18), ts.Height + Theme.S(10));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(165, 0, 0, 0)))
            {
                if (Theme.Win11) { using (GraphicsPath gp = RoundRect(r, Theme.S(8))) g.FillPath(b, gp); }
                else g.FillRectangle(b, r);
            }
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, t, Font, r, Color.FromArgb(225, 225, 225),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // ------------------------------------------------------ control bar
        //
        // Windows 11 style: a floating, rounded bar with rounded hover cells.
        // Windows 10 style: a full-width flat bar with square hover cells.
        // Icons come from Segoe Fluent Icons / Segoe MDL2 Assets; if neither font exists they are drawn as vectors.

        static GraphicsPath RoundRect(Rectangle r, int radius) { return Theme.RoundRect(r, radius); }

        string iconFamily;
        bool iconTried;
        Font iconFont;
        float iconFontPx;

        /// <summary>Called when the style changes so the icon font is picked again.</summary>
        public void RestyleBar()
        {
            layoutW = -1;
            iconTried = false;
            iconFamily = null;
            if (iconFont != null) { iconFont.Dispose(); iconFont = null; }
            Invalidate();
        }

        Font GetIconFont(float px)
        {
            if (!iconTried)
            {
                iconTried = true;
                string[] names = { Theme.Win11 ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", "Segoe MDL2 Assets", "Segoe Fluent Icons" };
                try
                {
                    // look the family up in the installed list; constructing a FontFamily can silently substitute another font
                    using (System.Drawing.Text.InstalledFontCollection fc = new System.Drawing.Text.InstalledFontCollection())
                    {
                        foreach (string n in names)
                        {
                            foreach (FontFamily ff in fc.Families)
                                if (string.Equals(ff.Name, n, StringComparison.OrdinalIgnoreCase)) { iconFamily = ff.Name; break; }
                            if (iconFamily != null) break;
                        }
                    }
                }
                catch (Exception) { iconFamily = null; }
            }
            if (iconFamily == null) return null;
            if (iconFont == null || Math.Abs(iconFontPx - px) > 0.1f)
            {
                if (iconFont != null) iconFont.Dispose();
                iconFont = new Font(iconFamily, px, FontStyle.Regular, GraphicsUnit.Pixel);
                iconFontPx = px;
            }
            return iconFont;
        }

        static string GlyphFor(string id, bool state)
        {
            switch (id)
            {
                case "prev": return "\uE76B";                       // ChevronLeft
                case "next": return "\uE76C";                       // ChevronRight
                case "slide": return state ? "\uE769" : "\uE768";   // Pause / Play
                case "rotl": case "rotr": return "\uE14A";          // Rotate (mirrored for "left")
                case "delete": return "\uE74D";                     // Delete
            }
            return "";
        }

        readonly List<Rectangle> containers = new List<Rectangle>();
        int layoutW = -1, layoutH = -1;
        UiStyle layoutStyle;

        // Layout: sharpen bottom-left, [previous | slideshow | next | rotate left | rotate right] in the middle, delete bottom-right.
        void LayoutPill()
        {
            if (pill.Count > 0 && layoutW == Width && layoutH == Height && layoutStyle == Theme.Style) return;
            layoutW = Width; layoutH = Height; layoutStyle = Theme.Style;

            pill.Clear();
            containers.Clear();
            bool w11 = Theme.Win11;
            int bw = Theme.S(w11 ? 42 : 48), sp = Theme.S(w11 ? 14 : 16), h = Theme.S(w11 ? 48 : 54);
            string[] ids = { "prev", "slide", "next", "sep", "rotl", "rotr" };
            int[] w = new int[ids.Length];
            int total = 0;
            for (int i = 0; i < ids.Length; i++) { w[i] = ids[i] == "sep" ? sp : bw; total += w[i]; }

            int pad = w11 ? Theme.S(8) : 0;
            int y = w11 ? Height - h - Theme.S(22) : Height - h;
            int margin = Theme.S(22);

            Rectangle leftCell, rightCell;
            if (w11)
            {
                pillRect = new Rectangle((Width - total - 2 * pad) / 2, y, total + 2 * pad, h);
                Rectangle left = new Rectangle(margin, y, bw + 2 * pad, h);
                Rectangle right = new Rectangle(Width - margin - (bw + 2 * pad), y, bw + 2 * pad, h);
                leftCell = new Rectangle(left.X + pad, y, bw, h);
                rightCell = new Rectangle(right.X + pad, y, bw, h);
                containers.Add(pillRect);
                containers.Add(left);
                containers.Add(right);
            }
            else
            {
                pillRect = new Rectangle(0, y, Width, h);
                leftCell = new Rectangle(Theme.S(8), y, bw, h);
                rightCell = new Rectangle(Width - Theme.S(8) - bw, y, bw, h);
                containers.Add(pillRect);
            }

            PillButton sharp = new PillButton(); sharp.Id = "sharp"; sharp.Rect = leftCell; pill.Add(sharp);
            int x = (Width - total) / 2;
            for (int i = 0; i < ids.Length; i++)
            {
                PillButton b = new PillButton();
                b.Id = ids[i];
                b.Rect = new Rectangle(x, y, w[i], h);
                pill.Add(b);
                x += w[i];
            }
            PillButton del = new PillButton(); del.Id = "delete"; del.Rect = rightCell; pill.Add(del);
        }

        int HitBtn(Point p)
        {
            if (!chromeVisible) return -1;
            LayoutPill();
            for (int i = 0; i < pill.Count; i++)
                if (pill[i].Id != "sep" && pill[i].Rect.Contains(p)) return i;
            return -1;
        }

        bool EnabledBtn(string id)
        {
            switch (id)
            {
                case "prev": case "next": case "slide": return img != null && CanNavigate;
                case "rotl": case "rotr": return img != null && !img.Animated;
                default: return img != null;   // sharpen, delete
            }
        }

        string TipText(string id)
        {
            switch (id)
            {
                case "sharp": return L.T("Sharpen");
                case "prev": return L.T("Previous");
                case "slide": return SlideshowOn ? L.T("Stop slideshow") : L.T("Slideshow");
                case "next": return L.T("Next");
                case "rotl": return L.T("Rotate left");
                case "rotr": return L.T("Rotate right");
                case "delete": return L.T("Delete");
            }
            return "";
        }

        void DrawPill(Graphics g)
        {
            LayoutPill();
            bool w11 = Theme.Win11;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (w11)
            {
                foreach (Rectangle c in containers)
                    using (GraphicsPath gp = RoundRect(c, Theme.S(12)))
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(244, 44, 44, 44))) g.FillPath(b, gp);
                        using (Pen p = new Pen(Color.FromArgb(40, 255, 255, 255))) g.DrawPath(p, gp);
                    }
            }
            else
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(238, 31, 31, 31))) g.FillRectangle(b, pillRect);
                using (Pen p = new Pen(Color.FromArgb(34, 255, 255, 255)))
                    g.DrawLine(p, pillRect.Left, pillRect.Top, pillRect.Right, pillRect.Top);
            }

            float px = Theme.S(w11 ? 16 : 18);
            Color dimIcon = Color.FromArgb(95, 255, 255, 255);

            for (int i = 0; i < pill.Count; i++)
            {
                PillButton b = pill[i];
                bool en = EnabledBtn(b.Id);
                bool hot = en && (i == hotBtn || i == downBtn);

                if (b.Id == "sep")
                {
                    using (Pen p = new Pen(Color.FromArgb(48, 255, 255, 255)))
                        g.DrawLine(p, b.Rect.X + b.Rect.Width / 2, b.Rect.Y + Theme.S(14), b.Rect.X + b.Rect.Width / 2, b.Rect.Bottom - Theme.S(14));
                    continue;
                }

                if (hot)
                {
                    int a = i == downBtn ? 14 : 28;
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                    {
                        if (w11)
                        {
                            Rectangle hr = Rectangle.Inflate(b.Rect, -Theme.S(2), -Theme.S(6));
                            using (GraphicsPath gp = RoundRect(hr, Theme.S(6))) g.FillPath(br, gp);
                        }
                        else g.FillRectangle(br, b.Rect);
                    }
                }

                bool active = (b.Id == "slide" && SlideshowOn) || (b.Id == "sharp" && sharpen);
                Color col = !en ? dimIcon : ((b.Id == "slide" || active) ? Theme.AccentText : Theme.Fore);
                bool state = b.Id == "slide" && SlideshowOn;

                if (b.Id == "sharp") DrawSharpIcon(g, b.Rect, col, sharpen);
                else if (GetIconFont(px) != null) DrawGlyph(g, GlyphFor(b.Id, state), b.Rect, col, px, b.Id == "rotl");
                else DrawVectorIcon(g, b.Id, b.Rect, col, state);

                if (active)
                {
                    using (SolidBrush br = new SolidBrush(Theme.Accent))
                    {
                        if (w11)
                        {
                            Rectangle ind = new Rectangle(b.Rect.X + b.Rect.Width / 2 - Theme.S(7), pillRect.Bottom - Theme.S(8), Theme.S(14), Theme.S(3));
                            using (GraphicsPath gp = RoundRect(ind, Theme.S(2))) g.FillPath(br, gp);
                        }
                        else g.FillRectangle(br, b.Rect.X + Theme.S(8), pillRect.Bottom - Theme.S(3), b.Rect.Width - Theme.S(16), Theme.S(3));
                    }
                }
            }

            if (hotBtn >= 0 && hotBtn < pill.Count && EnabledBtn(pill[hotBtn].Id)) DrawTip(g, pill[hotBtn]);
            g.SmoothingMode = SmoothingMode.Default;
        }

        static PointF[] Star(float cx, float cy, float outer, float inner)
        {
            PointF[] pts = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 4;
                float rr = (i % 2 == 0) ? outer : inner;
                pts[i] = new PointF(cx + (float)(rr * Math.Cos(a)), cy + (float)(rr * Math.Sin(a)));
            }
            return pts;
        }

        /// <summary>"Sharpen" icon: a sparkle. Outlined when off, filled in the accent colour when on.</summary>
        void DrawSharpIcon(Graphics g, Rectangle r, Color col, bool on)
        {
            float u = Theme.S(100) / 100f;
            float cx = r.X + r.Width / 2f - 1.5f * u, cy = r.Y + r.Height / 2f + 1.5f * u;
            PointF[] big = Star(cx, cy, 8.5f * u, 2.4f * u);
            PointF[] small = Star(cx + 7f * u, cy - 7.5f * u, 4.2f * u, 1.2f * u);
            using (SolidBrush b = new SolidBrush(col))
            using (Pen p = new Pen(col, 1.5f * u))
            {
                p.LineJoin = LineJoin.Round;
                if (on) { g.FillPolygon(b, big); g.FillPolygon(b, small); }
                else { g.DrawPolygon(p, big); g.DrawPolygon(p, small); }
            }
        }

        void DrawGlyph(Graphics g, string glyph, Rectangle r, Color c, float px, bool mirror)
        {
            Font f = GetIconFont(px);
            if (f == null || glyph.Length == 0) return;
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                GraphicsState st = g.Save();
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if (mirror)
                {
                    float mx = r.X + r.Width / 2f;
                    g.TranslateTransform(mx, 0);
                    g.ScaleTransform(-1f, 1f);
                    g.TranslateTransform(-mx, 0);
                }
                g.DrawString(glyph, f, b, r, sf);
                g.Restore(st);
            }
        }

        void DrawTip(Graphics g, PillButton b)
        {
            string t = TipText(b.Id);
            if (t.Length == 0) return;
            Size ts = TextRenderer.MeasureText(g, t, Font, Size.Empty, TextFormatFlags.NoPrefix);
            Rectangle r = new Rectangle(0, 0, ts.Width + Theme.S(18), ts.Height + Theme.S(10));
            r.X = Math.Max(4, Math.Min(Width - r.Width - 4, b.Rect.X + b.Rect.Width / 2 - r.Width / 2));
            r.Y = pillRect.Top - r.Height - Theme.S(8);
            using (SolidBrush br = new SolidBrush(Color.FromArgb(244, 36, 36, 36)))
            using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255)))
            {
                if (Theme.Win11)
                {
                    using (GraphicsPath gp = RoundRect(r, Theme.S(5))) { g.FillPath(br, gp); g.DrawPath(p, gp); }
                }
                else { g.FillRectangle(br, r); g.DrawRectangle(p, r); }
            }
            TextRenderer.DrawText(g, t, Font, r, Theme.Fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // vector fallback when no icon font is installed
        void DrawVectorIcon(Graphics g, string id, Rectangle r, Color col, bool state)
        {
            float u = Theme.S(100) / 100f;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen p = new Pen(col, 1.8f * u))
            using (SolidBrush b = new SolidBrush(col))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (id)
                {
                    case "zoom":
                        g.DrawEllipse(p, cx - 6 * u, cy - 7.5f * u, 12 * u, 12 * u);
                        g.DrawLine(p, cx + 4 * u, cy + 3.5f * u, cx + 8.5f * u, cy + 8 * u);
                        break;
                    case "fit":
                        g.DrawRectangle(p, cx - 7 * u, cy - 5.5f * u, 14 * u, 11 * u);
                        break;
                    case "prev":
                        g.DrawLines(p, new PointF[] { new PointF(cx + 3 * u, cy - 7 * u), new PointF(cx - 3 * u, cy), new PointF(cx + 3 * u, cy + 7 * u) });
                        break;
                    case "next":
                        g.DrawLines(p, new PointF[] { new PointF(cx - 3 * u, cy - 7 * u), new PointF(cx + 3 * u, cy), new PointF(cx - 3 * u, cy + 7 * u) });
                        break;
                    case "slide":
                        if (state)
                        {
                            g.FillRectangle(b, cx - 5 * u, cy - 7 * u, 3.5f * u, 14 * u);
                            g.FillRectangle(b, cx + 1.5f * u, cy - 7 * u, 3.5f * u, 14 * u);
                        }
                        else g.FillPolygon(b, new PointF[] { new PointF(cx - 4 * u, cy - 8 * u), new PointF(cx - 4 * u, cy + 8 * u), new PointF(cx + 8 * u, cy) });
                        break;
                    case "rotl":
                    case "rotr":
                    {
                        GraphicsState st = g.Save();
                        g.TranslateTransform(cx, cy);
                        if (id == "rotl") g.ScaleTransform(-1f, 1f);
                        float rad = 7 * u;
                        g.DrawArc(p, -rad, -rad, rad * 2, rad * 2, -60f, 300f);
                        double th = 240.0 * Math.PI / 180.0;
                        float ex = (float)(rad * Math.Cos(th)), ey = (float)(rad * Math.Sin(th));
                        float nx = (float)Math.Cos(th), ny = (float)Math.Sin(th), tx = -ny, ty = nx;
                        g.FillPolygon(b, new PointF[] {
                            new PointF(ex + tx * 5f * u, ey + ty * 5f * u),
                            new PointF(ex + nx * 3.8f * u, ey + ny * 3.8f * u),
                            new PointF(ex - nx * 3.8f * u, ey - ny * 3.8f * u) });
                        g.Restore(st);
                        break;
                    }
                    case "delete":
                        g.DrawRectangle(p, cx - 5 * u, cy - 4 * u, 10 * u, 12 * u);
                        g.DrawLine(p, cx - 7 * u, cy - 6.5f * u, cx + 7 * u, cy - 6.5f * u);
                        break;
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { idle.Dispose(); anim.Dispose(); bufA.Dispose(); bufB.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
