# Checklist — nova versão do AionFlex

Use a cada novo `AionFlex-vX.Y.Z-Setup.exe` (skill `atualizar-versao`).

- [ ] Instalador copiado para `.claude/Reference/` e SHA-256 registrado em `claude.md §1`
- [ ] `inno67_extract.py` → `OK: N, falhas de hash: 0, locations sem file entry: 0`
- [ ] SetupID ainda `6.7.0`? Se mudou, revisar achados/01 contra o `issrc` novo
- [ ] Diff do `_manifest.txt` com a versão anterior: arquivos novos ou removidos (sobretudo `data/` e DLLs)
- [ ] `AionFlex.deps.json`: versões de pacote mudaram? Atualizar `tech/stack.md` e os `.csproj`
- [ ] `runtimeconfig.json`: o runtime .NET mudou (8.0.x → 9/10)?
- [ ] Re-descompilar e fazer o diff com a versão anterior, com foco em:
  - [ ] `App.xaml.cs` `ConfigureServices` (novos serviços ou mudanças de construtor)
  - [ ] `NpcapCaptureService.cs` (semântica de captura: ADR-003)
  - [ ] `HardwareFingerprint`, `*CacheManager`, `FirebaseSessionStore`, `WindowTitleDetector` (seams: ADR-004)
  - [ ] Novos `DllImport` no backend
  - [ ] Novos endpoints (achados/06)
- [ ] `dotnet build -c Release` sem erros
- [ ] `--self-test` OK
- [ ] Captura ao vivo: eventos de dano e DPS coerentes num mob de treino
- [ ] Login e entitlement OK (plano correto)
- [ ] Atualizar `achados/` com o que mudou e registrar no log de sessões
