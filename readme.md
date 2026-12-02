# Myrkgard Companion

**Myrkgard Companion** é um medidor de DPS, agenda de eventos e companion multiplataforma para **AION 2**, construído 100% em código próprio (**C# / .NET 10 + Avalonia UI**), com captura passiva via `libpcap`. Projeto independente, sem afiliação com a NCSoft.

## Arquitetura

Monorepo organizado em Clean Architecture (`.NET 10`, `Directory.Build.props`, `MyrkgardCompanion.slnx`):

```text
├── backend/
│   ├── src/
│   │   ├── MyrkgardCompanion.Domain/          # Núcleo puro (Entities, Enums, ValueObjects, Events, Interfaces)
│   │   ├── MyrkgardCompanion.Application/     # Serviços de combate, DPS/HPS, HP, chefes/enrage, eventos, pets e demo
│   │   ├── MyrkgardCompanion.Infrastructure/  # Captura libpcap, remontagem/parser TCP 13328, dados JSON e cliente kisk.app
│   │   └── MyrkgardCompanion.Probe/           # CLI headless (--self-test, --list-devices, --demo, --events)
│   └── tests/
│       └── MyrkgardCompanion.UnitTests/       # Testes unitários xUnit
├── frontend/
│   └── MyrkgardCompanion.App/                 # UI Avalonia 12 + CommunityToolkit.Mvvm (com Core/{Config,Layout,Shared,Services})
├── launcher/
│   └── myrkgard-companion.c                   # Launcher nativo Linux (capabilities ambient + auto-update + exec)
├── packaging/                                 # update.sh, setup-caps.sh, install-desktop.sh, steam-launch.sh
└── tools/                                     # ui-snapshot (headless Skia), linux/grant-capture.sh
```

## Build e testes

```bash
dotnet build MyrkgardCompanion.slnx -c Release
dotnet test MyrkgardCompanion.slnx -c Release
dotnet run --project frontend/MyrkgardCompanion.App -c Release -- --demo
```

## Instalação (Linux)

```bash
packaging/update.sh            # publica o app em dist/app/MyrkgardCompanion
packaging/setup-caps.sh        # compila bin/myrkgard-companion e aplica CAP_NET_RAW/CAP_NET_ADMIN (pede senha 1x)
packaging/install-desktop.sh   # adiciona "Myrkgard Companion" ao menu de aplicativos
```

Abra pelo menu ou com `bin/myrkgard-companion` (`--demo` para o modo simulado). Para abrir e fechar junto com o jogo, use nas opções de inicialização do AION 2 na Steam:

```
/caminho/myrkgard-companion/packaging/steam-launch.sh gamemoderun %command%
```

Documentação técnica e decisões: [.claude/claude.md](.claude/claude.md).
