# Battle Royale 2025 Online — Backend

Backend real do jogo: **Express + WebSocket puro (`ws`) + SQLite persistente
(`node:sqlite`)**. Sem Socket.IO, sem store em memória (o estado de jogo vive
no SQLite; só o estado transitório da partida — posições, bots — vive no
`MatchManager` e é persistido ao fim da partida).

## Rodar

```bash
cp .env.example .env   # ajuste JWT_SECRET e OWNER_SETUP_KEY
npm install
npm start              # porta 3000 por padrão (PORT no .env)
```

## Testes

```bash
npm test   # node --test, sem runner externo
```

## API (base `/api`, JSON)

Auth: `Authorization: Bearer <token>`. Token HMAC-SHA256 (implementação
própria em `src/auth.js`, sem dependência de JWT): expiração de 8h, emissor
`br2025`. Senhas com `bcryptjs`.

| Método | Rota | Descrição |
|---|---|---|
| GET | `/health` | Saúde do servidor |
| GET | `/api/status` | `{maintenance, message, announcements, season}` |
| GET | `/api/season` | Temporada vigente |
| POST | `/api/setup/owner` | Cria o proprietário (1x só; header `x-setup-key`; 409 depois) |
| POST | `/api/auth/register` | `{username 3-24, password >=8}` → `{token, player}` |
| POST | `/api/auth/login` | → `{token, player}` (403 se banido) |
| GET/PATCH | `/api/player/profile` | Perfil / trocar `displayName` |
| GET | `/api/player/history` | Minhas partidas |
| GET | `/api/player/inventory` | Inventário + equipados |
| POST | `/api/player/equip` | `{itemId, slot: skin\|personagem\|arma}` |
| GET | `/api/ranking?season=current&limit=50` | Ranking por `rankPoints` |
| POST | `/api/friends/request` | `{username}` |
| POST | `/api/friends/:id/accept`, `/decline` | Responder pedido |
| GET | `/api/friends` | Amizades + pendentes |
| DELETE | `/api/friends/:id` | Remover amizade/pedido |
| GET | `/api/shop` | Catálogo |
| POST | `/api/shop/buy` | `{itemId}` — 402 sem diamantes, 409 se já tem |
| GET | `/api/pass` | `{level, xp, rewards, claimed[]}` |
| POST | `/api/pass/claim` | `{level}` |
| POST | `/api/matches/create` | `{mode: solo\|duo\|squad}` → `{matchId, mode, status: lobby}` |
| GET | `/api/matches/:id`, `/api/matches` | Partida / minhas partidas |

### Admin (`/api/admin/*`)

Cargos: `proprietario > administrador > moderador > suporte`.

| Permissão | Quem tem |
|---|---|
| tudo (`*`) | proprietario |
| players.read, diamonds, rank, verified, items, announcements, maintenance, staff, audit, matches.read, ban | administrador |
| players.read, announcements, ban, matches.read | moderador |
| players.read, announcements.read, matches.read | suporte |

Rotas: `GET /players`, `POST /players/:id/diamonds {delta,reason}`,
`POST /players/:id/rank {rankPoints}`, `POST /players/:id/verified {verified}`,
`POST /players/:id/ban {reason}` / `unban`, `POST /players/:id/grant-item {itemId}`,
`POST /staff {username,password,role}` (administrador só cria moderador/suporte),
`GET /staff`, `POST /items {id,name,type,price,rarity}`, `GET/POST /announcements`,
`POST /maintenance {enabled,message}`, `GET /audit?limit=100`,
`GET /backup` (só proprietário — baixa o `game.db`), `GET /matches`.

Toda mutação admin escreve em `audit_logs`; toda mudança de diamantes
também é registrada.

## Progressão

- `level = floor(sqrt(xp/100)) + 1`
- `rankTier(points)`: Bronze <200, Prata <500, Ouro <900, Platina <1400,
  Diamante <2000, Mestre <3000, Lendário ≥3000, com subníveis I/II/III
  (III = terço inferior). Ex.: 1500 → `Diamante III`.
- Fim da partida: XP = 50 + 25/abate + bônus (vitória +200, top10 +100,
  top25 +50); rankPoints −20..+40 por colocação; +10 diamantes na vitória.

## WebSocket — `GET /ws?token=JWT`

Mensagens JSON `{type, ...}`.

Cliente → servidor: `join {matchId}`, `move {x,y,z,rotY}`,
`shoot {targetId, weaponId}`, `loot {lootId}`, `drop {x,z}`,
`enterVehicle {vehicleId}`, `exitVehicle`, `ping`.

Servidor → cliente: `match:joined`, `roster`, `plane {from,to}`,
`zone {cx,cz,radius,phase,secondsToShrink}`,
`loot:spawned [...]`, `player:moved`, `player:shot`, `player:hit {targetId,hp}`,
`player:died {id,killerId}`, `match:ended {placement,xpEarned,rankPointsDelta,diamondsEarned}`,
`announcement`, `error {code,message}`.

Motor (`src/match.js`): lobby → início no 1º join (graça de 3s) ou após 20s;
completa até 50 jogadores com bots (skill 0,3–0,8); avião atravessando o mapa
800×800; loot com seed determinística (~60 itens); zonas 400→300→200→120→60→25;
tick 10Hz; 4 veículos fixos (entrar/sair, velocidade máx. 30 m/s em veículo,
14 m/s a pé). Combate autoritativo: alcance e dano por arma validados no
servidor (rifle 120m/24, smg 60m/16, shotgun 35m/40, sniper 200m/80),
cadência por arma (rifle 8/s etc.); o cliente nunca envia dano.
Anticheat: teleporte >50m rejeitado + registrado em `audit_logs`;
5 violações de cadência = kick. Dano de zona: 2/4/8/12/16/20 por segundo
fora da zona, por fase. (O contrato diz "por tick"; a 10Hz isso seria
20–120 de dano/s — aplicado 1× por segundo; ver `src/match.js`.)

## Banco de dados

`data/game.db` (WAL), tabelas: `users`, `friends`, `matches`,
`match_players`, `items`, `inventory`, `pass_claims`, `announcements`,
`audit_logs`, `settings`. Catálogo inicial com 12 itens (50–1500 diamantes)
e temporada `T1 — Temporada 1 — Origens`.

## Painel

O painel estático em `../panel/` é servido em `/panel/`.

## Variáveis de ambiente

Ver `.env.example`: `PORT`, `JWT_SECRET`, `OWNER_SETUP_KEY`, `DB_PATH`,
`SEASON_ID`, `SEASON_NAME`. Opcionais (só p/ testes/dev):
`MATCH_TOTAL_PLAYERS` (padrão 50) e `MATCH_ZONE_PHASE_SECONDS`
(padrão `30,25,20,15,10`).

## Rate limit

Em memória, por IP: 120 req/min em `/api/auth/*`, 300/min no restante.
