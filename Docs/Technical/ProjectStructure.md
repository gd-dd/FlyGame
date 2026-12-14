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

## 角色白盒

打开 [角色3C白盒.scene](../../FlyGame/Assets/_FlyGame/Scenes/角色3C白盒.scene)。场景分为环境光照、固定场地、运动平台、白盒玩家、第三人称镜头和重力场。跑道和方向标的网格在 [Models/白盒](../../FlyGame/Assets/_FlyGame/Art/Models/白盒/)，颜色和核心物理材质在 [Materials/白盒](../../FlyGame/Assets/_FlyGame/Art/Materials/白盒/)。

### 在哪里调

| 选中对象 | 可以修改或观察的内容 |
| --- | --- |
| [白盒玩家](../../FlyGame/Assets/_FlyGame/Prefabs/白盒玩家.prefab) 根物体 | 控制器管理设计质量和负重。球形碰撞体半径默认 0.25 米。展开“实时物理量（只读）”查看真实质量、刚度和受力 |
| 白盒玩家的运行调试组件 | 分别勾选射线、法线、回正目标、速度、角速度、加速度、重力、支撑力、摩擦力和冲量。可独立打印状态、支点和间隔采样 |
| 表现层 · 核心示意 | 球壳、环带和前向标记随根物体运动。以后可在这一层接入模型与动画 |
| 重力场 | 旋转物体或修改本地重力加速度。多个场取同场景最近的启用项。零向量保留上次上方向，无场时读取工程重力 |
| 运动平台下的各个台面根物体 | 修改平移方向、振幅、速度或旋转轴和角速度。平移读取触点速度，转身读取平台绕当前重力上轴的角速度 |
| 第三人称镜头 | 调整距离、注视延迟、鼠标灵敏度、转镜侧倾和遮挡退让 |

### 一个物理步怎样运行

从 [PlayerController.cs](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/PlayerController.cs) 的 `FixedUpdate` 开始读。文件名带 `.State`、`.Forces` 的两份代码和主文件组成同一个组件，场景里只挂一次。

1. [输入](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/PlayerInput.cs) 把按键投到镜头水平面。控制器读取球心、速度、角速度和 [重力场](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/GravityField.cs)，再按碰撞冲量更新身体控制度。
2. [地面采样](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/GroundSampler.cs) 先沿重力发中心射线。两圈各 8 根斜射线与重力夹角默认 10° 和 30°。所有射线的实际长度都受腿长限制。中心无效时，根据球心相对各触点的速度预测下一物理步，选择水平距离最短的有效候选。
3. 松开移动键且只有斜射线可用时，把触点存到平台局部坐标。靠摩擦移向该点上方。中心恢复后由中心承重，回正目标保留到水平误差进入引擎接触容差。输入移动、遮挡、超出腿长、支撑物禁用或中心换到另一物体都会解除旧目标。同一步可选新支点，全部落空时保留原速度并受重力。
4. [状态与跳跃](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/PlayerController.State.cs) 根据控制度和支撑决定地面、空中或失衡。蓄力改变目标高度，松开后用当前下降速度和可用腿力估计刹住下降所需距离，再开始蹬地。
5. [受力与转向](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/PlayerController.Forces.cs) 先算地面法向力，再分配平移和转身所需的摩擦。动态支撑物在触点受到反向支撑力，同时受到反向转矩。[试玩平台](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/PracticePlatform.cs) 使用运动学刚体。
6. [相机](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/Gameplay/Character/PlayerThirdPersonCamera.cs) 在渲染前跟随核心。[状态面板与打印](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/UI/PlayerDiagnostics.cs) 和 [调试绘制](../../FlyGame/Assets/_FlyGame/Scripts/Runtime/UI/PlayerDiagnostics.Drawing.cs) 读取同一批采样结果。绿色粗线表示正在着力，灰线表示落空，红线表示命中但不可支撑，紫色十字表示回正目标。

### 如何看懂受力

平地默认设计质量为 70 千克，站高和腿长都是 1 米。站稳时控制器主动提供约 686.7 牛的支撑，偏离目标高度后再增加或减小支撑。因此站高等于腿长时也有有限刚度。站高应大于球半径并且不超过腿长。

| 量 | 算法和可观察结果 |
| --- | --- |
| 高度响应 | 设计质量为 `m₀`，响应时间为 `τ`。刚度 `k = m₀ / τ²`，阻尼 `c = 2m₀ / τ`。默认 0.1 秒对应 7000 牛/米和 1400 牛秒/米。增加负重会增加惯性，刚度不变 |
| 法向支撑 | 用法线方向的承重需求，加上高度误差乘刚度，减去相对法向速度乘阻尼。下限为零，上限 `F = 最大支撑合力 × 身体控制度`，默认满控制时为 2100 牛 |
| 切向牵引 | 设实际法向力为 `N`，摩擦系数为 `μ`，切向力上限为 `min(μN, √(F² − N²))`。无压力就没有牵引。碰撞体使用无摩擦材质，主动支撑只结算一次摩擦 |
| 平移和转身 | 抓地力上限为 `G`，有效脚底半径为 `r`。平移牵引力 `T` 与转向力矩 `M` 满足 `T² + (M/r)² ≤ G²`。急转时两者可同时生效，半径为零时只能平移 |
| 坡面和腾空 | 切向力还要抵消沿坡重力。上坡的加速余量通常更小，力量充足时仍可达到相同的沿坡速度。离地停止地面牵引和转向，保留角速度。空中扶正单独限力矩，可设为零 |
| 失衡 | 碰撞冲量除以质量得到速度变化，再按“完全失控撞击速度差”扣减控制度。轻撞后自动恢复。碰撞导致无法承重时，按左键开始恢复 |

站高等于腿长时，斜射线在平地站稳后会落空，这是几何上的正常现象。以 1 米长、偏离重力 30° 的射线为例，最多向下够到约 0.866 米。在缝边下落时，角度较小的内圈通常先够到地面。

### 转盘与急转弯

站在转盘中心时，触点线速度接近零，转盘仍有角速度。松开方向键或用 Tab 锁向横移，角色会跟随脚下平台旋转。可自由旋转的平台也会被角色带动，双方按各自的转动惯量趋于同速。偏离中心时，`ReadGroundMotion` 用触点在一个物理步内的实际位移估算平均速度，避免角色在匀速转盘上逐圈滑向圆心。

自由转向时，角色朝镜头换算出的移动方向转动。`TurnDemand` 按剩余角度和可用力矩算出还能及时刹住的转速。`DriveAcceleration` 分别处理沿目标方向的加速和横向制动。身体转过来以后，原有速度仍需要摩擦力逐步改变。

白盒玩家默认的“转向响应时间”为 0.08 秒，影响临近目标时的收尾、侧滑和重力扶正。“速度响应时间”为 0.10 秒，影响沿目标方向调速、制动和斜支点回正。“有效脚底半径”为 0.20 米，决定同样的抓地力能产生多大转矩。实际转完所需的时间还取决于角度、惯量和抓地力。

## 版本控制

- 引擎里的资源移动或重命名时一起移动 `.meta`，保留 GUID 和场景引用。新目录通过匹配版本的编辑器生成 `.meta`，空叶子目录以 `.gitkeep` 入库。
- `FlyGame/Packages/manifest.json` 与 `packages-lock.json` 保存依赖状态。引擎在本机维护 `Library/`、`Temp/`、`Logs/` 和 `UserSettings/`。
- 构建产物按需放到仓库根目录的 `Builds/<平台>/`，由 Git 忽略。
