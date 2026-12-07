# TESTES.md — FF 25

Data da verificação: **2026-12-07**. Nada aqui foi inventado: só está
listado o que foi realmente rodado, com o resultado observado.

## 1. Backend — suíte automatizada (rodada 2x por mim)

Comando: `cd backend && npm test` (só `node --test`, sem runner externo).
Servidor real em subprocesso, DB temporário em `/tmp`,
`MATCH_TOTAL_PLAYERS=6`, fases de zona de 5s.

**Resultado: 19 testes, 19 PASS, 0 FAIL (~26s).**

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

Detalhe em `backend/TESTS.md`.

## 2. Smoke test ao vivo (rodado por mim, curl + cliente WS Node)

Servidor na porta 3101/3102/3103 com DB temporário (apagado depois):

- `GET /health` → 200 `{"ok":true,...}` — PASS
- `GET /panel/` → 200, HTML do painel integrado — PASS
- `GET /panel/app.js` → novo app.js (Bearer, `/api/admin/*`) — PASS
- `POST /api/setup/owner` → 201; login → token HMAC (220 chars) — PASS
- `GET /api/admin/players` (proprietário) → lista com o proprietário — PASS
- `POST /api/admin/players/1/diamonds {delta:500}` → saldo 0→500 — PASS
- `GET /api/admin/audit` → `setup_owner` e `diamonds_grant` registrados — PASS
- `GET /api/shop` → 12 itens — PASS
- `GET /api/admin/backup` → 200, 77.824 bytes, arquivo `SQLite 3.x database` — PASS
- Jogador comum tenta `POST /api/admin/players/1/ban` → 403 — PASS
- WS com cliente Node: `match:joined`, `roster`, `plane`, `loot:spawned`
  (60 itens), `zone` — PASS

**Falha encontrada por mim e corrigida no caminho:** no primeiro smoke
test o backup voltou 404 — era erro meu no teste (usei POST; a rota é
GET). Confirmado depois com GET → 200. Nenhum bug do servidor.

## 3. Unity — verificação estática (sem Unity instalado)

Script de checagem (remoção correta de strings/comentários + balanço de
`{}`, `()`, `[]` por arquivo): **19 arquivos, 0 desequilíbrios**.
Checagem anterior do subagente Unity: 157 PASS, 0 FAIL (referências
cruzadas, eventos, manifest, ProjectSettings).

**Correções de contrato feitas por mim após ler o backend real** (o
cliente tinha sido escrito contra o contrato, não contra o código):
amigos (`POST /api/friends/:id/accept`, shape `{friend, status,
direction}`), status (avisos como objetos, temporada como objeto),
ranking/passe (shapes reais), roster/avião/loot (shapes reais do
`match.js`), `loot:taken` (não existia no cliente), ids de armas do
servidor na tabela do `WeaponController`, perfil (`id` numérico,
`rankTier`, `equipped` como objeto). Re-verificado o balanço após cada
correção: 19 arquivos, 0 desequilíbrios.

## 4. Painel admin integrado

- `node --check panel/app.js` — PASS.
- Servido pelo backend em `/panel/` e testado ao vivo (seção 2).
- Login via token, setup com `x-setup-key`, jogadores/diamantes/
  patente/verificado/ban/item/equipe/avisos/auditoria/manutenção pelas
  rotas novas — testado via API (seção 2). **O clique-a-clique no
  navegador do painel não foi testado** (sem navegador aqui para isso).

## 5. O que NÃO foi testado (não finja que foi)

- **Compilação no Unity.** Não há Unity neste ambiente. Os scripts podem
  ter erros de compilação (risco maior: API do NativeWebSocket e
  referências de UI/prefabs). Primeiro passo real: abrir no Unity
  2022.3.20f1 e corrigir o que o compilador apontar.
- **APK Android / EXE Windows.** Configuração só no papel.
- **Cliente Unity conectado ao backend.** O WS foi testado com cliente
  Node, nunca de dentro do Unity.
- **Partida com 50 jogadores reais.** Testes usam 6 jogadores e fases de
  zona de 5s; 50 jogadores com fases reais (30/25/20/15/10s) não foi
  cronometrado nem testado sob carga.
- **Duo/Squad com times.** A API aceita, mas o motor é todos-contra-
  todos; vitória por time não existe.
- **Veículos ao vivo.** Implementados no motor e no Unity, sem teste
  automatizado nem manual.
- **Rate limit sob carga** (120/min auth, 300/min resto) e várias
  partidas simultâneas.
- **Backup em produção com WAL concorrente** e disco persistente no Render.
- **Painel clicado no navegador** (só API + servimento estático testados).
- **Arte final, sons, mapa 3D detalhado.** O projeto usa primitivas do
  Unity; não há modelos/texturas/sons finais.
- **Anti-cheat além do básico.** Validação de posição/velocidade/dano/
  cadência existe, mas não há detecção de aimbot, memória ou cliente
  modificado — isso é um projeto à parte.
