using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

namespace PainelSefaz
{
    class Retorno
    {
        public string CStat, Motivo;
        public long Ms;
        public DateTime Em, Desde;
    }

    class Consulta
    {
        public string Chave, Url;   // Chave: "A:<autorizador>" ou "C:<UF>"
        public int CUf;
    }

    static class Sefaz
    {
        static readonly XNamespace Nfe = "http://www.portalfiscal.inf.br/nfe";
        const string Wsdl = "http://www.portalfiscal.inf.br/nfe/wsdl/NFeStatusServico4";

        public static readonly SortedDictionary<string, int> CUf = new SortedDictionary<string, int>
        {
            {"RO",11},{"AC",12},{"AM",13},{"RR",14},{"PA",15},{"AP",16},{"TO",17},{"MA",21},{"PI",22},
            {"CE",23},{"RN",24},{"PB",25},{"PE",26},{"AL",27},{"SE",28},{"BA",29},{"MG",31},{"ES",32},
            {"RJ",33},{"SP",35},{"PR",41},{"SC",42},{"RS",43},{"MS",50},{"MT",51},{"GO",52},{"DF",53}
        };
        static readonly string[] Proprios = { "AM", "BA", "GO", "MG", "MS", "MT", "PE", "PR", "RS", "SP" };
        static readonly string[] UfSvcRs = { "AM", "BA", "GO", "MA", "MS", "MT", "PE", "PR" };

        const string A = "/NFeStatusServico4/NFeStatusServico4.asmx";
        const string R = "/ws/NfeStatusServico/NfeStatusServico4.asmx";

        // autorizador -> { produção, homologação }
        static readonly Dictionary<string, string[]> Urls = new Dictionary<string, string[]>
        {
            {"AM", new[]{"https://nfe.sefaz.am.gov.br/services2/services/NfeStatusServico4","https://homnfe.sefaz.am.gov.br/services2/services/NfeStatusServico4"}},
            {"BA", new[]{"https://nfe.sefaz.ba.gov.br/webservices"+A,"https://hnfe.sefaz.ba.gov.br/webservices"+A}},
            {"GO", new[]{"https://nfe.sefaz.go.gov.br/nfe/services/NFeStatusServico4","https://homolog.sefaz.go.gov.br/nfe/services/NFeStatusServico4"}},
            {"MG", new[]{"https://nfe.fazenda.mg.gov.br/nfe2/services/NFeStatusServico4","https://hnfe.fazenda.mg.gov.br/nfe2/services/NFeStatusServico4"}},
            {"MS", new[]{"https://nfe.sefaz.ms.gov.br/ws/NFeStatusServico4","https://hom.nfe.sefaz.ms.gov.br/ws/NFeStatusServico4"}},
            {"MT", new[]{"https://nfe.sefaz.mt.gov.br/nfews/v2/services/NfeStatusServico4","https://homologacao.sefaz.mt.gov.br/nfews/v2/services/NfeStatusServico4"}},
            {"PE", new[]{"https://nfe.sefaz.pe.gov.br/nfe-service/services/NFeStatusServico4","https://nfehomolog.sefaz.pe.gov.br/nfe-service/services/NFeStatusServico4"}},
            {"PR", new[]{"https://nfe.sefa.pr.gov.br/nfe/NFeStatusServico4","https://homologacao.nfe.sefa.pr.gov.br/nfe/NFeStatusServico4"}},
            {"RS", new[]{"https://nfe.sefazrs.rs.gov.br"+R,"https://nfe-homologacao.sefazrs.rs.gov.br"+R}},
            {"SP", new[]{"https://nfe.fazenda.sp.gov.br/ws/nfestatusservico4.asmx","https://homologacao.nfe.fazenda.sp.gov.br/ws/nfestatusservico4.asmx"}},
            {"SVAN", new[]{"https://www.sefazvirtual.fazenda.gov.br"+A,"https://hom.sefazvirtual.fazenda.gov.br"+A}},
            {"SVRS", new[]{"https://nfe.svrs.rs.gov.br"+R,"https://nfe-homologacao.svrs.rs.gov.br"+R}},
            {"SVC-AN", new[]{"https://www.svc.fazenda.gov.br"+A,"https://hom.svc.fazenda.gov.br"+A}},
            {"SVC-RS", new[]{"https://nfe.svrs.rs.gov.br"+R,"https://nfe-homologacao.svrs.rs.gov.br"+R}},
        };

        public static string Autorizador(string uf) { return Proprios.Contains(uf) ? uf : uf == "MA" ? "SVAN" : "SVRS"; }
        public static string Svc(string uf) { return UfSvcRs.Contains(uf) ? "SVC-RS" : "SVC-AN"; }

        // Uma consulta por autorizador e uma por UF na SVC (a ativação da SVC é por UF).
        public static List<Consulta> Consultas(int amb)
        {
            var lista = new Dictionary<string, Consulta>();
            foreach (var p in CUf)
            {
                var aut = Autorizador(p.Key);
                if (!lista.ContainsKey("A:" + aut))
                    lista["A:" + aut] = new Consulta { Chave = "A:" + aut, Url = Urls[aut][amb - 1], CUf = p.Value };
                lista["C:" + p.Key] = new Consulta { Chave = "C:" + p.Key, Url = Urls[Svc(p.Key)][amb - 1], CUf = p.Value };
            }
            return lista.Values.ToList();
        }

        public static Retorno Consultar(Consulta c, int amb, X509Certificate2 cert)
        {
            var envelope = "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<soap12:Envelope xmlns:soap12=\"http://www.w3.org/2003/05/soap-envelope\"><soap12:Body>" +
                "<nfeDadosMsg xmlns=\"" + Wsdl + "\"><consStatServ xmlns=\"" + Nfe + "\" versao=\"4.00\">" +
                "<tpAmb>" + amb + "</tpAmb><cUF>" + c.CUf + "</cUF><xServ>STATUS</xServ>" +
                "</consStatServ></nfeDadosMsg></soap12:Body></soap12:Envelope>";
            var relogio = Stopwatch.StartNew();
            var r = new Retorno();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(c.Url);
                req.Method = "POST";
                req.ContentType = "application/soap+xml; charset=utf-8; action=\"" + Wsdl + "/nfeStatusServicoNF\"";
                req.ClientCertificates.Add(cert);
                req.KeepAlive = false;
                req.AllowAutoRedirect = false;   // o certificado nunca segue um redirecionamento para outro servidor
                req.Timeout = req.ReadWriteTimeout = 20000;
                var corpo = Encoding.UTF8.GetBytes(envelope);
                using (var s = req.GetRequestStream()) s.Write(corpo, 0, corpo.Length);
                using (var resp = req.GetResponse())
                using (var s = Seguranca.Limitar(resp.GetResponseStream(), Seguranca.LimiteResposta))
                {
                    var ret = Seguranca.LerXml(s).Descendants(Nfe + "retConsStatServ").FirstOrDefault();
                    if (ret == null) throw new InvalidDataException("Resposta sem retConsStatServ.");
                    r.CStat = (string)ret.Element(Nfe + "cStat");
                    r.Motivo = (string)ret.Element(Nfe + "xMotivo");
                }
            }
            catch (Exception e)
            {
                var partes = new List<string>();
                for (var x = e; x != null; x = x.InnerException) partes.Add(x.Message);
                r.Motivo = string.Join(" > ", partes);
            }
            r.Ms = relogio.ElapsedMilliseconds;
            r.Em = DateTime.Now;
            return r;
        }
    }
}
