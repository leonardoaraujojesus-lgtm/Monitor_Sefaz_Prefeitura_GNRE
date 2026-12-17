using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PainelSefaz
{
    class MapaControl : Control
    {
        public Func<string, Color> Cor = uf => Color.LightGray;
        public Func<string, string> Rotulo = uf => "";
        public Func<string, bool> Contingencia = uf => false;
        public Func<string, string> Dica = uf => uf;
        public event Action<string> EstadoClicado;
        public Tuple<Color, string>[] Legenda;               // null = legenda da NF-e
        public bool LegendaContingencia = true;

        readonly Dictionary<string, GraphicsPath> caminhos = new Dictionary<string, GraphicsPath>();
        readonly Dictionary<string, PointF> centros = new Dictionary<string, PointF>();
        readonly ToolTip dica = new ToolTip { InitialDelay = 100, ReshowDelay = 50, AutoPopDelay = 30000 };
        Matrix transformacao = new Matrix();
        string sobre;

        public MapaControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            foreach (var estado in Mapa.Estados)
            {
                var gp = new GraphicsPath(FillMode.Alternate);
                float[] maior = null; float area = -1;
                foreach (var pol in estado.Value)
                {
                    var pts = Enumerable.Range(0, pol.Length / 2).Select(i => new PointF(pol[2 * i], pol[2 * i + 1])).ToArray();
                    gp.AddPolygon(pts);
                    var a = Math.Abs(Area(pts));
                    if (a > area) { area = a; maior = pol; }
                }
                caminhos[estado.Key] = gp;
                centros[estado.Key] = Centro(maior);
            }
        }

        static float Area(PointF[] p)
        {
            float s = 0;
            for (int i = 0; i < p.Length; i++) { var q = p[(i + 1) % p.Length]; s += p[i].X * q.Y - q.X * p[i].Y; }
            return s / 2;
        }

        static PointF Centro(float[] pol)
        {
            var p = Enumerable.Range(0, pol.Length / 2).Select(i => new PointF(pol[2 * i], pol[2 * i + 1])).ToArray();
            float a = Area(p), cx = 0, cy = 0;
            for (int i = 0; i < p.Length; i++)
            {
                var q = p[(i + 1) % p.Length];
                var f = p[i].X * q.Y - q.X * p[i].Y;
                cx += (p[i].X + q.X) * f; cy += (p[i].Y + q.Y) * f;
            }
            return new PointF(cx / (6 * a), cy / (6 * a));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float escala = Math.Max(0.1f, Math.Min((Width - 20) / (Mapa.Largura + 45), (Height - 50) / Mapa.Altura));
            transformacao = new Matrix();
            transformacao.Translate((Width - (Mapa.Largura + 45) * escala) / 2, 10);
            transformacao.Scale(escala, escala);

            using (var fonte = new Font("Segoe UI", Math.Max(6.5f, 8.5f * escala), FontStyle.Bold))
            using (var centro = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                foreach (var p in caminhos)
                {
                    using (var gp = (GraphicsPath)p.Value.Clone())
                    {
                        gp.Transform(transformacao);
                        using (var b = new SolidBrush(Cor(p.Key))) g.FillPath(b, gp);
                        if (Contingencia(p.Key))
                            using (var h = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(255, 140, 0), Color.Transparent))
                                g.FillPath(h, gp);
                        using (var pen = new Pen(p.Key == sobre ? Color.Black : Color.White, p.Key == sobre ? 2.5f : 1.2f))
                            g.DrawPath(pen, gp);
                    }
                }
                // Estados pequenos do litoral recebem rótulo deslocado para não se sobrepor.
                var desloc = new Dictionary<string, PointF> {
                    {"RN", new PointF(30,-8)}, {"PB", new PointF(36,0)}, {"PE", new PointF(0,0)},
                    {"AL", new PointF(30,8)}, {"SE", new PointF(24,16)}, {"ES", new PointF(28,4)}, {"RJ", new PointF(22,18)}, {"DF", new PointF(4,-2)} };
                foreach (var c in centros)
                {
                    PointF d; desloc.TryGetValue(c.Key, out d);
                    var pts = new[] { new PointF(c.Value.X + d.X, c.Value.Y + d.Y) };
                    transformacao.TransformPoints(pts);
                    var texto = c.Key;
                    var rot = Rotulo(c.Key);
                    bool pequeno = desloc.ContainsKey(c.Key) || c.Key == "PE";
                    if (rot.Length > 0 && !pequeno) texto += "\n" + rot;
                    g.DrawString(texto, fonte, Brushes.Black, pts[0], centro);
                }
            }

            var legenda = Legenda ?? new[] {
                Tuple.Create(Cores.Ok, "Em operação"), Tuple.Create(Cores.Lento, "Lento (> 2 s)"),
                Tuple.Create(Cores.Falha, "Falha / sem resposta"), Tuple.Create(Cores.Vazio, "Não consultado") };
            float x = 10, y = Height - 24;
            using (var f = new Font("Segoe UI", 8.5f))
            {
                foreach (var l in legenda)
                {
                    using (var b = new SolidBrush(l.Item1)) g.FillRectangle(b, x, y + 2, 13, 13);
                    g.DrawString(l.Item2, f, Brushes.Black, x + 17, y);
                    x += 28 + g.MeasureString(l.Item2, f).Width;
                }
                if (LegendaContingencia)
                {
                    using (var h = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(255, 140, 0), Cores.Vazio)) g.FillRectangle(h, x, y + 2, 13, 13);
                    g.DrawString("Contingência ativa", f, Brushes.Black, x + 17, y);
                }
            }
        }

        string Em(Point p)
        {
            using (var inv = transformacao.Clone())
            {
                if (!inv.IsInvertible) return null;
                inv.Invert();
                var pts = new[] { (PointF)p };
                inv.TransformPoints(pts);
                // DF fica dentro de GO: testar primeiro.
                if (caminhos["DF"].IsVisible(pts[0])) return "DF";
                return caminhos.Where(c => c.Value.IsVisible(pts[0])).Select(c => c.Key).FirstOrDefault();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var uf = Em(e.Location);
            if (uf == sobre) return;
            sobre = uf;
            Cursor = uf == null ? Cursors.Default : Cursors.Hand;
            dica.SetToolTip(this, uf == null ? "" : Dica(uf));
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            var uf = Em(e.Location);
            if (uf != null && EstadoClicado != null) EstadoClicado(uf);
        }
    }

    static class Cores
    {
        public static readonly Color Ok = Color.FromArgb(126, 204, 142);
        public static readonly Color Lento = Color.FromArgb(250, 214, 94);
        public static readonly Color Falha = Color.FromArgb(238, 118, 112);
        public static readonly Color Vazio = Color.FromArgb(218, 223, 230);
        public static readonly Color Protegido = Color.FromArgb(150, 166, 196);
        public static readonly Color Verificar = Color.FromArgb(244, 168, 96);
        public static readonly Color NaoAderente = Color.FromArgb(196, 170, 222);   // UF fora do sistema (ex.: fora da GNRE Online)
    }
}
