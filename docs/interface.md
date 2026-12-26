# 与 Unity 客户端的接口

客户端只通过这些类型使用引擎。改动其中任何一个，都要先和 mindsea-arena 约定。

```csharp
var world = new Arena(Laws.Draft02, Loadout.FromFiles("初试", files), npcLoadout); // 配置不合规抛 FormatException，Message 列出全部问题，可直接显示
Spawn.Place(world, 12);                 // 0 号在 -Z 侧，1 号在 +Z 侧
world.Step(inputA, inputB);             // 每 1/60 秒一次，直到 world.Finished
```

| 读取 | 含义 |
| --- | --- |
| `world.B[i]` | 物体：`P` 位置、`Velocity`、`Radius`、`HalfHeight`、`Material`。下标 = 所属方 + 2 × 槽位，0 和 1 是修士，槽位 1 起是兵器。没有兵器的槽位是 `null` |
| `world.WeaponSlots` | 兵器槽位数。兵器下标不会超过 `1 + 2 × WeaponSlots` |
| `world.SpellIndex(side)` | 该方灵团的下标，没带法术为 -1。灵团未凝聚时 `world.B[下标]` 为 `null`，战斗中会出现和消失 |
| `world.SpellReadyAt[side]` | 从哪一个 `Tick` 起可以再次施法 |
| `world.Charged(side)` `world.Feeding(side)` | 该方的法术是不是蓄势的，现在是不是停在头顶灌着 |
| `world.SpellCharge[side]` | 这一团灌了多少，0 到 1。飞出去以后保持不变，画大小和亮度用它 |
| `world.BurstRange(side)` | 该方这一团灵团炸开的半径，灌得越多越大 |
| `world.HasShield(side)` | 该方带没带灵盾 |
| `world.ShieldHard[side]` `world.ShieldAt[side]` | 灵盾现在多硬，0 到 1；灵气堆在哪边，零向量是平均护全身，长度 1 是全堆到那一侧 |
| `world.ShieldTired[side]` | 灵盾堆在一侧撑了几秒，减去歇过的。越大越费灵力，收起来会慢慢回到 0 |
| `world.ShieldSaved[side]` `world.ShieldSpent[side]` `world.ShieldFirst[side]` | 灵盾一共挡下多少伤害、花了多少灵力、第一次挡住的 `Tick`（没挡过是 -1） |
| `world.HasField(side)` `world.FieldOnSelf(side)` | 该方带没带场，场放在自己身上还是准星那边 |
| `world.FieldOpen(side)` | 该方的场现在是否生效。`Tick` 在按下和 `FieldStart` 之间时正在成形，可以先画预兆 |
| `world.FieldAt[side]` `world.Laws.FieldRadius` | 场的球心和半径 |
| `world.FieldStart[side]` `world.FieldEnd[side]` | 从哪个 `Tick` 起生效，到哪个 `Tick` 结束。总量用完会提前结束 |
| `world.FieldLeft[side]` `world.Laws.FieldBudget` | 总量还剩多少，满值多少 |
| `world.FieldReadyAt[side]` | 从哪一个 `Tick` 起可以再放一个场 |
| `world.HP[side]` `world.Qi[side]` | 生命、灵力 |
| `world.Winner` | 胜方 0 或 1，平手为 -1。`world.Finished` 之后就是最终结果。不要自己比血量，占满灵脉的一方血少也算赢 |
| `world.VeinHeld[side]` | 该方累计独占灵脉的步数，满 `world.Laws.VeinTicks` 就赢。除以 60 是秒数 |
| `world.VeinHolder` | 现在独占灵脉的一方，无人或双方都在时为 -1 |
| `world.InVein(side)` | 该方现在是否在灵脉里。双方都在就是争夺中，谁都不计时 |
| `world.Laws.Vein` `world.Laws.VeinRadius` | 灵脉的球心和半径，用来画范围。`VeinTicks` 为 0 表示没有灵脉 |
| `world.MoveCommand[side]` | 本步的移动指令，用来选动作 |
| `world.Impacts[0..ImpactCount]` | 本步的接触，最多记 32 次，用来触发特效和受击动作。`Other` 为 -1 表示墙或石柱。灵团炸伤修士时 `Speed` 为 0，`Other` 是灵团下标。`Damage` 是真正受到的伤害，`Blocked` 是灵盾挡掉的。兵器带性时另有 `Burn`（之后会烧掉的血）、`Chill` 和 `Daze`（秒）、`Decay`（灵力）。灼烧掉血时不会再有接触 |
| `world.Events[0..EventCount]` | 本步事件：`Cast` 凝聚、`Burst` 炸开、`Talisman` 符咒触发、`Release` 蓄势的灵团松手飞出（`Strength` 是灌了多少，0 到 1）、`Field` 放下一个场（这时还没生效，`Point` 是球心，`Strength` 是半径，`Body` 是施法者）。含所属方 `Side`、物体 `Body`、符咒序号 `Index`（从 0 起）、位置 `Point`、方向 `Direction`、强度 `Strength`（m/s） |
| `world.Burn[side]` `world.Chill[side]` `world.Daze[side]` | 身上还剩多少灼烧（血）、冻住和失控（秒） |
| `world.Strain[side]` | 功法要的推力是上限的几倍。长时间超过 1.5，说明兵器太重，这套功法带不动 |
| `world.Laws` | 场地尺寸、石柱、上限 |

