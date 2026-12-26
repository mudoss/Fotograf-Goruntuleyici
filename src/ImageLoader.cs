using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace FotografGoruntuleyici
{
    internal sealed class LoadedImage : IDisposable
    {
        public Image Img;
        public MemoryStream Stream;      // GDI+ needs the stream to stay open for the image's lifetime
        public bool Animated;
        public bool HasAlpha;          // transparent pixels: must be composited over the background
        public long FileSize;
        /// <summary>Half, quarter, eighth ... size copies (index 0 = 1/2). Zooming out draws from these instead of the full photo.</summary>
        public Bitmap[] Mips;
        readonly List<RotateFlipType> rotations = new List<RotateFlipType>();
        public int Width { get { return Img.Width; } }
        public int Height { get { return Img.Height; } }

        /// <summary>Rotates / flips the picture and its mip levels together.</summary>
        public void Rotate(RotateFlipType t)
        {
            Img = ImageLoader.Turn(Img, t);
            rotations.Add(t);
            if (Mips != null) TurnMips(Mips, t);
        }

        static void TurnMips(Bitmap[] mips, RotateFlipType t)
        {
            for (int i = 0; i < mips.Length; i++) mips[i] = (Bitmap)ImageLoader.Turn(mips[i], t);
        }

        public void Dispose()
        {
            if (Mips != null) { foreach (Bitmap m in Mips) m.Dispose(); Mips = null; }
            if (Img != null) { Img.Dispose(); Img = null; }
            if (Stream != null) { Stream.Dispose(); Stream = null; }
        }
    }

    internal static class ImageLoader
    {
        public static readonly string[] Extensions = {
            ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".dib", ".gif", ".tif", ".tiff",
            ".ico", ".webp", ".heic", ".heif", ".avif"
        };

        // formats GDI+ cannot decode: go straight to the Windows Imaging Component
        static readonly string[] WicOnly = { ".webp", ".heic", ".heif", ".avif" };

        public static bool IsImage(string path)
        {
            return Array.IndexOf(Extensions, Path.GetExtension(path).ToLowerInvariant()) >= 0;
        }

        public static string OpenFilter()
        {
            string all = "";
            foreach (string e in Extensions) all += (all.Length > 0 ? ";" : "") + "*" + e;
            return L.T("Images") + "|" + all + "|" + L.T("All files") + "|*.*";
        }

        public static LoadedImage Load(string path)
        {
            byte[] data;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                data = new byte[fs.Length];
                int off = 0;
                while (off < data.Length)
                {
                    int n = fs.Read(data, off, data.Length - off);
                    if (n <= 0) break;
                    off += n;
                }
            }

            LoadedImage li = new LoadedImage();
            li.FileSize = data.Length;
            string ext = Path.GetExtension(path).ToLowerInvariant();

            if (Array.IndexOf(WicOnly, ext) < 0)
            {
                MemoryStream ms = new MemoryStream(data);
                try
                {
                    Image img = Image.FromStream(ms, true, true);
                    li.Animated = ImageAnimator.CanAnimate(img);
                    li.HasAlpha = Image.IsAlphaPixelFormat(img.PixelFormat) || (img.Flags & (int)ImageFlags.HasAlpha) != 0;
                    if (li.Animated)
                    {
                        li.Img = img;
                        li.Stream = ms;
                        return li;
                    }

                    // GDI+ keeps JPEG/PNG data compressed and may decode again on every draw. Copying it once into a
                    // premultiplied 32-bit bitmap makes every later draw (pan, zoom) a plain memory blit.
                    int orient = ReadOrientation(img);
                    Bitmap fast = ToFast(img);
                    if (fast != null)
                    {
                        img.Dispose();
                        ms.Dispose();
                        li.Img = fast;
                        li.Stream = null;
                        fast = (Bitmap)ApplyOrientation(fast, orient);
                        li.Img = fast;
                        // Build the smaller copies during loading so the first paint is already smooth (no shimmer,
                    // no sharpness transition). Few levels keep the build fast.
                    Bitmap mipSrc = CopyForMips(fast);
                    if (mipSrc != null)
                    {
                        try { li.Mips = BuildMips(mipSrc); } catch (Exception) { }
                        try { mipSrc.Dispose(); } catch (Exception) { }
                    }

                    }
                    else   // huge image: keep the original to save memory
                    {
                        li.Img = img;
                        li.Stream = ms;
                        li.Img = ApplyOrientation(img, orient);
                    }
                    return li;
                }
                catch (Exception)
                {
                    ms.Dispose();   // fall through to WIC
                }
            }

            Bitmap wic = LoadWic(path);
            Bitmap wicFast = ToFast(wic);
            if (wicFast != null) { wic.Dispose(); wic = wicFast; }
            li.HasAlpha = true;   // decoded as BGRA
            li.Img = wic;
            li.Stream = null;
            li.Animated = false;
            // Build the smaller copies during loading so the first paint is already smooth (no shimmer,
            // no sharpness transition). Few levels keep the build fast.
            Bitmap mipSrc2 = (wic.PixelFormat == PixelFormat.Format32bppPArgb) ? CopyForMips(wic) : null;
            if (mipSrc2 != null)
            {
                try { li.Mips = BuildMips(mipSrc2); } catch (Exception) { }
                try { mipSrc2.Dispose(); } catch (Exception) { }
            }
            return li;
        }

        /// <summary>Copies an image into a 32bpp premultiplied bitmap (the fastest format for GDI+ to draw); null if it would be too large.</summary>
        static Bitmap ToFast(Image src)
        {
            int w = src.Width, h = src.Height;
            if ((long)w * h > 90000000L) return null;   // > ~360 MB as 32bpp
            try
            {
                Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                }
                return b;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Builds smaller copies for zooming out (only for big photos). The steps are about 1/1.41 apart (1/2 apart for very
        /// large photos to save memory), so a copy is always close to the size being shown and drawing stays cheap.
        /// Done on the loading thread, so the UI never waits for it.
        /// </summary>
        internal static Bitmap CopyForMips(Bitmap src)
        {
            long px = (long)src.Width * src.Height;
            if (px < 300000L || px > 60000000L) return null;
            try { return Filters.Copy(src); }
            catch (Exception) { return null; }
        }

        internal static Bitmap[] BuildMips(Bitmap src)
        {
            long px = (long)src.Width * src.Height;
            if (px < 300000L) return null;
            bool fine = px <= 40000000L;
            List<Bitmap> levels = new List<Bitmap>();   // levels[k-1] has scale 2^(-k/2)
            try
            {
                Bitmap[] byStep = new Bitmap[64];       // byStep[k] = scale 2^(-k/2); byStep[0] = the original
                byStep[0] = src;
                for (int k = 1; k < 40; k++)
                {
                    if (!fine && (k % 2) == 1) continue;
                    double sc = Math.Pow(2.0, -k / 2.0);
                    int w = (int)Math.Round(src.Width * sc), h = (int)Math.Round(src.Height * sc);
                    if (w < 1024 || h < 1024) break;
                    Bitmap from = fine ? byStep[k - 1] : byStep[k - 2];   // build from the previous (slightly larger) level
                    if (from == null) from = src;
                    Bitmap m = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(m))
                    {
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(from, new Rectangle(0, 0, w, h), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel);
                    }
                    byStep[k] = m;
                    levels.Add(m);
                }
            }
            catch (Exception) { }
            return levels.Count > 0 ? levels.ToArray() : null;
        }

        static int ReadOrientation(Image img)
        {
            try
            {
                if (Array.IndexOf(img.PropertyIdList, 0x0112) < 0) return 1;
                PropertyItem pi = img.GetPropertyItem(0x0112);
                return BitConverter.ToInt16(pi.Value, 0);
            }
            catch { return 1; }
        }

        /// <summary>Applies the EXIF orientation. 32bpp bitmaps are rotated by our own routine; anything else through GDI+.</summary>
        static Image ApplyOrientation(Image img, int o)
        {
            RotateFlipType t;
            switch (o)
            {
                case 2: t = RotateFlipType.RotateNoneFlipX; break;
                case 3: t = RotateFlipType.Rotate180FlipNone; break;
                case 4: t = RotateFlipType.Rotate180FlipX; break;
                case 5: t = RotateFlipType.Rotate90FlipX; break;
                case 6: t = RotateFlipType.Rotate90FlipNone; break;
                case 7: t = RotateFlipType.Rotate270FlipX; break;
                case 8: t = RotateFlipType.Rotate270FlipNone; break;
                default: return img;
            }
            return Turn(img, t);
        }

        internal static Image Turn(Image img, RotateFlipType t)
        {
            Bitmap bmp = img as Bitmap;
            try
            {
                if (bmp != null && (bmp.PixelFormat == PixelFormat.Format32bppPArgb || bmp.PixelFormat == PixelFormat.Format32bppArgb))
                {
                    Bitmap r = Filters.RotateFlip(bmp, t);
                    bmp.Dispose();
                    return r;
                }
                img.RotateFlip(t);
            }
            catch { }
            return img;
        }

        /// <summary>
        /// Decodes through WPF's BitmapDecoder (= Windows Imaging Component), which handles WebP, HEIC, AVIF, ...
        /// when the matching codec is installed. Loaded by reflection so the app has no hard WPF dependency.
        /// </summary>
        static Bitmap LoadWic(string path)
        {
            Assembly core = Assembly.Load("PresentationCore, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35");
            Type tDecoder = core.GetType("System.Windows.Media.Imaging.BitmapDecoder", true);
            Type tOpts = core.GetType("System.Windows.Media.Imaging.BitmapCreateOptions", true);
            Type tCache = core.GetType("System.Windows.Media.Imaging.BitmapCacheOption", true);
            Type tFormats = core.GetType("System.Windows.Media.PixelFormats", true);
            Type tConv = core.GetType("System.Windows.Media.Imaging.FormatConvertedBitmap", true);

            object opts = Enum.Parse(tOpts, "PreservePixelFormat");
            object cache = Enum.Parse(tCache, "OnLoad");
            object decoder = tDecoder.InvokeMember("Create",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.InvokeMethod, null, null,
                new object[] { new Uri(path), opts, cache });

            dynamic frames = ((dynamic)decoder).Frames;
            object frame = frames[0];
            object bgra = tFormats.GetProperty("Bgra32", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);
            object conv = Activator.CreateInstance(tConv, new object[] { frame, bgra, null, 0.0 });

            dynamic c = conv;
            int w = c.PixelWidth;
            int h = c.PixelHeight;
            int stride = w * 4;
            byte[] buf = new byte[stride * h];
            c.CopyPixels(buf, stride, 0);

            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(buf, y * stride, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), stride);
            }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }
    }
}
