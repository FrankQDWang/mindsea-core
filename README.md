# mindsea-core

MindSea（识海）的世界规则引擎：世界法则、功法解释器和确定性模拟。

> 实体描述自己，引擎裁定世界。

游戏不提供现成招式，只提供感知、计算、记忆和施力这些底层能力。飞剑追踪、闪避、格挡都由玩家和 Agent 写成功法，结果由世界法则裁定。

## 现状

0.1c 源码已接入，并改写成参数化的法则（`Laws`），支持多种兵器、石柱、灵力恢复和每秒灵力上限。

编译和全部测试已通过，其中 1576 场 0.1c 旧比赛的结果不变（血量误差小于 0.00001）。

不需要另装 .NET SDK，Unity 6000.7 自带一份：

```sh
alias udotnet=/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/Resources/Scripting/DotNetSdk/dotnet
udotnet run --project Tests~
udotnet run --project Tests~ -- duel <配置文件夹> <配置文件夹>
```

- [与 Unity 客户端的接口](docs/interface.md)
- [0.2 世界法则草案](docs/laws-0.2-draft.md)：可玩版本使用的规则，含炼器、法术、场、灵盾和符咒。
- [0.1c 世界法则](docs/laws-0.1c.md)：旧实验，已与源码核对，仅供参考和重放。

## 边界

- 纯 C#，不引用 `UnityEngine`，可以脱离 Unity 批量跑对战和测试。
- 这里是规则的唯一权威来源。[mindsea-arena](https://github.com/FrankQDWang/mindsea-arena) 只负责输入和表现，不自行计算伤害、灵力或碰撞。
- 同样的开局和输入，在命令行和 Unity 里每一步都一位不差，见[同一局处处一样](docs/interface.md#同一局处处一样)。
- 每次改动世界法则都要提升法则版本。功法和回放记录自己依赖的版本。
