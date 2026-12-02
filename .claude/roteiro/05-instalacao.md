# Roteiro 05 — Instalação (mesmo padrão do QuestLog-Linux)

```bash
cd ~/Projetos/myrkgard-companion
packaging/update.sh            # extrai o instalador mais novo de .claude/Reference e publica dist/app
packaging/setup-caps.sh        # compila bin/myrkgard-companion e aplica a permissão de captura (pede senha 1x via pkexec)
packaging/install-desktop.sh   # atalho "Myrkgard Companion" no menu (ícone próprio) com ação "Modo demonstração"
```

Depois disso, abra pelo menu ou com `bin/myrkgard-companion` (`bin/myrkgard-companion --demo` para a demonstração).
O launcher roda o `update.sh` a cada abertura: código novo ou um instalador oficial novo colocado
em `.claude/Reference/` entram sozinhos. Para pular: `MYRKGARD_SKIP_UPDATE=1 bin/myrkgard-companion`.

## Integração com a Steam (abrir e fechar junto com o jogo)

Steam → AION 2 → Propriedades → Geral → **Opções de inicialização**:
```
/home/tlsilva89/Projetos/myrkgard-companion/packaging/steam-launch.sh gamemoderun %command%
```
Junto com o QuestLog (os wrappers são encadeáveis):
```
/home/tlsilva89/Projetos/QuestLog-Linux/packaging/steam-launch.sh /home/tlsilva89/Projetos/myrkgard-companion/packaging/steam-launch.sh gamemoderun %command%
```
Log: `~/.local/state/myrkgard-companion/steam.log`. Updates: `~/.local/state/myrkgard-companion/update.log`.

## Desinstalar
```bash
packaging/install-desktop.sh --uninstall
```
Remova também o `steam-launch.sh` das opções de inicialização do AION 2. Para tirar a permissão:
`sudo setcap -r bin/myrkgard-companion`.

## Verificação
```bash
getcap bin/myrkgard-companion                                   # cap_net_admin,cap_net_raw=p
grep Cap /proc/$(pgrep -f dist/app/MyrkgardCompanion)/status    # CapEff/CapAmb = 0x3000 com o app aberto
```
