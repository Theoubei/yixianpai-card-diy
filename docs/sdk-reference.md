# SDK 参考

命名空间：`Yx.ModSdk`（`YxMod`、`ModContext`、`GameScene`）、`Yx.ModSdk.Hooks`（`ModHooks`）、`Yx.ModSdk.Hosting`（`Topics`、`SdkRuntime`）、`Yx.ModSdk.Game`（GameAPI、`CardUi`）、`Yx.ModSdk.Unity`（`Ui`、`UiKit`、`NativeUi`、`SceneDetector`）、`Yx.Shared`（`ISubscription`、`HookContext`、`ModStates`）。示例都遵守 [ilruntime-rules.md](ilruntime-rules.md)。

> **SDK 1.0.2**：本仓库 `sdk/` 里的 DLL 与 MOD 管理器 1.0.1 及以后版本随附的游戏内运行时完全一致。标注「1.0.2 新增」的接口（`ctx.Lang` / `ctx.T`、`ctx.Rpc`、`ctx.Native`、`CardUi`、`NativeUi`、`Ui.ApplyFont`）在更早的管理器上不存在，用到它们的 mod 请让玩家先更新管理器。更新记录见 [CHANGELOG.md](../CHANGELOG.md)。

## 入口与生命周期

```csharp
public sealed class ModMain : YxMod
{
 public override void OnLoad(ModContext ctx) { }
 public override void OnGameReady() { }
 public override void OnSceneChanged(GameScene scene) { }
 public override void OnUpdate() { }
 public override void OnDisable() { }
}
```

入口类由 `manifest.json` 的 `entryType`（完整类名）指定，必须公共、有公共无参构造函数。所有回调在 Unity 主线程执行。

| 回调 | 何时 | 说明 |
|---|---|---|
| `OnLoad(ctx)` | 登记后立即调用一次 | 绑定配置、注册热键、订阅事件、注册服务、登记钩子。**抛异常视为加载失败**，状态 `failed`；宿主会补调一次 `OnDisable`（让你清理已经建了一半的东西——所以 `OnDisable` 里用到的字段要判空），此后不再有任何回调。`OnLoad` 返回后宿主上报配置 schema（`configSchema` 事件） |
| `OnGameReady()` | 首次进入大厅 / 对局（`SceneDetector` 识别到 `Lobby`/`Placement`/`Battle`）调用一次 | 热重载后若游戏已就绪立即补调 |
| `OnSceneChanged(scene)` | 场景变化（每 0.5 s 轮询一次） | `GameScene`：`Unknown=0, Lobby=1, Placement=2, Battle=3, Home=4`。`Unknown`（加载过渡）不触发。加载后若已有场景立即补调。已知：结算画面识别为 `Placement`，加载 / 选角识别为 `Lobby` |
| `OnUpdate()` | 每帧 | 不需要就不要覆写 |
| `OnDisable()` | 软停用、错误熔断、热重载前 | 销毁自己创建的界面对象。**热键、事件订阅、主线程任务、服务、钩子由宿主自动清理**，不必手动 `Cancel`。异常只记 warn，不影响停用 |

主循环每帧顺序（`Bootstrap.Pump`）：任务队列（`Post`/`Delay`/`EveryFrame`）→ 热键 → 场景轮询（每 0.5 s）→ `OnUpdate` → Loader 面板。

### `ctx` 与 `Context`

`OnLoad(ModContext ctx)` 的参数和基类属性 `Context` 是同一个对象。约定：`OnLoad` 里用参数 `ctx`，其余回调与私有方法用 `Context`。

### 状态与错误预算

`ModStates`：`pending` → `running` → `disabled`（管理器 / 测试停用）或 `failed`（加载失败或熔断）。

每次回调（生命周期、热键、事件、配置回调、主线程任务、钩子处理器）都被 try/catch 包住：异常记 error 日志并计入该 mod 的 `ErrorBudget`。**60 秒滑动窗口内第 5 次异常**触发熔断：状态 `failed`、`OnDisable`、自动清理，日志"短时间内连续出错，已自动停用"。热重载会重置预算。

