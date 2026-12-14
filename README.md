# FlyGame

FlyGame 是单人 PC 第三人称动作游戏。玩家利用钩爪、速度和位置突破关卡，探索世界塔。当前可试玩球形核心的第三人称移动白盒。玩法、部件与损伤规则见 [游戏需求简表](Docs/Design/GameBrief.md)。

原机器人移动 Demo 已独立为团结项目。要试玩旧版本，或查阅步态、抓握、布娃娃和起身的实现，请打开 [RobotPMove](https://github.com/gd-dd/RobotPMove)。

## 打开工程

在团结 Hub 中添加本仓库内的 `FlyGame/`，使用团结引擎 1.10.1（编辑器 `2022.3.62t13`）打开。版本号保存在 [ProjectVersion.txt](FlyGame/ProjectSettings/ProjectVersion.txt)。

打开 [角色3C白盒.scene](FlyGame/Assets/_FlyGame/Scenes/角色3C白盒.scene)，点击播放。沿中央跑道穿过门架可试跨缝，左右两侧有坡道和阶梯。蓝、橙平台分别以 1.2、6 米/秒往返，绿、紫平台分别以 30、120 度/秒旋转。

| 操作 | 效果 |
| --- | --- |
| WASD、鼠标移动 | 相对镜头移动、自由环绕。Esc 释放光标，单击游戏画面重新捕获 |
| Ctrl、Shift、Tab | Ctrl 切换走跑，按住 Shift 疾跑，Tab 切换锁向横移 |
| 空格 | 按住屈膝蓄力，0.5 秒蓄满，松开蹬地。轻点可短跳 |
| 鼠标左键 | 显示“左键恢复”时，点击开始恢复控制度 |
| R、鼠标左右键 | 切换注视、按住记录左右手意图。可用 F3 查看，模型动作待接入 |
| F1、F2、F3 | 开关状态面板、调试线和详细物理量。F3 会同时打开面板 |

选中层级里的 **白盒玩家** 即可调节质量、站高、腿长、力量、摩擦和射线。控制台默认打印状态变化，可单独开启“打印支点切换”和“打印物理采样”。旋转 **重力场** 可测试方向变化。详见 [角色白盒调参与代码导读](Docs/Technical/ProjectStructure.md#角色白盒)。

## 项目索引

| 内容 | 入口 |
| --- | --- |
| 游戏代码、场景和预制体 | [引擎内容目录](FlyGame/Assets/_FlyGame/) |
| 美术源文件 | [ArtAssets](ArtAssets/README.md) |
| 新增资源的位置与版本控制 | [目录与资产约定](Docs/Technical/ProjectStructure.md) |
| 策划、技术与美术对话分工 | [对话分工与交接](Docs/Production/Coordination.md) |
| 当前任务与验证记录 | [开发清单](TODO.md) |
