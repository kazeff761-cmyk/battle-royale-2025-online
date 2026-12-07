# BATTLE ROYALE 2025 ONLINE — Unity Client

Unity 2022.3 LTS client for the FF 25 online backend.
Plain WebSocket (`NativeWebSocket`) — **no Socket.IO**. The backend speaks
plain `ws` JSON at `{serverUrl}/ws?token=JWT` plus REST at `{serverUrl}/api`.

> ⚠️ The DevKit backend shipped in the zip uses Socket.IO. This Unity client
> follows the **task API contract (plain ws)** instead. If you run the DevKit
> backend as-is, the WS connection will fail — the backend must implement the
> plain-ws contract (see `unity/CHECKS.md` § "Contract notes"). The HTTP auth
> routes are compatible with both.

## 1. Open in Unity Hub

1. Install **Unity 2022.3.20f1** (LTS) + **Android Build Support** module
   (for APK) in Unity Hub.
2. Unity Hub → Add → select this `unity/` folder → Open.
3. First open resolves packages from `Packages/manifest.json`:
   `com.endel.nativewebsocket 1.1.5`, `com.unity.ai.navigation 1.1.5`,
   `com.unity.textmeshpro 3.0.6`, `com.unity.ugui 1.0.0`.
   (NativeWebSocket comes from Git — needs internet on first import.)

## 2. Configure the server URL

Two places, same value (no trailing `/api`):

- `Network` GameObject → **ApiClient.serverUrl**
  e.g. `https://seu-backend.onrender.com` (production)
  or `http://localhost:3000` (local test).
- `Network` GameObject → **OnlineGameClient.serverUrl** — same value.
  The ws/wss URL is derived automatically (`http→ws`, `https→wss`).

The JWT is saved after login in PlayerPrefs key `br2025_token` and reused
on the next launch (auto-login).

## 3. Wire the scene

Follow **`Assets/Scenes/SETUP.md`** step by step (map 800×800, buildings,
player, Network/LootManager/UIManager/HUD objects, plane, vehicles,
RemotePlayer prefab). The scene `Assets/Scenes/Main.unity` is a copy of the
original project's scene (small 20×20 test ground) — it must be enlarged and
extended in the Editor as documented; nothing was hand-edited in the .unity
file beyond copying it.

### Wiring the UI (UIManager)

`UIManager` is code-driven: every panel/text/button is a `[SerializeField]`.
Create one Canvas (Screen Space – Overlay) with these panels (all inactive
except **LoginPanel** at start) and drag the references in:

- **LoginPanel**: `usernameInput`, `passwordInput` (TMP_InputField),
  `loginButton`, `registerButton`, `loginStatusText`.
- **LobbyPanel**: `profileNameText`, `diamondsText`, `rankText`, `levelText`,
  `verifiedBadge` (GameObject with ✓), `seasonText`, `announcementsText`,
  `playSoloButton`, `playDuoButton`, `playSquadButton`, `shopButton`,
  `passButton`, `rankingButton`, `friendsButton`, `profileButton`,
  `logoutButton`, `lobbyStatusText`.
- **ShopPanel / PassPanel / RankingPanel / FriendsPanel / ProfilePanel**:
  list text + close button each. Shop also needs `shopItemIdInput`
  (type the item id shown in the list) + `buyButton`. Friends needs
  `friendUsernameInput` + `friendRequestButton` and `friendAcceptIdInput` +
  `friendAcceptButton`.
- **HUDPanel**: the `HUDController` fields (health bar, ammo, alive, kills,
  zone timer, loot prompt, vehicle prompt, verified badge, kill feed).
- **EndPanel**: `endStatsText`, `backToLobbyButton`.
- **PlanePromptPanel**: `planePromptText`, `dropButton` ("PULAR").

Buttons are wired by code in `UIManager.Start()` — no OnClick setup needed.
Missing fields are null-safe (that screen just does less).

### Mobile controls

`MobileControls` shows joystick + buttons on Android/iOS (or with
`forceMobileControls` in the Editor). Wire its buttons to
`OnFireButtonDown/Up`, `OnJumpButton`, `OnReloadButton`,
`OnDropButton` (jump from plane), `OnParachuteButton` (open parachute).

## 4. Controls