`ctx.Log.Error(msg, ex)` 只写日志，不计入预算；主动抛出才计入。

## `ctx.ModId` / `ctx.Version`

manifest 的 `id` 与 `version`。`id` 不能以 `yx.` 开头（宿主保留）。

## `ctx.Log`

`Debug/Info/Warn/Error(string)`、`Error(string, Exception)`。进入 `LogBuffer`（容量 5000 条，管理器定期 Drain；缓冲满时**新**日志被丢弃并计数，Drain 后恢复）。

```csharp
ctx.Log.Info("loaded v" + ctx.Version);
```

## `ctx.Config`

`ConfigEntry<T> Bind<T>(section, key, defaultValue, description)`，T 限 `bool`/`int`/`float`/`string`/enum；其它类型抛 `NotSupportedException`。`ConfigEntry<T>`：`Value`（读写）、`Section`、`Key`、`OnChanged(Action<T>)`。值由管理器读写 `config/<modId>.json` 并在运行中下发，游戏内不做文件读写。只有值真正变化的键会触发 `OnChanged` 与 `configChanged` 事件。enum 以名字存储，大小写不敏感解析，解析失败回默认值。

```csharp
_count = ctx.Config.Bind("general", "count", 3, "问候次数");
_count.OnChanged(OnCountChanged);

void OnCountChanged(int value)
{
 Context.Log.Info("count " + value.ToString(CultureInfo.InvariantCulture));
}
```

## `ctx.Input`

`bool RegisterHotkey(id, defaultBinding, Action callback)`：绑定写法 `"F8"`、`"Ctrl+Shift+D"`（大小写不敏感，修饰键顺序 CTRL、SHIFT、ALT）。可用键：字母、数字、F1–F15、`TAB`/`SPACE`/`ENTER`/`ESC`/方向键/`BACKQUOTE`/`MOUSE0-2`。热键自动成为配置项 `hotkeys.<id>`（类型 `hotkey`），用户在管理器改键后即时生效。组合键已被占用时返回 `false`、记 warn、发 `hotkeyConflict` 事件，该热键暂不生效直到改成未占用的组合。`string GetBinding(id)` 读当前绑定。

```csharp
bool ok = ctx.Input.RegisterHotkey("greet", "F8", Greet);
```

## `ctx.Events`

全部返回 `ISubscription`（`Cancel()` / `IsActive`），停用时自动取消。

| 方法 | 触发 |
|---|---|
| `OnRoundStarted(Action<int>)` | 摆牌 / 战斗场景下回合号变化 |
| `OnBattleStarted(Action)` | `Placement` → `Battle` |
| `OnBattleEnded(Action)` | 离开 `Battle` |
| `OnHandChanged(Action<IList<int>>)` | 摆牌阶段手牌 id 列表变化；每个订阅者拿到独立拷贝 |
| `OnNetIn<T>(Action<T>)` / `OnNetOut<T>(Action<T>)` | 服务器发来 / 客户端发出的协议消息，`T` 为 `Proto.*` 类型（如 `Proto.GameStatus`）；只有类型匹配的消息回调（`T` 为 `object` 收全部，仅调试用） |

话题常量在 `Yx.ModSdk.Hosting.Topics`（`Round`、`BattleStarted`、`BattleEnded`、`Hand`、`NetIn`、`NetOut`），`TestHost.Publish` 用得到。

```csharp
ctx.Events.OnRoundStarted(OnRound);
ctx.Events.OnNetIn<Proto.GameStatus>(OnStatus);
```

## `ctx.MainThread`

- `Post(Action)`：下一帧主线程执行，**可在任意线程调用**。
- `Delay(float seconds, Action)`：约 seconds 秒后主线程执行，可在任意线程调用。
- `ISubscription EveryFrame(Action)`：每帧执行直到 `Cancel()` 或停用。**只能在主线程调用**（和上面两个不一样）。

## `ctx.Services`

跨 mod 共享对象：`Register<T>(T impl)`、`T Get<T>()`（没有返回 null）、`bool TryGet<T>(out T)`，三个都要求 `T : class`。键是 `typeof(T).FullName`，按注册 mod 归属，停用时注销。提供方与使用方需要共享同一个类型定义（放在提供方 DLL 里并让使用方引用）。

