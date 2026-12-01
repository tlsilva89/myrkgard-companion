# aion-flex-linux

Port Linux não oficial do **AionFlex** (medidor de DPS e companion do AION 2), feito por engenharia
reversa do instalador Windows.

* Não contém nenhum binário ou código do AionFlex. Os assemblies originais são extraídos do
  instalador oficial **do próprio usuário** (`tools/inno67-extract`).
* Não contorna licença: login, plano e vínculo de dispositivo funcionam como no Windows.
* A UI está sendo reescrita em **Avalonia + .NET 10**.

Documentação completa, estado e plano: [.claude/claude.md](.claude/claude.md).

```bash
python3 -I tools/inno67-extract/inno67_extract.py AionFlex-vX-Setup.exe build/extracted
dotnet build -c Release
tools/linux/grant-capture.sh && dist/probe/AionFlex.Linux.Probe --events
```
