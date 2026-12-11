# FlyGame

FlyGame 是单人 PC 第三人称动作游戏。玩家利用钩爪、速度和位置突破关卡，探索世界塔。角色将采用新的实现方案，具体做法待定。玩法、部件与损伤规则见 [游戏需求简表](Docs/Design/GameBrief.md)。

原机器人移动 Demo 已独立为团结项目。要试玩旧版本，或查阅步态、抓握、布娃娃和起身的实现，请打开 [RobotPMove](https://github.com/gd-dd/RobotPMove)。

## 打开工程

在团结 Hub 中添加本仓库内的 `FlyGame/`，使用团结引擎 1.10.1（编辑器 `2022.3.62t13`）打开。版本号保存在 [ProjectVersion.txt](FlyGame/ProjectSettings/ProjectVersion.txt)。

| 内容 | 入口 |
| --- | --- |
| 游戏代码、场景和预制体 | [引擎内容目录](FlyGame/Assets/_FlyGame/) |
| 美术源文件 | [ArtAssets](ArtAssets/README.md) |
| 新增资源的位置与版本控制 | [目录与资产约定](Docs/Technical/ProjectStructure.md) |
| 策划、技术与美术对话分工 | [对话分工与交接](Docs/Production/Coordination.md) |
| 当前任务与验证记录 | [开发清单](TODO.md) |
