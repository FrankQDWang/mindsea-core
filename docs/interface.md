# 与 Unity 客户端的接口

客户端只通过这些类型使用引擎。改动其中任何一个，都要先和 mindsea-arena 约定。

```csharp
var world = new Arena(Laws.Draft02, Loadout.FromFiles("初试", files), npcLoadout); // 编译失败或神识超限抛 FormatException，Message 可直接显示
Spawn.Place(world, 12);                 // 0 号在 -Z 侧，1 号在 +Z 侧
world.Step(inputA, inputB);             // 每 1/60 秒一次，直到 world.Finished
```

| 读取 | 含义 |
| --- | --- |
| `world.B[i]` | 物体：`P` 位置、`Velocity`、`Radius`、`HalfHeight`、`Material`。下标 = 所属方 + 2 × 槽位，0 和 1 是修士，槽位 1 起是兵器。没有兵器的槽位是 `null` |
| `world.HP[side]` `world.Qi[side]` | 生命、灵力 |
| `world.MoveCommand[side]` | 本步的移动指令，用来选动作 |
| `world.Impacts[0..ImpactCount]` | 本步的接触，用来触发特效和受击动作。`Other` 为 -1 表示墙或石柱 |
| `world.Laws` | 场地尺寸、石柱、上限 |

`InputFrame`：`Aim` 瞄准方向，`Move` 移动（世界坐标，长度不超过 1），`Held` 和 `Alt` 主副键，`Focus` 把按键只发给某个兵器槽位。

坐标与 Unity 一致：左手系，+Y 向上，单位米，地面 y = 0。修士的 `P` 在身体中心，脚底在 `P.Y - Radius - HalfHeight`。

## 约束

- 不引用 `UnityEngine`，兼容 C# 9 和 .NET Standard 2.1，`Step` 中不分配内存。
- Unity 以 git 包的形式引入本仓库，缺少 `.meta` 的文件会被忽略。新增文件后运行 `python3 Tools~/make_metas.py`。
- `main` 必须始终能编译并通过测试。

## 功法文件

一套配置是一个文件夹：`1.light.mind`、`2.heavy.mind`、`body.mind`，数字是槽位，中间是材质。`mindsea/2` 比 `mindsea/1` 多两个输入：`stick`（玩家的移动指令）和 `qi`（剩余灵力比例，0 到 1）。
