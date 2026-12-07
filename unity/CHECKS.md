# BATTLE ROYALE 2025 ONLINE — Unity checks (static only, no Unity available)

Run: `python3 /tmp/check_unity.py` — **157 PASS, 0 FAIL** (2026-12-07).
The script is not shipped in the repo (it lives in /tmp); re-run it from there
or copy it into the project if you want it kept.

## Per-file results

| File | Balance () / [] / {} | Cross-checks |
|---|---|---|
| Network/ApiClient.cs | 158/158, 36/36, 82/82 | REST calls, DTOs, MiniJson usage |
| Network/MatchManager.cs | 223/223, 9/9, 88/88 | All UIManager/HUD/Zone/Loot/WS/Parachute/Vehicle calls |
| Network/MiniJson.cs | 153/153, 13/13, 51/51 | Parser + serializer |
| Network/NetworkPlayer.cs | 41/41, 8/8, 27/27 | — |
| Network/OnlineGameClient.cs | 123/123, 21/21, 85/85 | All 11 server event types, all 8 outgoing messages |
| World/GameManager.cs | 35/35, 7/7, 19/19 | MatchManager.IsOnline delegation |
| World/LootManager.cs | 73/73, 4/4, 30/30 | Weapon/Health/WS calls |
| World/VehicleController.cs | 43/43, 5/5, 24/24 | — |
| World/ZoneController.cs | 40/40, 3/3, 24/24 | — |
| Player/CameraController.cs | 18/18, 5/5, 8/8 | (copied unchanged) |
| Player/ParachuteController.cs | 41/41, 3/3, 24/24 | ThirdPersonController.mobileMoveInput |
| Player/PlayerHealth.cs | 22/22, 2/2, 13/13 | (copied unchanged) |
| Player/ThirdPersonController.cs | 32/32, 4/4, 14/14 | (copied unchanged) |
| Combat/EnemyAI.cs | 56/56, 6/6, 27/27 | IsServerBot, GameManager.RegisterKill |
| Combat/WeaponController.cs | 79/79, 8/8, 42/42 | SendShoot, NetworkPlayer, EnemyAI |
| UI/HUDController.cs | 72/72, 6/6, 41/41 | MatchManager/GameManager events, IsOnline guards |
| UI/UIManager.cs | 299/299, 13/13, 103/103 | All ApiClient + MatchManager calls |
| Mobile/MobileControls.cs | 29/29, 3/3, 19/19 | DropFromPlane, OpenParachute |
| Mobile/TouchJoystick.cs | 13/13, 2/2, 9/9 | (copied unchanged) |

Additional checks, all PASS:
- No `Socket.IO` / `socket.io` / `Engine.IO` in code (the words appear only in
  comments that forbid using it). Transport is `NativeWebSocket` only.
- No `TODO` / `FIXME` / `XXX` anywhere.
- Every `GetComponent<T>` / `GetComponentInParent<T>` /
  `FindObjectOfType<T>` / `AddComponent<T>` target class exists (15 refs).
- Every `+=` event subscription resolves to a declared `event` on the
  target class (OnlineGameClient ×12, ParachuteController, PlayerHealth,
  WeaponController, GameManager ×3, MatchManager ×2).
- `Packages/manifest.json` parses: `com.endel.nativewebsocket 1.1.5`,
  `com.unity.textmeshpro 3.0.6`, `com.unity.ai.navigation 1.1.5`,
  `com.unity.ugui 1.0.0`.
- `ProjectSettings/ProjectVersion.txt` = 2022.3.20f1.
- `ProjectSettings/ProjectSettings.asset`: productName `BATTLE ROYALE 2025`,
  Android minSdk 24, targetSdk 34, scriptingBackend Android = IL2CPP.
- `Assets/Scenes/Main.unity` exists (copied, not hand-written); `SETUP.md` and
  `README.md` exist.

## Bugs found by the checks and fixed

1. `MatchManager` used `vehicle.VehicleId` but `VehicleController` declared
   `vehicleId` (lowercase) — C# is case-sensitive, this would not compile.
   Fixed by renaming the field to `VehicleId`.
