using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MacroTouch.Ui
{
    // Two-pass box blur over a 32-bit bitmap. Used once per resize to build
    // the frosted backdrop the cards show over a background image.
    public static class Blur
    {
        public static Bitmap Box(Bitmap src, int radius)
        {
            int w = src.Width, h = src.Height;
            var rect = new Rectangle(0, 0, w, h);
            var px = new int[w * h];

            var sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(sd.Scan0, px, 0, px.Length);
            src.UnlockBits(sd);

            var tmp = new int[w * h];
            Pass(px, tmp, w, h, radius, true);
            Pass(tmp, px, w, h, radius, false);

            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, dd.Scan0, px.Length);
            dst.UnlockBits(dd);
            return dst;
        }

        private static void Pass(int[] src, int[] dst, int w, int h, int r, bool horizontal)
        {
            int outer = horizontal ? h : w;
            int inner = horizontal ? w : h;
            for (int o = 0; o < outer; o++)
            {
                int sa = 0, sr = 0, sg = 0, sb = 0, count = 0;
                for (int i = -r; i <= r; i++)
                {
                    int idx = Clamp(i, inner);
                    int c = Get(src, w, o, idx, horizontal);
                    sa += (c >> 24) & 255; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255;
                    count++;
                }
                for (int i = 0; i < inner; i++)
                {
                    Set(dst, w, o, i, horizontal, (sa / count << 24) | (sr / count << 16) | (sg / count << 8) | (sb / count));
                    int cOut = Get(src, w, o, Clamp(i - r, inner), horizontal);
                    int cIn = Get(src, w, o, Clamp(i + r + 1, inner), horizontal);
                    sa += ((cIn >> 24) & 255) - ((cOut >> 24) & 255);
                    sr += ((cIn >> 16) & 255) - ((cOut >> 16) & 255);
                    sg += ((cIn >> 8) & 255) - ((cOut >> 8) & 255);
                    sb += (cIn & 255) - (cOut & 255);
                }
            }
        }

        private static int Clamp(int i, int n) { return i < 0 ? 0 : i >= n ? n - 1 : i; }
        private static int Get(int[] a, int w, int o, int i, bool horizontal) { return horizontal ? a[o * w + i] : a[i * w + o]; }
        private static void Set(int[] a, int w, int o, int i, bool horizontal, int v) { if (horizontal) a[o * w + i] = v; else a[i * w + o] = v; }
    }
}
