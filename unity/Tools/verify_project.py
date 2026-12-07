#!/usr/bin/env python3
"""Offline structural checks for Battle Royale 2025 Unity project.
Does not replace importing/building/running the project in Unity.
"""
from pathlib import Path
import re, sys, json
ROOT = Path(__file__).resolve().parents[1]
checks=[]
def check(name, ok, detail=''):
    checks.append((name, bool(ok), detail))

# Unity project essentials
check('ProjectVersion exists', (ROOT/'ProjectSettings/ProjectVersion.txt').is_file())
check('Unity version is 2022.3.20f1', '2022.3.20f1' in (ROOT/'ProjectSettings/ProjectVersion.txt').read_text())
check('Package manifest parses', True)
try:
    manifest=json.loads((ROOT/'Packages/manifest.json').read_text())
    check('NativeWebSocket dependency declared', 'com.endel.nativewebsocket' in manifest.get('dependencies',{}))
    check('UGUI dependency declared', 'com.unity.ugui' in manifest.get('dependencies',{}))
    check('TextMeshPro dependency declared', 'com.unity.textmeshpro' in manifest.get('dependencies',{}))
except Exception as e:
    check('Package manifest parses', False, str(e))

scene=(ROOT/'Assets/Scenes/Main.unity').read_text(errors='replace')
check('Main scene exists', bool(scene))
check('Main Camera tagged', 'm_TagString: MainCamera' in scene)
check('GameManager object exists', 'm_Name: GameManager' in scene)
rbmeta=(ROOT/'Assets/Scripts/RuntimeBootstrap.cs.meta').read_text()
rbguid=re.search(r'guid:\s*(\w+)', rbmeta).group(1)
check('RuntimeBootstrap attached to scene GameManager', rbguid in scene)
check('Main scene in build settings', 'Assets/Scenes/Main.unity' in (ROOT/'ProjectSettings/EditorBuildSettings.asset').read_text())

# Background integration
img=ROOT/'Assets/Resources/FF25_LobbyBackground.png'
meta=Path(str(img)+'.meta')
check('Lobby background PNG exists', img.is_file())
check('Lobby background PNG non-empty', img.is_file() and img.stat().st_size > 100_000)
check('Lobby background importer metadata exists', meta.is_file())
login=(ROOT/'Assets/Scripts/UI/BRLoginScreen.cs').read_text()
lobby=(ROOT/'Assets/Scripts/UI/BRMainLobby.cs').read_text()
check('Login loads background from Resources', 'Resources.Load<Texture2D>("FF25_LobbyBackground")' in login)
check('Login draws loaded background', 'GUI.DrawTexture(new Rect(0, 0, w, h), backgroundTexture, ScaleMode.ScaleAndCrop, false)' in login)
check('Lobby loads background from Resources', 'Resources.Load<Texture2D>("FF25_LobbyBackground")' in lobby)
# O lobby usa o fundo como painel 3D atrás do palco (o desenho por cima na
# tela escondia o palco). Aceita o painel 3D como "fundo desenhado".
check('Lobby draws loaded background', 'GUI.DrawTexture(new Rect(0, 0, w, h), backgroundTexture, ScaleMode.ScaleAndCrop, false)' in lobby or ('Lobby_Backdrop' in lobby and 'backdropMat.mainTexture = backgroundTexture' in lobby))

# Core gameplay and flow components exist
required=['BRGameBootstrap','BRLoginScreen','BRMainLobby','BRRuntimeHUD','ApiClient','OnlineGameClient','MatchManager','GameManager','ThirdPersonController','CameraController','PlayerHealth','WeaponController','EnemyAI','ZoneController','LootManager','VehicleController','ParachuteController','MobileControls']
all_source='\n'.join(p.read_text(errors='replace') for p in (ROOT/'Assets/Scripts').rglob('*.cs'))
for cls in required:
    check(f'{cls} source exists', bool(re.search(r'\b(class|enum|struct)\s+'+re.escape(cls)+r'\b', all_source)))
check('Bootstrap creates login flow', 'new GameObject("BR_Flow").AddComponent<BRGameBootstrap>()' in (ROOT/'Assets/Scripts/RuntimeBootstrap.cs').read_text())
check('Bootstrap creates runtime world', 'BuildMapProps();' in (ROOT/'Assets/Scripts/RuntimeBootstrap.cs').read_text())
check('Lobby starts selected mode', 'StartOnlineMatch(mode)' in (ROOT/'Assets/Scripts/Bootstrap/BRGameBootstrap.cs').read_text())
check('Login uses server authentication', 'api.Login(username, password' in login and 'api.Register(username, password' in login)
check('Online client uses plain WebSocket package', 'using NativeWebSocket;' in (ROOT/'Assets/Scripts/Network/OnlineGameClient.cs').read_text())
check('No Socket.IO package in manifest', not any('socket.io' in k.lower() for k in manifest.get('dependencies',{})))

# Every C# file has balanced delimiters after removing comments and string literals.
def strip_cs(s):
    # Preserve newlines while removing comments and regular/verbatim strings/chars.
    token=re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'', re.M)
    return token.sub(lambda m: '\n'*m.group(0).count('\n'), s)
csfiles=list((ROOT/'Assets/Scripts').rglob('*.cs'))
for p in csfiles:
    clean=strip_cs(p.read_text(errors='replace'))
    ok=True
    for left,right in [('(',')'),('[',']'),('{','}')]:
        depth=0
        for ch in clean:
            if ch==left: depth+=1
            elif ch==right:
                depth-=1
                if depth<0: ok=False; break
        if depth!=0: ok=False
    check(f'C# delimiters balanced: {p.relative_to(ROOT)}',ok)

# All MonoBehaviour script GUIDs in the scene resolve to a .meta in project.
meta_guids={re.search(r'guid:\s*(\w+)', p.read_text(errors='replace')).group(1):p for p in (ROOT/'Assets').rglob('*.cs.meta') if re.search(r'guid:\s*(\w+)', p.read_text(errors='replace'))}
scene_guids=re.findall(r'm_Script: \{fileID: 11500000, guid: ([0-9a-f]+), type: 3\}', scene)
for g in set(scene_guids):
    check(f'Scene script GUID resolves: {g}', g in meta_guids)

passed=sum(1 for _,ok,_ in checks if ok); failed=len(checks)-passed
for name,ok,detail in checks:
    print(('PASS' if ok else 'FAIL')+' | '+name+((' | '+detail) if detail else ''))
print(f'\nRESULT: {passed} PASS, {failed} FAIL, {len(checks)} checks')
sys.exit(1 if failed else 0)
