# Deploy — FF 25 (hospedagem gratuita, Render)

O backend e o painel são **um único serviço**: o painel é servido pelo
backend em `/panel/`. Não há segundo serviço nem segundo banco.

## 1. Subir o código para o GitHub

1. Crie um repositório novo no GitHub (ex.: `battle-royale-2025-online`).
2. Envie **só a pasta `backend/` + a pasta `panel/`** (o Render só precisa
   delas; o Unity não vai para o servidor):

```bash
cd battle-royale-2025-online
git init
git add backend panel
git commit -m "Backend + painel FF 25"
git remote add origin https://github.com/SEU-USUARIO/battle-royale-2025-online.git
git push -u origin main
```

> O `backend/package.json` já aponta o painel em `../panel/` — mantenha
> as duas pastas lado a lado no repositório, senão o `/panel/` retorna 404.

## 2. Criar o Web Service no Render (plano gratuito)

1. Em https://dashboard.render.com → **New → Web Service** → conecte o
   repositório.
2. Configurações:
   - **Runtime:** Node
   - **Build Command:** `npm install` (Root Directory: `backend`)
   - **Start Command:** `npm start`
   - **Instance Type:** Free
3. Variáveis de ambiente (Environment):
   - `JWT_SECRET` — uma string longa e aleatória (segredo dos tokens)
   - `OWNER_SETUP_KEY` — uma chave só sua, usada uma única vez para criar
     o proprietário
   - `SEASON_ID=T1` e `SEASON_NAME=Temporada 1 — Origens` (opcional)
   - `PORT` é definido pelo Render automaticamente
4. **Create Web Service** e aguarde o deploy. A URL será algo como
   `https://battle-royale-2025-online.onrender.com`.

## 3. Criar o proprietário

```bash
curl -X POST https://SEU-BACKEND.onrender.com/api/setup/owner \
  -H 'Content-Type: application/json' -H 'x-setup-key: SUA_CHAVE' \
  -d '{"username":"kaka","password":"UMA_SENHA_FORTE"}'
```

Depois disso, **troque a `OWNER_SETUP_KEY`** no Render (ou apague-a): o
setup só funciona uma vez mesmo, mas não deixe a chave exposta.

## 4. Usar

- Painel: `https://SEU-BACKEND.onrender.com/panel/` — entre com a conta
  de proprietário; crie a equipe lá dentro.
- Jogo (Unity): no `ApiClient.serverUrl`, coloque a URL do backend
  (sem `/api` no final). O WebSocket usa `wss://` automaticamente.
- Saúde: `GET /health` deve devolver `{"ok":true,...}`.

## 5. Backups (importante no plano gratuito)

O disco do plano gratuito do Render é **efêmero**: se o serviço for
recriado, o `data/game.db` pode sumir. Faça backup regular:

- Pelo painel (só proprietário): botão de backup, ou
  `GET /api/admin/backup` com o token do proprietário.
- Local: `sh backend/scripts/backup.sh` (copia o `game.db` com data/hora).
- Ideal: suba para um disco persistente pago ou exporte o backup para um
  armazenamento externo com frequência.

## Limites do plano gratuito

- O serviço **dorme após inatividade** (~15 min sem uso): a primeira
  requisição depois disso demora ~30–60s para acordar. Partidas em
  andamento não sobrevivem ao sono — o servidor reinicia do zero.
- Sem HTTPS próprio além do `*.onrender.com` (já é HTTPS/WSS, ok).
- Para produção real (50 jogadores simultâneos, uptime), use um plano
  pago ou outro host com processo sempre ativo e disco persistente.
