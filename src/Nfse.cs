using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

namespace PainelSefaz
{
    // NaoAderente: o serviço respondeu, mas informa que a UF não usa este sistema (ex.: UF fora da GNRE Online). Não é falha.
    enum Estado { NoAr, Lento, Protegido, Verificar, ForaDoAr, NaoAderente }

    // Um provedor de NFS-e (GISS, ISSNet, Nota Control...) guarda o que é comum a todos os municípios que o usam.
    [DataContract]
    class Provedor
    {
        [DataMember] public string Nome;
        [DataMember] public string Criterio;    // "wsdl" (2xx com WSDL) ou "http" (qualquer resposta do servidor)
        [DataMember] public string ModeloProd;  // pode ter {slug}
        [DataMember] public string ModeloHom;
        [DataMember] public string Obs;
    }

    // Um local monitorado: o ambiente nacional, uma capital ou um município adicionado.
    [DataContract]
    class Alvo
    {
        [DataMember] public string Id, Nome, Uf, Ibge, Tipo, Provedor, Slug, UrlProd, UrlHom, Criterio, Obs;
        [DataMember] public bool Ativo;
        [DataMember] public string Consulta;   // vazio = GET na URL; "gnre-configuf" = consulta SOAP de configuração da UF na GNRE

        public const string ConsultaGnreConfigUf = "gnre-configuf";

        public Alvo Copia() { return (Alvo)MemberwiseClone(); }
    }

    [DataContract]
    class Cadastro
    {
        public const string TipoNacional = "Nacional", TipoCapital = "Capital", TipoMunicipio = "Município", TipoEstadual = "Estadual";

        [DataMember] public int Versao;
        [DataMember] public List<Provedor> Provedores;
        [DataMember] public List<Alvo> Alvos;
        // Servidores fora do governo (.gov.br) e fora do cadastro padrão para os quais o usuário autorizou apresentar o certificado A1.
        [DataMember] public List<string> HostsAutorizados;

        public Provedor ProvedorDe(Alvo a)
        {
            return Provedores.FirstOrDefault(p => string.Equals(p.Nome, a.Provedor, StringComparison.OrdinalIgnoreCase));
        }

        // URL explícita do alvo; senão, o modelo do provedor com {slug}. Null quando falta informação.
        public string Url(Alvo a, int amb)
        {
            var explicita = amb == 1 ? a.UrlProd : a.UrlHom;
            if (!string.IsNullOrWhiteSpace(explicita)) return explicita.Trim();
            var p = ProvedorDe(a);
            var modelo = p == null ? null : (amb == 1 ? p.ModeloProd : p.ModeloHom);
            if (string.IsNullOrWhiteSpace(modelo)) return null;
            if (modelo.Contains("{slug}"))
            {
                if (string.IsNullOrWhiteSpace(a.Slug) || !Seguranca.Slug(a.Slug.Trim())) return null;
                return modelo.Replace("{slug}", a.Slug.Trim());
            }
            return modelo.Trim();
        }

        public string CriterioDe(Alvo a)
        {
            if (!string.IsNullOrWhiteSpace(a.Criterio)) return a.Criterio;
            var p = ProvedorDe(a);
            return p != null && !string.IsNullOrWhiteSpace(p.Criterio) ? p.Criterio : "wsdl";
        }

        // Só http e https são aceitos: o certificado A1 nunca vai para outro tipo de endereço.
        public static string ValidarUrl(string url)
        {
            Uri u; string erro;
            return Seguranca.UrlAceitavel(url, out u, out erro) ? null : erro;
        }

