using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Qingxi
{
    static class Art
    {
        public static readonly Color Ink = C(0x101c1a), Panel = C(0x172824), PanelLight = C(0x1d322c), Edge = C(0x385049);
        public static readonly Color Paper = C(0xf2e5c6), Muted = C(0xa5b8a9), Amber = C(0xf2bd72), Jade = C(0x91dbc0), Red = C(0xf09883);
        static readonly Color[] SquadColors = { C(0x96e3c5), C(0xffcb7e), C(0xbeb4ff), C(0x8cceff), C(0xe8abc8), C(0xc2df83), C(0xe8b193), C(0x97e4e6), C(0xe5d997), C(0xc7d4ef) };
        public static Color SquadColor(int slot) { return SquadColors[slot]; }

        public static void SquadBadge(Graphics g, int slot, bool active)
        {
            Color color = SquadColor(slot);
            if (active) Oval(g, A(72, color), -10, -11, 20, 17);
            Plaque(g, -8, -9, 16, 14, active ? color : Ink, color);
            using (var font = new Font("Microsoft YaHei UI", 9, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(active ? Ink : color))
                g.DrawString(((slot + 1) % 10).ToString(), font, brush, -2.8f, -8, StringFormat.GenericTypographic);
        }
        public static Color C(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
        public static Color A(int alpha, Color color) { return Color.FromArgb(alpha, color); }
        public static Color Blend(Color a, Color b, float f) { return Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f)); }
        public static void Setup(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; }
        public static void Rect(Graphics g, Color c, float x, float y, float w, float h) { using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h); }
        public static void Border(Graphics g, Color c, float x, float y, float w, float h) { using (var p = new Pen(c, 1)) g.DrawRectangle(p, x, y, w, h); }
        public static void Line(Graphics g, Color c, float w, float x1, float y1, float x2, float y2) { using (var p = new Pen(c, w)) { p.StartCap = p.EndCap = LineCap.Round; g.DrawLine(p, x1, y1, x2, y2); } }
        public static void Oval(Graphics g, Color c, float x, float y, float w, float h) { using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, w, h); }
        public static void Ring(Graphics g, Color c, float stroke, float x, float y, float w, float h) { using (var p = new Pen(c, stroke)) g.DrawEllipse(p, x, y, w, h); }
        public static void Poly(Graphics g, Color c, params float[] coords)
        {
            var points = new PointF[coords.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new PointF(coords[i * 2], coords[i * 2 + 1]);
            using (var b = new SolidBrush(c)) g.FillPolygon(b, points);
        }
        public static void Gradient(Graphics g, Color a, Color b, float x, float y, float w, float h, float angle)
        {
            var box = new RectangleF(x, y, w, h);
            using (var brush = new LinearGradientBrush(box, a, b, angle)) g.FillRectangle(brush, box);
        }
        static void Curve(Graphics g, Color color, float width, params PointF[] points)
        {
            using (var pen = new Pen(color, width)) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawCurve(pen, points, .32f); }
        }

        public static void Plaque(Graphics g, float x, float y, float w, float h, Color fill, Color stroke)
        {
            PointF[] points = { new PointF(x + 6, y), new PointF(x + w - 6, y), new PointF(x + w, y + 6), new PointF(x + w, y + h - 6), new PointF(x + w - 6, y + h), new PointF(x + 6, y + h), new PointF(x, y + h - 6), new PointF(x, y + 6) };
            using (var b = new SolidBrush(fill)) g.FillPolygon(b, points);
            using (var p = new Pen(stroke, 1)) g.DrawPolygon(p, points);
        }

        public static void Icon(Graphics g, string icon, float x, float y, float size, Color c)
        {
            var s = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 24, size / 24);
            switch (icon)
            {
                case "wood":
                    Line(g, c, 3, 5, 17, 17, 6); Line(g, c, 3, 9, 20, 21, 9); Ring(g, c, 1.2f, 3, 13, 6, 6); Ring(g, c, 1.2f, 7, 16, 6, 6); break;
                case "stone":
                    Poly(g, c, 2, 17, 5, 9, 12, 4, 18, 8, 22, 16, 15, 21, 7, 21); Line(g, Ink, 1.2f, 12, 6, 10, 12); Line(g, Ink, 1.2f, 10, 12, 14, 18); Line(g, Ink, 1.2f, 10, 12, 19, 12); break;
                case "food":
                    Line(g, c, 1.4f, 6, 21, 18, 5); Poly(g, c, 15, 7, 16, 2, 21, 2, 20, 6, 17, 9); Poly(g, c, 13, 12, 10, 9, 10, 5, 14, 7, 15, 10); Poly(g, c, 10, 16, 6, 13, 6, 9, 10, 10, 12, 14); Poly(g, c, 13, 13, 17, 10, 21, 11, 18, 15, 12, 16); Poly(g, c, 9, 18, 14, 16, 17, 18, 14, 21, 8, 20); break;
                case "hall":
                    Poly(g, c, 12, 3, 22, 8, 19, 11, 5, 11, 2, 8); Rect(g, c, 5, 12, 14, 8); Rect(g, Ink, 10, 14, 4, 6); Line(g, c, 1.4f, 3, 21, 21, 21); break;
                case "clinic":
                    Poly(g, c, 12, 3, 23, 9, 20, 11, 4, 11, 1, 9); Rect(g, c, 4, 12, 16, 9); Rect(g, Ink, 10, 12, 4, 8); Rect(g, Ink, 8, 14, 8, 3); break;
                case "medic":
                    Rect(g, c, 3, 8, 18, 13); Line(g, c, 1.5f, 9, 8, 9, 4); Line(g, c, 1.5f, 9, 4, 15, 4); Line(g, c, 1.5f, 15, 4, 15, 8);
                    Rect(g, Ink, 10, 10, 4, 9); Rect(g, Ink, 8, 12.5f, 8, 4); break;
                case "farm":
                    Poly(g, c, 6, 5, 20, 5, 23, 20, 1, 20);
                    Line(g, Ink, 1.4f, 9, 7, 7, 18); Line(g, Ink, 1.4f, 13, 7, 13, 18); Line(g, Ink, 1.4f, 17, 7, 19, 18); break;
                case "tower":
                    Poly(g, c, 12, 2, 22, 8, 2, 8); Rect(g, c, 5, 10, 14, 5); Line(g, c, 2, 7, 15, 5, 22); Line(g, c, 2, 17, 15, 19, 22); Line(g, c, 1.7f, 7, 16, 18, 21); break;
                case "pulse":
                    Poly(g, c, 12, 2, 20, 10, 12, 18, 4, 10); Line(g, c, 1.5f, 8, 19, 6, 22); Line(g, c, 1.5f, 16, 19, 18, 22); Line(g, Ink, 1.2f, 12, 5, 12, 15); break;
                case "camp":
                    Poly(g, c, 12, 3, 22, 20, 2, 20); Poly(g, Ink, 12, 10, 16, 20, 8, 20); Line(g, c, 1.4f, 12, 3, 12, 1); break;
                case "wall":
                    Line(g, c, 1.5f, 2, 10, 22, 10); Line(g, c, 1.5f, 2, 17, 22, 17);
                    for (int i = 3; i < 22; i += 5) Poly(g, c, i, 20, i, 7, i + 1.6f, 4, i + 3.2f, 7, i + 3.2f, 20);
                    break;
                case "repair":
                    Line(g, c, 2.8f, 6, 20, 15, 9);
                    Poly(g, c, 8, 5, 13, 2, 21, 9, 17, 13);
                    break;
                case "guard":
                    Poly(g, c, 12, 3, 21, 6, 20, 14, 17, 19, 12, 22, 7, 19, 4, 14, 3, 6); Line(g, Ink, 1.2f, 12, 6, 12, 18); Line(g, Ink, 1.2f, 7, 11, 17, 11); break;
                case "archer":
                    using (var pen = new Pen(c, 1.7f)) g.DrawArc(pen, 1, 3, 20, 18, -82, 165);
                    Line(g, c, 1.2f, 13, 3, 13, 21); Line(g, c, 1.3f, 2, 12, 22, 12); Poly(g, c, 23, 12, 18, 8, 18, 16); break;
                case "pike":
                    Line(g, c, 2.4f, 3, 21, 17, 7); Poly(g, c, 22, 2, 20, 10, 14, 5); break;
                case "crossbow":
                    Line(g, c, 2.5f, 12, 21, 12, 3);
                    Line(g, c, 2, 3, 9, 12, 5); Line(g, c, 2, 12, 5, 21, 9);
                    Line(g, c, 1.2f, 3, 9, 12, 14); Line(g, c, 1.2f, 12, 14, 21, 9); break;
                case "worker":
                    Oval(g, c, 8, 6, 8, 8); Poly(g, c, 4, 22, 5, 17, 9, 14, 15, 14, 19, 17, 20, 22); Poly(g, c, 12, 2, 23, 7, 1, 7); break;
                case "pause": Rect(g, c, 7, 5, 3.4f, 14); Rect(g, c, 14, 5, 3.4f, 14); break;
                case "play": Poly(g, c, 8, 5, 20, 12, 8, 19); break;
                case "sound": Poly(g, c, 3, 9, 8, 9, 13, 5, 13, 19, 8, 15, 3, 15); using (var p = new Pen(c, 1.3f)) { g.DrawArc(p, 7, 5, 14, 14, -52, 104); g.DrawArc(p, 8, 8, 8, 8, -52, 104); } break;
                case "mute": Poly(g, c, 3, 9, 8, 9, 13, 5, 13, 19, 8, 15, 3, 15); Line(g, c, 1.5f, 16, 9, 21, 15); Line(g, c, 1.5f, 16, 15, 21, 9); break;
                case "plus": Line(g, c, 3.2f, 5, 12, 19, 12); Line(g, c, 3.2f, 12, 5, 12, 19); break;
                case "swords": Line(g, c, 2, 5, 4, 20, 20); Line(g, c, 2, 19, 4, 4, 20); Line(g, c, 2, 13, 19, 20, 12); Line(g, c, 2, 4, 12, 11, 19); break;
                case "check": Line(g, c, 2.5f, 5, 13, 10, 17); Line(g, c, 2.5f, 10, 17, 20, 7); break;
                case "flag": Line(g, c, 1.7f, 6, 3, 6, 22); Poly(g, c, 7, 4, 21, 5, 17, 10, 21, 15, 7, 14); break;
                case "lock":
                    using (var pen = new Pen(c, 1.8f)) g.DrawArc(pen, 7, 3, 10, 12, 180, 180);
                    Line(g, c, 1.8f, 7, 9, 7, 12); Line(g, c, 1.8f, 17, 9, 17, 12);
                    Rect(g, c, 4, 11, 16, 10); Rect(g, Ink, 11, 14, 2, 4); break;
                case "warehouse":
                    Poly(g, c, 2, 9, 12, 3, 22, 9); Rect(g, c, 4, 10, 16, 11);
                    Rect(g, Ink, 7, 12, 10, 9); Line(g, c, 1.5f, 7, 15, 17, 15); Line(g, c, 1.5f, 7, 18, 17, 18); break;
                case "house":
                    Poly(g, c, 2, 11, 12, 3, 22, 11, 19, 11, 19, 21, 5, 21, 5, 11);
                    Rect(g, Ink, 10, 13, 4, 8); break;
            }
            g.Restore(s);
        }

        public static Bitmap Terrain(Battlefield field)
        {
            var bitmap = new Bitmap(field.Width, field.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                Setup(g);
                var r = new Random(285);
                Color soil = field.HasRiver ? C(0x354b3a) : C(0x4a463f);
                Gradient(g, soil, field.HasRiver ? C(0x586449) : C(0x66604a), 0, 0, field.Width, field.Height, 72);
                for (int i = 0; i < 200; i++)
                {
                    float x = r.Next(-100, field.Width), y = r.Next(-30, field.Height), w = r.Next(65, 240);
                    Oval(g, A(r.Next(6, 16), i % 2 == 0 ? C(0xa1a875) : C(0x0d2b28)), x, y, w, w * .46f);
                }
                for (int i = 0; i < 6; i++)
                {
                    float y = 16 + i * 18;
                    var bank = new[] { new PointF(618 + i * 27, -10), new PointF(714 + i * 19, y), new PointF(809 + i * 18, y + 24), new PointF(922 + 12 * i, y + 26), new PointF(1132, y + 46), new PointF(field.Width + 2, y + 70) };
                    Curve(g, A(50, C(0x26372d)), 8, bank);
                    for (int j = 0; j < bank.Length; j++) bank[j].Y -= 4;
                    Curve(g, A(55, C(0x98a171)), 1.7f, bank);
                }
                for (int i = 0; i < 5; i++)
                {
                    float y = field.Height - 60 + i * 14;
                    Curve(g, A(59, C(0x2b3e33)), 13, new PointF(270, y + 30), new PointF(438, y - 25), new PointF(582, y - 12), new PointF(709, y - 45), new PointF(842, y - 30), new PointF(998, y + 25), new PointF(1220, y + 17), new PointF(field.Width + 2, y - 6));
                    Curve(g, A(48, C(0xa9a678)), 1.9f, new PointF(270, y + 24), new PointF(438, y - 31), new PointF(582, y - 18), new PointF(709, y - 51), new PointF(842, y - 36), new PointF(998, y + 19), new PointF(1220, y + 11), new PointF(field.Width + 2, y - 12));
                }
                int texturePoints = field.FactionStarts == null ? 5000 : 9000;
                for (int i = 0; i < texturePoints; i++)
                {
                    int x = r.Next(field.Width), y = r.Next(field.Height);
                    Color c = A(r.Next(22, 73), i % 3 == 0 ? C(0xb0ac71) : i % 3 == 1 ? C(0x182e2a) : C(0x7b9564));
                    float w = r.Next(1, 7);
                    if (i % 5 == 0) Line(g, c, 1, x, y, x + w * .45f, y - w);
                    else Oval(g, c, x, y, w, w * .3f + 1);
                }
                if (!field.Classic)
                {
                    DrawOutpostTerrain(g, r, field);
                    return bitmap;
                }
                DrawRiver(g, r, field);
                float[][] roads = {
                    new float[] { 232,174, 318,192, 383,222, 469,310, 550,308, 663,299, 756,306, 841,291, 966,265, 1095,253, 1228,264, 1401,251, 1520,259, field.Width + 10,254 },
                    new float[] { 550,-15, 549,53, 560,129, 562,206, 549,268, 550,309 },
                    new float[] { 526,310, 554,356, 617,386, 708,404, 805,477, 905,509, 1009,533, 1100,551, 1190,601, 1267,661, 1394,706, 1510,770, field.Width + 10, Battle.Entrances[2].Y + 4 },
                    new float[] { 133,484, 263,486, 363,469, 437,419, 460,372, 471,311 },
                    new float[] { 471,311, 452,265, 435,197, 406,154, 393,74, 404,-13 },
                    new float[] { 548,354, 542,432, 554,513, 583,596, 614,674, 655,726, 758,766, 882,748, 970,707, 1093,686, 1267,661 },
                    new float[] { -10, 332, 63,297, 106,252, 128,180, 174,176 },
                    new float[] { -10, 762, 92,737, 202,720, 322,718, 418,703, 530,724, 655,726 },
                    new float[] { 655,726, 720,795, 846,852, 995,860, 1124,837, 1270,792, 1345,742, 1394,706 }
                };
                for (int i = 0; i < roads.Length; i++)
                {
                    var points = new PointF[roads[i].Length / 2];
                    for (int j = 0; j < points.Length; j++) points[j] = new PointF(roads[i][2 * j], roads[i][2 * j + 1]);
                    int width = i < 3 ? 28 : 17;
                    Curve(g, A(115, C(0x353e2d)), width + 13, points);
                    Curve(g, C(i < 3 ? 0x817b56 : 0x746f4c), width + 5, points);
                    Curve(g, C(i < 3 ? 0x9c8e64 : 0x8c8059), width, points);
                    Curve(g, A(65, C(0xd0b382)), width * .43f, points);
                    for (int j = 1; j < points.Length; j++)
                    {
                        PointF a = points[j - 1], b = points[j];
                        float length = Battle.Distance(a, b);
                        for (float step = 4; step < length; step += r.Next(5, 12))
                        {
                            float x = a.X + (b.X - a.X) * step / length + r.Next(-width / 4, width / 4), y = a.Y + (b.Y - a.Y) * step / length + r.Next(-width / 3, width / 3);
                            Oval(g, A(r.Next(40, 100), r.Next(3) == 0 ? C(0x625a44) : C(0xc4ae7d)), x, y, r.Next(2, 8), r.Next(1, 4));
                        }
                    }
                }
                foreach (int y in field.Bridges) DrawBridge(g, y, field);
                for (int j = 0; j < 7; j++)
                {
                    float y = 75 + 124 * j;
                    for (int i = 0; i < 9; i++) Tree(g, r.Next(-10, 111), y + r.Next(-42, 36), r.Next(45, 102) / 100f, i % 4 != 0, i % 4);
                }
                for (int i = 0; i < 34; i++)
                {
                    float x = 635 + i * 23, y = r.Next(7, 49) + (x > 980 ? 25 : 0);
                    Tree(g, x, y, r.Next(45, 78) / 100f, true, i % 3);
                }
                for (int i = 0; i < 28; i++) Tree(g, 293 + i * 41, r.Next(field.Height - 52, field.Height + 3), r.Next(54, 82) / 100f, i % 5 != 0, i % 3);
                for (int i = 0; i < 10; i++) Tree(g, 1140 + i * 24, 554 - i * 16, r.Next(38, 65) / 100f, i % 3 != 0, i % 3);
                for (int i = 0; i < 69; i++)
                {
                    int x = r.Next(257, field.Width - 20), y = r.Next(60, field.Height - 55);
                    if (y > 194 && y < 425 && x > 308 && x < 916) continue;
                    if (Math.Abs(x - 550) < 55 || x > 939 && y > 223 && y < 296) continue;
                    for (int k = 0; k < 3; k++) Line(g, A(130, C(k == 1 ? 0x9c9f69 : 0x899065)), 1, x + k * 2, y, x + k * 4 - 1, y - r.Next(3, 8));
                }
                if (field.FactionStarts != null) DrawArenaRoads(g, field);
                Gradient(g, A(60, Ink), A(0, Ink), 0, 0, field.Width, 102, 90);
                Gradient(g, A(0, Ink), A(62, Ink), 0, field.Height - 88, field.Width, 88, 90);
            }
            return bitmap;
        }

        static void DrawOutpostTerrain(Graphics g, Random random, Battlefield field)
        {
            if (field.HasRiver) DrawRiver(g, random, field);
            for (int i = 0; i < field.Passes.Length; i++)
            {
                PointF pass = field.Passes[i];
                PointF start = i == 2 ? field.FactionStarts[2] : field.Hall;
                PointF end = field.FactionStarts == null ? field.Entrances[i] : field.FactionStarts[i == 0 ? 1 : 3];
                PointF[] path = { start, Battle.Plus(pass, -275, i == 0 ? 50 : -46), Battle.Plus(pass, -96, 0),
                    pass, Battle.Plus(pass, 126, 0), Battle.Plus(pass, 317, i == 0 ? -25 : 34), end };
                Curve(g, C(0x59553e), 46, path);
                Curve(g, C(0x938365), 32, path);
                Curve(g, A(100, C(0xc7a878)), 13, path);
            }
            foreach (int y in field.Bridges) DrawBridge(g, y, field);
            foreach (RectangleF ridge in field.Ridges)
            {
                Rect(g, C(0x393b36), ridge.X, ridge.Y, ridge.Width, ridge.Height);
                Line(g, C(0x85806b), 4, ridge.Left, ridge.Bottom, ridge.Right, ridge.Bottom);
                Line(g, C(0x777369), 4, ridge.Left, ridge.Top, ridge.Left, ridge.Bottom);
                for (int row = 0; row * 44 < ridge.Height; row++)
                    for (int col = 0; col * 49 < ridge.Width; col++)
                    {
                        float x = ridge.X + col * 49 + row % 2 * 19 + random.Next(3, 27);
                        float y = ridge.Y + row * 44 + random.Next(12, 42);
                        if (x > ridge.Right - 8 || y > ridge.Bottom - 6) continue;
                        Rock(g, x, y, random.Next(85, 220) / 100f);
                    }
            }
            if (field.FactionStarts != null) DrawArenaRoads(g, field);
            for (int i = 0; i < 95; i++)
            {
                var p = new PointF(random.Next(field.Width), i < 50 ? random.Next(10, 81) : random.Next(field.Height - 76, field.Height));
                if (!field.Blocks(p)) Tree(g, p.X, p.Y, random.Next(50, 101) / 100f, true, i % 3);
            }
            Gradient(g, A(64, Ink), A(0, Ink), 0, 0, field.Width, 108, 90);
            Gradient(g, A(0, Ink), A(64, Ink), 0, field.Height - 84, field.Width, 84, 90);
        }

        static void DrawArenaRoads(Graphics g, Battlefield field)
        {
            PointF[] starts = field.FactionStarts;
            for (int bank = 0; bank < 2; bank++)
            {
                PointF top = starts[bank], bottom = starts[bank + 2];
                PointF[] path = { top, Battle.Plus(top, 62, 220), Battle.Plus(bottom, 64, -248), bottom };
                Curve(g, C(0x59553e), 38, path);
                Curve(g, C(0x8c8059), 25, path);
            }
            if (field.Classic)
            {
                PointF[] path = { starts[2], new PointF(722, 1148), new PointF(1172, 1064), new PointF(1530, 1134), starts[3] };
                Curve(g, C(0x59553e), 38, path);
                Curve(g, C(0x8c8059), 25, path);
            }
        }

        static void DrawRiver(Graphics g, Random random, Battlefield field)
        {
            for (int band = 0; band < 5; band++)
            {
                int samples = (field.Height + 19) / 20 + 1;
                float[] xy = new float[samples * 4];
                for (int i = 0; i < samples; i++)
                {
                    float y = i * 20;
                    float w = 58 - band * 5;
                    xy[2 * i] = field.RiverCenter(y) - w - (float)Math.Sin(y / 24) * 5;
                    xy[2 * i + 1] = y;
                    int right = samples * 2 - 1 - i;
                    xy[2 * right] = field.RiverCenter(y) + w + (float)Math.Sin(y / 32) * 5;
                    xy[2 * right + 1] = y;
                }
                int[] colors = { 0x65745a, 0x567263, 0x406d69, 0x346060, 0x2c5358 };
                Poly(g, C(colors[band]), xy);
            }
            for (int i = 0; i < 430; i++)
            {
                float y = random.Next(field.Height), offset = random.Next(-52, 54), x = field.RiverCenter(y) + offset;
                Color c = A(random.Next(20, 86), Math.Abs(offset) > 39 ? C(0xb0c1a2) : i % 3 == 0 ? C(0x9fc3b4) : C(0x75a399));
                float l = random.Next(3, 21);
                Line(g, c, 1, x - l / 2, y, x + l / 2, y - 1);
            }
        }

        static void DrawBridge(Graphics g, int y, Battlefield field)
        {
            var state = g.Save();
            if (!field.Classic) { g.TranslateTransform(0, y); g.ScaleTransform(1, 1.62f); g.TranslateTransform(0, -y); }
            float x = field.RiverCenter(y) - 63;
            Rect(g, A(104, Ink), x + 2, y - 14, 128, 36);
            Rect(g, C(0x534a38), x, y - 17, 126, 32);
            for (int i = 0; i < 20; i++)
            {
                float p = x + i * 6.3f;
                Rect(g, C(i % 3 == 0 ? 0x9d8057 : i % 3 == 1 ? 0xae9164 : 0x8b7552), p, y - 14, 5.8f, 26);
                Line(g, A(95, C(0xcaad7d)), 1, p + 2, y - 10, p + 2, y + 8);
            }
            Line(g, C(0x453e32), 4, x - 2, y - 16, x + 128, y - 16);
            Line(g, C(0x6b553e), 4, x - 2, y + 14, x + 128, y + 14);
            for (int i = 0; i <= 4; i++) for (int s = -1; s <= 1; s += 2)
            {
                float p = x + i * 31;
                Rect(g, C(0x534335), p - 2, y + s * 15 - 6, 5, 11);
                Rect(g, C(0xa98c61), p - 2, y + s * 15 - 6, 5, 3);
            }
            g.Restore(state);
        }

        static void Tree(Graphics g, float x, float y, float size, bool pine, int variation)
        {
            var s = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size, size);
            Oval(g, A(73, Ink), -16, -5, 44, 14);
            Line(g, C(0x494636), 5, 0, 3, 1, -23);
            Color dark = C(variation == 0 ? 0x283f34 : variation == 1 ? 0x304838 : 0x2d473a);
            Color mid = C(variation == 0 ? 0x3b5d44 : variation == 1 ? 0x49674b : 0x3c614b);
            Color light = C(variation == 0 ? 0x5d7756 : variation == 1 ? 0x6a7c52 : 0x567561);
            if (pine)
            {
                for (int tier = 0; tier < 4; tier++)
                {
                    float top = -72 + tier * 13, width = 11 + tier * 4;
                    Poly(g, dark, 0, top, width + 4, top + 29, 5, top + 26, -3, top + 32, -width - 4, top + 28);
                    Poly(g, mid, 0, top, 4, top + 21, -width - 3, top + 28, -width + 2, top + 18);
                    Poly(g, light, 0, top, -4, top + 15, -width + 1, top + 20, -width + 5, top + 12);
                }
            }
            else
            {
                Oval(g, dark, -28, -45, 57, 42); Oval(g, dark, -16, -59, 42, 41);
                Oval(g, mid, -26, -47, 38, 34); Oval(g, mid, -13, -58, 39, 37); Oval(g, mid, 4, -39, 25, 25);
                Oval(g, light, -20, -47, 23, 14); Oval(g, light, -9, -55, 22, 14);
                for (int i = 0; i < 8; i++) Line(g, A(120, light), 1.3f, -20 + i * 5, -27 - i % 3 * 6, -14 + i * 5, -29 - i % 3 * 6);
            }
            g.Restore(s);
        }

        public static void ResourceSprite(Graphics g, Deposit d)
        {
            var s = g.Save(); g.TranslateTransform(d.Pos.X, d.Pos.Y);
            if (d.Type == Resource.Wood)
            {
                int count = d.Stock == 0 ? 0 : d.Stock < 48 ? 2 : d.Stock < 100 ? 3 : 5;
                Oval(g, A(135, C(0x2e4235)), -40, -25, 90, 47);
                if (count >= 4) Tree(g, -19, -8, .8f, true, 2);
                if (count >= 3) Tree(g, 13, -10, .83f, true, 1);
                if (count >= 5) Tree(g, 28, 5, .67f, true, 0);
                if (count >= 2) Tree(g, -4, 10, 1.00f, true, 1);
                if (count >= 1) Tree(g, -26, 11, .71f, false, 2);
                for (int i = 0; i < 4; i++) { Line(g, C(0x534a36), 5, 3 + i * 6, 17, 18 + i * 5, 8); Oval(g, C(0xbe9b67), 1 + i * 6, 14, 4, 5); }
                if (d.Regeneration == Renewal.Growing)
                    for (int i = 0; i < 4; i++) Tree(g, -28 + i * 16, 17 + i % 2 * 4, .27f, true, i % 3);
            }
            else if (d.Type == Resource.Stone)
            {
                Oval(g, A(85, Ink), -34, -9, 70, 30);
                if (d.Stock > 0) { Rock(g, -17, 1, .75f); Rock(g, 11, -5, 1.10f); Rock(g, 23, 12, .58f); }
                Rock(g, -9, 13, .55f);
            }
            else
            {
                Poly(g, C(0x534c37), -41, 11, -29, -28, 38, -29, 44, 13, 25, 27, -33, 24);
                Poly(g, C(0x827446), -41, 7, -29, -30, 37, -30, 42, 10, 25, 22, -32, 21);
                for (int row = 0; row < 5; row++)
                {
                    int y = -24 + row * 10;
                    Line(g, C(0x6c5a3a), 2.7f, -26 - row * 2, y + 4, 32 - row, y + 3);
                    bool seedlings = d.Regeneration == Renewal.Growing;
                    if (d.Stock == 0 && !seedlings) continue;
                    for (int i = 0; i < 10; i++)
                    {
                        float x = -28 + i * 6.4f - row * 1.7f;
                        Color c = seedlings ? C((i + row) % 2 == 0 ? 0xa1c582 : 0x80a96b) : C((i + row) % 4 == 0 ? 0xecd28a : i % 3 == 0 ? 0xbd9e58 : 0xd4b46b);
                        Line(g, seedlings ? c : C(0x8a7946), 1, x, y + 4, x + 2, seedlings ? y - 1 : y - 5);
                        Oval(g, c, x + .3f, seedlings ? y - 2 - i % 2 : y - 6 - i % 3, 3.2f, seedlings ? 3 : 6);
                    }
                }
            }
            g.Restore(s);
        }

        static void Rock(Graphics g, float x, float y, float size)
        {
            var s = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size, size);
            Poly(g, C(0x4a5550), -18, 4, -13, -14, -2, -22, 15, -16, 23, -4, 17, 9, 1, 13);
            Poly(g, C(0x989e86), -13, -14, -2, -22, 15, -16, 14, -11, -1, -8, -11, 0, -18, 4);
            Poly(g, C(0x717d71), -1, -8, 14, -11, 23, -4, 17, 9, 1, 13);
            Line(g, C(0xb1ad92), 1, -11, -14, 0, -19); g.Restore(s);
        }

        public static float BuildingHeight(BuildingType type) { return type == BuildingType.Hall ? 79 : type == BuildingType.Tower || type == BuildingType.Pulse ? 74 : type == BuildingType.Wall || type == BuildingType.Farm ? 27 : 55; }

        public static void BuildingSprite(Graphics g, Building b)
        {
            var s = g.Save(); g.TranslateTransform(b.Pos.X, b.Pos.Y);
            float radius = b.Radius;
            Oval(g, A(95, Ink), -radius - 11, -radius * .32f, radius * 2 + 29, radius * .94f + 5);
            if (!b.Alive)
            {
                for (int i = 0; i < 4; i++) Rock(g, -radius + i * radius * .53f, 4 - (i % 2) * 9, .42f);
                g.Restore(s); return;
            }
            if (!b.Ready)
            {
                Oval(g, C(0x72694b), -radius, -radius * .62f, radius * 2, radius * 1.25f);
                Ring(g, Amber, 1.3f, -radius, -radius * .62f, radius * 2, radius * 1.25f);
                for (int i = 0; i < 4; i++)
                {
                    float dx = -radius + 8 + i * ((radius * 2 - 16) / 3);
                    Line(g, C(0x493c30), 4, dx, 9, dx, -12 - b.Progress * 12);
                    Line(g, C(0xa8885a), 1.5f, dx - 1, 7, dx - 1, -13 - b.Progress * 12);
                }
                Line(g, C(0xc1a475), 4, -radius + 4, -6, radius - 2, -8);
                g.Restore(s); return;
            }
            switch (b.Type)
            {
                case BuildingType.Hall:
                    House(g, 1.28f, b.Enemy ? C(0x8e5345) : C(0x507675), C(0xe0ba79));
                    Line(g, C(0x4b3e30), 2, -6, -63, -6, -80);
                    Poly(g, C(0xd9985c), -5, -79, 13, -78, 10, -73, 13, -68, -5, -70);
                    break;
                case BuildingType.Clinic:
                    House(g, .89f, C(0x638478), C(0x9ee1b8));
                    Rect(g, C(0x2c5048), 6, -24, 17, 15);
                    Icon(g, "plus", 8, -24, 13, C(0xbdeab7));
                    break;
                case BuildingType.Barracks:
                    House(g, 1.03f, b.Enemy ? C(0x8e5345) : C(0x927456), C(0xecc889));
                    Line(g, C(0x4c3e31), 2, 33, 8, 33, -41);
                    Poly(g, b.Enemy ? Red : C(0x4b8279), 34, -41, 50, -40, 46, -25, 34, -27);
                    break;
                case BuildingType.Tower: Tower(g); break;
                case BuildingType.Wall: Wall(g); break;
                case BuildingType.Farm: Field(g, b.Crop); break;
                case BuildingType.Grove: Grove(g, b.Crop); break;
                case BuildingType.Quarry: Quarry(g); break;
                case BuildingType.Pulse: PulseTower(g); break;
                case BuildingType.Warehouse:
                    House(g, .85f, b.Enemy ? C(0x8e5345) : C(0x636f5d), C(0xefc18b));
                    for (int i = 0; i < 3; i++)
                    {
                        Rect(g, C(0x96704c), 5 + i * 9, -2 - i % 2 * 7, 10, 9);
                        Line(g, C(0xe4ba7b), 1, 6 + i * 9, -i % 2 * 7, 12 + i * 9, 4 - i % 2 * 7);
                    }
                    break;
                case BuildingType.House:
                    House(g, .71f, C(0x906657), C(0xf4d29b));
                    Rect(g, C(0xb2885d), -27, 1, 17, 7);
                    Line(g, C(0x624939), 2, -26, 8, -26, 13);
                    Line(g, C(0x624939), 2, -11, 8, -11, 13);
                    break;
            }
            if (b.Enemy && b.Type != BuildingType.Barracks)
            {
                Line(g, C(0x4c3e31), 2, 25, 3, 25, -40);
                Poly(g, Red, 25, -40, 42, -38, 38, -25, 25, -27);
            }
            g.Restore(s);
        }

        static void Grove(Graphics g, CropStage stage)
        {
            Poly(g, C(0x79674b), -33, 13, -26, -19, 27, -19, 37, 12, 27, 21, -27, 20);
            Line(g, C(0xb69868), 2, -28, 12, 26, 13);
            for (int i = 0; i < 5; i++)
            {
                float x = -24 + i * 12, y = i % 2 == 0 ? 4 : -5;
                Oval(g, C(0x544936), x - 5, y - 3, 11, 5);
                if (stage != CropStage.Empty) Tree(g, x, y, stage == CropStage.Ripe ? .46f : .20f, true, i % 3);
            }
            Line(g, C(0x60503a), 2, -26, 11, -26, 20);
            Line(g, C(0x60503a), 2, 29, 12, 29, 20);
        }

        static void Quarry(Graphics g)
        {
            Poly(g, C(0x64594b), -36, 10, -25, -22, 27, -22, 37, 12, 28, 20, -28, 20);
            Rock(g, 12, -5, .7f); Rock(g, 28, 5, .42f);
            Line(g, C(0x6c4935), 3, -22, 13, -22, -37);
            Line(g, C(0xa6865f), 4, -23, -32, 12, -31);
            Line(g, C(0xa68d66), 2, 11, -31, 11, -10);
            Rect(g, C(0x3f4541), 6, -12, 10, 9);
            Line(g, C(0x988878), 1.5f, -23, 17, 21, 13);
        }

        static void PulseTower(Graphics g)
        {
            Poly(g, C(0x354f52), -26, 0, -18, -18, 16, -18, 26, -1, 15, 11, -17, 11);
            Poly(g, C(0x6b9293), -15, 3, -12, -42, 12, -42, 17, 3);
            Rect(g, C(0x2c424a), -5, -38, 11, 42);
            Line(g, C(0x9be6f2), 2.5f, 0, -32, 0, -6);
            Oval(g, A(65, C(0x91dff5)), -24, -76, 48, 45);
            Poly(g, C(0x70c9e1), 0, -71, 15, -52, 0, -36, -15, -52);
            Poly(g, C(0xc8f4f8), 0, -71, 2, -53, 0, -36, -15, -52);
            Ring(g, A(190, C(0xa9e5f3)), 1.25f, -23, -57, 46, 14);
        }

        public static void GearSprite(Graphics g, Equipment item)
        {
            Color accent = item.Tier == 3 ? C(0xb8a2ff) : item.Tier == 2 ? Jade : Amber;
            Poly(g, Ink, 0, -18, 13, -6, 0, 7, -13, -6);
            Icon(g, item.Kind == GearKind.Kit ? "medic" : item.Kind == GearKind.Armor ? "guard" : item.Kind == GearKind.Bow ? "archer" : "swords", -9, -15, 18, accent);
            Oval(g, A(103, accent), -11, 7, 22, 3);
        }

        static void Field(Graphics g, CropStage stage)
        {
            Poly(g, C(0x483c30), -36, 17, -27, -24, 27, -24, 37, 17, 25, 24, -28, 24);
            Poly(g, C(0x806342), -35, 13, -27, -26, 27, -26, 36, 12, 25, 20, -28, 20);
            for (int row = 0; row < 5; row++)
            {
                float y = -20 + row * 8, start = -23 - row * 1.5f, end = 24 + row;
                Line(g, C(0x594431), 4.2f, start, y + 3, end, y + 3);
                Line(g, C(0xae8856), 1, start + .7f, y + 5, end, y + 5);
                if (stage == CropStage.Empty) continue;
                for (int i = 0; i < 8; i++)
                {
                    float x = start + 3 + i * (end - start - 6) / 7;
                    Color color = stage == CropStage.Ripe ? C((i + row) % 3 == 0 ? 0xf3d896 : 0xd1b36d) : C((i + row) % 2 == 0 ? 0x9ab574 : 0x7c9d70);
                    float height = stage == CropStage.Ripe ? 7 : 4;
                    Line(g, color, 1.2f, x, y + 3, x + 1.2f, y + 2 - height);
                    Oval(g, color, x + .2f, y - height, 2.9f, height * .61f);
                }
            }
            Line(g, C(0xc6a273), 2.4f, -27, -18, -27, -29);
            Rect(g, C(0xd5b880), -29, -31, 10, 5);
        }

        public static void BuildingSmoke(Graphics g, Building b, float time)
        {
            if (!b.Ready || !b.Alive || (b.Type != BuildingType.Hall && b.Type != BuildingType.Clinic)) return;
            for (int i = 0; i < 4; i++)
            {
                float f = (time * .32f + i * .238f) % 1;
                Oval(g, A((int)(36 * (1 - f)), Paper), b.Pos.X + 22 + f * 19, b.Pos.Y - 45 - f * 40, 3 + 12 * f, 4 + 9 * f);
            }
        }

        static void House(Graphics g, float size, Color roof, Color lantern)
        {
            var s = g.Save(); g.ScaleTransform(size, size);
            Poly(g, C(0x4b4e40), -39, -2, -31, -16, 36, -16, 43, -4, 32, 13, -28, 14);
            Poly(g, C(0x8b8368), -33, -3, 34, -4, 32, 9, -30, 10, -39, 4);
            Poly(g, C(0xb29c75), -29, -35, 27, -35, 28, 4, -27, 5);
            Poly(g, C(0x72604b), 27, -35, 36, -26, 37, -6, 28, 4);
            Line(g, C(0x655444), 4, -27, -30, -27, 3);
            Line(g, C(0x655444), 3, 25, -29, 25, 2);
            Line(g, C(0xc9ad81), 2, -29, 5, 27, 5);
            Rect(g, C(0x483e34), -8, -26, 15, 30);
            Rect(g, C(0x61503e), -5, -24, 9, 26);
            Line(g, C(0xaa8461), 1, -2, -20, -2, 1);
            Rect(g, C(0x5d4b36), -23, -23, 11, 11); Rect(g, C(0xddae6c), -21, -21, 7, 7); Line(g, C(0x69533c), 1, -18, -21, -18, -14);
            Rect(g, C(0x5d4b36), 13, -24, 10, 11); Rect(g, C(0xce9d62), 15, -22, 6, 7);
            Poly(g, C(0x484237), -14, 5, 13, 5, 19, 16, -19, 16);
            Line(g, C(0x9e8a68), 2, -17, 13, 17, 13); Line(g, C(0xbaa17a), 2, -14, 8, 14, 8);
            Poly(g, C(0x2b3c39), -40, -32, -31, -37, -20, -54, 20, -57, 34, -40, 43, -35, 37, -28, 16, -29, -21, -27);
            Poly(g, roof, -39, -34, -29, -41, -20, -54, 19, -57, 12, -46, 27, -34, 33, -31, -22, -29);
            Poly(g, Blend(roof, Ink, .28f), 19, -57, 33, -40, 43, -35, 34, -31, 27, -34, 12, -46);
            for (int i = 0; i < 10; i++)
            {
                float x = -19 + i * 4;
                Line(g, Blend(roof, Ink, .28f), 1, x, -53 - i * .26f, x - 13 + i * 2.1f, -32);
                Line(g, Blend(roof, Paper, .28f), .75f, x + 1, -53 - i * .26f, x - 12 + i * 2.1f, -33);
            }
            Line(g, C(0x9ca693), 2, -21, -55, 19, -58);
            Line(g, C(0xd0b084), 1.4f, -38, -32, 32, -31);
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * 32;
                Line(g, C(0x5f4937), 1, x, -30, x, -23);
                Oval(g, A(44, lantern), x - 7, -30, 14, 18);
                Oval(g, lantern, x - 3, -25, 6, 8);
            }
            g.Restore(s);
        }

        static void Tower(Graphics g)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                Line(g, C(0x4d3d32), 6, i * 15, 7, i * 9, -47);
                Line(g, C(0x9e7952), 2, i * 15 - 1, 5, i * 9 - 1, -42);
                Line(g, C(0x7f6248), 3, i * 11, 1, -i * 10, -31);
            }
            Rect(g, C(0x503e32), -15, -51, 31, 16); Rect(g, C(0xa98358), -16, -43, 33, 6);
            Rect(g, C(0xf1bc73), -9, -53, 18, 8);
            for (int i = -7; i <= 9; i += 5) Line(g, C(0x6e533d), 1.4f, i, -53, i, -42);
            Poly(g, C(0x304942), -21, -52, -14, -57, -2, -72, 9, -70, 22, -53, 15, -49, -17, -49);
            Poly(g, C(0x799084), -21, -52, -14, -57, -2, -72, 9, -70, 6, -61, 15, -51);
            Line(g, C(0xa9b49b), 1.5f, -4, -72, 9, -71);
            Line(g, C(0xc49c68), 1.7f, -19, -51, 16, -50);
        }

        static void Wall(Graphics g)
        {
            Line(g, C(0x574534), 4, -15, -2, 17, 6);
            for (int i = 0; i < 6; i++)
            {
                int x = -16 + i * 6, y = i - 4;
                Poly(g, C(i % 2 == 0 ? 0x987a4f : 0xa88a5b), x, y + 9, x, y - 16, x + 2.8f, y - 24, x + 5.5f, y - 17, x + 5.5f, y + 10);
                Line(g, C(0x704f37), 1, x + 4, y + 7, x + 4, y - 15);
            }
            Line(g, C(0x594635), 2.7f, -16, -12, 20, -6);
            Line(g, C(0x634d37), 2.7f, -16, -2, 20, 4);
        }

        public static void UnitGround(Graphics g, PointF p, bool selected, float scale)
        {
            if (selected) { Oval(g, A(61, Jade), p.X - 15 * scale, p.Y - 8 * scale, 30 * scale, 15 * scale); Ring(g, Jade, 1.5f * scale, p.X - 15 * scale, p.Y - 8 * scale, 30 * scale, 15 * scale); }
            else Oval(g, A(84, Ink), p.X - 9 * scale, p.Y - 3 * scale, 24 * scale, 9 * scale);
        }

        public static void UnitSprite(Graphics g, Unit u, float workSwing)
        {
            var s = g.Save();
            if (u.Role == Role.Siege && !u.Down)
            {
                g.ScaleTransform(u.Facing, 1);
                Oval(g, C(0x332a26), -18, -8, 12, 12); Oval(g, C(0x332a26), 5, -8, 12, 12);
                Poly(g, C(0x82493e), -17, -4, -20, -16, -11, -23, 9, -21, 19, -10, 20, -5);
                Line(g, C(0xd58975), 3, -11, -15, 18, -21);
                Poly(g, C(0xf1977c), -3, -31, 8, -24, 0, -17, -8, -24);
                g.Restore(s); return;
            }
            Color dark = u.Enemy ? C(0x593b36) : u.Role == Role.Worker ? C(0x76664a) : C(0x27554f);
            Color cloth = u.Enemy ? C(0xb0604e) : u.Role == Role.Worker ? C(0xccad6d) : u.Role == Role.Medic ? C(0xd2e4bc) : u.Role == Role.Archer ? C(0x79bda3) : C(0x63aaa0);
            if (u.Role == Role.Pikeman) cloth = C(0xc4ad75);
            if (u.Role == Role.Crossbowman) cloth = C(0x91afd2);
            if (u.Role == Role.Engineer) cloth = C(0xd2a15d);
            if (!u.Enemy && u.EquipmentEra > 0)
                cloth = Blend(cloth, u.EquipmentEra == 1 ? C(0xccbb76) : u.EquipmentEra == 2 ? C(0x9eb3dc) : C(0x94eaff), .55f);
            if (u.Down)
            {
                g.RotateTransform(13);
                Line(g, dark, 6, -13, -3, 8, -3); Line(g, cloth, 4, -10, -5, 6, -5); Oval(g, C(0xd49971), -17, -8, 7, 7);
                g.Restore(s); return;
            }
            float bob = u.Moving ? (float)Math.Sin(u.Stride) * 1.5f : 0;
            float step = u.Moving ? (float)Math.Sin(u.Stride) * 4 : 0;
            g.TranslateTransform(u.Facing * u.Swing * 19, bob);
            g.ScaleTransform(u.Facing * (u.Role == Role.Brute ? 1.2f : 1), u.Role == Role.Brute ? 1.2f : 1);
            Line(g, C(0x272c29), 3.6f, -3, -10, -5 + step, -.3f);
            Line(g, C(0x303732), 3.6f, 3, -10, 4 - step, 1);
            Poly(g, dark, -7, -20, 7, -20, 8, -9, 1, -6, -6, -8, -8, -13);
            Poly(g, u.Hit > .075f ? Blend(cloth, Paper, .53f) : cloth, -6, -20, 3, -21, 6, -17, 3, -12, -7, -12);
            Line(g, C(0xd8bc8c), 1.2f, -7, -12, 5, -11);
            Oval(g, C(0xb98265), -4.7f, -27.5f, 9.9f, 9.6f);
            Oval(g, C(0xe0ae83), -4.1f, -26.5f, 7.2f, 7.2f);
            if (u.Role == Role.Worker) Poly(g, C(0xe2bd78), -10, -23, -3, -30, 1, -31, 10, -24, 5, -22);
            else
            {
                Poly(g, dark, -6, -23, -6, -27, -2, -31, 4, -30, 7, -25, 6, -23);
                Line(g, cloth, 1.6f, -5, -25, 6, -25);
            }
            if (u.Passenger != null) { Line(g, C(0xd1ad7c), 5, -9, -28, 10, -24); Oval(g, C(0xdea67e), 8, -28, 6, 6); }
            else if (u.Ranged)
            {
                if (u.EquipmentEra >= (int)Era.Industrial)
                {
                    Color weapon = u.EquipmentEra == (int)Era.Future ? C(0xa4eaff) : C(0xc5ad80);
                    Line(g, C(0x3b4846), 5, 4, -15, 20, -14);
                    Line(g, weapon, 2.2f, 8, -16, 23, -15);
                    Line(g, weapon, 1.3f, 13, -20, 14, -10);
                }
                else if (u.Role == Role.Crossbowman)
                {
                    Line(g, C(0x7d563b), 3.5f, 5, -14, 20, -14);
                    Line(g, C(0xe1bc7d), 1.7f, 14, -22, 22, -14);
                    Line(g, C(0xe1bc7d), 1.7f, 22, -14, 14, -7);
                    Line(g, C(0xe4cf9c), 1, 14, -21, 14, -7);
                }
                else
                {
                    using (var p = new Pen(C(0xe1bc7d), 1.6f)) g.DrawArc(p, 3, -23, 15, 19, -77, 154);
                    Line(g, C(0xe4cf9c), .8f, 12, -22, 12, -6);
                }
            }
            else if (u.Role == Role.Medic)
            {
                Rect(g, C(0x35564b), 5, -18, 10, 10);
                Rect(g, C(0xa7e6c9), 9, -17, 2, 8);
                Rect(g, C(0xa7e6c9), 6, -14, 8, 2);
            }
            else if (u.Role == Role.Engineer)
            {
                Rect(g, C(0x795637), -11, -17, 7, 8);
                float hammerY = -25 + u.Swing * 42;
                Line(g, C(0xb98c5c), 2.5f, 6, -11, 14, hammerY + 3);
                Line(g, C(0xe0d8c2), 4, 10, hammerY - 2, 18, hammerY + 3);
            }
            else if (u.Role == Role.Pikeman)
            {
                float tipY = -26 + u.Swing * 35;
                Color tip = u.EquipmentEra == (int)Era.Future ? C(0x9fedff) : Paper;
                Line(g, C(0x99794d), 2.3f, -12, -5, 20, tipY + 3);
                Poly(g, tip, 27, tipY - 3, 22, tipY + 7, 17, tipY + 1);
            }
            else if (u.Role != Role.Worker)
            {
                Poly(g, dark, -11, -17, -4, -19, 2, -15, 1, -8, -5, -4, -12, -9);
                Line(g, cloth, 1.4f, -10, -16, -5, -17); Line(g, u.EquipmentEra == (int)Era.Future ? C(0x9fedff) : Paper, 1.7f, 9, -11, 13 + u.Swing * 34, -25 + u.Swing * 47);
                Line(g, C(0xd5a968), 1.3f, 7, -13, 12, -11);
            }
            else if (u.Cargo > 0)
            {
                Rect(g, C(0x7d593d), -12, -19, 7, 12);
                Line(g, C(0xe0b875), 1.5f, -12, -16, -6, -16);
            }
            else if (u.Job == Job.Gather || u.Job == Job.Farm)
            {
                Line(g, C(0xba9966), 2, 7, -12, 14, -22 + workSwing); Line(g, C(0xacb5a2), 2, 11, -25 + workSwing, 17, -19 + workSwing);
            }
            g.Restore(s);
        }
    }
}
