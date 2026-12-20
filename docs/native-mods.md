# 原生库 mod（`natives` / `ctx.Native`）

> SDK 1.0.2 起提供；玩家需要 MOD 管理器 1.0.1 及以后的版本。

热更域（ILRuntime）里的 mod 不能 P/Invoke、不能开线程。要跑重计算（多线程求解、调现成的 C/C++ 库），把它做成**原生 dll 随 mod 分发**，
由管理器注入游戏进程的 agent 代为调用。

> **原生库 = 完整系统权限**：它和普通程序一样能读写文件、联网。管理器会把声明了 `natives` 的 mod 标成「原生代码」，
> 安装时提示，启用前要用户确认（同一版本只问一次）。只发布你自己编译、能说清楚做了什么的库，并公开源码。

## 通道

```
mod（热更域，主线程）                       agent（游戏进程内）
  ctx.Native.Call("echo","echo",json,cb)
      │ 进 SDK 请求队列
      ▼
  管理器每 ~300 ms 转发一次 ───────────────▶ 取走请求
                                              首次调用时加载 <modDir>/native/xx.dll
                                              yxmod_init（一次）→ 导出(utf8 json) → yxmod_free
                                              交回结果
      ◀──────────────────────────────────────┘
  回调排进本 mod 的主线程任务队列，下一帧执行 cb(json)
```

- 延迟：请求到回调约 0.3~0.6 秒 + 导出本身的耗时。
- 导出在**游戏主线程**上执行；卡住导出 = 卡住游戏。
- 回调在主线程、本 mod 名下执行，异常计入本 mod 的错误预算；mod 停用 / 热重载时还没回来的请求直接丢弃，回调不再执行。
- 未完成（排队 + 在途）的请求上限 256 个，超过时 `Call` 抛 `InvalidOperationException`。

## 1. manifest

```json
{
  "entry": "plugins/MyMod.dll",
  "entryType": "MyMod.Main",
  "sdkVersion": ">=1.0.0 <2.0.0",
  "natives": [{ "name": "solver", "path": "native/YxSolver.dll" }]
}
```

规则见 [manifest.md](manifest.md)：`path` 限 `native/` 下 `.dll`，`name` 本 mod 内唯一，只有代码 mod 能声明。
包布局：dll 放 mod 目录的 `native/`，库要读的数据放 `data/`，`yx-patch pack` 会把 `native/**`、`data/**` 一起打进 zip。

## 2. mod 侧 API（`ctx.Native`）

```csharp
if (ctx.Native.IsAvailable("solver"))
    ctx.Native.Call("solver", "solve_start", "{\"budget\":300000}", OnStarted);

void OnStarted(string json) { Context.Log.Info("solver: " + json); }
```

| 成员 | 说明 |
|---|---|
| `bool IsAvailable(string lib)` | manifest 声明了且宿主支持（旧版管理器启动时为 false） |
| `void Call(string lib, string export, string inputJson, Action<string> onResult)` | 排队调用。`export` 字母 / 下划线开头、只含字母数字下划线；`yxmod_init` / `yxmod_free` 保留。`inputJson` 原样传给导出（null 按 `{}`） |

回调参数永远是 JSON 文本：库返回什么就是什么；宿主侧出错时是 `{"ok":false,"error":"…"}`，包括：库没登记、dll 加载失败、
没有这个导出、`yxmod_init` 返回 `ok:false`、返回空指针 / 非 UTF-8 / 非法 JSON / 超过 8 MB。加载失败是粘性的：同一次游戏会话里之后的调用都返回同一个错误。

ILRuntime 约束照旧：回调用实例方法（`OnStarted`）或 lambda 都行（SDK 用持有类包着，不进 CLR 泛型集合）；拼 JSON 时数字先 `ToString(CultureInfo.InvariantCulture)`。

## 3. 原生库 ABI

所有导出都是 C 调用约定（x64 上只有一种），参数与返回值都是 UTF-8、NUL 结尾的字节指针：

