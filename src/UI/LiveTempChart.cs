using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GamingPCDoctor.UI
{
    public class LiveTempChart : Control
    {
        private const int MaxPoints = 45;
        private readonly List<double?> _gpu = new List<double?>();
        private readonly List<double?> _cpu = new List<double?>();
        private readonly List<double?> _mobo = new List<double?>();
        private readonly List<double?> _ram = new List<double?>();

        public LiveTempChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.BgCard;
        }

        public void AddSample(double? gpuC, double? cpuC, double? moboC, double? ramC)
        {
            Push(_gpu, gpuC);
            Push(_cpu, cpuC);
            Push(_mobo, moboC);
            Push(_ram, ramC);
            Invalidate();
        }

        public void ClearSamples()
        {
            _gpu.Clear();
            _cpu.Clear();
            _mobo.Clear();
            _ram.Clear();
            Invalidate();
        }

        private static void Push(List<double?> list, double? val)
        {
            list.Add(val);
            if (list.Count > MaxPoints) list.RemoveAt(0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle bounds = ClientRectangle;
            using (SolidBrush bg = new SolidBrush(Theme.BgCard))
            {
                g.FillRectangle(bg, bounds);
            }
            using (Pen borderPen = new Pen(Theme.BorderColor, 1))
            {
                g.DrawRectangle(borderPen, 0, 0, bounds.Width - 1, bounds.Height - 1);
            }

            int padLeft = 44;
            int padRight = 18;
            int padTop = 34;
            int padBottom = 22;
            int plotW = bounds.Width - padLeft - padRight;
            int plotH = bounds.Height - padTop - padBottom;
            if (plotW < 60 || plotH < 50) return;

            // Legend header
            DrawLegend(g, bounds.Width);

            // Grid lines (20, 40, 60, 80, 100 C)
            using (Pen gridPen = new Pen(Color.FromArgb(40, 148, 163, 184), 1))
            using (SolidBrush lblBrush = new SolidBrush(Theme.TextMuted))
            {
                for (int temp = 20; temp <= 100; temp += 20)
                {
                    float y = padTop + plotH - (float)((temp / 105.0) * plotH);
                    g.DrawLine(gridPen, padLeft, y, padLeft + plotW, y);
                    g.DrawString(temp + "°C", Theme.FontSmall, lblBrush, 4, y - 7);
                }
            }

            // 85C Danger Threshold dashed line
            float dangerY = padTop + plotH - (float)((85.0 / 105.0) * plotH);
            using (Pen dangerPen = new Pen(Color.FromArgb(140, 239, 68, 68), 1.2f))
            {
                dangerPen.DashStyle = DashStyle.Dash;
                g.DrawLine(dangerPen, padLeft, dangerY, padLeft + plotW, dangerY);
            }

            // Series lines
            DrawSeries(g, _gpu, Theme.AccentCyan, padLeft, padTop, plotW, plotH);
            DrawSeries(g, _cpu, Theme.AccentOrange, padLeft, padTop, plotW, plotH);
            DrawSeries(g, _mobo, Theme.AccentPurple, padLeft, padTop, plotW, plotH);
            DrawSeries(g, _ram, Theme.StatusOk, padLeft, padTop, plotW, plotH);
        }

        private void DrawLegend(Graphics g, int width)
        {
            int x = 14;
            int y = 9;
            x = DrawLegendItem(g, x, y, Theme.AccentCyan, "GPU كرت الشاشة");
            x = DrawLegendItem(g, x + 16, y, Theme.AccentOrange, "CPU المعالج");
            x = DrawLegendItem(g, x + 16, y, Theme.AccentPurple, "Motherboard اللوحة");
            DrawLegendItem(g, x + 16, y, Theme.StatusOk, "RAM الرام");
        }

        private int DrawLegendItem(Graphics g, int x, int y, Color c, string label)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillEllipse(b, x, y + 4, 9, 9);
            }
            using (SolidBrush tb = new SolidBrush(Theme.TextPrimary))
            {
                g.DrawString(label, Theme.FontSmall, tb, x + 13, y + 1);
            }
            SizeF sz = g.MeasureString(label, Theme.FontSmall);
            return x + 13 + (int)sz.Width;
        }

        private void DrawSeries(Graphics g, List<double?> series, Color color, int left, int top, int width, int height)
        {
            if (series.Count < 2) return;
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < series.Count; i++)
            {
                if (!series[i].HasValue) continue;
                double clamped = Math.Max(0, Math.Min(105, series[i].Value));
                float x = left + (float)i * width / (MaxPoints - 1);
                float y = top + height - (float)((clamped / 105.0) * height);
                pts.Add(new PointF(x, y));
            }
            if (pts.Count < 2) return;

            using (Pen p = new Pen(color, 2.2f))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, pts.ToArray());
            }

            PointF last = pts[pts.Count - 1];
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillEllipse(b, last.X - 3.5f, last.Y - 3.5f, 7f, 7f);
            }
        }
    }
}
