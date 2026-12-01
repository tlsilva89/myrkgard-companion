# 02 — Inventário da aplicação

Fonte: o `TSetupHeader` e as entradas do header (strings em `build/extracted/_setup0_header.bin`),
`build/extracted/_manifest.txt` e `app/AionFlex.deps.json`.

## Metadados do instalador

| Campo | Valor |
|---|---|
| AppName / AppVerName | AionFlex / AionFlex v2.221.2 |
| AppId | `{704348A5-9BDB-455F-97D2-DCED9B1089B7}` |
| Publisher URL / Support | https://aionflex.gg · https://aionflex.gg/shop#faq |
| DefaultDirName | `{localappdata}\Programs\AionFlex` (instalação por usuário, sem admin) |
| AppMutex | `AionFlex_SingleInstance_Mutex` |
| ArchitecturesAllowed | `x64compatible` |
| Pre-install | `taskkill /F /IM AionFlex.exe`. A mensagem pede para fechar pelo ícone na bandeja |
| Desinstalação | Pergunta se deve manter `{localappdata}\AionFlex` (configurações e logs) |
| Atalhos | Menu Iniciar, Desktop (task `desktopicon`), Quick Launch, "Launch AionFlex" no fim |

## Conteúdo: 1457 arquivos, 253,6 MiB

| Categoria | Arquivos | Tamanho |
|---|---:|---:|
| Assemblies e EXEs do AionFlex | 8 | 44,3 MB |
| Runtime .NET 8.0.34 + WindowsDesktop + terceiros | 255 | 146,1 MB |
| Recursos satélite (cs, de, es, fr, it, ja, ko, pl, pt-BR, ru, tr, zh-Hans, zh-Hant) | 221 | 15,5 MB |
| `data/*.json` + `data/sounds/gtfo.mp3` | 44 | 23,3 MB |
| `data/textures/**` (skills 420, portraits 247, dungeons 28, classes 9, arcana 4) | 709 | 17,5 MB |
| `data/pet_atlas/**` (208 ícones + 4 mapas) | 213 | 6,8 MB |
| `licenses/fonts/*-OFL.txt` | 7 | — |

### Assemblies próprios

| Arquivo | Tamanho | Alvo | Papel |
|---|---:|---|---|
| `AionFlex.exe` | 299 KB | apphost | Lançador nativo do .NET |
| `AionFlex.dll` | 8,1 MB | `net8.0-windows7.0`, WPF + WinForms | UI, ViewModels, serviços de janela e composição (DI) |
| `AionFlex.Core.dll` | 1,2 MB | **net8.0** | Domínio: modelos, combate, parsing de baixo nível, temas (specs) |
| `AionFlex.Application.dll` | 1,0 MB | **net8.0** | Casos de uso: DPS, pets, PvP, upload de perfil, repositórios de dados |
| `AionFlex.Infrastructure.dll` | 642 KB | **net8.0** | Captura, parsers, auth, licença, telemetria, updater, settings |
| `AionFlex.Updater.exe` | 35 MB | single-file .NET (console x64) | Atualizador separado (Windows) |
| `AionFlex.deps.json` / `.runtimeconfig.json` | — | — | `tfm net8.0`, Microsoft.NETCore.App e WindowsDesktop.App 8.0.34 |

`runtimeconfig.json → configProperties`: `MVVMTOOLKIT_ENABLE_INOTIFYPROPERTYCHANGING_SUPPORT=true`,
`EnableUnsafeBinaryFormatterSerialization=true`, `TieredCompilation` e `QuickJit` ligados.

### Pacotes de terceiros (versões exatas, do `deps.json`)

| Pacote | Versão | Uso | Linux |
|---|---|---|---|
| CommunityToolkit.Mvvm | 8.4.0 | MVVM (UI) | ✅ |
| K4os.Compression.LZ4 | 1.3.8 | Descompressão de payload do jogo | ✅ |
| Microsoft.Extensions.DependencyInjection / Logging / Options / Primitives | 10.0.2 | DI e logging | ✅ |
| PacketDotNet | 1.4.7 | Parse de Ethernet/IP/TCP | ✅ (suporta LinuxSLL, **não** SLL2) |
| SharpPcap | 6.3.0 | Captura (Npcap no Windows, libpcap no Linux) | ✅ |
| Serilog / .Extensions.Logging / .Sinks.Console / .Sinks.File | 4.3.0 / 10.0.0 / 6.1.1 / 7.0.0 | Logging | ✅ |
| System.Management | 8.0.0 | WMI (HWID) | ❌ só Windows |
| System.Security.Cryptography.ProtectedData | 8.0.0 | DPAPI | ❌ só Windows |
| System.Speech | 8.0.0 | TTS de alertas (UI) | ❌ só Windows |
| System.ServiceProcess.ServiceController | 10.0.2 | Checagem do serviço Npcap | ❌ (dispensável) |

## Dados de jogo (`app/data/`, 44 JSON)

`arcana_set_effects, boss_guides, boss_portraits, contents_tickets, crowd_control, daevanion_boards,
dungeon_icons, enchant_group_max, event_schedules, field_bosses, gear_skill_substats,
genus_stat_id_to_estat, genus_stat_names, ground_hazards, heal_proofs, hidden_abnormals, instances,
items, item_additional_stats, item_enchant_effects, item_set_effects, mechanics_sheets,
memory_offsets (STALE, não usado), mobs, npc_skills, npc_summons, party_buff_effects, pets,
pet_atlas, pet_stats, proc_buffs, skills, skill_chains, skill_coefficients, skill_cooldowns,
skill_details, skill_effect_types, skill_icons, skill_stagger, stat_display_format, summon_skills,
theostones, titles, wing_stats_l0`

Todos são carregados por `AppContext.BaseDirectory/data/...`, que funciona no Linux sem mudança.

## Fontes embutidas (`AionFlex.dll`, recursos)

Cinzel, Barlow Condensed/SemiCondensed, Saira Condensed/SemiCondensed, Alegreya Sans e EB Garamond,
todas sob a licença OFL (`licenses/fonts`). Podem ser usadas no port.

## Persistência (pastas do Windows → Linux)

| Uso | Windows | `Environment.SpecialFolder` no Linux |
|---|---|---|
| Settings, logs, caches, licença | `%LOCALAPPDATA%\AionFlex` | `~/.local/share/AionFlex` |
| Fila de upload | `%APPDATA%\AionFlex\upload-queue` | `~/.config/AionFlex/upload-queue` |
| Cache de ícones do armory | `%LOCALAPPDATA%\AionFlex\cache\armory-icons` | `~/.local/share/AionFlex/cache/armory-icons` |

> As rotas são resolvidas pelo próprio .NET. Mesmo assim, conferir na Fase 2 se algum caminho usa `\`
> literal (backlog B-009).
