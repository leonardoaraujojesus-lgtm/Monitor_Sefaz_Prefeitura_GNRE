# Painel SEFAZ (Monitor_Sefaz_Prefeitura_GNRE)

[![build](https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE/actions/workflows/build.yml/badge.svg)](https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE/actions/workflows/build.yml)

Monitor de disponibilidade para Windows dos serviços fiscais brasileiros, em três abas:

- **NF-e (SEFAZ)**: status do serviço de cada autorizador e da contingência (SVC) das 27 UFs, com mapa do Brasil.
- **NFS-e**: ambiente nacional (ADN e Sefin Nacional), capitais e municípios que você cadastrar, com mapa aprofundado por estado e município.
- **GNRE**: web services nacionais e a configuração de cada UF (habilitada ou fora da GNRE), mais os sistemas próprios de SP (DARE-SP) e ES (DUA).

Usa o certificado digital A1 do próprio usuário (repositório do Windows ou arquivo `.pfx`). Faz só consultas de leitura (status do serviço, WSDL, configuração da UF): **não emite nem envia nota, guia ou dado fiscal**.

![Painel SEFAZ](docs/PainelSefaz_divulgacao.png)

> Projeto independente. Não tem ligação com a SEFAZ, a Receita Federal, a SEFAZ-PE nem com os provedores de NFS-e citados.

## Download

**[⬇ Baixar o PainelSefaz.exe (última versão)](https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE/releases/latest/download/PainelSefaz.exe)**

Ou abra a página de [Releases](https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE/releases/latest) e clique em `PainelSefaz.exe` em **Assets**.

> O botão verde **Code > Download ZIP** e os arquivos "Source code" da release trazem **só o código-fonte**, sem o executável. O `.exe` é gerado automaticamente pelo GitHub Actions e fica apenas na página de Releases.

Precisa do Windows 10/11 (usa o .NET Framework 4.8 que já vem no Windows). Não há instalador: basta executar.

Confira o hash SHA-256 publicado junto da release (`PainelSefaz.exe.sha256`) antes de executar:

```powershell
Get-FileHash .\PainelSefaz.exe -Algorithm SHA256
```

O programa não é assinado digitalmente, então o SmartScreen pode avisar na primeira execução.

## Como usar

1. Escolha o certificado na lista do topo (repositório "Pessoal" do computador ou do usuário) ou use **Abrir .pfx**.
2. Em cada aba, clique em **Consultar** ou ligue o **monitoramento** (intervalo de 3 a 120 minutos).
3. O mapa, a grade e o quadro de detalhe mostram o estado de cada serviço. **Exportar** gera um CSV.

Guia completo (estados, cadastro, GNRE, mapa): [docs/LEIAME.txt](docs/LEIAME.txt).

## Segurança e privacidade

- O certificado A1 só é apresentado em **HTTPS** e a servidores de órgãos de governo (`.gov.br`), do cadastro padrão ou que **você autorizar** explicitamente. Nunca segue redirecionamentos com o certificado.
- A senha do `.pfx` só é guardada se você marcar **Lembrar**, cifrada pelo Windows (DPAPI, só o mesmo usuário nesta máquina lê). Nada sai do seu computador, e o programa não tem telemetria.
- Respostas de servidores têm tamanho limitado, o XML é lido sem DTD/entidades externas e campos do CSV são protegidos contra injeção de fórmula.
- Intervalo mínimo de 3 minutos entre rodadas e 1 s entre chamadas ao mesmo servidor, para não sobrecarregar os serviços públicos.
- O programa **não contorna** proteções anti-robô (Cloudflare, Akamai, Imperva): mostra "Protegido".

Detalhes e como reportar uma vulnerabilidade: [SECURITY.md](SECURITY.md).

**Nunca** coloque arquivos `.pfx`/`.p12`, senhas ou o `certificado.cfg` neste repositório (o `.gitignore` já bloqueia).

## Dados gravados no seu computador

Em `%LOCALAPPDATA%\PainelSefaz`: `certificado.cfg` (se usar "Lembrar"), `nfse_cadastro.json`, `gnre_cadastro.json`, históricos `historico*.csv` e `contornos\` (malhas baixadas do IBGE). Para limpar tudo, apague a pasta.

## Compilar

Requer o SDK do .NET (qualquer versão recente; o projeto mira `net48`):

```powershell
git clone https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE.git
cd Monitor_Sefaz_Prefeitura_GNRE
dotnet build src -c Release
```

O executável fica em `src\bin\Release\net48\PainelSefaz.exe`. Também abre no Visual Studio (`src\PainelSefaz.csproj`).

## Créditos e licenças

- Código: [MIT](LICENSE).
- Mapa do Brasil: [@svg-maps/brazil](https://github.com/VictorCazanave/svg-maps) 2.0.0, Victor Cazanave, CC BY 4.0 (convertido para polígonos).
- Contornos de estados e municípios: malhas do IBGE (servicodados.ibge.gov.br).
- URLs de web services de prefeituras: levantadas do arquivo `ACBrNFSeXServicos.ini` do [Projeto ACBr](https://github.com/frones/ACBr). Podem estar desatualizadas; confira com "Testar selecionado".
