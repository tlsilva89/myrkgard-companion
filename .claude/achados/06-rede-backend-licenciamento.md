# 06 — Rede, backend e licenciamento

## Endpoints (literais no código descompilado)

| Host | Rotas | Uso |
|---|---|---|
| `https://aionflex.gg` | `/api/update?info=1`, `/api/update`, `/account`, `/account/manage`, `/signup`, `/shop#pricing`, `/support`, `/support/updates`, `/?hwid=` | Site, updater e links de conta |
| `https://license.aionflex.gg` | `POST /v1/me/entitlement`, `/v1/me/request-device-move`, `/v1/me/release-device`, `POST /v1/telemetry` | Entitlement (plano), vínculo de dispositivo, telemetria |
| `https://api-profile.aionflex.gg` | `/v1/me/profile-token`, `/v1/snapshot`, `/v1/session`, `/v1/pvp-session`, `/v1/boss-timers[?server=]` | Upload de perfil, sessões e timers de boss (só com consentimento) |
| `identitytoolkit.googleapis.com`, `securetoken.googleapis.com` | `accounts:*`, `token` | Login Firebase (e-mail/senha, refresh, `sendOobCode`) |
| `aion2.plaync.com/api/character`, `api-search.plaync.com/aion2global/search/v2/character` | — | Armory oficial da NCSoft (`NcsoftArmoryClient`) |
| `npcap.com/dist/npcap-1.87.exe` | — | Download do Npcap (só Windows) |

## Licenciamento (regra do projeto: **não contornar**)

* **Login:** `FirebaseAuthService` / `FirebaseAuthClient`. A sessão fica em
  `%LOCALAPPDATA%\AionFlex\...\firebase-session.dat`, protegida por DPAPI (W2).
* **Entitlement:** `EntitlementService` (também é o `IFeatureGate`) envia o fingerprint em
  `/v1/me/entitlement` e recebe um **JWT assinado**, validado por `EntitlementJwtVerifier` com a chave
  pública embutida (`aionflex-entitlement-pubkey-prod.pem`; há também uma `-dev.pem`). O resultado
  fica em cache (DPAPI), com política de **graça offline** (`EntitlementOfflineGracePolicy`) e refresh
  periódico (`EntitlementRefreshScheduler`).
* **HWID:** `HardwareFingerprint.Generate()` (ver W1). O claim `hwid` do JWT é comparado com
  `HwidClaimFromFingerprint(...)` (`EntitlementService.cs:91`). Trocar de máquina usa
  `request-device-move`.
* `featureGate.TierChanged` liga e desliga recursos da UI conforme o plano.
* `LicenseService` / `LicenseCacheManager`: licença legada, também com cache DPAPI.

### Consequências para o Linux

1. O HWID no Linux tem que ser **único e estável por máquina**. Se ficar como está, todo usuário
   Linux teria o mesmo hash, o que quebra o vínculo de dispositivo do fabricante. Não podemos deixar
   assim nem tirar proveito disso.
2. Usar o AionFlex no Linux numa máquina antes vinculada ao Windows gera um fingerprint diferente e
   exige o fluxo oficial de "device move". Isso é esperado. Documentar para o usuário final.
3. O cache precisa de armazenamento seguro no Linux (W2), senão o login não persiste e a graça
   offline não funciona.

## Consentimento e privacidade

`ConsentService.GateAppStartup()` mostra um diálogo de consentimento (`IConsentDialogPresenter`, que é
`WpfConsentDialogPresenter` na UI). Uploads (`UploadQueue` em `%APPDATA%\AionFlex\upload-queue`,
`ProfileUploadService`, `SessionUploadScanner`, `BossTimerUploader`) respeitam a preferência salva.
O port precisa de um presenter Avalonia equivalente, com o **mesmo texto e o mesmo default**.

## Telemetria

`TelemetryReporter` faz `POST /v1/telemetry` com saúde de captura e parsing (`TelemetryHealth`,
`TelemetryDecodeMissSample`, `TelemetryBreak`). Manter, sujeito ao mesmo consentimento.
Sugestão: identificar a plataforma `linux` no contexto, para o fabricante saber de onde vêm os
relatos (combinar com eles, backlog B-030).

## Atualizador

`UpdateService` consulta `/api/update?info=1` (versão e SHA-256) e baixa o instalador Windows, que
roda via `AionFlex.Updater.exe` (arquivo-marcador `update-auto-install.json`). No Linux: **desligar** e
substituir por "nova versão disponível → baixe o instalador → `myrkgard-companion update <setup.exe>`".
O manifesto de versão pode ser reaproveitado só para avisar.
