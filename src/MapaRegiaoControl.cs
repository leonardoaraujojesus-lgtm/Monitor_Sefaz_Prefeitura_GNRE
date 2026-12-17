using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PainelSefaz
{
    class LocalMapa
    {
        public string Id, Nome, Rotulo, Dica;
        public Color Cor = Cores.Vazio;
        public bool Capital;
        public Contorno Contorno;     // null: ainda não disponível (sem código IBGE, sem conexão)
    }

    // Mapa aprofundado: um estado com seus locais destacados ou, ao clicar num local, o contorno do município ampliado.
    class MapaRegiaoControl : Control
    {
        public Contorno Estado;
        public string Titulo = "";
        public readonly List<LocalMapa> Locais = new List<LocalMapa>();
        public LocalMapa Focado;                       // null = vista do estado
        public Tuple<Color, string>[] Legenda = new Tuple<Color, string>[0];
        public event Action<LocalMapa> LocalClicado;
        public event Action Voltar;

        readonly ToolTip dica = new ToolTip { InitialDelay = 100, ReshowDelay = 50, AutoPopDelay = 30000 };
        Rectangle botaoVoltar = new Rectangle(8, 8, 110, 26);
        LocalMapa sobre;
        bool sobreVoltar;

        // Projeção equiretangular local: a largura é corrigida pelo cosseno da latitude média.
        class Projecao
        {
            public float Lon0, LatMax, K, Escala, Ox, Oy;
            public PointF P(float lon, float lat) { return new PointF(Ox + (lon - Lon0) * K * Escala, Oy + (LatMax - lat) * Escala); }
        }

        public MapaRegiaoControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
        }

        public string RotuloVoltar { get { return Focado == null ? "◄ Brasil" : "◄ Estado"; } }

        Projecao Montar(Contorno c)
        {
            float margemTopo = 44, margemBase = 34, margem = 14;
            float latMed = (c.LatMin + c.LatMax) / 2;
            float k = (float)Math.Cos(latMed * Math.PI / 180);
            float larg = Math.Max(1e-6f, (c.LonMax - c.LonMin) * k), alt = Math.Max(1e-6f, c.LatMax - c.LatMin);
            float escala = Math.Max(0.1f, Math.Min((Width - 2 * margem) / larg, (Height - margemTopo - margemBase) / alt));
            return new Projecao
            {
                Lon0 = c.LonMin, LatMax = c.LatMax, K = k, Escala = escala,
                Ox = (Width - larg * escala) / 2, Oy = margemTopo + (Height - margemTopo - margemBase - alt * escala) / 2
            };
        }

        static GraphicsPath Caminho(Contorno c, Projecao p)
        {
            var gp = new GraphicsPath(FillMode.Alternate);   // furos (ex.: o DF dentro de Goiás) ficam vazios
            foreach (var anel in c.Aneis)
            {
                var pts = new PointF[anel.Length / 2];
                for (int i = 0; i < pts.Length; i++) pts[i] = p.P(anel[2 * i], anel[2 * i + 1]);
                gp.AddPolygon(pts);
            }
            return gp;
        }

        PointF? Marcador(LocalMapa l, Projecao p)
        {
            if (l.Contorno == null || l.Contorno.Vazio) return null;
            var c = l.Contorno.Centro();
            return p.P(c[0], c[1]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var negrito = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var normal = new Font("Segoe UI", 8.5f))
            {
                if (Focado == null) PintarEstado(g, negrito, normal);
                else PintarMunicipio(g, negrito, normal);
                PintarBotaoVoltar(g, normal);
                PintarLegenda(g, normal);
            }
        }

        void PintarEstado(Graphics g, Font negrito, Font normal)
        {
            if (Estado == null || Estado.Vazio) return;
            var p = Montar(Estado);
            using (var gp = Caminho(Estado, p))
            {
                using (var b = new SolidBrush(Cores.Vazio)) g.FillPath(b, gp);
                using (var pen = new Pen(Color.White, 1.5f)) g.DrawPath(pen, gp);
            }
            g.DrawString(Titulo, negrito, Brushes.Black, Width / 2f, 12, new StringFormat { Alignment = StringAlignment.Center });

            var semContorno = new List<string>();
            foreach (var l in Locais)
            {
                var m = Marcador(l, p);
                if (m == null) { semContorno.Add(l.Nome); continue; }
                using (var gp = Caminho(l.Contorno, p))
                {
                    using (var b = new SolidBrush(l.Cor)) g.FillPath(b, gp);
                    using (var pen = new Pen(Color.FromArgb(60, 60, 60), 1.2f)) g.DrawPath(pen, gp);
                }
                // O município costuma ser minúsculo na escala do estado: o marcador garante que ele seja visto e clicado.
                float r = l == sobre ? 11 : 9;
                using (var b = new SolidBrush(l.Cor)) g.FillEllipse(b, m.Value.X - r, m.Value.Y - r, 2 * r, 2 * r);
                using (var pen = new Pen(l == sobre ? Color.Black : Color.FromArgb(40, 40, 40), l == sobre ? 2.5f : 1.8f))
                    g.DrawEllipse(pen, m.Value.X - r, m.Value.Y - r, 2 * r, 2 * r);
                var texto = l.Nome + (string.IsNullOrEmpty(l.Rotulo) ? "" : "\r\n" + l.Rotulo);
                var tam = g.MeasureString(texto, normal);
                float tx = Math.Min(m.Value.X + r + 4, Width - tam.Width - 4), ty = Math.Max(40, m.Value.Y - tam.Height / 2);
                using (var fundo = new SolidBrush(Color.FromArgb(215, 255, 255, 255))) g.FillRectangle(fundo, tx - 2, ty - 1, tam.Width + 4, tam.Height + 2);
                g.DrawString(texto, normal, Brushes.Black, tx, ty);
            }
            if (semContorno.Count > 0)
                g.DrawString("Contorno ainda indisponível: " + string.Join(", ", semContorno), normal, Brushes.DimGray, 10, Height - 52);
        }

        void PintarMunicipio(Graphics g, Font negrito, Font normal)
        {
            var l = Focado;
            if (l.Contorno != null && !l.Contorno.Vazio)
            {
                var p = Montar(l.Contorno);
                using (var gp = Caminho(l.Contorno, p))
                {
                    using (var b = new SolidBrush(l.Cor)) g.FillPath(b, gp);
                    using (var pen = new Pen(Color.FromArgb(40, 40, 40), 2f)) g.DrawPath(pen, gp);
                }
            }
            else
                g.DrawString("Contorno indisponível (sem código IBGE ou sem conexão com o IBGE).", normal, Brushes.DimGray, 10, 48);
            var texto = l.Nome + (Titulo.Length > 0 ? "  -  " + Titulo : "") + (string.IsNullOrEmpty(l.Rotulo) ? "" : "\r\n" + l.Rotulo) +
                        (string.IsNullOrEmpty(l.Dica) ? "" : "\r\n" + l.Dica);
            var area = new RectangleF(10, Height - 34 - 90, Math.Min(Width - 20, 520), 90);
            using (var fundo = new SolidBrush(Color.FromArgb(225, 255, 255, 255))) g.FillRectangle(fundo, area);
            g.DrawString(texto, normal, Brushes.Black, area);
        }

        void PintarBotaoVoltar(Graphics g, Font f)
        {
            using (var b = new SolidBrush(sobreVoltar ? Color.FromArgb(230, 238, 250) : Color.White))
            using (var pen = new Pen(Color.Gray))
            {
                g.FillRectangle(b, botaoVoltar); g.DrawRectangle(pen, botaoVoltar);
            }
            g.DrawString(RotuloVoltar, f, Brushes.Black, botaoVoltar.X + 8, botaoVoltar.Y + 4);
        }

        void PintarLegenda(Graphics g, Font f)
        {
            float x = 10, y = Height - 24;
            foreach (var l in Legenda)
            {
                using (var b = new SolidBrush(l.Item1)) g.FillRectangle(b, x, y + 2, 13, 13);
                g.DrawString(l.Item2, f, Brushes.Black, x + 17, y);
                x += 28 + g.MeasureString(l.Item2, f).Width;
            }
        }

        LocalMapa Em(Point pt)
        {
            if (Focado != null || Estado == null || Estado.Vazio) return null;
            var p = Montar(Estado);
            LocalMapa melhor = null; double dmin = double.MaxValue;
            foreach (var l in Locais)
            {
                var m = Marcador(l, p);
                if (m == null) continue;
                double d = Math.Sqrt(Math.Pow(pt.X - m.Value.X, 2) + Math.Pow(pt.Y - m.Value.Y, 2));
                bool dentro = false;
                if (d > 13) using (var gp = Caminho(l.Contorno, p)) dentro = gp.IsVisible(pt);
                if ((d <= 13 || dentro) && d < dmin) { melhor = l; dmin = d; }
            }
            return melhor;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool v = botaoVoltar.Contains(e.Location);
            var l = Em(e.Location);
            if (v != sobreVoltar || l != sobre)
            {
                sobreVoltar = v; sobre = l;
                Cursor = v || l != null ? Cursors.Hand : Cursors.Default;
                dica.SetToolTip(this, l == null ? "" : l.Nome + (string.IsNullOrEmpty(l.Dica) ? "" : "\r\n" + l.Dica));
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (sobre != null || sobreVoltar) { sobre = null; sobreVoltar = false; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right || botaoVoltar.Contains(e.Location)) { if (Voltar != null) Voltar(); return; }
            var l = Em(e.Location);
            if (l != null && LocalClicado != null) LocalClicado(l);
        }
    }
}
