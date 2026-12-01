---
name: atualizar-versao
description: Atualiza o port AionFlex Linux para uma nova versão do instalador oficial (AionFlex-vX.Y.Z-Setup.exe). Extrai, descompila, faz diff com a versão anterior e verifica os pontos sensíveis (DI, captura, seams Windows-only, endpoints). Use quando o usuário trouxer um instalador novo ou disser "saiu versão nova do AionFlex".
---

# Atualizar para nova versão do AionFlex

Siga `.claude/checklist/atualizacao-versao.md` marcando cada item. Passos:

1. Leia `.claude/claude.md` §1 para saber a versão atual.
2. Guarde a extração atual para o diff:
   `mv build/extracted build/extracted-<versão-antiga>` e `mv build/decompiled build/decompiled-<versão-antiga>`.
3. Extraia a nova versão (`.claude/roteiro/01-extracao.md`). Se o extrator falhar, consulte a seção
   "Se falhar" do roteiro e o `issrc` da tag nova antes de alterar `tools/inno67-extract`.
4. Descompile (`.claude/roteiro/02-descompilacao.md`).
5. Diffs focados:
   ```bash
   diff <(cut -c15- build/extracted-OLD/_manifest.txt | sort -k2) <(cut -c15- build/extracted/_manifest.txt | sort -k2) | head -100
   diff -u build/decompiled-OLD/AionFlex/AionFlex.UI/App.xaml.cs build/decompiled/AionFlex/AionFlex.UI/App.xaml.cs | grep -E '^[+-].*Add(Singleton|Transient)'
   for f in PacketCapture/NpcapCaptureService Licensing/HardwareFingerprint Auth/FirebaseSessionStore Licensing/LicenseCacheManager Licensing.Entitlement/EntitlementCacheManager WindowManagement/WindowTitleDetector; do
     diff -q build/decompiled-OLD/AionFlex.Infrastructure/AionFlex.Infrastructure.$f.cs build/decompiled/AionFlex.Infrastructure/AionFlex.Infrastructure.$f.cs; done
   grep -rhoE 'DllImport\("[^"]+"' build/decompiled/AionFlex.{Core,Application,Infrastructure} | sort | uniq -c
   grep -rhoE '"https?://[^"]+"' --include=*.cs build/decompiled | sort -u > /tmp/urls-new   # comparar com achados/06
   ```
6. `dotnet build -c Release` e `--self-test`. Corrija construtores e registros que quebraram.
7. Peça ao usuário o teste ao vivo (roteiro 03), porque o agente não tem sudo.
8. Registre tudo: `achados/` (o que mudou), `claude.md §1`, `tech/stack.md` (versões) e o log em
   `plano-acao/README.md`.

Regras: nunca versione binários ou código descompilado. Nunca altere lógica de licença.