        public static Cadastro Padrao()
        {
            var c = new Cadastro { Versao = VersaoNfse, Provedores = new List<Provedor>(), Alvos = new List<Alvo>(), HostsAutorizados = new List<string>() };
            c.Provedores.Add(new Provedor { Nome = "ADN / Sefin Nacional", Criterio = "http",
                Obs = "Ambiente nacional. Consulta autenticada com o certificado A1; qualquer resposta HTTP do servidor conta como no ar." });
            c.Provedores.Add(new Provedor { Nome = "GISS Online", Criterio = "wsdl",
                ModeloProd = "https://ws-{slug}.giss.com.br/service-ws/nf/nfse-ws?wsdl",
                ModeloHom = "https://ws-homologacao-rtc.giss.com.br/service-ws/nf/nfse-ws?wsdl",
                Obs = "Padrão de URL conforme a documentação do provedor. O servidor exige certificado de cliente (responde 400 sem ele). O slug de alguns municípios foge do padrão: confirme com o WSDL oficial do município." });
            c.Provedores.Add(new Provedor { Nome = "ISSNet", Criterio = "wsdl",
                ModeloProd = "https://nfse.issnetonline.com.br/abrasf204/{slug}/nfse.asmx",
                Obs = "Padrão verificado em Goiânia (slug goiania). Outros municípios podem usar outra versão do leiaute no caminho." });
            foreach (var nome in new[] { "Nota Control", "Betha", "IPM", "Fiorilli", "Outro" })
                c.Provedores.Add(new Provedor { Nome = nome, Criterio = "http", Obs = "A levantar: informe o modelo de URL ou a URL de cada município." });

            c.Alvos.Add(new Alvo { Id = "nac-adn", Nome = "ADN - Ambiente de Dados Nacional", Uf = "BR", Tipo = TipoNacional, Provedor = "ADN / Sefin Nacional",
                UrlProd = "https://adn.nfse.gov.br/", UrlHom = "https://adn.producaorestrita.nfse.gov.br/contribuintes/docs/index.html", Ativo = true,
                Obs = "Hosts conferidos na documentação e por teste de conexão; o caminho exato de sondagem pode ser ajustado." });
            c.Alvos.Add(new Alvo { Id = "nac-sefin", Nome = "Sefin Nacional (emissão)", Uf = "BR", Tipo = TipoNacional, Provedor = "ADN / Sefin Nacional",
                UrlProd = "https://sefin.nfse.gov.br/", Ativo = true, Obs = "Endereço a confirmar com a documentação do Emissor Público Nacional." });

            // nome, UF, código IBGE
            var capitais = new[] {
                "Porto Velho|RO|1100205", "Rio Branco|AC|1200401", "Manaus|AM|1302603", "Boa Vista|RR|1400100", "Belém|PA|1501402",
                "Macapá|AP|1600303", "Palmas|TO|1721000", "São Luís|MA|2111300", "Teresina|PI|2211001", "Fortaleza|CE|2304400",
                "Natal|RN|2408102", "João Pessoa|PB|2507507", "Recife|PE|2611606", "Maceió|AL|2704302", "Aracaju|SE|2800308",
                "Salvador|BA|2927408", "Belo Horizonte|MG|3106200", "Vitória|ES|3205309", "Rio de Janeiro|RJ|3304557", "São Paulo|SP|3550308",
                "Curitiba|PR|4106902", "Florianópolis|SC|4205407", "Porto Alegre|RS|4314902", "Campo Grande|MS|5002704", "Cuiabá|MT|5103403",
                "Goiânia|GO|5208707", "Brasília|DF|5300108" };
            foreach (var s in capitais)
            {
                var p = s.Split('|');
                var a = new Alvo { Id = "cap-" + p[2], Nome = p[0], Uf = p[1], Ibge = p[2], Tipo = TipoCapital, Provedor = "", Ativo = true };
                if (p[2] == "5208707") { a.Provedor = "ISSNet"; a.Slug = "goiania"; a.Obs = "URL de produção conforme o guia da Prefeitura de Goiânia (ABRASF 2.04)."; }
                else a.Obs = "Provedor e URL a levantar.";
                c.Alvos.Add(a);
            }
            MunicipiosNfse.Adicionar(c);   // URLs das capitais e de outros municípios por UF (fonte: Projeto ACBr)
            return c;
        }

