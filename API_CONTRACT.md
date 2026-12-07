# API_CONTRACT.md — FF 25

Base URL: `http://localhost:3000` (local) ou `https://SEU-BACKEND.onrender.com`.
Todas as respostas são JSON. Erros: `{ "error": "codigo", "message": "..." }`.

Autenticação: token HMAC-SHA256 próprio (formato JWT, emissor `br2025`,
validade 8h). Enviar `Authorization: Bearer <redacted>` em todas as rotas
protegidas. Senhas com hash bcrypt. Sem cadastro público de equipe: só o
proprietário (setup único) e administradores criam contas de equipe.

Cargos e permissões (validadas no servidor em cada rota):
- `proprietario`: tudo (inclusive backup).
- `administrador`: jogadores, diamantes, patente, verificado, itens,
  avisos, manutenção, criar moderador/suporte, ban, auditoria.
- `moderador`: ban/desbanir, avisos, leitura de jogadores/partidas.
- `suporte`: só leitura de jogadores, avisos e partidas.
- `jogador`: só as rotas de jogador (sem `/api/admin/*`).

## Públicas

| Método | Rota | Resposta |
|---|---|---|
| GET | `/health` | `{ok, service, time}` |
| GET | `/api/status` | `{maintenance, message, announcements: [{id,message,createdAt}], season: {id,name,endsAt}}` |
| GET | `/api/season` | `{id, name, endsAt}` |
| GET | `/api/announcements` | (via `/api/status`; admin tem `GET /api/admin/announcements`) |
| GET | `/api/ranking?limit=50` | `{season, ranking: [{rank, username, displayName, rankPoints, rankTier, level, kills, wins, matches}]}` |

## Setup (uma única vez)

```
POST /api/setup/owner
Header: x-setup-key: <OWNER_SETUP_KEY>
Body: { "username": "kaka", "password": "SenhaForte123" }
→ 201 { ok: true } · 403 chave errada · 409 proprietário já existe · 503 sem OWNER_SETUP_KEY
```

## Auth e jogador

```
POST /api/auth/register { username (3-24), password (min 8), displayName? }
→ 201 { token, player }
POST /api/auth/login { username, password }
→ 200 { token, player } · 401 credenciais · 403 conta banida
GET  /api/player/profile        → { player }
PATCH /api/player/profile { displayName } → { player }
GET  /api/player/history        → { history: [{matchId, mode, placement, kills, xpEarned, ...}] }
GET  /api/player/inventory      → { inventory: [{id,name,type,price,...}], equipped: {skin,personagem,arma} }
POST /api/player/equip { itemId, slot: skin|personagem|arma } → { ok, equipped }
```

`player` (publicPlayer): `{id, username, displayName, role, diamonds, xp,
level, rankPoints, rankTier, verified, banned, banReason, kills, wins,
matches, equipped, createdAt}`. `level = floor(sqrt(xp/100))+1`.
Patentes por `rankPoints`: Bronze <200, Prata <500, Ouro <900, Platina
<1400, Diamante <2000, Mestre <3000, Lendário ≥3000 (subníveis I/II/III).

## Amigos

```
POST   /api/friends/request { username } → 201 { friendship }
POST   /api/friends/:id/accept          → { friendship }
POST   /api/friends/:id/decline         → { ok: true }
GET    /api/friends                     → { friends: [{id, friend:{id,username,displayName}, status: pending|accepted, direction: incoming|outgoing, createdAt}] }
DELETE /api/friends/:id                 → { ok: true }
```

## Loja e passe

```
GET  /api/shop            → { items: [{id, name, type: skin|personagem|arma, price, rarity, season}] }
POST /api/shop/buy { itemId } → { ok, item, player } · 402 sem diamantes · 409 já possui
GET  /api/pass            → { level, xp, rewards: [{level, type: diamonds|item, amount?, itemId?, name}], claimed: [niveis] }
POST /api/pass/claim { level } → { ok, reward, player } · 403 nível insuficiente · 409 já resgatado
```

Catálogo inicial (12 itens, preços 50–1500 💎) e recompensas do passe
(níveis 1–30, diamantes e itens) já vêm no banco. Diamantes só entram
por vitória (+10), passe ou concessão de admin — o cliente nunca decide
o saldo.

## Partidas (HTTP)

```
POST /api/matches/create { mode: solo|duo|squad } → 201 { matchId, mode, status: "lobby", season, createdAt }
GET  /api/matches        → { matches: [...] } (minhas partidas)
GET  /api/matches/:id    → { match, players: [{...match_players}] }
```

