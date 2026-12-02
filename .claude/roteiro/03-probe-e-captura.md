# Roteiro 03 — Compilar o probe e capturar ao vivo

```bash
cd ~/Projetos/myrkgard-companion
dotnet build -c Release                         # precisa de build/extracted/app (roteiro 01)
P=src/MyrkgardCompanion.Probe/bin/Release/net10.0/MyrkgardCompanion.Probe.dll
dotnet $P --self-test                           # pipeline sem root
dotnet $P --list-devices                        # [x] = interface que será usada
```

## Captura ao vivo (com o AION 2 aberto)
```bash
tools/linux/grant-capture.sh                    # publica em dist/probe e faz setcap (sudo)
dist/probe/MyrkgardCompanion.Probe --events        # eventos de dano + tabela de DPS a cada 2s
MYRKGARD_CAPTURE_IFACES=eno1 dist/probe/MyrkgardCompanion.Probe     # forçar interface
dist/probe/MyrkgardCompanion.Probe --capture=original               # comparar com o serviço original
dist/probe/MyrkgardCompanion.Probe --verbose                        # logs Debug
```
Ctrl+C encerra e imprime os contadores (recebidos, retransmissões, gaps, descartados).

## Diagnóstico
* `PermissionDenied`: o setcap se perdeu (republicação). Rode `grant-capture.sh` de novo.
  Confira com `getcap dist/probe/MyrkgardCompanion.Probe`.
* Nenhum evento: confirme a porta do jogo com
  `ss -tnp | grep -i gamethread` (esperado: remoto :13328) e a interface com `ip route get <ip>`.
  Com VPN, a interface certa é `tun0`/`wg0`: use `MYRKGARD_CAPTURE_IFACES`.
* Muitos GAPs: aumente o buffer ou verifique a perda no kernel nas estatísticas.

⚠️ Não use `ps -ef`/`cat /proc/<pid>/cmdline` do jogo em logs: contém token de login.
