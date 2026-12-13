using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace OpenMirror
{
    /// <summary>
    /// Small monochrome glyphs for the compact toolbar. Drawn with GDI+ at runtime
    /// (the same "draw it yourself" approach the app icon uses), so the program stays
    /// a single self-contained exe with no image assets and no icon font to depend on.
    /// Each glyph is drawn once and cached.
    /// </summary>
    internal static class ToolbarIcons
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();
        private static readonly Color Ink = Color.FromArgb(255, 54, 60, 70);

        public static Bitmap Get(string id)
        {
            Bitmap cached;
            if (Cache.TryGetValue(id, out cached)) { return cached; }
            Bitmap bmp = Draw(id);
            Cache[id] = bmp;
            return bmp;
        }

        private static Bitmap Draw(string id)
        {
            const int size = 20;
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Pen pen = new Pen(Ink, 1.8f))
                using (Brush brush = new SolidBrush(Ink))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    Glyph(g, pen, brush, id, size);
                }
            }
            return bmp;
        }

        private static void Glyph(Graphics g, Pen pen, Brush brush, string id, int s)
        {
            float cx = s / 2f;
            float cy = s / 2f;
            switch (id)
            {
                case "back":
                    g.DrawLines(pen, new PointF[] { new PointF(10f, 4f), new PointF(5f, 10f), new PointF(10f, 16f) });
                    g.DrawLine(pen, 6f, 10f, 16f, 10f);
                    break;
                case "home":
                    g.DrawLines(pen, new PointF[] { new PointF(3.5f, 10f), new PointF(10f, 3.5f), new PointF(16.5f, 10f) });
                    g.DrawLines(pen, new PointF[] { new PointF(5.5f, 9f), new PointF(5.5f, 16.5f), new PointF(14.5f, 16.5f), new PointF(14.5f, 9f) });
                    break;
                case "recents":
                    g.DrawRectangle(pen, 3.5f, 5f, 9f, 10f);
                    g.DrawRectangle(pen, 7.5f, 7f, 9f, 10f);
                    break;
                case "screenshot":
                    g.DrawRectangle(pen, 3f, 6f, 14f, 10f);
                    g.DrawEllipse(pen, 7.5f, 8.5f, 5f, 5f);
                    g.DrawLines(pen, new PointF[] { new PointF(7f, 6f), new PointF(8.5f, 3.8f), new PointF(11.5f, 3.8f), new PointF(13f, 6f) });
                    break;
                case "connect":
                    g.FillPolygon(brush, new PointF[] { new PointF(7f, 4f), new PointF(16f, 10f), new PointF(7f, 16f) });
                    break;
                case "stop":
                    g.FillRectangle(brush, 5.5f, 5.5f, 9f, 9f);
                    break;
                case "refresh":
                    g.DrawArc(pen, 4f, 4f, 12f, 12f, 40f, 280f);
                    g.FillPolygon(brush, new PointF[] { new PointF(14.8f, 3.2f), new PointF(16.6f, 8.2f), new PointF(11.6f, 6.8f) });
                    break;
                case "popout":
                    g.DrawRectangle(pen, 3.5f, 6.5f, 9f, 9f);
                    g.DrawLine(pen, 10f, 10f, 16.5f, 3.5f);
                    g.DrawLines(pen, new PointF[] { new PointF(12f, 3.5f), new PointF(16.5f, 3.5f), new PointF(16.5f, 8f) });
                    break;
                case "dock":
                    // The mirror of "popout": the arrow points back into the box.
                    g.DrawRectangle(pen, 3.5f, 6.5f, 9f, 9f);
                    g.DrawLine(pen, 16.5f, 3.5f, 10f, 10f);
                    g.DrawLines(pen, new PointF[] { new PointF(14.5f, 10f), new PointF(10f, 10f), new PointF(10f, 5.5f) });
                    break;
                case "fullscreen":
                    // Four arrows out to the corners: go fullscreen.
                    g.DrawLines(pen, new PointF[] { new PointF(4f, 8f), new PointF(4f, 4f), new PointF(8f, 4f) });
                    g.DrawLines(pen, new PointF[] { new PointF(12f, 4f), new PointF(16f, 4f), new PointF(16f, 8f) });
                    g.DrawLines(pen, new PointF[] { new PointF(16f, 12f), new PointF(16f, 16f), new PointF(12f, 16f) });
                    g.DrawLines(pen, new PointF[] { new PointF(8f, 16f), new PointF(4f, 16f), new PointF(4f, 12f) });
                    break;
                case "fullview":
                    // A window with its side panel filled in: leave compact view for the full UI.
                    // Kept deliberately unlike "fullscreen", which used to share this shape.
                    g.FillRectangle(brush, 9.4f, 5f, 7f, 10f);
                    g.DrawRectangle(pen, 3f, 4.5f, 14f, 11f);
                    g.DrawLine(pen, 9f, 4.5f, 9f, 15.5f);
                    break;
                case "wireless":
                    g.DrawArc(pen, 3f, 6f, 14f, 14f, 200f, 140f);
                    g.DrawArc(pen, 6f, 9f, 8f, 8f, 200f, 140f);
                    g.FillEllipse(brush, cx - 1.2f, 15f, 2.4f, 2.4f);
                    break;
                case "screenoff":
                    // A power glyph: a ring with a gap at the top, plus a stalk.
                    g.DrawArc(pen, 4.5f, 5f, 11f, 11f, -70f, 320f);
                    g.DrawLine(pen, cx, 2.8f, cx, 9f);
                    break;
                case "screenon":
                    g.DrawEllipse(pen, 7f, 7f, 6f, 6f);
                    g.DrawLine(pen, cx, 3f, cx, 5f);
                    g.DrawLine(pen, cx, 15f, cx, 17f);
                    g.DrawLine(pen, 3f, cy, 5f, cy);
                    g.DrawLine(pen, 15f, cy, 17f, cy);
                    g.DrawLine(pen, 5.2f, 5.2f, 6.6f, 6.6f);
                    g.DrawLine(pen, 13.4f, 13.4f, 14.8f, 14.8f);
                    g.DrawLine(pen, 14.8f, 5.2f, 13.4f, 6.6f);
                    g.DrawLine(pen, 6.6f, 13.4f, 5.2f, 14.8f);
                    break;
                case "checks":
                    g.DrawLines(pen, new PointF[] { new PointF(4f, 10.5f), new PointF(8f, 14.5f), new PointF(16f, 5.5f) });
                    break;
                case "gear":
                    g.DrawEllipse(pen, 7.5f, 7.5f, 5f, 5f);
                    for (int i = 0; i < 8; i++)
                    {
                        double ang = i * Math.PI / 4.0;
                        float x1 = cx + (float)(Math.Cos(ang) * 5.2);
                        float y1 = cy + (float)(Math.Sin(ang) * 5.2);
                        float x2 = cx + (float)(Math.Cos(ang) * 8.4);
                        float y2 = cy + (float)(Math.Sin(ang) * 8.4);
                        g.DrawLine(pen, x1, y1, x2, y2);
                    }
                    break;
                default:
                    g.DrawEllipse(pen, 5f, 5f, 10f, 10f);
                    break;
            }
        }
    }
}
