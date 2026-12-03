# 目录与资产约定

## 仓库内容

1. `ArtAssets/`：静态美术源文件，独立于引擎导入。
2. `FlyGame/`：实际团结引擎工程；打开工程时选择这一层。
3. `Docs/`、`Tools/`、`TODO.md`：设计、协作、工程工具和任务状态。
4. `Configs/Character3C/`：团结检查器读取和保存的角色双足参数预设。

## 新游戏内容

```text
FlyGame/Assets/_FlyGame/
├─ Art/
│  ├─ Models/
│  │  └─ RobotMannequin/
│  ├─ Textures/
│  ├─ Materials/
│  ├─ Animations/
│  ├─ Shaders/
│  ├─ VFX/
│  └─ UI/
├─ Audio/
│  ├─ Music/
│  └─ SFX/
├─ Scenes/
├─ Prefabs/
│  └─ RobotMannequin.prefab
├─ Scripts/
│  ├─ Runtime/
│  │  ├─ Core/
│  │  ├─ Gameplay/
│  │  └─ UI/
│  └─ Editor/
└─ Settings/
```

| 路径 | 用途 |
| --- | --- |
| `Art/` | 已导出或直接在引擎内制作的美术资源 |
| `Audio/` | 游戏使用的音乐和音效 |
| `Scenes/`、`Prefabs/` | 正式场景和可复用对象 |
| `Scripts/Runtime/Core/` | 按实际需要添加的运行时基础代码 |
| `Scripts/Runtime/Gameplay/` | 具体玩法代码，随功能建立子模块 |
| `Scripts/Runtime/UI/` | 界面交互代码 |
| `Scripts/Editor/` | 编辑器工具，避免混入运行时代码 |
| `Settings/` | 游戏配置资源、输入或渲染相关设置 |

机器人预制体保存在 `Prefabs/RobotMannequin.prefab`。分段壳体的网格与材质保存在 `Art/Models/RobotMannequin/`。A 姿态的关节点由刚性 `Transform` 层级保存，预制体没有 Avatar 或蒙皮。`Resources/`、`StreamingAssets/`、Addressables 与第三方目录待有真实需要时再添加。

## 旧内容与版本控制

- 保留 `Assets/Fbx/Player/` 下的 `Player.fbx`、`Player2.fbx`，以及 `Assets/Editor/ArrayDuplicateWindow.cs` 阵列复制工具和对应 `.meta`。
- 将来迁移旧资源时，单独安排任务并验证场景引用；保留 `.meta` 和 GUID。
- 新目录内 `.gitkeep` 用于保存空目录；匹配版本编辑器导入生成的 `.meta` 应一并纳入版本控制。
- `Packages/manifest.json` 与 `packages-lock.json` 保存依赖状态；`Library/`、`Temp/`、`Logs/`、`UserSettings/` 由本机维护。
- 构建产物放在根目录 `Builds/<平台>/`（按需生成，Git 忽略），不混入源码和美术源文件。