        // GNRE Online: os web services são únicos para todo o país, hospedados pela SEFAZ-PE (www.gnre.pe.gov.br),
        // mas cada UF decide se aderiu, quais receitas aceita e o que exige em cada guia.
        // Por isso cada UF é monitorada com a consulta oficial de configuração (GnreConfigUF), que responde, para a UF:
        // 450 = habilitada (com receitas, versões e limites), 453/454/455 = não cadastrada/não habilitada/sem receita.
        // A consulta só lê a configuração: não envia lote nem guia.
        // Endereços conforme o Manual de Integração do Contribuinte e as bibliotecas ACBr e sped-gnre.
        public const int VersaoGnre = 2;
        public const int VersaoNfse = 2;   // 2: URLs de prefeituras por UF
        static readonly string[] NomesUfGnre = {
            "AC|Acre", "AL|Alagoas", "AP|Amapá", "AM|Amazonas", "BA|Bahia", "CE|Ceará", "DF|Distrito Federal", "ES|Espírito Santo",
            "GO|Goiás", "MA|Maranhão", "MT|Mato Grosso", "MS|Mato Grosso do Sul", "MG|Minas Gerais", "PA|Pará", "PB|Paraíba",
            "PR|Paraná", "PE|Pernambuco", "PI|Piauí", "RJ|Rio de Janeiro", "RN|Rio Grande do Norte", "RS|Rio Grande do Sul",
            "RO|Rondônia", "RR|Roraima", "SC|Santa Catarina", "SP|São Paulo", "SE|Sergipe", "TO|Tocantins" };

        public static Cadastro PadraoGnre()
        {
            var c = new Cadastro { Versao = VersaoGnre, Provedores = new List<Provedor>(), Alvos = new List<Alvo>(), HostsAutorizados = new List<string>() };
            c.Provedores.Add(new Provedor { Nome = "GNRE Online (SEFAZ-PE)", Criterio = "wsdl",
                ModeloProd = "https://www.gnre.pe.gov.br/gnreWS/services/{slug}?wsdl",
                ModeloHom = "https://www.testegnre.pe.gov.br/gnreWS/services/{slug}?wsdl",
                Obs = "Web services nacionais da GNRE. Exigem certificado de cliente (A1); sem ele o servidor recusa a conexão." });
            c.Provedores.Add(new Provedor { Nome = "GNRE - Configuração da UF", Criterio = "http",
                ModeloProd = "https://www.gnre.pe.gov.br/gnreWS/services/GnreConfigUF",
                ModeloHom = "https://www.testegnre.pe.gov.br/gnreWS/services/GnreConfigUF",
                Obs = "Consulta SOAP oficial (GnreConfigUF) feita para cada UF: diz se a UF está habilitada e quais receitas aceita." });
            c.Provedores.Add(new Provedor { Nome = "Sistema estadual", Criterio = "http",
                Obs = "Sistema próprio da UF para guias estaduais (ex.: DARE-SP, DUA-ES). Informe a URL completa." });

            c.Alvos.Add(new Alvo { Id = "gnre-lote", Nome = "GNRE - Recepção de lote", Uf = "BR", Tipo = TipoNacional, Provedor = "GNRE Online (SEFAZ-PE)",
                Slug = "GnreLoteRecepcao", Ativo = true, Obs = "Envio do lote de guias (GnreLoteRecepcao). Vale só para as UFs habilitadas." });
            c.Alvos.Add(new Alvo { Id = "gnre-resultado", Nome = "GNRE - Resultado do lote", Uf = "BR", Tipo = TipoNacional, Provedor = "GNRE Online (SEFAZ-PE)",
                Slug = "GnreResultadoLote", Ativo = true, Obs = "Consulta do resultado do processamento do lote (GnreResultadoLote)." });
            c.Alvos.Add(new Alvo { Id = "gnre-configuf", Nome = "GNRE - Configuração das UFs", Uf = "BR", Tipo = TipoNacional, Provedor = "GNRE Online (SEFAZ-PE)",
                Slug = "GnreConfigUF", Ativo = true, Obs = "WSDL do serviço de configuração das UFs (GnreConfigUF)." });
            c.Alvos.Add(new Alvo { Id = "gnre-portal", Nome = "Portal GNRE (site)", Uf = "BR", Tipo = TipoNacional, Provedor = "Sistema estadual",
                UrlProd = "https://www.gnre.pe.gov.br:444/gnre/portal/automacao.jsp", Criterio = "http", Ativo = true,
                Obs = "Página pública do portal GNRE (emissão manual). Qualquer resposta do servidor conta como no ar." });

            foreach (var s in NomesUfGnre)
            {
                var p = s.Split('|');
                c.Alvos.Add(new Alvo { Id = "gnre-uf-" + p[0], Nome = p[1] + " - GNRE", Uf = p[0], Tipo = TipoEstadual, Provedor = "GNRE - Configuração da UF",
                    Consulta = Alvo.ConsultaGnreConfigUf, Ativo = true,
                    Obs = "Consulta a configuração da UF na GNRE Online: se está habilitada, quais receitas aceita e o que cada uma exige." });
            }
            // UFs que emitem as próprias guias fora da GNRE Online (o resultado da consulta da UF confirma a situação a cada rodada).
            c.Alvos.Add(new Alvo { Id = "est-sp-dare", Nome = "São Paulo - DARE-SP", Uf = "SP", Tipo = TipoEstadual, Provedor = "Sistema estadual",
                UrlProd = "https://www4.fazenda.sp.gov.br/DareICMS/DareAvulso", Criterio = "http", Ativo = true,
                Obs = "SP não emite GNRE pelo portal nacional nem tem web service de GNRE: o recolhimento a favor de SP é por DARE-SP." });
            c.Alvos.Add(new Alvo { Id = "est-es-dua", Nome = "Espírito Santo - DUA eletrônico", Uf = "ES", Tipo = TipoEstadual, Provedor = "Sistema estadual",
                UrlProd = "https://s1-internet.sefaz.es.gov.br/site-internet-dua/emissao/dua/icms", Criterio = "http", Ativo = true,
                Obs = "ES não emite GNRE pelo portal nacional: o recolhimento a favor do ES é por DUA (SEFAZ-ES)." });
            return c;
        }