| 导出 | 签名 | 说明 |
|---|---|---|
| 你的函数 | `byte* name(byte* utf8JsonIn)` | 返回**库内分配**的 UTF-8 JSON（NUL 结尾）。agent 读完立刻调 `yxmod_free` 释放 |
| `yxmod_free` | `void yxmod_free(byte* p)` | **必需**。释放本库返回的指针（没有它库加载即失败） |
| `yxmod_init` | `byte* yxmod_init(byte* utf8JsonIn)` | 可选。第一次调用任何导出之前由 agent 自动调一次，入参 `{"modDir":"<mod 安装目录，绝对路径>","modId":"…","gameVersion":"…"}`；返回 `{"ok":false,"error":…}` 视为加载失败 |

硬性要求：

1. **快速返回**：导出在游戏主线程上执行。耗时工作拆成 `xxx_start`（开线程、立刻返回作业 id）/ `xxx_poll`（返回进度或结果）/ `xxx_cancel` 三个导出，在库自己的线程池里做；mod 用 `ctx.MainThread.Delay` 定时 poll。
2. **异常不穿出导出**：一律接住并返回 `{"ok":false,"error":"…"}`。穿出来的异常会直接让游戏崩溃。
3. 返回值必须是合法 JSON（建议顶层是带 `ok` 的对象）。
4. 不要碰游戏 / Unity / ILRuntime：库和游戏是互不相干的两个运行时，只通过 JSON 交换数据。库里的线程绝不回调进游戏。
5. 库的状态（缓存、作业表）要自己做线程安全：导出在主线程被调，你的后台线程同时在跑。
6. dll 装进进程后不会卸载；热重载 mod 只重载热更 DLL，原生库保持原状态。manifest 新增的库要重启游戏才能用。
7. 需要独立窗口、长期后台进程时，可以由原生库再启动一个你自己的子进程（例如悬浮窗），但要在 mod 停用时让它退出，不要留下孤儿进程。

## 4. 用 .NET NativeAOT 写（推荐）

```xml
<TargetFramework>net8.0</TargetFramework>
<PublishAot>true</PublishAot>
<NativeLib>Shared</NativeLib>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks>
<InvariantGlobalization>true</InvariantGlobalization>
```

```csharp
[UnmanagedCallersOnly(EntryPoint = "echo", CallConvs = new[] { typeof(CallConvCdecl) })]
public static byte* Echo(byte* input) { try { … } catch (Exception e) { return Error(e); } }
```

- 返回的内存用 `NativeMemory.Alloc` 分配，`yxmod_free` 里 `NativeMemory.Free`。
- JSON 用 `System.Text.Json` 的 `JsonDocument` / `Utf8JsonWriter`（AOT 安全）；不要用基于反射的 `JsonSerializer`（除非配源生成器）。
- 发布需要 VS2022「使用 C++ 的桌面开发」工作负载（链接器）：

```powershell
# 若报「'vswhere.exe' 不是内部或外部命令」，先把 VS Installer 目录加进 PATH：
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH"
dotnet publish native-src/MyNative -c Release -r win-x64 -o my-mod/native
```

用 C / C++ / Rust 写也一样，照上面的 ABI 导出即可（x64、`extern "C"`、不抛 C++ 异常出边界）。

完整的开源参考：[换牌概率推演](https://github.com/Airexplosion/yixianpai-drawpredict)（C 写的 `yxmod_init` / `overlay_open` 导出 + NativeAOT 宿主进程 + WebView2 悬浮窗）。

## 5. 测试

**离线调导出**（不启动游戏）：Python `ctypes.CDLL(path)`，`restype = c_void_p`，调完 `yxmod_free`；或写个小的 C# 控制台用 `NativeLibrary.Load`。

**mod 单测**（`TestHost`，见 [testing.md](testing.md)）：

```csharp
host.SetNative("echo", "echo", input => "{\"ok\":true,\"echo\":" + input + "}");  // 假导出；所有 mod 的 IsAvailable("echo") 为 true
host.PressHotkey("Ctrl+Alt+E");
host.Tick();                                // 先把排队的调用交给假导出，再跑任务队列 → 回调执行
Assert.Equal("echo", host.NativeCalls[0].Export);
```

`host.DeclareNative(lib)` 只声明不给导出（测「找不到导出」的降级）；`host.PumpNatives()` 手动模拟一次转发。
