using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace FotografGoruntuleyici
{
    /// <summary>
    /// Parallel loop for the UI thread. Task/Parallel waits on an STA thread pump window messages, which let a pending WM_PAINT run in
    /// the middle of a loop that holds a locked bitmap (the second LockBits then fails with "bitmap region is already locked").
    /// This version has the calling thread take part in the work and then spin-wait, so no message is dispatched until it is done.
    /// </summary>
    internal static class Par
    {
        /// <summary>Number of threads used (the calling thread plus helpers). Tests may raise it to exercise the threaded path.</summary>
        public static int Workers = Environment.ProcessorCount;

        public static void For(int from, int to, Action<int> body)
        {
            For(to - from, delegate (int i) { body(from + i); });
        }

        public static void For(int n, Action<int> body)
        {
            if (n <= 0) return;
            int helpers = Math.Min(Workers, n) - 1;
            if (helpers <= 0)
            {
                for (int i = 0; i < n; i++) body(i);
                return;
            }

            int chunk = Math.Max(1, n / ((helpers + 1) * 8));
            int next = 0;          // start of the next unclaimed chunk
            int active = 0;        // helpers currently inside the loop
            bool closed = false;   // set by the caller once it has finished; late helpers then do nothing
            Exception error = null;

            Action run = delegate
            {
                try
                {
                    while (error == null)
                    {
                        int start = System.Threading.Interlocked.Add(ref next, chunk) - chunk;
                        if (start >= n) break;
                        int end = Math.Min(n, start + chunk);
                        for (int i = start; i < end; i++) body(i);
                    }
                }
                catch (Exception ex)
                {
                    if (error == null) error = ex;
                }
            };

            for (int h = 0; h < helpers; h++)
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    System.Threading.Interlocked.Increment(ref active);
                    try
                    {
                        if (!System.Threading.Volatile.Read(ref closed)) run();
                    }
                    finally
                    {
                        System.Threading.Interlocked.Decrement(ref active);
                    }
                });
            }

            run();                                              // the caller works too
            System.Threading.Volatile.Write(ref closed, true);  // helpers that have not started yet will skip the loop
            while (System.Threading.Volatile.Read(ref active) > 0) System.Threading.Thread.Yield();   // never a pumping wait
            if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();   // same type as in the sequential path
        }
    }

    internal static class Filters
    {
        /// <summary>
        /// Sharpen (like the K-Lite / MPC "Sharpen" shader): out = c + amount * (c - average of the 4 neighbours).
        /// Works in place on a 32bpp ARGB bitmap; the alpha channel is left untouched.
        /// </summary>
        public static void Sharpen(Bitmap bmp, float amount)
        {
            int w = bmp.Width, h = bmp.Height;
            if (w < 3 || h < 3) return;

            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] src = new byte[stride * h];
                Marshal.Copy(bd.Scan0, src, 0, src.Length);
                byte[] dst = (byte[])src.Clone();

                int a = (int)Math.Round(amount * 256f);   // 8-bit fixed point
                int c = 256 + 4 * a;

                Par.For(1, h - 1, delegate (int y)
                {
                    int row = y * stride;
                    for (int x = 1; x < w - 1; x++)
                    {
                        int i = row + x * 4;
                        for (int ch = 0; ch < 3; ch++)
                        {
                            int j = i + ch;
                            int v = (src[j] * c - (src[j - 4] + src[j + 4] + src[j - stride] + src[j + stride]) * a) >> 8;
                            dst[j] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v));
                        }
                    }
                });

                Marshal.Copy(dst, 0, bd.Scan0, dst.Length);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        /// <summary>
        /// Rotates and/or mirrors a 32bpp bitmap and returns a new bitmap (the source is not touched).
        /// Same meaning as <see cref="Image.RotateFlip"/>: rotate clockwise first, then flip horizontally for the "FlipX" variants.
        /// Done by hand so it is fast and behaves identically everywhere.
        /// </summary>
        /// <summary>Copies a 32bpp bitmap pixel by pixel into a new, completely independent bitmap.</summary>
        public static unsafe Bitmap Copy(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            Bitmap dst = new Bitmap(w, h, src.PixelFormat);
            BitmapData sd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, src.PixelFormat);
            BitmapData dd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, src.PixelFormat);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    byte* s = (byte*)sd.Scan0.ToPointer() + (long)y * sd.Stride;
                    byte* d = (byte*)dd.Scan0.ToPointer() + (long)y * dd.Stride;
                    Buffer.MemoryCopy(s, d, (long)w * 4, (long)w * 4);
                }
            }
            finally
            {
                src.UnlockBits(sd);
                dst.UnlockBits(dd);
            }
            return dst;
        }

        public static unsafe Bitmap RotateFlip(Bitmap src, RotateFlipType t)
        {
            int v = (int)t;
            int rot = v & 3;
            bool flip = (v & 4) != 0;
            int w = src.Width, h = src.Height;
            int rw = (rot & 1) == 1 ? h : w;
            int rh = (rot & 1) == 1 ? w : h;

            Bitmap dst = new Bitmap(rw, rh, src.PixelFormat);
            BitmapData sd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, src.PixelFormat);
            BitmapData dd = dst.LockBits(new Rectangle(0, 0, rw, rh), ImageLockMode.WriteOnly, src.PixelFormat);
            try
            {
                byte* sBase = (byte*)sd.Scan0.ToPointer();
                byte* dBase = (byte*)dd.Scan0.ToPointer();
                int sStride = sd.Stride, dStride = dd.Stride;
                long sp = (long)sBase, dp = (long)dBase;

                Par.For(0, rh, delegate (int dy)
                {
                    int* drow = (int*)(dp + (long)dy * dStride);
                    for (int dx = 0; dx < rw; dx++)
                    {
                        int ux = flip ? rw - 1 - dx : dx;
                        int sx, sy;
                        switch (rot)
                        {
                            case 1: sx = dy; sy = h - 1 - ux; break;
                            case 2: sx = w - 1 - ux; sy = h - 1 - dy; break;
                            case 3: sx = w - 1 - dy; sy = ux; break;
                            default: sx = ux; sy = dy; break;
                        }
                        drow[dx] = *(int*)(sp + (long)sy * sStride + (long)sx * 4);
                    }
                });
            }
            finally
            {
                src.UnlockBits(sd);
                dst.UnlockBits(dd);
            }
            if (src.HorizontalResolution > 0 && src.VerticalResolution > 0)
            {
                try { dst.SetResolution(src.HorizontalResolution, src.VerticalResolution); } catch (ArgumentException) { }
            }
            return dst;
        }

        /// <summary>
        /// Sharpens part of a premultiplied 32bpp buffer. src is fw x fh pixels (row length sStride bytes); the output is the
        /// rw x rh rectangle starting at (ox, oy) inside it, written tightly packed (row length rw * 4) into dst.
        /// Pixels on the outer edge of src have no neighbours and are copied unchanged; alpha is always copied.
        /// </summary>
        public static unsafe void SharpenInto(IntPtr srcPtr, int sStride, int fw, int fh,
                                              IntPtr dstPtr, int ox, int oy, int rw, int rh, float amount)
        {
            long sp = srcPtr.ToInt64(), dp = dstPtr.ToInt64();
            int a = (int)Math.Round(amount * 256f);
            int c = 256 + 4 * a;
            Par.For(0, rh, delegate (int j)
            {
                int y = j + oy;
                byte* s = (byte*)(sp + (long)y * sStride);
                byte* d = (byte*)(dp + (long)j * rw * 4);
                bool edgeRow = (y == 0 || y == fh - 1);
                for (int i = 0; i < rw; i++)
                {
                    int x = i + ox;
                    int o = x * 4;
                    byte* dd = d + i * 4;
                    if (edgeRow || x == 0 || x == fw - 1)
                    {
                        dd[0] = s[o]; dd[1] = s[o + 1]; dd[2] = s[o + 2]; dd[3] = s[o + 3];
                        continue;
                    }
                    for (int ch = 0; ch < 3; ch++)
                    {
                        int k = o + ch;
                        int v = (s[k] * c - (s[k - 4] + s[k + 4] + s[k - sStride] + s[k + sStride]) * a) >> 8;
                        dd[ch] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v));
                    }
                    dd[3] = s[o + 3];
                }
            });
        }
    }

    /// <summary>A reusable block of unmanaged memory for one rendered frame.</summary>
    internal sealed class FrameBuffer : IDisposable
    {
        IntPtr ptr;
        int capacity;
        public IntPtr Ptr { get { return ptr; } }

        public void Ensure(int bytes)
        {
            if (bytes <= capacity) return;
            Free();
            capacity = Math.Max(bytes, 1 << 20);
            ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(capacity);
        }

        void Free()
        {
            if (ptr != IntPtr.Zero) { System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr); ptr = IntPtr.Zero; capacity = 0; }
        }

        public void Dispose() { Free(); }
    }

    /// <summary>
    /// Our own resampler. It maps every output pixel to a source position and reads it directly (nearest neighbour or bilinear),
    /// on all CPU cores, so the cost depends only on the size of the output and not on how GDI+ chooses to scale an image.
    /// </summary>
    internal static class Scaler
    {
        static uint Lerp(uint a, uint b, int w)
        {
            uint iw = (uint)(256 - w), uw = (uint)w;
            uint rb = (((a & 0x00FF00FFu) * iw + (b & 0x00FF00FFu) * uw) >> 8) & 0x00FF00FFu;
            uint ag = (((a >> 8) & 0x00FF00FFu) * iw + ((b >> 8) & 0x00FF00FFu) * uw) & 0xFF00FF00u;
            return rb | ag;
        }

        // premultiplied pixel over an opaque background colour
        static uint Over(uint p, int bg)
        {
            uint a = p >> 24;
            if (a == 255) return p;
            int inv = 255 - (int)a;
            int r = (int)((p >> 16) & 255) + (((bg >> 16) & 255) * inv) / 255;
            int g = (int)((p >> 8) & 255) + (((bg >> 8) & 255) * inv) / 255;
            int b = (int)(p & 255) + ((bg & 255) * inv) / 255;
            if (r > 255) r = 255; if (g > 255) g = 255; if (b > 255) b = 255;
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        }

        /// <summary>
        /// Fills dst (dw x dh pixels, 32bpp) from a 32bpp premultiplied bitmap. Output pixel (i, j) samples the source at
        /// ((i + 0.5) * stepX + srcX0, (j + 0.5) * stepY + srcY0), i.e. the pixel centres line up like GDI+ with PixelOffsetMode.Half.
        /// </summary>
        public static unsafe void Scale(Bitmap src, float srcX0, float srcY0, float stepX, float stepY,
                                        IntPtr dst, int dw, int dh, int dstStride, bool nearest, bool hasAlpha, int bg)
        {
            int sw = src.Width, sh = src.Height;
            BitmapData sd = src.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                long sBase = sd.Scan0.ToInt64();
                int sStride = sd.Stride;
                long dBase = dst.ToInt64();
                float half = nearest ? 0f : 0.5f;

                int[] x0 = new int[dw], x1 = new int[dw], wx = new int[dw];
                for (int i = 0; i < dw; i++)
                {
                    float u = (i + 0.5f) * stepX + srcX0 - half;
                    if (nearest)
                    {
                        int xi = (int)Math.Floor(u);
                        if (xi < 0) xi = 0; else if (xi > sw - 1) xi = sw - 1;
                        x0[i] = xi; x1[i] = xi; wx[i] = 0;
                    }
                    else
                    {
                        if (u < 0f) u = 0f; else if (u > sw - 1) u = sw - 1;
                        int xi = (int)u;
                        x0[i] = xi; x1[i] = Math.Min(xi + 1, sw - 1); wx[i] = (int)((u - xi) * 256f);
                    }
                }

                Par.For(0, dh, delegate (int j)
                {
                    float v = (j + 0.5f) * stepY + srcY0 - half;
                    int y0, y1, wy;
                    if (nearest)
                    {
                        y0 = (int)Math.Floor(v);
                        if (y0 < 0) y0 = 0; else if (y0 > sh - 1) y0 = sh - 1;
                        y1 = y0; wy = 0;
                    }
                    else
                    {
                        if (v < 0f) v = 0f; else if (v > sh - 1) v = sh - 1;
                        y0 = (int)v; y1 = Math.Min(y0 + 1, sh - 1); wy = (int)((v - y0) * 256f);
                    }
                    uint* r0 = (uint*)(sBase + (long)y0 * sStride);
                    uint* r1 = (uint*)(sBase + (long)y1 * sStride);
                    uint* o = (uint*)(dBase + (long)j * dstStride);

                    if (nearest)
                    {
                        for (int i = 0; i < dw; i++)
                        {
                            uint p = r0[x0[i]];
                            o[i] = hasAlpha ? Over(p, bg) : (p | 0xFF000000u);
                        }
                    }
                    else
                    {
                        for (int i = 0; i < dw; i++)
                        {
                            uint top = Lerp(r0[x0[i]], r0[x1[i]], wx[i]);
                            uint p = top;
                            if (wy != 0 && y1 != y0) p = Lerp(top, Lerp(r1[x0[i]], r1[x1[i]], wx[i]), wy);
                            o[i] = hasAlpha ? Over(p, bg) : (p | 0xFF000000u);
                        }
                    }
                });
            }
            finally
            {
                src.UnlockBits(sd);
            }
        }
    }
}
