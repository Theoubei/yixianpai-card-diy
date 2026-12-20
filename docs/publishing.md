# 发布到 MOD 管理器的在线清单

MOD 管理器的「浏览」页读的是公开仓库 [Airexplosion/yixianpai-mods](https://github.com/Airexplosion/yixianpai-mods) 里的 `mods.json`。收录进去之后，玩家可以在管理器里一键安装和更新你的 mod。

## 1. 打包

```bash
dotnet build my-mod/MyMod.csproj -c Release
tools/yx-patch check my-mod/plugins/MyMod.dll --manifest my-mod/manifest.json   # 必须 0 error
tools/yx-patch pack my-mod                                                       # → my-mod/dist/<id>-<version>.zip
```

`pack` 会再跑一遍校验；`plugins/` 里的 DLL 比源码旧、或 manifest 声明的 `natives` 文件不存在时会拒绝打包。

## 2. 在你自己的仓库发 Release

1. 把 mod 的**完整源码**（工程文件、`src/`、测试、manifest、原生库源码）推到你自己的公开 GitHub 仓库，并带上许可证。
2. 发一个 Release（tag 建议 `v<version>`），把上一步的 zip 作为资产上传。
3. 计算 zip 的 SHA-256：

```powershell
(Get-FileHash dist\com.example.mymod-1.0.0.zip -Algorithm SHA256).Hash.ToLower()
```

## 3. 给清单仓库提 PR

在 `mods.json` 的 `mods` 数组末尾加一条：

```json
{
  "id": "com.example.mymod",
  "name": "我的 Mod",
  "version": "1.0.0",
  "author": "你的名字",
  "description": "一句话说明",
  "sdkVersion": ">=1.0.0 <2.0.0",
  "repo": "https://github.com/你的用户名/你的mod仓库",
  "download": "https://github.com/你的用户名/你的mod仓库/releases/download/v1.0.0/com.example.mymod-1.0.0.zip",
  "sha256": "zip 的 sha256，小写十六进制"
}
```

PR 描述里写清楚：功能范围、是否联网 / 发包 / 改游戏逻辑、是否含原生代码、热键默认值。

### 审核会看什么

- **源码必须公开且与发布包一致**。只有 README 和二进制 Release 的仓库会被打回，补齐源码后再复审。
- 下载包的 SHA-256 与清单一致；`yx-patch check` 0 error。
- 不留调试残留（例如往临时目录持续写日志文件）。
- 默认热键尽量避开常见 mod 已占用的键；冲突时玩家可以在管理器里改键，但默认值最好不撞。
- `sdkVersion` 等字段写正常字符（`>=1.0.0 <2.0.0`），不要写成 `\u003e` 这类转义。
- 含原生库的 mod 需要能说清楚原生部分做了什么。

合入后，维护者会把清单和安装包同步到国内可访问的镜像，玩家在管理器里刷新即可看到。

## 4. 发新版本

改代码 → 提高 `manifest.json` 的 `version` → 重新编译、`pack` → 发新 Release → 提 PR 更新 `mods.json` 里这一条的 `version`、`download`、`sha256`（以及有变化的 `description`）。管理器按 `version` 判断是否有更新。
