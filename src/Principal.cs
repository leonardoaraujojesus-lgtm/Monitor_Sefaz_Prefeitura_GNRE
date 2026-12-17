using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PainelSefaz
{
    class Principal : Form
    {
        const int IntervaloMinimo = 180; // segundos entre rodadas do mesmo ambiente
        const int LimiteLento = 2000;    // ms

        class Item
        {
            public readonly X509Certificate2 Cert;
            public readonly string Empresa, Documento;
            public readonly bool IcpBrasil;
            public string Origem = "Arquivo";
            public bool Vencido { get { return Cert.NotAfter <= DateTime.Now; } }

            public Item(X509Certificate2 cert)
            {
                Cert = cert;
                IcpBrasil = cert.Issuer.IndexOf("ICP-Brasil", StringComparison.OrdinalIgnoreCase) >= 0;
                // No padrão ICP-Brasil o nome vem como "RAZAO SOCIAL:CNPJ" (ou "NOME:CPF").
                var nome = cert.GetNameInfo(X509NameType.SimpleName, false);
                var m = Regex.Match(nome, @"^(.*):([0-9A-Z]{12}[0-9]{2}|[0-9]{11})$");
                Empresa = m.Success ? m.Groups[1].Value.Trim() : nome;
                Documento = m.Success ? Formatar(m.Groups[2].Value) : "";
            }

            public bool Cnpj { get { return Documento.Length == 18; } }

            static string Formatar(string d)
            {
                return d.Length == 14
                    ? d.Substring(0, 2) + "." + d.Substring(2, 3) + "." + d.Substring(5, 3) + "/" + d.Substring(8, 4) + "-" + d.Substring(12)
                    : d.Substring(0, 3) + "." + d.Substring(3, 3) + "." + d.Substring(6, 3) + "-" + d.Substring(9);
            }

            public override string ToString()
            {
                return Empresa + (Documento.Length > 0 ? "  -  " + Documento : "") + "  (vence " + Cert.NotAfter.ToString("dd/MM/yyyy") + ", " + Origem + ")" +
                    (Vencido ? "  VENCIDO" : "") + (Cert.HasPrivateKey ? "" : "  SEM CHAVE PRIVADA");
            }
        }

        readonly ComboBox certs = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 560, DropDownWidth = 700 };
        readonly ComboBox ambiente = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        readonly NumericUpDown intervalo = new NumericUpDown { Minimum = IntervaloMinimo / 60, Maximum = 120, Value = 5, Width = 55 };
        readonly Button monitorar = new Button { Text = "Iniciar monitoramento", AutoSize = true };
        readonly Label contagem = new Label { AutoSize = true, Margin = new Padding(8, 7, 2, 0) };
        readonly Button abrir = new Button { Text = "Abrir .pfx", AutoSize = true };
        readonly Button consultar = new Button { Text = "Consultar", AutoSize = true };
        readonly Button exportar = new Button { Text = "Exportar", AutoSize = true };
        readonly Label resumo = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
        readonly MapaControl mapa = new MapaControl { Dock = DockStyle.Fill };
        readonly DataGridView grade = new DataGridView();
        readonly TextBox detalhe = new TextBox { Dock = DockStyle.Bottom, Multiline = true, ReadOnly = true, Height = 190, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = 1000 };

        readonly Dictionary<string, Retorno>[] res = { new Dictionary<string, Retorno>(), new Dictionary<string, Retorno>() };
        readonly DateTime[] ultima = { DateTime.MinValue, DateTime.MinValue };
        readonly bool[] rodando = { false, false };
        readonly string pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PainelSefaz");
        DateTime proxima;
        int ambMonitorado;          // 0 = monitoramento parado
        Item certMonitorado;

        const string Titulo = "Painel SEFAZ - NF-e, NFS-e e GNRE";

        int Amb { get { return ambiente.SelectedIndex + 1; } }

        // Certificado escolhido no topo da janela, já com a checagem de validade e de acesso à chave privada.
        X509Certificate2 ObterCertificado()
        {
            var item = certs.SelectedItem as Item;
            if (item == null) { MessageBox.Show(this, "Selecione um certificado.", Text); return null; }
            return ChaveAcessivel(item) ? item.Cert : null;
        }

        public Principal()
        {
            Text = Titulo;
            Font = new Font("Segoe UI", 9f);
            Size = new Size(1380, 820);
            MinimumSize = new Size(1000, 650);
            StartPosition = FormStartPosition.CenterScreen;
            Directory.CreateDirectory(pasta);

            var barra = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
            Func<string, Label> rot = t => new Label { Text = t, AutoSize = true, Margin = new Padding(8, 7, 2, 0) };
            ambiente.Items.AddRange(new object[] { "Produção", "Homologação" });
            ambiente.SelectedIndex = 0;
            var barraCert = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 6, 6, 0) };
            barraCert.Controls.AddRange(new Control[] { rot("Certificado"), certs, abrir });
            barra.Controls.AddRange(new Control[] { rot("Ambiente"), ambiente, consultar, exportar, rot("Intervalo (min)"), intervalo, monitorar, contagem });

            grade.Dock = DockStyle.Fill;
            grade.ReadOnly = true;
            grade.AllowUserToAddRows = false;
            grade.AllowUserToResizeRows = false;
            grade.RowHeadersVisible = false;
            grade.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grade.MultiSelect = false;
            grade.BackgroundColor = Color.White;
            grade.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            var colunas = new[] { "#", "UF", "Autorizador", "Status", "ms", "Desde", "SVC", "Contingência", "ms SVC" };
            var pesos = new[] { 30, 34, 72, 100, 46, 62, 62, 90, 52 };
            for (int i = 0; i < colunas.Length; i++)
            {
                var c = grade.Columns[grade.Columns.Add("c" + i, colunas[i])];
                c.FillWeight = pesos[i];
                if (i == 0 || i == 4 || i == 8) c.ValueType = typeof(long);
            }
            int n = 1;
            foreach (var uf in Sefaz.CUf.Keys)
                grade.Rows.Add((long)n++, uf, Sefaz.Autorizador(uf), "", null, "", Sefaz.Svc(uf), "", null);

            var divisao = new SplitContainer { Dock = DockStyle.Fill };
            divisao.Panel1.Controls.Add(mapa);
            divisao.Panel2.Controls.Add(grade);
            divisao.Panel2.Controls.Add(detalhe);
            grade.CurrentCellChanged += (s, e) => MostrarDetalhe();
            var credito = new Label { Dock = DockStyle.Bottom, Height = 16, ForeColor = Color.Gray, Font = new Font("Segoe UI", 7f),
                Text = "Mapa: @svg-maps/brazil, Victor Cazanave, CC BY 4.0 (convertido)" };
            divisao.Panel1.Controls.Add(credito);
            var abaNfe = new TabPage("NF-e (SEFAZ)");
            abaNfe.Controls.Add(divisao);
            abaNfe.Controls.Add(barra);
            abaNfe.Controls.Add(resumo);
            var abaNfse = new TabPage("NFS-e (nacional e capitais)");
            abaNfse.Controls.Add(new NfseAba(pasta, ObterCertificado) { Dock = DockStyle.Fill });
            var abaGnre = new TabPage("GNRE");
            abaGnre.Controls.Add(new NfseAba(pasta, ObterCertificado, Modulo.Gnre) { Dock = DockStyle.Fill });
            var abas = new TabControl { Dock = DockStyle.Fill };
            abas.TabPages.Add(abaNfe);
            abas.TabPages.Add(abaNfse);
            abas.TabPages.Add(abaGnre);
            Controls.Add(abas);
            Controls.Add(barraCert);
            Load += (s, e) => { divisao.SplitterDistance = (int)(divisao.Width * 0.49); Atualizar(); CarregarCertificados(); CarregarLembrado(); };

            mapa.Cor = uf => CorDe(Obter("A:" + Sefaz.Autorizador(uf)));
            mapa.Rotulo = uf => { var r = Obter("A:" + Sefaz.Autorizador(uf)); return r == null ? "" : r.CStat == null ? "falha" : r.Ms + " ms"; };
            mapa.Contingencia = uf => { var r = Obter("C:" + uf); return r != null && r.CStat == "107"; };
            mapa.Dica = uf =>
            {
                var a = Obter("A:" + Sefaz.Autorizador(uf));
                var c = Obter("C:" + uf);
                return uf + " - autorizador " + Sefaz.Autorizador(uf) + ": " + Detalhe(a) + "\r\n" + Sefaz.Svc(uf) + ": " + Detalhe(c);
            };
            mapa.EstadoClicado += uf =>
            {
                foreach (DataGridViewRow l in grade.Rows)
                    if ((string)l.Cells[1].Value == uf) { grade.CurrentCell = l.Cells[1]; break; }
            };

            certs.SelectedIndexChanged += (s, e) =>
            {
                var item = certs.SelectedItem as Item;
                Text = Titulo + (item == null ? "" : "  |  " + item.Empresa);
                if (item != null) Atualizar();
            };
            abrir.Click += (s, e) => AbrirPfx();
            consultar.Click += (s, e) => Iniciar(Amb, certs.SelectedItem as Item, false);
            monitorar.Click += (s, e) => AlternarMonitoramento();
            exportar.Click += (s, e) => Exportar();
            ambiente.SelectedIndexChanged += (s, e) => Atualizar();
            grade.Sorted += (s, e) => Atualizar();
            relogio.Tick += (s, e) => Monitorar();
            relogio.Start();
        }

        // O ambiente e o certificado ficam fixos enquanto o monitoramento está ligado.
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
                certMonitorado = certs.SelectedItem as Item;
                if (certMonitorado == null) { MessageBox.Show(this, "Selecione um certificado.", Text); return; }
                if (!ChaveAcessivel(certMonitorado)) { certMonitorado = null; return; }
                ambMonitorado = Amb;
                proxima = DateTime.Now;
                monitorar.Text = "Parar monitoramento";
                Monitorar();
            }
            certs.Enabled = abrir.Enabled = intervalo.Enabled = ambMonitorado == 0;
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

        // Repositório "Pessoal" do computador (certlm.msc) e do usuário logado (certmgr.msc).
        // Nada é escondido por estar vencido ou sem chave: o motivo aparece na lista e no diagnóstico.
        void CarregarCertificados()
        {
            certs.Items.Clear();
            var itens = new List<Item>();
            var log = new StringBuilder("Diagnóstico dos certificados (usuário " + Environment.UserName + ", computador " + Environment.MachineName + ")\r\n");
            foreach (var local in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
            {
                var origem = local == StoreLocation.LocalMachine ? "Computador" : "Usuário";
                try
                {
                    using (var loja = new X509Store(StoreName.My, local))
                    {
                        loja.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                        var encontrados = loja.Certificates.Cast<X509Certificate2>().ToList();
                        log.Append("\r\n" + origem + ": " + encontrados.Count + " certificado(s)\r\n");
                        foreach (var c in encontrados)
                        {
                            try
                            {
                                var item = new Item(c) { Origem = origem };
                                log.Append("  " + c.GetNameInfo(X509NameType.SimpleName, false) + " | vence " + c.NotAfter.ToString("dd/MM/yyyy") +
                                    " | chave: " + (c.HasPrivateKey ? "sim" : "não") + " | ICP-Brasil: " + (item.IcpBrasil ? "sim" : "não") + "\r\n");
                                // Certificado de empresa ou pessoa (nome:CNPJ/CPF) ou ICP-Brasil com chave.
                                bool candidato = item.Documento.Length > 0 || (item.IcpBrasil && c.HasPrivateKey);
                                if (candidato && !itens.Any(x => x.Cert.Thumbprint == c.Thumbprint)) itens.Add(item);
                            }
                            catch (Exception e) { log.Append("  erro ao ler um certificado: " + e.Message + "\r\n"); }
                        }
                    }
                }
                catch (CryptographicException e) { log.Append("\r\n" + origem + ": não foi possível abrir (" + e.Message + ")\r\n"); }
            }
            diagnostico = log.ToString();
            foreach (var item in itens.OrderBy(i => i.Vencido || !i.Cert.HasPrivateKey).ThenByDescending(i => i.Cnpj).ThenBy(i => i.Empresa))
                certs.Items.Add(item);
            if (certs.Items.Count > 0) certs.SelectedIndex = 0;
            else resumo.Text = "Nenhum certificado de empresa encontrado. Veja o diagnóstico abaixo da grade ou use Abrir .pfx.";
            MostrarDetalhe();
        }

        // Sem permissão de leitura na chave privada (comum no repositório do computador) a conexão sempre falha.
        bool ChaveAcessivel(Item item)
        {
            string erro = null;
            string motivo = item.Vencido ? "O certificado venceu em " + item.Cert.NotAfter.ToString("dd/MM/yyyy") + ". É preciso instalar o certificado renovado."
                : !item.Cert.HasPrivateKey ? "O certificado está instalado sem a chave privada. Importe novamente o arquivo .pfx." : null;
            if (motivo != null) { MessageBox.Show(this, motivo, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
            try
            {
                using (var rsa = item.Cert.GetRSAPrivateKey())
                {
                    if (rsa == null) erro = "chave privada não é RSA ou não está disponível.";
                    else rsa.SignData(new byte[] { 1 }, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (CryptographicException e) { erro = e.Message; }
            if (erro == null) return true;
            MessageBox.Show(this, "Este usuário do Windows não consegue usar a chave privada do certificado:\r\n" + erro +
                "\r\n\r\nPara certificado do computador, um administrador deve abrir certlm.msc, clicar com o botão direito no certificado, " +
                "Todas as Tarefas, Gerenciar Chaves Privadas, e dar permissão de Leitura ao seu usuário.\r\n" +
                "Outra opção é executar o programa como administrador.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        void AbrirPfx()
        {
            using (var d = new OpenFileDialog { Filter = "Certificado A1 (*.pfx;*.p12)|*.pfx;*.p12" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                bool lembrar;
                var senha = PedirSenha(out lembrar);
                if (senha == null) return;
                try
                {
                    CarregarPfx(d.FileName, senha);
                    if (lembrar) Lembrar(d.FileName, senha);
                    else if (File.Exists(ArquivoLembrado)) File.Delete(ArquivoLembrado);
                }
                catch (Exception e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void CarregarPfx(string caminho, string senha)
        {
            var c = new X509Certificate2(caminho, senha, X509KeyStorageFlags.UserKeySet);
            if (!c.HasPrivateKey) throw new InvalidOperationException("O arquivo não contém chave privada.");
            if (c.NotAfter < DateTime.Now) throw new InvalidOperationException("Certificado vencido em " + c.NotAfter.ToString("dd/MM/yyyy") + ".");
            certs.SelectedIndex = certs.Items.Add(new Item(c));
        }

        string ArquivoLembrado { get { return Path.Combine(pasta, "certificado.cfg"); } }

        // A senha é cifrada pelo Windows (DPAPI): só o mesmo usuário, neste computador, consegue ler.
        void Lembrar(string caminho, string senha)
        {
            var cifrada = ProtectedData.Protect(Encoding.UTF8.GetBytes(senha), null, DataProtectionScope.CurrentUser);
            File.WriteAllLines(ArquivoLembrado, new[] { caminho, Convert.ToBase64String(cifrada) }, Encoding.UTF8);
        }

        void CarregarLembrado()
        {
            if (!File.Exists(ArquivoLembrado)) return;
            try
            {
                var linhas = File.ReadAllLines(ArquivoLembrado, Encoding.UTF8);
                if (linhas.Length < 2) throw new InvalidDataException("arquivo certificado.cfg incompleto.");
                var senha = ProtectedData.Unprotect(Convert.FromBase64String(linhas[1]), null, DataProtectionScope.CurrentUser);
                CarregarPfx(linhas[0], Encoding.UTF8.GetString(senha));
            }
            catch (Exception e)
            {
                resumo.Text = "Não foi possível carregar o certificado lembrado: " + e.Message + " Use Abrir .pfx.";
            }
        }

        string PedirSenha(out bool lembrar)
        {
            using (var f = new Form { Text = "Senha do certificado", ClientSize = new Size(340, 115), FormBorderStyle = FormBorderStyle.FixedDialog,
                                      StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Font = Font })
            {
                var t = new TextBox { UseSystemPasswordChar = true, Left = 12, Top = 15, Width = 316 };
                var caixa = new CheckBox { Text = "Lembrar este certificado neste usuário", Left = 12, Top = 45, AutoSize = true };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 12, Top = 78 };
                var cancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Left = 93, Top = 78 };
                f.Controls.AddRange(new Control[] { t, caixa, ok, cancelar });
                f.AcceptButton = ok; f.CancelButton = cancelar;
                var confirmou = f.ShowDialog(this) == DialogResult.OK;
                lembrar = confirmou && caixa.Checked;
                return confirmou ? t.Text : null;
            }
        }

        async void Iniciar(int amb, Item item, bool automatico)
        {
            if (item == null) { if (!automatico) MessageBox.Show(this, "Selecione um certificado.", Text); return; }
            int i = amb - 1;
            if (rodando[i]) return;
            if (!automatico && !ChaveAcessivel(item)) return;
            var falta = IntervaloMinimo - (DateTime.Now - ultima[i]).TotalSeconds;
            if (falta > 0)
            {
                if (!automatico) MessageBox.Show(this, "Aguarde " + (int)Math.Ceiling(falta) + " s: o intervalo mínimo entre consultas é de 3 minutos.", Text);
                return;
            }
            rodando[i] = true; ultima[i] = DateTime.Now; Atualizar();
            try
            {
                // Em série dentro do mesmo servidor (1 s entre chamadas), em paralelo entre servidores.
                var tarefas = Sefaz.Consultas(amb).GroupBy(c => new Uri(c.Url).Host).Select(grupo => Task.Factory.StartNew(() =>
                {
                    foreach (var c in grupo)
                    {
                        var r = Sefaz.Consultar(c, amb, item.Cert);
                        if (IsDisposed) return;
                        BeginInvoke((Action)(() => Registrar(amb, c.Chave, r)));
                        Thread.Sleep(1000);
                    }
                }, TaskCreationOptions.LongRunning)).ToArray();
                await Task.WhenAll(tarefas);
                if (res[i].Values.All(r => r.CStat == null)) ultima[i] = DateTime.MinValue;
            }
            catch (Exception e) { if (!IsDisposed) MessageBox.Show(this, e.Message, Text); }
            finally { rodando[i] = false; if (!IsDisposed) Atualizar(); }
        }

        void Registrar(int amb, string chave, Retorno r)
        {
            Retorno ant;
            r.Desde = res[amb - 1].TryGetValue(chave, out ant) && ant.CStat == r.CStat ? ant.Desde : r.Em;
            res[amb - 1][chave] = r;
            try
            {
                var arq = Path.Combine(pasta, "historico.csv");
                if (!File.Exists(arq)) File.WriteAllText(arq, "data_hora;ambiente;consulta;cstat;ms;motivo\r\n", Encoding.UTF8);
                File.AppendAllText(arq, string.Join(";", r.Em.ToString("s"), amb, chave, r.CStat, r.Ms, Limpar(r.Motivo)) + "\r\n", Encoding.UTF8);
            }
            catch (IOException) { } // arquivo aberto no Excel: o painel continua
            Atualizar();
        }

        static string Limpar(string s) { return Seguranca.CampoCsv(s); }

        Retorno Obter(string chave) { Retorno r; res[Amb - 1].TryGetValue(chave, out r); return r; }

        static Color CorDe(Retorno r)
        {
            if (r == null) return Cores.Vazio;
            if (r.CStat != "107") return r.CStat == "656" ? Cores.Lento : Cores.Falha;
            return r.Ms > LimiteLento ? Cores.Lento : Cores.Ok;
        }

        static string Detalhe(Retorno r)
        {
            return r == null ? "não consultado" : (r.CStat == null ? "" : r.CStat + " - ") + r.Motivo + " (" + r.Ms + " ms, " + r.Em.ToString("HH:mm:ss") + ")";
        }

        static string Texto(Retorno r, bool svc)
        {
            if (r == null) return "";
            if (r.CStat == null) return "Sem resposta";
            if (r.CStat == "656") return "Consumo indevido";
            if (svc) return r.CStat == "107" ? "ATIVA" : r.CStat == "113" ? "Desativando" : r.CStat == "114" ? "Desativada" : "cStat " + r.CStat;
            return r.CStat == "107" ? "Em operação" : r.CStat == "108" ? "Paralisado" : r.CStat == "109" ? "Sem previsão" : "cStat " + r.CStat;
        }

        void Atualizar()
        {
            foreach (DataGridViewRow l in grade.Rows)
            {
                var uf = (string)l.Cells[1].Value;
                var a = Obter("A:" + Sefaz.Autorizador(uf));
                var c = Obter("C:" + uf);
                l.Cells[3].Value = Texto(a, false);
                l.Cells[3].Style.BackColor = a == null ? Color.White : CorDe(a);
                l.Cells[4].Value = a == null ? (object)null : a.Ms;
                l.Cells[5].Value = a == null ? "" : a.Desde.ToString("HH:mm:ss");
                l.Cells[7].Value = Texto(c, true);
                l.Cells[7].Style.BackColor = c != null && (c.CStat == "107" || c.CStat == "113") ? Color.FromArgb(255, 196, 120)
                                           : c != null && c.CStat != "114" ? Cores.Falha : Color.White;
                l.Cells[8].Value = c == null ? (object)null : c.Ms;
                l.Cells[3].ToolTipText = a == null ? "" : Detalhe(a);
                l.Cells[7].ToolTipText = c == null ? "" : Detalhe(c);
            }
            var ufs = Sefaz.CUf.Keys.Select(u => Obter("A:" + Sefaz.Autorizador(u))).Where(r => r != null).ToList();
            var cont = Sefaz.CUf.Keys.Count(u => { var r = Obter("C:" + u); return r != null && r.CStat == "107"; });
            resumo.Text = ambiente.Text + (rodando[Amb - 1] ? "  |  consultando..." : "") + "  |  UFs em operação: " + ufs.Count(r => r.CStat == "107") +
                "  |  com falha: " + ufs.Count(r => r.CStat != "107") + "  |  contingências ativas: " + cont +
                (ultima[Amb - 1] == DateTime.MinValue ? "" : "  |  última consulta: " + ultima[Amb - 1].ToString("HH:mm:ss"));
            MostrarDetalhe();
            mapa.Invalidate();
        }

        string diagnostico = "";

        void MostrarDetalhe()
        {
            // Antes da primeira consulta, o quadro mostra o diagnóstico dos certificados.
            if (res[Amb - 1].Count == 0) { if (detalhe.Text != diagnostico) detalhe.Text = diagnostico; return; }
            var linha = grade.CurrentRow;
            if (linha == null || linha.Cells[1].Value == null) return;
            var uf = (string)linha.Cells[1].Value;
            var texto = uf + " - " + Sefaz.Autorizador(uf) + ": " + Detalhe(Obter("A:" + Sefaz.Autorizador(uf))) +
                "\r\n" + Sefaz.Svc(uf) + ": " + Detalhe(Obter("C:" + uf));
            if (detalhe.Text != texto) detalhe.Text = texto;
        }

        void Exportar()
        {
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "sefaz_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var linhas = new List<string> { string.Join(";", grade.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText)) };
                linhas.AddRange(grade.Rows.Cast<DataGridViewRow>().Select(l => string.Join(";", l.Cells.Cast<DataGridViewCell>().Select(c => Limpar(Convert.ToString(c.Value))))));
                try { File.WriteAllLines(d.FileName, linhas, Encoding.UTF8); }
                catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
            }
        }

        [STAThread]
        static void Main()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 32;
            ServicePointManager.Expect100Continue = false;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Principal());
        }
    }
}
