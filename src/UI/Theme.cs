using System;
using System.Drawing;
using System.Windows.Forms;
using GamingPCDoctor.Models;

namespace GamingPCDoctor.UI
{
    public static class Theme
    {
        // Official ULTRA PC GAMERS Brand Palette (Obsidian Dark + Electric Mint-Cyan #16DCCC + Deep Tech Teal #0082A8)
        public static readonly Color BgCanvas = Color.FromArgb(11, 15, 20);       // #0B0F14 Obsidian
        public static readonly Color BgSidebar = Color.FromArgb(15, 20, 27);      // #0F141B Charcoal Slate
        public static readonly Color BgCard = Color.FromArgb(20, 27, 36);         // #141B24 Card Surface
        public static readonly Color BgElevated = Color.FromArgb(28, 38, 50);     // #1C2632 Elevated Surface
        public static readonly Color BorderColor = Color.FromArgb(40, 56, 72);    // #283848 Subtle Teal-Slate Border

        public static readonly Color TextPrimary = Color.FromArgb(238, 244, 248); // #EEF4F8
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);   // #94A3B8

        public static readonly Color AccentCyan = Color.FromArgb(22, 220, 204);   // #16DCCC Official Brand Mint-Cyan
        public static readonly Color AccentTeal = Color.FromArgb(0, 130, 168);    // #0082A8 Official Brand Deep Teal
        public static readonly Color AccentIce = Color.FromArgb(118, 207, 234);   // #76CFEA Official Brand Ice Highlight
        public static readonly Color AccentBlue = Color.FromArgb(0, 130, 168);    // #0082A8
        public static readonly Color AccentPurple = Color.FromArgb(168, 85, 247); // #A855F7
        public static readonly Color AccentOrange = Color.FromArgb(249, 115, 22); // #F97316

        public static readonly Color StatusOk = Color.FromArgb(34, 197, 94);      // #22C55E
        public static readonly Color StatusWarn = Color.FromArgb(245, 158, 11);   // #F59E0B
        public static readonly Color StatusErr = Color.FromArgb(239, 68, 68);     // #EF4444

        public static readonly Font FontTitle = new Font("Segoe UI", 16f, FontStyle.Bold);
        public static readonly Font FontSection = new Font("Segoe UI", 11.5f, FontStyle.Bold);
        public static readonly Font FontBody = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        public static readonly Font FontBodyBold = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        public static readonly Font FontSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        public static readonly Font FontMetric = new Font("Segoe UI", 22f, FontStyle.Bold);
        public static readonly Font FontMono = new Font("Consolas", 9f, FontStyle.Regular);

        public static Color ColorForStatus(CheckStatus status)
        {
            switch (status)
            {
                case CheckStatus.Ok: return StatusOk;
                case CheckStatus.Warning: return StatusWarn;
                case CheckStatus.Missing: return StatusErr;
                case CheckStatus.Error: return StatusErr;
                default: return AccentCyan;
            }
        }

        public static Color ColorForTemp(double? tempC, bool isRam)
        {
            if (!tempC.HasValue) return TextMuted;
            double v = tempC.Value;
            if (isRam)
            {
                if (v >= 56) return StatusErr;
                if (v >= 46) return StatusWarn;
                return StatusOk;
            }
            if (v >= 85) return StatusErr;
            if (v >= 72) return StatusWarn;
            return StatusOk;
        }

        public static Button CreateActionButton(string text, Color backColor, int width, int height)
        {
            Button btn = new Button();
            btn.UseMnemonic = false;
            btn.Text = text;
            btn.BackColor = backColor;
            bool isBright = (backColor.R * 0.299 + backColor.G * 0.587 + backColor.B * 0.114) > 165;
            btn.ForeColor = isBright ? Color.FromArgb(10, 15, 22) : Color.White;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.Font = FontBodyBold;
            btn.Cursor = Cursors.Hand;
            btn.Size = new Size(width, height);
            return btn;
        }

        public static Panel CreateCardPanel()
        {
            Panel p = new Panel();
            p.BackColor = BgCard;
            p.Padding = new Padding(14);
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(BorderColor, 1))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }

        public static void StyleGrid(DataGridView dgv)
        {
            dgv.BackgroundColor = BgCard;
            dgv.BorderStyle = BorderStyle.FixedSingle;
            dgv.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            dgv.GridColor = BorderColor;
            dgv.EnableHeadersVisualStyles = false;
            dgv.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            dgv.ColumnHeadersHeight = 36;
            dgv.ColumnHeadersDefaultCellStyle.BackColor = BgElevated;
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = AccentIce;
            dgv.ColumnHeadersDefaultCellStyle.Font = FontBodyBold;
            dgv.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            dgv.DefaultCellStyle.BackColor = BgCard;
            dgv.DefaultCellStyle.ForeColor = TextPrimary;
            dgv.DefaultCellStyle.SelectionBackColor = Color.FromArgb(14, 65, 84);
            dgv.DefaultCellStyle.SelectionForeColor = Color.White;
            dgv.DefaultCellStyle.Font = FontBody;
            dgv.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            dgv.DefaultCellStyle.WrapMode = DataGridViewTriState.False;

            dgv.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(24, 33, 44);
            dgv.RowHeadersVisible = false;
            dgv.RowTemplate.Height = 32;
            dgv.AllowUserToAddRows = false;
            dgv.AllowUserToDeleteRows = false;
            dgv.AllowUserToResizeRows = false;
            dgv.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgv.MultiSelect = false;
            dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        }
    }
}
