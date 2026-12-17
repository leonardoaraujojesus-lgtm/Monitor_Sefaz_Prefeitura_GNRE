using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PainelSefaz
{
    // O que muda entre as abas que seguem este padrão (NFS-e, GNRE): nome, arquivos, cadastro padrão e textos.
    class Modulo
    {
        public string Nome;                 // título das mensagens ("NFS-e", "GNRE")
        public string ArquivoCadastro;      // em %LOCALAPPDATA%\PainelSefaz
        public string ArquivoHistorico;
        public Func<Cadastro> Padrao;
        public string TituloNovo;           // título da janela "Adicionar"
        public string[] Tipos;
        public string TipoNovo;
        public bool Aprofundar;             // clique no estado abre o mapa ampliado com os municípios
        public bool ConsultaConfigUf;       // oferece a consulta de configuração da UF (GNRE) e o estado "Não aderente"

        public static readonly Modulo Nfse = new Modulo
        {
            Nome = "NFS-e", ArquivoCadastro = "nfse_cadastro.json", ArquivoHistorico = "historico_nfse.csv", Padrao = Cadastro.Padrao,
            TituloNovo = "Adicionar município", Tipos = new[] { Cadastro.TipoCapital, Cadastro.TipoMunicipio, Cadastro.TipoNacional },
            TipoNovo = Cadastro.TipoMunicipio, Aprofundar = true
        };

        public static readonly Modulo Gnre = new Modulo
        {
            Nome = "GNRE", ArquivoCadastro = "gnre_cadastro.json", ArquivoHistorico = "historico_gnre.csv", Padrao = Cadastro.PadraoGnre,
            TituloNovo = "Adicionar URL de GNRE", Tipos = new[] { Cadastro.TipoNacional, Cadastro.TipoEstadual },
            TipoNovo = Cadastro.TipoEstadual, ConsultaConfigUf = true
        };
    }

    // Aba de monitoramento de URLs (NFS-e ou GNRE): ambiente nacional, capitais/UFs e locais adicionados pelo usuário.
    class NfseAba : UserControl
    {
        const int IntervaloMinimo = 180; // segundos entre rodadas do mesmo ambiente
        const int LimiteLento = 3000;    // ms

        readonly string pasta, arqCadastro;
        readonly Modulo m;
        readonly Func<X509Certificate2> obterCert;   // pede o certificado escolhido no topo da janela (já validado)
        Cadastro cad;

        readonly ComboBox ambiente = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        readonly NumericUpDown intervalo = new NumericUpDown { Minimum = IntervaloMinimo / 60, Maximum = 120, Value = 5, Width = 55 };
        readonly Button consultar = new Button { Text = "Consultar", AutoSize = true };
        readonly Button monitorar = new Button { Text = "Iniciar monitoramento", AutoSize = true };
        readonly Button adicionar = new Button { Text = "Adicionar", AutoSize = true };
        readonly Button editar = new Button { Text = "Editar", AutoSize = true };
        readonly Button remover = new Button { Text = "Remover", AutoSize = true };
        readonly Button testar = new Button { Text = "Testar selecionado", AutoSize = true };
        readonly Button abrirCadastro = new Button { Text = "Abrir cadastro", AutoSize = true };
        readonly Button recarregar = new Button { Text = "Recarregar", AutoSize = true };
        readonly Button exportar = new Button { Text = "Exportar", AutoSize = true };
        readonly Label contagem = new Label { AutoSize = true, Margin = new Padding(8, 7, 2, 0) };
        readonly Label resumo = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
        readonly MapaControl mapa = new MapaControl { Dock = DockStyle.Fill, LegendaContingencia = false };
        readonly DataGridView grade = new DataGridView();
        readonly MapaRegiaoControl regiao = new MapaRegiaoControl { Dock = DockStyle.Fill, Visible = false };
        readonly HashSet<string> baixando = new HashSet<string>();
        string ufAtual;
        readonly TextBox detalhe = new TextBox { Dock = DockStyle.Bottom, Multiline = true, ReadOnly = true, Height = 150, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
        readonly SplitContainer divisao = new SplitContainer { Dock = DockStyle.Fill };
        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = 1000 };

        readonly Dictionary<string, ResNfse>[] res = { new Dictionary<string, ResNfse>(), new Dictionary<string, ResNfse>() };
        readonly DateTime[] ultima = { DateTime.MinValue, DateTime.MinValue };
        readonly bool[] rodando = { false, false };
        DateTime proxima;
        int ambMonitorado;              // 0 = monitoramento parado
        X509Certificate2 certMonitorado;
        bool divisaoAjustada;

        int Amb { get { return ambiente.SelectedIndex + 1; } }

        public NfseAba(string pasta, Func<X509Certificate2> obterCert) : this(pasta, obterCert, Modulo.Nfse) { }

        public NfseAba(string pasta, Func<X509Certificate2> obterCert, Modulo modulo)
        {
            this.pasta = pasta;
            this.obterCert = obterCert;
            m = modulo;
            arqCadastro = Path.Combine(pasta, m.ArquivoCadastro);

            var barra = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
            Func<string, Label> rot = t => new Label { Text = t, AutoSize = true, Margin = new Padding(8, 7, 2, 0) };
            ambiente.Items.AddRange(new object[] { "Produção", "Homologação" });
            ambiente.SelectedIndex = 0;
            barra.Controls.AddRange(new Control[] { rot("Ambiente"), ambiente, consultar, rot("Intervalo (min)"), intervalo, monitorar, contagem });
            var barra2 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 0, 6, 4) };
            barra2.Controls.AddRange(new Control[] { adicionar, editar, remover, testar, abrirCadastro, recarregar, exportar });

            grade.Dock = DockStyle.Fill;
            grade.ReadOnly = true;
            grade.AllowUserToAddRows = false;
            grade.AllowUserToResizeRows = false;
            grade.RowHeadersVisible = false;
            grade.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grade.MultiSelect = false;
            grade.BackgroundColor = Color.White;
            grade.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            var colunas = new[] { "#", "Local", "UF", "Tipo", "Provedor", "Estado", "ms", "Desde", "HTTP" };
            var pesos = new[] { 28, 110, 30, 62, 80, 70, 44, 58, 40 };
            for (int i = 0; i < colunas.Length; i++)
            {
                var c = grade.Columns[grade.Columns.Add("c" + i, colunas[i])];
                c.FillWeight = pesos[i];
                if (i == 0 || i == 6 || i == 8) c.ValueType = typeof(long);
            }

            divisao.Panel1.Controls.Add(mapa);
            divisao.Panel1.Controls.Add(regiao);
            divisao.Panel2.Controls.Add(grade);
            divisao.Panel2.Controls.Add(detalhe);
            Controls.Add(divisao);
            Controls.Add(barra2);
            Controls.Add(barra);
            Controls.Add(resumo);

            mapa.Legenda = new[] {
                Tuple.Create(Cores.Ok, "No ar"), Tuple.Create(Cores.Lento, "Lento"), Tuple.Create(Cores.Protegido, "Protegido"),
                Tuple.Create(Cores.Verificar, "Verificar"), Tuple.Create(Cores.Falha, "Fora do ar"), Tuple.Create(Cores.Vazio, "Sem consulta") };
            if (m.ConsultaConfigUf)
                mapa.Legenda = mapa.Legenda.Concat(new[] { Tuple.Create(Cores.NaoAderente, "UF fora da GNRE") }).ToArray();
            mapa.Cor = uf => CorDe(EstadoDaUf(uf));
            mapa.Rotulo = uf => { var r = ResumoDaUf(uf); return r == null ? "" : r.Ms + " ms"; };
            mapa.Dica = uf =>
            {
                var l = cad == null ? new List<Alvo>() : cad.Alvos.Where(a => a.Ativo && a.Uf == uf).ToList();
                return l.Count == 0 ? uf + " - nenhum local cadastrado"
                    : string.Join("\r\n", l.Select(a => uf + " - " + a.Nome + ": " + Linha(Res(a), cad.Url(a, Amb))));
            };
            mapa.EstadoClicado += uf =>
            {
                foreach (DataGridViewRow l in grade.Rows)
                    if ((string)l.Cells[2].Value == uf) { grade.CurrentCell = l.Cells[1]; break; }
                if (m.Aprofundar) EntrarNoEstado(uf);
            };
            regiao.Legenda = mapa.Legenda;
            regiao.LocalClicado += l =>
            {
                regiao.Focado = l;
                foreach (DataGridViewRow r in grade.Rows) if ((string)r.Tag == l.Id) { grade.CurrentCell = r.Cells[1]; break; }
                regiao.Invalidate();
            };
            regiao.Voltar += () =>
            {
                if (regiao.Focado != null) { regiao.Focado = null; regiao.Invalidate(); }
                else { regiao.Visible = false; mapa.Visible = true; ufAtual = null; }
            };

            grade.CurrentCellChanged += (s, e) => MostrarDetalhe();
            grade.Sorted += (s, e) => Atualizar();
            grade.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Editar(); };
            ambiente.SelectedIndexChanged += (s, e) => Atualizar();
            consultar.Click += (s, e) => ConsultarAgora();
            monitorar.Click += (s, e) => AlternarMonitoramento();
            adicionar.Click += (s, e) => Adicionar();
            editar.Click += (s, e) => Editar();
            remover.Click += (s, e) => Remover();
            testar.Click += (s, e) => TestarSelecionado();
            abrirCadastro.Click += (s, e) => AbrirCadastro();
            recarregar.Click += (s, e) => { CarregarCadastro(); };
            exportar.Click += (s, e) => Exportar();
            relogio.Tick += (s, e) => Monitorar();
            SizeChanged += (s, e) => AjustarDivisao();
            VisibleChanged += (s, e) => AjustarDivisao();
            relogio.Start();
            CarregarCadastro();
        }

        void AjustarDivisao()
        {
            if (divisaoAjustada || divisao.Width < 300) return;
            divisao.SplitterDistance = (int)(divisao.Width * 0.49);
            divisaoAjustada = true;
        }

        // ---------- cadastro ----------

        void CarregarCadastro()
        {
            string erro = null;
            Cadastro c = null;
            if (File.Exists(arqCadastro)) c = Cadastro.Carregar(arqCadastro, out erro);
            if (c != null && c.Completar(m.Padrao()))
            {
                try { c.Salvar(arqCadastro); } catch (IOException e) { erro = "Não foi possível gravar o cadastro atualizado: " + e.Message; }
            }
            if (c == null)
            {
                c = m.Padrao();
                // Arquivo com erro nunca é sobrescrito: o usuário corrige o JSON e recarrega.
                if (erro == null) { try { c.Salvar(arqCadastro); } catch (IOException e) { erro = "Não foi possível gravar o cadastro: " + e.Message; } }
            }
            cad = c;
            ReconstruirGrade();
            if (erro != null) resumo.Text = "Cadastro com erro, usando o padrão em memória (o arquivo não foi alterado): " + erro;
        }

        void SalvarCadastro()
        {
            try { cad.Salvar(arqCadastro); }
            catch (Exception e) { MessageBox.Show(this, "Não foi possível gravar o cadastro:\r\n" + e.Message, m.Nome); }
        }

        void AbrirCadastro()
        {
            try { Process.Start(Seguranca.BlocoDeNotas, "\"" + arqCadastro + "\""); }
            catch (Exception e) { MessageBox.Show(this, e.Message, m.Nome); }
        }

        void ReconstruirGrade()
        {
            var selecionado = AlvoSelecionado();
            grade.Rows.Clear();
            int n = 1;
            foreach (var a in cad.Alvos)
            {
                int i = grade.Rows.Add((long)n++, a.Nome, a.Uf, a.Tipo, a.Provedor, "", null, "", null);
                grade.Rows[i].Tag = a.Id;
            }
            if (selecionado != null)
                foreach (DataGridViewRow l in grade.Rows) if ((string)l.Tag == selecionado.Id) { grade.CurrentCell = l.Cells[1]; break; }
            Atualizar();
        }

        Alvo AlvoSelecionado()
        {
            var l = grade.CurrentRow;
            return l == null || cad == null ? null : cad.Alvos.FirstOrDefault(a => a.Id == (string)l.Tag);
        }

        void Adicionar()
        {
            var novo = EditarAlvo(new Alvo { Id = Guid.NewGuid().ToString("N"), Tipo = m.TipoNovo, Ativo = true }, true);
            if (novo == null) return;
            cad.Alvos.Add(novo);
            SalvarCadastro();
            ReconstruirGrade();
        }

        void Editar()
        {
            var atual = AlvoSelecionado();
            if (atual == null) return;
            var editado = EditarAlvo(atual.Copia(), false);
            if (editado == null) return;
            cad.Alvos[cad.Alvos.IndexOf(atual)] = editado;
            res[0].Remove(atual.Id); res[1].Remove(atual.Id);
            SalvarCadastro();
            ReconstruirGrade();
        }

        void Remover()
        {
            var a = AlvoSelecionado();
            if (a == null) return;
            if (MessageBox.Show(this, "Remover \"" + a.Nome + "\" do cadastro?", m.Nome, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            cad.Alvos.Remove(a);
            res[0].Remove(a.Id); res[1].Remove(a.Id);
            SalvarCadastro();
            ReconstruirGrade();
        }

        // Janela de cadastro de um local. Devolve null se cancelada.
        Alvo EditarAlvo(Alvo a, bool novo)
        {
            using (var f = new Form { Text = novo ? m.TituloNovo : "Editar local", ClientSize = new Size(600, 560), FormBorderStyle = FormBorderStyle.FixedDialog,
                                      StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Font = Font })
            {
                int y = 12;
                Func<string, Control, Control> linha = (rotulo, c) =>
                {
                    f.Controls.Add(new Label { Text = rotulo, Left = 12, Top = y + 3, Width = 130 });
                    c.Left = 148; c.Top = y; c.Width = 440;
                    f.Controls.Add(c);
                    y += 30;
                    return c;
                };
                var nome = (TextBox)linha("Nome", new TextBox { Text = a.Nome });
                var uf = (ComboBox)linha("UF", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
                uf.Items.Add("BR"); uf.Items.AddRange(Sefaz.CUf.Keys.Cast<object>().ToArray());
                uf.SelectedItem = string.IsNullOrEmpty(a.Uf) ? null : a.Uf;
                var ibge = (TextBox)linha("Código IBGE", new TextBox { Text = a.Ibge });
                var tipo = (ComboBox)linha("Tipo", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
                tipo.Items.AddRange(m.Tipos.Cast<object>().ToArray());
                if (a.Tipo != null && !tipo.Items.Contains(a.Tipo)) tipo.Items.Add(a.Tipo);
                tipo.SelectedItem = a.Tipo ?? m.TipoNovo;
                var prov = (ComboBox)linha("Provedor", new ComboBox { DropDownStyle = ComboBoxStyle.DropDown });
                prov.Items.AddRange(cad.Provedores.Select(p => (object)p.Nome).ToArray());
                prov.Text = a.Provedor;
                var slug = (TextBox)linha("Identificador na URL", new TextBox { Text = a.Slug });
                var urlP = (TextBox)linha("URL de produção", new TextBox { Text = a.UrlProd });
                var urlH = (TextBox)linha("URL de homologação", new TextBox { Text = a.UrlHom });
                var crit = (ComboBox)linha("Critério de \"no ar\"", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
                crit.Items.AddRange(new object[] { "Herdar do provedor", "WSDL válido", "Qualquer resposta HTTP" });
                crit.SelectedIndex = a.Criterio == "wsdl" ? 1 : a.Criterio == "http" ? 2 : 0;
                ComboBox consulta = null;
                if (m.ConsultaConfigUf || !string.IsNullOrEmpty(a.Consulta))
                {
                    consulta = (ComboBox)linha("Tipo de consulta", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
                    consulta.Items.AddRange(new object[] { "GET na URL", "GNRE: configuração da UF (SOAP)" });
                    consulta.SelectedIndex = a.Consulta == Alvo.ConsultaGnreConfigUf ? 1 : 0;
                }
                var obs = (TextBox)linha("Observações", new TextBox { Text = a.Obs, Multiline = true, Height = 54, ScrollBars = ScrollBars.Vertical });
                y += 26;
                var ativo = (CheckBox)linha("", new CheckBox { Text = "Monitorar este local", Checked = a.Ativo });
                var efetiva = new Label { Left = 12, Top = y + 2, Width = 576, Height = 56, ForeColor = Color.DimGray };
                f.Controls.Add(efetiva);
                y += 62;
                var teste = new Label { Left = 12, Top = y, Width = 576, Height = 70 };
                f.Controls.Add(teste);
                y += 78;

                Func<Alvo> montar = () => new Alvo
                {
                    Id = a.Id, Nome = nome.Text.Trim(), Uf = (string)uf.SelectedItem, Ibge = ibge.Text.Trim(), Tipo = (string)tipo.SelectedItem,
                    Provedor = prov.Text.Trim(), Slug = slug.Text.Trim(), UrlProd = urlP.Text.Trim(), UrlHom = urlH.Text.Trim(),
                    Criterio = crit.SelectedIndex == 1 ? "wsdl" : crit.SelectedIndex == 2 ? "http" : "", Obs = obs.Text.Trim(), Ativo = ativo.Checked,
                    Consulta = consulta != null && consulta.SelectedIndex == 1 ? Alvo.ConsultaGnreConfigUf : null
                };
                Action atualizar = () =>
                {
                    var t = montar();
                    efetiva.Text = "URL efetiva (produção): " + (cad.Url(t, 1) ?? "(falta URL ou identificador)") +
                                   "\r\nURL efetiva (homologação): " + (cad.Url(t, 2) ?? "(falta URL ou identificador)") +
                                   "\r\nCritério aplicado: " + (t.Consulta == Alvo.ConsultaGnreConfigUf ? "situação da UF na consulta GnreConfigUF"
                                       : cad.CriterioDe(t) == "wsdl" ? "WSDL válido" : "qualquer resposta HTTP");
                };
                foreach (var c in new Control[] { prov, slug, urlP, urlH }) c.TextChanged += (s, e) => atualizar();
                crit.SelectedIndexChanged += (s, e) => atualizar();
                if (consulta != null) consulta.SelectedIndexChanged += (s, e) => atualizar();
                atualizar();

                // Os botões ficam abaixo de todo o conteúdo (antes, o rótulo do teste cobria a área dos botões e engolia os cliques).
                var ok = new Button { Text = "OK", Left = 12, Top = y, Width = 80, Height = 28 };
                var cancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Left = 98, Top = y, Width = 80, Height = 28 };
                var provar = new Button { Text = "Testar URL", Left = 488, Top = y, Width = 100, Height = 28 };
                f.Controls.AddRange(new Control[] { ok, cancelar, provar });
                foreach (var b in new[] { ok, cancelar, provar }) b.BringToFront();
                f.ClientSize = new Size(600, y + 40);
                f.CancelButton = cancelar;

                ok.Click += (s, e) =>
                {
                    var t = montar();
                    string erro = null;
                    if (t.Nome.Length == 0) erro = "Informe o nome.";
                    else if (t.Tipo == null) erro = "Escolha o tipo.";
                    else if (t.Consulta == Alvo.ConsultaGnreConfigUf && (t.Uf == null || t.Uf == "BR")) erro = "A consulta de configuração da UF precisa de uma UF (não BR).";
                    else if (t.Uf == null) erro = "Escolha a UF.";
                    else if (t.Slug.Length > 0 && !Seguranca.Slug(t.Slug)) erro = "O identificador na URL aceita só letras, números, ponto, hífen e sublinhado.";
                    else if (t.Ibge.Length > 0 && (t.Ibge.Length != 7 || !t.Ibge.All(char.IsDigit))) erro = "O código IBGE tem 7 dígitos.";
                    else if (t.UrlProd.Length > 0 && Cadastro.ValidarUrl(t.UrlProd) != null) erro = "URL de produção: " + Cadastro.ValidarUrl(t.UrlProd);
                    else if (t.UrlHom.Length > 0 && Cadastro.ValidarUrl(t.UrlHom) != null) erro = "URL de homologação: " + Cadastro.ValidarUrl(t.UrlHom);
                    if (erro != null) { MessageBox.Show(f, erro, f.Text); return; }
                    foreach (var u in new[] { cad.Url(t, 1), cad.Url(t, 2) }) ConfirmarServidor(f, u);
                    f.DialogResult = DialogResult.OK;
                };
                provar.Click += async (s, e) =>
                {
                    var t = montar();
                    var url = cad.Url(t, Amb);
                    if (url == null || Cadastro.ValidarUrl(url) != null) { teste.Text = "Sem URL válida para o ambiente " + ambiente.Text + "."; return; }
                    var cert = obterCert();
                    if (cert == null) return;
                    ConfirmarServidor(f, url);
                    provar.Enabled = false; teste.Text = "Consultando...";
                    var criterio = cad.CriterioDe(t);
                    var hosts = cad.HostsAutorizados.ToList();
                    try
                    {
                        int ambTeste = Amb;
                        var r = await Task.Run(() => Sondar(t, url, criterio, ambTeste, cert, hosts));
                        if (!f.IsDisposed) teste.Text = Texto(r) + " - " + r.Ms + " ms\r\n" + r.Detalhe;
                    }
                    catch (Exception ex) { if (!f.IsDisposed) teste.Text = "Erro no teste: " + ex.Message; }
                    finally { if (!f.IsDisposed) provar.Enabled = true; }
                };

                return f.ShowDialog(this) == DialogResult.OK ? montar() : null;
            }
        }

        // ---------- consultas ----------

        // GET na URL ou, para a GNRE, a consulta de configuração da UF.
        // O certificado A1 só é apresentado em HTTPS e a servidor confiável (governo, cadastro padrão ou autorizado pelo usuário).
        static ResNfse Sondar(Alvo a, string url, string criterio, int amb, X509Certificate2 cert, IEnumerable<string> hostsAutorizados)
        {
            Uri u; string erro;
            bool valida = Seguranca.UrlAceitavel(url, out u, out erro);
            bool enviar = valida && Seguranca.EnviarCertificado(u, hostsAutorizados);
            var usar = enviar ? cert : null;
            var r = a.Consulta == Alvo.ConsultaGnreConfigUf
                ? Sonda.ConsultarConfigUf(url, a.Uf, amb, usar, LimiteLento)
                : Sonda.Consultar(url, criterio, usar, LimiteLento);
            if (valida && !enviar && cert != null)
                r.Detalhe += u.Scheme != Uri.UriSchemeHttps ? " (Certificado não enviado: a URL não é HTTPS.)"
                    : " (Certificado não enviado: servidor " + u.Host + " não autorizado. Use Editar > OK para autorizar.)";
            return r;
        }

        // Servidor fora do governo e do cadastro padrão: pergunta uma vez se o certificado A1 pode ser apresentado a ele.
        void ConfirmarServidor(IWin32Window dono, string url)
        {
            Uri u; string erro;
            if (url == null || !Seguranca.UrlAceitavel(url, out u, out erro) || u.Scheme != Uri.UriSchemeHttps) return;
            if (Seguranca.HostConfiavel(u.Host, cad.HostsAutorizados)) return;
            var resp = MessageBox.Show(dono, "O servidor " + u.Host + " não é de órgão de governo (.gov.br) nem está no cadastro padrão.\r\n\r\n" +
                "Apresentar o certificado A1 a esse servidor nas consultas? O servidor fica sabendo a razão social e o CNPJ do certificado " +
                "(a chave privada nunca sai do computador).\r\n\r\nSe responder Não, o endereço é consultado sem certificado.",
                m.Nome, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (resp == DialogResult.Yes) cad.HostsAutorizados.Add(u.Host.ToLowerInvariant());
        }

        void ConsultarAgora()
        {
            var cert = obterCert();
            if (cert != null) Iniciar(Amb, cert, false);
        }

        void AlternarMonitoramento()
        {
            if (ambMonitorado != 0)
            {
                ambMonitorado = 0;
                certMonitorado = null;
                monitorar.Text = "Iniciar monitoramento";
                contagem.Text = "";
            }
            else
            {
                certMonitorado = obterCert();
                if (certMonitorado == null) return;
                ambMonitorado = Amb;
                proxima = DateTime.Now;
                monitorar.Text = "Parar monitoramento";
                Monitorar();
            }
            ambiente.Enabled = intervalo.Enabled = ambMonitorado == 0;
        }

        void Monitorar()
        {
            if (ambMonitorado == 0) return;
            int i = ambMonitorado - 1;
            var liberada = ultima[i] == DateTime.MinValue ? proxima : ultima[i].AddSeconds(IntervaloMinimo);
            var quando = liberada > proxima ? liberada : proxima;
            if (!rodando[i] && DateTime.Now >= quando)
            {
                Iniciar(ambMonitorado, certMonitorado, true);
                proxima = DateTime.Now.AddMinutes((double)intervalo.Value);
                quando = proxima;
            }
            var falta = quando - DateTime.Now;
            if (falta < TimeSpan.Zero) falta = TimeSpan.Zero;
            contagem.Text = "Monitorando " + ambiente.Items[i] + ": " +
                (rodando[i] ? "consultando" : "próxima em " + (int)falta.TotalMinutes + ":" + falta.Seconds.ToString("00"));
        }

        async void Iniciar(int amb, X509Certificate2 cert, bool automatico)
        {
            int i = amb - 1;
            if (rodando[i]) return;
            var falta = IntervaloMinimo - (DateTime.Now - ultima[i]).TotalSeconds;
            if (falta > 0)
            {
                if (!automatico) MessageBox.Show(this, "Aguarde " + (int)Math.Ceiling(falta) + " s: o intervalo mínimo entre rodadas é de 3 minutos.", m.Nome);
                return;
            }
            var hosts = cad.HostsAutorizados.ToList();
            var fila = cad.Alvos.Where(a => a.Ativo)
                .Select(a => new { Alvo = a, Url = cad.Url(a, amb), Criterio = cad.CriterioDe(a) })
                .Where(x => x.Url != null && Cadastro.ValidarUrl(x.Url) == null).ToList();
            if (fila.Count == 0)
            {
                if (!automatico) MessageBox.Show(this, "Nenhum local ativo tem URL para este ambiente. Use Editar para informar a URL ou o identificador do local.", m.Nome);
                return;
            }
            rodando[i] = true; ultima[i] = DateTime.Now; Atualizar();
            try
            {
                // Em série dentro do mesmo servidor (1 s entre chamadas), em paralelo entre servidores.
                var tarefas = fila.GroupBy(x => new Uri(x.Url).Host).Select(grupo => Task.Factory.StartNew(() =>
                {
                    foreach (var x in grupo)
                    {
                        var r = Sondar(x.Alvo, x.Url, x.Criterio, amb, cert, hosts);
                        if (IsDisposed) return;
                        var id = x.Alvo.Id; var nome = x.Alvo.Nome;
                        BeginInvoke((Action)(() => Registrar(amb, id, nome, r)));
                        Thread.Sleep(1000);
                    }
                }, TaskCreationOptions.LongRunning)).ToArray();
                await Task.WhenAll(tarefas);
            }
            catch (Exception e) { if (!IsDisposed) MessageBox.Show(this, e.Message, m.Nome); }
            finally { rodando[i] = false; if (!IsDisposed) Atualizar(); }
        }

        async void TestarSelecionado()
        {
            var a = AlvoSelecionado();
            if (a == null) return;
            int amb = Amb;
            var url = cad.Url(a, amb);
            if (url == null || Cadastro.ValidarUrl(url) != null) { MessageBox.Show(this, "Este local não tem URL válida para o ambiente " + ambiente.Text + ".", m.Nome); return; }
            var cert = obterCert();
            if (cert == null) return;
            testar.Enabled = false;
            try
            {
                var criterio = cad.CriterioDe(a);
                var hosts = cad.HostsAutorizados.ToList();
                var r = await Task.Run(() => Sondar(a, url, criterio, amb, cert, hosts));
                if (!IsDisposed) Registrar(amb, a.Id, a.Nome, r);
            }
            finally { if (!IsDisposed) testar.Enabled = true; }
        }

        void Registrar(int amb, string id, string nome, ResNfse r)
        {
            ResNfse ant;
            r.Desde = res[amb - 1].TryGetValue(id, out ant) && ant.Estado == r.Estado ? ant.Desde : r.Em;
            res[amb - 1][id] = r;
            try
            {
                var arq = Path.Combine(pasta, m.ArquivoHistorico);
                if (!File.Exists(arq)) File.WriteAllText(arq, "data_hora;ambiente;local;estado;http;ms;url;detalhe\r\n", Encoding.UTF8);
                File.AppendAllText(arq, string.Join(";", r.Em.ToString("s"), amb, Limpar(nome), r.Estado, r.Http, r.Ms, Limpar(r.Url), Limpar(r.Detalhe)) + "\r\n", Encoding.UTF8);
            }
            catch (IOException) { } // arquivo aberto no Excel: o painel continua
            Atualizar();
        }

        static string Limpar(string s) { return Seguranca.CampoCsv(s); }

        // ---------- apresentação ----------

        ResNfse Res(Alvo a) { ResNfse r; res[Amb - 1].TryGetValue(a.Id, out r); return r; }

        // Cor do estado no mapa: a capital manda; sem capital consultada, vale o pior dos demais locais da UF.
        ResNfse ResumoDaUf(string uf)
        {
            if (cad == null) return null;
            var locais = cad.Alvos.Where(a => a.Ativo && a.Uf == uf).ToList();
            var cap = locais.Where(a => a.Tipo == Cadastro.TipoCapital).Select(Res).FirstOrDefault(r => r != null);
            if (cap != null) return cap;
            // GNRE: cada UF tem a própria consulta; "fora da GNRE" pesa menos que o sistema estadual da UF (ex.: DARE-SP).
            return locais.Select(Res).Where(r => r != null).OrderByDescending(r => Gravidade(r.Estado)).FirstOrDefault();
        }

        Estado? EstadoDaUf(string uf) { var r = ResumoDaUf(uf); return r == null ? (Estado?)null : r.Estado; }

        static int Gravidade(Estado e)
        {
            switch (e) { case Estado.ForaDoAr: return 4; case Estado.Verificar: return 3; case Estado.Lento: return 2; case Estado.NoAr: return 1; default: return 0; }
        }

        static Color CorDe(Estado? e)
        {
            if (e == null) return Cores.Vazio;
            switch (e.Value)
            {
                case Estado.NoAr: return Cores.Ok;
                case Estado.Lento: return Cores.Lento;
                case Estado.Protegido: return Cores.Protegido;
                case Estado.Verificar: return Cores.Verificar;
                case Estado.NaoAderente: return Cores.NaoAderente;
                default: return Cores.Falha;
            }
        }

        static string Texto(ResNfse r)
        {
            switch (r.Estado)
            {
                case Estado.NoAr: return "No ar";
                case Estado.Lento: return "Lento";
                case Estado.Protegido: return "Protegido";
                case Estado.Verificar: return "Verificar";
                case Estado.NaoAderente: return "Fora da GNRE";
                default: return "Fora do ar";
            }
        }

        static string Linha(ResNfse r, string url)
        {
            if (url == null) return "sem URL cadastrada";
            return r == null ? "não consultado" : Texto(r) + " (" + r.Ms + " ms, " + r.Em.ToString("HH:mm:ss") + ") " + r.Detalhe;
        }

        void Atualizar()
        {
            if (cad == null) return;
            foreach (DataGridViewRow l in grade.Rows)
            {
                var a = cad.Alvos.FirstOrDefault(x => x.Id == (string)l.Tag);
                if (a == null) continue;
                var url = cad.Url(a, Amb);
                var r = Res(a);
                l.Cells[1].Value = a.Nome; l.Cells[2].Value = a.Uf; l.Cells[3].Value = a.Tipo; l.Cells[4].Value = a.Provedor;
                if (!a.Ativo) { l.Cells[5].Value = "Inativo"; l.Cells[5].Style.BackColor = Color.White; }
                else if (url == null) { l.Cells[5].Value = "Sem URL"; l.Cells[5].Style.BackColor = Color.White; }
                else if (r == null) { l.Cells[5].Value = ""; l.Cells[5].Style.BackColor = Color.White; }
                else { l.Cells[5].Value = Texto(r); l.Cells[5].Style.BackColor = CorDe(r.Estado); }
                l.Cells[6].Value = r == null ? (object)null : r.Ms;
                l.Cells[7].Value = r == null ? "" : r.Desde.ToString("HH:mm:ss");
                l.Cells[8].Value = r == null || r.Http == 0 ? (object)null : (long)r.Http;
                l.Cells[5].ToolTipText = !a.Ativo ? "Local desativado no cadastro." : url == null ? "Informe a URL (Editar) ou o identificador do local para o modelo do provedor." : Linha(r, url);
            }
            var todos = cad.Alvos.Where(a => a.Ativo).ToList();
            var rs = todos.Select(Res).Where(r => r != null).ToList();
            resumo.Text = ambiente.Text + (rodando[Amb - 1] ? "  |  consultando..." : "") + "  |  locais ativos: " + todos.Count +
                "  |  sem URL: " + todos.Count(a => cad.Url(a, Amb) == null) +
                "  |  no ar: " + rs.Count(r => r.Estado == Estado.NoAr) + "  |  lentos: " + rs.Count(r => r.Estado == Estado.Lento) +
                "  |  protegidos: " + rs.Count(r => r.Estado == Estado.Protegido) + "  |  verificar: " + rs.Count(r => r.Estado == Estado.Verificar) +
                "  |  fora do ar: " + rs.Count(r => r.Estado == Estado.ForaDoAr) +
                (m.ConsultaConfigUf ? "  |  UFs fora da GNRE: " + rs.Count(r => r.Estado == Estado.NaoAderente) : "") +
                (ultima[Amb - 1] == DateTime.MinValue ? "" : "  |  última rodada: " + ultima[Amb - 1].ToString("HH:mm:ss"));
            MostrarDetalhe();
            mapa.Invalidate();
            if (regiao.Visible) ReconstruirRegiao();
        }

        static readonly Dictionary<string, string> NomesUf = new Dictionary<string, string> {
            {"AC","Acre"},{"AL","Alagoas"},{"AP","Amapá"},{"AM","Amazonas"},{"BA","Bahia"},{"CE","Ceará"},{"DF","Distrito Federal"},{"ES","Espírito Santo"},
            {"GO","Goiás"},{"MA","Maranhão"},{"MT","Mato Grosso"},{"MS","Mato Grosso do Sul"},{"MG","Minas Gerais"},{"PA","Pará"},{"PB","Paraíba"},
            {"PR","Paraná"},{"PE","Pernambuco"},{"PI","Piauí"},{"RJ","Rio de Janeiro"},{"RN","Rio Grande do Norte"},{"RS","Rio Grande do Sul"},
            {"RO","Rondônia"},{"RR","Roraima"},{"SC","Santa Catarina"},{"SP","São Paulo"},{"SE","Sergipe"},{"TO","Tocantins"} };

        // Aprofunda o mapa: o estado ampliado, com a capital (e os municípios adicionados) destacados.
        void EntrarNoEstado(string uf)
        {
            var estado = Contorno.Estado(uf);
            if (estado == null) return;
            ufAtual = uf;
            regiao.Estado = estado;
            regiao.Focado = null;
            string nome; NomesUf.TryGetValue(uf, out nome);
            regiao.Titulo = nome ?? uf;
            mapa.Visible = false;
            regiao.Visible = true;
            regiao.BringToFront();
            ReconstruirRegiao();
        }

        void ReconstruirRegiao()
        {
            if (ufAtual == null || cad == null) return;
            var focadoId = regiao.Focado == null ? null : regiao.Focado.Id;
            regiao.Locais.Clear();
            regiao.Focado = null;
            foreach (var a in cad.Alvos.Where(x => x.Ativo && x.Uf == ufAtual && x.Tipo != Cadastro.TipoNacional))
            {
                var r = Res(a);
                var url = cad.Url(a, Amb);
                var l = new LocalMapa
                {
                    Id = a.Id, Nome = a.Nome, Capital = a.Tipo == Cadastro.TipoCapital,
                    Cor = url == null || r == null ? Cores.Vazio : CorDe(r.Estado),
                    Rotulo = url == null ? "sem URL" : r == null ? "não consultado" : Texto(r) + " - " + r.Ms + " ms",
                    Dica = "Provedor: " + (string.IsNullOrEmpty(a.Provedor) ? "a levantar" : a.Provedor) + "\r\n" + Linha(r, url)
                };
                l.Contorno = Contorno.Embutido(a.Ibge) ?? ContornosIbge.DoCache(pasta, a.Ibge);
                if (l.Contorno == null) BaixarContorno(a.Ibge);
                regiao.Locais.Add(l);
                if (a.Id == focadoId) regiao.Focado = l;
            }
            regiao.Invalidate();
        }

        // Município fora do conjunto embutido: busca o contorno no IBGE em segundo plano (uma vez; fica guardado em disco).
        void BaixarContorno(string ibge)
        {
            if (string.IsNullOrEmpty(ibge) || ContornosIbge.JaFalhou(ibge) || baixando.Contains(ibge)) return;
            baixando.Add(ibge);
            Task.Factory.StartNew(() => ContornosIbge.Baixar(pasta, ibge)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() => { baixando.Remove(ibge); if (regiao.Visible) ReconstruirRegiao(); }));
            });
        }

        void MostrarDetalhe()
        {
            var a = AlvoSelecionado();
            if (a == null) { detalhe.Text = ""; return; }
            var url = cad.Url(a, Amb);
            var texto = a.Nome + " (" + a.Uf + ")  -  provedor: " + (string.IsNullOrEmpty(a.Provedor) ? "a levantar" : a.Provedor) +
                "\r\nURL: " + (url ?? "(sem URL)") + "\r\nCritério: " + (a.Consulta == Alvo.ConsultaGnreConfigUf ? "situação da UF na consulta GnreConfigUF" : cad.CriterioDe(a) == "wsdl" ? "WSDL válido" : "qualquer resposta HTTP") +
                "\r\n" + Linha(Res(a), url) + (string.IsNullOrEmpty(a.Obs) ? "" : "\r\nObs.: " + a.Obs);
            var ra = Res(a);
            if (ra != null && !string.IsNullOrEmpty(ra.Extra)) texto += "\r\n" + ra.Extra;
            if (detalhe.Text != texto) detalhe.Text = texto;
        }

        void Exportar()
        {
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = m.Nome.Replace("-", "").ToLower() + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var linhas = new List<string> { string.Join(";", grade.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText)) };
                linhas.AddRange(grade.Rows.Cast<DataGridViewRow>().Select(l => string.Join(";", l.Cells.Cast<DataGridViewCell>().Select(c => Limpar(Convert.ToString(c.Value))))));
                try { File.WriteAllLines(d.FileName, linhas, Encoding.UTF8); }
                catch (Exception e) { MessageBox.Show(this, e.Message, m.Nome); }
            }
        }
    }
}