| Input | Action |
|---|---|
| WASD / setas | Mover (andar) |
| Mouse | Girar câmera / mirar |
| Shift | Correr |
| Espaço | Pular / abrir o paraquedas (em queda) |
| C | Agachar |
| Mouse esq. (segurar) | Atirar |
| R | Recarregar |
| E | Pegar loot / entrar ou sair do veículo |
| F | Pular do avião |
| Touch | Joystick esquerdo = mover; arrastar lado direito = câmera; botões = atirar/pular/recarregar/paraquedas |

## 5. Build APK (Android)

1. File → Build Settings → Platform **Android** → Switch Platform.
2. Player Settings → **Product Name**: `BATTLE ROYALE 2025`.
3. Player Settings → Android → **Minimum API Level 24**, **Target API 34**,
   **Scripting Backend: IL2CPP**, **Target Architectures: ARM64** (only).
4. Add `Assets/Scenes/Main.unity` to Scenes In Build (scene 0).
5. Build → APK. Install on a device with Android 7+ (API 24).
6. For a release APK/AAB: set a keystore in Player Settings → Publishing
   Settings (do not ship the debug keystore).

## 6. Build Windows (.exe)

1. File → Build Settings → Platform **Windows, Mac, Linux** → Switch Platform.
2. Architecture **x86_64**, same scene list.
3. Build → folder → run `BATTLE ROYALE 2025.exe`.

## 7. How a match works (online flow)

Login/Register → Lobby (profile, diamonds, rank, season, announcements) →
Play Solo/Duo/Squad → `POST /api/matches/create` → WS connect
`{ws}/ws?token=JWT` → `join {matchId}` → `match:joined` (roster) →
`plane {from,to}` (fly, press F to drop) → parachute fall (Space opens) →
land → play: zone syncs from the server, loot spawns from the server,
shooting is server-authoritative (`shoot` → server → `player:hit`),
vehicles sync via player position → `match:ended {placement, xpEarned,
rankPointsDelta}` → end screen → lobby.

## 8. Project layout

```
Assets/
  Scenes/Main.unity        (copied scene — extend per SETUP.md)
  Scenes/SETUP.md          (exact objects/positions to add in the Editor)
  Scripts/
    Network/ApiClient.cs          REST client (auth/profile/shop/pass/ranking/friends/status)
    Network/OnlineGameClient.cs   plain-WS client (NativeWebSocket) + message DTOs
    Network/MiniJson.cs           tiny JSON parser (reads "type", builds outgoing JSON)
    Network/NetworkPlayer.cs      remote player/bot avatar (lerp, health, verified, die)
    Network/MatchManager.cs       match orchestrator (lobby→plane→drop→play→end)
    World/LootManager.cs          server loot spawns + E pickup
    World/VehicleController.cs    drivable vehicle (WASD, E enter/exit)
    World/ZoneController.cs       server zone (ApplyServerZone) + local fallback
    World/GameManager.cs          offline mode; delegates online
    Player/ThirdPersonController.cs  (unchanged from v1)
    Player/CameraController.cs       (unchanged from v1)
    Player/PlayerHealth.cs           (unchanged from v1)
    Player/ParachuteController.cs    plane drop + parachute
    Combat/WeaponController.cs       weapon table + server-authoritative shooting
    Combat/EnemyAI.cs                local bots; IsServerBot disables AI online
    UI/HUDController.cs              HUD + prompts + verified badge + kill feed
    UI/UIManager.cs                  login/lobby/shop/pass/ranking/friends/profile/HUD/end
    Mobile/MobileControls.cs         touch controls + drop/parachute buttons
    Mobile/TouchJoystick.cs          (unchanged from v1)
Packages/manifest.json     (NativeWebSocket 1.1.5 + TextMeshPro + ai.navigation + ugui)
ProjectSettings/ProjectVersion.txt   2022.3.20f1
ProjectSettings/ProjectSettings.asset (productName BATTLE ROYALE 2025, Android 24/34, IL2CPP)
```

## 9. Background image and QA

The login screen and main lobby use `Assets/Resources/FF25_LobbyBackground.png`. It is bundled in the project and loaded with `Resources.Load`, so you do not need to add or upload the image separately. Run `python3 Tools/verify_project.py` for offline structural checks. See `QA_REPORT.md` for exactly what was and was not tested.

## 10. What was NOT tested

No Unity was available in this environment, so **nothing was compiled in
Unity, no APK/EXE was built, and no real match was played**. See
`unity/CHECKS.md` for the static checks that were run (brace balance,
cross-reference grep, no Socket.IO) and the list of assumptions about the
backend contract (friends endpoints, ranking/shop/pass response shapes,
`player` vs `user` key — the client accepts both for auth/profile).