`Laws.Find(version)` 返回录像当时的规则：`0.2-draft.10` 到现行版本，还有 `0.1c`，别的返回 `null`。重放旧录像时用它，不要用 `Laws.Draft02`。

`InputFrame`：`Aim` 瞄准方向，`Move` 移动（世界坐标，长度不超过 1），`Held` 和 `Alt` 主副键，`Focus` 把按键只发给某个兵器槽位。`Cast` 是施法键的按住状态，引擎自己判断按下的瞬间。灵团和场共用这个键，蓄势的灵团要一直按着才会灌。`Shield` 是灵盾的键，按住有效，只有 `shield.self.mind` 能读到。

`AgentPilot.Read(world, side, hold, reaction)` 返回 Agent 的 `InputFrame`：瞄准对手、按住主键、灵力充足时施法。带的是场时，身边的场等有兵器冲过来才放，准星那边的场在对手 12 m 以内时放。蓄势的灵团灌满才松手。有兵器冲过来时按住盾键。`hold` 是按住主键的时间比例，默认 1，调低就是更容易的对手。`reaction` 是 `new AgentPilot.Reaction { Delay = .25f }`，每方一个，让施法键和盾键晚这么多秒按下，像真人一样；不传就是立刻按。

`world.Ask(body, frame)` 返回 `B[body]` 的功法在下一步会对这份输入给出的推力，只读，不影响战斗，也不改功法的记忆。分别用按住和不按副键的 `frame` 各问一次，结果相同，就说明副键此刻不起作用。没有功法、物体不在或已失去控制时返回零。下一步里灵团的凝聚和炸开不计入。功法每两步执行一次，在不执行的那一步问，得到的是“现在执行会怎样”。

坐标与 Unity 一致：左手系，+Y 向上，单位米，地面 y = 0。修士的 `P` 在身体中心，脚底在 `P.Y - Radius - HalfHeight`。

## 炼器

规则在 `Laws.Crafting`，没有炼器的旧版本是 `null`。

| 调用 | 作用 |
| --- | --- |
| `crafting.Stuffs` `crafting.Works` | 料表和工表 |
| `crafting.Read(文字)` | 读成 `Blueprint`。写错抛 `FormatException`，写明第几行 |
| `blueprint.ToString()` | 写回文字，再读一遍得到同一张图纸 |
| `crafting.Work(blueprint, 灵力上限)` | 推演，返回 `Outcome`：`Failure`（`None`、`Wild` 炸炉、`Light`、`Heavy`、`Qi`）、`Why` 中文原因、`Material` 成品、`Stages` 合料后和每道工后的样子、`Qi` 开炉用灵、`Clash` 相冲。炸炉时 `Stages` 最后一项就是出事的那一步 |
| `new Weapon(材质, 功法, 图纸文字)` | 带图纸的兵器。材质是功法原来为哪种兵器写的，用来换算推力 |

炼出来的 `Material` 的 `Id` 是 `craft`，`Heat` 正是火、负是寒，`Thunder` 正是雷、负是蚀。

## 约束

- 不引用 `UnityEngine`，兼容 C# 9 和 .NET Standard 2.1，`Step` 中不分配内存。
- Unity 以 git 包的形式引入本仓库，缺少 `.meta` 的文件会被忽略。新增文件后运行 `python3 Tools~/make_metas.py`。
- `main` 必须始终能编译并通过测试。

## 同一局处处一样

开局、规则版本、两套配置和每一步的 `InputFrame` 都一样，算出来的每一步就完全一样，一位不差。在 .NET 命令行、Unity 编辑器、Mac 程序（苹果芯片和英特尔）上核对过 160 局。Windows、手机、网页和 IL2CPP 还没有核对。

以前不是这样。Unity 的 Mono 算小数时，中间的结果多留几位，.NET 每算一步就取整。160 局全都有差别，10 局连输赢都变了。`0.1.5` 起引擎每一步都明确取整，结果和 .NET 原来的一致，胜率表不用重测。**在 Unity 里录的旧录像，用新引擎重放会对不上。**

