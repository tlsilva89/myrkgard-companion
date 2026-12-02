# Roteiro 01 — Extrair o instalador

```bash
cd ~/Projetos/myrkgard-companion
sha256sum .claude/Reference/AionFlex-v2.221.2-Setup.exe     # registrar em claude.md §1
python3 -I tools/inno67-extract/inno67_extract.py \
    .claude/Reference/AionFlex-v2.221.2-Setup.exe build/extracted
# esperado: "OK: 1457  falhas de hash: 0  locations sem file entry: 0"
```

Saída: `build/extracted/app/` (instalação completa), `_manifest.txt` (tamanho, SHA-256, destino) e
`_setup0_header.bin` (header descomprimido).

Só listar, sem gravar arquivos: acrescente `--list` (o manifesto é gravado mesmo assim).

**Se falhar:**
* `offset table (rDlPtS) não encontrada`: o instalador não é Inno ou é de uma versão muito antiga.
* `versão da offset table não suportada`: o Inno mudou de novo. Comparar com
  `issrc/Projects/Src/Setup.Loader*` da tag nova.
* `instalador criptografado`: `EncryptionUse != 0`. Precisa de senha (não é o caso do AionFlex).
* Hash divergente em EXE/DLL: revisar o filtro de CALL (achados/01).
* Menos file entries que location entries: o layout do `TSetupFileEntry` mudou. Atualizar
  `FILE_STRINGS` e os campos fixos conforme o `Shared.Struct.pas` da versão.

Strings legíveis do header (útil para inventário):
```bash
python3 -I -c "import re,sys;d=open(sys.argv[1],'rb').read();[print(m.group().decode('utf-16le')) for m in re.finditer(rb'(?:[\x20-\x7e]\x00){6,}',d)]" build/extracted/_setup0_header.bin
```
