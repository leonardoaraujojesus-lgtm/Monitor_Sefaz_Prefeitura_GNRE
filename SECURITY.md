# Política de segurança

## Reportar uma vulnerabilidade

Use **Security > Report a vulnerability** (aviso privado) em [https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE/security](https://github.com/leonardoaraujojesus-lgtm/Monitor_Sefaz_Prefeitura_GNRE/security). Se não estiver disponível, abra uma issue **sem detalhes sensíveis** pedindo um canal privado. Nunca anexe certificados, senhas ou dados fiscais.

## O que o programa faz com o certificado A1

- Lê certificados do repositório do Windows ou de um `.pfx` escolhido pelo usuário. A chave privada nunca é exportada nem gravada pelo programa.
- "Lembrar" grava o caminho do `.pfx` e a senha cifrada com DPAPI (`DataProtectionScope.CurrentUser`) em `%LOCALAPPDATA%\PainelSefaz\certificado.cfg`. Quem tiver acesso à sessão do mesmo usuário do Windows consegue ler; para esquecer, apague o arquivo ou desmarque "Lembrar" ao abrir o `.pfx`.
- O certificado só é apresentado em HTTPS e a servidor `.gov.br`, do cadastro padrão (ou mesmo domínio de provedor do cadastro padrão) ou autorizado pelo usuário (lista `HostsAutorizados` no JSON do cadastro). Redirecionamentos não são seguidos.
- A validação do certificado do servidor usa a do Windows (TLS 1.2). Não há bypass de validação.

## Endurecimentos aplicados na revisão de 17/12/2026

| Risco | Correção |
|---|---|
| Certificado A1 apresentado a servidor arbitrário (cadastro editado, URL digitada) | Lista de servidores confiáveis + confirmação do usuário; só HTTPS |
| Identificador `{slug}` manipulando o servidor da URL (ex.: `x.com/`, `a@b`) | Validação estrita (`A-Z a-z 0-9 . _ -`); URL sem usuário/senha |
| Redirecionamento levando o certificado a outro servidor (NF-e e IBGE) | `AllowAutoRedirect = false` |
| XXE / bomba de entidades em XML de resposta | `DtdProcessing.Prohibit`, `XmlResolver = null`, limite de caracteres |
| Resposta gigante esgotando memória | Limite de leitura (1 MB; 8 MB para malhas do IBGE) |
| Injeção de XML pela UF na consulta GNRE | UF aceita só se for uma das 27 siglas |
| Injeção de fórmula em CSV (`=`, `+`, `-`, `@`) a partir de texto de servidor | Prefixo `'` no campo |
| JSON do IBGE aninhado demais (estouro de pilha) | Limite de profundidade |
| `notepad.exe` procurado no PATH/pasta atual | Caminho completo em `System32` |
| `certificado.cfg` corrompido derrubando o programa | Validação do arquivo |

## Limitações conhecidas

- O executável não é assinado digitalmente.
- A senha lembrada fica acessível a qualquer processo rodando como o mesmo usuário (característica do DPAPI). Em computador compartilhado, não use "Lembrar".
- O arquivo `.pfx` em si continua protegido apenas pela senha dele.
