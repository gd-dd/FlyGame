# 目录与资产约定

## 仓库入口

| 路径 | 存放内容 |
| --- | --- |
| `FlyGame/` | 实际团结引擎工程。在团结 Hub 中打开这一层 |
| `ArtAssets/` | 建模、贴图、概念图等静态美术源文件与导出前素材 |
| `Docs/Design/`、`Docs/Production/`、`Docs/Technical/` | 已确认的游戏设计、任务协作和工程说明 |
| `Tools/` | 开发、资源处理、验证与构建脚本 |
| `TODO.md` | 当前任务及已运行的验证 |

## 引擎内的自有内容

新内容放入 `FlyGame/Assets/_FlyGame/` 下的对应目录。

| 目录 | 用途 |
| --- | --- |
| `Art/` | 可由引擎使用的模型、贴图、材质、动画、Shader、特效和界面美术 |
| `Audio/` | 音乐与音效 |
| `Scenes/`、`Prefabs/` | 场景和可复用对象 |
| `Scripts/Runtime/Core/`、`Gameplay/`、`UI/` | 运行时的基础代码、玩法与界面 |
| `Scripts/Editor/` | 只在团结编辑器中运行的自有工具 |
| `Settings/` | 游戏配置、输入及渲染设置 |

原有的 [Player.fbx](../../FlyGame/Assets/Fbx/Player/Player.fbx)、[Player2.fbx](../../FlyGame/Assets/Fbx/Player/Player2.fbx) 和 [阵列复制窗口](../../FlyGame/Assets/Editor/ArrayDuplicateWindow.cs) 保存在各自的原目录。

## 版本控制

- 引擎里的资源移动或重命名时一起移动 `.meta`，保留 GUID 和场景引用。新目录通过匹配版本的编辑器生成 `.meta`，空叶子目录以 `.gitkeep` 入库。
- `FlyGame/Packages/manifest.json` 与 `packages-lock.json` 保存依赖状态。引擎在本机维护 `Library/`、`Temp/`、`Logs/` 和 `UserSettings/`。
- 构建产物按需放到仓库根目录的 `Builds/<平台>/`，由 Git 忽略。
