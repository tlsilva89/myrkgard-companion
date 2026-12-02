# Achados — índice

Fatos verificados durante a engenharia reversa do AionFlex 2.221.2. Cada arquivo cita a fonte
(offset no binário, arquivo descompilado:linha ou comando).

| # | Arquivo | Resumo |
|---|---|---|
| 01 | [01-formato-instalador-inno67.md](01-formato-instalador-inno67.md) | Formato binário do Inno Setup 6.7 (offset table v2, header de criptografia, blocos, LZMA2, filtro de CALL) |
| 02 | [02-inventario-aplicacao.md](02-inventario-aplicacao.md) | O que o instalador instala: 1457 arquivos, runtime, dependências e versões, dados, atalhos |
| 03 | [03-arquitetura.md](03-arquitetura.md) | Camadas Core/Application/Infrastructure/UI, namespaces, composição via DI, fluxo de dados |
| 04 | [04-dependencias-windows.md](04-dependencias-windows.md) | **Tudo que é Windows-only** e o equivalente Linux (P/Invoke, WMI, DPAPI, Npcap, WPF, fontes) |
| 05 | [05-captura-e-protocolo.md](05-captura-e-protocolo.md) | Captura (filtros BPF, deduplicação TCP), remontagem de stream, frames de túnel, parsers |
| 06 | [06-rede-backend-licenciamento.md](06-rede-backend-licenciamento.md) | Endpoints, Firebase, entitlement JWT, HWID, consentimento, telemetria, atualizador |
| 07 | [07-ui.md](07-ui.md) | Janelas, overlays, temas, ViewModels e o quanto cada parte depende do WPF |
| 08 | [08-validacao-linux.md](08-validacao-linux.md) | Resultados dos testes no Linux e, desde a T19, no Windows (o que já funciona e o que falha) |
| 09 | [09-ambiente-jogo-linux.md](09-ambiente-jogo-linux.md) | Como o AION 2 roda no Linux (Proton, pressure-vessel, rede, processo, Wayland) |
| 10 | [10-recursos-do-app.md](10-recursos-do-app.md) | **Inventário de recursos** do app (ajuda oficial + features por plano) e status no port |

## Resumo executivo

* O instalador é **Inno Setup 6.7.0**. Nenhuma ferramenta pública no Linux o extrai (o innoextract
  vai até a 6.4), então escrevemos um extrator próprio. Ele confere o SHA-256 de cada arquivo.
* O app é **.NET 8 WPF self-contained**, com 4 assemblies próprios e sem ofuscação.
  **Core, Application e Infrastructure têm como alvo `net8.0` puro** e rodam no Linux sem modificação
  (validado).
* O que é específico de Windows fica quase todo na **UI** (WPF + 58 P/Invokes `user32`). No backend
  há só 4 pontos: HWID via WMI, cache via DPAPI, detecção de janela e verificação Authenticode.
* A captura usa **SharpPcap/libpcap**, que é nativo no Linux. Precisa de `CAP_NET_RAW` e de uma
  política de interfaces própria, porque no Linux a libpcap expõe pseudo-devices.
* O app é **passivo**: só lê pacotes TCP (porta 13328). Não lê memória do jogo.
