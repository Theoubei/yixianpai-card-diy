# 更新记录

## 1.0.2（2026-12-18）

SDK DLL 与 MOD 管理器 1.0.1 及以后版本随附的游戏内运行时（`Yx.ModSdk.Core` / `Yx.ModSdk` 1.0.2）完全一致。接口只增不减，基于 1.0.0 写的 mod 无需改动。

### 新增接口

- `ctx.Lang`、`ctx.T(zh, en)`：读取游戏界面语言（`"zh"` / `"en"`），按语言选文案。
- `ctx.Rpc.Register(name, handler)`：把 mod 的函数注册成宿主 RPC，停用 / 热重载时自动注销。
- `ctx.Native.IsAvailable(lib)`、`ctx.Native.Call(lib, export, json, callback)`：调用 mod 自带的原生库；manifest 新增 `natives` 字段（以及 `libs`）。
- `Yx.ModSdk.Game.CardUi`：用游戏图鉴卡控件按卡牌 id 造原生卡片，`SetBadge` / `ClearBadge` 在卡片上叠描边角标。
- `Yx.ModSdk.Unity.NativeUi`：`FindButton` / `CloneButton`，克隆游戏原生按钮（自带贴图、字体、动画和音效）。
- `Yx.ModSdk.Unity.Ui.ApplyFont`：给自建 TMP 标签套游戏字体，字体未就绪时稍后自动补上。
- `TestHost`：`SetNative` / `DeclareNative` / `PumpNatives` / `NativeCalls`，单测里模拟原生库；`Tick` 先转发原生调用再跑任务队列。

### 工具

- `yx-patch pack`：打包 `native/**` 与 `data/**`；manifest 声明的原生库缺失时拒绝打包；`plugins/` 里的 DLL 比源码旧时拒绝打包。
- `yx-patch`：与管理器随附的版本同源重新编译。

### 文档

- 新增 [native-mods.md](docs/native-mods.md)（原生库 ABI、NativeAOT 写法、测试）。
- 新增 [publishing.md](docs/publishing.md)（打包、发 Release、提交到在线清单及审核要求）。
- [sdk-reference.md](docs/sdk-reference.md)、[manifest.md](docs/manifest.md)、[testing.md](docs/testing.md)、[ilruntime-rules.md](docs/ilruntime-rules.md) 补充对应内容（含 `TargetInvocationException` 包裹 AOT 异常的排查方法）。

### 兼容性

- 用到上述新接口的 mod 需要玩家使用 MOD 管理器 1.0.1 及以后版本。
- `ctx.Versions.Sdk` 仍报告接口级版本 `"1.0.0"`；判断新接口是否可用请按功能检测（例如 `ctx.Native.IsAvailable(...)`）。

## 1.0.0（2026-09-20）

首个公开版本：`YxMod` 生命周期、`ctx.Log` / `Config` / `Input` / `Events` / `MainThread` / `Services` / `Hooks` / `Data` / `Guard`、GameAPI、`Ui` / `UiKit`、`TestHost`、`yx-patch`（refs / check / pack）与示例模板。2026-10-24 追加可选附加组件 `Yx.ModSdk.ClassicUi`（旧版预测面板）。
