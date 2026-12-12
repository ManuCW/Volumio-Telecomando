// Telecomando Volumio per Windows
// Comanda Volumio dalla rete con la sua API REST (http://INDIRIZZO/api/v1/...).
// Funzioni: brano in riproduzione con copertina, play/pausa, precedente/successivo, stop,
// volume (tocco = 2 punti, tenendo premuto accelera), muto, ricerca (anche YouTube
// tramite Monster Tube), mini telecomando sempre in primo piano, ricerca di Volumio in rete.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace VolumioTelecomando
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            ServicePointManager.DefaultConnectionLimit = 300;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    // ------------------------------------------------------------------
    // Rete
    // ------------------------------------------------------------------
    static class Api
    {
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string Get(string url, int timeoutMs = 4000)
        {
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Timeout = timeoutMs;
                rq.ReadWriteTimeout = timeoutMs;
                rq.UserAgent = "VolumioTelecomando-Windows";
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        public static string Post(string url, object body, int timeoutMs = 8000)
        {
            try
            {
                var data = Encoding.UTF8.GetBytes(Json.Serialize(body));
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Method = "POST";
                rq.ContentType = "application/json";
                rq.Timeout = timeoutMs;
                rq.ContentLength = data.Length;
                using (var s = rq.GetRequestStream()) s.Write(data, 0, data.Length);
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        public static Image GetImage(string url)
        {
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Timeout = 6000;
                using (var rs = rq.GetResponse())
                using (var ms = new MemoryStream())
                {
                    rs.GetResponseStream().CopyTo(ms);
                    ms.Position = 0;
                    return Image.FromStream(new MemoryStream(ms.ToArray()));
                }
            }
            catch { return null; }
        }

        public static Dictionary<string, object> Parse(string s)
        {
            try { return Json.Deserialize<Dictionary<string, object>>(s); } catch { return null; }
        }

        public static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }

        public static int Int(Dictionary<string, object> d, string k, int def = -1)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return def;
            try { return Convert.ToInt32(v); } catch { return def; }
        }

        public static bool IsVolumio(string host, int timeout = 900)
        {
            var r = Get("http://" + host + "/api/v1/getState", timeout);
            return r != null && r.Contains("\"status\"");
        }
    }

    static class Settings
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VolumioTelecomando");
        static readonly string File_ = Path.Combine(Dir, "indirizzo.txt");

        public static string Host
        {
            get { try { var h = File.Exists(File_) ? File.ReadAllText(File_).Trim() : ""; return h == "" ? "volumio.local" : h; } catch { return "volumio.local"; } }
            set { try { Directory.CreateDirectory(Dir); File.WriteAllText(File_, value.Trim()); } catch { } }
        }
    }

    // ------------------------------------------------------------------
    // Pulsante tondo disegnato
    // ------------------------------------------------------------------
    enum Glyph { Prev, Next, Play, Pause, Stop, Minus, Plus, Mute, Search, Radio, Back, Home, Mic }

    // Tasto tondo con il simbolo disegnato a mano (niente emoji di Windows)
    class RoundButton : Control
    {
        public Color Fill = Color.FromArgb(44, 40, 62);
        public Color FillHover = Color.FromArgb(62, 56, 88);
        Glyph glyph;
        bool hover, down;

        public RoundButton(Glyph g, int size)
        {
            glyph = g;
            Size = new Size(size, size);
            Cursor = Cursors.Hand;
            TabStop = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.StandardClick, true);
            BackColor = Color.Transparent;
        }

        public Glyph Glyph { get { return glyph; } set { if (glyph != value) { glyph = value; Invalidate(); } } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = down ? 3 : 1;
            var r = new RectangleF(pad, pad, Width - 2 * pad - 1, Height - 2 * pad - 1);
            using (var b = new SolidBrush(Color.FromArgb(hover ? 235 : 205, hover ? FillHover : Fill))) g.FillEllipse(b, r);

            float cx = Width / 2f, cy = Height / 2f, u = Width / 10f; // unita' di misura del simbolo
            using (var w = new SolidBrush(Color.White))
            using (var pen = new Pen(Color.White, Math.Max(2f, u * 0.7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (glyph)
                {
                    case Glyph.Play:
                        g.FillPolygon(w, new[] { new PointF(cx - 1.4f * u, cy - 2.2f * u), new PointF(cx - 1.4f * u, cy + 2.2f * u), new PointF(cx + 2.4f * u, cy) });
                        break;
                    case Glyph.Pause:
                        g.FillRectangle(w, cx - 1.9f * u, cy - 2f * u, 1.3f * u, 4f * u);
                        g.FillRectangle(w, cx + 0.6f * u, cy - 2f * u, 1.3f * u, 4f * u);
                        break;
                    case Glyph.Next:
                        g.FillPolygon(w, new[] { new PointF(cx - 2f * u, cy - 1.8f * u), new PointF(cx - 2f * u, cy + 1.8f * u), new PointF(cx + 0.9f * u, cy) });
                        g.FillRectangle(w, cx + 1f * u, cy - 1.8f * u, 0.9f * u, 3.6f * u);
                        break;
                    case Glyph.Prev:
                        g.FillPolygon(w, new[] { new PointF(cx + 2f * u, cy - 1.8f * u), new PointF(cx + 2f * u, cy + 1.8f * u), new PointF(cx - 0.9f * u, cy) });
                        g.FillRectangle(w, cx - 1.9f * u, cy - 1.8f * u, 0.9f * u, 3.6f * u);
                        break;
                    case Glyph.Stop:
                        g.FillRectangle(w, cx - 1.5f * u, cy - 1.5f * u, 3f * u, 3f * u);
                        break;
                    case Glyph.Minus:
                        g.DrawLine(pen, cx - 1.8f * u, cy, cx + 1.8f * u, cy);
                        break;
                    case Glyph.Plus:
                        g.DrawLine(pen, cx - 1.8f * u, cy, cx + 1.8f * u, cy);
                        g.DrawLine(pen, cx, cy - 1.8f * u, cx, cy + 1.8f * u);
                        break;
                    case Glyph.Mute:
                        g.FillPolygon(w, new[] {
                            new PointF(cx - 2.4f * u, cy - 0.8f * u), new PointF(cx - 1.4f * u, cy - 0.8f * u), new PointF(cx + 0.1f * u, cy - 2f * u),
                            new PointF(cx + 0.1f * u, cy + 2f * u), new PointF(cx - 1.4f * u, cy + 0.8f * u), new PointF(cx - 2.4f * u, cy + 0.8f * u) });
                        using (var thin = new Pen(Color.White, Math.Max(1.6f, u * 0.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.DrawLine(thin, cx + 0.9f * u, cy - 1f * u, cx + 2.6f * u, cy + 1f * u);
                            g.DrawLine(thin, cx + 0.9f * u, cy + 1f * u, cx + 2.6f * u, cy - 1f * u);
                        }
                        break;
                    case Glyph.Mic:
                        using (var mp = new GraphicsPath())
                        {
                            float mw = 1.7f * u, mh = 3.0f * u, mx = cx - mw / 2, my = cy - 2.3f * u;
                            mp.AddArc(mx, my, mw, mw, 180, 180);
                            mp.AddArc(mx, my + mh - mw, mw, mw, 0, 180);
                            mp.CloseFigure();
                            g.FillPath(w, mp);
                        }
                        g.DrawArc(pen, cx - 1.7f * u, cy - 1.6f * u, 3.4f * u, 3.0f * u, 0, 180);
                        g.DrawLine(pen, cx, cy + 1.4f * u, cx, cy + 2.4f * u);
                        g.DrawLine(pen, cx - 1.1f * u, cy + 2.4f * u, cx + 1.1f * u, cy + 2.4f * u);
                        break;
                    case Glyph.Back:
                        g.DrawLine(pen, cx + 1.8f * u, cy, cx - 1.8f * u, cy);
                        g.DrawLine(pen, cx - 1.8f * u, cy, cx - 0.3f * u, cy - 1.5f * u);
                        g.DrawLine(pen, cx - 1.8f * u, cy, cx - 0.3f * u, cy + 1.5f * u);
                        break;
                    case Glyph.Home:
                        g.DrawLines(pen, new[] { new PointF(cx - 2.2f * u, cy - 0.2f * u), new PointF(cx, cy - 2.2f * u), new PointF(cx + 2.2f * u, cy - 0.2f * u) });
                        g.DrawLines(pen, new[] { new PointF(cx - 1.5f * u, cy - 0.8f * u), new PointF(cx - 1.5f * u, cy + 2f * u), new PointF(cx + 1.5f * u, cy + 2f * u), new PointF(cx + 1.5f * u, cy - 0.8f * u) });
                        break;
                    case Glyph.Search:
                        // lente: cerchio e manico
                        g.DrawEllipse(pen, cx - 2.1f * u, cy - 2.1f * u, 3.2f * u, 3.2f * u);
                        g.DrawLine(pen, cx + 0.75f * u, cy + 0.75f * u, cx + 2.2f * u, cy + 2.2f * u);
                        break;
                    case Glyph.Radio:
                        // antenna con le onde, come l'icona di Monster Radio
                        g.FillEllipse(w, cx - 0.55f * u, cy - 1.7f * u, 1.1f * u, 1.1f * u);
                        g.FillPolygon(w, new[] { new PointF(cx, cy - 1.0f * u), new PointF(cx - 1.5f * u, cy + 2.4f * u), new PointF(cx - 0.8f * u, cy + 2.4f * u), new PointF(cx, cy + 0.5f * u), new PointF(cx + 0.8f * u, cy + 2.4f * u), new PointF(cx + 1.5f * u, cy + 2.4f * u) });
                        using (var thin = new Pen(Color.White, Math.Max(1.6f, u * 0.45f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            foreach (var rr in new[] { 1.5f, 2.5f })
                            {
                                g.DrawArc(thin, cx - rr * u, cy - 1.15f * u - rr * u, 2 * rr * u, 2 * rr * u, -40, 80);
                                g.DrawArc(thin, cx - rr * u, cy - 1.15f * u - rr * u, 2 * rr * u, 2 * rr * u, 140, 80);
                            }
                        }
                        break;
                }
            }
        }
    }

    // Le icone dei plugin Monster Tube e Monster Radio, per la barra in alto delle finestre
    static class PluginIcons
    {
        const string TUBE = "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";
        const string RADIO = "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";
        static Icon Make(string b64)
        {
            try
            {
                using (var ms = new MemoryStream(Convert.FromBase64String(b64)))
                using (var bmp = new Bitmap(ms))
                    return Icon.FromHandle(new Bitmap(bmp, 32, 32).GetHicon());
            }
            catch { return null; }
        }
        static Icon tube, radio;
        public static Icon Tube { get { return tube ?? (tube = Make(TUBE)); } }
        public static Icon Radio { get { return radio ?? (radio = Make(RADIO)); } }
    }

    // Tasto lungo arrotondato con un'iconetta tonda bianca a sinistra
    class PillButton : Control
    {
        readonly Glyph glyph;
        readonly Color fill, fillHover, fill2;
        bool hover, down;

        // fill2: secondo colore della sfumatura da sinistra a destra (Empty = tinta unita)
        public PillButton(Glyph g, string text, Color fill, Color fillHover, Color fill2 = default(Color))
        {
            glyph = g; Text = text; this.fill = fill; this.fillHover = fillHover; this.fill2 = fill2;
            Cursor = Cursors.Hand;
            TabStop = false;
            Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.StandardClick, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float pad = down ? 2f : 0.5f;
            float h = Height - 2 * pad - 1, w = Width - 2 * pad - 1;
            var c = hover ? fillHover : fill;
            using (var path = new GraphicsPath())
            {
                path.AddArc(pad, pad, h, h, 90, 180);
                path.AddArc(pad + w - h, pad, h, h, 270, 180);
                path.CloseFigure();
                if (fill2.IsEmpty)
                    using (var b = new SolidBrush(c)) g.FillPath(b, path);
                else
                    using (var b = new LinearGradientBrush(new RectangleF(pad, pad, w + 1, h + 1), c, hover ? ControlPaint.Light(fill2, 0.2f) : fill2, LinearGradientMode.Horizontal)) g.FillPath(b, path);
            }
            // iconetta: cerchio bianco con il simbolo nel colore del tasto
            float r = h * 0.36f, cx = pad + h / 2f, cy = pad + h / 2f, u = r / 3.2f;
            using (var white = new SolidBrush(Color.White)) g.FillEllipse(white, cx - r, cy - r, 2 * r, 2 * r);
            using (var br = new SolidBrush(c))
            using (var pen = new Pen(c, Math.Max(1.6f, u * 0.75f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (glyph == Glyph.Search)
                {
                    g.DrawEllipse(pen, cx - 2.0f * u, cy - 2.0f * u, 2.9f * u, 2.9f * u);
                    g.DrawLine(pen, cx + 0.5f * u, cy + 0.5f * u, cx + 1.9f * u, cy + 1.9f * u);
                }
                else
                {
                    g.FillEllipse(br, cx - 0.5f * u, cy - 1.9f * u, 1f * u, 1f * u);
                    g.FillPolygon(br, new[] { new PointF(cx, cy - 1.2f * u), new PointF(cx - 1.4f * u, cy + 2.2f * u), new PointF(cx - 0.7f * u, cy + 2.2f * u), new PointF(cx, cy + 0.4f * u), new PointF(cx + 0.7f * u, cy + 2.2f * u), new PointF(cx + 1.4f * u, cy + 2.2f * u) });
                    using (var thin = new Pen(c, Math.Max(1.2f, u * 0.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        foreach (var rr in new[] { 1.4f, 2.3f })
                        {
                            g.DrawArc(thin, cx - rr * u, cy - 1.4f * u - rr * u, 2 * rr * u, 2 * rr * u, -40, 80);
                            g.DrawArc(thin, cx - rr * u, cy - 1.4f * u - rr * u, 2 * rr * u, 2 * rr * u, 140, 80);
                        }
                }
            }
            var textRect = new RectangleF(pad + h, pad, w - h - h * 0.3f, h);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var tb = new SolidBrush(Color.White))
                g.DrawString(Text, Font, tb, textRect, sf);
        }
    }

    // Casella di testo arrotondata con la lente dentro (la TextBox vera sta sopra, senza bordo)
    class RoundBox : Control
    {
        public readonly TextBox Box = new TextBox();
        public RoundBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Color.FromArgb(52, 47, 74);
            Box.ForeColor = Color.White;
            Box.Font = new Font("Segoe UI", 11f);
            Controls.Add(Box);
            Cursor = Cursors.IBeam;
            Click += (s, e) => Box.Focus();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Height;
            Box.SetBounds(h + 2, (h - Box.PreferredHeight) / 2, Math.Max(20, Width - h - h / 2 - 2), Box.PreferredHeight);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Height - 1, w = Width - 1;
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, h, h, 90, 180);
                path.AddArc(w - h, 0, h, h, 270, 180);
                path.CloseFigure();
                using (var b = new SolidBrush(Box.BackColor)) g.FillPath(b, path);
            }
            float cx = h / 2f + 4, cy = h / 2f, u = h / 12f;
            using (var pen = new Pen(Color.FromArgb(170, 160, 200), Math.Max(1.6f, u * 0.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawEllipse(pen, cx - 2.4f * u, cy - 2.4f * u, 3.6f * u, 3.6f * u);
                g.DrawLine(pen, cx + 0.8f * u, cy + 0.8f * u, cx + 2.4f * u, cy + 2.4f * u);
            }
        }
    }

    // ------------------------------------------------------------------
    // Cursore del volume, trasparente sopra lo sfondo
    // ------------------------------------------------------------------
    class VolumeSlider : Control
    {
        int value;
        bool drag;
        public event Action<int> UserChanged;

        public VolumeSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        public int Value { get { return value; } set { this.value = Math.Max(0, Math.Min(100, value)); Invalidate(); } }

        int FromX(int x) { int pad = Height / 2; return (int)Math.Round((x - pad) * 100.0 / Math.Max(1, Width - 2 * pad)); }

        protected override void OnMouseDown(MouseEventArgs e) { drag = true; Pick(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) Pick(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { Value = value + (e.Delta > 0 ? 2 : -2); UserChanged?.Invoke(value); base.OnMouseWheel(e); }

        void Pick(int x) { int v = Math.Max(0, Math.Min(100, FromX(x))); if (v != value) { Value = v; UserChanged?.Invoke(v); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = Height / 2, cy = Height / 2, w = Width - 2 * pad;
            float x = pad + w * value / 100f;
            using (var track = new Pen(Color.FromArgb(120, 255, 255, 255), 6) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(track, pad, cy, pad + w, cy);
            using (var fill = new Pen(MainForm.ACCENT, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(fill, pad, cy, x, cy);
            int k = Height / 2 - 3;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x - k, cy - k, 2 * k, 2 * k);
        }
    }

    // ------------------------------------------------------------------
    // Sfondo: copertina molto sfocata e scurita (come su Android)
    // ------------------------------------------------------------------
    static class Backdrop
    {
        public static Bitmap Default(Size size)
        {
            var bmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height));
            using (var g = Graphics.FromImage(bmp))
            using (var br = new LinearGradientBrush(new Rectangle(Point.Empty, bmp.Size), Color.FromArgb(58, 34, 96), Color.FromArgb(16, 40, 70), 60f))
                g.FillRectangle(br, 0, 0, bmp.Width, bmp.Height);
            return bmp;
        }

        public static Bitmap Blur(Image src, Size size)
        {
            if (src == null) return Default(size);
            // Rimpicciolisce tantissimo e poi riallarga: una sfocatura forte e morbida
            var tiny = new Bitmap(18, 18);
            using (var g = Graphics.FromImage(tiny))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, 18, 18));
            }
            var mid = new Bitmap(72, 72);
            using (var g = Graphics.FromImage(mid))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(tiny, new Rectangle(-6, -6, 84, 84));
            }
            var bmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height));
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                // riempie tutta la finestra tagliando i bordi (come "zoom" su Android)
                int side = Math.Max(bmp.Width, bmp.Height) + 80;
                g.DrawImage(mid, new Rectangle((bmp.Width - side) / 2, (bmp.Height - side) / 2, side, side));
                using (var dark = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(dark, 0, 0, bmp.Width, bmp.Height);
                using (var fade = new LinearGradientBrush(new Rectangle(0, 0, bmp.Width, bmp.Height), Color.FromArgb(10, 0, 0, 0), Color.FromArgb(150, 0, 0, 0), 90f))
                    g.FillRectangle(fade, 0, 0, bmp.Width, bmp.Height);
            }
            tiny.Dispose(); mid.Dispose();
            return bmp;
        }
    }

    // ------------------------------------------------------------------
    // Finestra principale
    // ------------------------------------------------------------------
    class MainForm : Form
    {
        public static readonly Color BG = Color.FromArgb(18, 16, 28);
        public static readonly Color CARD = Color.FromArgb(30, 27, 46);
        public static readonly Color ACCENT = Color.FromArgb(48, 200, 120);
        public static readonly Color DIM = Color.FromArgb(215, 215, 225);

        readonly PictureBox cover = new PictureBox();
        readonly Label title = new Label(), artist = new Label(), quality = new Label(), status = new Label(), volLabel = new Label();
        readonly VolumeSlider volBar = new VolumeSlider();
        RoundButton playBtn, muteBtn;
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 2500 };
        internal readonly VolumeController vol;
        MiniForm mini;
        string lastArt = "";
        bool searching;
        public string LastStatus = "";
        public bool Muted;

        public string Host => Settings.Host;

        public MainForm()
        {
            Text = "Telecomando Volumio";
            try { Icon = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("telecomando.ico")); } catch { }
            BackColor = BG;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 736);
            KeyPreview = true;
            DoubleBuffered = true;
            BackgroundImageLayout = ImageLayout.None;
            BackgroundImage = Backdrop.Default(ClientSize);
            vol = new VolumeController(this);

            // Menu in alto
            var menu = new MenuStrip { BackColor = CARD, ForeColor = Color.White, Renderer = new DarkRenderer() };
            var mVolumio = new ToolStripMenuItem("Volumio");
            mVolumio.DropDownItems.Add("Cerca Volumio in rete", null, (s, e) => Discover(true));
            mVolumio.DropDownItems.Add("Imposta indirizzo...", null, (s, e) => AskHost());
            mVolumio.DropDownItems.Add("Apri Volumio nel browser", null, (s, e) => { try { System.Diagnostics.Process.Start("http://" + Host); } catch { } });
            var mView = new ToolStripMenuItem("Finestra");
            mView.DropDownItems.Add("Mini telecomando (sempre in primo piano)", null, (s, e) => ShowMini());
            var mInfo = new ToolStripMenuItem("Info", null, (s, e) => ShowInfo());
            menu.Items.AddRange(new ToolStripItem[] { mVolumio, mView, mInfo });
            Controls.Add(menu);
            MainMenuStrip = menu;

            int y = 40;
            cover.SetBounds(110, y, 200, 200);
            cover.SizeMode = PictureBoxSizeMode.Zoom;
            cover.BackColor = Color.Transparent;
            Controls.Add(cover);
            y += 212;

            Lbl(title, y, 15f, FontStyle.Bold, Color.White, 52); title.Text = "Telecomando"; y += 54;
            Lbl(artist, y, 10.5f, FontStyle.Regular, DIM, 24); y += 26;
            Lbl(quality, y, 9f, FontStyle.Bold, ACCENT, 20); y += 30;

            // Tasti principali
            var prev = new RoundButton(Glyph.Prev, 64);
            playBtn = new RoundButton(Glyph.Play, 84) { Fill = Color.FromArgb(100, 180, 255), FillHover = Color.FromArgb(130, 200, 255) };
            var next = new RoundButton(Glyph.Next, 64);
            prev.Location = new Point(90, y + 10); playBtn.Location = new Point(168, y); next.Location = new Point(266, y + 10);
            prev.Click += (s, e) => Send("prev");
            playBtn.Click += (s, e) => Send("toggle");
            next.Click += (s, e) => Send("next");
            Controls.AddRange(new Control[] { prev, playBtn, next });
            y += 96;

            var vDown = new RoundButton(Glyph.Minus, 52);
            var stop = new RoundButton(Glyph.Stop, 52);
            muteBtn = new RoundButton(Glyph.Mute, 52);
            var vUp = new RoundButton(Glyph.Plus, 52);
            vDown.Location = new Point(70, y); stop.Location = new Point(150, y); muteBtn.Location = new Point(220, y); vUp.Location = new Point(300, y);
            vol.Attach(vDown, -1);
            vol.Attach(vUp, +1);
            stop.Click += (s, e) => Send("stop");
            muteBtn.Click += (s, e) => Send(Muted ? "volume&volume=unmute" : "volume&volume=mute");
            Controls.AddRange(new Control[] { vDown, stop, muteBtn, vUp });
            y += 62;

            // Barra del volume
            volBar.SetBounds(40, y + 6, 280, 28);
            volBar.UserChanged += v => vol.SetAbsolute(v);
            Controls.Add(volBar);
            volLabel.SetBounds(325, y + 6, 70, 24);
            volLabel.ForeColor = Color.White;
            volLabel.BackColor = Color.Transparent;
            volLabel.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            Controls.Add(volLabel);
            y += 46;

            // Due tasti lunghi, uno sopra l'altro, con l'iconetta tonda a sinistra
            var search = new PillButton(Glyph.Search, "Monster Tube (YouTube, Internet Archive)", Color.FromArgb(30, 160, 90), Color.FromArgb(50, 185, 110), Color.FromArgb(90, 210, 130));
            search.SetBounds(40, y, 340, 38);
            search.Click += (s, e) => new SearchForm(this).Show(this);
            Controls.Add(search);
            y += 46;
            var radio = new PillButton(Glyph.Radio, "Monster Radio (Sintonizza radio FLAC)", Color.FromArgb(205, 90, 20), Color.FromArgb(225, 110, 35), Color.FromArgb(255, 150, 40));
            radio.SetBounds(40, y, 340, 38);
            radio.Click += (s, e) => new RadioForm(this).Show(this);
            Controls.Add(radio);
            y += 46;

            Lbl(status, y, 9f, FontStyle.Regular, DIM, 20);

            poll.Tick += (s, e) => Refresh_();
            Shown += (s, e) => Start();
            FormClosing += (s, e) => poll.Stop();
        }

        void Lbl(Label l, int y, float size, FontStyle st, Color c, int h)
        {
            l.SetBounds(16, y, 388, h);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Font = new Font("Segoe UI", size, st);
            l.ForeColor = c;
            l.BackColor = Color.Transparent;
            l.AutoEllipsis = true;
            Controls.Add(l);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (ActiveControl is TextBox) return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Space: case Keys.MediaPlayPause: Send("toggle"); return true;
                case Keys.Left: case Keys.MediaPreviousTrack: Send("prev"); return true;
                case Keys.Right: case Keys.MediaNextTrack: Send("next"); return true;
                case Keys.Up: case Keys.VolumeUp: vol.Step(+2); return true;
                case Keys.Down: case Keys.VolumeDown: vol.Step(-2); return true;
                case Keys.M: Send(Muted ? "volume&volume=unmute" : "volume&volume=mute"); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // --- Avvio: prima volumio.local (o l'indirizzo salvato), poi ricerca in rete
        void Start()
        {
            status.Text = "Mi collego a " + Host + "...";
            Task.Run(() => Api.IsVolumio(Host, 2500)).ContinueWith(t =>
            {
                if (t.Result) { status.Text = "Collegato a " + Host; Refresh_(); poll.Start(); }
                else Discover(false);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        public void Discover(bool manual)
        {
            if (searching) return;
            searching = true;
            status.Text = "Cerco Volumio sulla rete...";
            Task.Run(() =>
            {
                if (Api.IsVolumio("volumio.local", 2500)) return "volumio.local";
                foreach (var prefix in LocalPrefixes())
                {
                    string found = null;
                    var tasks = Enumerable.Range(1, 254).Select(i => Task.Run(() =>
                    {
                        var ip = prefix + i;
                        if (found == null && Api.IsVolumio(ip, 900)) found = ip;
                    })).ToArray();
                    Task.WaitAll(tasks, 8000);
                    if (found != null) return found;
                }
                return null;
            }).ContinueWith(t =>
            {
                searching = false;
                if (t.Result == null)
                {
                    status.Text = "Volumio non trovato: menu Volumio › Imposta indirizzo";
                    if (manual) MessageBox.Show(this, "Non ho trovato Volumio in rete.\nControlla che sia acceso e sulla stessa rete del PC, oppure scrivi il suo indirizzo IP.", "Telecomando Volumio");
                }
                else
                {
                    Settings.Host = t.Result;
                    status.Text = "Collegato a " + t.Result;
                    lastArt = "";
                    Refresh_();
                    poll.Start();
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        static IEnumerable<string> LocalPrefixes()
        {
            var list = new List<string>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var p = ni.GetIPProperties();
                bool hasGw = p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                foreach (var ua in p.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var s = ua.Address.ToString();
                    if (s.StartsWith("169.254.")) continue;
                    var pre = s.Substring(0, s.LastIndexOf('.') + 1);
                    if (hasGw) list.Insert(0, pre); else list.Add(pre);
                }
            }
            return list.Distinct();
        }

        void AskHost()
        {
            var h = Prompt("Indirizzo di Volumio (es. volumio.local o 192.168.1.50):", Host);
            if (string.IsNullOrWhiteSpace(h)) return;
            Settings.Host = h.Trim();
            lastArt = "";
            Start();
        }

        string Prompt(string text, string value)
        {
            using (var f = new Form { Text = "Telecomando Volumio", ClientSize = new Size(380, 120), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
            {
                var l = new Label { Text = text, Left = 12, Top = 12, Width = 356 };
                var t = new TextBox { Text = value, Left = 12, Top = 40, Width = 356 };
                var ok = new Button { Text = "OK", Left = 212, Top = 78, Width = 75, DialogResult = DialogResult.OK };
                var no = new Button { Text = "Annulla", Left = 293, Top = 78, Width = 75, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { l, t, ok, no });
                f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        void ShowInfo()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            MessageBox.Show(this,
                "Telecomando Volumio per Windows\nVersione " + v.Major + "." + v.Minor +
                "\n\nAutore: ManuCW (GitHub)\nhttps://github.com/ManuCW/Volumio-Telecomando" +
                "\n\nTasti: Spazio = play/pausa, ← → = brano, ↑ ↓ = volume, M = muto.\nFunzionano anche i tasti multimediali della tastiera.",
                "Info");
        }

        void ShowMini()
        {
            if (mini == null || mini.IsDisposed) mini = new MiniForm(this);
            mini.Show();
            mini.Activate();
        }

        // --- Comandi
        public void Send(string cmd)
        {
            var host = Host;
            Task.Run(() => Api.Get("http://" + host + "/api/v1/commands/?cmd=" + cmd, 4000)).ContinueWith(t =>
            {
                if (t.Result == null) status.Text = "Volumio non risponde";
                else { BeginInvoke(new Action(() => Task.Delay(400).ContinueWith(_ => BeginInvoke(new Action(Refresh_))))); }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        public void Refresh_()
        {
            var host = Host;
            Task.Run(() => Api.Get("http://" + host + "/api/v1/getState", 3000)).ContinueWith(t =>
            {
                var j = Api.Parse(t.Result);
                if (j == null) { status.Text = "Volumio non risponde (" + host + ")"; return; }
                var st = Api.Str(j, "status");
                LastStatus = st;
                var tt = Api.Str(j, "title");
                title.Text = tt == "" ? "Nessun brano" : tt;
                artist.Text = string.Join(" · ", new[] { Api.Str(j, "artist"), Api.Str(j, "album") }.Where(x => x != ""));
                quality.Text = string.Join("   ", new[] { Api.Str(j, "trackType").ToUpper(), Api.Str(j, "samplerate"), Api.Str(j, "bitdepth") }.Where(x => x != ""));
                status.Text = (st == "play" ? "In riproduzione" : st == "pause" ? "In pausa" : "Fermo") + " · " + host;
                playBtn.Glyph = st == "play" ? Glyph.Pause : Glyph.Play;
                Muted = j.ContainsKey("mute") && j["mute"] is bool && (bool)j["mute"];
                muteBtn.Fill = Muted ? Color.FromArgb(200, 70, 70) : Color.FromArgb(44, 40, 62);
                muteBtn.Invalidate();
                int v = Api.Int(j, "volume");
                if (!vol.Busy && v >= 0) ShowVolume(v, true);
                LoadArt(host, Api.Str(j, "albumart"));
                if (mini != null && !mini.IsDisposed) mini.Update_(title.Text, st, vol.Busy ? vol.Target : v, Muted);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        public void ShowVolume(int v, bool fromVolumio)
        {
            if (fromVolumio) vol.Known = v;
            volBar.Value = v;
            volLabel.Text = v + "%";
            if (mini != null && !mini.IsDisposed) mini.ShowVolume(v);
        }

        void SetBackdrop(Bitmap bmp)
        {
            var old = BackgroundImage;
            BackgroundImage = bmp ?? Backdrop.Default(ClientSize);
            old?.Dispose();
            if (mini != null && !mini.IsDisposed) mini.SetBackdrop(cover.Image);
            Invalidate(true);
        }

        public Image CurrentCover => cover.Image;

        void LoadArt(string host, string art)
        {
            if (art == lastArt) return;
            lastArt = art;
            if (art == "") { cover.Image = null; SetBackdrop(null); return; }
            var url = art.StartsWith("http") ? art : "http://" + host + (art.StartsWith("/") ? "" : "/") + art;
            var size = ClientSize;
            Task.Run(() => { var img = Api.GetImage(url); return Tuple.Create(img, Backdrop.Blur(img, size)); }).ContinueWith(t =>
            {
                cover.Image = t.Result.Item1;
                SetBackdrop(t.Result.Item2);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    // ------------------------------------------------------------------
    // Volume: tocco = 2 punti; tenendo premuto parte dopo 0,35 s, accelera dopo 2 s e 4 s.
    // Manda a Volumio solo l'ultimo valore voluto (niente code di comandi).
    // ------------------------------------------------------------------
    class VolumeController
    {
        readonly MainForm form;
        readonly System.Windows.Forms.Timer repeat = new System.Windows.Forms.Timer();
        int dir;
        DateTime heldSince, touchedAt = DateTime.MinValue;
        public int Known = -1, Target = -1;
        int sending;

        public VolumeController(MainForm f)
        {
            form = f;
            repeat.Tick += (s, e) =>
            {
                double held = (DateTime.Now - heldSince).TotalMilliseconds;
                int step = held < 2000 ? 1 : held < 4000 ? 2 : 3;
                repeat.Interval = held < 2000 ? 120 : 85;
                Step(dir * step);
            };
        }

        public bool Busy => (DateTime.Now - touchedAt).TotalMilliseconds < 1500;

        public void Attach(Control b, int d)
        {
            b.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                dir = d;
                Step(d * 2);
                heldSince = DateTime.Now;
                repeat.Interval = 350;
                repeat.Start();
            };
            b.MouseUp += (s, e) => repeat.Stop();
            b.MouseLeave += (s, e) => repeat.Stop();
        }

        public void Step(int delta)
        {
            int baseV = Busy && Target >= 0 ? Target : Known;
            if (baseV < 0) { form.Send(delta > 0 ? "volume&volume=plus" : "volume&volume=minus"); return; }
            SetAbsolute(baseV + delta);
        }

        public void SetAbsolute(int v)
        {
            v = Math.Max(0, Math.Min(100, v));
            touchedAt = DateTime.Now;
            Target = v;
            form.ShowVolume(v, false);
            Flush();
        }

        void Flush()
        {
            if (Interlocked.Exchange(ref sending, 1) == 1) return;
            var host = form.Host;
            Task.Run(() =>
            {
                try
                {
                    int sent = -1;
                    while (Target != sent)
                    {
                        int v = Target;
                        if (Api.Get("http://" + host + "/api/v1/commands/?cmd=volume&volume=" + v, 3000) == null) break;
                        sent = v;
                        Known = v;
                    }
                }
                finally { Interlocked.Exchange(ref sending, 0); }
            });
        }
    }

    // ------------------------------------------------------------------
    // Mini telecomando sempre in primo piano
    // ------------------------------------------------------------------
    class MiniForm : Form
    {
        readonly MainForm main;
        readonly Label song = new Label(), volLabel = new Label();
        readonly VolumeSlider bar = new VolumeSlider();
        readonly RoundButton play, mute;

        public MiniForm(MainForm m)
        {
            main = m;
            Text = "Volumio";
            Icon = m.Icon;
            TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            BackColor = MainForm.BG;
            ForeColor = Color.White;
            ClientSize = new Size(300, 150);
            DoubleBuffered = true;
            BackgroundImageLayout = ImageLayout.None;
            StartPosition = FormStartPosition.Manual;
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);

            song.SetBounds(10, 6, 280, 22);
            song.AutoEllipsis = true;
            song.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            song.BackColor = Color.Transparent;
            Controls.Add(song);

            var prev = new RoundButton(Glyph.Prev, 40);
            play = new RoundButton(Glyph.Play, 46) { Fill = Color.FromArgb(100, 180, 255), FillHover = Color.FromArgb(130, 200, 255) };
            var next = new RoundButton(Glyph.Next, 40);
            var down = new RoundButton(Glyph.Minus, 40);
            var up = new RoundButton(Glyph.Plus, 40);
            mute = new RoundButton(Glyph.Mute, 40);
            prev.Location = new Point(10, 34); play.Location = new Point(54, 31); next.Location = new Point(104, 34);
            down.Location = new Point(158, 34); mute.Location = new Point(202, 34); up.Location = new Point(246, 34);
            prev.Click += (s, e) => main.Send("prev");
            play.Click += (s, e) => main.Send("toggle");
            next.Click += (s, e) => main.Send("next");
            mute.Click += (s, e) => main.Send(main.Muted ? "volume&volume=unmute" : "volume&volume=mute");
            var vc = main.vol;
            vc.Attach(down, -1);
            vc.Attach(up, +1);
            Controls.AddRange(new Control[] { prev, play, next, down, mute, up });

            bar.SetBounds(10, 94, 224, 26);
            bar.UserChanged += v => vc.SetAbsolute(v);
            Controls.Add(bar);
            volLabel.SetBounds(240, 94, 56, 22);
            volLabel.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            volLabel.BackColor = Color.Transparent;
            Controls.Add(volLabel);

            SetBackdrop(main.CurrentCover);
            main.Refresh_();
        }

        public void SetBackdrop(Image coverImg)
        {
            var old = BackgroundImage;
            BackgroundImage = Backdrop.Blur(coverImg, ClientSize);
            old?.Dispose();
            Invalidate(true);
        }

        public void ShowVolume(int v)
        {
            bar.Value = v;
            volLabel.Text = v + "%";
        }

        public void Update_(string title, string status, int v, bool muted)
        {
            song.Text = title;
            play.Glyph = status == "play" ? Glyph.Pause : Glyph.Play;
            mute.Fill = muted ? Color.FromArgb(200, 70, 70) : Color.FromArgb(44, 40, 62);
            mute.Invalidate();
            if (v >= 0) ShowVolume(v);
        }
    }

    // ------------------------------------------------------------------
    // Ricerca: usa la ricerca di Volumio (trova anche YouTube con Monster Tube)
    // ------------------------------------------------------------------
    class SearchForm : Form
    {
        readonly MainForm main;
        readonly RoundBox boxWrap = new RoundBox();
        TextBox box => boxWrap.Box;
        readonly ListView list = new ListView();
        readonly Label info = new Label();
        readonly ComboBox source = new ComboBox();
        readonly ComboBox iaQuality = new ComboBox();
        readonly CheckBox useBuffer = new CheckBox();
        readonly BufferBar bufBar = new BufferBar();
        int playGen;
        readonly Stack<string> history = new Stack<string>();
        List<Dictionary<string, object>> lastLists = new List<Dictionary<string, object>>();

        public SearchForm(MainForm m)
        {
            main = m;
            Text = "Monster Tube";
            Icon = PluginIcons.Tube ?? m.Icon;
            BackColor = MainForm.BG;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            ClientSize = new Size(620, 560);
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(480, 400);

            // barra in alto: indietro tondo, casella arrotondata con la lente, "Cerca" arrotondato
            var back = new RoundButton(Glyph.Back, 36) { Fill = Color.FromArgb(52, 47, 74), FillHover = Color.FromArgb(74, 66, 104) };
            back.Location = new Point(10, 9);
            back.Click += (s, e) => GoBack();
            boxWrap.SetBounds(52, 10, 402, 34);
            boxWrap.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var mic = new RoundButton(Glyph.Mic, 36) { Fill = Color.FromArgb(52, 47, 74), FillHover = Color.FromArgb(74, 66, 104) };
            mic.Location = new Point(461, 9);
            mic.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            mic.Click += (s, e) => VoiceTyping.Start(box, mic, info, DoSearch);
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoSearch(); } };
            var go = new PillButton(Glyph.Search, "Cerca", Color.FromArgb(30, 160, 90), Color.FromArgb(50, 185, 110), Color.FromArgb(90, 210, 130));
            go.SetBounds(504, 10, 104, 34);
            go.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            go.Click += (s, e) => DoSearch();

            source.DropDownStyle = ComboBoxStyle.DropDownList;
            source.Items.AddRange(new object[] { "YouTube e Internet Archive", "Solo YouTube", "Solo Internet Archive (prima i FLAC)" });
            source.SelectedIndex = 0;
            source.SetBounds(12, 48, 300, 24);
            source.SelectedIndexChanged += (s, e) => Fill(lastLists);

            iaQuality.DropDownStyle = ComboBoxStyle.DropDownList;
            iaQuality.Items.AddRange(new object[] { "Internet Archive: FLAC (massima qualità)", "Internet Archive: MP3 (più fluido)" });
            iaQuality.SelectedIndex = IaPrefs.PreferMp3 ? 1 : 0;
            iaQuality.SetBounds(320, 48, 288, 24);
            iaQuality.SelectedIndexChanged += (s, e) =>
            {
                IaPrefs.PreferMp3 = iaQuality.SelectedIndex == 1;
                if (history.Count > 0 && history.Peek().StartsWith("iaalb:")) { var w = history.Pop(); Load_(w); }
            };

            useBuffer.Text = "Buffer sul PC per Internet Archive (musica fluida; tieni aperto il programma)";
            useBuffer.ForeColor = Color.White;
            useBuffer.Checked = IaPrefs.UseBuffer;
            useBuffer.SetBounds(12, 76, 596, 22);
            useBuffer.CheckedChanged += (s, e) => IaPrefs.UseBuffer = useBuffer.Checked;

            info.SetBounds(12, 100, 596, 22);
            bufBar.SetBounds(12, 124, 596, 18);
            bufBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            info.ForeColor = MainForm.DIM;
            info.Text = "Scrivi un artista o un brano e premi Invio. Doppio clic = suona subito, tasto destro = metti in coda.";

            list.SetBounds(12, 146, 596, 402);
            list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.BackColor = MainForm.CARD;
            list.ForeColor = Color.White;
            list.BorderStyle = BorderStyle.None;
            list.Columns.Add("Titolo", 330);
            list.Columns.Add("Artista", 170);
            list.Columns.Add("Fonte", 90);
            list.ShowGroups = true;
            list.DoubleClick += (s, e) => Activate_(false);
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) Activate_(false); if (e.KeyCode == Keys.Back) GoBack(); };
            var ctx = new ContextMenuStrip();
            ctx.Items.Add("Suona subito", null, (s, e) => Activate_(false));
            ctx.Items.Add("Metti in coda", null, (s, e) => Activate_(true));
            ctx.Items.Add("Suona tutto l'album (Internet Archive)", null, (s, e) =>
            {
                if (list.SelectedItems.Count == 0) return;
                var it = list.SelectedItems[0].Tag as Dictionary<string, object>;
                if (it != null && it.ContainsKey("ia_album")) PlayIaAlbum(Api.Str(it, "ia_album"), true);
                else if (history.Count > 0 && history.Peek().StartsWith("iaalb:")) PlayIaAlbum(history.Peek().Substring(6), true);
            });
            list.ContextMenuStrip = ctx;

            Controls.AddRange(new Control[] { boxWrap, mic, go, back, source, iaQuality, useBuffer, info, bufBar, list });
            Shown += (s, e) => box.Focus();
        }

        List<Dictionary<string, object>> iaAlbums = new List<Dictionary<string, object>>();
        bool iaPending, iaFailed;

        void DoSearch()
        {
            var q = box.Text.Trim();
            if (q == "") return;
            history.Clear();
            Load_("search:" + q);
        }

        void GoBack()
        {
            if (history.Count > 1) { history.Pop(); var prev = history.Pop(); Load_(prev); }
        }

        // where: "search:testo", "browse:uri" oppure "iaalb:identificativo" (tracce di un album di Internet Archive)
        void Load_(string where)
        {
            history.Push(where);
            info.Text = "Cerco...";
            list.Items.Clear();
            var host = main.Host;
            if (where.StartsWith("iaalb:"))
            {
                var id = where.Substring(6);
                Task.Run(() => Archive.Tracks(id, IaPrefs.PreferMp3)).ContinueWith(t =>
                {
                    var lst = new Dictionary<string, object> { { "title", "Internet Archive · tracce dell'album (" + (IaPrefs.PreferMp3 ? "MP3" : "formato migliore, prima FLAC") + ")" }, { "items", new ArrayList(t.Result) }, { "direct", true } };
                    lastLists = new List<Dictionary<string, object>> { lst };
                    iaAlbums = new List<Dictionary<string, object>>();
                    Fill(lastLists);
                    if (t.Result.Count == 0) info.Text = "Questo album non ha file audio scaricabili.";
                }, TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }
            if (where.StartsWith("search:"))
            {
                // Internet Archive direttamente dal sito, in parallelo alla ricerca di Volumio
                var q0 = where.Substring(7);
                iaPending = true; iaFailed = false;
                Task.Run(() => Archive.Search(q0)).ContinueWith(t =>
                {
                    iaPending = false;
                    iaAlbums = t.Result;
                    iaFailed = t.Result.Count == 0;
                    if (history.Count > 0 && history.Peek() == where) Fill(lastLists);
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
            else iaAlbums = new List<Dictionary<string, object>>();
            Task.Run(() =>
            {
                string url = where.StartsWith("search:")
                    ? "http://" + host + "/api/v1/search?query=" + Uri.EscapeDataString(where.Substring(7))
                    : "http://" + host + "/api/v1/browse?uri=" + Uri.EscapeDataString(where.Substring(7));
                return Api.Get(url, 25000);
            }).ContinueWith(t =>
            {
                var j = Api.Parse(t.Result);
                if (j == null) { info.Text = "Volumio non risponde o non ha trovato niente."; return; }
                var lists = new List<Dictionary<string, object>>();
                object nav;
                if (j.TryGetValue("navigation", out nav) && nav is Dictionary<string, object> n && n.ContainsKey("lists") && n["lists"] is ArrayList al)
                    foreach (var o in al) if (o is Dictionary<string, object> d) lists.Add(d);
                lastLists = lists;
                Fill(lists);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Suona tutto un album di Internet Archive: la prima traccia subito, le altre in coda
        void PlayIaAlbum(string id, bool replace)
        {
            int gen = ++playGen;
            bufBar.Hide_();
            var host = main.Host;
            info.Text = "Preparo l'album...";
            Task.Run(() =>
            {
                var tracks = Archive.Tracks(id, IaPrefs.PreferMp3);
                if (tracks.Count == 0) return "Questo album non ha file audio scaricabili.";
                var firstItem = Archive.VolumioItem(tracks[0], host);
                var fu = Api.Str(firstItem, "uri");
                if (fu.Contains(":" + BufferServer.Port + "/b/"))
                {
                    var ok = BufferServer.Prefill(fu, (p, kbs) => BeginInvoke(new Action(() => { if (gen != playGen) return; info.Text = "Scarico la prima traccia sul PC... (velocità da Internet Archive: " + kbs + " KB/s)"; bufBar.Show_(p, kbs); })), () => gen != playGen);
                    if (!ok || gen != playGen) return "ANNULLATO";
                }
                if (replace && Api.Post("http://" + host + "/api/v1/replaceAndPlay", new Dictionary<string, object> { { "item", firstItem } }) == null)
                    return "Volumio non ha accettato il comando.";
                var rest = new List<string> { fu };
                foreach (var t in tracks.Skip(replace ? 1 : 0))
                {
                    var vi = Archive.VolumioItem(t, host);
                    rest.Add(Api.Str(vi, "uri"));
                    Api.Post("http://" + host + "/api/v1/addToQueue", vi);
                }
                BufferServer.WarmUp(rest);
                return tracks.Count + " tracce mandate a Volumio.";
            }).ContinueWith(t => { if (t.Result == "ANNULLATO") return; bufBar.Hide_(); info.Text = t.Result; main.Refresh_(); }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        bool IsIaList(Dictionary<string, object> l)
        {
            var gt = Api.Str(l, "title");
            return gt.IndexOf("Internet Archive", StringComparison.OrdinalIgnoreCase) >= 0 || gt.IndexOf("FLAC", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void Fill(List<Dictionary<string, object>> lists)
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Groups.Clear();
            int count = 0;
            var all = new List<Dictionary<string, object>>();
            bool direct = iaAlbums != null && iaAlbums.Count > 0;
            if (direct && source.SelectedIndex != 1)
                all.Add(new Dictionary<string, object> { { "title", "Internet Archive · album (prima i FLAC)" }, { "items", new ArrayList(iaAlbums) }, { "direct", true } });
            // Dai risultati di Volumio teniamo solo YouTube (Monster Tube): niente Monster State,
            // Monster Wave, libreria locale o altri plugin. Internet Archive lo cerca il programma da solo.
            // Il filtro delle fonti vale solo per i risultati della ricerca:
            // dentro un album (di YouTube o altro) si mostra tutto il contenuto.
            bool isSearch = history.Count > 0 && history.Peek().StartsWith("search:");
            foreach (var l in lists)
            {
                if (l.ContainsKey("direct") || !isSearch) { all.Add(l); continue; }
                var lt = Api.Str(l, "title");
                bool fromTube = lt.StartsWith("Monster Tube", StringComparison.OrdinalIgnoreCase);
                if (fromTube && (!IsIaList(l) || !direct)) all.Add(l);
            }
            foreach (var l in all)
            {
                var gt = Api.Str(l, "title");
                bool isIa = gt.IndexOf("Internet Archive", StringComparison.OrdinalIgnoreCase) >= 0 || gt.IndexOf("FLAC", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isYt = !isIa && (gt.IndexOf("Monster Tube", StringComparison.OrdinalIgnoreCase) >= 0 || gt.IndexOf("YouTube", StringComparison.OrdinalIgnoreCase) >= 0);
                // il filtro delle fonti vale solo per i risultati della ricerca, non dentro un album
                if (isSearch && source.SelectedIndex == 1 && !isYt) continue;
                if (isSearch && source.SelectedIndex == 2 && !isIa) continue;
                var g = new ListViewGroup(gt == "" ? "Risultati" : gt);
                list.Groups.Add(g);
                if (!(l.ContainsKey("items") && l["items"] is ArrayList items0)) continue;
                var items = isIa
                    ? items0.Cast<object>().OrderBy(o => (o is Dictionary<string, object> d0 && (Api.Str(d0, "title") + Api.Str(d0, "trackType") + Api.Str(d0, "uri")).IndexOf("flac", StringComparison.OrdinalIgnoreCase) >= 0) ? 0 : 1).ToList()
                    : items0.Cast<object>().ToList();
                foreach (var o in items)
                {
                    if (!(o is Dictionary<string, object> it)) continue;
                    var type = Api.Str(it, "type");
                    var name = Api.Str(it, "title");
                    if (type == "folder" || type.Contains("folder") || type == "playlist" || it.ContainsKey("ia_album")) name = "[album]  " + name;
                    var row = new ListViewItem(new[] { name, Api.Str(it, "artist"), Api.Str(it, "service") }, g) { Tag = it };
                    list.Items.Add(row);
                    count++;
                }
            }
            list.EndUpdate();
            var iaNote = iaPending ? " · Internet Archive: sto ancora cercando..." : (iaFailed && history.Count > 0 && history.Peek().StartsWith("search:") ? " · Internet Archive non ha risposto o non ha trovato niente" : "");
            if (IaPrefs.PreferMp3) iaNote += " · tracce IA in MP3 (cambia sopra per FLAC)";
            info.Text = (count == 0 ? (iaPending ? "Cerco anche su Internet Archive..." : source.SelectedIndex == 2 ? "Nessun risultato da Internet Archive." : "Nessun risultato.") : count + " risultati · doppio clic = suona, tasto destro = in coda o tutto l'album, [album] = doppio clic per aprire") + iaNote;
        }

        void Activate_(bool queue)
        {
            int gen = ++playGen;          // annulla eventuali download in corso
            bufBar.Hide_();
            if (list.SelectedItems.Count == 0) return;
            var it = list.SelectedItems[0].Tag as Dictionary<string, object>;
            if (it == null) return;
            var host0 = main.Host;
            if (it.ContainsKey("ia_album"))
            {
                if (!queue) { Load_("iaalb:" + Api.Str(it, "ia_album")); return; }
                PlayIaAlbum(Api.Str(it, "ia_album"), true);
                return;
            }
            if (it.ContainsKey("ia_track"))
            {
                info.Text = queue ? "Metto in coda..." : "Faccio partire su Volumio...";
                Task.Run(() =>
                {
                    var vi = Archive.VolumioItem(it, host0);
                    var u = Api.Str(vi, "uri");
                    if (!queue && u.Contains(":" + BufferServer.Port + "/b/"))
                    {
                        var ok = BufferServer.Prefill(u, (p, kbs) => BeginInvoke(new Action(() => { if (gen != playGen) return; info.Text = "Scarico il brano sul PC... (velocità da Internet Archive: " + kbs + " KB/s)"; bufBar.Show_(p, kbs); })), () => gen != playGen);
                        if (!ok || gen != playGen) return "ANNULLATO";
                    }
                    return queue
                        ? Api.Post("http://" + host0 + "/api/v1/addToQueue", vi)
                        : Api.Post("http://" + host0 + "/api/v1/replaceAndPlay", new Dictionary<string, object> { { "item", vi } });
                })
                .ContinueWith(t =>
                {
                    if (t.Result == "ANNULLATO") return;
                    bufBar.Hide_();
                    info.Text = t.Result == null ? "Volumio non ha accettato il comando." : (queue ? "Aggiunto alla coda." : "In riproduzione su Volumio.");
                    main.Refresh_();
                }, TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }
            var type = Api.Str(it, "type");
            var uri = Api.Str(it, "uri");
            bool isFolder = type == "folder" || type.Contains("folder") || type == "playlist" || type == "album" || type == "artist";
            if (isFolder && !queue) { Load_("browse:" + uri); return; }
            var host = main.Host;
            info.Text = queue ? "Metto in coda..." : "Faccio partire su Volumio (subito, senza buffer)...";
            Task.Run(() => queue
                ? Api.Post("http://" + host + "/api/v1/addToQueue", new Dictionary<string, object> { { "uri", uri }, { "service", Api.Str(it, "service") }, { "title", Api.Str(it, "title") } })
                : Api.Post("http://" + host + "/api/v1/replaceAndPlay", new Dictionary<string, object> { { "item", it } }))
            .ContinueWith(t =>
            {
                info.Text = t.Result == null ? "Volumio non ha accettato il comando." : (queue ? "Aggiunto alla coda." : "In riproduzione su Volumio.");
                main.Refresh_();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    // ------------------------------------------------------------------
    // Internet Archive: ricerca diretta sul sito (non serve nessun plugin)
    // ------------------------------------------------------------------
    // Sfoglia il plugin Monster Radio di Volumio: cartelle (Consigliate, Hi-Res, Generi, Paesi)
    // e radio. Doppio clic su una radio = la fa suonare su Volumio.
    class RadioForm : Form
    {
        const string ROOT = "music_service/monster_radio";
        readonly MainForm main;
        readonly ListView list = new ListView();
        readonly Label info = new Label();
        readonly RoundBox filterWrap = new RoundBox();
        TextBox filter => filterWrap.Box;
        readonly ListHeader header = new ListHeader();
        static readonly ImageList rowHeight = new ImageList { ImageSize = new Size(1, 22) };
        readonly Stack<string> history = new Stack<string>();
        List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();

        public RadioForm(MainForm m)
        {
            main = m;
            Text = "Monster Radio";
            Icon = PluginIcons.Radio ?? m.Icon;
            BackColor = MainForm.BG;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            ClientSize = new Size(560, 540);
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(420, 360);

            // barra in alto: indietro e inizio tondi, filtro arrotondato con la lente
            var back = new RoundButton(Glyph.Back, 36) { Fill = Color.FromArgb(52, 47, 74), FillHover = Color.FromArgb(74, 66, 104) };
            back.Location = new Point(10, 9);
            back.Click += (s, e) => GoBack();
            var home = new RoundButton(Glyph.Home, 36) { Fill = Color.FromArgb(52, 47, 74), FillHover = Color.FromArgb(74, 66, 104) };
            home.Location = new Point(52, 9);
            home.Click += (s, e) => { history.Clear(); Load_(ROOT); };
            filterWrap.SetBounds(96, 10, 410, 34);
            filterWrap.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var mic = new RoundButton(Glyph.Mic, 36) { Fill = Color.FromArgb(52, 47, 74), FillHover = Color.FromArgb(74, 66, 104) };
            mic.Location = new Point(513, 9);
            mic.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            mic.Click += (s, e) => VoiceTyping.Start(filter, mic, info, null);
            header.SetBounds(12, 74, 536, 30);
            header.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            filter.TextChanged += (s, e) => Fill();

            info.SetBounds(12, 48, 536, 22);
            info.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            info.ForeColor = MainForm.DIM;

            list.SetBounds(12, 110, 536, 418);
            list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.HeaderStyle = ColumnHeaderStyle.None;
            list.OwnerDraw = true;
            list.Font = new Font("Segoe UI", 8.5f);
            list.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            list.DrawItem += (s, e) => { };
            list.DrawSubItem += (s, e) => DrawRow(e);
            list.BackColor = MainForm.CARD;
            list.ForeColor = Color.White;
            list.BorderStyle = BorderStyle.None;
            list.Columns.Add("Radio", 250);
            list.Columns.Add("Qualità e genere", 270);
            list.SmallImageList = FolderIcons.List;
            list.DoubleClick += (s, e) => Open();
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) Open(); if (e.KeyCode == Keys.Back) GoBack(); };
            list.Resize += (s, e) => { list.Columns[1].Width = Math.Max(120, list.ClientSize.Width - list.Columns[0].Width - 4); header.Invalidate(); };
            header.SecondColumnX = () => list.Columns[0].Width;

            Controls.AddRange(new Control[] { back, home, filterWrap, mic, info, header, list });
            Shown += (s, e) => Load_(ROOT);
        }

        void GoBack()
        {
            if (history.Count > 1) { history.Pop(); Load_(history.Pop()); }
        }

        static readonly Font nameFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        static readonly Font numFont = new Font("Segoe UI", 7f, FontStyle.Bold);
        static readonly Font infoFont = new Font("Segoe UI", 8f);
        static readonly Font rootFont = new Font("Segoe UI", 10f, FontStyle.Bold);

        // Disegna una riga: cerchietto arancione col numero (radio), iconetta (pagina iniziale)
        // oppure freccina (generi e paesi)
        void DrawRow(DrawListViewSubItemEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var r = e.Bounds;
            using (var bg = new SolidBrush(e.Item.Selected ? Color.FromArgb(74, 62, 98) : MainForm.CARD)) g.FillRectangle(bg, r);
            var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            if (e.ColumnIndex == 1)
            {
                using (var b = new SolidBrush(Color.FromArgb(170, 160, 200)))
                    g.DrawString(e.SubItem.Text, infoFont, b, new RectangleF(r.X + 4, r.Y, r.Width - 8, r.Height), sf);
                return;
            }
            if (e.ColumnIndex != 0) return;
            float cy = r.Y + r.Height / 2f;
            if (!string.IsNullOrEmpty(e.Item.ImageKey) && list.SmallImageList == FolderIcons.List)
            {
                var img = FolderIcons.List.Images[e.Item.ImageKey];
                if (img != null) g.DrawImage(img, r.X + 6, (int)(cy - img.Height / 2f));
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(e.Item.Text, rootFont, b, new RectangleF(r.X + 44, r.Y, r.Width - 48, r.Height), sf);
                return;
            }
            if (!string.IsNullOrEmpty(e.Item.Name))
            {
                const float d = 17f;
                float cx = r.X + 16;
                using (var o = new SolidBrush(Color.FromArgb(255, 130, 40))) g.FillEllipse(o, cx - d / 2, cy - d / 2, d, d);
                using (var w = new SolidBrush(Color.White))
                using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(e.Item.Name, numFont, w, new RectangleF(cx - d / 2 - 2, cy - d / 2, d + 4, d + 1), c);
                using (var w = new SolidBrush(Color.White))
                    g.DrawString(e.Item.Text, nameFont, w, new RectangleF(r.X + 32, r.Y, r.Width - 36, r.Height), sf);
                return;
            }
            using (var o = new SolidBrush(Color.FromArgb(255, 170, 90)))
                g.DrawString("▸  " + e.Item.Text, nameFont, o, new RectangleF(r.X + 10, r.Y, r.Width - 14, r.Height), sf);
        }


        void Load_(string uri)
        {
            history.Push(uri);
            filter.Text = "";
            info.Text = "Carico...";
            list.Items.Clear();
            var host = main.Host;
            Task.Run(() => Api.Get("http://" + host + "/api/v1/browse?uri=" + Uri.EscapeDataString(uri), 15000)).ContinueWith(t =>
            {
                items = new List<Dictionary<string, object>>();
                var j = Api.Parse(t.Result);
                object nav;
                string title = "";
                if (j != null && j.TryGetValue("navigation", out nav) && nav is Dictionary<string, object> n && n.ContainsKey("lists") && n["lists"] is ArrayList al)
                    foreach (var o in al)
                        if (o is Dictionary<string, object> l)
                        {
                            if (title == "") title = Api.Str(l, "title");
                            if (l.ContainsKey("items") && l["items"] is ArrayList its)
                                foreach (var i in its) if (i is Dictionary<string, object> d) items.Add(d);
                        }
                if (j == null) { info.Text = "Volumio non risponde, oppure il plugin Monster Radio non è installato o è spento."; return; }
                info.Text = (title == "" ? "Monster Radio" : title) + " · doppio clic per aprire o ascoltare · scrivi in alto per filtrare";
                Fill();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Fill()
        {
            var f = filter.Text.Trim().ToLowerInvariant();
            list.BeginUpdate();
            list.Items.Clear();
            bool root = false;
            int n = 0;
            foreach (var d in items)
            {
                var t = Api.Str(d, "title");
                var a = Api.Str(d, "artist");
                if (f != "" && (t + " " + a).ToLowerInvariant().IndexOf(f) < 0) continue;
                var folder = Api.Str(d, "type") == "folder";
                var key = FolderIcons.KeyFor(Api.Str(d, "uri"));
                var li = new ListViewItem(t) { Tag = d };
                if (key != null) { li.ImageKey = key; root = true; }
                else if (!folder) li.Name = (++n).ToString();   // numero della radio
                li.SubItems.Add(a);
                list.Items.Add(li);
            }
            // righe alte con le iconette nella pagina iniziale, basse negli elenchi
            var want = root ? FolderIcons.List : rowHeight;
            if (list.SmallImageList != want) list.SmallImageList = want;
            list.EndUpdate();
        }

        void Open()
        {
            if (list.SelectedItems.Count == 0) return;
            var d = list.SelectedItems[0].Tag as Dictionary<string, object>;
            if (d == null) return;
            if (Api.Str(d, "type") == "folder") { Load_(Api.Str(d, "uri")); return; }
            var host = main.Host;
            var name = Api.Str(d, "title");
            info.Text = "Avvio " + name + "...";
            Task.Run(() => Api.Post("http://" + host + "/api/v1/replaceAndPlay", new Dictionary<string, object> { { "item", d } })).ContinueWith(t =>
            {
                info.Text = t.Result == null ? "Volumio non ha accettato il comando." : "In onda: " + name;
                main.Refresh_();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    // Intestazione bianca arrotondata sopra l'elenco delle radio
    class ListHeader : Control
    {
        public Func<int> SecondColumnX = () => 250;
        public ListHeader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Height - 1, w = Width - 1;
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, h, h, 90, 180);
                path.AddArc(w - h, 0, h, h, 270, 180);
                path.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(245, 245, 248))) g.FillPath(b, path);
            }
            using (var t = new SolidBrush(Color.FromArgb(40, 36, 56)))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
            {
                g.DrawString("Radio", Font, t, new RectangleF(12, 0, 200, Height), sf);
                g.DrawString("Qualità e genere", Font, t, new RectangleF(SecondColumnX() + 4, 0, 220, Height), sf);
            }
        }
    }

    // Ricerca vocale: apre la dettatura di Windows (Windows+H) sulla casella di ricerca.
    // Quando smetti di parlare per un attimo, fa partire la ricerca.
    static class VoiceTyping
    {
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        const byte VK_LWIN = 0x5B, VK_H = 0x48;
        const uint KEYUP = 0x2;
        static System.Windows.Forms.Timer timer;

        public static void Start(TextBox box, RoundButton mic, Label info, Action onDone)
        {
            if (timer != null) { timer.Stop(); timer.Dispose(); timer = null; }
            var oldFill = Color.FromArgb(52, 47, 74);
            box.Focus();
            box.Text = "";
            mic.Fill = Color.FromArgb(230, 40, 40);
            mic.Invalidate();
            var oldInfo = info.Text;
            var oldColor = info.ForeColor;
            info.ForeColor = Color.FromArgb(255, 140, 130);
            info.Text = "Ti ascolto... parla pure. Quando smetti di parlare, la ricerca parte da sola.";
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_H, 0, 0, UIntPtr.Zero);
            keybd_event(VK_H, 0, KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYUP, UIntPtr.Zero);

            var started = DateTime.Now;
            var lastChange = DateTime.Now;
            var last = "";
            var t = new System.Windows.Forms.Timer { Interval = 300 };
            timer = t;
            t.Tick += (s, e) =>
            {
                if (box.IsDisposed) { t.Stop(); return; }
                if (box.Text != last) { last = box.Text; lastChange = DateTime.Now; }
                bool spoke = box.Text.Trim().Length > 0 && (DateTime.Now - lastChange).TotalSeconds > 1.6;
                bool tooLong = (DateTime.Now - started).TotalSeconds > 25;
                if (!spoke && !tooLong) return;
                t.Stop();
                mic.Fill = oldFill;
                mic.Invalidate();
                info.ForeColor = oldColor;
                info.Text = spoke ? "Cerco: " + box.Text.Trim() : oldInfo;
                if (spoke && onDone != null) onDone();
            };
            t.Start();
        }
    }

    // Iconette tonde colorate per le cartelle della pagina iniziale di Monster Radio

    static class FolderIcons
    {
        static ImageList list;
        public static ImageList List { get { return list ?? (list = Build()); } }

        public static string KeyFor(string uri)
        {
            switch (uri)
            {
                case "music_service/monster_radio/recommended": return "recommended";
                case "music_service/monster_radio/top": return "top";
                case "music_service/monster_radio/hires": return "hires";
                case "music_service/monster_radio/genres": return "genres";
                case "music_service/monster_radio/countries": return "countries";
            }
            return null;
        }

        static ImageList Build()
        {
            var il = new ImageList { ImageSize = new Size(30, 30), ColorDepth = ColorDepth.Depth32Bit };
            il.Images.Add("recommended", Draw(Color.FromArgb(240, 100, 150), Star));
            il.Images.Add("top", Draw(Color.FromArgb(255, 150, 40), Trophy));
            il.Images.Add("hires", Draw(Color.FromArgb(80, 200, 255), Diamond));
            il.Images.Add("genres", Draw(Color.FromArgb(200, 120, 255), Note));
            il.Images.Add("countries", Draw(Color.FromArgb(90, 210, 140), Globe));
            return il;
        }

        static readonly Color INK = Color.FromArgb(30, 26, 40);

        static Bitmap Draw(Color fill, Action<Graphics, float, float, float> symbol)
        {
            const int S = 30;
            var bmp = new Bitmap(S, S);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var b = new SolidBrush(fill)) g.FillEllipse(b, 1, 1, S - 2, S - 2);
                symbol(g, S / 2f, S / 2f, 8.5f);
            }
            return bmp;
        }

        static void Star(Graphics g, float cx, float cy, float r)
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI / 2 + i * Math.PI / 5;
                float rr = i % 2 == 0 ? r : r * 0.45f;
                pts[i] = new PointF(cx + rr * (float)Math.Cos(a), cy - rr * (float)Math.Sin(a));
            }
            using (var b = new SolidBrush(INK)) g.FillPolygon(b, pts);
        }

        static void Trophy(Graphics g, float cx, float cy, float r)
        {
            using (var b = new SolidBrush(INK))
            using (var p = new Pen(INK, r * 0.18f))
            {
                g.FillPie(b, cx - 0.8f * r, cy - 0.95f * r, 1.6f * r, 1.4f * r, 0, 180);
                g.FillRectangle(b, cx - 0.8f * r, cy - 0.95f * r, 1.6f * r, 0.72f * r);
                g.DrawArc(p, cx - 1.15f * r, cy - 0.85f * r, 0.7f * r, 0.8f * r, 90, 180);
                g.DrawArc(p, cx + 0.45f * r, cy - 0.85f * r, 0.7f * r, 0.8f * r, -90, 180);
                g.FillRectangle(b, cx - 0.12f * r, cy + 0.4f * r, 0.24f * r, 0.32f * r);
                g.FillRectangle(b, cx - 0.5f * r, cy + 0.7f * r, 1f * r, 0.22f * r);
            }
        }

        static void Diamond(Graphics g, float cx, float cy, float r)
        {
            using (var b = new SolidBrush(INK))
                g.FillPolygon(b, new[] { new PointF(cx - r, cy - 0.35f * r), new PointF(cx - 0.55f * r, cy - 0.85f * r), new PointF(cx + 0.55f * r, cy - 0.85f * r), new PointF(cx + r, cy - 0.35f * r), new PointF(cx, cy + 0.95f * r) });
        }

        static void Note(Graphics g, float cx, float cy, float r)
        {
            using (var b = new SolidBrush(INK))
            using (var p = new Pen(INK, r * 0.18f))
            {
                g.FillEllipse(b, cx - 0.9f * r, cy + 0.25f * r, 0.8f * r, 0.7f * r);
                g.FillEllipse(b, cx + 0.3f * r, cy + 0.05f * r, 0.7f * r, 0.7f * r);
                g.DrawLine(p, cx - 0.17f * r, cy + 0.6f * r, cx - 0.17f * r, cy - 0.8f * r);
                g.DrawLine(p, cx + 0.93f * r, cy + 0.4f * r, cx + 0.93f * r, cy - 1.0f * r);
                g.FillPolygon(b, new[] { new PointF(cx - 0.17f * r, cy - 0.8f * r), new PointF(cx + 0.93f * r, cy - 1.05f * r), new PointF(cx + 0.93f * r, cy - 0.7f * r), new PointF(cx - 0.17f * r, cy - 0.45f * r) });
            }
        }

        static void Globe(Graphics g, float cx, float cy, float r)
        {
            using (var p = new Pen(INK, r * 0.16f))
            {
                g.DrawEllipse(p, cx - r, cy - r, 2 * r, 2 * r);
                g.DrawEllipse(p, cx - 0.45f * r, cy - r, 0.9f * r, 2 * r);
                g.DrawLine(p, cx - r, cy, cx + r, cy);
                g.DrawLine(p, cx, cy - r, cx, cy + r);
            }
        }
    }

    static class Archive
    {
        static string First(object v)
        {
            if (v is ArrayList a) return a.Count > 0 ? Convert.ToString(a[0]) : "";
            return v == null ? "" : Convert.ToString(v);
        }

        static string SearchUrl(string q, bool onlyFlac, int rows)
        {
            var query = "(" + q + ") AND mediatype:(audio OR etree)";
            if (onlyFlac) query += " AND format:(Flac OR \"24bit Flac\")";
            return "https://archive.org/advancedsearch.php?q=" + Uri.EscapeDataString(query) +
                   "&fl[]=identifier&fl[]=title&fl[]=creator&sort[]=downloads+desc&rows=" + rows + "&page=1&output=json";
        }

        // Album trovati: prima quelli con FLAC, poi gli altri
        public static List<Dictionary<string, object>> Search(string q, int rows = 30)
        {
            Func<bool, string> fetch = onlyFlac =>
            {
                var r = Api.Get(SearchUrl(q, onlyFlac, rows), 30000);
                return r ?? Api.Get(SearchUrl(q, onlyFlac, rows), 30000); // secondo tentativo
            };
            var flac = Task.Run(() => fetch(true));
            var all = Task.Run(() => fetch(false));
            var outp = new List<Dictionary<string, object>>();
            var seen = new HashSet<string>();
            foreach (var pair in new[] { Tuple.Create(flac.Result, true), Tuple.Create(all.Result, false) })
            {
                var j = Api.Parse(pair.Item1);
                if (j == null || !(j.ContainsKey("response") && j["response"] is Dictionary<string, object> r && r["docs"] is ArrayList docs)) continue;
                foreach (var o in docs)
                {
                    if (!(o is Dictionary<string, object> d)) continue;
                    var id = Api.Str(d, "identifier");
                    if (id == "" || !seen.Add(id) || outp.Count >= rows) continue;
                    outp.Add(new Dictionary<string, object> {
                        { "ia_album", id },
                        { "title", (pair.Item2 ? "[FLAC] " : "") + (First(d.ContainsKey("title") ? d["title"] : null) is string t && t != "" ? t : id) },
                        { "artist", First(d.ContainsKey("creator") ? d["creator"] : null) },
                        { "service", "Internet Archive" }
                    });
                }
            }
            return outp;
        }

        static int Rank(string format)
        {
            var f = (format ?? "").ToLowerInvariant();
            if (f.Contains("flac")) return 4;
            if (f.Contains("vbr mp3")) return 3;
            if (f.Contains("mp3")) return 2;
            if (f.Contains("ogg")) return 1;
            return 0;
        }

        // Tracce di un album, nel formato migliore disponibile (FLAC, poi MP3)
        public static List<Dictionary<string, object>> Tracks(string id, bool preferMp3 = false)
        {
            var j = Api.Parse(Api.Get("https://archive.org/metadata/" + Uri.EscapeDataString(id), 20000));
            var outp = new List<Dictionary<string, object>>();
            if (j == null || !(j.ContainsKey("files") && j["files"] is ArrayList files)) return outp;
            var md = j.ContainsKey("metadata") ? j["metadata"] as Dictionary<string, object> : null;
            var album = md != null && md.ContainsKey("title") ? First(md["title"]) : id;
            var creator = md != null && md.ContainsKey("creator") ? First(md["creator"]) : "Internet Archive";
            var list = files.Cast<object>().OfType<Dictionary<string, object>>().Where(f => Rank(Api.Str(f, "format")) > 0).ToList();
            if (list.Count == 0) return outp;
            int best = list.Max(f => Rank(Api.Str(f, "format")));
            // MP3 se richiesto (file piu' leggeri, suonano fluidi anche con una rete lenta)
            if (preferMp3 && list.Any(f => Rank(Api.Str(f, "format")) == 3)) best = 3;
            else if (preferMp3 && list.Any(f => Rank(Api.Str(f, "format")) == 2)) best = 2;
            foreach (var f in list.Where(f => Rank(Api.Str(f, "format")) == best)
                                  .OrderBy(f => { int n; return int.TryParse(Api.Str(f, "track").Split('/')[0], out n) ? n : 9999; })
                                  .ThenBy(f => Api.Str(f, "name")))
            {
                var name = Api.Str(f, "name");
                var title = Api.Str(f, "title");
                if (title == "") title = Path.GetFileNameWithoutExtension(name.Split('/').Last());
                var url = "https://archive.org/download/" + Uri.EscapeDataString(id) + "/" + string.Join("/", name.Split('/').Select(Uri.EscapeDataString));
                var fmt = best == 4 ? "FLAC" : best == 1 ? "OGG" : "MP3";
                outp.Add(new Dictionary<string, object> {
                    { "ia_track", url },
                    { "ia_id", id },
                    { "ia_name", name },
                    { "title", title },
                    { "artist", Api.Str(f, "creator") != "" ? Api.Str(f, "creator") : Api.Str(f, "artist") != "" ? Api.Str(f, "artist") : creator },
                    { "album", album },
                    { "albumart", "https://archive.org/services/img/" + id },
                    { "service", "Internet Archive · " + fmt }
                });
            }
            return outp;
        }

        static bool? hasTube;
        static string tubeHost;

        // Monster Tube e' installato su questo Volumio? (sa suonare bene i file di Internet Archive)
        public static bool HasMonsterTube(string host)
        {
            if (hasTube.HasValue && tubeHost == host) return hasTube.Value;
            var r = Api.Get("http://" + host + "/api/v1/browse", 6000);
            tubeHost = host;
            hasTube = r != null && r.Contains("ytsemplice");
            return hasTube.Value;
        }

        // Segue i reindirizzamenti di archive.org e restituisce l'indirizzo finale del file
        static string FinalUrl(string url)
        {
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Method = "HEAD";
                rq.AllowAutoRedirect = true;
                rq.Timeout = 10000;
                rq.UserAgent = "VolumioTelecomando-Windows";
                using (var rs = (HttpWebResponse)rq.GetResponse()) return rs.ResponseUri.ToString();
            }
            catch { return url; }
        }

        // Elemento da mandare a Volumio
        public static Dictionary<string, object> VolumioItem(Dictionary<string, object> t, string host)
        {
            if (IaPrefs.UseBuffer)
            {
                var pc = BufferServer.LocalIpToward(host);
                if (pc != null)
                {
                    return new Dictionary<string, object> {
                        { "service", "webradio" },
                        { "type", "webradio" },
                        { "uri", BufferServer.Register(Api.Str(t, "ia_track"), pc) },
                        { "title", Api.Str(t, "title") + " · " + Api.Str(t, "artist") },
                        { "name", Api.Str(t, "title") + " · " + Api.Str(t, "artist") },
                        { "albumart", Api.Str(t, "albumart") }
                    };
                }
            }
            if (HasMonsterTube(host))
            {
                return new Dictionary<string, object> {
                    { "service", "youtube_semplice" },
                    { "type", "song" },
                    { "uri", "ytsemplice/iafile/" + Api.Str(t, "ia_id") + "/" + Uri.EscapeDataString(Api.Str(t, "ia_name")) },
                    { "title", Api.Str(t, "title") },
                    { "artist", Api.Str(t, "artist") },
                    { "album", Api.Str(t, "album") },
                    { "albumart", Api.Str(t, "albumart") }
                };
            }
            var direct = FinalUrl(Api.Str(t, "ia_track"));
            return new Dictionary<string, object> {
                { "service", "webradio" },
                { "type", "webradio" },
                { "uri", direct },
                { "title", Api.Str(t, "title") + " · " + Api.Str(t, "artist") },
                { "name", Api.Str(t, "title") + " · " + Api.Str(t, "artist") },
                { "albumart", Api.Str(t, "albumart") }
            };
        }
    }

    // ------------------------------------------------------------------
    // Buffer: il PC scarica il file da Internet Archive e lo passa a Volumio
    // dalla rete di casa (veloce), cosi' la musica non va a pezzi.
    // ------------------------------------------------------------------
    static class BufferServer
    {
        public const int Port = 8765;
        static TcpListener listener;
        static readonly string CacheDir = Path.Combine(Path.GetTempPath(), "VolumioTelecomando", "buffer");
        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        class Entry
        {
            public string Url, File_, Mime;
            public long Total = -1, Done;
            public bool Started, Finished, Failed;
            public readonly object Lock = new object();
        }

        public static void Start()
        {
            if (listener != null) return;
            try { Directory.CreateDirectory(CacheDir); CleanOld(); } catch { }
            listener = new TcpListener(IPAddress.Any, Port);
            listener.Start();
            new Thread(() =>
            {
                while (true)
                {
                    try { var c = listener.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(_ => Serve(c)); }
                    catch { Thread.Sleep(200); }
                }
            }) { IsBackground = true }.Start();
        }

        static void CleanOld()
        {
            foreach (var f in Directory.GetFiles(CacheDir))
                try { if (File.GetLastWriteTime(f) < DateTime.Now.AddHours(-12)) File.Delete(f); } catch { }
        }

        static string Key(string url)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url))).Replace("-", "").Substring(0, 16).ToLower();
        }

        // Registra un file e restituisce l'indirizzo da dare a Volumio
        public static string Register(string url, string pcIp)
        {
            Start();
            var ext = url.ToLowerInvariant().Contains(".flac") ? ".flac" : url.ToLowerInvariant().Contains(".ogg") ? ".ogg" : ".mp3";
            var k = Key(url) + ext;
            lock (entries)
                if (!entries.ContainsKey(k))
                    entries[k] = new Entry { Url = url, File_ = Path.Combine(CacheDir, k), Mime = ext == ".flac" ? "audio/flac" : ext == ".ogg" ? "audio/ogg" : "audio/mpeg" };
            return "http://" + pcIp + ":" + Port + "/b/" + k;
        }

        static Entry Get(string k) { lock (entries) { Entry e; return entries.TryGetValue(k, out e) ? e : null; } }

        const int Chunk = 1024 * 1024;   // pezzi da 1 MB
        const int Workers = 8;           // collegamenti in parallelo

        static void EnsureDownload(Entry e)
        {
            lock (e.Lock) { if (e.Started) return; e.Started = true; }
            new Thread(() =>
            {
                try
                {
                    // 1) dimensione del file e indirizzo finale (dopo i reindirizzamenti di archive.org)
                    string finalUrl = e.Url; long total = -1; bool ranges = false;
                    try
                    {
                        var hq = (HttpWebRequest)WebRequest.Create(e.Url);
                        hq.Method = "HEAD"; hq.UserAgent = "VolumioTelecomando-Windows"; hq.Timeout = 20000;
                        using (var hr = (HttpWebResponse)hq.GetResponse())
                        {
                            finalUrl = hr.ResponseUri.ToString();
                            total = hr.ContentLength;
                            ranges = (hr.Headers["Accept-Ranges"] ?? "").IndexOf("bytes", StringComparison.OrdinalIgnoreCase) >= 0;
                        }
                    }
                    catch { }

                    if (total > 0 && ranges && total > Chunk) ParallelDownload(e, finalUrl, total);
                    else SingleDownload(e, finalUrl);
                }
                catch { lock (e.Lock) { e.Failed = true; Monitor.PulseAll(e.Lock); } }
            }) { IsBackground = true }.Start();
        }

        static void SingleDownload(Entry e, string url)
        {
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "VolumioTelecomando-Windows";
            rq.Timeout = 30000;
            rq.ReadWriteTimeout = 60000;
            using (var rs = rq.GetResponse())
            using (var src = rs.GetResponseStream())
            using (var dst = new FileStream(e.File_, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                lock (e.Lock) e.Total = rs.ContentLength;
                var buf = new byte[65536];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    dst.Write(buf, 0, n);
                    dst.Flush();
                    lock (e.Lock) { e.Done += n; Monitor.PulseAll(e.Lock); }
                }
            }
            lock (e.Lock) { e.Finished = true; if (e.Total < 0) e.Total = e.Done; Monitor.PulseAll(e.Lock); }
        }

        // Scarica a pezzi con piu' collegamenti insieme; "Done" e' la parte iniziale gia' completa,
        // cosi' Volumio puo' cominciare a leggere mentre il resto arriva.
        static void ParallelDownload(Entry e, string url, long total)
        {
            int count = (int)((total + Chunk - 1) / Chunk);
            var doneChunk = new bool[count];
            int next = 0;
            using (var pre = new FileStream(e.File_, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) pre.SetLength(total);
            lock (e.Lock) e.Total = total;
            bool failed = false;

            ThreadStart worker = () =>
            {
                while (true)
                {
                    int i = Interlocked.Increment(ref next) - 1;
                    if (i >= count || failed) return;
                    long from = (long)i * Chunk, to = Math.Min(total, from + Chunk) - 1;
                    bool ok = false;
                    for (int attempt = 0; attempt < 4 && !ok; attempt++)
                    {
                        try
                        {
                            var rq = (HttpWebRequest)WebRequest.Create(url);
                            rq.UserAgent = "VolumioTelecomando-Windows";
                            rq.Timeout = 30000; rq.ReadWriteTimeout = 60000;
                            rq.AddRange(from, to);
                            using (var rs = rq.GetResponse())
                            using (var src = rs.GetResponseStream())
                            using (var dst = new FileStream(e.File_, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                            {
                                dst.Position = from;
                                var buf = new byte[65536];
                                long got = 0; int n;
                                while ((n = src.Read(buf, 0, buf.Length)) > 0) { dst.Write(buf, 0, n); got += n; }
                                dst.Flush();
                                ok = got == to - from + 1;
                            }
                        }
                        catch { Thread.Sleep(500); }
                    }
                    if (!ok) { failed = true; lock (e.Lock) { e.Failed = true; Monitor.PulseAll(e.Lock); } return; }
                    lock (e.Lock)
                    {
                        doneChunk[i] = true;
                        // avanza la parte iniziale completa
                        int k = (int)(e.Done / Chunk);
                        while (k < count && doneChunk[k]) k++;
                        e.Done = Math.Min(total, (long)k * Chunk);
                        if (k >= count) e.Finished = true;
                        Monitor.PulseAll(e.Lock);
                    }
                }
            };
            var threads = Enumerable.Range(0, Workers).Select(_ => new Thread(worker) { IsBackground = true }).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
        }

        // Scarica TUTTO il brano prima di farlo suonare (cosi' Volumio non dipende piu' da Internet Archive).
        // progress(percentuale, KB/s)
        public static bool Prefill(string localUrl, Action<int, int> progress, Func<bool> cancelled = null)
        {
            var k = localUrl.Substring(localUrl.LastIndexOf('/') + 1);
            var e = Get(k);
            if (e == null) return false;
            EnsureDownload(e);
            var t0 = DateTime.Now;
            long d0; lock (e.Lock) d0 = e.Done;
            while (true)
            {
                long total, done; bool fin, fail;
                lock (e.Lock) { total = e.Total; done = e.Done; fin = e.Finished; fail = e.Failed; }
                if (fail) return false;
                if (cancelled != null && cancelled()) return false;
                double secs = Math.Max(0.5, (DateTime.Now - t0).TotalSeconds);
                int kbs = (int)((done - d0) / 1024 / secs);
                progress?.Invoke(fin ? 100 : total > 0 ? (int)(done * 100 / total) : 0, kbs);
                if (fin) return true;
                // Partenza anticipata: si comincia quando, alla velocita' attuale, il download
                // finira' prima della musica (con un margine del 30%) e c'e' almeno 2 MB di scorta.
                if (total > 0 && secs >= 3 && kbs > 0)
                {
                    double audioKbs = e.Mime == "audio/flac" ? 130 : 45;   // consumo tipico in KB/s
                    double playSecs = total / 1024.0 / audioKbs;           // durata stimata del brano
                    double leftDl = (total - done) / 1024.0 / kbs;         // secondi di download che mancano
                    double played = done / 1024.0 / audioKbs;              // secondi di musica gia' scaricati
                    if (done >= 2L * 1024 * 1024 && leftDl * 1.3 < playSecs && played >= 15) return true;
                }
                Thread.Sleep(300);
            }
        }

        // Scarica per intero (in ordine) i file indicati: le tracce successive saranno gia' pronte
        public static void WarmUp(IEnumerable<string> localUrls)
        {
            var list = localUrls.Where(u => u.Contains(":" + Port + "/b/")).ToList();
            new Thread(() =>
            {
                foreach (var u in list)
                {
                    var e = Get(u.Substring(u.LastIndexOf('/') + 1));
                    if (e == null) continue;
                    EnsureDownload(e);
                    lock (e.Lock) while (!e.Finished && !e.Failed) Monitor.Wait(e.Lock, 1000);
                }
            }) { IsBackground = true }.Start();
        }

        static void Serve(TcpClient c)
        {
            using (c)
            {
                try
                {
                    c.NoDelay = true;
                    var ns = c.GetStream();
                    var reader = new StreamReader(ns, Encoding.ASCII);
                    var first = reader.ReadLine() ?? "";
                    string line; long from = 0, to = -1;
                    while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                    {
                        if (line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
                        {
                            var r = line.Substring(6).Trim().Replace("bytes=", "").Split('-');
                            long.TryParse(r[0], out from);
                            if (r.Length > 1 && r[1] != "") long.TryParse(r[1], out to);
                        }
                    }
                    var parts = first.Split(' ');
                    bool head = parts.Length > 0 && parts[0] == "HEAD";
                    var path = parts.Length > 1 ? parts[1] : "";
                    var e = path.StartsWith("/b/") ? Get(path.Substring(3)) : null;
                    if (e == null) { Write(ns, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                    EnsureDownload(e);
                    // aspetta di conoscere la lunghezza totale
                    lock (e.Lock) while (e.Total < 0 && !e.Failed && !e.Finished) Monitor.Wait(e.Lock, 500);
                    long total; lock (e.Lock) total = e.Total;
                    if (total <= 0) { Write(ns, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                    if (to < 0 || to >= total) to = total - 1;
                    bool partial = from > 0 || to < total - 1;
                    var hdr = (partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n") +
                              "Content-Type: " + e.Mime + "\r\nAccept-Ranges: bytes\r\nContent-Length: " + (to - from + 1) + "\r\n" +
                              (partial ? "Content-Range: bytes " + from + "-" + to + "/" + total + "\r\n" : "") +
                              "Connection: close\r\n\r\n";
                    Write(ns, hdr);
                    if (head) return;
                    using (var fs = new FileStream(e.File_, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var buf = new byte[65536];
                        long pos = from;
                        while (pos <= to)
                        {
                            long avail;
                            lock (e.Lock)
                            {
                                while (e.Done <= pos && !e.Finished && !e.Failed) Monitor.Wait(e.Lock, 1000);
                                if (e.Failed && e.Done <= pos) return;
                                avail = e.Done;
                            }
                            fs.Position = pos;
                            int want = (int)Math.Min(buf.Length, Math.Min(avail, to + 1) - pos);
                            if (want <= 0) continue;
                            int n = fs.Read(buf, 0, want);
                            if (n <= 0) { Thread.Sleep(50); continue; }
                            ns.Write(buf, 0, n);
                            pos += n;
                        }
                    }
                }
                catch { }
            }
        }

        static void Write(Stream s, string text) { var b = Encoding.ASCII.GetBytes(text); s.Write(b, 0, b.Length); }

        // Indirizzo del PC che Volumio puo' raggiungere (la scheda di rete verso Volumio)
        public static string LocalIpToward(string host)
        {
            try
            {
                var ip = Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork);
                using (var u = new UdpClient())
                {
                    u.Connect(ip, 80);
                    return ((IPEndPoint)u.Client.LocalEndPoint).Address.ToString();
                }
            }
            catch { return null; }
        }
    }

    // Barra animata che si riempie mentre il PC carica il buffer
    class BufferBar : Control
    {
        int percent;
        float phase;
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 40 };

        public BufferBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            anim.Tick += (s, e) => { phase = (phase + 2.5f) % 40f; Invalidate(); };
            Visible = false;
        }

        int speed;

        public void Show_(int p, int kbs = 0)
        {
            speed = kbs;
            percent = Math.Max(0, Math.Min(100, p));
            if (!Visible) { Visible = true; anim.Start(); }
            Invalidate();
        }

        public void Hide_() { anim.Stop(); Visible = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(MainForm.CARD);
            int w = (int)(Width * percent / 100f);
            if (w > 0)
            {
                var r = new Rectangle(0, 0, w, Height);
                using (var b = new LinearGradientBrush(r.Width > 0 ? r : new Rectangle(0, 0, 1, Height), Color.FromArgb(40, 170, 100), MainForm.ACCENT, 0f)) g.FillRectangle(b, r);
                // strisce che scorrono: il buffer si sta riempiendo
                g.SetClip(r);
                using (var stripe = new SolidBrush(Color.FromArgb(55, 255, 255, 255)))
                    for (float x = -40 + phase; x < w + 40; x += 40)
                        g.FillPolygon(stripe, new[] { new PointF(x, Height), new PointF(x + 16, 0), new PointF(x + 34, 0), new PointF(x + 18, Height) });
                g.ResetClip();
            }
            TextRenderer.DrawText(g, "Buffer " + percent + "%" + (speed > 0 ? "  ·  " + speed + " KB/s" : ""), new Font("Segoe UI", 8.5f, FontStyle.Bold), ClientRectangle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // Preferenza di qualita' per Internet Archive (ricordata tra un avvio e l'altro)
    static class IaPrefs
    {
        static readonly string FileP = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VolumioTelecomando", "ia-mp3.txt");
        static readonly string NoBufP = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VolumioTelecomando", "no-buffer.txt");
        public static bool UseBuffer
        {
            get { try { return !File.Exists(NoBufP); } catch { return true; } }
            set { try { Directory.CreateDirectory(Path.GetDirectoryName(NoBufP)); if (!value) File.WriteAllText(NoBufP, "1"); else if (File.Exists(NoBufP)) File.Delete(NoBufP); } catch { } }
        }

        public static bool PreferMp3
        {
            get { try { return File.Exists(FileP); } catch { return false; } }
            set { try { Directory.CreateDirectory(Path.GetDirectoryName(FileP)); if (value) File.WriteAllText(FileP, "1"); else if (File.Exists(FileP)) File.Delete(FileP); } catch { } }
        }
    }

    // Menu scuro
    class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Color.White; base.OnRenderItemText(e); }
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Color.FromArgb(62, 56, 88);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(62, 56, 88);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(62, 56, 88);
        public override Color MenuItemPressedGradientBegin => Color.FromArgb(44, 40, 62);
        public override Color MenuItemPressedGradientEnd => Color.FromArgb(44, 40, 62);
        public override Color ToolStripDropDownBackground => Color.FromArgb(30, 27, 46);
        public override Color ImageMarginGradientBegin => Color.FromArgb(30, 27, 46);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(30, 27, 46);
        public override Color ImageMarginGradientEnd => Color.FromArgb(30, 27, 46);
        public override Color MenuBorder => Color.FromArgb(62, 56, 88);
        public override Color MenuItemBorder => Color.FromArgb(62, 56, 88);
        public override Color MenuStripGradientBegin => Color.FromArgb(30, 27, 46);
        public override Color MenuStripGradientEnd => Color.FromArgb(30, 27, 46);
    }
}