## `ctx.Hooks`

`Prefix(typeFullName, method, paramCount, Func<HookContext, bool>)`、`Postfix(typeFullName, method, paramCount, Action<HookContext>)`；饱和算术改写 `Saturate(type)` / `Saturate(type, method, paramCount)` / `BeginSaturate(string[])` + `StepSaturate(job, instructionBudget)`；常量覆盖 `OverrideConstant(type, method, paramCount, original, fieldHint)`。Prefix / Postfix 已实机全过（实机全过）；饱和算术与常量覆盖 2026-09-19 在练习场里实机跑通了改写这一步（日志有改写处数、无报错），数值效果还在确认。见 [hooks.md](hooks.md)。

## `ctx.Guard` / `ctx.Guarded`——给不经过 SDK 的回调兜底

热键、事件、主线程任务、配置回调、钩子处理器里抛的异常，宿主都会接住、记一条 error 并计入错误预算。但 **Unity 按钮的 `onClick`、输入框的 `onEndEdit`、UniRx 订阅**这类回调是 Unity / 游戏直接调过来的：异常会漏进游戏（轻则这次点击没反应，重则打断游戏自己的流程），日志里也看不出是哪个 mod。

- `void Guard(string what, Action action)`：立刻执行，异常接住并记到本 mod 头上。
- `Action Guarded(string what, Action action)` / `Action<T> Guarded<T>(string what, Action<T> action)`：包成安全的委托再交出去，例如 `button.onClick.AddListener(new UnityAction(ctx.Guarded("点击发牌", OnDeal)))`。
- `what` 会出现在错误日志里。连续出错同样会触发错误预算（60 秒内第 5 次停用 mod）。`UiKit` 建的控件已经自动包过。`TestHost` 测试通过；游戏内待实机确认。

## `ctx.Data`

mod 自有持久化，走管理器通道：`T Get<T>(key, defaultValue)`、`Set(key, object)`、`Remove(key)`、`Has(key)`、`Keys`。值限 JSON 可表示类型（`bool`/`int`/`long`/`float`/`double`/`string`/`List<object>`/`Dictionary<string, object>`，递归校验，容器深拷贝，`Get` 返回的容器是拷贝），单 mod 序列化后 ≤ 256 KB。`Set(key, null)` 等价于 `Remove`。每次改动发 `dataChanged` 事件由管理器落盘到 `data/<id>.json`；启动 / 热重载随运行计划下发初值。JSON 下发的数值是 `double`，`Get<int>` 会转换；类型无法转换时返回默认值。`TestHost` 测试通过；游戏内读写与落盘已实机在用。

```csharp
int runs = ctx.Data.Get<int>("runs", 0);
ctx.Data.Set("runs", runs + 1);
```

## `ctx.Lang` / `ctx.T`——跟随游戏语言（1.0.2 新增）

- `string Lang`：游戏当前界面语言，`"zh"` 或 `"en"`（游戏设为英语时是 `"en"`，其它语言都是 `"zh"`）。
- `string T(string zh, string en)`：英文时返回 `en`，否则返回 `zh`。界面文案、Toast、按钮文字都可以这么写。

```csharp
Ui.Toast(ctx.T("已加载", "Loaded"));
```

语言在游戏启动时确定，游戏里改语言后需重启游戏才会变化。测试里用 `SdkRuntime.Language = "en"` 切换（见 [testing.md](testing.md)）。

## `ctx.Rpc`——按名字调到你的 mod（1.0.2 新增）

`void Register(string name, Func<List<object>, object> handler)`：把一个函数注册成宿主 RPC，管理器的开发者工具可以按名字调到这里，用来做调试命令、外部自动化等。

- 入参是 RPC 的参数数组，元素是 JSON 基础类型（`string` / `double` / `bool` / `List<object>` / `Dictionary<string, object>`）；返回值会被 JSON 序列化后返回给调用方。
- 处理器里抛的异常会被宿主接住，调用方收到 `{"ok":false,"error":…}`。
- 名字全局唯一，建议写成 `<mod 简称>.<动作>`；不能以 `yx.` 开头，也不要和内置 RPC（`placement.` / `state.` / `scene.` / `battle.` 等前缀）重名——内置的先处理，注册了也调不到。重名时抛 `InvalidOperationException`。
- 停用 / 热重载时自动注销；在主线程执行。

