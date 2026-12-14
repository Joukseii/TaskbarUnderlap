// Scrolls saved full-page screenshots past the taskbar, offline, and measures flicker.
// Each frame moves the page a few pixels, like scrolling with the mouse wheel on a 143 Hz screen. The
// real RowCleaner and Steady run on every frame, just as in the extension. Flicker is a column that
// jumps to a clearly different color and jumps back within a quarter of a second.
//
// For each page it writes a picture over time: the raw edge on the left, what the extension draws on
// the right, one row per frame, top to bottom. Calm output is clean vertical bands; flicker is speckle.
//
// Build and run with tests\run-scroll-test.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

static class ScrollTest
{
    const int SampleRows = 6;      // as in the extension
    const int FrameMs = 7;         // 143 Hz
    const int Jump = 24;           // a change bigger than this (in red, green or blue) is visible
    const int Back = 12;           // within this of the old color counts as having gone back
    const int Window = 35;         // frames: about a quarter of a second

    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("ScrollTest <screenshots folder> <output folder> [pixels per frame]"); return 2; }
        string input = args[0], output = args[1];
        int step = args.Length > 2 ? int.Parse(args[2]) : 4;
        if (args.Length > 3) Steady.Hold = int.Parse(args[3]);
        Directory.CreateDirectory(output);
        foreach (string old in Directory.GetFiles(output, "*.png")) File.Delete(old);

        double allFlicker = 0, allChange = 0; int pages = 0;
        foreach (string file in Directory.GetFiles(input, "*.png").OrderBy(f => f))
        {
            int width, height;
            int[] pixels = Load(file, out width, out height);
            var cleaner = new RowCleaner(width);
            var steady = new Steady(width);
            var owner = new IntPtr[width];
            for (int x = 0; x < width; x++) owner[x] = new IntPtr(1);

            var raws = new List<int[]>();
            var outs = new List<int[]>();
            int now = 0;
            for (int y = SampleRows + 2; y <= height; y += step)
            {
                var edge = new int[width];
                Sample(pixels, width, y, edge);
                var soft = new int[width];
                cleaner.Clean(edge, owner, soft);
                var shown = new int[width];
                steady.Feed(soft, owner, false, now, shown);
                raws.Add(edge); outs.Add(shown);
                now += FrameMs;
            }

            // Count flickers and visible changes per column.
            long flickers = 0, changes = 0;
            for (int x = 0; x < width; x++)
                for (int t = 1; t < outs.Count; t++)
                {
                    int before = outs[t - 1][x], after = outs[t][x];
                    if (Close(before, after, Jump)) continue;
                    changes++;
                    for (int k = t + 1; k < Math.Min(outs.Count, t + Window); k++)
                        if (Close(outs[k][x], before, Back)) { flickers++; break; }
                }
            double seconds = outs.Count * FrameMs / 1000.0;
            // Per second of scrolling, as a share of the columns: 1.0 would be the whole row once a second.
            double flickerRate = flickers / (seconds * width), changeRate = changes / (seconds * width);
            allFlicker += flickerRate; allChange += changeRate; pages++;
            string name = Path.GetFileNameWithoutExtension(file);
            Console.WriteLine("{0,-24} {1,5} frames  flicker {2,6:0.000}  changes {3,6:0.000}", name, outs.Count, flickerRate, changeRate);
            Picture(raws, outs, width, Path.Combine(output, name + "-time.png"));
        }
        Console.WriteLine("AVERAGE over {0} pages: flicker {1:0.000}  changes {2:0.000}  (per second, as a share of the row)", pages, allFlicker / pages, allChange / pages);
        return 0;
    }

    static void Picture(List<int[]> raws, List<int[]> outs, int width, string path)
    {
        int half = width / 2, rows = outs.Count;
        using (var image = new Bitmap(width + 8, rows, PixelFormat.Format32bppArgb))
        {
            var data = new int[(width + 8) * rows];
            for (int t = 0; t < rows; t++)
            {
                int line = t * (width + 8);
                for (int x = 0; x < half; x++) data[line + x] = raws[t][x * 2];
                for (int x = 0; x < 8; x++) data[line + half + x] = unchecked((int)0xFF00FFFF);
                for (int x = 0; x < half; x++) data[line + half + 8 + x] = outs[t][x * 2];
            }
            var bits = image.LockBits(new Rectangle(0, 0, image.Width, rows), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(data, 0, bits.Scan0, data.Length);
            image.UnlockBits(bits);
            image.Save(path, ImageFormat.Png);
        }
    }

    // The extension's edge row: per column, the middle (by brightness) of the rows just above the
    // taskbar, skipping the one row it draws over (y - 1).
    static void Sample(int[] pixels, int width, int y, int[] edge)
    {
        var column = new int[SampleRows];
        for (int x = 0; x < width; x++)
        {
            for (int r = 0; r < SampleRows; r++) column[r] = pixels[(y - 2 - r) * width + x];
            Array.Sort(column, (a, b) => Luma(a).CompareTo(Luma(b)));
            int c = column[SampleRows / 2] | unchecked((int)0xFF000000);
            edge[x] = c == RowCleaner.Hole ? c ^ 1 : c;
        }
    }

    static int[] Load(string file, out int width, out int height)
    {
        using (var image = new Bitmap(file))
        {
            width = image.Width; height = image.Height;
            var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var pixels = new int[width * height];
            Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            image.UnlockBits(bits);
            return pixels;
        }
    }

    static bool Close(int a, int b, int tolerance)
    {
        return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tolerance
            && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tolerance
            && Math.Abs((a & 255) - (b & 255)) <= tolerance;
    }

    static int Luma(int c) { return (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000; }
}
