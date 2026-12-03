# 初始检查与验证

检查日期：2026-11-10。范围为仓库全部顶层目录、自有工程文件、包声明、项目设置及本机工具环境；二进制模型按文件与导入设置清点，第三方工具和生成缓存按类别检查。

## 初始化前清点

初始 Git 工作区干净，跟踪 855 个文件；祖先目录及仓库中未发现现成 `AGENTS.md`。

| 路径 | 文件数 | 结论 |
| --- | ---: | --- |
| `ArtAssets/` | 0 | 用户指定的静态美术源资产目录，为空 |
| `FlyGame/Assets/` | 36 | 13 个实际资产/脚本与 23 个 `.meta`，均保留 |
| `FlyGame/ProjectSettings/` | 25 | 团结引擎项目配置，均保留 |
| `FlyGame/Packages/` | 2 | 依赖清单与锁文件，原本被忽略规则误排除 |
| `FlyGame/.codely-cli/` | 790 | 语言服务、Node 依赖及 .NET 运行库，约 140 MiB，已有 Git 跟踪 |
| `FlyGame/Library/` | 415 | 导入与包缓存，约 110 MiB，由引擎维护 |
| `FlyGame/Logs/` | 4 | 原导入、包更新和 Shader 编译日志 |
| `FlyGame/UserSettings/` | 3 | 本机编辑器状态 |
| 根目录文件 | 2 | 原 `README.md` 与 `.gitignore` |
| 工程内其他文件 | 2 | `.codelyignore` 与旧 Codely 会话状态 |
| `.git/` | — | 版本历史与仓库元数据，保持原状 |

文件数为初始化前快照；编辑器验证会更新忽略的本机缓存和日志。

## 已有游戏内容

| 内容 | 现状 |
| --- | --- |
| `Assets/Scripts/SpringJointLine.cs` | 弹簧关节连线实验，更新 LineRenderer 两端位置；初始化时移动连接刚体 |
| `Assets/Editor/ArrayDuplicateWindow.cs` | `Tools/阵列复制窗口`，按 XYZ 数量与间距复制对象，支持 Undo |
| `Assets/Scenes/SampleScene.scene` | 关节、布料和动画实验场景，含 25 个“挂球”预制体实例及布料模型 |
| `Assets/Prefab/挂球.prefab` | 刚体、球形碰撞体、SpringJoint、LineRenderer 和连线脚本 |
| `Assets/Fbx/ClothTest/Clothtest.fbx` | 约 0.28 MiB 的布料实验模型 |
| `Assets/Fbx/Player/Player.fbx`、`Player2.fbx` | 约 35.2 MiB 与 48.9 MiB 的实验模型，正式使用时再评估目标平台预算 |
| `Assets/cube.anim` | 10 秒循环位移动画 |
| `Assets/Controler/cube.controller`、`Assets/Fbx/ClothTest/Clothtestt.controller` | 两个单状态动画控制器 |
| `Assets/Prefab/布料/双面材质/` | 一个双面材质及两个材质变体 |

这里已有实验资源，与根目录 `ArtAssets/` 为空并不冲突。未移动、重命名或替换这些文件。

## 环境与工程状态

- 项目版本：团结引擎 **1.10.1**，编辑器 **2022.3.62t13 (632f6144c187)**。
- 本机匹配编辑器：`E:\Ruanjian\TuanjieEditor\2022.3.62t13\Editor\Tuanjie.exe`；已安装 Windows、Android、iOS 平台支持。
- `productName` 已为 `FlyGame`；使用内置渲染管线、Linear 色彩空间、旧 Input Manager。
- manifest 有 31 项直接依赖，锁文件解析为 32 项，均为内置模块；未引入测试框架、URP 或新 Input System。
- 构建场景列表 `m_Scenes: []` 为空；尚未建立正式游戏启动和发布构建入口。
- 序列化使用团结引擎格式（如 `tag:yousandi.cn,2023`、`.scene`），现有 GUID 格式混用。新目录元信息由匹配编辑器生成，未仿造或重写旧 GUID。
- 原 Codely 会话文件含历史 `D:/` 路径及退出状态，属于本机生成状态，本次不手工改写。

## 本次完成与验证

1. 创建美术源文件分类、文档与工具目录；创建 `_FlyGame` 游戏内容目录。24 个叶子空目录有 `.gitkeep`，可随 Git 保存。
2. 新引擎内容树共 24 个目录，全部由编辑器生成对应 `.meta`，无缺失。
3. 移除错误的 `Packages/` 忽略规则，两份清单现在可纳入 Git；本机缓存规则仍生效。追加忽略新 Codely 安装及会话状态，不移除既有已跟踪工具文件。
4. 通过匹配编辑器运行隐藏批处理：`-batchmode -nographics -quit -projectPath E:\project\Tuanjie123\FlyGame\FlyGame -logFile <临时日志>`。完成脚本编译、资源导入和程序集重载，退出码 **0**。
5. 初始化前后对已有 `Assets/`、`ProjectSettings/`、`Packages/` 共 **63 个文件**逐个比较 SHA-256，**0 个变化、0 个丢失**。
6. 最终结构检查退出码 **0**：9 份 Markdown、4 个相对链接、24 份目录元信息、24 个叶子占位、2 份依赖 JSON、6 项忽略规则均通过；`git diff --check` 通过。

本机日志：`C:\Users\26318\AppData\Local\Temp\FlyGame-Initialization-48526b9524294daa8aed91df8b9b67b5\Editor-import.log`，同目录保存初始化前哈希快照 `baseline.json` 和检查结果 `verification.json`。日志含许可访问令牌刷新提示和退出时 Curl 42 提示，后续许可解析及批处理退出成功；没有发现脚本编译或资源导入失败。

本次为目录与文档初始化，未运行玩法测试、界面操作或发布构建；这些将在有具体功能和交付要求时纳入对应任务验收。