```csharp
ctx.Rpc.Register("mymod.status", OnStatus);

object OnStatus(List<object> args)
{
    var d = new Dictionary<string, object>();
    d["ready"] = true;
    return d;
}
```

## `ctx.Native`——调用 mod 自带的原生库（1.0.2 新增）

热更域里不能 P/Invoke、不能开线程。需要多线程计算或调现成的 C/C++ 库时，把它编译成原生 dll 放进 mod 的 `native/`，在 manifest 的 `natives` 里声明，然后：

- `bool IsAvailable(string lib)`：manifest 声明了且当前管理器支持。
- `void Call(string lib, string export, string inputJson, Action<string> onResult)`：排队调用导出函数，约 0.3~0.6 秒后在主线程回调，参数永远是 JSON 文本；宿主侧出错时是 `{"ok":false,"error":…}`。

```csharp
if (ctx.Native.IsAvailable("solver"))
    ctx.Native.Call("solver", "solve_start", "{\"budget\":300000}", OnStarted);
```

声明了 `natives` 的 mod 在管理器里会标成「原生代码」，安装时提示、启用前需玩家确认。原生库的 ABI、写法和测试见 [native-mods.md](native-mods.md)。

## `ctx.Versions`

`Sdk`（`SdkRuntime.SdkVersion`，接口级版本号，1.0.2 运行时仍报 `"1.0.0"`——判断新接口是否可用请直接按功能检测，例如 `ctx.Native.IsAvailable(...)`）、`Game`（`Application.version`，测试宿主可指定，未知为空串）。

## `Yx.ModSdk.Unity.Ui`（主线程）

- `Toast(string)`：屏幕上方描边提示，2.5 s 后自动消失，新 Toast 替换旧的。实机 PASS。
- `OutlinedLabel CreateLabel(name, anchor, pivot, position, size, fontSize, color, alignment)`：描边文本；`OutlinedLabel` 有 `SetText`/`SetVisible`/`SetPosition`/`Destroy`/`IsAlive`。找不到根 `Canvas` 返回 null。自己创建的界面对象在 `OnDisable` 里 `Destroy()`。
- `FindRootCanvas()`、`FindFont()`（优先含中文字形的 TMP 字体）。
- `ApplyFont(TextMeshProUGUI label)`（1.0.2 新增）：给自己建的 TMP 标签套上游戏字体；字体还没加载好时先用临时字体，稍后自动补上，避免早期创建的界面出现方块字。

## `Yx.ModSdk.Unity.UiKit`（主线程；待实机确认）

最小的自绘界面工具，来源是练习场 mod 里实机用稳的那套（作为 SDK 类本身还没单独实机跑过）：`new UiKit(ctx)`，然后

- `GameObject Panel(name, anchor, pivot, position, size, background, bool blockClicks)`：在游戏根 Canvas 上建一块底板；没有 Canvas（场景没加载完）返回 null。`blockClicks=false` 是纯显示的悬浮窗；不带最后一个参数的重载 = 挡点击。`Destroy(panel)` 销毁其中一块。
- 挂在面板下面的（`position` 相对父物体**左上角**，y 向下为**负**）：`Row(...)`、`TextMeshProUGUI Label(parent, name, text, position, size, fontSize)`、`UiButton TextButton(parent, name, text, position, size, Action onClick)`、`UiInput NumberInput(parent, name, position, size, maxDigits, Action<string> onEndEdit)`、`UiInput TextInput(..., maxLength, ...)`。
- `UiButton`：`SetText` / `SetInteractable` / `IsAlive` / `GameObject`。`UiInput`：`Text` / `SetText` / `Show(text)`（用户正在输入时不覆盖）/ `IsFocused`。
- 回调自动走 `ctx.Guarded`。`DestroyAll()` 销毁建过的全部面板——**在 `OnDisable` 里调**，热重载时宿主不会替你清界面。
- 示例：`examples/roundnote/src/Game/NotePanel.cs`（最小）。

