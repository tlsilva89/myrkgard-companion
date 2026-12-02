# Myrkgard Companion

**Myrkgard Companion** é um medidor de DPS, agenda de eventos e companion para **AION 2** no **Linux e Windows**, construído 100% em código próprio (**C# / .NET 10 + Avalonia UI**), com captura passiva de rede (`libpcap` no Linux, `Npcap` no Windows). Não lê nem altera a memória ou os arquivos do jogo. Projeto independente, sem afiliação com a NCSoft.

## Download

Baixe o pacote do seu sistema na página **Releases** do GitHub. Cada pacote traz **um único executável** (interface + motor juntos), sem precisar instalar o .NET.

| Sistema | Pacote | Precisa |
|---|---|---|
| Windows 10/11 (x64) | `MyrkgardCompanion-<versão>-win-x64.zip` | [Npcap](https://npcap.com) |
| Linux (x64) | `MyrkgardCompanion-<versão>-linux-x64.tar.gz` | `libpcap`, X11/XWayland para o overlay |

### Windows

1. Instale o **Npcap** deixando desmarcada a opção *"Restrict Npcap driver's access to Administrators only"*.
2. Extraia o `.zip` numa pasta sua (ex.: `Documentos\Myrkgard`) e abra `MyrkgardCompanion.exe`.
3. Jogue o AION 2 em **tela cheia sem bordas** ou janela (tela cheia exclusiva cobre o overlay).

### Linux

```bash
tar xzf MyrkgardCompanion-<versão>-linux-x64.tar.gz && cd MyrkgardCompanion-<versão>-linux-x64
sudo setcap cap_net_raw,cap_net_admin+eip ./MyrkgardCompanion   # captura sem root
./MyrkgardCompanion
```

Para instalar pelo repositório, com atualização automática e atalho no menu, veja [Instalação pelo repositório](#instalação-pelo-repositório-linux).

## Como funciona

* **Painel**: abre sempre, com ou sem o jogo (ótimo para uma segunda tela).
* **Overlay**: aparece **somente com o AION 2 em foco** e some no Alt+Tab. Travado (🔒), o mouse atravessa para o jogo e só o cadeado continua clicável.
* **Configurações**: posição, tamanho, trava, transparência e opções ficam em `config/`, **ao lado do executável**, e voltam iguais ao reabrir. Se a pasta não permitir escrita, elas vão para `%APPDATA%\myrkgard` (Windows) ou `~/.config/myrkgard` (Linux).
* `--demo` abre um combate simulado, sem o jogo e sem captura.

## Arquitetura

Monorepo em Clean Architecture (`.NET 10`, `Directory.Build.props`, `MyrkgardCompanion.slnx`):

```text
├── backend/
│   ├── src/
│   │   ├── MyrkgardCompanion.Domain/          # Núcleo puro (Entities, Enums, ValueObjects, Events, Interfaces)
│   │   ├── MyrkgardCompanion.Application/     # Combate, DPS/HPS, HP, chefes/enrage, eventos, pets, treino e demo
│   │   ├── MyrkgardCompanion.Infrastructure/  # Captura libpcap/Npcap, parser TCP 13328, SQLite, dados JSON, kisk.app
│   │   └── MyrkgardCompanion.Probe/           # CLI de diagnóstico (--self-test, --list-devices, --demo, --events, --record/--replay)
│   └── tests/
│       └── MyrkgardCompanion.UnitTests/       # Testes unitários xUnit
├── frontend/
│   └── MyrkgardCompanion.App/                 # UI Avalonia 12 + CommunityToolkit.Mvvm
│       └── Core/Platform/{Linux,Windows}/     # Overlay (click-through) e foco do jogo, nativos por sistema
├── launcher/myrkgard-companion.c              # Launcher Linux (capabilities ambient + auto-update)
├── packaging/                                 # Scripts de instalação Linux pelo repositório
├── tools/                                     # ui-snapshot (headless), linux/grant-capture.sh
└── .github/workflows/ci.yml                   # Build e testes Linux + Windows, binários e Release
```

## Build e testes

```bash
dotnet build MyrkgardCompanion.slnx -c Release
dotnet test MyrkgardCompanion.slnx -c Release
dotnet run --project frontend/MyrkgardCompanion.App -c Release -- --demo

# executável único, igual ao do Release
dotnet publish frontend/MyrkgardCompanion.App -c Release -r win-x64   --self-contained true -o dist/release/win-x64
dotnet publish frontend/MyrkgardCompanion.App -c Release -r linux-x64 --self-contained true -o dist/release/linux-x64
```

Uma tag `vX.Y.Z` enviada ao GitHub gera a Release com os dois pacotes e o `SHA256SUMS.txt`.

## Instalação pelo repositório (Linux)

```bash
packaging/update.sh            # publica o app em dist/app/MyrkgardCompanion
packaging/setup-caps.sh        # compila bin/myrkgard-companion e aplica CAP_NET_RAW/CAP_NET_ADMIN (pede senha 1x)
packaging/install-desktop.sh   # adiciona "Myrkgard Companion" ao menu de aplicativos
```

Abra pelo menu ou com `bin/myrkgard-companion` (`--demo` para o modo simulado). Para abrir e fechar junto com o jogo, use nas opções de inicialização do AION 2 na Steam:

```
/caminho/myrkgard-companion/packaging/steam-launch.sh gamemoderun %command%
```

## Licenças

Código próprio. As fontes Cinzel, Barlow Semi Condensed e Saira Condensed são distribuídas sob a SIL Open Font License (textos em `licenses/fonts/`).

Documentação técnica e decisões: [.claude/claude.md](.claude/claude.md).
