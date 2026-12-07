# Testes — Battle Royale 2025 Backend

Como rodar: `npm test` (usa só `node --test`, sem runner externo).
Os testes HTTP/WS sobem o servidor real em subprocesso, com DB temporário
em `/tmp` e variáveis de teste (`MATCH_TOTAL_PLAYERS=6`,
`MATCH_ZONE_PHASE_SECONDS=5,5,5,5,5` para a partida terminar rápido).

## Última execução

Data: 2026-12-07. Comando: `npm test`.
**Resultado: 19 testes, 19 PASS, 0 FAIL** (duração ~26s).

| # | Teste | Resultado |
|---|---|---|
| 1 | health e status | PASS |
| 2 | setup do proprietário: cria uma vez, segunda vez 409 | PASS |
| 3 | registro e login de jogadores | PASS |
| 4 | perfil: ler e trocar displayName | PASS |
| 5 | loja: catálogo, 402 sem diamantes, compra, 409 duplicada, equipar | PASS |
| 6 | passe: ver, resgatar nível 1, 409 duplicado, 403 nível alto | PASS |
| 7 | amigos: pedido, duplicado 409, aceitar, listar, excluir | PASS |
| 8 | partidas HTTP: criar, ler, listar; ranking; histórico vazio | PASS |
| 9 | admin: equipe, permissões por cargo e banimento | PASS |
| 10 | admin: rank, verificado, grant-item, criar item, avisos, manutenção | PASS |
| 11 | admin: auditoria, backup (só proprietário) e lista de partidas | PASS |
| 12 | level = floor(sqrt(xp/100))+1 | PASS |
| 13 | rankTier: limites e subníveis I/II/III | PASS |
| 14 | rankPoints delta por colocação (-20..+40) | PASS |
| 15 | XP da partida: 50 + 25/abate + bônus | PASS |
| 16 | WS: join, avião, loot, drop, tiro, morte, zona e fim da partida | PASS |
| 17 | WS: cadência de tiro — 5 violações = kick | PASS |
| 18 | WS: token inválido é rejeitado no upgrade | PASS |
| 19 | helpers (módulo de apoio, sem asserções próprias) | PASS |

Falhas encontradas durante o desenvolvimento (corrigidas antes da entrega):
- `node --test test/` não aceita o diretório com barra no Node 24 — script
  de teste trocado para `node --test`.
- A guarda de manutenção não cobria `GET /api/player/profile` — adicionada
  guarda por caminho (`/api/player`, `/api/friends`, `/api/shop`, `/api/pass`,
  `/api/matches`) que decodifica o Bearer antes do auth.
- Bug real no motor: o 1º `move` após o `drop` era sempre rejeitado por
  velocidade (o `lastMoveAt` inicial `0` fazia `dt ≈ 0,05s`). Corrigido: a
  verificação de velocidade só vale a partir do 2º movimento (o teleporte
  continua verificado desde o 1º).

## Verificação manual (porta 3100, 2026-12-07)

Servidor subido com `PORT=3100 DB_PATH=/tmp/br3100/game.db` e testado com
`curl` + script WS (`/tmp/br3100/wscheck.js`, removido após o teste).
Tudo PASS; servidor parado e DB temporário apagado ao fim.

- `GET /health` → 200 `{"ok":true,...}` — PASS
- `GET /api/status` → manutenção `false`, temporada `T1` — PASS
- `POST /api/setup/owner` → 201; segunda vez → 409 — PASS
- `POST /api/auth/register` + `login` (usuário `kaka`) → token HMAC — PASS
- `POST /api/matches/create` → `matchId=1`, status `lobby` — PASS
- `GET /panel/` → 200 (painel estático servido) — PASS
- `GET /api/shop` → 12 itens — PASS
- Admin dá +500 diamantes → compra `skin-lobo` (300) → saldo 200 — PASS
- `POST /api/pass/claim {level:1}` → +25 diamantes — PASS
- Suporte criado (201); `POST /admin/players/:id/ban` → 403; `GET /admin/audit` → 403 — PASS
- `GET /admin/audit` (proprietário) → ações `staff_create`, `pass_claim_diamonds`, `shop_buy`, `diamonds_grant`, `register` — PASS
- `GET /admin/backup` (proprietário) → 200, 77.824 bytes, arquivo `SQLite 3.x database` — PASS; jogador → 403 — PASS
- WS com 2 clientes: `match:joined`, `plane`, `loot:spawned` (60 itens),
  `loot:taken` (`weapon:rifle`), `player:moved` visto pelo outro cliente,
  `player:hit` (hp 100 → 76), `zone` fase 1 raio 300 — PASS

## O que NÃO foi testado

- **Partida com 50 jogadores reais/bots em produção**: os testes usam
  `MATCH_TOTAL_PLAYERS=6` e fases de zona de 5s; com 50 jogadores e fases
  de 30/25/20/15/10s o fim da partida leva minutos e não foi cronometrado.
- **Modos duo/squad com times**: a API aceita `duo`/`squad`, mas o motor
  trata a partida como todos-contra-todos (sem times). Não há teste de
  vitória por time.
- **Veículos** (`enterVehicle`/`exitVehicle`): implementados, mas sem teste
  automatizado nem manual.
- **Carga/estresse**: rate limit (120/min auth, 300/min resto) e tick 10Hz
  com várias partidas simultâneas não foram testados sob carga.
- **Backup em produção com WAL concorrente**: o backup foi testado com o
  servidor parado de escrever; concorrência pesada durante o download não
  foi testada.
- **O painel `../panel/` antigo** (que usa cookie de sessão do servidor
  antigo) não foi adaptado para o Bearer deste backend — ele é só servido
  como estático; a integração painel ↔ nova API não foi testada.
- **`/tmp/devkit/backend/src/server.js` não existe** neste ambiente, então a
  referência citada na tarefa não pôde ser lida; o padrão de papéis/auditoria
  foi reutilizado de `~/workspace/painel-admin-deploy/server.js`.