        // Cadastro gravado por uma versão anterior: acrescenta os locais e provedores novos do padrão sem mexer no que o usuário editou.
        public bool Completar(Cadastro padrao)
        {
            if (padrao == null || Versao >= padrao.Versao) return false;
            foreach (var p in padrao.Provedores)
                if (!Provedores.Any(x => string.Equals(x.Nome, p.Nome, StringComparison.OrdinalIgnoreCase))) Provedores.Add(p);
            foreach (var a in padrao.Alvos)
            {
                var atual = Alvos.FirstOrDefault(x => x.Id == a.Id);
                if (atual == null && !string.IsNullOrEmpty(a.Ibge)) atual = Alvos.FirstOrDefault(x => x.Ibge == a.Ibge);
                if (atual == null) { Alvos.Add(a); continue; }
                // Local que ainda estava sem provedor nem URL (ex.: capitais "a levantar"): recebe o que o padrão novo traz.
                if (string.IsNullOrEmpty(atual.Provedor) && string.IsNullOrEmpty(atual.UrlProd) && string.IsNullOrEmpty(atual.UrlHom) && string.IsNullOrEmpty(atual.Slug))
                {
                    atual.Provedor = a.Provedor; atual.UrlProd = a.UrlProd; atual.UrlHom = a.UrlHom; atual.Slug = a.Slug;
                    if (!string.IsNullOrEmpty(a.Criterio)) atual.Criterio = a.Criterio;
                    if (!string.IsNullOrEmpty(a.Obs)) atual.Obs = a.Obs;
                }
            }
            var portal = Alvos.FirstOrDefault(x => x.Id == "gnre-portal" && x.Provedor == "Portal estadual");
            if (portal != null) portal.Provedor = "Sistema estadual";
            Versao = padrao.Versao;
            return true;
        }

        public static Cadastro Carregar(string caminho, out string erro)
        {
            erro = null;
            try
            {
                using (var s = File.OpenRead(caminho))
                {
                    var c = (Cadastro)new DataContractJsonSerializer(typeof(Cadastro)).ReadObject(s);
                    if (c.Provedores == null) c.Provedores = new List<Provedor>();
                    if (c.Alvos == null) c.Alvos = new List<Alvo>();
                    if (c.HostsAutorizados == null) c.HostsAutorizados = new List<string>();
                    foreach (var a in c.Alvos) if (string.IsNullOrEmpty(a.Id)) a.Id = Guid.NewGuid().ToString("N");
                    return c;
                }
            }
            catch (Exception e) { erro = e.Message; return null; }
        }

        public void Salvar(string caminho)
        {
            var tmp = caminho + ".tmp";
            using (var s = File.Create(tmp))
            using (var w = JsonReaderWriterFactory.CreateJsonWriter(s, Encoding.UTF8, false, true))
            {
                new DataContractJsonSerializer(typeof(Cadastro)).WriteObject(w, this);
                w.Flush();
            }
            if (File.Exists(caminho)) File.Delete(caminho);
            File.Move(tmp, caminho);
        }
    }

