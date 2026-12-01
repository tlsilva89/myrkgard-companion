# Myrkgard — aion-flex-linux

**Myrkgard** é a marca do port Linux não oficial do **AionFlex** (medidor de DPS e companion do AION 2),
feito por engenharia reversa do instalador Windows. Não é afiliado ao AionFlex nem à NCSoft. Usa o
motor de captura e parsing do AionFlex, extraído do instalador oficial e da conta do próprio usuário.

* Não contém nenhum binário ou código do AionFlex. Os assemblies originais são extraídos do
  instalador oficial **do próprio usuário** (`tools/inno67-extract`).
* Não contorna licença: login, plano e vínculo de dispositivo funcionam como no Windows.
* A UI está sendo reescrita em **Avalonia + .NET 10**.

Documentação completa, estado e plano: [.claude/claude.md](.claude/claude.md).

## Instalação

Coloque o instalador oficial em `.claude/Reference/AionFlex-vX.Y.Z-Setup.exe` e rode:

```bash
packaging/update.sh            # extrai o instalador e publica o app
packaging/setup-caps.sh        # permissão de captura no launcher (pede a senha uma vez)
packaging/install-desktop.sh   # atalho "Myrkgard" no menu
```

Abra pelo menu ou com `bin/aionflex` (`--demo` para a demonstração). Para abrir e fechar junto com
o jogo, use nas opções de inicialização do AION 2 na Steam:

```
/caminho/aion-flex-linux/packaging/steam-launch.sh gamemoderun %command%
```

Detalhes: [.claude/roteiro/05-instalacao.md](.claude/roteiro/05-instalacao.md).
