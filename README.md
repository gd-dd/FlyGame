# FlyGame

FlyGame 游戏开发仓库。已确认方向为单人 PC 第三人称动作游戏，具体玩法见 [游戏需求简表](Docs/Design/GameBrief.md)。Codex 侧栏的 `FlyGame` 分类包含同名项目，展开项目即可看到策划、技术和美术对话。策划总控负责需求文档、任务分派和整体验收。

## 开发入口

- **引擎**：团结引擎 1.10.1，项目记录的编辑器版本为 `2022.3.62t13`。
- **打开工程**：在团结 Hub 中添加本仓库内的 `FlyGame/`，该目录包含 `Assets/`、`Packages/`、`ProjectSettings/`。
- **机器人模型**保存在 [RobotMannequin.prefab](FlyGame/Assets/_FlyGame/Prefabs/RobotMannequin.prefab)，包含分段外壳和 A 姿态关节点。
- **角色 3C 试玩**打开 [角色3C试玩.scene](FlyGame/Assets/_FlyGame/Scenes/角色3C试玩.scene) 进入 Play。WASD 或方向键移动。Ctrl 切换走跑，按住 Shift 疾跑。Tab 切换锁向横移，鼠标左键和右键分别伸出对应侧的手并尝试抓握，R 切换随镜头注视。空格蓄力 0.5 秒达到满力，松开起跳。布娃娃眩晕结束后左键开始撑地起身。场景根节点「重力场」可以改变重力方向。 [预制体](FlyGame/Assets/_FlyGame/Prefabs/角色3C玩家.prefab) · [角色物理详解](Docs/Technical/角色物理详解.md)
- **角色 3C 步态预设**在「玩家 → 双足控制 → 双足参数」选择预设，也可以把本次试玩的调参保存为 JSON。 [预设用法](Docs/Design/Robot3CPrototype.md#步态预设)
- **新增游戏内容**：统一放入 `FlyGame/Assets/_FlyGame/`。
- **美术源资产**：放入根目录 `ArtAssets/`，按需导出到引擎内容目录。目前只有目录与说明，没有新增美术资产。

## 目录

```text
FlyGame/                         仓库根目录
├─ ArtAssets/                    静态美术源文件与导出前素材
│  ├─ Concepts/                  概念与参考
│  ├─ Models/                    模型源文件
│  ├─ Textures/                  贴图源文件
│  ├─ Animations/                动画源文件
│  ├─ UI/                        UI 设计源文件
│  └─ VFX/                       特效源素材
├─ Docs/
│  ├─ Design/                    玩法与需求
│  ├─ Technical/                 结构、环境与现状
│  └─ Production/                总控与任务协作
├─ FlyGame/                      团结引擎工程
│  ├─ Assets/
│  │  ├─ _FlyGame/               自有游戏内容
│  │  ├─ Editor/                 阵列复制工具
│  │  └─ Fbx/Player/             已有角色模型
│  ├─ Packages/                  包声明与锁文件
│  └─ ProjectSettings/           项目设置
├─ Configs/Character3C/          双足控制 JSON 预设
├─ Tools/                        开发、验证和构建脚本入口
├─ AGENTS.md                     后续开发协作约定
└─ TODO.md                       当前任务与验证状态
```

详细说明见 [目录与资产约定](Docs/Technical/ProjectStructure.md)、[初始检查](Docs/Technical/InitialAudit.md)、[对话分工与交接](Docs/Production/Coordination.md)。任务状态和检查结果记录在 [开发清单](TODO.md)。

## 下一阶段

角色 3C 以机器人预制体为起点，按用户逐步确认的要求推进。总控据此与技术、美术专项确定各自的交付范围和验收方式。