    class ResNfse
    {
        public Estado Estado;
        public int Http;
        public long Ms;
        public string Detalhe, Url;
        public string Extra;    // detalhamento longo (ex.: receitas da UF na GNRE): só no quadro de detalhe, fora do histórico
        public DateTime Em, Desde;
    }

    static class Sonda
    {
        static bool Tem(string texto, string trecho) { return texto.IndexOf(trecho, StringComparison.OrdinalIgnoreCase) >= 0; }

        // Decisão pura (sem rede), para poder ser testada. Nunca tenta contornar proteção anti-robô:
        // quando há desafio, o resultado é "Protegido" (sem leitura confiável), não "no ar" nem "fora do ar".
        public static Estado Classificar(int http, string server, string cfRay, string cfMitigated, string location, string corpo,
                                         string criterio, long ms, int limiteLento, out string detalhe)
        {
            corpo = corpo ?? ""; server = server ?? "";
            bool cf = Tem(server, "cloudflare") || !string.IsNullOrEmpty(cfRay);
            string waf = Tem(corpo, "_Incapsula_Resource") || Tem(corpo, "Incapsula incident") ? "Imperva"
                       : Tem(server, "akamai") || Tem(corpo, "errors.edgesuite.net") ? "Akamai" : null;
            bool bloqueavel = http == 403 || http == 429 || http == 503 || http == 406;

            if (string.Equals(cfMitigated, "challenge", StringComparison.OrdinalIgnoreCase) ||
                (cf && bloqueavel && (Tem(corpo, "Just a moment") || Tem(corpo, "challenge-platform") || Tem(corpo, "cf-chl") || Tem(corpo, "Attention Required"))))
            {
                detalhe = "Protegido por Cloudflare (desafio anti-robô, HTTP " + http + "): sem leitura confiável do serviço.";
                return Estado.Protegido;
            }
            if (waf != null && bloqueavel)
            {
                detalhe = "Resposta de bloqueio de " + waf + " (HTTP " + http + "): sem leitura confiável do serviço.";
                return Estado.Protegido;
            }
            if (cf && ((http >= 520 && http <= 527) || http == 530))
            {
                detalhe = "Cloudflare responde, mas não alcança o servidor de origem (HTTP " + http + ").";
                return Estado.ForaDoAr;
            }
            if (http == 502 || http == 503 || http == 504)
            {
                detalhe = "Servidor indisponível (HTTP " + http + ").";
                return Estado.ForaDoAr;
            }
            if (http >= 500) { detalhe = "Erro interno do servidor (HTTP " + http + ")."; return Estado.Verificar; }
            if (http == 404 || http == 410) { detalhe = "Endereço não encontrado (HTTP " + http + "): confira a URL cadastrada."; return Estado.Verificar; }

            string nota = "";
            Estado e;
            if (http >= 200 && http < 300)
            {
                if (criterio == "wsdl" && !(Tem(corpo, "definitions") && Tem(corpo, "wsdl")))
                { detalhe = "Responde HTTP " + http + ", mas o conteúdo não parece um WSDL."; return Estado.Verificar; }
                e = Estado.NoAr; detalhe = "No ar (HTTP " + http + (criterio == "wsdl" ? ", WSDL válido" : "") + ").";
            }
            else if (http >= 300 && http < 400)
            {
                if (criterio == "wsdl") { detalhe = "Redireciona (HTTP " + http + ")" + (string.IsNullOrEmpty(location) ? "" : " para " + location) + ": confira a URL cadastrada."; return Estado.Verificar; }
                e = Estado.NoAr; detalhe = "No ar (HTTP " + http + ", redireciona).";
            }
            else if (http == 400 && Tem(corpo, "certificate"))
            {
                e = Estado.NoAr; detalhe = "No ar (HTTP 400): o servidor exige um certificado de cliente que ele reconheça.";
            }
            else if (http >= 400 && http < 500)
            {
                e = Estado.NoAr; detalhe = "No ar (HTTP " + http + "): o servidor responde, mas restringe esta consulta.";
            }
            else { detalhe = "Resposta inesperada (HTTP " + http + ")."; return Estado.Verificar; }

            if (cf) nota = " Atrás de Cloudflare: o tempo medido pode refletir a borda, não a origem.";
            if (ms > limiteLento) { detalhe += " Lento (" + ms + " ms)." + nota; return Estado.Lento; }
            detalhe += nota;
            return e;
        }

