# FF 25 — Backend

Backend do jogo FF 25 (battle royale 3D, Android). Rebuild do zero: Node 22+,
Express + WebSocket puro (`ws`, sem Socket.IO) + SQLite (`better-sqlite3`).

## Como rodar

```bash
npm install
npm start          # porta 3000 por padrão
```

## Variáveis de ambiente

| Variável | Padrão | Descrição |
|---|---|---|
| `PORT` | `3000` | Porta HTTP/WebSocket |
| `DB_PATH` | `./data/ff25.db` | Caminho do banco SQLite |
| `JWT_SECRET` | (segredo de dev) | Segredo do token HMAC-SHA256 — **defina em produção** |
| `OWNER_SETUP_KEY` | `change-me-setup-key` | Chave do header `x-setup-key` para criar o proprietário |
| `SEASON_ID` | `S2025` | ID da temporada criada na 1ª inicialização |
| `SEASON_NAME` | `Horizonte Final` | Nome da temporada |

A temporada termina 90 dias após a 1ª inicialização.

## Autenticação

Token HMAC-SHA256, 8h: `base64url(payload).base64url(sig)`, payload
`{sub, username, role, exp}`. Enviar no header `Authorization: Bearer <token>`.
Papéis: `proprietario > administrador > moderador > suporte > jogador`.
Toda rota admin checa a permissão no servidor. Senhas com bcrypt.

Primeiro uso: criar o proprietário uma única vez:

```bash
curl -X POST localhost:3000/api/setup/owner \
  -H 'x-setup-key: <OWNER_SETUP_KEY>' \
  -H 'Content-Type: application/json' \
  -d '{"username":"dono","password":"senha-forte"}'
```

## Rotas REST (JSON; erros sempre `{error, message}` em PT-BR)

| Rota | Descrição |
|---|---|
| `GET /health` | `{status:"ok"}` |
| `GET /api/status` | Temporada, manutenção, avisos, jogadores online |
| `POST /api/setup/owner` | Cria o proprietário (1ª vez, com `x-setup-key`) |
| `POST /api/auth/register` | Registro (senha mín. 8); 409 se duplicado; 503 em manutenção |
| `POST /api/auth/login` | Login; 401 credenciais, 403 banido, 503 manutenção (jogador) |
| `GET /api/player/profile` | Perfil com `level`, `xpToNext`, `rankTier` |
| `GET /api/shop` | Itens, `owned`, `equipped` |
| `POST /api/shop/buy` | Compra; 402 sem diamantes, 409 se já tem |
| `POST /api/player/equip` | Equipa; 403 se não possui |
| `GET /api/player/inventory` | Inventário + equipados |
| `GET /api/pass` | Passe clássico (30 níveis) + Hall (9 temporadas) |
| `POST /api/pass/claim` | Resgata recompensa; valida nível no servidor |
| `GET /api/ranking?limit=50` | Ranking por `rankPoints` |
| `GET /api/friends` | Amigos |
| `POST /api/friends/request` | Pedido de amizade |
| `POST /api/friends/:id/accept` / `decline` | Responde pedido |
| `DELETE /api/friends/:id` | Remove amizade |
| `POST /api/matches/create` | Cria partida (`solo`\|`duo`\|`squad`) → `{matchId}` |
| `GET /api/matches`, `GET /api/matches/:id` | Lista / detalhe |
| `GET /api/player/history` | Histórico de partidas do jogador |
| `GET /api/admin/users?search=&role=` | Lista usuários (staff) |
| `POST /api/admin/users/:id/diamonds` | Soma diamantes (pode ser negativo, nunca abaixo de 0) |
| `POST /api/admin/users/:id/ban` / `unban` | Banir / desbanir |
| `POST /api/admin/users/:id/verify` | Selo de verificado |
| `POST /api/admin/users/:id/role` | Muda papel (só proprietário vira administrador/proprietário) |
| `POST /api/admin/staff` | Cria conta de equipe (proprietário/administrador) |
| `DELETE /api/admin/staff/:id` | Remove equipe; nunca proprietário nem a própria conta |
| `GET /api/admin/audit` | Auditoria |
| `GET /api/admin/matches` | Partidas (admin) |
| `POST/GET /api/admin/announcements` | Avisos |
| `POST /api/admin/maintenance` | Liga/desliga manutenção |
| `POST /api/admin/backup` | Copia o `.db` para `./data/backup-<timestamp>.db` |
| `GET /api/admin/backups` | Lista backups |
| `GET /panel/` | Painel administrativo (estático de `../panel/`; 404 se não construído) |

## XP / nível / patente

- Nível 1 com 0 XP; nível L exige `50*(L-1)*L` XP acumulados
  (nível 2 aos 100 XP, nível 3 aos 300 XP).
- Patente por `rankPoints`: Bronze <100, Prata <300, Ouro <600,
  Platina <1000, Diamante <1500, Mestre <2000, Lendário 2000+.

## Passes

- **Clássico (30 níveis):** item nos níveis 10 (`skin-neon`), 20 (`arma-m4`)
  e 30 (`skin-dourada`); demais níveis dão `20 + 10*level` diamantes.
- **Hall das Temporadas (9 passes, 10 níveis):** 2017 Origens da Ilha,
  2018 Tempestade Neon, 2019 Reino de Gelo, 2020 Areia e Fogo,
  2021 Maré Sombria, 2022 Céu de Aço, 2023 Floresta Ancestral,
  2024 Eclipse Dourado, 2025 Horizonte Final. Nível global da recompensa =
  `índice*10 + nível`; progresso = `clamp(nívelDoJogador - índice*10, 0, 10)`.
  Diamantes nos níveis 1-4 e 6-9 (base `25 + 25*índice`, com bônus por faixa);
  item nos níveis 5 e 10.

## WebSocket (`/ws?token=...`)

Cliente → servidor: `join`, `move`, `shoot`, `jump`, `parachute`, `loot`, `leave`.
Servidor → cliente: `connected`, `match_state`, `player_joined`, `player_left`,
`player_died`, `zone_update`, `match_ended`, `error`.

- Fases: `waiting → plane → falling → playing → ended`.
- Zona encolhe a cada 45s; dano fora da zona.
- Partida completa até 12 jogadores com bots (`Bot-1..Bot-11`, IA simples).
- Times: solo (12), duo (6 duplas), squad (3 grupos de 4); sem fogo amigo.
- Vitória: +200 XP, +50 diamantes, +30 rankPoints. Kill: +25 XP, +5 diamantes,
  +3 rankPoints. Participação: +50 XP. Top 10: +10 rankPoints.
- Anticheat no servidor: distância/alcance/dano da arma validados, no máximo
  1 tiro/300ms, movimento > 50m por tick = teletransporte (rejeitado + auditoria).
- 3 veículos em posições fixas por partida (só visual).

## Segurança / operação

- Rate limiting em memória: auth 100 req/min/IP; geral 300 req/min/IP.
- Diamantes, dano, XP e patente só mudam no servidor — nunca confie no cliente.
- Testes: `npm test` (usa `node --test`, banco temporário).
