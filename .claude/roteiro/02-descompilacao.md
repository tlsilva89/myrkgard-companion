# Roteiro 02 — Descompilar

```bash
dotnet tool install -g ilspycmd            # uma vez (v11.2.0.10050 usada na sessão 1)
export PATH=$PATH:$HOME/.dotnet/tools DOTNET_ROLL_FORWARD=Major
for a in AionFlex AionFlex.Core AionFlex.Application AionFlex.Infrastructure; do
  ilspycmd -p -o build/decompiled/$a build/extracted/app/$a.dll
done
find build/decompiled -name '*.cs' | wc -l     # 1438 na 2.221.2
```

* `-p` gera um projeto `.csproj` por assembly, com XAML (BAML descompilado) e recursos (fontes, PNG).
* Nenhum sinal de ofuscador (Confuser, Dotfuscator, SmartAssembly, Eazfuscator ou .NET Reactor).
* O `AionFlex.Updater.exe` é single-file. Para inspecionar, extrair o bundle com
  `ilspycmd` ou com a ferramenta `SingleFileExtractor`. Não é necessário para o port.

## Consultas úteis
```bash
cd build/decompiled
grep -rhoE 'DllImport\("[^"]+"' . | sort | uniq -c          # dependências nativas
grep -rn "ProtectedData\|ManagementObject\|Registry\." --include=*.cs .
grep -rhoE '"https?://[^"]+"' --include=*.cs . | sort -u      # endpoints
sed -n 913,1340p AionFlex/AionFlex.UI/App.xaml.cs             # composição DI
```