        public static ResNfse Consultar(string url, string criterio, X509Certificate2 cert, int limiteLento)
        {
            var r = new ResNfse { Em = DateTime.Now, Url = url };
            Uri uri; string invalida;
            if (!Seguranca.UrlAceitavel(url, out uri, out invalida)) { r.Estado = Estado.Verificar; r.Detalhe = invalida; r.Desde = r.Em; return r; }
            var relogio = Stopwatch.StartNew();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.Method = "GET";
                req.AllowAutoRedirect = false;
                req.KeepAlive = false;
                req.Timeout = req.ReadWriteTimeout = 20000;
                req.UserAgent = "PainelSefaz/1.0 (monitor de disponibilidade)";
                if (cert != null) req.ClientCertificates.Add(cert);
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException e) when (e.Response is HttpWebResponse) { resp = (HttpWebResponse)e.Response; }
                using (resp)
                {
                    r.Ms = relogio.ElapsedMilliseconds;   // até os cabeçalhos; o corpo não entra no tempo
                    r.Http = (int)resp.StatusCode;
                    string detalhe;
                    r.Estado = Classificar(r.Http, resp.Headers["Server"], resp.Headers["CF-RAY"], resp.Headers["cf-mitigated"],
                                           resp.Headers["Location"], LerCorpo(resp), criterio, r.Ms, limiteLento, out detalhe);
                    r.Detalhe = detalhe;
                }
            }
            catch (WebException e) { r.Ms = relogio.ElapsedMilliseconds; Falha(r, e); }
            catch (Exception e)
            {
                r.Ms = relogio.ElapsedMilliseconds;
                r.Estado = Estado.Verificar;
                r.Detalhe = e.GetType().Name + ": " + e.Message;
            }
            r.Desde = r.Em;
            return r;
        }

        static void Falha(ResNfse r, WebException e)
        {
            var interno = e.InnerException == null ? "" : " > " + e.InnerException.Message;
            switch (e.Status)
            {
                case WebExceptionStatus.Timeout: r.Estado = Estado.ForaDoAr; r.Detalhe = "Tempo esgotado (20 s) sem resposta."; break;
                case WebExceptionStatus.NameResolutionFailure: r.Estado = Estado.ForaDoAr; r.Detalhe = "O nome do servidor não foi resolvido (DNS)."; break;
                case WebExceptionStatus.ConnectFailure: r.Estado = Estado.ForaDoAr; r.Detalhe = "Conexão recusada ou inalcançável" + interno; break;
                case WebExceptionStatus.SecureChannelFailure:
                case WebExceptionStatus.TrustFailure:
                    r.Estado = Estado.Verificar;
                    r.Detalhe = "Falha de TLS (" + e.Status + "): certificado recusado pelo servidor, cadeia do servidor não confiável neste Windows, ou serviço indisponível" + interno;
                    break;
                default:
                    var msg = e.Message + interno;
                    if (Tem(msg, "handshake") || Tem(msg, "SSL") || Tem(msg, "TLS") || Tem(msg, "certificate") || Tem(msg, "certificado"))
                    { r.Estado = Estado.Verificar; r.Detalhe = "Falha de TLS: o servidor respondeu à conexão, mas recusou o handshake (ele pode exigir um certificado de cliente que reconheça)" + interno; }
                    else { r.Estado = Estado.ForaDoAr; r.Detalhe = e.Status + ": " + msg; }
                    break;
            }
        }

        // ---------- GNRE: consulta de configuração da UF (GnreConfigUF) ----------

        static string Filho(XElement e, string nome)
        {
            var f = e == null ? null : e.Elements().FirstOrDefault(x => x.Name.LocalName == nome);
            return f == null ? null : f.Value.Trim();
        }

        // Decisão pura (sem rede) a partir da resposta SOAP. Códigos do Manual de Integração da GNRE:
        // 450 consulta ok; 451/452 receita; 453 UF não cadastrada; 454 UF não habilitada; 455 nenhuma receita habilitada para a UF.
        public static Estado ClassificarConfigUf(int http, string corpo, string uf, long ms, int limiteLento, out string detalhe, out string extra)
        {
            extra = null;
            XDocument doc = null;
            try { if (!string.IsNullOrWhiteSpace(corpo)) doc = Seguranca.LerXml(corpo); } catch (Exception) { }
            if (doc == null)
            {
                var e = Classificar(http, null, null, null, null, corpo, "http", ms, limiteLento, out detalhe);
                if (e == Estado.NoAr || e == Estado.Lento) { detalhe = "Resposta sem XML de configuração (HTTP " + http + "): " + detalhe; return Estado.Verificar; }
                return e;
            }
            var falha = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "Fault");
            if (falha != null)
            {
                var texto = falha.Descendants().Where(x => x.Name.LocalName == "Text" || x.Name.LocalName == "faultstring" || x.Name.LocalName == "Reason")
                    .Select(x => x.Value.Trim()).FirstOrDefault(v => v.Length > 0);
                detalhe = "O serviço respondeu com erro SOAP (HTTP " + http + "): " + (texto ?? "sem descrição") + ".";
                return Estado.Verificar;
            }
            var cfg = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "TConfigUf");
            var sit = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "situacaoConsulta");
            var cod = Filho(sit, "codigo");
            var desc = Filho(sit, "descricao") ?? "";
            if (cod == null)
            {
                var ret = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "codigo");
                detalhe = "Resposta sem situação da consulta (HTTP " + http + ")" + (ret == null ? "." : ": código " + ret.Value.Trim() + ".");
                return Estado.Verificar;
            }
            Estado estado;
            switch (cod)
            {
                case "450":
                    var receitas = cfg == null ? new List<XElement>() : cfg.Descendants().Where(x => x.Name.LocalName == "receita" && x.Attribute("codigo") != null).ToList();
                    var versoes = cfg == null ? new List<string>() : cfg.Descendants().Where(x => x.Name.LocalName == "versoesXml").SelectMany(x => x.Elements()).Select(x => x.Value.Trim()).Distinct().ToList();
                    var qtd = cfg == null ? null : cfg.Elements().FirstOrDefault(x => x.Name.LocalName == "qtdMaximas");
                    detalhe = "UF " + uf + " habilitada na GNRE Online: " + receitas.Count + " receita(s)" +
                              (versoes.Count > 0 ? ", leiaute " + string.Join("/", versoes) : "") +
                              (Filho(cfg, "exigeUfFavorecida") == "S" ? ", exige UF favorecida" : "") + ".";
                    var sb = new StringBuilder();
                    if (qtd != null)
                        sb.Append("Limites: " + Filho(qtd, "guiasPorLote") + " guias por lote, " + Filho(qtd, "itensPorGuia") + " itens por guia, " +
                                  Filho(qtd, "itensPorLote") + " itens por lote.\r\n");
                    if (receitas.Count > 0)
                    {
                        sb.Append("Receitas aceitas pela UF:\r\n");
                        foreach (var r in receitas)
                        {
                            var exige = r.Elements().Where(x => x.Name.LocalName.StartsWith("exige") && x.Value.Trim() == "S")
                                .Select(x => x.Name.LocalName.Substring(5)).ToList();
                            sb.Append("  " + (string)r.Attribute("codigo") + " " + ((string)r.Attribute("descricao") ?? "") +
                                      ((string)r.Attribute("courier") == "S" ? " (courier)" : "") +
                                      (exige.Count > 0 ? "  [exige: " + string.Join(", ", exige) + "]" : "") + "\r\n");
                        }
                    }
                    extra = sb.ToString();
                    estado = Estado.NoAr;
                    break;
                case "453": case "454": case "455":
                    detalhe = "UF " + uf + " não usa a GNRE Online neste ambiente (" + cod + " - " + desc + "). Não é falha: a UF não está habilitada.";
                    return Estado.NaoAderente;
                case "101": case "102":
                    detalhe = "O serviço respondeu, mas recusou o certificado (" + cod + " - " + desc + "): não foi possível ler a configuração da UF.";
                    return Estado.Verificar;
                default:
                    detalhe = "Resposta inesperada da consulta da UF (" + cod + " - " + desc + ").";
                    return Estado.Verificar;
            }
            if (ms > limiteLento) { detalhe += " Lento (" + ms + " ms)."; return Estado.Lento; }
            return estado;
        }

        public static ResNfse ConsultarConfigUf(string url, string uf, int amb, X509Certificate2 cert, int limiteLento)
        {
            var r = new ResNfse { Em = DateTime.Now, Url = url };
            Uri uri; string invalida;
            if (!Seguranca.UrlAceitavel(url, out uri, out invalida)) { r.Estado = Estado.Verificar; r.Detalhe = invalida; r.Desde = r.Em; return r; }
            // A UF entra no XML: só as 27 siglas conhecidas (evita injeção de XML vinda de um cadastro alterado).
            if (uf == null || !Sefaz.CUf.ContainsKey(uf)) { r.Estado = Estado.Verificar; r.Detalhe = "UF inválida para a consulta de configuração: " + uf + "."; r.Desde = r.Em; return r; }
            if (amb != 1 && amb != 2) amb = 2;
            var relogio = Stopwatch.StartNew();
            try
            {
                var acao = amb == 1 ? "http://www.gnre.pe.gov.br/webservice/GnreConfigUF" : "http://www.testegnre.pe.gov.br/webservice/GnreConfigUF";
                var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                    "<soap12:Envelope xmlns:soap12=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:gnr=\"http://www.gnre.pe.gov.br/webservice/GnreConfigUF\">" +
                    "<soap12:Header><gnr:gnreCabecMsg><gnr:versaoDados>1.00</gnr:versaoDados></gnr:gnreCabecMsg></soap12:Header>" +
                    "<soap12:Body><gnr:gnreDadosMsg><TConsultaConfigUf xmlns=\"http://www.gnre.pe.gov.br\">" +
                    "<ambiente>" + amb + "</ambiente><uf>" + uf + "</uf></TConsultaConfigUf></gnr:gnreDadosMsg></soap12:Body></soap12:Envelope>";
                var dados = Encoding.UTF8.GetBytes(xml);
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.Method = "POST";
                req.AllowAutoRedirect = false;
                req.KeepAlive = false;
                req.Timeout = req.ReadWriteTimeout = 20000;
                req.UserAgent = "PainelSefaz/1.0 (monitor de disponibilidade)";
                req.ContentType = "application/soap+xml;charset=utf-8;action=\"" + acao + "\"";
                req.Headers["SOAPAction"] = "consultar";
                req.ContentLength = dados.Length;
                if (cert != null) req.ClientCertificates.Add(cert);
                using (var s = req.GetRequestStream()) s.Write(dados, 0, dados.Length);
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException e) when (e.Response is HttpWebResponse) { resp = (HttpWebResponse)e.Response; }
                using (resp)
                {
                    r.Ms = relogio.ElapsedMilliseconds;
                    r.Http = (int)resp.StatusCode;
                    string detalhe, extra;
                    var corpo = LerCorpo(resp, 262144);
                    // Bloqueios de borda (WAF/Cloudflare) e 5xx de indisponibilidade seguem a regra geral.
                    string d0;
                    var geral = Classificar(r.Http, resp.Headers["Server"], resp.Headers["CF-RAY"], resp.Headers["cf-mitigated"], resp.Headers["Location"],
                                            corpo, "http", r.Ms, limiteLento, out d0);
                    if (geral == Estado.Protegido || geral == Estado.ForaDoAr) { r.Estado = geral; r.Detalhe = d0; }
                    else { r.Estado = ClassificarConfigUf(r.Http, corpo, uf, r.Ms, limiteLento, out detalhe, out extra); r.Detalhe = detalhe; r.Extra = extra; }
                }
            }
            catch (WebException e) { r.Ms = relogio.ElapsedMilliseconds; Falha(r, e); }
            catch (Exception e)
            {
                r.Ms = relogio.ElapsedMilliseconds;
                r.Estado = Estado.Verificar;
                r.Detalhe = e.GetType().Name + ": " + e.Message;
            }
            r.Desde = r.Em;
            return r;
        }

        static string LerCorpo(HttpWebResponse resp) { return LerCorpo(resp, 16384); }

        static string LerCorpo(HttpWebResponse resp, int limite)
        {
            try
            {
                using (var s = resp.GetResponseStream())
                using (var l = new StreamReader(s, Encoding.UTF8, true))
                {
                    var buf = new char[limite];
                    int n = l.ReadBlock(buf, 0, buf.Length);
                    return new string(buf, 0, n);
                }
            }
            catch (Exception) { return ""; }
        }
    }
}
