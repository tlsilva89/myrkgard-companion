# Checklist — release

Processo: roteiro/06 §4 (tag `vX.Y.Z` → GitHub Actions). Atualizado em 2026-12-02 para o backend próprio
e multiplataforma (ADR-006). Os itens de HWID/entitlement/consentimento do AionFlex saíram junto com o
ADR-001 (o app não usa mais a conta nem os servidores do AionFlex).

## Antes da tag
- [ ] Nenhum arquivo proprietário no repositório (`git ls-files | grep -iE '\.dll$|\.exe$|decompiled'` vazio)
- [ ] Testes xUnit e `--self-test` verdes no CI **nos dois sistemas** (job `build-test`)
- [ ] `claude.md §1`, backlog e log de sessões atualizados

## Pacotes gerados (Release do GitHub)
- [ ] `win-x64.zip` e `linux-x64.tar.gz` contêm **um executável** + `licenses/fonts/*-OFL.txt` + `README.md` (sem `.pdb`, sem `.dll` soltas)
- [ ] `SHA256SUMS.txt` publicado e conferido
- [ ] Nenhum token (`-lp:`, JWT `eyJ`) em logs ou na configuração (`grep -rE 'eyJ|-lp:' config/ <LocalAppData>/myrkgard-companion/logs`)

## Teste manual por sistema
- [ ] **Windows:** com Npcap, captura funciona sem administrador; sem Npcap, mensagem clara
- [ ] **Linux:** captura funciona com setcap/launcher (sem root) e falha com mensagem clara sem eles
- [ ] Overlay só aparece com o AION 2 em foco; some no Alt+Tab e com o Painel em foco; Painel abre sem o jogo
- [ ] Overlay travado: clique atravessa para o jogo, cadeado continua clicável
- [ ] Posição, tamanho, trava, transparência, modo Chefe/Todos, Dano/Cura e região voltam iguais ao reabrir (`config/`)
- [ ] Overlay testado: KDE Wayland (XWayland) e X11; Windows com o jogo em tela cheia sem bordas
