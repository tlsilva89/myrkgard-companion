# ADR-004 — Como substituir os pontos Windows-only dentro dos DLLs originais

**Status:** ⛔ OBSOLETO (2026-12-02). Sem os DLLs originais (ADR-001 substituído) não há pontos Windows-only "dentro dos DLLs" para contornar. O suporte a Windows foi feito no código próprio (ADR-006). Mantido como histórico.

## Problema
Três pontos dentro de `AionFlex.Infrastructure.dll` não são trocáveis por DI (achados/04-A):
* **W1** `HardwareFingerprint.Generate()`: classe estática, WMI. No Linux, gera um HWID idêntico para todos.
* **W2** `ProtectedData` em `FirebaseSessionStore`, `LicenseCacheManager` e `EntitlementCacheManager`:
  o `Save()` lança exceção.
* **W3** `WindowTitleDetector`: classe concreta com P/Invoke, injetada no `GameWindowMonitor`.

## Opções

### A) Recompilar só a Infrastructure a partir do descompilado
Gerar `AionFlex.Infrastructure.dll` a partir de `build/decompiled`, com as 3 classes trocadas.
* ✅ Simples de entender e depurar.
* ❌ A cada versão é preciso re-descompilar, reaplicar patches e recompilar 90 arquivos. O código
  descompilado do ILSpy às vezes não recompila sem ajustes.
* ❌ Gera código derivado do proprietário dentro do fluxo de build (não versionar).

### B) Patch em runtime com Harmony, sem tocar nos DLLs (**recomendada**)
No startup do host, `Lib.Harmony` substitui o corpo de 3 a 5 métodos bem delimitados:
`HardwareFingerprint.Generate` → `LinuxMachineIdentity.Generate`; `Load/Save` dos 3 caches →
`SecretStore` (libsecret); `WindowTitleDetector.FindAion2Windows` → `/proc`.
* ✅ Os DLLs originais continuam intactos. Funciona enquanto as assinaturas não mudarem.
* ✅ Cada patch é pequeno, testável e falha de forma explícita (o host verifica que todos aplicaram
  e se recusa a iniciar se algum falhar, para nunca rodar com HWID genérico).
* ⚠️ Patching em runtime pede cuidado (inlining do JIT). Mitigação: patch antes do primeiro uso.
* ⚠️ Usamos para portabilidade e **nunca** para alterar lógica de licença: o HWID continua único e
  estável, e o entitlement continua validado pelo JWT do servidor.

### C) Pedir ao fabricante
Pedir uma build oficial `net8.0` sem dependências Windows na Infrastructure, ou interfaces
(`IHardwareFingerprint`, `ISecureStore`). É a solução ideal a longo prazo e pode rodar em paralelo
com A ou B (backlog B-030).

## Recomendação
**B agora + C em paralelo.** Se o usuário preferir a opção A, a estrutura de `src/` já comporta
um projeto `AionFlex.Infrastructure.LinuxBuild` gerado.