2. `OnlineGameClient` auto-reconnect checked `IsConnected` inside `OnClose`,
   but the socket state is already `Closed` at that point, so reconnect
   would never fire. Fixed with a `wasOpen` flag set in `OnOpen`.

## Verificação de contrato contra o backend real (2026-12-07, integração)

O backend em `../backend/` (plain ws, não o Socket.IO do DevKit) foi lido
e os DTOs foram corrigidos para bater exatamente com ele:

- **Auth/profile**: `player` com `id` numérico, `rankTier` (não `rank`),
  `equipped` como objeto `{skin, personagem, arma}` — `PlayerProfile`
  corrigido (`id: int`, `Rank => rankTier`, `EquippedDto`).
- **Friends**: `GET /api/friends` → `{friends: [{id, friend: {id, username,
  displayName}, status, direction}]}`; aceitar é
  `POST /api/friends/:id/accept` (não `/api/friends/accept`); recusar
  `POST /api/friends/:id/decline`; remover `DELETE /api/friends/:id`.
- **Status**: `GET /api/status` → `{maintenance, message, announcements:
  [{id, message, createdAt}], season: {id, name, endsAt}}`.
- **Ranking**: `{season, ranking: [{rank, username, displayName,
  rankPoints, rankTier, level, kills, wins, matches}]}`.
- **Shop**: `{items: [{id, name, type, price, rarity, season}]}`.
- **Passe**: `{level, xp, rewards: [{level, type, amount, itemId, name}],
  claimed: [níveis]}`.
- **Roster**: `{players: [{id, name, isBot, alive, x, z, hp}]}` (não
  `username`/`verified`/`bot`); `match:joined` é só
  `{matchId, mode, status}` — sem lista de jogadores.
- **Avião**: `{from: {x, z}, to: {x, z}}` (sem `y`, sem `duration`) — o
  cliente usa altitude 120 e duração padrão.
- **Loot**: `loot:spawned` traz `{loot: [{lootId, kind, weapon, x, z}]}` —
  `weapon` (não `weaponId`), coordenadas planas `x`/`z`. O servidor
  também envia `loot:taken {lootId, effect, hp, weapon}`, agora tratado
  (equipa a arma, aplica a vida).
- **Armas do servidor**: `rifle` (24 dmg, 120m, 8/s), `smg` (16, 60m,
  12/s), `shotgun` (40, 35m, 2/s), `sniper` (80, 200m, 1/s) — a tabela
  do `WeaponController` ganhou esses ids com os mesmos números.
- `match:ended` inclui `diamondsEarned` além de placement/XP/rank/kills.

O cliente ainda aceita a chave `user` como fallback no login/perfil
(compatibilidade com o DevKit), mas o backend real deste projeto usa
`player`.

## O que continua NÃO testado (lista honesta)

- **No Unity compile.** There is no Unity installation in this environment,
  so no C# compilation, no scene load, and no domain reload was performed.
  Static checks (above) are not a substitute: the first real test must be
  opening the project in Unity 2022.3.20f1 and fixing any compiler errors
  (most likely risks: NativeWebSocket API surface differences between
  versions, and `TextMesh`/`Slider` references on the RemotePlayer prefab).
- **No APK / EXE build.** Android Build Support + IL2CPP/ARM64 settings are
  configured on paper only.
- **No Unity-to-backend connection.** O backend real (`../backend/`) existe
  e foi testado ao vivo com cliente Node (join, avião, loot, zona — ver
  `../TESTES.md`), mas o cliente Unity nunca se conectou a ele: WS
  connect/join/move/shoot/loot/drop/vehicle/ping e todos os eventos do
  servidor não foram exercitados de dentro do Unity.
- **No real 50-player match.** Roster/plane/zone/loot sync, kill feed,
  placement/XP end screen, and auto-reconnect were never exercised live.
- **No scene wiring.** `Main.unity` is a copy of the v1 scene (small 20×20
  ground). The 800×800 map, buildings, plane, vehicles, UI Canvas and field
  assignments in `Assets/Scenes/SETUP.md` must still be done in the Editor.
- **No mobile device test.** Touch controls, joystick and buttons were not
  run on Android/iOS.
