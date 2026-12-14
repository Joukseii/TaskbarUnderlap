// Tests what the extension would draw for saved full-page screenshots, offline.
// Every few pixels down each page is treated as where the taskbar starts: the program builds the same
// edge row the extension samples there, runs the real RowCleaner on it, and scores the result. It
// writes a sheet per page showing the worst cases: the page just above the edge, then the extension.
//
// Build and run with tests\run-edge-test.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

static class EdgeTest
{
    const int SampleRows = 6;   // as in the extension
    const int Above = 50;       // page shown above the edge in the sheets
    const int Below = 40;       // extension shown below it
    const int Gap = 6;

    sealed class Case { public int Y; public double Score; public int[] Row; public string Why; }

    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("EdgeTest <screenshots folder> <output folder> [step] [cases per page] [grain limit]"); return 2; }
        string input = args[0], output = args[1];
        int step = args.Length > 2 ? int.Parse(args[2]) : 8;
        int keep = args.Length > 3 ? int.Parse(args[3]) : 8;
        if (args.Length > 4) RowCleaner.GrainLimit = double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
        Directory.CreateDirectory(output);
        foreach (string old in Directory.GetFiles(output, "*.png")) File.Delete(old);

        int total = 0, flagged = 0;
        var timer = new System.Diagnostics.Stopwatch();
        foreach (string file in Directory.GetFiles(input, "*.png").OrderBy(f => f))
        {
            int width, height;
            int[] pixels = Load(file, out width, out height);
            var cleaner = new RowCleaner(width);
            var owner = new IntPtr[width];
            for (int x = 0; x < width; x++) owner[x] = new IntPtr(1);
            var edge = new int[width];
            var cases = new List<Case>();

            for (int y = Above + SampleRows + 2; y <= height; y += step)
            {
                Sample(pixels, width, y, edge);
                var soft = new int[width];
                timer.Start();
                cleaner.Clean(edge, owner, soft);
                timer.Stop();
                string why;
                double score = Score(soft, out why);
                cases.Add(new Case { Y = y, Score = score, Row = soft, Why = why });
            }

            int bad = cases.Count(c => c.Score > 0);
            total += cases.Count; flagged += bad;
            string name = Path.GetFileNameWithoutExtension(file);
            Console.WriteLine("{0,-24} {1,4} edges, {2,4} flagged ({3:P0})", name, cases.Count, bad, (double)bad / Math.Max(1, cases.Count));

            // The worst cases, not too close together.
            var worst = new List<Case>();
            foreach (Case c in cases.Where(c => c.Score > 0).OrderByDescending(c => c.Score))
            {
                if (worst.Any(w => Math.Abs(w.Y - c.Y) < Above)) continue;
                worst.Add(c);
                if (worst.Count == keep) break;
            }
            if (worst.Count > 0) Sheet(pixels, width, worst.OrderBy(c => c.Y).ToList(), Path.Combine(output, name + ".png"));
            // And evenly spaced ones, to see what it usually looks like.
            var spread = new List<Case>();
            for (int k = 0; k < keep; k++) spread.Add(cases[(int)((k + 0.5) * cases.Count / keep)]);
            Sheet(pixels, width, spread, Path.Combine(output, name + "-sample.png"));
            foreach (Case c in worst.OrderBy(c => c.Y)) Console.WriteLine("    y={0,-5} score={1,-6:0.#} {2}", c.Y, c.Score, c.Why);
        }
        Console.WriteLine("TOTAL {0} edges, {1} flagged ({2:P1}); {3:0.000} ms per edge", total, flagged, (double)flagged / Math.Max(1, total), timer.Elapsed.TotalMilliseconds / Math.Max(1, total));
        return 0;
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

    // What would look wrong under the taskbar: narrow streaks (a line, a box's side, a bit of text). A thin line between two different wide areas is a real divider, so it is fine.
    static double Score(int[] row, out string why)
    {
        var starts = new List<int>(); var colors = new List<int>();
        for (int x = 0; x < row.Length; )
        {
            int from = x, c = row[x];
            while (x < row.Length && Close(row[x], c, 12)) x++;
            starts.Add(from); colors.Add(c);
        }
        starts.Add(row.Length);
        int runs = colors.Count;
        double score = 0;
        var notes = new List<string>();
        for (int i = 0; i < runs; i++)
        {
            int size = starts[i + 1] - starts[i];
            if (size >= 24) continue;
            bool divider = i > 0 && i < runs - 1 && starts[i] - starts[i - 1] >= 60 && starts[i + 2] - starts[i + 1] >= 60
                && !Close(colors[i - 1], colors[i + 1], 12);
            bool blend = i > 0 && i < runs - 1 && Between(colors[i], colors[i - 1], colors[i + 1]);   // a soft edge
            // A streak stands out sharply from what is on both sides of it.
            bool sharp = (i == 0 || !Close(colors[i], colors[i - 1], 24)) && (i == runs - 1 || !Close(colors[i], colors[i + 1], 24));
            if (divider || blend || !sharp) continue;
            score += 10;
            if (notes.Count < 6) notes.Add(string.Format("{0}px@{1}", size, starts[i]));
        }
        why = string.Join(" ", notes);
        return score;
    }

    static bool Between(int c, int a, int b)
    {
        for (int shift = 0; shift <= 16; shift += 8)
        {
            int v = (c >> shift) & 255, lo = Math.Min((a >> shift) & 255, (b >> shift) & 255), hi = Math.Max((a >> shift) & 255, (b >> shift) & 255);
            if (v < lo - 6 || v > hi + 6) return false;
        }
        return true;
    }

    static void Sheet(int[] pixels, int width, List<Case> cases, string path)
    {
        int band = Above + Below + Gap;
        using (var sheet = new Bitmap(width, band * cases.Count, PixelFormat.Format32bppArgb))
        {
            var data = new int[width * sheet.Height];
            for (int i = 0; i < data.Length; i++) data[i] = unchecked((int)0xFF00FFFF);   // cyan gaps
            for (int k = 0; k < cases.Count; k++)
            {
                Case c = cases[k];
                int top = k * band;
                for (int r = 0; r < Above; r++)
                    Array.Copy(pixels, (c.Y - Above + r) * width, data, (top + r) * width, width);
                for (int r = 0; r < Below; r++)
                    Array.Copy(c.Row, 0, data, (top + Above + r) * width, width);
            }
            var bits = sheet.LockBits(new Rectangle(0, 0, width, sheet.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(data, 0, bits.Scan0, data.Length);
            sheet.UnlockBits(bits);
            sheet.Save(path, ImageFormat.Png);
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
