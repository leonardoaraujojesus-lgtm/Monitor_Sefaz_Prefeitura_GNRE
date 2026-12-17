using System;
using System.Linq;

namespace PainelSefaz
{
    // URLs de web service de NFS-e de prefeituras (capitais e maiores municípios de cada UF).
    // Fonte: ACBrNFSeXServicos.ini do Projeto ACBr (github.com/frones/ACBr), lido em 16/12/2026.
    // Os endereços dependem do que o ACBr tem registrado: municípios que migraram para o emissor nacional
    // ou trocaram de provedor depois da última atualização podem estar desatualizados. Confira com "Testar selecionado".
    static class MunicipiosNfse
    {
        // IBGE|Nome|UF|capital|provedor|versão|URL produção|URL homologação|URL comum do provedor|nota da fonte
        static readonly string[] Dados = {
            "1200401|Rio Branco|AC|1|Abaco||https://nota.riobranco.ac.gov.br/servlet/arecepcionarloterps|https://homologa.e-nfs.com.br/riobranco/servlet/arecepcionarloterps|0|",
            "1200203|Cruzeiro do Sul|AC|0|Betha||https://e-gov.betha.com.br/e-nota-contribuinte-ws/recepcionarLoteRps|https://e-gov.betha.com.br/e-nota-contribuinte-test-ws/recepcionarLoteRps|1|",
            "1200500|Sena Madureira|AC|0|Betha||https://e-gov.betha.com.br/e-nota-contribuinte-ws/recepcionarLoteRps|https://e-gov.betha.com.br/e-nota-contribuinte-test-ws/recepcionarLoteRps|1|",
            "1200609|Tarauacá|AC|0|Betha||https://e-gov.betha.com.br/e-nota-contribuinte-ws/recepcionarLoteRps|https://e-gov.betha.com.br/e-nota-contribuinte-test-ws/recepcionarLoteRps|1|",
            "2704302|Maceió|AL|1|Giss|2.04|https://ws-maceio.giss.com.br/service-ws/nf/nfse-ws|https://v2-ws-homologacao.giss.com.br/service-ws/nf/nfse-ws|0|Atualizado em 17/01/2025",
            "2700300|Arapiraca|AL|0|Abaco||https://www.e-nfs.com.br/arapiraca/servlet/arecepcionarloterps|https://enfs-hom.abaco.com.br/arapiraca/servlet/arecepcionarloterps|0|",
            "2707701|Rio Largo|AL|0|Kalana||https://www.kalana.com.br/wsnfe/recepcionarLoteRps||1|Atualizado em 20/09/2024",
            "2706703|Penedo|AL|0|Tributus|2.04|https://www.tributosmunicipais.com.br/nfse/api/||1|",
            "1600303|Macapá|AP|1|ISSNet|2.04|https://nfse.issnetonline.com.br/abrasf204/macapa/nfse.asmx|https://www.issnetonline.com.br/homologaabrasf/webservicenfse204/nfse.asmx|0|Atualizado em 09/05/2023",
            "1600600|Santana|AP|0|Fiorilli|2.00|http://tributossantana.transparenciabr.net:5662/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|",
            "1600402|Mazagão|AP|0|Fiorilli|2.00|http://tributos.siaficmazagao.net:5661/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|",
            "1302603|Manaus|AM|1|Abaco|1.01|https://nfse-prd.manaus.am.gov.br/nfse/servlet/arecepcionarloterps|https://nfsev-prd.manaus.am.gov.br/nfsev/servlet/arecepcionarloterps|0|",
            "1301902|Itacoatiara|AM|0|Fiorilli|2.00|http://187.61.97.69:8080/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|Incluído em 21/05/2024",
            "1304203|Tefé|AM|0|Fiorilli||http://tributos.tefe.am.gov.br:5656/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|",
            "2927408|Salvador|BA|1|ISSSalvador||https://nfse.salvador.ba.gov.br/rps/ENVIOLOTERPS/EnvioLoteRPS.svc|https://notahml.salvador.ba.gov.br/rps/ENVIOLOTERPS/EnvioLoteRPS.svc|0|",
            "2910800|Feira de Santana|BA|0|WebISS|2.02|https://feiradesantanaba.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|Atualizado em 15/09/2022",
            "2933307|Vitória da Conquista|BA|0|EL|2.04|https://ba-vitoriadaconquista-pm-nfs-backend.cloud.el.com.br/producao/NfseWSService||0|Atualizado em 03/11/2023",
            "2905701|Camaçari|BA|0|ISSCamacari|2.01|https://nfse.camacari.ba.gov.br/nfse/ws|http://201.18.232.29/nfse/ws|0|Atualizado em 14/10/2024",
            "2304400|Fortaleza|CE|1|ISSFortaleza||https://iss.fortaleza.ce.gov.br/grpfor-iss/ServiceGinfesImplService|http://isshomo.sefin.fortaleza.ce.gov.br/grpfor-iss/ServiceGinfesImplService|0|",
            "2307304|Juazeiro do Norte|CE|0|SpeedGov||http://www.speedgov.com.br/wsjun/Nfes|http://speedgov.com.br/wsmod/Nfes|0|Atualizado em 25/11/2022",
            "2307650|Maracanaú|CE|0|SpeedGov||http://www.speedgov.com.br/wsmar/Nfes|http://speedgov.com.br/wsmod/Nfes|0|",
            "2312908|Sobral|CE|0|SpeedGov||http://www.speedgov.com.br/wssbr/Nfes|http://speedgov.com.br/wsmod/Nfes|0|Incluído em 24/03/2023",
            "5300108|Brasília|DF|1|ISSNet|2.04|https://df.issnetonline.com.br/webservicenfse204/nfse.asmx|https://www.issnetonline.com.br/homologaabrasf/webservicenfse204/nfse.asmx|0|Atualizado em 11/09/2024",
            "3205309|Vitória|ES|1|ISSVitoria|2.00|https://wsnfse.vitoria.es.gov.br/producao/NotaFiscalService.asmx|https://wsnfse.vitoria.es.gov.br/homologacao/NotaFiscalService.asmx|0|Atualizado em 25/11/2022",
            "3205002|Serra|ES|0|SmarAPD|2.04|https://tributacao.serra.es.gov.br:8080/tbserra/services/Abrasf24|https://homologanfe.serra.es.gov.br:8080/tbserra/services/Abrasf24|0|Atualizado em 14/05/2024",
            "3205200|Vila Velha|ES|0|SmarAPD|2.03|https://tributacao.vilavelha.es.gov.br/tbw/services/Abrasf23||0|Atualizado em 28/10/2022",
            "3201308|Cariacica|ES|0|SmarAPD|2.03|https://sistemas.cariacica.es.gov.br/tbw/services/Abrasf23|https://servicos.cariacica.es.gov.br/tbwhomologacao/services/Abrasf23|0|Atualizado em 13/11/2024",
            "5208707|Goiânia|GO|1|ISSGoiania|2.00|https://nfse.goiania.go.gov.br/ws/nfse.asmx||0|",
            "5201405|Aparecida de Goiânia|GO|0|ISSNet|2.04|https://nfse.issnetonline.com.br/abrasf204/aparecidadegoiania/nfse.asmx|https://www.issnetonline.com.br/homologaabrasf/webservicenfse204/nfse.asmx|0|Atualizado em 29/03/2023",
            "5201108|Anápolis|GO|0|ISSNet|2.04|https://nfse.issnetonline.com.br/abrasf204/anapolis/nfse.asmx|https://www.issnetonline.com.br/homologaabrasf/webservicenfse204/nfse.asmx|0|Atualizado em 23/01/2023",
            "5200258|Águas Lindas de Goiás|GO|0|Ginfes||https://producao.ginfes.com.br/ServiceGinfesImpl|https://homologacao.ginfes.com.br/ServiceGinfesImpl|1|Atualizado em 21/12/2022",
            "2111300|São Luís|MA|1|ISSDSF|1.01|https://sistemas.semfaz.saoluis.ma.gov.br/WsNFe2/LoteRps|https://beta.semfaz.saoluis.ma.gov.br/WsNFe2/LoteRps|0|Atualizado em 23/05/2023",
            "2105302|Imperatriz|MA|0|Actcon|2.02|https://nfse-ma-imperatriz.portalfacil.com.br/nfseserv/webservice/servicos|https://nfse-ma-imperatriz.portalfacil.com.br/homologacao/webservice/servicos|0|Incluído em 01/11/2021",
            "2112209|Timon|MA|0|SpeedGov||http://www.speedgov.com.br/wstim/Nfes|http://speedgov.com.br/wsmod/Nfes|0|Atualizado em 07/03/2025",
            "2103000|Caxias|MA|0|Fiorilli|2.00|http://177.105.209.118:8080/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|",
            "5103403|Cuiabá|MT|1|ISSNet|2.04|https://wscuiaba.issnetonline.com.br/webservicenfse204/nfse.asmx|https://www.issnetonline.com.br/homologaabrasf/webservicenfse204/nfse.asmx|0|Atualizado em 05/12/2023",
            "5108402|Várzea Grande|MT|0|Abaco||https://www.e-nfs.com.br/varzeagrande/servlet/arecepcionarloterps|https://homologa.e-nfs.com.br/varzeagrande/servlet/arecepcionarloterps|0|",
            "5107602|Rondonópolis|MT|0|Agili||https://blue.rondonopolis.mt.gov.br/api/EnviarLoteRps||0|Atualizado em 02/10/2023",
            "5107909|Sinop|MT|0|Coplan|2.01|https://www.gp.srv.br/tributario/sinop/anfse_web_service|https://www.gp.srv.br/tributario/homologacao/anfse_web_service|0|Atualizado em 15/06/2022",
            "5002704|Campo Grande|MS|1|ISSDSF||http://issdigital.pmcg.ms.gov.br/WsNFe2/LoteRps.jws|http://treinamento.dsfweb.com.br/WsNFe2/LoteRps.jws|0|",
            "5003702|Dourados|MS|0|Betha|2.02|http://e-gov.betha.com.br/e-nota-contribuinte-ws/nfseWS|http://e-gov.betha.com.br/e-nota-contribuinte-test-ws/nfseWS|0|Atualizado em 29/11/2023",
            "5008305|Três Lagoas|MS|0|Fiorilli|2.00|http://pmtreslagoas.rcmsuporte.com.br:8085/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|Atualizado em 26/02/2025",
            "5003207|Corumbá|MS|0|Fiorilli|2.00|http://nfse.corumba.ms.gov.br:8080/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|Atualizado em 01/03/2023",
            "3106200|Belo Horizonte|MG|1|BHISS||https://bhissdigitalws.pbh.gov.br/bhiss-ws/nfse|https://bhisshomologaws.pbh.gov.br/bhiss-ws/nfse|0|Atualizado em 31/10/2023",
            "3170206|Uberlândia|MG|0|PRODAUB|2.04|https://nfsews.uberlandia.mg.gov.br:8003/nfse-ws/soap/nfse.wsdl|https://nfsews-hml.uberlandia.mg.gov.br:8003/nfse-ws/soap/nfse.wsdl|0|Atualizado em 10/06/2024",
            "3118601|Contagem|MG|0|Ginfes||https://producao.ginfes.com.br/ServiceGinfesImpl|https://homologacao.ginfes.com.br/ServiceGinfesImpl|1|",
            "3136702|Juiz de Fora|MG|0|fintelISS|2.00|https://nfse.pjf.mg.gov.br:4431/WebService.asmx|https://nfse.homologacao.pjf.mg.gov.br:4432/WebService.asmx|0|",
            "1501402|Belém|PA|1|Siat||http://siat.belem.pa.gov.br:8180/WsNFe/LoteRps|http://siat.notahomologa.belem.pa.gov.br:8180/WsNFe/LoteRps|0|",
            "1500800|Ananindeua|PA|0|Desenvolve|2.03|https://ananindeua-pa.desenvolvecidade.com.br/nfsd/IntegracaoNfsd|https://hml-01-ananindeua-pa.desenvolvecidade.com.br/nfsd/IntegracaoNfsd|0|Atualizado em 03/03/2023",
            "1506807|Santarém|PA|0|SiapSistemas|2.03|https://santarem.siapsistemas.com.br/rps/servlet/arecepcionarloterps|https://santarem.siapsistemas.com.br/rpshomologa/servlet/arecepcionarloterps|0|Atualizado em 08/02/2022",
            "1504208|Marabá|PA|0|PadraoNacional||https://sefin.nfse.gov.br/sefinnacional|https://sefin.producaorestrita.nfse.gov.br/SefinNacional|1|Incluído em 27/02/2023",
            "2507507|João Pessoa|PB|1|DSF|2.03|https://receita.joaopessoa.pb.gov.br/notafiscal-abrasfv203-ws/NotaFiscalSoap|https://serem-hml.joaopessoa.pb.gov.br/notafiscal-abrasfv203-ws/NotaFiscalSoap|0|",
            "2504009|Campina Grande|PB|0|WebISS|2.02|https://campinagrandepb.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "2510808|Patos|PB|0|WebISS|2.02|https://patospb.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "2501807|Bayeux|PB|0|ISSIntel||https://bayeux-pb.issintegra.com.br/webservices/abrasf/api|https://bayeux-pb.treino-issintegra.com.br/webservices/abrasf/api|0|Incluído em 22/01/2024",
            "4106902|Curitiba|PR|1|ISSCuritiba||https://isscuritiba.curitiba.pr.gov.br/Iss.NfseWebService/Nfsews.asmx|https://piloto-iss.curitiba.pr.gov.br/nfse_ws/NfseWs.asmx|0|Atualizado em 05/06/2024",
            "4113700|Londrina|PR|0|SigISS|1.03|https://iss.londrina.pr.gov.br/ws/v1_03/sigiss_ws.php|http://testeiss.londrina.pr.gov.br/ws/v1_03/sigiss_ws.php|0|Atualizado em 29/11/2021",
            "4115200|Maringá|PR|0|ISSe|2.01|https://nfse-ws.ecity.maringa.pr.gov.br/MaringaNfse.asmx|https://nfse-ws.hom-ecity.maringa.pr.gov.br/MaringaNfse.asmx|0|Atualizado em 11/02/2025",
            "4119905|Ponta Grossa|PR|0|EloTech|2.03|https://pontagrossa.iss.elotech.com.br/iss-ws/nfse203.wsdl|https://pontagrossa.iss.elotech.com.br/iss-ws/nfse203.wsdl|0|",
            "2611606|Recife|PE|1|ISSRecife||https://nfse.recife.pe.gov.br/WSNacional/nfse_v01.asmx||0|",
            "2607901|Jaboatão dos Guararapes|PE|0|Tinus||http://www.tinus.com.br/csp/jaboatao/WSNFSE.RecepcionarLoteRps.cls|http://www2.tinus.com.br/csp/testejab/WSNFSE.RecepcionarLoteRps.cls|0|",
            "2611101|Petrolina|PE|0|EL|2.04|http://pe-petrolina-pm-nfs-backend.cloud.el.com.br/nfse/NfseWSService|http://177.11.214.253:7081/ELNfse-0.0.1-SNAPSHOT/NfseWSService|0|",
            "2604106|Caruaru|PE|0|Ginfes||https://producao.ginfes.com.br/ServiceGinfesImpl|https://homologacao.ginfes.com.br/ServiceGinfesImpl|1|",
            "2211001|Teresina|PI|1|ISSDSF||https://www.issdigitalthe.com.br/WsNFe2/LoteRps.jws|http://treinamento.dsfweb.com.br/WsNFe2/LoteRps.jws|0|",
            "2207702|Parnaíba|PI|0|Fiorilli|2.00|http://notafiscal.parnaiba.pi.gov.br:8084/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|Atualizado em 30/11/2023",
            "2208007|Picos|PI|0|ISSIntel||https://picos-pi.issintel.com.br/webservices/abrasf/api|https://picos.pi.treino-issintel.com.br/webservices/abrasf/api|0|",
            "3304557|Rio de Janeiro|RJ|1|ISSRio||https://notacarioca.rio.gov.br/WSNacional/nfse.asmx|https://notacariocahom.rio.gov.br/WSNacional/nfse.asmx|0|Atualizado em 29/03/2022",
            "3304904|São Gonçalo|RJ|0|SimplISS|2.03|https://wssaogoncalo.simplissweb.com.br/nfseservice.svc|https://wshomologacaoabrasf1.simplissweb.com.br/nfseservice.svc|0|Atualizado em 19/10/2021",
            "3301702|Duque de Caxias|RJ|0|ISSNet|2.04|https://nfse.issnetonline.com.br/abrasf204/duquedecaxias/nfse.asmx|https://www.issnetonline.com.br/homologaabrasf/webservicenfse204/nfse.asmx|0|Atualizado em 28/03/2023",
            "3303500|Nova Iguaçu|RJ|0|ISSDSF||http://www.nfse.novaiguacu.rj.gov.br/WsNFe2/LoteRps.jws|https://testcert.novaiguacu.rj.gov.br/WsNFe2/LoteRps.jws|0|Atualizado em 27/09/2022",
            "2408102|Natal|RN|1|ISSNatal||https://wsnfsev1.natal.rn.gov.br:8444/axis2/services/NfseWSServiceV1/|https://wsnfsev1homologacao.natal.rn.gov.br:8443/axis2/services/NfseWSServiceV1/|0|",
            "2408003|Mossoró|RN|0|Tinus||http://www.tinus.com.br/csp/mossoro/WSNFSE.RecepcionarLoteRps.cls|http://www2.tinus.com.br/csp/testemos/WSNFSE.RecepcionarLoteRps.cls|0|",
            "2403251|Parnamirim|RN|0|Tinus|1.01|http://www.tinus.com.br/csp/parnamirim/WSNFSE.RecepcionarLoteRps.cls|http://www2.tinus.com.br/csp/testepar/WSNFSE.RecepcionarLoteRps.cls|0|",
            "2412005|São Gonçalo do Amarante|RN|0|Tinus||http://www.tinus.com.br/csp/saogoncalo/WSNFSE.RecepcionarLoteRps.cls|http://www2.tinus.com.br/csp/testegon/WSNFSE.RecepcionarLoteRps.cls|0|",
            "4314902|Porto Alegre|RS|1|BHISS||https://nfe.portoalegre.rs.gov.br/bhiss-ws/nfse|https://nfse-hom.procempa.com.br/bhiss-ws/nfse|0|",
            "4305108|Caxias do Sul|RS|0|Infisc|1.01|https://nfse.caxias.rs.gov.br/services/nfse/ws/Servicos|https://nfsehomol.caxias.rs.gov.br/services/nfse/ws/Servicos|0|",
            "4304606|Canoas|RS|0|Infisc|2.03|https://nfse.canoas.rs.gov.br/services/nfse/ws/Servicos|https://canoas-homol.infisc.com.br/services/nfse/ws/Servicos|0|Atualizado em 08/03/2024",
            "4314407|Pelotas|RS|0|Asten|2.02|https://ws.pelotas.rs.gov.br/wsnfse/NfseWSISAPI.dll/soap/INfse|https://wshomo.pelotas.rs.gov.br/wsnfse/NfseWSISAPI.dll/soap/INfse|0|Atualizado em 26/10/2021",
            "1100205|Porto Velho|RO|1|EL|2.04|https://nfse-backend.portovelho.ro.gov.br/producao/NfseWSService||0|Atualizado em 18/10/2023",
            "1100122|Ji-Paraná|RO|0|Fiorilli|2.00|https://nfse.ji-parana.ro.gov.br/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|Atualizado em 18/04/2023",
            "1100023|Ariquemes|RO|0|Fiorilli|2.00|https://nfse.ariquemes.ro.gov.br/IssWeb-ejb/IssWebWS/IssWebWS|http://fi1.fiorilli.com.br:5663/IssWeb-ejb/IssWebWS/IssWebWS|0|Atualizado em 26/07/2021",
            "1100304|Vilhena|RO|0|WebISS|2.02|https://vilhenaro.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "1400100|Boa Vista|RR|1|Saatri|2.03|https://boavista.saatri.com.br/servicos/nfse.svc|https://homologa-boavista.saatri.com.br/servicos/nfse.svc|0|Atualizado em 26/09/2023",
            "1400209|Caracaraí|RR|0|Saatri|2.03|https://caracarai.saatri.com.br/servicos/nfse.svc|https://homologa-caracarai.saatri.com.br/servicos/nfse.svc|0|Atualizado em 26/09/2023",
            "1400050|Alto Alegre|RR|0|Saatri|2.03|https://altoalegrerr.saatri.com.br/servicos/nfse.svc|https://homologa-altoalegrerr.saatri.com.br/servicos/nfse.svc|0|",
            "4205407|Florianópolis|SC|1|SoftPlan||https://nfps-e.pmf.sc.gov.br/api/v1|https://nfps-e-hml.pmf.sc.gov.br/api/v1|0|Atualizado em 02/07/2024",
            "4209102|Joinville|SC|0|Publica||https://nfem.joinville.sc.gov.br/nfse_integracao/Services|https://nfsehomologacao.joinville.sc.gov.br/nfse_integracao/Services|0|Atualizado em 06/11/2024",
            "4202404|Blumenau|SC|0|SimplISS|2.03|https://wsblumenau1.simplissweb.com.br/nfseservice.svc|https://wshomologacaoabrasf1.simplissweb.com.br/nfseservice.svc|0|Atualizado 13/01/2023",
            "4216602|São José|SC|0|IPM|1.01|https://saojose.atende.net/atende.php?pg=rest&service=WNERestServiceNFSe&cidade=padrao|https://saojose.atende.net/atende.php?pg=rest&service=WNERestServiceNFSe&cidade=padrao|0|Atualizado em 16/05/2024",
            "3550308|São Paulo|SP|1|ISSSaoPaulo||https://nfe.prefeitura.sp.gov.br/ws/lotenfe.asmx||0|",
            "3518800|Guarulhos|SP|0|Giss|2.04|https://ws-guarulhos.giss.com.br/service-ws/nf/nfse-ws|https://v2-ws-homologacao.giss.com.br/service-ws/nf/nfse-ws|0|Atualizado em 10/12/2024 (Ginfes trocado por GISS a partir de 01/02/2025)",
            "3509502|Campinas|SP|0|ISSCampinas|2.03|https://novanfse.campinas.sp.gov.br/notafiscal-abrasfv203-ws/NotaFiscalSoap|https://homol-rps.ima.sp.gov.br/notafiscal-abrasfv203-ws/NotaFiscalSoap|0|Atualizado em 18/03/2025",
            "3548708|São Bernardo do Campo|SP|0|Ginfes||https://producao.ginfes.com.br/ServiceGinfesImpl|https://homologacao.ginfes.com.br/ServiceGinfesImpl|1|Atualizado em 19/09/2022",
            "2800308|Aracaju|SE|1|WebISS|2.02|https://aracajuse.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "2804805|Nossa Senhora do Socorro|SE|0|WebISS|2.02|https://nossasenhoradosocorrose.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "2803500|Lagarto|SE|0|Tributus|2.04|https://www.tributosmunicipais.com.br/nfse/api/||1|",
            "2802908|Itabaiana|SE|0|WebISS|2.02|https://itabaianase.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|Incluído em 27/03/2023",
            "1721000|Palmas|TO|1|WebISS|2.02|https://palmasto.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "1702109|Araguaína|TO|0|WebISS|2.02|https://araguainato.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|",
            "1709500|Gurupi|TO|0|WebISS|2.02|https://gurupito.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|Atualizado em 22/03/2022",
            "1718204|Porto Nacional|TO|0|WebISS|2.02|https://portonacionalto.webiss.com.br/ws/nfse.asmx|https://homologacao.webiss.com.br/ws/nfse.asmx|0|"
        };

