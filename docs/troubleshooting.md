# Solução de Problemas (Troubleshooting)

Guia rápido para resolver os problemas mais comuns no **Linux** e no **Windows**.

---

## Linux

### 1. Erro de permissão ao iniciar a captura (`Permission denied` / cai em modo demo)
O Linux exige `CAP_NET_RAW` e `CAP_NET_ADMIN` para captura passiva via `libpcap`.

- **Usando binário da Release:**
  ```bash
  sudo setcap cap_net_raw,cap_net_admin=eip ./MyrkgardCompanion
  getcap ./MyrkgardCompanion
  ```
  > **Importante:** sempre que você substituir o arquivo executável por uma nova versão, o kernel remove as capabilities do arquivo novo — basta rodar o `setcap` novamente.
- **Usando o repositório local:**
  ```bash
  ./packaging/setup-caps.sh
  ```

### 2. O overlay não aparece por cima do jogo no Wayland (KDE / GNOME)
- No **KDE Plasma (Wayland)**, o overlay roda via XWayland com tipo de janela OSD e funciona até sobre o jogo em tela cheia.
- Se em outro compositor (ex.: GNOME/Mutter ou wlroots) o overlay não aparecer ou piscar, teste abrir com:
  ```bash
  ./MyrkgardCompanion --overlay-mode=normal
  ```
  e configure o AION 2 em **Janela sem bordas (Borderless)**.

### 3. Uso ExitLag, GearUP, Mudfish ou VPN e não chega dano
1. Verifique quais interfaces de rede o `libpcap` enxerga:
   ```bash
   dotnet run --project backend/src/MyrkgardCompanion.Probe -c Release -- --list-devices
   ```
2. Se o túnel VPN usa uma interface específica (ex.: `tun0`, `wg0` ou `lo`), você pode forçá-la via variável de ambiente:
   ```bash
   MYRKGARD_CAPTURE_IFACES="tun0,lo" ./MyrkgardCompanion
   ```
3. Se o proxy redirecionar o tráfego para uma porta diferente da `13328`, informe com `MYRKGARD_GAME_PORT=<porta>`.

---

## Windows

### 1. Captura não inicia ou nenhuma interface aparece
- Instale ou reinstale o **[Npcap](https://npcap.com)**.
- Durante a instalação, deixe **desmarcada** a opção *"Restrict Npcap driver's access to Administrators only"*.
- Se você usa VPN, marque também *"Support loopback traffic"* no instalador do Npcap.

### 2. O overlay some atrás do jogo
- No Windows, o modo **Tela cheia exclusiva (Exclusive Fullscreen)** do DirectX cobre qualquer janela topmost. Troque nas configurações de vídeo do AION 2 para **Janela sem bordas (Borderless Fullscreen)**.

---

## Comportamento do Medidor & Sala

### 1. Aparece o aviso *"Aguardando os nomes — chegam ao trocar de mapa ou relogar"*
O servidor do AION 2 envia `MyCharAppear_NT` (`0x3336`) apenas no login, teleporte ou troca de mapa/canal. Se você abriu o Myrkgard Companion com o personagem já logado pela primeira vez:
- Basta **trocar de mapa/canal**, usar um teleporte ou **relogar o personagem**.
- Depois disso, sua identidade é salva em `config/identity.json` e restaurada automaticamente nas próximas aberturas.

### 2. Como filtrar brigas de outros jogadores por perto?
Em **Configurações → Medidor**, mantenha ligadas as duas opções (já vêm ativas por padrão):
- **Listar só jogadores identificados pelo jogo**
- **Medir só as lutas das quais eu participo**

### 3. Onde ficam os logs para diagnosticar um problema?
- **Linux:** `~/.local/share/myrkgard-companion/logs/myrkgard-AAAA-MM-DD.log`
- **Windows:** `%LOCALAPPDATA%\myrkgard-companion\logs\myrkgard-AAAA-MM-DD.log`

Os logs registram interfaces abertas, confirmação de stream, entrada em mapas, identificação do jogador local, entrada em salas/grupos e lutas salvas — **sem nunca registrar tokens ou dados de login**.