## `Yx.ModSdk.Unity.NativeUi`（主线程；1.0.2 新增）

不自己画按钮，而是**克隆游戏里现成的原生按钮**，自带游戏的贴图、字体、按压动画和音效。只用 UGUI 类型，不碰游戏热更类型。

- `Button FindButton(Transform root, string name)`：在 `root` 子树里找一个按钮当模板；给了 `name` 优先精确匹配名字，否则返回第一个按钮；找不到返回 null。
- `UiButton CloneButton(ModContext ctx, Button template, Transform parent, string text, string what, Action onClick)`：克隆到 `parent` 下，改成 `text`，点击走 `onClick`（自动经 `ctx.Guarded` 兜底，`what` 出现在错误日志里）。会剥掉原按钮的运行时监听；模板为空或克隆失败返回 null。克隆出来的对象由你负责在 `OnDisable` 里销毁。

## `Yx.ModSdk.Game.CardUi`（主线程；需要 `refs/`；1.0.2 新增）

用游戏自己的图鉴卡控件按卡牌 id 造一张原生外观的卡片，适合做牌库查阅、目标牌列表这类自绘界面。图鉴模式纯展示，不需要对局状态，任何界面都能用；返回的都是 `RectTransform` / `string` / `bool`，不暴露游戏类型。

| 方法 | 说明 |
|---|---|
| `EnsureCardPool()` | 预热图鉴卡预制件池（异步）。建卡前调一次，重复调用无害 |
| `bool CardExists(int cardId)` | 卡牌 id 是否存在 |
| `string CardName(int cardId)` | 卡名（配置表原名）；id 无效返回空串 |
| `RectTransform CreateCard(int cardId, RectTransform parent)` | 在 `parent` 下造一张卡；预制件池没就绪或 id 无效时返回 null，下一帧重试即可 |
| `SetBadge(RectTransform cardRt, string key, string text)` | 在卡片右上角叠一个描边角标；同一个 `key` 复用同一个角标，只改文字不重建（不闪） |
| `ClearBadge(RectTransform cardRt, string key)` | 移除某个 `key` 的角标 |

`SetBadge` / `ClearBadge` 是纯 UGUI，也可以用在手牌的 `RectTransform` 上。

## `Yx.ModSdk.Unity.SceneDetector`

`GameScene Detect()`、`int Round()`（不在对局 -1）、`int Mode()`（`(int)GameMode`，不在对局 -1）、`bool IsObserver()`（观战 / 裁判 / 回放）。已实机验证。

## GameAPI（`Yx.ModSdk.Game`，主线程）

除 `PlacementApi.HandIds()`（裸 `List<int>`，失败返回 null）外全部返回 `Result<T>`：`Ok`、`Value`（`!Ok` 时是 `default(T)`）、`Error`（失败原因，中文，给日志看的，不是稳定的错误码）。GameAPI 随游戏更新可能失效，使用前自己在游戏里验一遍。

