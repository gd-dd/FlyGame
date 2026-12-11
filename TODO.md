# FlyGame 开发清单

## 当前阶段

原机器人移动 Demo 由 [RobotPMove](https://github.com/gd-dd/RobotPMove) 独立维护。此前的步态参数、物理实现、调试方法与回放记录随 Demo 归档。FlyGame 的下一项工作是确认新的角色方案。

- [ ] 在角色 3C 专项中确定新方案要验证的动作、输入与反馈。
- [ ] 策划根据新方案确定首个可玩里程碑的范围和通过条件。

已确认的世界观、玩法循环、机体与损伤设计见 [游戏需求简表](Docs/Design/GameBrief.md)。策划总控持续维护需求和任务交接，专项入口见 [对话分工与交接](Docs/Production/Coordination.md)。

## 2026-12-11 机器人 Demo 独立迁出

- 试玩场、机器人代码和预制体、美术源文件、步态预设与历史实测已归入 RobotPMove。可在 [迁出的 Demo 版本](https://github.com/gd-dd/RobotPMove/tree/d3567ab261b93b1df9ddb81630655374b536c057) 查阅。
- 清理后的工作目录与验收副本共 73 份工程文件逐一相符。两者均使用团结 1.10.1（2022.3.62t13）从空缓存导入，编译通过。两个旧 FBX 可载入，阵列复制窗口可解析，编辑器统计的机器人资源、项目场景与构建场景均为零。

## 项目基础

- 团结工程目录为 `FlyGame/`，引擎版本为 1.10.1（`2022.3.62t13`）。
- 旧角色 FBX 与阵列复制工具保留在原路径。目录位置见 [目录与资产约定](Docs/Technical/ProjectStructure.md)。
- 自有界面、编辑器工具、项目文档和代码导读遵循 [中文与协作约定](AGENTS.md)。
- 2026 年 11 月的工程初始化检查留存在 [初始检查与验证](Docs/Technical/InitialAudit.md)。
