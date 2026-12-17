using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace PainelSefaz
{
    // Contorno geográfico (longitude/latitude) de um estado ou município, com vários anéis (ilhas, furos).
    class Contorno
    {
        public readonly List<float[]> Aneis = new List<float[]>();   // cada anel: lon0, lat0, lon1, lat1, ...
        public float LonMin = float.MaxValue, LonMax = float.MinValue, LatMin = float.MaxValue, LatMax = float.MinValue;

        public void Adicionar(float[] anel)
        {
            if (anel.Length < 6) return;
            Aneis.Add(anel);
            for (int i = 0; i + 1 < anel.Length; i += 2)
            {
                if (anel[i] < LonMin) LonMin = anel[i];
                if (anel[i] > LonMax) LonMax = anel[i];
                if (anel[i + 1] < LatMin) LatMin = anel[i + 1];
                if (anel[i + 1] > LatMax) LatMax = anel[i + 1];
            }
        }

        public bool Vazio { get { return Aneis.Count == 0; } }

        // Centro do maior anel (por área), usado para posicionar o marcador.
        public float[] Centro()
        {
            float[] melhor = null; double areaMax = -1, cx = 0, cy = 0;
            foreach (var r in Aneis)
            {
                double a = 0, sx = 0, sy = 0;
                int n = r.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    double f = (double)r[2 * i] * r[2 * j + 1] - (double)r[2 * j] * r[2 * i + 1];
                    a += f; sx += (r[2 * i] + r[2 * j]) * f; sy += (r[2 * i + 1] + r[2 * j + 1]) * f;
                }
                if (Math.Abs(a) > areaMax && Math.Abs(a) > 0) { areaMax = Math.Abs(a); melhor = r; cx = sx / (3 * a); cy = sy / (3 * a); }
            }
            return melhor == null ? new[] { (LonMin + LonMax) / 2, (LatMin + LatMax) / 2 } : new[] { (float)cx, (float)cy };
        }

        // "lon,lat lon,lat ...|outro anel" (formato dos dados embutidos).
        public static Contorno Decodificar(string texto)
        {
            var c = new Contorno();
            foreach (var anel in texto.Split('|'))
            {
                var pts = anel.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var v = new float[pts.Length * 2];
                for (int i = 0; i < pts.Length; i++)
                {
                    var p = pts[i].Split(',');
                    v[2 * i] = float.Parse(p[0], CultureInfo.InvariantCulture);
                    v[2 * i + 1] = float.Parse(p[1], CultureInfo.InvariantCulture);
                }
                c.Adicionar(v);
            }
            return c;
        }

        static readonly Dictionary<string, Contorno> cacheEstados = new Dictionary<string, Contorno>();
        static readonly Dictionary<string, Contorno> cacheCapitais = new Dictionary<string, Contorno>();

        public static Contorno Estado(string uf)
        {
            string txt; Contorno c;
            lock (cacheEstados)
            {
                if (cacheEstados.TryGetValue(uf, out c)) return c;
                if (!ContornosDados.Estados.TryGetValue(uf, out txt)) return null;
                return cacheEstados[uf] = Decodificar(txt);
            }
        }

        // Capitais vêm embutidas; qualquer outro município do cadastro vem do IBGE (ver ContornosIbge).
        public static Contorno Embutido(string ibge)
        {
            string txt; Contorno c;
            lock (cacheCapitais)
            {
                if (string.IsNullOrEmpty(ibge)) return null;
                if (cacheCapitais.TryGetValue(ibge, out c)) return c;
                if (!ContornosDados.Capitais.TryGetValue(ibge, out txt)) return null;
                return cacheCapitais[ibge] = Decodificar(txt);
            }
        }

        // GeoJSON (FeatureCollection ou Feature, Polygon ou MultiPolygon) -> contorno.
        public static Contorno DeGeoJson(string json)
        {
            var raiz = Json.Analisar(json);
            var c = new Contorno();
            Action<object> geometria = null;
            geometria = g =>
            {
                var d = g as Dictionary<string, object>;
                if (d == null) return;
                var tipo = d.ContainsKey("type") ? d["type"] as string : null;
                var coords = d.ContainsKey("coordinates") ? d["coordinates"] as List<object> : null;
                if (coords == null) return;
                IEnumerable<object> poligonos = tipo == "Polygon" ? (IEnumerable<object>)new object[] { coords } : tipo == "MultiPolygon" ? (IEnumerable<object>)coords : Enumerable.Empty<object>();
                foreach (List<object> pol in poligonos)
                    foreach (List<object> anel in pol)
                    {
                        var v = new List<float>();
                        foreach (List<object> p in anel) { v.Add((float)(double)p[0]); v.Add((float)(double)p[1]); }
                        c.Adicionar(v.ToArray());
                    }
            };
            var rd = raiz as Dictionary<string, object>;
            if (rd == null) return c;
            if (rd.ContainsKey("features"))
                foreach (var f in (List<object>)rd["features"]) { var fd = f as Dictionary<string, object>; if (fd != null && fd.ContainsKey("geometry")) geometria(fd["geometry"]); }
            else if (rd.ContainsKey("geometry")) geometria(rd["geometry"]);
            else geometria(rd);
            return c;
        }
    }

    // Contornos de municípios fora do conjunto embutido: baixados uma vez da API de malhas do IBGE e guardados em disco.
    static class ContornosIbge
    {
        static readonly Dictionary<string, Contorno> memoria = new Dictionary<string, Contorno>();
        static readonly HashSet<string> falhou = new HashSet<string>();

        static bool CodigoValido(string ibge) { return ibge != null && ibge.Length == 7 && ibge.All(ch => ch >= '0' && ch <= '9'); }

        // Só memória e disco; nunca usa a rede (seguro para chamar na thread da tela).
        public static Contorno DoCache(string pasta, string ibge)
        {
            if (!CodigoValido(ibge)) return null;
            lock (memoria)
            {
                Contorno c;
                if (memoria.TryGetValue(ibge, out c)) return c;
                var arq = Path.Combine(pasta, "contornos", ibge + ".json");
                if (!File.Exists(arq)) return null;
                try { c = Contorno.DeGeoJson(File.ReadAllText(arq, Encoding.UTF8)); }
                catch (Exception) { return null; }
                return c.Vazio ? null : (memoria[ibge] = c);
            }
        }

        public static bool JaFalhou(string ibge) { lock (memoria) return falhou.Contains(ibge); }

        // Baixa do IBGE (chamar fora da thread da tela). Devolve null se não conseguir; não tenta de novo na mesma sessão.
        public static Contorno Baixar(string pasta, string ibge)
        {
            if (!CodigoValido(ibge)) return null;
            var c = DoCache(pasta, ibge);
            if (c != null) return c;
            lock (memoria) if (falhou.Contains(ibge)) return null;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://servicodados.ibge.gov.br/api/v3/malhas/municipios/" + ibge +
                    "?formato=application/vnd.geo%2Bjson&qualidade=intermediaria");
                req.Timeout = req.ReadWriteTimeout = 20000;
                req.AllowAutoRedirect = false;
                req.UserAgent = "PainelSefaz/1.0";
                string json;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var s = new StreamReader(Seguranca.Limitar(resp.GetResponseStream(), 8 * Seguranca.LimiteResposta), Encoding.UTF8))
                    json = s.ReadToEnd();
                c = Contorno.DeGeoJson(json);
                if (c.Vazio) throw new InvalidDataException("sem geometria");
                Directory.CreateDirectory(Path.Combine(pasta, "contornos"));
                File.WriteAllText(Path.Combine(pasta, "contornos", ibge + ".json"), json, Encoding.UTF8);
                lock (memoria) memoria[ibge] = c;
                return c;
            }
            catch (Exception)
            {
                lock (memoria) falhou.Add(ibge);
                return null;
            }
        }
    }

    // Leitor mínimo de JSON (objeto, lista, número, texto, booleano, nulo), suficiente para GeoJSON.
    static class Json
    {
        public static object Analisar(string s)
        {
            int i = 0;
            var v = Valor(s, ref i, 0);
            return v;
        }

        static void Espaco(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        const int ProfundidadeMaxima = 64;   // GeoJSON real tem 4 ou 5 níveis; evita estouro de pilha com JSON malformado

        static object Valor(string s, ref int i, int nivel)
        {
            if (nivel > ProfundidadeMaxima) throw new FormatException("JSON aninhado demais.");
            Espaco(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON incompleto.");
            char ch = s[i];
            if (ch == '{')
            {
                var d = new Dictionary<string, object>(); i++;
                Espaco(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Espaco(s, ref i);
                    var chave = Texto(s, ref i);
                    Espaco(s, ref i);
                    if (s[i++] != ':') throw new FormatException("Esperado ':'.");
                    d[chave] = Valor(s, ref i, nivel + 1);
                    Espaco(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException("Esperado ',' ou '}'.");
                }
            }
            if (ch == '[')
            {
                var l = new List<object>(); i++;
                Espaco(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Valor(s, ref i, nivel + 1));
                    Espaco(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException("Esperado ',' ou ']'.");
                }
            }
            if (ch == '"') return Texto(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int ini = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == ini) throw new FormatException("Valor JSON inválido na posição " + i + ".");
            return double.Parse(s.Substring(ini, i - ini), CultureInfo.InvariantCulture);
        }

        static string Texto(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("Esperado texto.");
            var sb = new StringBuilder(); i++;
            while (s[i] != '"')
            {
                if (s[i] == '\\')
                {
                    i++;
                    switch (s[i])
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; break;
                        default: sb.Append(s[i]); break;
                    }
                }
                else sb.Append(s[i]);
                i++;
            }
            i++;
            return sb.ToString();
        }
    }
}