要靠它分享录像，客户端要注意：

- 录像存每一步交给 `Step` 的 `InputFrame`，不要重放时再算一遍。小数要一位不差地存，用 `BitConverter.SingleToInt32Bits`，或者写成 `"G9"`。
- 自己摆开局时，把位置和速度的小数也存下来。
- 不要改 `World` 里的东西，除了开局的位置和速度。

改 `Runtime` 时：每次小数加减乘除的结果都要写 `(float)`，或者直接存进字段、传给方法、返回。向量的点乘、长度、归一、叉乘和取负用 `Exact` 里的，不用 `Vector3` 自带的。`Math.Sin`、`Math.Pow` 这类各个系统算得不一样，不能用。

| 检查 | 查什么 |
| --- | --- |
| `dotnet run --project Tests~` | 读一遍源码，列出没有取整的地方；再把 160 局和 `Tests~/Fixtures/same.txt` 比对。不需要 Unity |
| `Tools~/same.sh` | 同样的 160 局，在命令行、Unity 编辑器和打包的 Mac 程序里各跑一遍，全部比对。约两分半 |
| `Tools~/same.sh --write` | 有意改了规则或陪练以后，先重写 `same.txt`，再比对 |

## 功法文件

一套配置是一个文件夹：`1.light.mind`、`2.heavy.mind`、`body.mind`，数字是槽位，中间是材质。`mindsea/2` 比 `mindsea/1` 多三个输入：`stick`（玩家的移动指令）、`qi`（剩余灵力比例，0 到 1）和 `vein`（从这里指向灵脉中心的向量）。输入的名字不能再拿来给自己的行命名。

可选的还有：

- `1.craft`：1 号兵器的图纸，见[炼器](laws-0.2-draft.md#炼器)。没有它就是文件名写的那种兵器。
- `spell.mind`：灵团怎么飞，写法和兵器相同。
- `spell.charge.mind`：能蓄势的灵团，写法和 `spell.mind` 相同。
- `field.self.mind` 或 `field.aim.mind`：放一个场。这两个文件和两种灵团，一共只能带一个。能读的输入较少，见[法则](laws-0.2-draft.md#场)。
- `shield.self.mind`：灵盾，用 `mindsea/3` 编写，见[法则](laws-0.2-draft.md#灵盾)。
- `talisman1.<目标>.mind`、`talisman2.<目标>.mind`：目标是 `self`、`spell` 或兵器槽位数字。用 `mindsea/3` 编写，最后两行是 `when 布尔名` 和 `push 向量名`。两张符不能贴同一件兵器，否则 `Loadout.Problems` 会报错。

兵器槽位必须从 1 开始连续编号。

`loadout.Problems(laws)` 不抛异常，返回全部问题的列表，每条写明文件、行号和原因，空列表表示可以上场。

## 命令行试招

`dotnet run --project Tests~ --` 后面接：

| 命令 | 作用 |
| --- | --- |
| `check <配置>` | 列出全部问题和每个文件占用的神识。不合规时退出码为 1 |
| `duel <配置> <配置>` | 两套互打 6 场（相距 8、12、16 m，双方换位），给出每场的战报。`End` 是结束方式：`knockout` 打倒、`vein` 占满灵脉、`time` 时间到 |
| `duel … --json` | 同样的内容，标准输出只有 JSON |
| `duel … --trace 文件.csv` | 另把第一场（相距 8 m）写成表格，每 0.1 秒一行，含双方位置、速度、血量、灵力、独占灵脉的秒数和是否感知到来袭。`a` 是写在前面的配置 |
| `duel … --hold 0.6` | 前面那套只在 60% 的时间里按住主键，用来看真人操作时是否还管用 |
| `league <配置> <配置> …` | 所有配置循环对打，给出胜率、时长和伤害来源 |
| `skill <配置> <配置> …` | 看按键值多少：同一套分别乱按、只按一个键、练出会看来剑、距离和灵力的按法，比较胜率。练习要打很多场，十几套约需半小时到一小时。加 `--walk` 改为绕着对手走位 |

`Tests~/Loadouts` 是一组风格各异的配置，用来检验平衡，也可以当写法参考。它们主要由 Agent 使用，有些不听方向键或左右键。游戏里的同名配置可能不同。其中“双燕”“回马”“坠岳”“风轮”“借势”“藏锋”来自用大白话创造功法的试作。`Tests~/Strong` 是 13 套强招，以后拿它们量新配置和新规则的强弱，见[优化后的招式会打成什么样](strong-play.md)。