> Duo/Squad: a API aceita, mas o motor atual trata a partida como
> todos-contra-todos (sem times). Vitória por time ainda não existe.

## Admin (`/api/admin/*`, exige cargo de equipe)

```
GET  /api/admin/players?q=&limit=100        → { players: [publicPlayer] }
POST /api/admin/players/:id/diamonds { delta, reason } → { ok, player }
POST /api/admin/players/:id/rank { rankPoints }        → { ok, player }
POST /api/admin/players/:id/verified { verified }      → { ok, verified }
POST /api/admin/players/:id/ban { reason }             → { ok, banned: true }
POST /api/admin/players/:id/unban                      → { ok, banned: false }
POST /api/admin/players/:id/grant-item { itemId }      → { ok, item }
POST /api/admin/staff { username, password, role: administrador|moderador|suporte } → 201 { ok, id, username, role }
GET  /api/admin/staff                    → { staff: [publicPlayer] }
POST /api/admin/items { id, name, type, price, rarity } → { ok, item }
GET  /api/admin/announcements           → { announcements }
POST /api/admin/announcements { message } → 201 { ok, id, message } (também via WS)
POST /api/admin/maintenance { enabled, message } → { ok, maintenance, message }
GET  /api/admin/audit?limit=100         → { audit: [{id, actorId, actorRole, action, targetId, details, createdAt}] }
GET  /api/admin/backup                   → download do game.db (só proprietário)
GET  /api/admin/matches                  → { matches: [{..., players: count}] }
```

Toda mutação admin e toda mudança de diamantes escrevem em `audit_logs`.
Durante a manutenção, rotas de jogador (`/api/player/*`, `/api/friends`,
`/api/shop`, `/api/pass`, `/api/matches`) retornam 503 — só o
proprietário passa.

## WebSocket (`/ws?token=<redacted>`, JSON)

Conectar com o token do login. O servidor rejeita o upgrade sem token
válido ou com conta banida.

**Cliente → servidor:**

| type | Corpo | Regra |
|---|---|---|
| `join` | `{matchId}` | entra na partida (lobby ou até 60s após o início) |
| `move` | `{x, y, z, rotY}` | máx 14 m/s a pé, 30 m/s em veículo; teleporte >50m rejeitado + audit |
| `shoot` | `{targetId, weaponId}` | arma = a que o jogador pegou no loot; cadência por arma; 5 violações = kick |
| `loot` | `{lootId}` | até 10m do item |
| `drop` | `{x, z}` | posição de queda do paraquedas |
| `enterVehicle` | `{vehicleId}` | veículo livre no mapa |
| `exitVehicle` | `{}` | — |
| `ping` | `{}` | — |

**Servidor → cliente:**

| type | Conteúdo |
|---|---|
| `match:joined` | `{matchId, mode, status}` |
| `roster` | `{players: [{id, name, isBot, alive, x, z, hp}]}` |
| `plane` | `{from: {x,z}, to: {x,z}}` |
| `zone` | `{cx, cz, radius, phase, secondsToShrink}` |
| `loot:spawned` | `{loot: [{lootId, kind: weapon\|medkit\|armor\|ammo, weapon?, x, z}]}` (~60 itens) |
| `loot:taken` | `{lootId, effect, hp, weapon}` (só para quem pegou) |
| `player:moved` | `{id, x, y, z, rotY}` |
| `player:shot` | `{shooterId, targetId, weaponId, hit}` |
| `player:hit` | `{targetId, hp, armor}` |
| `player:died` | `{id, killerId, weaponId}` |
| `match:ended` | `{matchId, placement, xpEarned, rankPointsDelta, diamondsEarned, kills}` |
| `announcement` | `{message}` |
| `error` | `{code, message}` (ex.: `speed_rejected`, `rate_limited`, `no_weapon`, `loot_too_far`) |

**Motor da partida:** mapa 800×800, avião atravessa o mapa, loot com
seed determinística, zona 400→300→200→120→60→25 (fases 30/25/20/15/10s),
dano fora da zona 2/4/8/12/16/20 por segundo, tick 10Hz, 4 veículos,
bots com skill 0,3–0,8. Armas (servidor decide o dano):
rifle 24/120m/8 por s, smg 16/60m/12 por s, shotgun 40/35m/2 por s,
sniper 80/200m/1 por s. Fim: XP = 50 + 25/abate + bônus por colocação
(vitória +200, top 10 +100, top 25 +50); rank −20..+40 por colocação;
vitória +10 💎. Tudo persistido em `matches`/`match_players` e no
`users` (xp/nível/abates/vitórias).
