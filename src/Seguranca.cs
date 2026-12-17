using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PainelSefaz
{
    // Regras de segurança comuns a todas as consultas.
    static class Seguranca
    {
        // Limite de leitura de qualquer resposta de servidor (evita esgotar a memória com respostas enormes).
        public const int LimiteResposta = 1024 * 1024;

        // Só http/https, com host, sem usuário/senha embutidos na URL.
        public static bool UrlAceitavel(string url, out Uri uri, out string erro)
        {
            erro = null;
            if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            { erro = "URL inválida (use http:// ou https://)."; uri = null; return false; }
            if (string.IsNullOrEmpty(uri.Host)) { erro = "URL sem servidor."; uri = null; return false; }
            if (!string.IsNullOrEmpty(uri.UserInfo)) { erro = "A URL não pode conter usuário ou senha."; uri = null; return false; }
            return true;
        }

        // Identificador que entra no modelo de URL do provedor ({slug}): só letras, dígitos, ponto, hífen e sublinhado.
        // Impede que um identificador como "x.com/" ou "a@b" troque o servidor para onde o certificado é apresentado.
        static readonly Regex SlugValido = new Regex(@"^[A-Za-z0-9._-]{1,80}$", RegexOptions.CultureInvariant);
        public static bool Slug(string s) { return s != null && SlugValido.IsMatch(s) && !s.Contains(".."); }

        // Servidores para os quais o certificado A1 pode ser apresentado sem confirmação:
        // órgãos de governo (.gov.br) e os servidores que já vêm no cadastro padrão do programa.
        // Para qualquer outro servidor o usuário precisa confirmar uma vez (fica gravado no cadastro).
        static HashSet<string> embutidos;
        static readonly object trava = new object();

        public static bool HostDeGoverno(string host)
        {
            host = (host ?? "").ToLowerInvariant().TrimEnd('.');
            return host == "gov.br" || host.EndsWith(".gov.br", StringComparison.Ordinal);
        }

        static HashSet<string> Embutidos()
        {
            lock (trava)
            {
                if (embutidos != null) return embutidos;
                var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in new[] { Cadastro.Padrao(), Cadastro.PadraoGnre() })
                    foreach (var a in c.Alvos)
                        for (int amb = 1; amb <= 2; amb++)
                        {
                            Uri u; string e;
                            if (UrlAceitavel(c.Url(a, amb), out u, out e)) h.Add(u.Host);
                        }
                return embutidos = h;
            }
        }

        // Domínio registrado de um servidor (ws-maceio.giss.com.br -> giss.com.br; exemplo.com -> exemplo.com). IP fica como está.
        static string Dominio(string host)
        {
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip)) return host.ToLowerInvariant();
            var p = host.ToLowerInvariant().TrimEnd('.').Split('.');
            if (p.Length <= 2) return string.Join(".", p);
            bool segundoNivel = p[p.Length - 1].Length == 2 && new[] { "com", "net", "org", "gov", "edu", "inf", "srv", "ind", "art", "eco" }.Contains(p[p.Length - 2]);
            return string.Join(".", p.Skip(p.Length - (segundoNivel ? 3 : 2)));
        }

        static HashSet<string> dominios;

        // Servidores do mesmo domínio dos endereços padrão (ex.: outro município no mesmo provedor) também são aceitos.
        static bool DominioEmbutido(string host)
        {
            lock (trava)
            {
                if (dominios == null) dominios = new HashSet<string>(Embutidos().Select(Dominio), StringComparer.OrdinalIgnoreCase);
            }
            var d = Dominio(host);
            return dominios.Contains(d);
        }

        public static bool HostConfiavel(string host, IEnumerable<string> autorizadosPeloUsuario)
        {
            if (string.IsNullOrEmpty(host)) return false;
            if (HostDeGoverno(host) || Embutidos().Contains(host) || DominioEmbutido(host)) return true;
            return autorizadosPeloUsuario != null && autorizadosPeloUsuario.Any(x => string.Equals(x, host, StringComparison.OrdinalIgnoreCase));
        }

        // O certificado de cliente só é usado em HTTPS e em servidor confiável.
        public static bool EnviarCertificado(Uri uri, IEnumerable<string> autorizadosPeloUsuario)
        {
            return uri != null && uri.Scheme == Uri.UriSchemeHttps && HostConfiavel(uri.Host, autorizadosPeloUsuario);
        }

        // XML de servidor: sem DTD, sem entidades externas, com limite de tamanho.
        public static XDocument LerXml(string texto)
        {
            using (var r = XmlReader.Create(new StringReader(texto), Configuracao()))
                return XDocument.Load(r);
        }

        public static XDocument LerXml(Stream s)
        {
            using (var r = XmlReader.Create(s, Configuracao()))
                return XDocument.Load(r);
        }

        static XmlReaderSettings Configuracao()
        {
            return new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = LimiteResposta,
                MaxCharactersFromEntities = 1024
            };
        }

        // Lê no máximo 'limite' bytes da resposta.
        public static Stream Limitar(Stream s, int limite)
        {
            var ms = new MemoryStream();
            var buf = new byte[8192];
            int n, total = 0;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                total += n;
                if (total > limite) throw new InvalidDataException("Resposta do servidor maior que o limite de " + (limite / 1024) + " KB.");
                ms.Write(buf, 0, n);
            }
            ms.Position = 0;
            return ms;
        }

        // Campo de CSV: sem separador nem quebra de linha e sem fórmula (texto vindo de servidor externo
        // começando com = + - @ seria executado como fórmula ao abrir o arquivo no Excel).
        public static string CampoCsv(string s)
        {
            s = (s ?? "").Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0 && !Numero(s)) s = "'" + s;
            return s;
        }

        static bool Numero(string s)
        {
            double d;
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d);
        }

        // Bloco de notas do Windows pelo caminho completo (não procura um "notepad.exe" na pasta atual).
        public static string BlocoDeNotas { get { return Path.Combine(Environment.SystemDirectory, "notepad.exe"); } }
    }
}
