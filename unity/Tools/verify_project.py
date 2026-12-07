#!/usr/bin/env python3
"""Verificacao estatica do projeto Unity FF 25 (rebuild do zero).

Roda sem Unity e sem compilador C#: checa arquivos, settings, referencias
e equilibrio de chaves/parenteeses/colchetes de todos os .cs.
Saida: N PASS, 0 FAIL (ou lista as falhas). Exit code 0 so se 0 FAIL.
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PASS = 0
FAIL = 0
FAILURES = []


def check(name, ok, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + name)
    else:
        FAIL += 1
        FAILURES.append(name + (" — " + detail if detail else ""))
        print("FAIL  " + name + (" — " + detail if detail else ""))


def read(path):
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        return f.read()


def cs_files():
    out = []
    for base, _dirs, files in os.walk(os.path.join(ROOT, "Assets")):
        for fn in sorted(files):
            if fn.endswith(".cs"):
                out.append(os.path.join(base, fn))
    return out


# ---------- 1. Estrutura de arquivos ----------
REQUIRED = [
    "ProjectSettings/ProjectSettings.asset",
    "ProjectSettings/TagManager.asset",
    "ProjectSettings/EditorBuildSettings.asset",
    "Packages/manifest.json",
    "Assets/Scenes/Main.unity",
    "Assets/Resources/FF25_LobbyBackground.png",
    "Assets/Scripts/Network/MiniJson.cs",
    "Assets/Scripts/Network/ApiClient.cs",
    "Assets/Scripts/Network/OnlineGameClient.cs",
    "Assets/Scripts/Network/MatchManager.cs",
    "Assets/Scripts/Network/NetworkPlayer.cs",
    "Assets/Scripts/Progression/BRProfile.cs",
    "Assets/Scripts/UI/SkinCatalog.cs",
    "Assets/Scripts/UI/FF25Materials.cs",
    "Assets/Scripts/UI/BRLoginScreen.cs",
    "Assets/Scripts/UI/BRMainLobby.cs",
    "Assets/Scripts/UI/BRRuntimeHUD.cs",
    "Assets/Scripts/Bootstrap/BRGameBootstrap.cs",
    "Assets/Scripts/RuntimeBootstrap.cs",
    "Assets/Scripts/Player/ThirdPersonController.cs",
    "Assets/Scripts/Player/CameraController.cs",
    "Assets/Scripts/Player/PlayerHealth.cs",
    "Assets/Scripts/Player/ParachuteController.cs",
    "Assets/Scripts/Combat/WeaponController.cs",
    "Assets/Scripts/World/ZoneController.cs",
    "Assets/Scripts/World/GameManager.cs",
    "Assets/Scripts/World/LootManager.cs",
    "Assets/Scripts/World/VehicleController.cs",
]
for rel in REQUIRED:
    check("existe " + rel, os.path.isfile(os.path.join(ROOT, rel)))

# ---------- 2. TagManager: 7 tags padrao ----------
tag_path = os.path.join(ROOT, "ProjectSettings/TagManager.asset")
tags = []
if os.path.isfile(tag_path):
    txt = read(tag_path)
    for t in ["Untagged", "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController"]:
        if re.search(r"^\s*-\s*" + t + r"\s*$", txt, re.M):
            tags.append(t)
check("TagManager tem as 7 tags padrao",
      tags == ["Untagged", "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController"],
      "faltando: " + str(set(["Untagged", "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController"]) - set(tags)))

# ---------- 3. ProjectSettings ----------
ps_path = os.path.join(ROOT, "ProjectSettings/ProjectSettings.asset")
ps = read(ps_path) if os.path.isfile(ps_path) else ""
check("bundle id Android com.battleroyale2025.ff25",
      "Android: com.battleroyale2025.ff25" in ps)
check("productName FF 25", "productName: FF 25" in ps)
check("companyName FF25", "companyName: FF25" in ps)
check("defaultScreenOrientation 3 (LandscapeLeft)",
      re.search(r"defaultScreenOrientation:\s*3\b", ps) is not None)

# ---------- 4. EditorBuildSettings registra Main.unity ----------
ebs_path = os.path.join(ROOT, "ProjectSettings/EditorBuildSettings.asset")
ebs = read(ebs_path) if os.path.isfile(ebs_path) else ""
check("EditorBuildSettings registra Assets/Scenes/Main.unity habilitada",
      "path: Assets/Scenes/Main.unity" in ebs and "enabled: 1" in ebs)

# ---------- 4b. PlayerSettings sem armadilhas que travam o build ----------
# LICAO DOS BUILDS #16/#17: o rebuild tinha m_BuildTargetGraphicsAPIs
# com Android = API 3 (Direct3D12, invalido no Android) e o build travava
# com SIGSEGV em GetShaderVariant na exportacao. O projeto antigo nao
# tinha esse bloco (usa o padrao OpenGLES3). E activeInputHandler: 1
# (Input System novo) sem o pacote, com codigo usando o Input antigo.
ps_path = os.path.join(ROOT, "ProjectSettings/ProjectSettings.asset")
ps = read(ps_path) if os.path.isfile(ps_path) else ""
check("PlayerSettings: sem m_BuildTargetGraphicsAPIs com Direct3D no Android",
      "m_BuildTargetGraphicsAPIs" not in ps or "- 3" not in ps,
      "Android com API Direct3D12 trava a compilacao de shaders")
check("PlayerSettings: activeInputHandler nao e 1 sem o pacote Input System",
      "activeInputHandler: 1" not in ps,
      "o codigo usa Input antigo (Input.touches/GetMouseButton)")

# ---------- 5. manifest.json com os modulos embutidos necessarios ----------
# LICAO DO BUILD #15: manifest vazio corta os modulos embutidos (imgui,
# unitywebrequest, audio, physics) e o build falha com CS1069 (GUIStyle
# nao encontrado). O projeto NAO usa pacotes externos (sem NativeWebSocket),
# mas PRECISA dos modulos embutidos que o codigo usa.
man_path = os.path.join(ROOT, "Packages/manifest.json")
REQUIRED_MODULES = ["com.unity.modules.imgui", "com.unity.modules.unitywebrequest",
                    "com.unity.modules.audio", "com.unity.modules.physics",
                    "com.unity.modules.jsonserialize"]
try:
    man = json.load(open(man_path))
    deps = man.get("dependencies", {})
    missing = [m for m in REQUIRED_MODULES if m not in deps]
    check("manifest.json tem os modulos embutidos necessarios (imgui/webrequest/audio/physics/json)",
          not missing, "faltando: " + str(missing))
    check("manifest.json sem pacotes externos (sem NativeWebSocket)",
          "com.endel.nativewebsocket" not in deps, "deps: " + str(deps))
except Exception as e:
    check("manifest.json tem os modulos embutidos necessarios (imgui/webrequest/audio/physics/json)", False, str(e))

# ---------- 6. Cena Main.unity ----------
scene_path = os.path.join(ROOT, "Assets/Scenes/Main.unity")
scene = read(scene_path) if os.path.isfile(scene_path) else ""
check("Main.unity referencia o RuntimeBootstrap (guid db9e6bf31389450a9b0a0fd9a1acb978)",
      "db9e6bf31389450a9b0a0fd9a1acb978" in scene)
check("Main.unity tem Main Camera com tag MainCamera",
      "m_Name: Main Camera" in scene and "m_TagString: MainCamera" in scene)
check("Main.unity tem Directional Light", "m_Name: Directional Light" in scene)
check("Main.unity tem Ground 800x800 (escala 80)",
      "m_Name: Ground" in scene and "m_LocalScale: {x: 80, y: 1, z: 80}" in scene)
check("Main.unity tem GameManager com RuntimeBootstrap",
      "m_Name: GameManager" in scene)
check("Main.unity: cor de limpeza azul-ceu",
      "m_BackGroundColor: {r: 0.529, g: 0.808, b: 0.922, a: 1}" in scene)

# ---------- 7. Servidor correto, sem localhost ----------
api_path = os.path.join(ROOT, "Assets/Scripts/Network/ApiClient.cs")
api = read(api_path) if os.path.isfile(api_path) else ""
check("serverUrl = https://battle-royale-2025-online.onrender.com",
      "https://battle-royale-2025-online.onrender.com" in api)
localhost_hits = []
for f in cs_files():
    if "localhost" in read(f):
        localhost_hits.append(os.path.basename(f))
check("nenhum localhost nos scripts", not localhost_hits, str(localhost_hits))
check("OnlineGameClient deriva wss do serverUrl",
      "wss://" in read(os.path.join(ROOT, "Assets/Scripts/Network/OnlineGameClient.cs")))

# ---------- 8. Sem UnityEngine.UI / EventSystems / TMPro ----------
bad_ui = []
for f in cs_files():
    txt = read(f)
    for banned in ["UnityEngine.UI", "UnityEngine.EventSystems", "TMPro", "using UnityEngine.UI"]:
        if banned in txt:
            bad_ui.append(os.path.basename(f) + ":" + banned)
check("nenhum uso de UnityEngine.UI / EventSystems / TMPro", not bad_ui, str(bad_ui))

# ---------- 9. Shader.Find: so no helper, com checagem; zero new Material(Shader.Find ----------
danger = []
shader_find_files = []
for f in cs_files():
    txt = read(f)
    if "new Material(Shader.Find" in txt:
        danger.append(os.path.basename(f))
    if "Shader.Find" in txt:
        shader_find_files.append(os.path.basename(f))
check("zero ocorrencias de 'new Material(Shader.Find' sem checagem", not danger, str(danger))
check("Shader.Find so em FF25Materials.cs",
      shader_find_files == ["FF25Materials.cs"], str(shader_find_files))
helper = read(os.path.join(ROOT, "Assets/Scripts/UI/FF25Materials.cs"))
null_checks = helper.count("if (s == null)") + helper.count("if (s != null)")
check("FF25Materials checa null em todos os Shader.Find",
      null_checks >= 6 and "return null" in helper,
      "checagens de null encontradas: %d" % null_checks)

# ---------- 10. OnGUI nas telas BR ----------
for name in ["BRLoginScreen.cs", "BRMainLobby.cs", "BRRuntimeHUD.cs"]:
    p = None
    for f in cs_files():
        if f.endswith(name):
            p = f
    check("OnGUI presente em " + name, p is not None and "void OnGUI()" in read(p))

# ---------- 11. .meta para cada arquivo em Assets ----------
missing_meta = []
bad_guid = []
guids_seen = {}
for base, _dirs, files in os.walk(os.path.join(ROOT, "Assets")):
    for fn in sorted(files):
        if fn.endswith(".meta"):
            continue
        full = os.path.join(base, fn)
        meta = full + ".meta"
        if not os.path.isfile(meta):
            missing_meta.append(os.path.relpath(full, ROOT))
            continue
        m = re.search(r"guid:\s*([0-9a-f]{32})\b", read(meta))
        if not m:
            bad_guid.append(os.path.relpath(meta, ROOT) + " (sem guid 32 hex)")
        else:
            g = m.group(1)
            if g in guids_seen:
                bad_guid.append(os.path.relpath(meta, ROOT) + " (guid duplicado de " + guids_seen[g] + ")")
            guids_seen[g] = os.path.relpath(meta, ROOT)
check("todo arquivo em Assets/ tem .meta", not missing_meta, str(missing_meta))
check(".meta com GUID unico de 32 hex", not bad_guid, str(bad_guid))

# ---------- 12. Equilibrio de chaves/parenteeses/colchetes nos .cs ----------
def balanced(text):
    stack = []
    pairs = {")": "(", "]": "[", "}": "{"}
    i = 0
    n = len(text)
    while i < n:
        c = text[i]
        if c == "/" and i + 1 < n and text[i + 1] == "/":
            while i < n and text[i] != "\n":
                i += 1
            continue
        if c == "/" and i + 1 < n and text[i + 1] == "*":
            i += 2
            while i + 1 < n and not (text[i] == "*" and text[i + 1] == "/"):
                i += 1
            i += 2
            continue
        if c == '"' or c == "'":
            quote = c
            i += 1
            while i < n:
                if text[i] == "\\":
                    i += 2
                    continue
                if text[i] == quote:
                    i += 1
                    break
                if quote == '"' and text[i] == "\n":
                    break
                i += 1
            continue
        if c in "([{":
            stack.append(c)
        elif c in ")]}":
            if not stack or stack[-1] != pairs[c]:
                return False, "fechamento inesperado %r na pos %d" % (c, i)
            stack.pop()
        i += 1
    if stack:
        return False, "abertos sem fechar: " + "".join(stack)
    return True, ""


unbalanced = []
for f in cs_files():
    ok, detail = balanced(read(f))
    if not ok:
        unbalanced.append(os.path.basename(f) + ": " + detail)
check("chaves/parenteeses/colchetes balanceados em todos os .cs", not unbalanced, str(unbalanced))

# ---------- 13. Referencias cruzadas basicas ----------
rt = read(os.path.join(ROOT, "Assets/Scripts/RuntimeBootstrap.cs"))
check("RuntimeBootstrap tem [RuntimeInitializeOnLoadMethod] AutoStart",
      "RuntimeInitializeOnLoadMethod" in rt and "static void AutoStart" in rt)
check("RuntimeBootstrap Awake com try/finally (BuildBRFlow sempre)",
      "try" in rt and "finally" in rt and "BuildBRFlow()" in rt)
check("RuntimeBootstrap tem EnsureNetwork (cria ApiClient/OnlineGameClient)",
      "EnsureNetwork()" in rt and "AddComponent<ApiClient>()" in rt and "AddComponent<OnlineGameClient>()" in rt)
mm = read(os.path.join(ROOT, "Assets/Scripts/Network/MatchManager.cs"))
check("MatchManager: connectTimeoutSeconds = 25",
      "connectTimeoutSeconds = 25" in mm)
check("MatchManager: timeout -> Idle + 'Não foi possível conectar'",
      "Não foi possível conectar ao servidor. Tente de novo." in mm)
gm = read(os.path.join(ROOT, "Assets/Scripts/World/GameManager.cs"))
check("GameManager: guarda contra enemySpawnPoints nulos",
      "enemySpawnPoints == null" in gm)
lobby = read(os.path.join(ROOT, "Assets/Scripts/UI/BRMainLobby.cs"))
check("Lobby: 9 temporadas 2017-2025 presentes",
      all(str(y) in lobby for y in range(2017, 2026)))
check("Lobby: camera (0, 3.4, -10.5) FOV 52",
      "new Vector3(0f, 3.4f, -10.5f)" in lobby and "fieldOfView = 52" in lobby)
sk = read(os.path.join(ROOT, "Assets/Scripts/UI/SkinCatalog.cs"))
check("SkinCatalog: 12 itens originais",
      sk.count("new SkinItemDef(") == 12)
hud = read(os.path.join(ROOT, "Assets/Scripts/UI/BRRuntimeHUD.cs"))
check("HUD: painel CONECTANDO + VOLTAR AO LOBBY + VOCE FOI ELIMINADO",
      "CONECTANDO..." in hud and "VOLTAR AO LOBBY" in hud and "VOCÊ FOI ELIMINADO" in hud)

print()
print("Resultado: %d PASS, %d FAIL" % (PASS, FAIL))
if FAILURES:
    print("Falhas:")
    for f in FAILURES:
        print("  - " + f)
sys.exit(1 if FAIL else 0)
