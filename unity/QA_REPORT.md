# BATTLE ROYALE 2025 — QA report

Date: 2026-12-07
Project target: Unity 2022.3.20f1

## Changes in this revision

- Added `Assets/Resources/FF25_LobbyBackground.png` and its Unity importer metadata.
- Login screen loads the image through `Resources.Load<Texture2D>` and draws it as a full-screen, cropped background with a dark readability overlay.
- Main lobby loads the same bundled image and draws it behind its menu and 3D character stage.
- The image is packaged inside the Unity project; it is not a separate runtime download and does not need to be copied manually.
- Added `Tools/verify_project.py` for repeatable offline structural checks.

## Automated checks executed

`python3 Tools/verify_project.py`

Result: **69 PASS, 0 FAIL**. Checks cover project version/package manifest, Main scene and build settings, RuntimeBootstrap scene attachment, background asset/import metadata/resource loading, login/lobby rendering references, presence of core game scripts, plain-WebSocket dependency declaration, script GUID resolution, and balanced C# delimiters.

## Not verified in this environment

- Unity Editor import, C# compilation, Android APK build, or Windows build.
- Actual runtime behavior on Android/PC, including login and lobby navigation.
- Authentication against the configured production backend.
- WebSocket handshake, match creation, matchmaking, movement synchronization, combat, bot population, match end, or reconnect behavior.
- Load/performance testing with 50 concurrent players.

Unity Editor/command-line build tools are not installed in this environment. Therefore the 69 checks are **static project checks**, not a Unity build or gameplay test, and they do not justify a 95% success guarantee.

## Important online dependency

The client expects REST routes under `/api` and a **plain WebSocket** endpoint at `/ws?token=JWT`. The README and CHECKS.md document that the DevKit backend shipped separately uses Socket.IO and is not compatible with this Unity client's plain-WebSocket transport without a backend adapter/implementation. The Unity project archive does not include a verified compatible backend deployment.

## How to repeat the checks

From the `unity/` project folder:

```bash
python3 Tools/verify_project.py
```

Then open the folder in Unity 2022.3.20f1, wait for package import, inspect the Console, and build/run the Main scene on target devices.