        static string NomeProvedor(string acbr)
        {
            return string.Equals(acbr, "Giss", StringComparison.OrdinalIgnoreCase) ? "GISS Online"
                 : string.Equals(acbr, "PadraoNacional", StringComparison.OrdinalIgnoreCase) ? "ADN / Sefin Nacional" : acbr;
        }

        public static void Adicionar(Cadastro c)
        {
            foreach (var linha in Dados)
            {
                var p = linha.Split('|');
                string ibge = p[0], nome = p[1], uf = p[2], prov = NomeProvedor(p[4]), versao = p[5], nota = p[9];
                bool capital = p[3] == "1", comum = p[8] == "1";
                if (!c.Provedores.Any(x => string.Equals(x.Nome, prov, StringComparison.OrdinalIgnoreCase)))
                    c.Provedores.Add(new Provedor { Nome = prov, Criterio = "http", Obs = "Provedor conforme o Projeto ACBr. URLs informadas em cada município." });
                var obs = "Fonte: Projeto ACBr (ACBrNFSeXServicos.ini)" + (nota.Length > 0 ? ", " + nota : "") + ". Provedor " + p[4] +
                          (versao.Length > 0 ? ", leiaute " + versao : "") + "." +
                          (comum ? " URL comum a todos os municípios do provedor: mede o provedor, não a prefeitura." : "") +
                          (prov == "ADN / Sefin Nacional" ? " Município no emissor nacional." : "") +
                          " Pode estar desatualizada se o município migrou depois; confira com Testar.";
                var a = c.Alvos.FirstOrDefault(x => x.Ibge == ibge);
                if (a == null)
                {
                    a = new Alvo { Id = "mun-" + ibge, Nome = nome, Uf = uf, Ibge = ibge, Tipo = capital ? Cadastro.TipoCapital : Cadastro.TipoMunicipio, Ativo = true };
                    c.Alvos.Add(a);
                }
                else if (!string.IsNullOrEmpty(a.Provedor) || !string.IsNullOrEmpty(a.UrlProd) || !string.IsNullOrEmpty(a.Slug))
                    continue;   // local já levantado (ex.: Goiânia): não substitui
                a.Provedor = prov; a.UrlProd = p[6]; a.UrlHom = p[7]; a.Criterio = "http"; a.Obs = obs;
            }
        }
    }
}