| 方法 | 做什么 | 入口（面板 / 只读） | 验证 |
|---|---|---|---|
| `StateApi.Round()` | 当前回合 | 只读 | PASS |
| `StateApi.Self()` | `SelfState`：命元 `Life`、生命上限 `MaxHp`、体魄、境界、修为、上一回合数值 | 只读 | PASS |
| `SceneApi.Current()` | 0=修炼阶段 1=斗法阶段 | 只读 | PASS |
| `GameStatusApi.Req()` | 发 `GameStatusReq` 刷新对局状态；只在修炼阶段、非观战时 | 发包（查询） | PASS |
| `BattleApi.IsBattling()` | 是否有执行器在播战斗 | 只读 | 间接验证 |
| `BattleApi.EnableSkipButton()` / `EnableSkipButton(bool keepNormalSpeed)` | 显示跳过按钮（与游戏第 16 回合的触发相同）。游戏会同时把面板速度调到 4 倍；传 `true` 则调出后把面板的 `curSpeed` 放回 1 倍 | `BattleReplayPanel.Show` | PASS（"无动画时报错"负例未测） |
| `BattleApi.Skip()` | 显示并点跳过按钮 | `SkipAnimationButton` | PASS |
| `BattleApi.CloseSkipResult()` | 提前关掉跳过结算面板 | `SkipBattleResultPanel.Hide` | PASS |
| `PlacementApi.Board()` | **手牌**列表（`HandCard.Slot/Id`，slot 为手牌序号，不是场上格子） | 只读 | PASS |
| `PlacementApi.HandIds()` | `Board` 的 id 列表，失败返回 null | 只读 | PASS |
| `PlacementApi.Move(handIdx, gridIdx)` | 手牌摆到格子 | `CardPanel.MoveToGrid` | PASS |
| `PlacementApi.Unplace(gridIdx)` | 格子的牌收回手牌 | `CardPanel.MoveToHand` | PASS |
| `PlacementApi.Refine(handIdx)` | 炼化 | `RefineArea.RefineCard` | PASS |
| `PlacementApi.Swap(handIdx)` | 换牌；次数为 0 时返回"换牌被拒绝" | `ReplaceArea.ReplaceCard` | PASS |
| `PlacementApi.ReadyState()` | 准备按钮与预备标记：`Result<Dictionary<string, object>>`，四个 bool 键 `layerReady` / `layerInteractable` / `scrollReady` / `isPreReady` | 只读 | PASS |
| `PlacementApi.Ready()` | 点准备 | `ReadyLayer.PressReadyButton` | PASS（练习局语义；`already-ready` 未测到） |
| `PlacementApi.Breakthrough()` | 突破 | `LevelUpBtn` | PASS |
| `PlacementApi.TalentSelect(index)` | 突破后选仙命；`index < 0` 随机；93–96 需调用两次 | `TalentSelectionPanel` | PASS（随机与两步流程未测到） |
| `PlacementApi.SelectCareer(career, random, secondary)` | 选（副）职业 | 职业卡片 + `ConfirmBtn` | 部分（面板未打开与主 / 副校验正确；7 职业匹配、random 未测） |
| `PlacementApi.FateSelect(index)` | 天衍仙命 | `FateStrategyItem.toggle` + `ConfirmButton` | 未覆盖 |
| `PlacementApi.DaoyunSelect(daoYunId)` | 道韵 | 开关 + `ConfirmBtn` | 未覆盖 |
| `PlacementApi.FateBranchSelect(index)` | 命运分支 | 开关 + `ConfirmButton` | 未覆盖 |
| `PlacementApi.UiSelect(index)` | 最上层"选项 + 确定"面板选第 index 项 | `ToggleGroup` + 确定 | PASS |
| `PlacementApi.ClickButton(text)` | 点文字匹配、可交互的按钮 | `Button.onClick` | PASS |
| `NetworkApi.Analyze(pingAmount)` | 测各线路延迟（异步，结果进 `Routes`） | 只读 | PASS |
| `NetworkApi.Routes()` | 上次测速结果 `"current=i;idx:latency:loss;..."` | 只读 | PASS |
| `NetworkApi.Optimize()` | 点"优化网络"，游戏弹确认框（会离开对局） | `NetworkOptimizeButton` | PASS |

摆牌类操作共用的前置门控（`GameUi.PlacementBlocked`）：在修炼阶段、非观战、自己在对局中、摆牌区可交互、不在发牌 / 插入模式 / 拖拽中；不满足时 `Error` 说明原因。连续调用 `Move` 由游戏的动画门控拒绝（"该手牌正在播放动画"），不需要自己串行化。

```csharp
Result<int> round = StateApi.Round();
if (!round.Ok) { Context.Log.Warn(round.Error); return; }
Context.Log.Info("round " + round.Value.ToString(CultureInfo.InvariantCulture));
```

## 完整旧版预测面板

`Yx.ModSdk.Unity.NativePanelTheme`、`NativePredictionWindow`、`NativePredictionRow`由`Yx.ModSdk.ClassicUi.dll`提供。包含旧个人面板的完整窗体与行结构；由MOD提供马牌Sprite、赔率和交易回调。参见[classic-prediction-ui.md](classic-prediction-ui.md)。
