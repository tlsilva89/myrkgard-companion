# Contribuindo com o Myrkgard Companion

Contribuições são muito bem-vindas! Este guia descreve como configurar o ambiente de desenvolvimento, rodar a suíte de testes e manter a qualidade do projeto.

---

## Pré-requisitos

- **.NET 10 SDK** (`dotnet --version` ≥ 10.0)
- **Linux:** `libpcap` (`libpcap` no Arch, `libpcap-dev` no Debian/Ubuntu, `libpcap-devel` no Fedora) e `gcc` (para o launcher em `launcher/myrkgard-companion.c`)
- **Windows:** [Npcap](https://npcap.com) (necessário apenas para captura ao vivo; build, testes e `--demo` funcionam sem ele)

---

## Fluxo de Desenvolvimento

```bash
# 1. Compilar toda a solution em Release (esperado: 0 avisos, 0 erros)
dotnet build MyrkgardCompanion.slnx -c Release

# 2. Executar todos os testes unitários
dotnet test MyrkgardCompanion.slnx -c Release --no-build

# 3. Validar o pipeline headless do Probe
dotnet backend/src/MyrkgardCompanion.Probe/bin/Release/net10.0/MyrkgardCompanion.Probe.dll --self-test

# 4. Rodar a UI localmente em modo demonstração (não exige o jogo nem root)
dotnet run --project frontend/MyrkgardCompanion.App -c Release -- --demo
```

---

## Verificação Visual Headless (Snapshots)

Alterações em telas AXAML podem ser verificadas em modo headless (Skia) sem precisar abrir o jogo:

```bash
dotnet run --project tools/ui-snapshot -c Release -- /tmp/overlay.png   3.5 overlay   390 365
dotnet run --project tools/ui-snapshot -c Release -- /tmp/room.png      1.5 room      390 315
dotnet run --project tools/ui-snapshot -c Release -- /tmp/dashboard.png 3.5 dashboard 390 380
dotnet run --project tools/ui-snapshot -c Release -- /tmp/pets.png      2.0 pets
```

---

## Como Adicionar um Novo Decodificador de Pacote

1. **Domain:** adicione o evento imutável em `backend/src/MyrkgardCompanion.Domain/Events/ProtocolEvents.cs` e exponha o `event` correspondente em `IPacketParser` (`IDomainInterfaces.cs`).
2. **Infrastructure:** implemente `IPacketRecordDecoder` em `backend/src/MyrkgardCompanion.Infrastructure/Protocol/Decoders/` usando `FieldReader` (para leitura com bit-packing) ou `VarintReader`, emita pelo `IPacketEventSink` (`Aion2PacketParser.cs`) e registre o decodificador em `DependencyInjection.cs`.
3. **Testes:** adicione testes unitários em `backend/tests/MyrkgardCompanion.UnitTests/` cobrindo payload válido, casos de borda e payload truncado.

---

## Regras do Projeto

- **Captura estritamente passiva:** nunca enviar PRs que leiam memória do processo do jogo, injetem bibliotecas ou automatizem ações no cliente.
- **Zero segredos ou dados pessoais:** nunca commitar arquivos `.mcap`, `.pcap`, `.db`, logs ou credenciais.
- **Clean Architecture:** respeitar o sentido das dependências (`Frontend → Application → Domain ← Infrastructure`).
- **Compilação limpa:** todo PR deve passar com **0 avisos e 0 erros** no CI (Linux + Windows).
