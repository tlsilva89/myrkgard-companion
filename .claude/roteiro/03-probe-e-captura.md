# Roteiro 03 — Compilar o probe e capturar ao vivo

```bash
cd ~/Projetos/aion-flex-linux
dotnet build -c Release                         # precisa de build/extracted/app (roteiro 01)
P=src/AionFlex.Linux.Probe/bin/Release/net10.0/AionFlex.Linux.Probe.dll
dotnet $P --self-test                           # pipeline sem root
dotnet $P --list-devices                        # [x] = interface que será usada
```

## Captura ao vivo (com o AION 2 aberto)
```bash
tools/linux/grant-capture.sh                    # publica em dist/probe e faz setcap (sudo)
dist/probe/AionFlex.Linux.Probe --events        # eventos de dano + tabela de DPS a cada 2s
AIONFLEX_CAPTURE_IFACES=eno1 dist/probe/AionFlex.Linux.Probe     # forçar interface
dist/probe/AionFlex.Linux.Probe --capture=original               # comparar com o serviço original
dist/probe/AionFlex.Linux.Probe --verbose                        # logs Debug
```
Ctrl+C encerra e imprime os contadores (recebidos, retransmissões, gaps, descartados).

## Diagnóstico
* `PermissionDenied`: o setcap se perdeu (republicação). Rode `grant-capture.sh` de novo.
  Confira com `getcap dist/probe/AionFlex.Linux.Probe`.
* Nenhum evento: confirme a porta do jogo com
  `ss -tnp | grep -i gamethread` (esperado: remoto :13328) e a interface com `ip route get <ip>`.
  Com VPN, a interface certa é `tun0`/`wg0`: use `AIONFLEX_CAPTURE_IFACES`.
* Muitos GAPs: aumente o buffer ou verifique a perda no kernel nas estatísticas.

⚠️ Não use `ps -ef`/`cat /proc/<pid>/cmdline` do jogo em logs: contém token de login.
