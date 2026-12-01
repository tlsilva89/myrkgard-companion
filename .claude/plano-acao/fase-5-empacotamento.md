# Fase 5 — Empacotamento

Princípio: **nenhum binário ou dado proprietário no pacote.** O pacote traz só o port (código
próprio) e um passo de instalação que pede o `AionFlex-vX-Setup.exe` oficial do usuário.

1. `aionflex-linux install <setup.exe>`: roda o `inno67_extract`, confere o SHA-256 de cada arquivo,
   copia `AionFlex.{Core,Application,Infrastructure}.dll` + `data/` + fontes OFL para
   `~/.local/share/aionflex-linux/<versão>/` e registra a versão ativa.
2. `.desktop` + ícone, autostart opcional.
3. `setcap` no executável (pkexec/polkit no instalador, ou instrução manual).
4. PKGBUILD (AUR) com `makedepends=dotnet-sdk` e `depends=libpcap`. AppImage opcional.
5. Fluxo de atualização: avisar a versão nova (manifesto `/api/update?info=1`) → o usuário baixa o
   instalador oficial → `aionflex-linux update <setup.exe>`.
6. Verificação de compatibilidade: o host confere se a versão dos DLLs está na lista testada e avisa
   se não estiver.
