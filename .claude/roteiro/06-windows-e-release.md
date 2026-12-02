# Roteiro 06 — Binário único, Windows e Release

Decisão: ADR-006. Validação: achados/08 T19.

## 1. Gerar o binário único localmente

O executável sai com frontend + backend juntos (single-file). Com `--self-contained true` não precisa
de .NET instalado na máquina de destino.

```bash
dotnet publish frontend/MyrkgardCompanion.App -c Release -r win-x64   --self-contained true -o dist/release/win-x64
dotnet publish frontend/MyrkgardCompanion.App -c Release -r linux-x64 --self-contained true -o dist/release/linux-x64
```

Saída: `MyrkgardCompanion.exe` (Windows) ou `MyrkgardCompanion` (Linux) + `licenses/fonts/*-OFL.txt`.
Na primeira execução aparece `config/` ao lado do executável (posição do overlay, opções e agenda).

## 2. Instalar no Windows

1. Instale o **Npcap** (https://npcap.com). Deixe **desmarcada** a opção "Restrict Npcap driver's access
   to Administrators only" para não precisar abrir o app como administrador.
2. Extraia `MyrkgardCompanion-<versão>-win-x64.zip` numa pasta **sua** (ex.: `Documentos\Myrkgard`). Evite
   `C:\Program Files`: lá o app não consegue gravar `config/` e cai para `%APPDATA%\myrkgard`.
3. Abra `MyrkgardCompanion.exe`. O Painel abre sempre; o **overlay só aparece com o AION 2 em foco**.
4. No AION 2, use **tela cheia sem bordas** (ou janela): tela cheia exclusiva cobre qualquer overlay.
5. Diagnóstico (opcional, precisa do repositório: o Probe não vai no `.zip`): lista as interfaces da captura
   com `dotnet backend/src/MyrkgardCompanion.Probe/bin/Release/net10.0/MyrkgardCompanion.Probe.dll --list-devices`
   (`[x]` = usada). Para forçar uma interface no app: variável `MYRKGARD_CAPTURE_IFACES=Wi-Fi`
   (aceita nome amigável, GUID ou `\Device\NPF_{GUID}`).

## 3. Instalar no Linux pelo release (sem o repositório)

```bash
tar xzf MyrkgardCompanion-<versão>-linux-x64.tar.gz
cd MyrkgardCompanion-<versão>-linux-x64
sudo setcap cap_net_raw,cap_net_admin+eip ./MyrkgardCompanion   # captura sem root (B-088: validar)
./MyrkgardCompanion            # --demo para testar sem o jogo
```

Depende de `libpcap` e de X11/XWayland para o overlay OSD e a detecção de foco. A instalação pelo
repositório (launcher + update automático) continua no roteiro 05.

## 4. Publicar uma versão (GitHub Actions)

O workflow `.github/workflows/ci.yml` roda em todo push/PR (build, testes, `--self-test` em Linux e
Windows, launcher C) e gera os pacotes como artefatos do run. Para uma Release:

```bash
git tag v0.1.0          # vX.Y.Z; com hífen (v0.2.0-beta.1) vira pré-release
git push origin v0.1.0
```

O job `release` cria a Release no GitHub com:
`MyrkgardCompanion-<versão>-linux-x64.tar.gz`, `MyrkgardCompanion-<versão>-win-x64.zip` e `SHA256SUMS.txt`.
Requer "Workflow permissions: Read and write" no repositório (já liberado pelo usuário em 2026-12-02).

## 5. Onde ficam os dados

| O quê | Onde |
|---|---|
| Configuração (overlay.json, events.json) | `<executável>/config/` → fallback `%APPDATA%\myrkgard` ou `~/.config/myrkgard`. Forçar: `MYRKGARD_CONFIG_DIR` |
| Histórico de lutas / treino (SQLite) e logs | `%LOCALAPPDATA%\myrkgard-companion` ou `~/.local/share/myrkgard-companion` |
| Catálogos JSON opcionais | `MYRKGARD_DATA_DIR` → `<executável>/data` → `<LocalAppData>/myrkgard-companion/data` |
