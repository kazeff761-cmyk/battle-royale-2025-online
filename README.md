# BATTLE ROYALE 2025 — Online (Android + PC)

Jogo Battle Royale 3D online completo, inspirado na jogabilidade de Free
Fire, com identidade visual, mapas, personagens e sons originais. Um só
projeto, três partes integradas de verdade:

| Parte | Pasta | O que é |
|---|---|---|
| **Backend** | `backend/` | Node.js + Express + WebSocket puro + SQLite persistente. Auth, amigos, loja, passe, ranking, partidas Solo/Duo/Squad até 50 jogadores, bots de IA, zona, loot, veículos, anti-cheat, admin por cargo, auditoria e backup. |
| **Unity** | `unity/` | Projeto Unity 2022.3 LTS (C#). Login/lobby/loja/passe/ranking/amigos, partida online via HTTP + WebSocket, avião/paraquedas, loot, veículos, zona, controles de PC e Android. |
| **Painel admin** | `panel/` | Painel web servido pelo próprio backend em `/panel/`. Fala com a **mesma API e o mesmo banco** do jogo — não existe segundo banco. |

> ⚠️ Honestidade primeiro: o backend é um sistema real e testado (19/19
> testes + smoke test ao vivo). O Unity tem scripts reais verificados
> estaticamente, mas **nunca foi compilado dentro do Unity** (não há Unity
> neste ambiente), não há APK/EXE gerado e o cliente Unity nunca se
> conectou ao backend ao vivo. Arte final 3D, sons e mapa detalhado ainda
> são primitivas de prototipagem. Veja `TESTES.md` para a lista exata do
> que foi testado e do que falta.

## Origem dos arquivos (reaproveitado, não recriado do zero)

- `battle-royale-2025-unity/` (v1): os 10 scripts originais foram copiados
  e melhorados (movimentação, câmera, vida, arma, bots locais, zona, HUD,
  controles de celular).
- DevKit enviado (`Battle_Royale_2025_Online_DevKit_0_fxmk.zip`): a ideia
  da estrutura e o contrato foram aproveitados, mas o backend dele era
  **em memória** (perdia tudo ao reiniciar) e usava **Socket.IO**
  (incompatível com o NativeWebSocket do Unity). Ambos os problemas foram
  corrigidos: o backend novo usa SQLite persistente e WebSocket puro.
- Painel admin deployável (`painel-admin-deploy/`): o frontend foi
  reaproveitado e **reescrito para a API unificada** (token Bearer, rotas
  `/api/admin/*`). O servidor antigo dele foi aposentado — o painel agora
  é servido pelo backend do jogo. Não há dois bancos divergentes.

## Como rodar o backend (teste local)

```bash
cd backend
npm install
cp .env.example .env   # edite JWT_SECRET e OWNER_SETUP_KEY (obrigatórios)
npm start              # http://localhost:3000 — /health, /panel/, /ws
npm test               # 19 testes (HTTP + WebSocket + rank)
```

Criar o proprietário (uma única vez):

```bash
curl -X POST http://localhost:3000/api/setup/owner \
  -H 'Content-Type: application/json' -H 'x-setup-key: SUA_CHAVE' \
  -d '{"username":"kaka","password":"UMA_SENHA_FORTE"}'
```

Depois abra `http://localhost:3000/panel/` e entre com essa conta. Só o
proprietário cria contas de equipe dentro do painel.

## Como abrir no Unity

1. Unity Hub → Add → pasta `unity/` → Unity **2022.3.20f1**.
2. Abra `Assets/Scenes/Main.unity`.
3. Siga `unity/Assets/Scenes/SETUP.md` (mapa 800×800, prédios, avião,
   veículos, prefabs, Canvas e ligações de campos — ~10 min).
4. No objeto `NetworkClient`, configure `serverUrl` com o endereço do
   backend (local: `http://localhost:3000`; produção: URL do Render).
5. Play para testar offline; para online, suba o backend primeiro.

APK Android e EXE Windows: ver `unity/README.md` (Android Build Support,
IL2CPP/ARM64, minSdk 24; Windows IL2CPP x86_64).

## Hospedagem gratuita

Ver `DEPLOY.md` — Render (Web Service gratuito) com o backend + painel
juntos, e as variáveis de ambiente necessárias. Atenção: no plano
gratuito o disco é efêmero — faça backup regular com
`GET /api/admin/backup` (só proprietário) ou
`sh backend/scripts/backup.sh`.

## Contrato da API

Ver `API_CONTRACT.md` — todos os endpoints HTTP e mensagens WebSocket,
com exemplos reais.

## O que foi testado / o que falta

Ver `TESTES.md` — lista completa e honesta, com o que passou, o que
falhou e foi corrigido, e o que nunca foi testado.
