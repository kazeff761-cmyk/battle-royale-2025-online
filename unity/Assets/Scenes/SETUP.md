# BATTLE ROYALE 2025 ONLINE — Scene Setup (Main.unity)

`Main.unity` is a **copy** of the scene from `battle-royale-2025-unity`
(it was NOT hand-written — Unity scene files are binary/YAML that must be
edited in the Editor). What the copied scene already contains:

| GameObject | Position | Notes |
|---|---|---|
| Ground | (0, 0, 0), scale 20×1×20 | Small test ground — **enlarge to 800×800 (see below)** |
| CoverBox_01 | (8, 1, 6), scale 3×2×3 | Cover box |
| CoverBox_02 | (-10, 1, -4), scale 4×2×2 | Cover box |
| Directional (light) | — | Sun |
| Main Camera | — | CameraController goes here |
| GameManager | (0, 0, 0) | GameManager.cs attached |
| PlayerSpawn | (0, 0, 0) | Player spawn point |
| ZoneCenter | (0, 0, 0) | ZoneController goes here |

The player GameObject itself is **not** in the copied scene (same as the
original project): create it in the Editor per the steps below.

## 1. Enlarge the map (800×800)

1. Select **Ground** → Transform Scale → `(800, 1, 800)`.
2. Keep the ground top at y = 0 (plane drop/landing assumes ground y ≈ 0.5).
3. Move **ZoneCenter** to (0, 0, 0) and attach `ZoneController` with
   `startRadius = 380`, `minRadius = 8`, `shrinkAmount = 60`,
   `timeBetweenShrinks = 45`. Attach a `zoneRing` (cylinder, scale 1,1,1 —
   the script scales it to the zone diameter).

## 2. Buildings (boxes) — add as Cube GameObjects

Coordinates are (x, y, z) with y = half the height (box sits on the ground).
All inside the 800×800 map (±400).

| Name | Position | Scale | Notes |
|---|---|---|---|
| Building_A | (-120, 4, -80) | (24, 8, 18) | 2-storey block |
| Building_B | (60, 4, -140) | (20, 8, 20) | 2-storey block |
| Building_C | (150, 3, 40) | (18, 6, 24) | Warehouse |
| Building_D | (-40, 3, 120) | (22, 6, 16) | Warehouse |
| Building_E | (220, 5, -60) | (16, 10, 16) | Tower |
| Building_F | (-220, 4, 90) | (20, 8, 20) | 2-storey block |
| Building_G | (20, 3, 220) | (24, 6, 14) | Long block |
| Building_H | (-160, 5, 200) | (16, 10, 16) | Tower |
| Cover_01 | (100, 1, 100) | (6, 2, 4) | Low cover |
| Cover_02 | (-90, 1, 30) | (4, 2, 6) | Low cover |
| Cover_03 | (0, 1, -220) | (8, 2, 4) | Low cover |
| Cover_04 | (260, 1, 160) | (4, 2, 6) | Low cover |
| Cover_05 | (-280, 1, -160) | (6, 2, 4) | Low cover |

Leave the existing `CoverBox_01` (8,1,6) and `CoverBox_02` (-10,1,-4) as-is.

## 3. Player (create in the Editor)

Create an empty GameObject **Player** (tag: `Player`) at `PlayerSpawn (0, 0, 0)`:

- Add `CharacterController` (Height 1.8, Radius 0.4, Center y 0.9).
- Add a visible body: Capsule (scale 1, 1, 1) as a child, or a character model.
- Add components: `ThirdPersonController`, `PlayerHealth`,
  `WeaponController`, `ParachuteController`, `MobileControls` (optional).
- `ThirdPersonController.cameraTransform` → Main Camera transform.
- `WeaponController.playerCamera` → Main Camera.
- `WeaponController.serverAuthoritative` → **checked** (online).
- `ParachuteController.parachuteObject` → optional plane/circle child above
  the player (create a flattened Sphere or a Quad, inactive by default).

**Main Camera**: add `CameraController`, set `target` → Player transform,
`distance = 5`, `height = 2`.

## 4. Network / managers (create empty GameObjects)

| GameObject | Component | Field assignments |
|---|---|---|
| Network | `ApiClient`, `OnlineGameClient`, `MatchManager` | `ApiClient.serverUrl` = your backend URL (see README). `OnlineGameClient.serverUrl` = same URL. `MatchManager.apiClient` → ApiClient; `onlineClient` → OnlineGameClient; `zoneController` → ZoneCenter; `lootManager` → LootManager object; `localPlayer` → Player; `uiManager` → UIManager object; `hud` → HUD object; `planeObject` → Plane object (below); `remotePlayerPrefab` → RemotePlayer prefab (below). |
| LootManager | `LootManager` | `onlineClient` → OnlineGameClient; `playerWeapon` → Player's WeaponController; `playerHealth` → Player's PlayerHealth; `localPlayer` → Player; `hud` → HUD object. Prefabs optional (primitives are used if empty). |
| UIManager | `UIManager`, `Canvas` (child) | All panels/texts/buttons per `UIManager.cs` [SerializeField] fields. Panels start inactive except Login. See README § "Wiring the UI". |
| HUD | `HUDController` | Health bar/slider, ammo/alive/kills/zone texts, loot + vehicle prompt texts, verified badge, kill feed text. |

## 5. Plane

Create an empty GameObject **Plane** at (-350, 120, -350), inactive by default:

- Add a stretched Box (scale 20, 2, 6) as a visual child, plus two wing boxes.
- `MatchManager.planeObject` → Plane.
- Default path (used if the server sends no `plane` message):
  from (-350, 120, -350) to (350, 120, 350), duration 25 s.
- The server's `plane {from, to}` overrides this path.

## 6. Vehicles

Create **3 vehicles** (empty GameObject + `VehicleController` + `BoxCollider`
size ~(2, 1, 4)):

| Name | Position | vehicleId |
|---|---|---|
| Vehicle_01 | (40, 0, -20) | `vehicle_01` |
| Vehicle_02 | (-120, 0, 80) | `vehicle_02` |
| Vehicle_03 | (180, 0, 120) | `vehicle_03` |

Visual: add a Box child (scale 2, 1, 4, y 0.7) + a smaller cabin box
(scale 1.6, 0.8, 2, y 1.5). `driverSeat` is auto-created if left empty.

## 7. Remote player prefab

Create a prefab **RemotePlayer** (in `Assets/Prefabs/`):

- Capsule body (red material) + `NetworkPlayer` component.
- Optional: `verifiedBadge` (small Quad/Sprite above the head, y ≈ 2.2,
  inactive by default), `playerNameText` (TextMesh, y ≈ 2.4),
  `healthBar` (World Space Canvas + Slider, y ≈ 2.0).
- Assign to `MatchManager.remotePlayerPrefab`. If left empty, the
  MatchManager builds a capsule at runtime instead.

## 8. Loot spawn points

Loot is spawned by the **server** (`loot:spawned`), not by fixed points in
the scene — no loot objects need to be placed by hand. Suggested server-side
spawn areas (for the backend team): near each building listed in §2, plus
(0, 0, 0) plaza. `LootManager` creates the pickup visuals at the positions
the server sends.

## 9. Zone center

`ZoneCenter` (0, 0, 0) with `ZoneController`. Online the server moves it via
`ApplyServerZone(cx, cz, radius, phase)`; offline it shrinks on its own.

## 10. Build Settings

File → Build Settings → add `Assets/Scenes/Main.unity` as scene 0.
See `unity/README.md` for the Android/Windows build steps.
