using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Cevirgec
{
    /// <summary>
    /// Yüzen çark (balon) için kararlı, okunaklı ve kontrast garantili renk teması.
    /// </summary>
    internal sealed class WheelTheme
    {
        public Color SurfaceBg;
        public Color CenterBg;
        public Color RingStart;
        public Color RingEnd;
        public Color NormalText;
        public Color HoverText;
        public Color Divider;
        public bool IsCustom;

        public static readonly string[] ShapeNames = new string[] {
            "Yuvarlak (Daire)",
            "Kare (Yumuşak Köşeli)",
            "Altıgen (Hexagon)",
            "Kalp",
            "Elmas (Baklava)",
            "Yıldız (5 Köşe)",
            "Sekizgen",
            "Kalkan"
        };

        public static readonly string[] FrameStyleNames = new string[] {
            "Geçişli (Gradient)",
            "Düz Tek Renk",
            "Çift Çizgi",
            "Kesik Çizgi",
            "Parlak / Glow",
            "Çerçevesiz"
        };

        public static readonly string[] LogoHarmonyNames = new string[] {
            "Otomatik (Temaya uyumlu)",
            "Tam tema tonu (Duotone)",
            "Hafif tema uyumu",
            "Orijinal renkler"
        };

        public static readonly string[] WheelPresetIds = new string[] {
            "night", "ocean", "purple", "emerald", "amber", "crimson", "light"
        };

        public static readonly string[] WheelPresetNames = new string[] {
            "Gece / Mint (Varsayılan)",
            "Derin Okyanus (Mavi)",
            "Mor Stüdyo",
            "Zümrüt (Koyu Yeşil)",
            "Kömür & Kehribar",
            "Koyu Yakut",
            "Açık (Gündüz)"
        };

        public static void GetWheelPresetColors(string id, out Color bg, out Color ring1, out Color ring2)
        {
            AppThemePalette p = AppThemePalette.GetPreset(id, null, null);
            bg = p.IsLight ? p.Surface : p.Bg;
            ring1 = p.Accent;
            ring2 = p.Cyan;
        }

        /// <summary>
        /// Ic logoyu balonun aktif temasina gore uyarlar.
        /// Varsayilan balon.png icin gomulu yesil kare cerceve temizlenir ve "C." amblemi
        /// aktif temaya (renk gecisi + arka plan) birebir uyarlanir.
        /// </summary>
        public static Bitmap BuildThemedLogo(Image source, WheelTheme th, int harmonyMode, bool isDefaultLogo, bool manualThemeActive)
        {
            return BuildThemedLogo(source, th, harmonyMode, isDefaultLogo, manualThemeActive, 0);
        }

        public static Bitmap BuildThemedLogo(Image source, WheelTheme th, int harmonyMode, bool isDefaultLogo, bool manualThemeActive, int shapeId)
        {
            if (source == null || th == null) return null;
            const int sz = 256;
            Bitmap outBmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            // Mod 3 = Orijinal renkler
            if (harmonyMode == 3)
            {
                using (Graphics g = Graphics.FromImage(outBmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    g.DrawImage(source, 0, 0, sz, sz);
                }
                return outBmp;
            }

            // Varsayilan balon.png + Otomatik/Duotone/Hafif: gomulu kare cerceveyi sil, C. amblemini temayla renklendir
            if (isDefaultLogo && (harmonyMode == 0 || harmonyMode == 1 || harmonyMode == 2))
            {
                double bgLum = (0.299 * th.CenterBg.R + 0.587 * th.CenterBg.G + 0.114 * th.CenterBg.B) / 255.0;
                bool isLightBg = bgLum > 0.58;
                // Orijinal logo.ico isik yonu: sol-ustte yumusak parlak isilti, orta-sagda derin golge, sag-altta hafif renk yansimasi
                Color bgTopLeft = isLightBg
                    ? DarkUi.Blend(th.CenterBg, th.RingStart, 0.20)
                    : DarkUi.Blend(th.CenterBg, th.RingStart, 0.30);
                Color bgMid = isLightBg
                    ? DarkUi.Blend(th.CenterBg, Color.White, 0.12)
                    : DarkUi.Blend(th.CenterBg, Color.Black, 0.28);
                Color bgBotRight = isLightBg
                    ? DarkUi.Blend(th.CenterBg, th.RingEnd, 0.16)
                    : DarkUi.Blend(th.CenterBg, th.RingEnd, 0.20);

                using (Bitmap inner = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    // balon.png'nin gomulu dis kare cercevesini (%12.5 kenar) disarida birakip C. amblemini ortala
                    using (Graphics gi = Graphics.FromImage(inner))
                    {
                        gi.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gi.SmoothingMode = SmoothingMode.AntiAlias;
                        gi.Clear(Color.Transparent);
                        float cropFrac = 0.128f;
                        float sw = source.Width * (1f - cropFrac * 2f);
                        float sh = source.Height * (1f - cropFrac * 2f);
                        RectangleF srcRect = new RectangleF(source.Width * cropFrac, source.Height * cropFrac, sw, sh);
                        // Dar koseli sekillerde (Kalp, Elmas, Yildiz, Kalkan) amblemi biraz daha ortada tut ki kesilmesin
                        float insetFrac = 0.08f;
                        float offsetY = 0f;
                        if (shapeId == 3) { insetFrac = 0.18f; offsetY = 0.02f; } // Kalp
                        else if (shapeId == 4) { insetFrac = 0.21f; }             // Elmas
                        else if (shapeId == 5) { insetFrac = 0.27f; offsetY = 0.03f; } // Yildiz
                        else if (shapeId == 7) { insetFrac = 0.16f; offsetY = -0.02f; } // Kalkan
                        RectangleF dstRect = new RectangleF(sz * insetFrac, sz * (insetFrac + offsetY), sz * (1f - insetFrac * 2f), sz * (1f - insetFrac * 2f));
                        gi.DrawImage(source, dstRect, srcRect, GraphicsUnit.Pixel);
                    }

                    System.Drawing.Imaging.BitmapData srcData = inner.LockBits(
                        new Rectangle(0, 0, sz, sz),
                        System.Drawing.Imaging.ImageLockMode.ReadOnly,
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    System.Drawing.Imaging.BitmapData dstData = outBmp.LockBits(
                        new Rectangle(0, 0, sz, sz),
                        System.Drawing.Imaging.ImageLockMode.WriteOnly,
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);

                    try
                    {
                        int byteCount = Math.Abs(srcData.Stride) * sz;
                        byte[] srcBytes = new byte[byteCount];
                        byte[] dstBytes = new byte[byteCount];
                        Marshal.Copy(srcData.Scan0, srcBytes, 0, byteCount);

                        double origBlend = (harmonyMode == 2) ? 0.32 : 0.0;
                        int stride = Math.Abs(srcData.Stride);

                        for (int y = 0; y < sz; y++)
                        {
                            double ny = (double)y / (sz - 1);
                            for (int x = 0; x < sz; x++)
                            {
                                double nx = (double)x / (sz - 1);
                                int idx = y * stride + x * 4;
                                byte b = srcBytes[idx];
                                byte gC = srcBytes[idx + 1];
                                byte r = srcBytes[idx + 2];
                                byte a = srcBytes[idx + 3];

                                // Orijinal logo.ico ic aydinlatmasi: sol-ust koseden yumusak isik yayilimi + sag-altta derin koyu ton
                                double dTL = Math.Sqrt(nx * nx + ny * ny);
                                double dBR = Math.Sqrt((1.0 - nx) * (1.0 - nx) + (1.0 - ny) * (1.0 - ny));
                                double tlBloom = Math.Pow(Clamp(1.0 - dTL / 1.05, 0.0, 1.0), 1.85);
                                double brBloom = Math.Pow(Clamp(1.0 - dBR / 0.85, 0.0, 1.0), 2.15);
                                Color baseBg = DarkUi.Blend(bgMid, bgTopLeft, tlBloom * 0.92);
                                baseBg = DarkUi.Blend(baseBg, bgBotRight, brBloom * 0.58);

                                // Yumsak ic dikdortgen maskesi (olasi kalan cerceve izlerini tamamen temizler)
                                double edgeMask = 1.0;
                                double edgeDist = Math.Min(Math.Min(nx, 1.0 - nx), Math.Min(ny, 1.0 - ny));
                                if (edgeDist < 0.085) edgeMask = 0.0;
                                else if (edgeDist < 0.145) edgeMask = (edgeDist - 0.085) / 0.060;

                                // C. amblemini koyu lacivert zeminden ayikla
                                double maxC = Math.Max(r, Math.Max(gC, b)) / 255.0;
                                double minC = Math.Min(r, Math.Min(gC, b)) / 255.0;
                                double sat = maxC > 0.01 ? (maxC - minC) / maxC : 0.0;
                                double lum = (0.299 * r + 0.587 * gC + 0.114 * b) / 255.0;

                                double glyphStrength = 0.0;
                                if (a > 12 && edgeMask > 0.0)
                                {
                                    // Amblem parlak/canli yesil-turkuaz; zemin koyu dusuk doygunluklu lacivert
                                    double sig = Math.Max(lum * 1.15, maxC * 0.92) + sat * 0.28;
                                    glyphStrength = Clamp((sig - 0.36) / 0.38, 0.0, 1.0);
                                    glyphStrength = glyphStrength * glyphStrength * (3.0 - 2.0 * glyphStrength);
                                    glyphStrength *= (a / 255.0) * edgeMask;
                                }

                                // Aktif temaya gore amblem rengi (parlak highlight + RingStart->RingEnd gecisi)
                                Color themeGlyph = DarkUi.Blend(th.RingStart, th.RingEnd, Clamp(nx * 0.35 + ny * 0.65, 0.0, 1.0));
                                if (lum > 0.72)
                                    themeGlyph = DarkUi.Blend(themeGlyph, isLightBg ? Color.Black : Color.White, isLightBg ? 0.12 : 0.22);
                                else if (lum < 0.45)
                                    themeGlyph = DarkUi.Blend(themeGlyph, th.CenterBg, 0.28);

                                if (origBlend > 0.0)
                                {
                                    Color orig = Color.FromArgb(r, gC, b);
                                    themeGlyph = DarkUi.Blend(themeGlyph, orig, origBlend);
                                }

                                Color finalCol = DarkUi.Blend(baseBg, themeGlyph, glyphStrength);
                                dstBytes[idx] = finalCol.B;
                                dstBytes[idx + 1] = finalCol.G;
                                dstBytes[idx + 2] = finalCol.R;
                                dstBytes[idx + 3] = 255;
                            }
                        }

                        Marshal.Copy(dstBytes, 0, dstData.Scan0, byteCount);
                    }
                    finally
                    {
                        inner.UnlockBits(srcData);
                        outBmp.UnlockBits(dstData);
                    }
                }
                return outBmp;
            }

            // Ozel yuklenen logo/fotograf:
            // Mod 0 = Otomatik (manuel tema seciliyse hafif %22 uyum; resimden oto ise dogal renkler)
            // Mod 1 = Tam tema tonu (Duotone)
            // Mod 2 = Hafif tema uyumu (%36)
            using (Bitmap work = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics gw = Graphics.FromImage(work))
                {
                    gw.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gw.SmoothingMode = SmoothingMode.AntiAlias;
                    gw.Clear(Color.Transparent);
                    gw.DrawImage(source, 0, 0, sz, sz);
                }

                double blendAmt = 0.0;
                bool duotone = false;
                if (harmonyMode == 1) { duotone = true; }
                else if (harmonyMode == 2) { blendAmt = 0.36; }
                else if (harmonyMode == 0 && manualThemeActive) { blendAmt = 0.20; }

                if (!duotone && blendAmt <= 0.001)
                {
                    using (Graphics go = Graphics.FromImage(outBmp))
                    {
                        go.Clear(Color.Transparent);
                        go.DrawImageUnscaled(work, 0, 0);
                    }
                    return outBmp;
                }

                System.Drawing.Imaging.BitmapData srcData = work.LockBits(
                    new Rectangle(0, 0, sz, sz),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                System.Drawing.Imaging.BitmapData dstData = outBmp.LockBits(
                    new Rectangle(0, 0, sz, sz),
                    System.Drawing.Imaging.ImageLockMode.WriteOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);

                try
                {
                    int stride = Math.Abs(srcData.Stride);
                    int byteCount = stride * sz;
                    byte[] srcBytes = new byte[byteCount];
                    byte[] dstBytes = new byte[byteCount];
                    Marshal.Copy(srcData.Scan0, srcBytes, 0, byteCount);

                    for (int y = 0; y < sz; y++)
                    {
                        double ny = (double)y / (sz - 1);
                        for (int x = 0; x < sz; x++)
                        {
                            double nx = (double)x / (sz - 1);
                            int idx = y * stride + x * 4;
                            byte b = srcBytes[idx];
                            byte gC = srcBytes[idx + 1];
                            byte r = srcBytes[idx + 2];
                            byte a = srcBytes[idx + 3];

                            if (a == 0)
                            {
                                dstBytes[idx + 3] = 0;
                                continue;
                            }

                            double lum = (0.299 * r + 0.587 * gC + 0.114 * b) / 255.0;
                            Color themeGrad = DarkUi.Blend(th.RingStart, th.RingEnd, Clamp(nx * 0.4 + ny * 0.6, 0.0, 1.0));
                            Color finalCol;
                            if (duotone)
                            {
                                if (lum < 0.5)
                                    finalCol = DarkUi.Blend(th.CenterBg, themeGrad, lum * 2.0);
                                else
                                    finalCol = DarkUi.Blend(themeGrad, Color.White, (lum - 0.5) * 0.72);
                            }
                            else
                            {
                                Color orig = Color.FromArgb(r, gC, b);
                                Color wash = DarkUi.Blend(th.CenterBg, themeGrad, Clamp(lum * 1.15, 0.0, 1.0));
                                finalCol = DarkUi.Blend(orig, wash, blendAmt);
                            }

                            dstBytes[idx] = finalCol.B;
                            dstBytes[idx + 1] = finalCol.G;
                            dstBytes[idx + 2] = finalCol.R;
                            dstBytes[idx + 3] = a;
                        }
                    }

                    Marshal.Copy(dstBytes, 0, dstData.Scan0, byteCount);
                }
                finally
                {
                    work.UnlockBits(srcData);
                    outBmp.UnlockBits(dstData);
                }
            }
            return outBmp;
        }

        public static GraphicsPath CreateShapePath(int shapeId, RectangleF bounds)
        {
            GraphicsPath path = new GraphicsPath();
            float x = bounds.X, y = bounds.Y, w = Math.Max(4f, bounds.Width), h = Math.Max(4f, bounds.Height);
            float cx = x + w * 0.5f, cy = y + h * 0.5f;
            float rx = w * 0.5f, ry = h * 0.5f;

            switch (shapeId)
            {
                case 1: // Orijinal logo stili yumuşak köşeli kare (r ≈ 0.215)
                {
                    float r = Math.Min(w, h) * 0.215f;
                    float d = r * 2f;
                    path.AddArc(x, y, d, d, 180f, 90f);
                    path.AddArc(x + w - d, y, d, d, 270f, 90f);
                    path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
                    path.AddArc(x, y + h - d, d, d, 90f, 90f);
                    path.CloseFigure();
                    break;
                }
                case 2: // Yumuşak Altıgen
                {
                    PointF[] pts = new PointF[6];
                    for (int i = 0; i < 6; i++)
                    {
                        double a = (-90.0 + i * 60.0) * Math.PI / 180.0;
                        pts[i] = new PointF(cx + (float)(rx * Math.Cos(a)), cy + (float)(ry * Math.Sin(a)));
                    }
                    AddRoundedPolygon(path, pts, 0.22f);
                    break;
                }
                case 3: // Kalp
                {
                    float topY = y + h * 0.30f;
                    float botY = y + h * 0.94f;
                    path.StartFigure();
                    path.AddBezier(
                        cx, topY,
                        cx - w * 0.12f, y + h * 0.04f,
                        x + w * 0.02f, y + h * 0.08f,
                        x + w * 0.04f, y + h * 0.38f);
                    path.AddBezier(
                        x + w * 0.04f, y + h * 0.38f,
                        x + w * 0.06f, y + h * 0.64f,
                        cx - w * 0.18f, y + h * 0.78f,
                        cx, botY);
                    path.AddBezier(
                        cx, botY,
                        cx + w * 0.18f, y + h * 0.78f,
                        x + w * 0.94f, y + h * 0.64f,
                        x + w * 0.96f, y + h * 0.38f);
                    path.AddBezier(
                        x + w * 0.96f, y + h * 0.38f,
                        x + w * 0.98f, y + h * 0.08f,
                        cx + w * 0.12f, y + h * 0.04f,
                        cx, topY);
                    path.CloseFigure();
                    break;
                }
                case 4: // Yumuşak Elmas / Baklava
                {
                    float r = Math.Min(w, h) * 0.03f;
                    PointF[] pts = new PointF[] {
                        new PointF(cx, y + r),
                        new PointF(x + w - r, cy),
                        new PointF(cx, y + h - r),
                        new PointF(x + r, cy)
                    };
                    AddRoundedPolygon(path, pts, 0.24f);
                    break;
                }
                case 5: // Yumuşak 5 Köşeli Yıldız
                {
                    PointF[] pts = new PointF[10];
                    for (int i = 0; i < 10; i++)
                    {
                        double rad = (i % 2 == 0) ? 1.0 : 0.50;
                        double a = (-90.0 + i * 36.0) * Math.PI / 180.0;
                        pts[i] = new PointF(cx + (float)(rx * rad * Math.Cos(a)), cy + (float)(ry * rad * Math.Sin(a)));
                    }
                    AddRoundedPolygon(path, pts, 0.22f);
                    break;
                }
                case 6: // Yumuşak Sekizgen
                {
                    PointF[] pts = new PointF[8];
                    for (int i = 0; i < 8; i++)
                    {
                        double a = (-67.5 + i * 45.0) * Math.PI / 180.0;
                        pts[i] = new PointF(cx + (float)(rx * Math.Cos(a)), cy + (float)(ry * Math.Sin(a)));
                    }
                    AddRoundedPolygon(path, pts, 0.24f);
                    break;
                }
                case 7: // Kalkan
                {
                    path.StartFigure();
                    path.AddLine(x + w * 0.14f, y + h * 0.08f, x + w * 0.86f, y + h * 0.08f);
                    AddQuadratic(path, x + w * 0.94f, y + h * 0.08f, x + w * 0.92f, y + h * 0.24f);
                    path.AddBezier(
                        x + w * 0.92f, y + h * 0.24f,
                        x + w * 0.90f, y + h * 0.64f,
                        cx + w * 0.22f, y + h * 0.84f,
                        cx, y + h * 0.96f);
                    path.AddBezier(
                        cx, y + h * 0.96f,
                        cx - w * 0.22f, y + h * 0.84f,
                        x + w * 0.10f, y + h * 0.64f,
                        x + w * 0.08f, y + h * 0.24f);
                    AddQuadratic(path, x + w * 0.06f, y + h * 0.08f, x + w * 0.14f, y + h * 0.08f);
                    path.CloseFigure();
                    break;
                }
                default: // Yuvarlak (Daire)
                {
                    path.AddEllipse(bounds);
                    break;
                }
            }
            return path;
        }

        private static void AddRoundedPolygon(GraphicsPath path, PointF[] pts, float cornerFrac)
        {
            if (pts == null || pts.Length < 3) return;
            float t = Math.Max(0.05f, Math.Min(0.45f, cornerFrac));
            int n = pts.Length;
            PointF[] starts = new PointF[n];
            PointF[] ends = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                PointF prev = pts[(i + n - 1) % n];
                PointF curr = pts[i];
                PointF next = pts[(i + 1) % n];
                starts[i] = new PointF(curr.X + (prev.X - curr.X) * t, curr.Y + (prev.Y - curr.Y) * t);
                ends[i] = new PointF(curr.X + (next.X - curr.X) * t, curr.Y + (next.Y - curr.Y) * t);
            }
            path.StartFigure();
            for (int i = 0; i < n; i++)
            {
                PointF curr = pts[i];
                if (i > 0) path.AddLine(ends[i - 1], starts[i]);
                float c1x = starts[i].X + (2f / 3f) * (curr.X - starts[i].X);
                float c1y = starts[i].Y + (2f / 3f) * (curr.Y - starts[i].Y);
                float c2x = ends[i].X + (2f / 3f) * (curr.X - ends[i].X);
                float c2y = ends[i].Y + (2f / 3f) * (curr.Y - ends[i].Y);
                path.AddBezier(starts[i].X, starts[i].Y, c1x, c1y, c2x, c2y, ends[i].X, ends[i].Y);
            }
            path.CloseFigure();
        }

        private static void AddQuadratic(GraphicsPath path, float cx, float cy, float ex, float ey)
        {
            PointF last = path.PointCount > 0 ? path.GetLastPoint() : new PointF(cx, cy);
            float c1x = last.X + (2f / 3f) * (cx - last.X);
            float c1y = last.Y + (2f / 3f) * (cy - last.Y);
            float c2x = ex + (2f / 3f) * (cx - ex);
            float c2y = ey + (2f / 3f) * (cy - ey);
            path.AddBezier(last.X, last.Y, c1x, c1y, c2x, c2y, ex, ey);
        }

        public static void DrawLogoInsideShape(
            Graphics g,
            Image logo,
            int shapeId,
            RectangleF shapeBounds,
            int frameStyle,
            float frameThick)
        {
            if (g == null || logo == null) return;
            int srcW, srcH;
            try { srcW = logo.Width; srcH = logo.Height; } catch { return; }
            if (srcW <= 0 || srcH <= 0 || shapeBounds.Width < 4f || shapeBounds.Height < 4f) return;

            float innerPad;
            if (frameStyle == 5 || frameThick <= 0.1f)
                innerPad = 0f;
            else if (frameStyle == 0)
            {
                float side = Math.Min(shapeBounds.Width, shapeBounds.Height);
                float bandW = Math.Max(3.6f, Math.Min(side * 0.12f, side * 0.056f + frameThick * 1.1f));
                innerPad = Math.Max(1.0f, bandW * 0.92f);
            }
            else if (frameStyle == 2)
                innerPad = Math.Max(1.0f, frameThick * 1.05f);
            else
                innerPad = Math.Max(0.5f, frameThick * 0.40f);

            RectangleF logoRect = RectangleF.Inflate(shapeBounds, -innerPad, -innerPad);
            if (logoRect.Width < 4f || logoRect.Height < 4f) return;

            using (GraphicsPath logoClip = CreateShapePath(shapeId, logoRect))
            {
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(logoClip, CombineMode.Intersect);
                    double srcRatio = (double)srcW / srcH;
                    double dstRatio = (double)logoRect.Width / logoRect.Height;
                    RectangleF drawRect = logoRect;
                    if (srcRatio > dstRatio)
                    {
                        float dw = (float)(logoRect.Height * srcRatio);
                        drawRect = new RectangleF(logoRect.X - (dw - logoRect.Width) * 0.5f, logoRect.Y, dw, logoRect.Height);
                    }
                    else if (srcRatio < dstRatio)
                    {
                        float dh = (float)(logoRect.Width / srcRatio);
                        drawRect = new RectangleF(logoRect.X, logoRect.Y - (dh - logoRect.Height) * 0.5f, logoRect.Width, dh);
                    }
                    g.DrawImage(logo, drawRect);
                }
                catch { }
                finally
                {
                    g.Restore(st);
                }
            }
        }

        public static void DrawWheelFrame(
            Graphics g,
            int shapeId,
            RectangleF bounds,
            WheelTheme th,
            int frameStyle,
            float thickness,
            string customColorHex)
        {
            if (g == null || th == null || frameStyle == 5 || thickness <= 0.1f) return; // Cercevesiz
            if (bounds.Width < 2f || bounds.Height < 2f) return;

            bool hasCustomColor = !string.IsNullOrWhiteSpace(customColorHex);
            Color c1 = hasCustomColor ? DarkUi.ParseHexColor(customColorHex, th.RingStart) : th.RingStart;
            Color c2 = hasCustomColor ? DarkUi.Blend(c1, th.RingEnd, 0.25) : th.RingEnd;

            using (GraphicsPath path = CreateShapePath(shapeId, bounds))
            {
                if (frameStyle == 0) // Orijinal logo.ico tasarimi: 3D yumusak isikli egimli cam cerceve (bevel)
                {
                    double bgLum = (0.299 * th.CenterBg.R + 0.587 * th.CenterBg.G + 0.114 * th.CenterBg.B) / 255.0;
                    bool isLightBg = bgLum > 0.58;
                    float side = Math.Min(bounds.Width, bounds.Height);
                    // Orijinal logo.ico olcusu: ~%9 genisliginde yumusak cerceve bandi
                    float bandW = Math.Max(3.6f, Math.Min(side * 0.12f, side * 0.056f + thickness * 1.1f));
                    float outerRimW = Math.Max(1.0f, Math.Min(2.0f, side * 0.011f));
                    float innerRimW = Math.Max(0.9f, Math.Min(1.8f, side * 0.009f));

                    // Sol-ust parlak isik -> orta koyu cam -> sag-alt yumusak renk yansimasi (3 nokta renk karisimi)
                    Color bevelTL = isLightBg ? DarkUi.Blend(c1, Color.White, 0.25) : DarkUi.Blend(c1, Color.White, 0.10);
                    Color bevelMid1 = isLightBg ? DarkUi.Blend(Color.White, c1, 0.30) : DarkUi.Blend(th.CenterBg, c1, 0.30);
                    Color bevelMid2 = isLightBg ? DarkUi.Blend(Color.White, c2, 0.26) : DarkUi.Blend(Color.Black, DarkUi.Blend(th.CenterBg, c2, 0.22), 0.20);
                    Color bevelBR = isLightBg ? DarkUi.Blend(c2, Color.White, 0.20) : DarkUi.Blend(th.CenterBg, c2, 0.72);

                    Color outerTL = isLightBg ? DarkUi.Blend(c1, Color.White, 0.35) : DarkUi.Blend(c1, Color.White, 0.22);
                    Color outerMid = isLightBg ? DarkUi.Blend(c1, c2, 0.5) : DarkUi.Blend(th.CenterBg, c1, 0.45);
                    Color outerBR = isLightBg ? DarkUi.Blend(c2, Color.White, 0.15) : DarkUi.Blend(c2, Color.White, 0.06);

                    Color innerTL = isLightBg
                        ? Color.FromArgb(180, DarkUi.Blend(c1, Color.White, 0.45).R, DarkUi.Blend(c1, Color.White, 0.45).G, DarkUi.Blend(c1, Color.White, 0.45).B)
                        : Color.FromArgb(165, DarkUi.Blend(th.CenterBg, c1, 0.60).R, DarkUi.Blend(th.CenterBg, c1, 0.60).G, DarkUi.Blend(th.CenterBg, c1, 0.60).B);
                    Color innerMid = Color.FromArgb(isLightBg ? 60 : 85, 0, 0, 0);
                    Color innerBR = isLightBg
                        ? Color.FromArgb(150, DarkUi.Blend(c2, Color.White, 0.30).R, DarkUi.Blend(c2, Color.White, 0.30).G, DarkUi.Blend(c2, Color.White, 0.30).B)
                        : Color.FromArgb(145, DarkUi.Blend(th.CenterBg, c2, 0.58).R, DarkUi.Blend(th.CenterBg, c2, 0.58).G, DarkUi.Blend(th.CenterBg, c2, 0.58).B);

                    // 1) Ana egimli cam cerceve bandi (4 durakli sol-ust isikli gradyan)
                    RectangleF bandBounds = RectangleF.Inflate(bounds, -bandW * 0.48f, -bandW * 0.48f);
                    if (bandBounds.Width > 8f && bandBounds.Height > 8f)
                    {
                        using (GraphicsPath bandPath = CreateShapePath(shapeId, bandBounds))
                        using (LinearGradientBrush bandGrad = new LinearGradientBrush(bounds, bevelTL, bevelBR, 45f))
                        {
                            ColorBlend cb = new ColorBlend(4);
                            cb.Positions = new float[] { 0.0f, 0.34f, 0.66f, 1.0f };
                            cb.Colors = new Color[] { bevelTL, bevelMid1, bevelMid2, bevelBR };
                            bandGrad.InterpolationColors = cb;
                            using (Pen bandPen = new Pen(bandGrad, bandW))
                            {
                                bandPen.LineJoin = LineJoin.Round;
                                bandPen.StartCap = LineCap.Round;
                                bandPen.EndCap = LineCap.Round;
                                g.DrawPath(bandPen, bandPath);
                            }
                        }
                    }

                    // 2) Ic yumusak koyu golge + ince cam parlama kenari
                    RectangleF innerEdgeBounds = RectangleF.Inflate(bounds, -(bandW - innerRimW * 0.35f), -(bandW - innerRimW * 0.35f));
                    if (innerEdgeBounds.Width > 8f && innerEdgeBounds.Height > 8f)
                    {
                        using (GraphicsPath innerPath = CreateShapePath(shapeId, innerEdgeBounds))
                        {
                            using (Pen shadow = new Pen(Color.FromArgb(isLightBg ? 34 : 130, 0, 0, 0), innerRimW + 1.8f))
                            {
                                shadow.LineJoin = LineJoin.Round;
                                g.DrawPath(shadow, innerPath);
                            }
                            using (LinearGradientBrush iGrad = new LinearGradientBrush(bounds, innerTL, innerBR, 45f))
                            {
                                ColorBlend icb = new ColorBlend(3);
                                icb.Positions = new float[] { 0.0f, 0.50f, 1.0f };
                                icb.Colors = new Color[] { innerTL, innerMid, innerBR };
                                iGrad.InterpolationColors = icb;
                                using (Pen innerRim = new Pen(iGrad, innerRimW))
                                {
                                    innerRim.LineJoin = LineJoin.Round;
                                    g.DrawPath(innerRim, innerPath);
                                }
                            }
                        }
                    }

                    // 3) Dis ince parlak cerceve hatti (sol-ust isik + sag-alt yansima)
                    using (LinearGradientBrush oGrad = new LinearGradientBrush(bounds, outerTL, outerBR, 45f))
                    {
                        ColorBlend ocb = new ColorBlend(3);
                        ocb.Positions = new float[] { 0.0f, 0.50f, 1.0f };
                        ocb.Colors = new Color[] { outerTL, outerMid, outerBR };
                        oGrad.InterpolationColors = ocb;
                        using (Pen outerRim = new Pen(oGrad, outerRimW))
                        {
                            outerRim.LineJoin = LineJoin.Round;
                            outerRim.StartCap = LineCap.Round;
                            outerRim.EndCap = LineCap.Round;
                            g.DrawPath(outerRim, path);
                        }
                    }
                }
                else if (frameStyle == 1) // Yumuşak Düz Tek Renk
                {
                    using (Pen softHalo = new Pen(Color.FromArgb(42, c1.R, c1.G, c1.B), thickness + 2.2f))
                    {
                        softHalo.LineJoin = LineJoin.Round;
                        softHalo.StartCap = LineCap.Round;
                        softHalo.EndCap = LineCap.Round;
                        g.DrawPath(softHalo, path);
                    }
                    using (Pen p = new Pen(c1, thickness))
                    {
                        p.LineJoin = LineJoin.Round;
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawPath(p, path);
                    }
                }
                else if (frameStyle == 2) // Yumuşak Çift Çizgi
                {
                    float t1 = Math.Max(1f, thickness * 0.65f);
                    float gap = Math.Max(2.5f, thickness * 1.15f);
                    using (Pen p1 = new Pen(Color.FromArgb(225, c1.R, c1.G, c1.B), t1))
                    {
                        p1.LineJoin = LineJoin.Round;
                        p1.StartCap = LineCap.Round;
                        p1.EndCap = LineCap.Round;
                        g.DrawPath(p1, path);
                    }
                    RectangleF inner = RectangleF.Inflate(bounds, -gap, -gap);
                    if (inner.Width > 6f && inner.Height > 6f)
                    {
                        using (GraphicsPath ip = CreateShapePath(shapeId, inner))
                        using (Pen p2 = new Pen(Color.FromArgb(215, c2.R, c2.G, c2.B), Math.Max(1f, thickness * 0.45f)))
                        {
                            p2.LineJoin = LineJoin.Round;
                            p2.StartCap = LineCap.Round;
                            p2.EndCap = LineCap.Round;
                            g.DrawPath(p2, ip);
                        }
                    }
                }
                else if (frameStyle == 3) // Kesik cizgi
                {
                    using (LinearGradientBrush grad = new LinearGradientBrush(bounds, c1, c2, 45f))
                    using (Pen p = new Pen(grad, thickness))
                    {
                        p.DashStyle = DashStyle.Dash;
                        p.DashCap = DashCap.Round;
                        p.LineJoin = LineJoin.Round;
                        g.DrawPath(p, path);
                    }
                }
                else if (frameStyle == 4) // Parlak / Glow
                {
                    for (int layer = 3; layer >= 1; layer--)
                    {
                        int alpha = layer == 3 ? 40 : (layer == 2 ? 85 : 150);
                        using (Pen glow = new Pen(Color.FromArgb(alpha, c1.R, c1.G, c1.B), thickness + layer * 2.2f))
                        {
                            glow.LineJoin = LineJoin.Round;
                            g.DrawPath(glow, path);
                        }
                    }
                    using (Pen core = new Pen(DarkUi.Blend(c1, Color.White, 0.35), Math.Max(1f, thickness * 0.7f)))
                    {
                        core.LineJoin = LineJoin.Round;
                        g.DrawPath(core, path);
                    }
                }
            }
        }

        public static WheelTheme CreateDefault()
        {
            return new WheelTheme
            {
                SurfaceBg = Color.FromArgb(245, 16, 22, 36),
                CenterBg = Color.FromArgb(255, 16, 22, 36),
                RingStart = Color.FromArgb(196, 249, 120),
                RingEnd = Color.FromArgb(45, 196, 180),
                NormalText = Color.FromArgb(242, 246, 252),
                HoverText = Color.FromArgb(14, 18, 30),
                Divider = Color.FromArgb(34, 255, 255, 255),
                IsCustom = false
            };
        }

        public static WheelTheme FromAppTheme(AppThemePalette p)
        {
            if (p == null) return CreateDefault();
            bool isLight = p.IsLight;
            Color bg = p.IsLight ? p.Surface : p.Bg;
            double midLum = 0.299 * ((p.Accent.R + p.Cyan.R) * 0.5) +
                            0.587 * ((p.Accent.G + p.Cyan.G) * 0.5) +
                            0.114 * ((p.Accent.B + p.Cyan.B) * 0.5);
            return new WheelTheme
            {
                SurfaceBg = Color.FromArgb(isLight ? 248 : 246, bg.R, bg.G, bg.B),
                CenterBg = Color.FromArgb(255, bg.R, bg.G, bg.B),
                RingStart = p.Accent,
                RingEnd = p.Cyan,
                NormalText = p.Text,
                HoverText = midLum > 148.0 ? Color.FromArgb(14, 18, 28) : Color.FromArgb(250, 252, 255),
                Divider = isLight ? Color.FromArgb(42, 0, 0, 0) : Color.FromArgb(36, 255, 255, 255),
                IsCustom = (p.Id != "night")
            };
        }

        public static WheelTheme FromCustomColors(Color bg, Color ring1, Color ring2)
        {
            double bgLum = 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B;
            bool isLightBg = bgLum > 148.0;
            double midLum = 0.299 * ((ring1.R + ring2.R) * 0.5) +
                            0.587 * ((ring1.G + ring2.G) * 0.5) +
                            0.114 * ((ring1.B + ring2.B) * 0.5);
            return new WheelTheme
            {
                SurfaceBg = Color.FromArgb(246, bg.R, bg.G, bg.B),
                CenterBg = Color.FromArgb(255, bg.R, bg.G, bg.B),
                RingStart = ring1,
                RingEnd = ring2,
                NormalText = isLightBg ? Color.FromArgb(18, 24, 36) : Color.FromArgb(244, 247, 252),
                HoverText = midLum > 148.0 ? Color.FromArgb(14, 18, 28) : Color.FromArgb(250, 252, 255),
                Divider = isLightBg ? Color.FromArgb(42, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255),
                IsCustom = true
            };
        }

        public static WheelTheme FromImage(Image img)
        {
            if (img == null) return CreateDefault();
            try
            {
                const int sampleSize = 48;
                double[] binWeights = new double[24];
                double[] binR = new double[24];
                double[] binG = new double[24];
                double[] binB = new double[24];
                double totalSatWeight = 0.0;
                double grayPixels = 0.0;

                using (Bitmap bmp = new Bitmap(sampleSize, sampleSize))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.Clear(Color.Transparent);
                        g.DrawImage(img, 0, 0, sampleSize, sampleSize);
                    }

                    for (int y = 0; y < sampleSize; y++)
                    {
                        for (int x = 0; x < sampleSize; x++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.A < 128) continue;

                            double h, s, l;
                            RgbToHsl(c.R, c.G, c.B, out h, out s, out l);

                            if (s < 0.14 || l < 0.08 || l > 0.94)
                            {
                                grayPixels += 1.0;
                                continue;
                            }

                            // Canli ama asiri koyu/beyaz olmayan renklere agirlik ver
                            double w = (0.25 + s * 2.1) * (1.0 - Math.Abs(l - 0.5) * 1.35);
                            if (w <= 0.02) continue;

                            int bin = (int)Math.Floor(h / 15.0) % 24;
                            if (bin < 0) bin += 24;
                            binWeights[bin] += w;
                            binR[bin] += c.R * w;
                            binG[bin] += c.G * w;
                            binB[bin] += c.B * w;
                            totalSatWeight += w;
                        }
                    }
                }

                // Tamamen siyah/beyaz veya gri tonlu logo -> zarif grafit/gumus-mavi tema
                if (totalSatWeight < 18.0 || (grayPixels > sampleSize * sampleSize * 0.85 && totalSatWeight < 45.0))
                {
                    return new WheelTheme
                    {
                        SurfaceBg = Color.FromArgb(246, 22, 27, 36),
                        CenterBg = Color.FromArgb(255, 18, 22, 30),
                        RingStart = Color.FromArgb(210, 218, 232),
                        RingEnd = Color.FromArgb(118, 146, 184),
                        NormalText = Color.FromArgb(244, 247, 252),
                        HoverText = Color.FromArgb(16, 20, 28),
                        Divider = Color.FromArgb(36, 255, 255, 255),
                        IsCustom = true
                    };
                }

                // Komsu tonlari yumusatarak kararli baskin tonu sec
                double[] smooth = new double[24];
                int bestBin = 0;
                double bestScore = -1.0;
                for (int i = 0; i < 24; i++)
                {
                    int prev = (i + 23) % 24;
                    int next = (i + 1) % 24;
                    smooth[i] = binWeights[i] * 0.60 + binWeights[prev] * 0.20 + binWeights[next] * 0.20;
                    if (smooth[i] > bestScore)
                    {
                        bestScore = smooth[i];
                        bestBin = i;
                    }
                }

                double pWeight = Math.Max(0.001, binWeights[bestBin]);
                double pR = binR[bestBin] / pWeight;
                double pG = binG[bestBin] / pWeight;
                double pB = binB[bestBin] / pWeight;
                double primaryH, primaryS, primaryL;
                RgbToHsl((int)Math.Round(pR), (int)Math.Round(pG), (int)Math.Round(pB), out primaryH, out primaryS, out primaryL);

                // Ikincil renk: baskin renkten en az 30 derece uzakta guclu bir ton varsa onu kullan
                int secondBin = -1;
                double secondScore = 0.0;
                for (int i = 0; i < 24; i++)
                {
                    int diff = Math.Abs(i - bestBin);
                    if (diff > 12) diff = 24 - diff;
                    if (diff < 2) continue;
                    if (smooth[i] > secondScore)
                    {
                        secondScore = smooth[i];
                        secondBin = i;
                    }
                }

                double secondaryH;
                double secondaryS;
                if (secondBin >= 0 && secondScore >= bestScore * 0.28 && binWeights[secondBin] > 0.5)
                {
                    double sw = binWeights[secondBin];
                    double sL;
                    RgbToHsl((int)Math.Round(binR[secondBin] / sw), (int)Math.Round(binG[secondBin] / sw), (int)Math.Round(binB[secondBin] / sw),
                        out secondaryH, out secondaryS, out sL);
                }
                else
                {
                    secondaryH = (primaryH + 28.0) % 360.0;
                    secondaryS = primaryS;
                }

                // Kararli koyu arka plan + dengeli vurgu renkleri (kontrast garantili)
                double bgSat = Clamp(primaryS * 0.45, 0.20, 0.38);
                Color surfaceRgb = HslToRgb(primaryH, bgSat, 0.13);
                Color centerRgb = HslToRgb(primaryH, bgSat, 0.11);

                double ringSat1 = Clamp(primaryS * 0.85 + 0.10, 0.52, 0.80);
                double ringSat2 = Clamp(secondaryS * 0.80 + 0.10, 0.46, 0.74);
                Color ring1 = HslToRgb(primaryH, ringSat1, 0.64);
                Color ring2 = HslToRgb(secondaryH, ringSat2, 0.52);

                // Hover uzerinde okunabilirlik icin parlaklik kontrolu
                double midLum = 0.299 * ((ring1.R + ring2.R) * 0.5) +
                                0.587 * ((ring1.G + ring2.G) * 0.5) +
                                0.114 * ((ring1.B + ring2.B) * 0.5);
                Color hoverTxt = (midLum > 142.0) ? Color.FromArgb(14, 18, 28) : Color.FromArgb(250, 252, 255);

                return new WheelTheme
                {
                    SurfaceBg = Color.FromArgb(246, surfaceRgb.R, surfaceRgb.G, surfaceRgb.B),
                    CenterBg = Color.FromArgb(255, centerRgb.R, centerRgb.G, centerRgb.B),
                    RingStart = ring1,
                    RingEnd = ring2,
                    NormalText = Color.FromArgb(244, 247, 252),
                    HoverText = hoverTxt,
                    Divider = Color.FromArgb(36, 255, 255, 255),
                    IsCustom = true
                };
            }
            catch
            {
                return CreateDefault();
            }
        }

        private static double Clamp(double v, double min, double max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static void RgbToHsl(int r, int g, int b, out double h, out double s, out double l)
        {
            double rd = r / 255.0;
            double gd = g / 255.0;
            double bd = b / 255.0;
            double max = Math.Max(rd, Math.Max(gd, bd));
            double min = Math.Min(rd, Math.Min(gd, bd));
            l = (max + min) * 0.5;
            if (Math.Abs(max - min) < 0.0001)
            {
                h = 0.0;
                s = 0.0;
                return;
            }
            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (max == rd) h = ((gd - bd) / d + (gd < bd ? 6.0 : 0.0));
            else if (max == gd) h = ((bd - rd) / d + 2.0);
            else h = ((rd - gd) / d + 4.0);
            h *= 60.0;
        }

        private static Color HslToRgb(double h, double s, double l)
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = l - c * 0.5;
            double rd, gd, bd;
            if (h < 60) { rd = c; gd = x; bd = 0; }
            else if (h < 120) { rd = x; gd = c; bd = 0; }
            else if (h < 180) { rd = 0; gd = c; bd = x; }
            else if (h < 240) { rd = 0; gd = x; bd = c; }
            else if (h < 300) { rd = x; gd = 0; bd = c; }
            else { rd = c; gd = 0; bd = x; }

            return Color.FromArgb(
                (int)Math.Max(0, Math.Min(255, Math.Round((rd + m) * 255.0))),
                (int)Math.Max(0, Math.Min(255, Math.Round((gd + m) * 255.0))),
                (int)Math.Max(0, Math.Min(255, Math.Round((bd + m) * 255.0))));
        }

        public static string CustomWheelLogoPath
        {
            get { return Path.Combine(AppSettings.AppDataDir, "cark_logo.png"); }
        }

        public static string CustomWheelVideoDir
        {
            get { return Path.Combine(AppSettings.AppDataDir, "cark_video_frames"); }
        }

        public static bool IsWheelVideoExt(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            return AppTools.VideoExts.Contains(ext.ToLowerInvariant());
        }

        public static void ClearWheelVideoCache()
        {
            try
            {
                string dir = CustomWheelVideoDir;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        public static List<string> LoadCachedWheelVideoPaths()
        {
            List<string> paths = new List<string>();
            try
            {
                string dir = CustomWheelVideoDir;
                if (!Directory.Exists(dir)) return paths;
                string[] files = Directory.GetFiles(dir, "f_*.jpg");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length && i < 185; i++)
                {
                    FileInfo fi = new FileInfo(files[i]);
                    if (fi.Length <= 0 || fi.Length > 256 * 1024) continue;
                    paths.Add(files[i]);
                }
            }
            catch { }
            return paths;
        }

        public static List<byte[]> LoadCachedWheelVideoFrames()
        {
            List<byte[]> frames = new List<byte[]>();
            try
            {
                string dir = CustomWheelVideoDir;
                if (!Directory.Exists(dir)) return frames;
                string[] files = Directory.GetFiles(dir, "f_*.jpg");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                long totalBytes = 0;
                const long maxCacheBytes = 6L * 1024L * 1024L; // Dusuk RAM siniri: en fazla 6 MB
                for (int i = 0; i < files.Length && i < 185; i++)
                {
                    FileInfo fi = new FileInfo(files[i]);
                    if (fi.Length <= 0 || fi.Length > 256 * 1024) continue;
                    totalBytes += fi.Length;
                    if (totalBytes > maxCacheBytes) break;
                    frames.Add(File.ReadAllBytes(files[i]));
                }
            }
            catch { }
            return frames;
        }

        /// <summary>
        /// Videonun ilk 15 saniyesini ortalanmis kare (160x160 @ 12 FPS) olarak dusuk RAM'li JPEG kare dizisine ayirir.
        /// </summary>
        public static List<byte[]> SaveNormalizedWheelVideo(string sourceVideoPath, out Bitmap firstFrame)
        {
            firstFrame = null;
            if (string.IsNullOrEmpty(sourceVideoPath) || !File.Exists(sourceVideoPath))
                throw new FileNotFoundException("Seçilen video dosyası bulunamadı.", sourceVideoPath);

            if (string.IsNullOrEmpty(AppTools.Ffmpeg))
                AppTools.Discover();
            if (string.IsNullOrEmpty(AppTools.Ffmpeg))
                throw new Exception("Videolu çark logosu için FFmpeg gerekli. Lütfen Çevirgeç'i resmi kurulum paketiyle (Cevirgec-Kurulum.exe) yeniden kurun.");

            Directory.CreateDirectory(AppSettings.AppDataDir);
            string tmpDir = Path.Combine(Path.GetTempPath(), "cevirgec_vlogo_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string outPattern = Path.Combine(tmpDir, "f_%04d.jpg");
                string ffThreads = NativeMethods.IsLowRamSystem() ? "-threads 2 " : "";
                string args = string.Format(
                    "-nostdin -loglevel error -y -t 15 -i {0} -an {1}-vf \"fps=10,crop='min(iw,ih)':'min(iw,ih)',scale=128:128:flags=lanczos\" -q:v 5 -f image2 {2}",
                    AppTools.QuoteArg(sourceVideoPath), ffThreads, AppTools.QuoteArg(outPattern));
                string err;
                int rc = ConversionEngine.RunProcessSync(AppTools.Ffmpeg, args, out err);
                string[] files = Directory.GetFiles(tmpDir, "f_*.jpg");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                if (rc != 0 || files.Length == 0)
                    throw new Exception("Video kareleri okunamadı.\n" + (err ?? ""));

                ClearWheelVideoCache();
                string dstDir = CustomWheelVideoDir;
                Directory.CreateDirectory(dstDir);

                List<byte[]> frames = new List<byte[]>();
                long totalBytes = 0;
                const long maxCacheBytes = 4L * 1024L * 1024L;
                int limit = Math.Min(files.Length, 150); // 15 sn * 10 fps = 150 kare (dusuk RAM & CPU)
                for (int i = 0; i < limit; i++)
                {
                    byte[] data = File.ReadAllBytes(files[i]);
                    if (data == null || data.Length == 0) continue;
                    totalBytes += data.Length;
                    if (totalBytes > maxCacheBytes) break;
                    string dstFile = Path.Combine(dstDir, string.Format("f_{0:D4}.jpg", i + 1));
                    File.WriteAllBytes(dstFile, data);
                    frames.Add(data);
                }

                if (frames.Count == 0)
                    throw new Exception("Videodan geçerli kare çıkarılamadı.");

                using (MemoryStream ms = new MemoryStream(frames[0]))
                using (Image tmp = Image.FromStream(ms, false, false))
                {
                    firstFrame = new Bitmap(tmp);
                }
                // Ilk kareyi tema rengi ve yedek logo olarak kaydet
                string dstLogo = CustomWheelLogoPath;
                string tmpSave = dstLogo + ".tmp";
                firstFrame.Save(tmpSave, System.Drawing.Imaging.ImageFormat.Png);
                if (File.Exists(dstLogo)) File.Delete(dstLogo);
                File.Move(tmpSave, dstLogo);

                return frames;
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        public static Bitmap SaveNormalizedWheelLogo(string sourceImagePath)
        {
            if (string.IsNullOrEmpty(sourceImagePath) || !File.Exists(sourceImagePath))
                throw new FileNotFoundException("Seçilen görsel bulunamadı.", sourceImagePath);

            Directory.CreateDirectory(AppSettings.AppDataDir);
            const int targetSize = 512; // 280px balonda bile yuksek DPI'da keskin gorunum
            Bitmap loaded = null;
            string tempConverted = null;

            try
            {
                // 1) Oncelikle guvenli GDI+ yukleyiciyi dene (ICO, PNG, JPG, BMP, GIF, TIFF)
                try
                {
                    loaded = AppTools.LoadBitmapNoLock(sourceImagePath);
                }
                catch
                {
                    loaded = null;
                }

                // 2) Basarisiz olduysa (WEBP, HEIC, AVIF, CMYK JPG, SVG, bozuk EXIF/ICC vb.) ImageMagick ile PNG32'ye cevir
                if (loaded == null)
                {
                    if (string.IsNullOrEmpty(AppTools.Magick))
                        AppTools.Discover();

                    if (!string.IsNullOrEmpty(AppTools.Magick))
                    {
                        tempConverted = Path.Combine(Path.GetTempPath(), "cevirgec_logo_tmp_" + Guid.NewGuid().ToString("N") + ".png");
                        string err;
                        string magickArgs = string.Format(
                            "{0} -background none {1} -auto-orient -thumbnail \"{2}x{2}^\" -gravity center -extent {2}x{2} -strip {3}",
                            AppTools.MagickLimits(),
                            AppTools.QuoteArg(sourceImagePath + "[0]"),
                            targetSize,
                            AppTools.QuoteArg("PNG32:" + AppTools.EscapeMagickOutPath(tempConverted)));
                        int rc = ConversionEngine.RunProcessSync(AppTools.Magick, magickArgs, out err);
                        if (rc == 0 && File.Exists(tempConverted) && new FileInfo(tempConverted).Length > 0)
                        {
                            loaded = AppTools.LoadBitmapNoLock(tempConverted);
                        }
                        else
                        {
                            throw new Exception("Bu görsel biçimi açılamadı.\nDesteklenenler: PNG, JPG, JPEG, WEBP, BMP, GIF, TIFF, ICO, HEIC, AVIF, SVG.\n\nDetay: " + (err ?? ""));
                        }
                    }
                    else
                    {
                        throw new Exception("Bu görsel biçimi (ör. WEBP/HEIC/AVIF) doğrudan açılamadı. ImageMagick kurulumunu kontrol edin veya PNG/JPG seçin.");
                    }
                }

                if (loaded == null || loaded.Width <= 0 || loaded.Height <= 0)
                    throw new Exception("Görsel boyutları okunamadı.");

                // 3) Her boyuttaki / orandaki resmi balon icin 512x512 kareye orani bozmadan (cover) oturt
                Bitmap outBmp = new Bitmap(targetSize, targetSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(outBmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);

                    double ratio = Math.Max((double)targetSize / Math.Max(1, loaded.Width), (double)targetSize / Math.Max(1, loaded.Height));
                    float dw = (float)(loaded.Width * ratio);
                    float dh = (float)(loaded.Height * ratio);
                    float dx = (targetSize - dw) * 0.5f;
                    float dy = (targetSize - dh) * 0.5f;

                    using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        Rectangle destRect = new Rectangle(
                            (int)Math.Round(dx),
                            (int)Math.Round(dy),
                            Math.Max(1, (int)Math.Round(dw)),
                            Math.Max(1, (int)Math.Round(dh)));
                        g.DrawImage(loaded, destRect, 0, 0, loaded.Width, loaded.Height, GraphicsUnit.Pixel, ia);
                    }
                }

                // 4) Atomik kayit (dosya kilidi veya yarim yazma riskine karsi)
                string dst = CustomWheelLogoPath;
                string tmpSave = dst + ".tmp";
                outBmp.Save(tmpSave, System.Drawing.Imaging.ImageFormat.Png);
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(tmpSave, dst);
                return outBmp;
            }
            finally
            {
                if (loaded != null) loaded.Dispose();
                if (!string.IsNullOrEmpty(tempConverted))
                {
                    try { if (File.Exists(tempConverted)) File.Delete(tempConverted); } catch { }
                }
            }
        }
    }

    /// <summary>
    /// Windows shell:startup klasorunde yalnizca 1 adet otomatik baslatma kisayolu yonetir.
    /// </summary>
    internal static class StartupShortcut
    {
        private const string ShortcutFileName = "Çevirgeç.lnk";

        public static string StartupDir
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.Startup); }
        }

        public static string ShortcutPath
        {
            get { return Path.Combine(StartupDir, ShortcutFileName); }
        }

        public static string ResolveShortcutTarget(string lnkPath)
        {
            try
            {
                if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath)) return null;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return null;
                dynamic shell = Activator.CreateInstance(shellType);
                try
                {
                    dynamic sc = shell.CreateShortcut(lnkPath);
                    string target = sc.TargetPath as string;
                    return target;
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
            catch { return null; }
        }

        public static void Apply(bool enabled)
        {
            try
            {
                string dir = StartupDir;
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

                string exePath = Application.ExecutablePath;
                string canonicalPath = Path.Combine(dir, ShortcutFileName);

                // Ayni programa isaret eden cift / eski kisayollari temizle
                foreach (string f in Directory.GetFiles(dir, "*.lnk"))
                {
                    bool isCanonical = string.Equals(f, canonicalPath, StringComparison.OrdinalIgnoreCase);
                    string target = ResolveShortcutTarget(f);
                    bool pointsToUs = !string.IsNullOrEmpty(target) &&
                        (string.Equals(target, exePath, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(Path.GetFileName(target), "Cevirgec.exe", StringComparison.OrdinalIgnoreCase));

                    if (!enabled && (isCanonical || pointsToUs))
                    {
                        try { File.Delete(f); } catch { }
                    }
                    else if (enabled && !isCanonical && pointsToUs)
                    {
                        try { File.Delete(f); } catch { }
                    }
                }

                if (!enabled) return;

                // Zaten ayni hedefe bakan gecerli kisayol varsa gereksiz yere yeniden yazma (antivirus/PDM uyumlu)
                if (File.Exists(canonicalPath))
                {
                    string existingTarget = ResolveShortcutTarget(canonicalPath);
                    if (!string.IsNullOrEmpty(existingTarget) &&
                        string.Equals(existingTarget, exePath, StringComparison.OrdinalIgnoreCase))
                        return;
                }

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                dynamic shell = Activator.CreateInstance(shellType);
                try
                {
                    dynamic sc = shell.CreateShortcut(canonicalPath);
                    sc.TargetPath = exePath;
                    sc.Arguments = "-arkaplan";
                    sc.WorkingDirectory = Path.GetDirectoryName(exePath);
                    string icoPath = Path.Combine(Path.GetDirectoryName(exePath), "logo.ico");
                    if (File.Exists(icoPath)) sc.IconLocation = icoPath + ",0";
                    else sc.IconLocation = exePath + ",0";
                    sc.Description = "Çevirgeç - Dosya Dönüştürücü";
                    sc.Save();
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
            catch { }
        }
    }

    internal sealed class AppThemePalette
    {
        public string Id;
        public string Name;
        public Color Bg;
        public Color Surface;
        public Color ListBg;
        public Color ListAlt;
        public Color SelectBg;
        public Color Border;
        public Color Text;
        public Color Muted;
        public Color Accent;
        public Color Cyan;
        public bool IsLight;
        public int DefaultWheelShape;

        public Color AccentText
        {
            get
            {
                double lum = 0.299 * Accent.R + 0.587 * Accent.G + 0.114 * Accent.B;
                return lum > 148.0 ? Color.FromArgb(14, 18, 28) : Color.FromArgb(252, 253, 255);
            }
        }

        public static readonly string[] PresetIds = new string[] {
            "night", "ocean", "purple", "emerald", "amber", "crimson", "light", "custom"
        };

        public static readonly string[] PresetNames = new string[] {
            "Gece / Mint (Varsayılan)",
            "Derin Okyanus (Mavi)",
            "Mor Stüdyo",
            "Zümrüt (Koyu Yeşil)",
            "Kömür & Kehribar",
            "Koyu Yakut",
            "Açık (Gündüz)",
            "Özel Tema (Renkleri seç)"
        };

        public static int IndexOfId(string id)
        {
            for (int i = 0; i < PresetIds.Length; i++)
                if (string.Equals(PresetIds[i], id, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        public static AppThemePalette GetPreset(string id, string customBgHex, string customAccentHex)
        {
            switch ((id ?? "night").ToLowerInvariant())
            {
                case "ocean":
                    return new AppThemePalette
                    {
                        Id = "ocean", Name = "Derin Okyanus",
                        Bg = Color.FromArgb(10, 19, 32), Surface = Color.FromArgb(19, 34, 54),
                        ListBg = Color.FromArgb(14, 26, 43), ListAlt = Color.FromArgb(18, 32, 52),
                        SelectBg = Color.FromArgb(30, 68, 102), Border = Color.FromArgb(38, 62, 92),
                        Text = Color.FromArgb(230, 240, 250), Muted = Color.FromArgb(136, 162, 192),
                        Accent = Color.FromArgb(79, 195, 247), Cyan = Color.FromArgb(38, 198, 218), IsLight = false, DefaultWheelShape = 6
                    };
                case "purple":
                    return new AppThemePalette
                    {
                        Id = "purple", Name = "Mor Stüdyo",
                        Bg = Color.FromArgb(18, 14, 32), Surface = Color.FromArgb(33, 25, 56),
                        ListBg = Color.FromArgb(24, 19, 43), ListAlt = Color.FromArgb(29, 23, 50),
                        SelectBg = Color.FromArgb(68, 44, 108), Border = Color.FromArgb(62, 48, 96),
                        Text = Color.FromArgb(238, 232, 248), Muted = Color.FromArgb(160, 146, 188),
                        Accent = Color.FromArgb(192, 132, 252), Cyan = Color.FromArgb(244, 114, 182), IsLight = false, DefaultWheelShape = 2
                    };
                case "emerald":
                    return new AppThemePalette
                    {
                        Id = "emerald", Name = "Zümrüt",
                        Bg = Color.FromArgb(10, 23, 18), Surface = Color.FromArgb(19, 40, 32),
                        ListBg = Color.FromArgb(14, 30, 24), ListAlt = Color.FromArgb(18, 36, 29),
                        SelectBg = Color.FromArgb(28, 76, 58), Border = Color.FromArgb(36, 70, 56),
                        Text = Color.FromArgb(228, 245, 236), Muted = Color.FromArgb(134, 168, 152),
                        Accent = Color.FromArgb(74, 222, 128), Cyan = Color.FromArgb(45, 212, 191), IsLight = false, DefaultWheelShape = 1
                    };
                case "amber":
                    return new AppThemePalette
                    {
                        Id = "amber", Name = "Kömür & Kehribar",
                        Bg = Color.FromArgb(20, 17, 14), Surface = Color.FromArgb(36, 31, 25),
                        ListBg = Color.FromArgb(27, 23, 19), ListAlt = Color.FromArgb(32, 27, 22),
                        SelectBg = Color.FromArgb(78, 56, 26), Border = Color.FromArgb(68, 58, 46),
                        Text = Color.FromArgb(244, 238, 228), Muted = Color.FromArgb(172, 156, 136),
                        Accent = Color.FromArgb(251, 191, 36), Cyan = Color.FromArgb(251, 146, 60), IsLight = false, DefaultWheelShape = 5
                    };
                case "crimson":
                    return new AppThemePalette
                    {
                        Id = "crimson", Name = "Koyu Yakut",
                        Bg = Color.FromArgb(24, 14, 18), Surface = Color.FromArgb(42, 24, 31),
                        ListBg = Color.FromArgb(32, 18, 24), ListAlt = Color.FromArgb(38, 22, 28),
                        SelectBg = Color.FromArgb(92, 36, 54), Border = Color.FromArgb(78, 44, 56),
                        Text = Color.FromArgb(246, 234, 238), Muted = Color.FromArgb(178, 142, 154),
                        Accent = Color.FromArgb(251, 113, 133), Cyan = Color.FromArgb(244, 114, 182), IsLight = false, DefaultWheelShape = 3
                    };
                case "light":
                    return new AppThemePalette
                    {
                        Id = "light", Name = "Açık (Gündüz)",
                        Bg = Color.FromArgb(241, 244, 249), Surface = Color.FromArgb(255, 255, 255),
                        ListBg = Color.FromArgb(255, 255, 255), ListAlt = Color.FromArgb(246, 248, 252),
                        SelectBg = Color.FromArgb(219, 234, 254), Border = Color.FromArgb(208, 216, 228),
                        Text = Color.FromArgb(24, 32, 46), Muted = Color.FromArgb(92, 108, 130),
                        Accent = Color.FromArgb(37, 99, 235), Cyan = Color.FromArgb(14, 165, 233), IsLight = true, DefaultWheelShape = 1
                    };
                case "custom":
                    return CreateCustom(
                        DarkUi.ParseHexColor(customBgHex, Color.FromArgb(14, 18, 30)),
                        DarkUi.ParseHexColor(customAccentHex, Color.FromArgb(196, 249, 120)));
                default:
                    return new AppThemePalette
                    {
                        Id = "night", Name = "Gece / Mint",
                        Bg = Color.FromArgb(14, 18, 30), Surface = Color.FromArgb(24, 33, 48),
                        ListBg = Color.FromArgb(19, 26, 40), ListAlt = Color.FromArgb(22, 30, 46),
                        SelectBg = Color.FromArgb(35, 64, 86), Border = Color.FromArgb(42, 56, 78),
                        Text = Color.FromArgb(232, 238, 245), Muted = Color.FromArgb(142, 156, 178),
                        Accent = Color.FromArgb(196, 249, 120), Cyan = Color.FromArgb(45, 196, 180), IsLight = false
                    };
            }
        }

        public static AppThemePalette CreateCustom(Color bg, Color accent)
        {
            double lum = 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B;
            bool isLight = lum > 152.0;
            Color surface = isLight ? DarkUi.Blend(bg, Color.White, 0.70) : DarkUi.Blend(bg, Color.White, 0.08);
            Color listBg = isLight ? DarkUi.Blend(bg, Color.White, 0.85) : DarkUi.Blend(bg, Color.White, 0.04);
            Color listAlt = isLight ? DarkUi.Blend(listBg, Color.Black, 0.03) : DarkUi.Blend(listBg, Color.White, 0.03);
            Color border = isLight ? DarkUi.Blend(bg, Color.Black, 0.16) : DarkUi.Blend(bg, Color.White, 0.18);
            Color selectBg = isLight ? DarkUi.Blend(Color.White, accent, 0.22) : DarkUi.Blend(bg, accent, 0.30);
            Color text = isLight ? Color.FromArgb(22, 28, 40) : Color.FromArgb(234, 240, 248);
            Color muted = isLight ? DarkUi.Blend(text, bg, 0.42) : DarkUi.Blend(text, bg, 0.44);
            Color cyan = DarkUi.Blend(accent, isLight ? Color.FromArgb(14, 165, 233) : Color.FromArgb(45, 196, 180), 0.45);
            return new AppThemePalette
            {
                Id = "custom", Name = "Özel Tema",
                Bg = bg, Surface = surface, ListBg = listBg, ListAlt = listAlt,
                SelectBg = selectBg, Border = border, Text = text, Muted = muted,
                Accent = accent, Cyan = cyan, IsLight = isLight
            };
        }
    }

    /// <summary>
    /// Windows 10/11 tema renkleri, koyu kaydirma cubuklari, ContextMenuStrip, ComboBox / CheckedListBox / Input.
    /// </summary>
    internal static class DarkUi
    {
        public static AppThemePalette Current = AppThemePalette.GetPreset("night", null, null);
        public static Color Bg = Color.FromArgb(14, 18, 30);
        public static Color Surface = Color.FromArgb(24, 33, 48);
        public static Color ListBg = Color.FromArgb(19, 26, 40);
        public static Color ListAlt = Color.FromArgb(22, 30, 46);
        public static Color SelectBg = Color.FromArgb(35, 64, 86);
        public static Color Border = Color.FromArgb(42, 56, 78);
        public static Color Text = Color.FromArgb(232, 238, 245);
        public static Color Muted = Color.FromArgb(142, 156, 178);
        public static Color Accent = Color.FromArgb(196, 249, 120);
        public static Color Cyan = Color.FromArgb(45, 196, 180);
        public static bool IsLight = false;

        public static void ApplyAppTheme(AppThemePalette p)
        {
            if (p == null) p = AppThemePalette.GetPreset("night", null, null);
            Current = p;
            Bg = p.Bg;
            Surface = p.Surface;
            ListBg = p.ListBg;
            ListAlt = p.ListAlt;
            SelectBg = p.SelectBg;
            Border = p.Border;
            Text = p.Text;
            Muted = p.Muted;
            Accent = p.Accent;
            Cyan = p.Cyan;
            IsLight = p.IsLight;
        }

        public static void ApplyThemeFromSettings(AppSettings s)
        {
            if (s == null) return;
            MenuFontSizeMode = s.menuYaziBoyut;
            ApplyAppTheme(AppThemePalette.GetPreset(s.appTema, s.appCustomBg, s.appCustomAccent));
        }

        public static Color Blend(Color a, Color b, double amountB)
        {
            double t = Math.Max(0.0, Math.Min(1.0, amountB));
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color ParseHexColor(string hex, Color fallback)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(hex)) return fallback;
                string s = hex.Trim();
                if (!s.StartsWith("#")) s = "#" + s;
                if (s.Length == 7)
                {
                    int r = Convert.ToInt32(s.Substring(1, 2), 16);
                    int g = Convert.ToInt32(s.Substring(3, 2), 16);
                    int b = Convert.ToInt32(s.Substring(5, 2), 16);
                    return Color.FromArgb(r, g, b);
                }
            }
            catch { }
            return fallback;
        }

        public static string ToHexColor(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        private static readonly HashSet<Control> _scrollbarWired = new HashSet<Control>();

        public static void ApplyDarkScrollbar(Control c)
        {
            if (c == null || c.IsDisposed) return;
            if (c.IsHandleCreated)
            {
                try { SetWindowTheme(c.Handle, IsLight ? "Explorer" : "DarkMode_Explorer", null); }
                catch { }
            }
            if (!_scrollbarWired.Contains(c))
            {
                _scrollbarWired.Add(c);
                c.HandleCreated += delegate
                {
                    try { if (!c.IsDisposed && c.IsHandleCreated) SetWindowTheme(c.Handle, IsLight ? "Explorer" : "DarkMode_Explorer", null); }
                    catch { }
                };
                c.Disposed += delegate { _scrollbarWired.Remove(c); };
            }
        }

        private static readonly Font _sharedMenuFontSmall = new Font("Segoe UI", 8.8f);
        private static readonly Font _sharedMenuFontNormal = new Font("Segoe UI", 9.5f);
        private static readonly Font _sharedMenuFontLarge = new Font("Segoe UI", 10.6f);
        private static readonly Font _sharedDlgFont = new Font("Segoe UI", 9.5f);
        private static readonly Font _sharedDlgBodyFont = new Font("Segoe UI", 9.3f);
        private static readonly Font _sharedDlgBoldFont = new Font("Segoe UI Semibold", 9.3f);
        private static readonly Font _sharedDlgSmallFont = new Font("Segoe UI", 8.5f);
        private static readonly Font _sharedDlgInputFont = new Font("Segoe UI", 10f);

        public static int MenuFontSizeMode; // 0 = Normal, 1 = Buyuk, 2 = Kompakt

        public static Font GetMenuFont()
        {
            if (MenuFontSizeMode == 1) return _sharedMenuFontLarge;
            if (MenuFontSizeMode == 2) return _sharedMenuFontSmall;
            return _sharedMenuFontNormal;
        }

        public static double RelativeLuminance(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        }

        public static Color GetContrastText(Color bg)
        {
            return RelativeLuminance(bg) > 0.56
                ? Color.FromArgb(18, 24, 38)
                : Color.FromArgb(242, 246, 252);
        }

        public static Color GetContrastMuted(Color bg)
        {
            return RelativeLuminance(bg) > 0.56
                ? Color.FromArgb(96, 110, 132)
                : Color.FromArgb(150, 164, 186);
        }

        public static MenuThemeColors GetAppMenuColors()
        {
            Color bg = IsLight ? Color.FromArgb(255, 255, 255) : Surface;
            bool light = RelativeLuminance(bg) > 0.56;
            Color text = GetContrastText(bg);
            Color muted = GetContrastMuted(bg);
            Color hoverBg = light
                ? Blend(bg, Accent, 0.16)
                : Blend(bg, Accent, 0.20);
            Color hoverText = GetContrastText(hoverBg);
            Color border = light
                ? Blend(bg, Color.Black, 0.18)
                : Blend(bg, Color.White, 0.14);
            Color sep = light
                ? Blend(bg, Color.Black, 0.10)
                : Blend(bg, Color.White, 0.10);
            Color accent = Accent;
            Color accentFg = GetContrastText(accent);

            return new MenuThemeColors
            {
                Bg = bg,
                Border = border,
                HoverBg = hoverBg,
                HoverBorder = Color.FromArgb(light ? 110 : 120, accent.R, accent.G, accent.B),
                Text = text,
                HoverText = hoverText,
                MutedText = muted,
                Accent = accent,
                AccentFg = accentFg,
                Separator = sep,
                IsLight = light
            };
        }

        public static MenuThemeColors GetWheelMenuColors(WheelTheme th, int wheelThemeMode)
        {
            // Uygulama temasi veya resimden otomatik modda ana tema paletiyle tam uyum (ozellikle Acik temada net okunurluk!)
            // Kullanici sabit/ozel balon temasi sectiyse (mode == 2) balon temasina uyumlu, kontrast garantili menu uret.
            if (wheelThemeMode != 2 || th == null)
                return GetAppMenuColors();

            Color rawBg = Color.FromArgb(255, th.SurfaceBg.R, th.SurfaceBg.G, th.SurfaceBg.B);
            bool light = RelativeLuminance(rawBg) > 0.56;
            Color bg = light ? Blend(rawBg, Color.White, 0.55) : Blend(rawBg, Color.White, 0.05);
            Color accent = th.RingStart;
            if (light && RelativeLuminance(accent) > 0.72)
                accent = Blend(accent, Color.FromArgb(24, 34, 52), 0.35);

            Color text = GetContrastText(bg);
            Color muted = GetContrastMuted(bg);
            Color hoverBg = light ? Blend(bg, accent, 0.16) : Blend(bg, accent, 0.22);
            Color hoverText = GetContrastText(hoverBg);
            Color border = light ? Blend(bg, Color.Black, 0.18) : Blend(bg, Color.White, 0.16);
            Color sep = light ? Blend(bg, Color.Black, 0.11) : Blend(bg, Color.White, 0.11);
            Color accentFg = GetContrastText(accent);

            return new MenuThemeColors
            {
                Bg = bg,
                Border = border,
                HoverBg = hoverBg,
                HoverBorder = Color.FromArgb(light ? 110 : 120, accent.R, accent.G, accent.B),
                Text = text,
                HoverText = hoverText,
                MutedText = muted,
                Accent = accent,
                AccentFg = accentFg,
                Separator = sep,
                IsLight = light
            };
        }

        public static void StyleMenu(ContextMenuStrip menu)
        {
            StyleMenu(menu, true, null);
        }

        public static void StyleMenu(ContextMenuStrip menu, bool attachScreenGuard)
        {
            StyleMenu(menu, attachScreenGuard, null);
        }

        public static void StyleMenu(ContextMenuStrip menu, bool attachScreenGuard, Func<MenuThemeColors> colorProvider)
        {
            if (menu == null || menu.IsDisposed) return;
            Func<MenuThemeColors> provider = colorProvider ?? new Func<MenuThemeColors>(GetAppMenuColors);
            MenuThemeColors pal = provider();
            DarkMenuRenderer renderer = new DarkMenuRenderer(provider, pal);
            ApplyDropDownStyleRecursive(menu, renderer, pal, GetMenuFont());
            if (attachScreenGuard) MenuScreenGuard.Attach(menu);
        }

        public static void RefreshMenuStyle(ContextMenuStrip menu, Func<MenuThemeColors> colorProvider)
        {
            if (menu == null || menu.IsDisposed) return;
            Func<MenuThemeColors> provider = colorProvider ?? new Func<MenuThemeColors>(GetAppMenuColors);
            MenuThemeColors pal = provider();
            DarkMenuRenderer renderer = menu.Renderer as DarkMenuRenderer;
            if (renderer == null || renderer.ColorProvider != provider)
                renderer = new DarkMenuRenderer(provider, pal);
            else
                renderer.UpdateCachedPalette(pal);
            ApplyDropDownStyleRecursive(menu, renderer, pal, GetMenuFont());
        }

        private static readonly Padding _menuDropDownPad = new Padding(4, 5, 4, 5);
        private static readonly Padding _menuItemPad = new Padding(4, 3, 10, 3);

        private static void EnableDoubleBufferSafe(Control c)
        {
            if (c == null || c.IsDisposed) return;
            try
            {
                System.Reflection.PropertyInfo pi = typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(c, true, null);
            }
            catch { }
        }

        private static void ApplyDropDownStyleRecursive(ToolStripDropDown dd, DarkMenuRenderer renderer, MenuThemeColors pal, Font font)
        {
            if (dd == null || dd.IsDisposed) return;
            dd.SuspendLayout();
            try
            {
                EnableDoubleBufferSafe(dd);
                ToolStripDropDownMenu ddm = dd as ToolStripDropDownMenu;
                if (ddm != null)
                {
                    if (ddm.ShowImageMargin) ddm.ShowImageMargin = false;
                    if (!ddm.ShowCheckMargin) ddm.ShowCheckMargin = true;
                }
                if (dd.BackColor != pal.Bg) dd.BackColor = pal.Bg;
                if (dd.ForeColor != pal.Text) dd.ForeColor = pal.Text;
                if (!ReferenceEquals(dd.Font, font)) dd.Font = font;
                if (!ReferenceEquals(dd.Renderer, renderer)) dd.Renderer = renderer;
                if (dd.Padding != _menuDropDownPad) dd.Padding = _menuDropDownPad;

                foreach (ToolStripItem item in dd.Items)
                {
                    if (item == null || item.IsDisposed) continue;
                    Color targetFg = item.Enabled ? pal.Text : pal.MutedText;
                    if (item.ForeColor != targetFg) item.ForeColor = targetFg;
                    if (item.BackColor != pal.Bg) item.BackColor = pal.Bg;
                    if (!ReferenceEquals(item.Font, font)) item.Font = font;
                    if (!(item is ToolStripSeparator) && item.Padding != _menuItemPad)
                        item.Padding = _menuItemPad;

                    ToolStripMenuItem mi = item as ToolStripMenuItem;
                    if (mi != null && mi.HasDropDownItems)
                    {
                        ApplyDropDownStyleRecursive(mi.DropDown, renderer, pal, font);
                    }
                }
            }
            finally
            {
                dd.ResumeLayout(false);
            }
        }

        public static void ShowMenuOnCurrentScreen(ContextMenuStrip menu, Point anchorScreenPt)
        {
            if (menu == null) return;
            if (menu.Visible)
            {
                try { menu.Close(ToolStripDropDownCloseReason.CloseCalled); } catch { }
            }
            MenuScreenGuard.CloseAllSubMenus(menu);
            Rectangle wa = Screen.FromPoint(anchorScreenPt).WorkingArea;
            MenuScreenGuard.SetActiveScreen(menu, wa);

            menu.PerformLayout();
            Size sz = menu.GetPreferredSize(Size.Empty);
            int w = Math.Max(140, sz.Width);
            int h = Math.Max(40, sz.Height);
            const int pad = 4;

            int x = anchorScreenPt.X;
            int y = anchorScreenPt.Y;

            // Yatayda sigmiyorsa sola gec; sol da sigmiyorsa ekran icinde tut
            if (x + w > wa.Right - pad) x = anchorScreenPt.X - w;
            if (x < wa.Left + pad) x = wa.Left + pad;
            if (x + w > wa.Right - pad) x = Math.Max(wa.Left + pad, wa.Right - w - pad);

            // Dikeyde sigmiyorsa yukari gec; ust de sigmiyorsa ekran icinde tut
            if (y + h > wa.Bottom - pad) y = anchorScreenPt.Y - h;
            if (y < wa.Top + pad) y = wa.Top + pad;
            if (y + h > wa.Bottom - pad) y = Math.Max(wa.Top + pad, wa.Bottom - h - pad);

            menu.Show(new Point(x, y), ToolStripDropDownDirection.BelowRight);
        }

        public static Panel WrapTextBox(TextBox tb)
        {
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = ListBg;
            tb.ForeColor = Text;
            tb.Dock = DockStyle.Fill;
            ApplyDarkScrollbar(tb);

            Panel wrap = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ListBg,
                Padding = new Padding(7, 5, 7, 5)
            };
            bool focused = false;
            tb.Enter += delegate { focused = true; wrap.Invalidate(); };
            tb.Leave += delegate { focused = false; wrap.Invalidate(); };
            wrap.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(focused ? Cyan : Border, 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, wrap.Width - 1, wrap.Height - 1);
            };
            wrap.Controls.Add(tb);
            return wrap;
        }

        public static Panel WrapBorder(Control inner, Color bg)
        {
            Panel wrap = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = bg,
                Padding = new Padding(1)
            };
            wrap.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Border, 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, wrap.Width - 1, wrap.Height - 1);
            };
            inner.Dock = DockStyle.Fill;
            wrap.Controls.Add(inner);
            return wrap;
        }

        public static DialogResult ShowMessage(string text)
        {
            return ShowMessage(null, text, "Çevirgeç", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static DialogResult ShowMessage(string text, string caption)
        {
            return ShowMessage(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons)
        {
            return ShowMessage(null, text, caption, buttons, MessageBoxIcon.Information);
        }

        public static DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return ShowMessage(null, text, caption, buttons, icon);
        }

        public static DialogResult ShowMessage(IWin32Window owner, string text, string caption)
        {
            return ShowMessage(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static DialogResult ShowMessage(IWin32Window owner, string text, string caption, MessageBoxButtons buttons)
        {
            return ShowMessage(owner, text, caption, buttons, MessageBoxIcon.Information);
        }

        public static DialogResult ShowMessage(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            Control ownerCtrl = owner as Control;
            bool visibleOwner = (ownerCtrl != null && !ownerCtrl.IsDisposed && ownerCtrl.Visible);
            IWin32Window effectiveOwner = visibleOwner ? owner : null;

            string displayCaption = L.Tr(string.IsNullOrWhiteSpace(caption) ? "Çevirgeç" : caption);
            string displayBody = L.TranslateMessage(text ?? "");

            // Icon rozet rengi ve simgesi
            Color badgeColor = Accent;
            string badgeGlyph = "✓";
            if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation)
            {
                badgeColor = Color.FromArgb(251, 191, 36);
                badgeGlyph = "!";
            }
            else if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop)
            {
                badgeColor = Color.FromArgb(248, 113, 113);
                badgeGlyph = "✕";
            }
            else if (icon == MessageBoxIcon.Question)
            {
                badgeColor = Cyan;
                badgeGlyph = "?";
            }
            else if (displayBody.IndexOf("hata", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     displayBody.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     displayBody.IndexOf("bulunamadı", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     displayBody.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     displayBody.IndexOf("başarısız", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     displayBody.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                badgeColor = Color.FromArgb(251, 191, 36);
                badgeGlyph = "!";
            }

            using (Form dlg = new Form
            {
                Text = displayCaption,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = (effectiveOwner == null),
                StartPosition = (effectiveOwner != null) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
                BackColor = Bg,
                ForeColor = Text,
                Font = _sharedDlgFont,
                TopMost = (effectiveOwner == null)
            })
            {
                Icon ico = AppTools.LoadAppIcon();
                if (ico != null) dlg.Icon = ico;
                dlg.Shown += delegate { NativeMethods.ApplyDarkTitleBar(dlg.Handle); };

                const int dlgW = 476;
                const int textW = 376;
                Size measured = TextRenderer.MeasureText(displayBody, _sharedDlgFont, new Size(textW, 2000),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                int bodyH = Math.Max(46, Math.Min(320, measured.Height + 18));
                bool needsScroll = (measured.Height + 18) > 320;
                int footerH = 56;
                int topPad = 20;
                int bottomPad = 18;
                int dlgH = topPad + bodyH + bottomPad + footerH;
                dlg.ClientSize = new Size(dlgW, dlgH);

                // Ust vurgu cizgisi
                Panel accentBar = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 3,
                    BackColor = badgeColor
                };
                dlg.Controls.Add(accentBar);

                // Vektorel rozet simgesi
                Panel badge = new Panel
                {
                    Bounds = new Rectangle(18, topPad + 2, 38, 38),
                    BackColor = Bg
                };
                badge.Paint += delegate(object s, PaintEventArgs e)
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    Color fill = Blend(Bg, badgeColor, IsLight ? 0.22 : 0.18);
                    using (SolidBrush br = new SolidBrush(fill))
                        e.Graphics.FillEllipse(br, 1, 1, 35, 35);
                    using (Pen pen = new Pen(badgeColor, 1.8f))
                        e.Graphics.DrawEllipse(pen, 1, 1, 35, 35);
                    using (Font gf = new Font("Segoe UI Semibold", 13.5f))
                    using (SolidBrush tb = new SolidBrush(badgeColor))
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        e.Graphics.DrawString(badgeGlyph, gf, tb, new RectangleF(0, 0, 37, 37), sf);
                };
                dlg.Controls.Add(badge);

                if (needsScroll)
                {
                    TextBox tb = new TextBox
                    {
                        Bounds = new Rectangle(68, topPad, textW + 14, bodyH),
                        Multiline = true,
                        ReadOnly = true,
                        ScrollBars = ScrollBars.Vertical,
                        BorderStyle = BorderStyle.None,
                        BackColor = Bg,
                        ForeColor = Text,
                        Font = _sharedDlgBodyFont,
                        Text = displayBody,
                        TabStop = false
                    };
                    ApplyDarkScrollbar(tb);
                    dlg.Controls.Add(tb);
                }
                else
                {
                    Label lbl = new Label
                    {
                        Bounds = new Rectangle(68, topPad, textW + 14, bodyH),
                        ForeColor = Text,
                        BackColor = Bg,
                        Text = displayBody,
                        TextAlign = ContentAlignment.MiddleLeft
                    };
                    dlg.Controls.Add(lbl);
                }

                // Alt buton cubugu
                Panel footer = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = footerH,
                    BackColor = Surface
                };
                footer.Paint += delegate(object s, PaintEventArgs e)
                {
                    using (Pen p = new Pen(Border, 1f))
                        e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
                };
                dlg.Controls.Add(footer);

                Func<string, DialogResult, bool, int, Button> addBtn = delegate(string bText, DialogResult dr, bool primary, int rightEdge)
                {
                    int bw = 104;
                    Button b = new Button
                    {
                        Text = bText,
                        Bounds = new Rectangle(rightEdge - bw, 11, bw, 34),
                        FlatStyle = FlatStyle.Flat,
                        Cursor = Cursors.Hand,
                        Font = _sharedDlgBoldFont,
                        BackColor = primary ? Accent : ListBg,
                        ForeColor = primary ? Current.AccentText : Text,
                        DialogResult = dr
                    };
                    b.FlatAppearance.BorderSize = primary ? 0 : 1;
                    if (!primary) b.FlatAppearance.BorderColor = Border;
                    ApplyRounded(b, 8);
                    footer.Controls.Add(b);
                    return b;
                };

                int rx = dlgW - 16;
                if (buttons == MessageBoxButtons.YesNo)
                {
                    Button bNo = addBtn(L.T("Hayır", "No"), DialogResult.No, false, rx);
                    Button bYes = addBtn(L.T("Evet", "Yes"), DialogResult.Yes, true, rx - 114);
                    dlg.AcceptButton = bYes;
                    dlg.CancelButton = bNo;
                }
                else if (buttons == MessageBoxButtons.YesNoCancel)
                {
                    Button bCan = addBtn(L.T("İptal", "Cancel"), DialogResult.Cancel, false, rx);
                    Button bNo = addBtn(L.T("Hayır", "No"), DialogResult.No, false, rx - 114);
                    Button bYes = addBtn(L.T("Evet", "Yes"), DialogResult.Yes, true, rx - 228);
                    dlg.AcceptButton = bYes;
                    dlg.CancelButton = bCan;
                }
                else if (buttons == MessageBoxButtons.OKCancel)
                {
                    Button bCan = addBtn(L.T("İptal", "Cancel"), DialogResult.Cancel, false, rx);
                    Button bOk = addBtn(L.T("Tamam", "OK"), DialogResult.OK, true, rx - 114);
                    dlg.AcceptButton = bOk;
                    dlg.CancelButton = bCan;
                }
                else
                {
                    Button bOk = addBtn(L.T("Tamam", "OK"), DialogResult.OK, true, rx);
                    dlg.AcceptButton = bOk;
                    dlg.CancelButton = bOk;
                }

                dlg.KeyPreview = true;
                dlg.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.Control && e.KeyCode == Keys.C)
                    {
                        try { Clipboard.SetText(displayBody); } catch { }
                    }
                };

                return (effectiveOwner != null) ? dlg.ShowDialog(effectiveOwner) : dlg.ShowDialog();
            }
        }

        public static string SanitizeFileNameBase(string raw, string fallback)
        {
            string s = (raw ?? "").Trim();
            if (s.Length > 0)
            {
                char[] invalid = Path.GetInvalidFileNameChars();
                System.Text.StringBuilder sb = new System.Text.StringBuilder(s.Length);
                for (int i = 0; i < s.Length; i++)
                {
                    char ch = s[i];
                    if (ch < 32 || Array.IndexOf(invalid, ch) >= 0) sb.Append('_');
                    else sb.Append(ch);
                }
                s = sb.ToString();
                while (s.Contains("..")) s = s.Replace("..", "_");
                s = s.Trim().Trim('.', ' ');
                if (s.Length > 120) s = s.Substring(0, 120).Trim().Trim('.', ' ');
            }
            if (string.IsNullOrWhiteSpace(s)) return fallback ?? "";
            string upper = s.ToUpperInvariant();
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" ||
                (upper.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && char.IsDigit(upper[3])))
                s = s + "_";
            return s;
        }

        /// <summary>
        /// Birden fazla dosya dönüştürülürken / birleştirilirken kullanıcıdan çıktı adı ister.
        /// allowKeepOriginal == true ise boş bırakıldığında her dosya kendi orijinal adıyla kaydedilir.
        /// </summary>
        public static string PromptOutputName(IWin32Window owner, string title, string promptText, string defaultName, string extLabel, bool allowKeepOriginal, out bool cancelled)
        {
            cancelled = false;
            Control ownerCtrl = owner as Control;
            bool visibleOwner = (ownerCtrl != null && !ownerCtrl.IsDisposed && ownerCtrl.Visible);
            IWin32Window effectiveOwner = visibleOwner ? owner : null;
            string cleanExt = (extLabel ?? "").Trim().TrimStart('.');
            using (Form dlg = new Form
            {
                Text = L.Tr(string.IsNullOrWhiteSpace(title) ? "Çıktı Adı Belirle" : title),
                ClientSize = new Size(456, 186),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = (effectiveOwner == null),
                StartPosition = (effectiveOwner != null) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
                TopMost = (effectiveOwner == null),
                BackColor = Bg,
                ForeColor = Text,
                Font = _sharedDlgBodyFont
            })
            {
                Icon ico = AppTools.LoadAppIcon();
                if (ico != null) dlg.Icon = ico;
                dlg.Shown += delegate { NativeMethods.ApplyDarkTitleBar(dlg.Handle); };

                Label lblPrompt = new Label
                {
                    Text = L.TranslateMessage(promptText ?? "Çıktı dosyası adını yazın:"),
                    Bounds = new Rectangle(16, 14, 424, 38),
                    ForeColor = Text
                };
                dlg.Controls.Add(lblPrompt);

                Panel txtWrap = new Panel
                {
                    Bounds = new Rectangle(16, 56, 424, 30),
                    BackColor = ListBg,
                    Padding = new Padding(6, 4, 6, 4)
                };
                txtWrap.Paint += delegate(object s, PaintEventArgs e)
                {
                    using (Pen p = new Pen(Border, 1f))
                        e.Graphics.DrawRectangle(p, 0, 0, txtWrap.Width - 1, txtWrap.Height - 1);
                };
                TextBox txt = new TextBox
                {
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.None,
                    BackColor = ListBg,
                    ForeColor = Text,
                    Font = _sharedDlgInputFont,
                    Text = defaultName ?? ""
                };
                txtWrap.Controls.Add(txt);
                dlg.Controls.Add(txtWrap);

                Label lblPreview = new Label
                {
                    Bounds = new Rectangle(16, 94, 424, 24),
                    ForeColor = Muted,
                    Font = _sharedDlgSmallFont,
                    AutoEllipsis = true
                };
                dlg.Controls.Add(lblPreview);

                Action updatePreview = delegate
                {
                    string raw = (txt.Text ?? "").Trim();
                    string extPart = string.IsNullOrEmpty(cleanExt) ? "" : ("." + cleanExt);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        if (allowKeepOriginal)
                            lblPreview.Text = L.T("Örnek: Her dosya kendi orijinal adıyla kaydedilir.", "Preview: Each file keeps its original name.");
                        else
                        {
                            string fb = SanitizeFileNameBase(defaultName, "Cikti");
                            lblPreview.Text = string.Format("{0}: {1}{2}", L.T("Örnek", "Preview"), fb, extPart);
                        }
                    }
                    else
                    {
                        string safe = SanitizeFileNameBase(raw, "Cikti");
                        if (allowKeepOriginal)
                            lblPreview.Text = string.Format("{0}: {1}_01{2}, {1}_02{2}, …", L.T("Örnek", "Preview"), safe, extPart);
                        else
                            lblPreview.Text = string.Format("{0}: {1}{2}", L.T("Örnek", "Preview"), safe, extPart);
                    }
                };
                txt.TextChanged += delegate { updatePreview(); };
                updatePreview();

                Button btnCancel = new Button
                {
                    Text = L.T("İptal", "Cancel"),
                    Bounds = new Rectangle(228, 134, 98, 34),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    BackColor = Surface,
                    ForeColor = Text,
                    DialogResult = DialogResult.Cancel
                };
                btnCancel.FlatAppearance.BorderSize = 0;
                ApplyRounded(btnCancel, 8);
                dlg.Controls.Add(btnCancel);

                Button btnOk = new Button
                {
                    Text = L.T("Devam Et", "Continue"),
                    Bounds = new Rectangle(334, 134, 106, 34),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Font = _sharedDlgBoldFont,
                    BackColor = Accent,
                    ForeColor = Current.AccentText,
                    DialogResult = DialogResult.OK
                };
                btnOk.FlatAppearance.BorderSize = 0;
                ApplyRounded(btnOk, 8);
                dlg.Controls.Add(btnOk);

                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;
                dlg.Shown += delegate { txt.Focus(); txt.SelectAll(); };

                DialogResult dr = (effectiveOwner != null) ? dlg.ShowDialog(effectiveOwner) : dlg.ShowDialog();
                if (dr != DialogResult.OK)
                {
                    cancelled = true;
                    return null;
                }
                string entered = (txt.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(entered))
                    return allowKeepOriginal ? "" : SanitizeFileNameBase(defaultName, "Cikti");
                return SanitizeFileNameBase(entered, allowKeepOriginal ? "" : SanitizeFileNameBase(defaultName, "Cikti"));
            }
        }

        public static void ApplyRounded(Button btn, int radius)
        {
            if (btn == null || btn.Width <= radius || btn.Height <= radius) return;
            try
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    int w = btn.Width, h = btn.Height;
                    path.AddArc(0, 0, radius, radius, 180, 90);
                    path.AddArc(w - radius, 0, radius, radius, 270, 90);
                    path.AddArc(w - radius, h - radius, radius, radius, 0, 90);
                    path.AddArc(0, h - radius, radius, radius, 90, 90);
                    path.CloseFigure();
                    Region old = btn.Region;
                    btn.Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }
    }

    internal sealed class MenuScreenGuard
    {
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int EdgePad = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private sealed class DropDownClamper : NativeWindow
        {
            private readonly ToolStripDropDown _dd;
            private readonly MenuScreenGuard _guard;
            private readonly ToolStripDropDown _parentDd;

            public DropDownClamper(ToolStripDropDown dd, MenuScreenGuard guard, ToolStripDropDown parentDd)
            {
                _dd = dd;
                _guard = guard;
                _parentDd = parentDd;
                _dd.HandleCreated += OnHandleCreated;
                _dd.HandleDestroyed += OnHandleDestroyed;
                if (_dd.IsHandleCreated) AssignHandle(_dd.Handle);
            }

            private void OnHandleCreated(object sender, EventArgs e)
            {
                if (Handle != IntPtr.Zero) ReleaseHandle();
                if (_dd.IsHandleCreated) AssignHandle(_dd.Handle);
            }

            private void OnHandleDestroyed(object sender, EventArgs e)
            {
                if (Handle != IntPtr.Zero) ReleaseHandle();
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero)
                {
                    try
                    {
                        WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
                        if ((wp.flags & SWP_NOMOVE) == 0)
                        {
                            int w = ((wp.flags & SWP_NOSIZE) == 0 && wp.cx > 0) ? wp.cx : _dd.Width;
                            int h = ((wp.flags & SWP_NOSIZE) == 0 && wp.cy > 0) ? wp.cy : _dd.Height;
                            if (w <= 0 || h <= 0)
                            {
                                Size pref = _dd.GetPreferredSize(Size.Empty);
                                if (w <= 0) w = pref.Width;
                                if (h <= 0) h = pref.Height;
                            }

                            Point clamped = _guard.ClampLocation(_parentDd, new Point(wp.x, wp.y), new Size(w, h));
                            if (clamped.X != wp.x || clamped.Y != wp.y)
                            {
                                wp.x = clamped.X;
                                wp.y = clamped.Y;
                                Marshal.StructureToPtr(wp, m.LParam, false);
                            }
                        }
                    }
                    catch { }
                }
                base.WndProc(ref m);
            }
        }

        private static readonly Dictionary<ContextMenuStrip, MenuScreenGuard> _guards =
            new Dictionary<ContextMenuStrip, MenuScreenGuard>();

        private readonly ContextMenuStrip _root;
        private readonly HashSet<ToolStripDropDown> _attached = new HashSet<ToolStripDropDown>();
        private readonly List<DropDownClamper> _clampers = new List<DropDownClamper>();
        private readonly Dictionary<ToolStripDropDown, Size> _subSizeCache = new Dictionary<ToolStripDropDown, Size>();
        private readonly Timer _syncTimer;
        private ToolStripItem _lastHoverItem;
        private int _hoverStableTicks;
        private int _outsideTicks;
        private Rectangle _activeScreen = Rectangle.Empty;

        private MenuScreenGuard(ContextMenuStrip root)
        {
            _root = root;
            _syncTimer = new Timer { Interval = 60 };
            _syncTimer.Tick += SyncTimer_Tick;
            _root.Disposed += delegate
            {
                _guards.Remove(_root);
                _syncTimer.Stop();
                _syncTimer.Dispose();
            };
            _root.Opening += delegate
            {
                _syncTimer.Stop();
                _lastHoverItem = null;
                _hoverStableTicks = 0;
                _outsideTicks = 0;
                _subSizeCache.Clear();
                CloseAllSubMenusInternal(_root);
                if (_activeScreen.IsEmpty)
                    _activeScreen = Screen.FromPoint(Cursor.Position).WorkingArea;
            };
            _root.Opened += delegate
            {
                EnforceFinalBounds(_root, null);
                _lastHoverItem = null;
                _hoverStableTicks = 0;
                _outsideTicks = 0;
                _syncTimer.Start();
            };
            _root.Closing += delegate
            {
                _syncTimer.Stop();
                _lastHoverItem = null;
                _hoverStableTicks = 0;
                _outsideTicks = 0;
                CloseAllSubMenusInternal(_root);
            };
            _root.Closed += delegate
            {
                _syncTimer.Stop();
                _lastHoverItem = null;
                _hoverStableTicks = 0;
                _outsideTicks = 0;
                _activeScreen = Rectangle.Empty;
                CloseAllSubMenusInternal(_root);
            };
            AttachDropDown(_root, null);
        }

        private void SyncTimer_Tick(object sender, EventArgs e)
        {
            if (_root == null || _root.IsDisposed || !_root.Visible)
            {
                _syncTimer.Stop();
                return;
            }

            try
            {
                Point curPos = Cursor.Position;

                // 1) Fare acik bir alt menunun icindeyse o alt menuyu acik tut (secenek seciliyor)
                ToolStripMenuItem activeChildOwner = FindOpenChildOwnerContaining(_root, curPos);
                if (activeChildOwner != null)
                {
                    _outsideTicks = 0;
                    _lastHoverItem = activeChildOwner;
                    _hoverStableTicks = 0;
                    // Yine de baska acik kardes alt menu kaldiysa aninda kapat
                    CloseSiblingDropDowns(_root, activeChildOwner);
                    return;
                }

                // 2) Fare ana menunun icindeyse uzerindeki ogeye gore alt menuleri tekil ve temiz yonet
                Rectangle rootRect = GetActualBounds(_root);
                if (rootRect.Contains(curPos))
                {
                    _outsideTicks = 0;
                    Point clientPt = _root.PointToClient(curPos);
                    ToolStripItem hit = _root.GetItemAt(clientPt);

                    if (hit == _lastHoverItem)
                        _hoverStableTicks++;
                    else
                    {
                        _lastHoverItem = hit;
                        _hoverStableTicks = 0;
                    }

                    ToolStripMenuItem hitMi = hit as ToolStripMenuItem;
                    bool hitHasSub = (hitMi != null && hitMi.Enabled && hitMi.HasDropDownItems);
                    bool anySubOpen = HasAnyOpenSubMenu(_root);

                    // 1 onay tikinde (~60-90 ms): capraz alt menu gecisini korur ama hizli ve takilmasiz gecis saglar
                    int neededTicks = anySubOpen ? 1 : 1;
                    if (_hoverStableTicks < neededTicks) return;

                    if (hitHasSub)
                    {
                        CloseSiblingDropDowns(_root, hitMi);
                        if (!hitMi.DropDown.Visible)
                        {
                            hitMi.Select();
                            hitMi.ShowDropDown();
                        }
                    }
                    else
                    {
                        // Normal ogeye, ayirici cizgiye veya bos kenara gecildi -> tum acik alt menuleri kapat!
                        if (anySubOpen)
                            CloseSiblingDropDowns(_root, null);
                    }
                    return;
                }

                // 3) Fare hem ana menunun hem alt menulerin tamamen disina ciktiysa acik kalan alt menuleri kapat
                _lastHoverItem = null;
                _hoverStableTicks = 0;
                if (HasAnyOpenSubMenu(_root))
                {
                    _outsideTicks++;
                    if (_outsideTicks >= 3) // ~180 ms disarida kalinca acik alt menuyu kapat
                    {
                        _outsideTicks = 0;
                        CloseSiblingDropDowns(_root, null);
                    }
                }
                else
                {
                    _outsideTicks = 0;
                }
            }
            catch { }
        }

        private static bool HasAnyOpenSubMenu(ToolStripDropDown parent)
        {
            if (parent == null || parent.IsDisposed) return false;
            foreach (ToolStripItem item in parent.Items)
            {
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi == null || !mi.HasDropDownItems) continue;
                if (mi.DropDown != null && !mi.DropDown.IsDisposed && mi.DropDown.Visible)
                    return true;
            }
            return false;
        }

        private static ToolStripMenuItem FindOpenChildOwnerContaining(ToolStripDropDown parent, Point screenPt)
        {
            if (parent == null || parent.IsDisposed) return null;
            foreach (ToolStripItem item in parent.Items)
            {
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi == null || !mi.HasDropDownItems) continue;
                ToolStripDropDown sub = mi.DropDown;
                if (sub != null && !sub.IsDisposed && sub.Visible)
                {
                    Rectangle r = GetActualBounds(sub);
                    // 4px tolerans: ana menu ile alt menu arasindaki kenar gecisinde kapanma olmasin
                    r.Inflate(4, 2);
                    if (r.Contains(screenPt)) return mi;
                    if (FindOpenChildOwnerContaining(sub, screenPt) != null) return mi;
                }
            }
            return null;
        }

        private static void CloseSiblingDropDowns(ToolStripDropDown parent, ToolStripMenuItem exceptItem)
        {
            if (parent == null || parent.IsDisposed) return;
            foreach (ToolStripItem item in parent.Items)
            {
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi == null || mi == exceptItem || !mi.HasDropDownItems) continue;
                try
                {
                    if (mi.DropDown != null && !mi.DropDown.IsDisposed && mi.DropDown.Visible)
                    {
                        CloseAllSubMenusInternal(mi.DropDown);
                        mi.HideDropDown();
                    }
                }
                catch { }
            }
        }

        private static void CloseAllSubMenusInternal(ToolStripDropDown dd)
        {
            if (dd == null || dd.IsDisposed) return;
            foreach (ToolStripItem item in dd.Items)
            {
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi == null || !mi.HasDropDownItems) continue;
                try
                {
                    if (mi.DropDown != null && !mi.DropDown.IsDisposed)
                    {
                        CloseAllSubMenusInternal(mi.DropDown);
                        if (mi.DropDown.Visible)
                            mi.HideDropDown();
                    }
                }
                catch { }
            }
        }

        public static void CloseAllSubMenus(ContextMenuStrip root)
        {
            if (root == null || root.IsDisposed) return;
            CloseAllSubMenusInternal(root);
        }

        public static void Attach(ContextMenuStrip root)
        {
            if (root == null) return;
            MenuScreenGuard guard;
            if (!_guards.TryGetValue(root, out guard))
            {
                guard = new MenuScreenGuard(root);
                _guards[root] = guard;
            }
            guard.AttachChildrenRecursive(root);
        }

        public static void SetActiveScreen(ContextMenuStrip root, Rectangle workingArea)
        {
            if (root == null) return;
            MenuScreenGuard guard;
            if (!_guards.TryGetValue(root, out guard))
            {
                guard = new MenuScreenGuard(root);
                _guards[root] = guard;
            }
            guard._activeScreen = workingArea;
            guard.AttachChildrenRecursive(root);
        }

        private Rectangle GetActiveScreen(Point fallbackPt)
        {
            if (!_activeScreen.IsEmpty) return _activeScreen;
            return Screen.FromPoint(fallbackPt).WorkingArea;
        }

        private static Rectangle GetActualBounds(ToolStripDropDown dd)
        {
            if (dd == null) return Rectangle.Empty;
            if (dd.IsHandleCreated)
            {
                RECT rc;
                if (GetWindowRect(dd.Handle, out rc))
                    return new Rectangle(rc.Left, rc.Top, Math.Max(0, rc.Right - rc.Left), Math.Max(0, rc.Bottom - rc.Top));
            }
            return dd.Bounds;
        }

        private void AttachDropDown(ToolStripDropDown dd, ToolStripDropDown parentDd)
        {
            if (dd == null || _attached.Contains(dd)) return;
            _attached.Add(dd);
            _clampers.Add(new DropDownClamper(dd, this, parentDd));
        }

        private void AttachChildrenRecursive(ToolStripDropDown parent)
        {
            if (parent == null) return;
            ToolStripDropDown capParent = parent;
            foreach (ToolStripItem item in parent.Items)
            {
                if (item == null || item.IsDisposed) continue;
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi == null || !mi.HasDropDownItems) continue;

                ToolStripDropDown sub = mi.DropDown;
                if (!_attached.Contains(sub))
                {
                    AttachDropDown(sub, parent);
                    ToolStripMenuItem capMi = mi;
                    ToolStripDropDown capSub = sub;

                    capMi.DropDownOpening += delegate
                    {
                        // Ayni anda asla 2 alt menu acik kalmasin!
                        CloseSiblingDropDowns(capParent, capMi);

                        Rectangle pb = GetActualBounds(capParent);
                        Rectangle wa = GetActiveScreen(new Point(pb.Left + pb.Width / 2, pb.Top + pb.Height / 2));
                        Size sz;
                        if (!_subSizeCache.TryGetValue(capSub, out sz))
                        {
                            sz = capSub.Size;
                            if (sz.Width < 40 || sz.Height < 20)
                                sz = capSub.GetPreferredSize(Size.Empty);
                            _subSizeCache[capSub] = sz;
                        }
                        int subW = Math.Max(80, sz.Width);
                        int subH = Math.Max(28, sz.Height);

                        Rectangle itemScreen = capParent.RectangleToScreen(capMi.Bounds);
                        bool fitsRight = (pb.Right + subW <= wa.Right - EdgePad);
                        bool fitsLeft = (pb.Left - subW >= wa.Left + EdgePad);
                        bool fitsDown = (itemScreen.Top + subH <= wa.Bottom - EdgePad);

                        // Alt menu sagda aktif ekrana sigmiyorsa kesinlikle SOLA acilsin (2. ekrana tasmasin)
                        ToolStripDropDownDirection nextDir;
                        if (fitsRight)
                            nextDir = fitsDown ? ToolStripDropDownDirection.Right : ToolStripDropDownDirection.AboveRight;
                        else if (fitsLeft)
                            nextDir = fitsDown ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.AboveLeft;
                        else
                            nextDir = fitsDown ? ToolStripDropDownDirection.Left : ToolStripDropDownDirection.AboveLeft;
                        if (capMi.DropDownDirection != nextDir)
                            capMi.DropDownDirection = nextDir;
                    };

                    capSub.Opened += delegate
                    {
                        _subSizeCache[capSub] = capSub.Size;
                        EnforceFinalBounds(capSub, capParent);
                    };
                }
                AttachChildrenRecursive(sub);
            }
        }

        private Point ClampLocation(ToolStripDropDown parentDd, Point proposed, Size size)
        {
            int w = Math.Max(1, size.Width);
            int h = Math.Max(1, size.Height);

            Rectangle pb = (parentDd != null) ? GetActualBounds(parentDd) : Rectangle.Empty;
            Point refPt = (parentDd != null && !pb.IsEmpty)
                ? new Point(pb.Left + pb.Width / 2, pb.Top + pb.Height / 2)
                : new Point(proposed.X, proposed.Y);
            Rectangle wa = GetActiveScreen(refPt);

            int x = proposed.X;
            int y = proposed.Y;

            if (parentDd != null && !pb.IsEmpty)
            {
                // Alt menu: eger aktif ekranin sagina tasiyorsa ana menunun SOLUNA gecir
                if (x + w > wa.Right - EdgePad)
                {
                    int leftX = pb.Left - w + 2;
                    x = (leftX >= wa.Left + EdgePad) ? leftX : Math.Max(wa.Left + EdgePad, wa.Right - w - EdgePad);
                }
                // Eger aktif ekranin soluna tasiyorsa ana menunun SAGINA gecir
                else if (x < wa.Left + EdgePad)
                {
                    int rightX = pb.Right - 2;
                    x = (rightX + w <= wa.Right - EdgePad) ? rightX : Math.Min(wa.Right - w - EdgePad, wa.Left + EdgePad);
                }
            }
            else
            {
                // Ana menu: ekran disina / 2. ekrana tasmasin, sola veya saga cek
                if (x + w > wa.Right - EdgePad) x = wa.Right - w - EdgePad;
                if (x < wa.Left + EdgePad) x = wa.Left + EdgePad;
            }

            // Kesin sinir kilidi (2. ekrana veya ekran disina 1 piksel bile tasmasin)
            if (x + w > wa.Right - EdgePad) x = wa.Right - w - EdgePad;
            if (x < wa.Left + EdgePad) x = wa.Left + EdgePad;

            if (y + h > wa.Bottom - EdgePad) y = wa.Bottom - h - EdgePad;
            if (y < wa.Top + EdgePad) y = wa.Top + EdgePad;

            return new Point(x, y);
        }

        private void EnforceFinalBounds(ToolStripDropDown dd, ToolStripDropDown parentDd)
        {
            if (dd == null || !dd.IsHandleCreated) return;
            try
            {
                Rectangle cur = GetActualBounds(dd);
                if (cur.Width <= 0 || cur.Height <= 0) return;
                Point target = ClampLocation(parentDd, cur.Location, cur.Size);
                if (target.X != cur.X || target.Y != cur.Y)
                {
                    SetWindowPos(dd.Handle, IntPtr.Zero, target.X, target.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                }
            }
            catch { }
        }
    }

    internal struct MenuThemeColors
    {
        public Color Bg;
        public Color Border;
        public Color HoverBg;
        public Color HoverBorder;
        public Color Text;
        public Color HoverText;
        public Color MutedText;
        public Color Accent;
        public Color AccentFg;
        public Color Separator;
        public bool IsLight;
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Func<MenuThemeColors> _provider;
        private MenuThemeColors _cachedPal;
        private bool _hasCache;
        public Func<MenuThemeColors> ColorProvider { get { return _provider; } }

        public DarkMenuRenderer() : this(DarkUi.GetAppMenuColors) { }

        public DarkMenuRenderer(Func<MenuThemeColors> colorProvider) : base(new DarkMenuColors(colorProvider ?? DarkUi.GetAppMenuColors))
        {
            _provider = colorProvider ?? DarkUi.GetAppMenuColors;
            RoundedEdges = false;
        }

        public DarkMenuRenderer(Func<MenuThemeColors> colorProvider, MenuThemeColors initialPalette) : base(new DarkMenuColors(colorProvider ?? DarkUi.GetAppMenuColors))
        {
            _provider = colorProvider ?? DarkUi.GetAppMenuColors;
            _cachedPal = initialPalette;
            _hasCache = true;
            RoundedEdges = false;
        }

        public void UpdateCachedPalette(MenuThemeColors pal)
        {
            _cachedPal = pal;
            _hasCache = true;
        }

        private MenuThemeColors Pal()
        {
            if (_hasCache) return _cachedPal;
            _cachedPal = _provider != null ? _provider() : DarkUi.GetAppMenuColors();
            _hasCache = true;
            return _cachedPal;
        }

        private static GraphicsPath CreateRoundedRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            using (SolidBrush br = new SolidBrush(pal.Bg))
                e.Graphics.FillRectangle(br, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            using (SolidBrush br = new SolidBrush(pal.Bg))
                e.Graphics.FillRectangle(br, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            if (r.Width <= 0 || r.Height <= 0) return;
            using (Pen pen = new Pen(pal.Border, 1f))
                e.Graphics.DrawRectangle(pen, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            Rectangle full = new Rectangle(Point.Empty, e.Item.Size);
            using (SolidBrush bg = new SolidBrush(pal.Bg))
                e.Graphics.FillRectangle(bg, full);

            if (e.Item.Enabled && (e.Item.Selected || e.Item.Pressed))
            {
                Rectangle pill = new Rectangle(3, 1, Math.Max(4, e.Item.Width - 6), Math.Max(4, e.Item.Height - 2));
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath gp = CreateRoundedRect(pill, 5))
                {
                    using (SolidBrush hb = new SolidBrush(pal.HoverBg))
                        e.Graphics.FillPath(hb, gp);
                    using (Pen hp = new Pen(pal.HoverBorder, 1f))
                        e.Graphics.DrawPath(hp, gp);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            if (!e.Item.Enabled)
                e.TextColor = pal.MutedText;
            else if (e.Item.Selected || e.Item.Pressed)
                e.TextColor = pal.HoverText;
            else
                e.TextColor = pal.Text;

            TextRenderer.DrawText(
                e.Graphics,
                e.Text,
                e.TextFont ?? DarkUi.GetMenuFont(),
                e.TextRectangle,
                e.TextColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.HidePrefix);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int box = 14;
            int cx = e.ImageRectangle.X + Math.Max(0, (e.ImageRectangle.Width - box) / 2);
            int cy = e.ImageRectangle.Y + Math.Max(0, (e.ImageRectangle.Height - box) / 2);
            Rectangle r = new Rectangle(cx, cy, box, box);

            using (GraphicsPath gp = CreateRoundedRect(r, 4))
            using (SolidBrush br = new SolidBrush(pal.Accent))
                e.Graphics.FillPath(br, gp);

            using (Pen chk = new Pen(pal.AccentFg, 1.9f))
            {
                chk.StartCap = LineCap.Round;
                chk.EndCap = LineCap.Round;
                chk.LineJoin = LineJoin.Round;
                e.Graphics.DrawLines(chk, new PointF[] {
                    new PointF(r.X + 3.2f, r.Y + 7.2f),
                    new PointF(r.X + 6.0f, r.Y + 10.0f),
                    new PointF(r.X + 10.8f, r.Y + 4.3f)
                });
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color arrowCol = !e.Item.Enabled ? pal.MutedText : (e.Item.Selected ? pal.HoverText : pal.MutedText);
            float cx = e.ArrowRectangle.Left + e.ArrowRectangle.Width * 0.5f;
            float cy = e.ArrowRectangle.Top + e.ArrowRectangle.Height * 0.5f;
            using (Pen p = new Pen(arrowCol, 1.6f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                e.Graphics.DrawLines(p, new PointF[] {
                    new PointF(cx - 2.2f, cy - 3.8f),
                    new PointF(cx + 2.2f, cy),
                    new PointF(cx - 2.2f, cy + 3.8f)
                });
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            MenuThemeColors pal = Pal();
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(pal.Separator, 1f))
                e.Graphics.DrawLine(p, 10, y, Math.Max(10, e.Item.Width - 10), y);
        }
    }

    internal sealed class DarkMenuColors : ProfessionalColorTable
    {
        private readonly Func<MenuThemeColors> _provider;
        public DarkMenuColors() : this(DarkUi.GetAppMenuColors) { }
        public DarkMenuColors(Func<MenuThemeColors> provider) { _provider = provider ?? DarkUi.GetAppMenuColors; }

        public override Color ToolStripDropDownBackground { get { return _provider().Bg; } }
        public override Color MenuBorder { get { return _provider().Border; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return _provider().HoverBg; } }
        public override Color MenuItemSelectedGradientBegin { get { return _provider().HoverBg; } }
        public override Color MenuItemSelectedGradientEnd { get { return _provider().HoverBg; } }
        public override Color SeparatorDark { get { return _provider().Separator; } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
        public override Color ImageMarginGradientBegin { get { return _provider().Bg; } }
        public override Color ImageMarginGradientMiddle { get { return _provider().Bg; } }
        public override Color ImageMarginGradientEnd { get { return _provider().Bg; } }
        public override Color CheckBackground { get { return Color.Transparent; } }
        public override Color CheckSelectedBackground { get { return Color.Transparent; } }
        public override Color CheckPressedBackground { get { return Color.Transparent; } }
    }

    /// <summary>
    /// Beyaz onay kutusu ve mavi secim cubugu olmayan ozel cizimli tema uyumlu CheckedListBox.
    /// </summary>
    internal sealed class DarkCheckedListBox : CheckedListBox
    {
        public DarkCheckedListBox()
        {
            DoubleBuffered = true;
            BorderStyle = BorderStyle.None;
            BackColor = DarkUi.ListBg;
            ForeColor = DarkUi.Text;
            ItemHeight = 24;
            IntegralHeight = false;
            CheckOnClick = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();
            DarkUi.ApplyDarkScrollbar(this);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (SolidBrush bg = new SolidBrush(DarkUi.ListBg))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                return;
            }
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isChecked = GetItemChecked(e.Index);
            Color rowBg = selected ? DarkUi.SelectBg : ((e.Index % 2 == 0) ? DarkUi.ListBg : DarkUi.ListAlt);

            using (SolidBrush br = new SolidBrush(rowBg))
                e.Graphics.FillRectangle(br, e.Bounds);

            if (selected)
            {
                using (SolidBrush acc = new SolidBrush(DarkUi.Accent))
                    e.Graphics.FillRectangle(acc, e.Bounds.Left, e.Bounds.Top + 3, 2, Math.Max(1, e.Bounds.Height - 6));
            }

            // Minimalist tema uyumlu onay kutusu
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int boxSize = 14;
            int bx = e.Bounds.Left + 8;
            int by = e.Bounds.Top + (e.Bounds.Height - boxSize) / 2;
            Rectangle boxRect = new Rectangle(bx, by, boxSize, boxSize);

            if (isChecked)
            {
                using (SolidBrush cbg = new SolidBrush(DarkUi.Accent))
                    e.Graphics.FillRectangle(cbg, boxRect);
                using (Pen chk = new Pen(DarkUi.Current.AccentText, 2f))
                {
                    chk.StartCap = LineCap.Round;
                    chk.EndCap = LineCap.Round;
                    e.Graphics.DrawLines(chk, new PointF[] {
                        new PointF(bx + 3f, by + 7.2f),
                        new PointF(bx + 6f, by + 10.2f),
                        new PointF(bx + 11f, by + 4f)
                    });
                }
            }
            else
            {
                using (SolidBrush ubg = new SolidBrush(DarkUi.Bg))
                    e.Graphics.FillRectangle(ubg, boxRect);
                using (Pen ub = new Pen(DarkUi.Border, 1f))
                    e.Graphics.DrawRectangle(ub, boxRect);
            }

            string text = Convert.ToString(Items[e.Index]);
            Rectangle tr = new Rectangle(bx + boxSize + 8, e.Bounds.Top, Math.Max(0, e.Bounds.Width - (bx + boxSize + 12)), e.Bounds.Height);
            Color fg = selected ? DarkUi.GetContrastText(rowBg) : (isChecked ? DarkUi.Text : DarkUi.Muted);
            TextRenderer.DrawText(e.Graphics, text, Font, tr, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            using (Pen sep = new Pen(DarkUi.Border))
                e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0014) // WM_ERASEBKGND: beyaz parlama onlemi
            {
                try
                {
                    using (Graphics g = Graphics.FromHdc(m.WParam))
                    using (SolidBrush br = new SolidBrush(DarkUi.ListBg))
                        g.FillRectangle(br, ClientRectangle);
                    m.Result = (IntPtr)1;
                    return;
                }
                catch { }
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>
    /// Beyaz cerceve / beyaz ok dugmesi olmayan tam tema uyumlu ComboBox.
    /// </summary>
    internal sealed class DarkComboBox : ComboBox
    {
        private const int WM_PAINT = 0x000F;

        public DarkComboBox()
        {
            FlatStyle = FlatStyle.Flat;
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = DarkUi.Surface;
            ForeColor = DarkUi.Text;
            ItemHeight = 22;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool dropped = (e.State & DrawItemState.ComboBoxEdit) != DrawItemState.ComboBoxEdit;
            Color bg = (selected && dropped) ? DarkUi.SelectBg : DarkUi.Surface;
            Color fg = (selected && dropped) ? DarkUi.GetContrastText(bg) : DarkUi.Text;
            using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
            TextRenderer.DrawText(e.Graphics, L.Tr(Items[e.Index].ToString()), Font,
                new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT && DropDownStyle == ComboBoxStyle.DropDownList)
            {
                try
                {
                    using (Graphics g = Graphics.FromHwnd(Handle))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        Rectangle r = ClientRectangle;
                        Color bgCol = Enabled ? DarkUi.Surface : DarkUi.Blend(DarkUi.Bg, DarkUi.Surface, 0.55);
                        using (SolidBrush bg = new SolidBrush(bgCol))
                            g.FillRectangle(bg, r);
                        using (Pen border = new Pen(Focused ? DarkUi.Cyan : DarkUi.Border, 1f))
                            g.DrawRectangle(border, 0, 0, r.Width - 1, r.Height - 1);

                        string txt = SelectedIndex >= 0 && SelectedIndex < Items.Count ? L.Tr(Convert.ToString(Items[SelectedIndex])) : "";
                        Rectangle tr = new Rectangle(8, 0, Math.Max(0, r.Width - 28), r.Height);
                        TextRenderer.DrawText(g, txt, Font, tr, Enabled ? DarkUi.Text : DarkUi.Muted,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

                        // Minimalist tema uyumlu ok simgesi
                        float cx = r.Width - 14f;
                        float cy = r.Height * 0.5f;
                        Color arrowCol = Enabled ? DarkUi.Muted : DarkUi.Blend(DarkUi.Muted, DarkUi.Bg, 0.45);
                        using (Pen ap = new Pen(arrowCol, 1.6f))
                        {
                            ap.StartCap = LineCap.Round;
                            ap.EndCap = LineCap.Round;
                            g.DrawLines(ap, new PointF[] {
                                new PointF(cx - 4f, cy - 2f),
                                new PointF(cx, cy + 2.2f),
                                new PointF(cx + 4f, cy - 2f)
                            });
                        }
                    }
                }
                catch { }
            }
        }
    }
}
