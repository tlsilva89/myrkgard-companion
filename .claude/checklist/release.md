# Checklist — release do port

- [ ] Nenhum arquivo proprietário no pacote (`git ls-files | grep -iE '\.dll|\.exe|data/|decompiled'` vazio)
- [ ] Licenciamento intacto: login, entitlement e feature gate idênticos ao Windows
- [ ] HWID: único entre duas máquinas e estável entre reboots
- [ ] Nenhum token (Firebase/JWT/`-lp:`) em logs (`grep -rE 'eyJ|-lp:' ~/.local/share/AionFlex/logs`)
- [ ] Captura funciona só com setcap (sem root) e falha com mensagem clara sem ele
- [ ] Consentimento: mesmo texto e mesmo default do original
- [ ] Overlay testado: KDE Wayland (XWayland) e X11, jogo em janela sem bordas
- [ ] Testes xUnit verdes, `--self-test` verde
- [ ] `claude.md §1`, backlog e log de sessões atualizados
