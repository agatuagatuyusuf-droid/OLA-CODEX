# AutoTinyClone

AutoTinyClone 是一个独立实现的 Windows 自动化工作台。它参考的是公开可观察的平台架构和交互形态，不复制私有源码、私有存储格式、加密项目文件、授权逻辑或内部接口。

## 当前能力

- `.autoflow.json` schema v1：项目、流程、步骤、参数、序列化、校验和安全相对路径。
- WPF 桌面工作台：中文界面，支持项目树、组件库、添加步骤、参数编辑、上移/下移、删除步骤、保存、预览、计划校验、审批、运行、证据、错误和审计视图。
- 桌面“欧拉/识图”页签与顶部状态条：展示 OLA 运行时、官方函数数量、Auto Tiny 能力数量、后台输入硬规则和视觉/窗口能力面。
- Loopback HTTP Service：预览、校验、审批挑战、运行、事件、证据、审计、包保存/加载/列表；桌面预览/运行会把当前包步骤转换为真实 `invocations[]`，不会再降级成摘要日志动作。
- MCP stdio JSON-lines：复用同一个 in-process Service facade，可查询组件、生成草案、预览、校验、运行和读取证据。
- 组件注册表：纯安全组件、沙箱文件组件、原生 `ola-*` 官方函数组件、`autotiny-*` 兼容能力组件、风险元数据、别名和参数 schema。
- 文件持久化：`.autoflow.json` 包保存/加载/列表。
- 安全契约：目标令牌、窗口/桌面/移动目标边界、Denied Driver 测试，防止未批准的真实键鼠、窗口、ADB、浏览器、进程、脚本和 AI 执行。

## 桌面搭建闭环

桌面端现在可以直接搭建自动化：

- 在左侧“组件库”选择组件。
- 可搜索组件，也可按“全部 / 文件 / 控制 / 桌面视觉”等分类筛选。
- 点击组件卡片上的“添加”插入到流程末尾。
- 在流程步骤卡片上点击“插上方 / 插下方”，把当前选中的组件插到指定位置。
- 在右侧参数面板编辑当前步骤参数。
- 用“上移 / 下移 / 删除步骤”调整流程。
- 保存为 `.autoflow.json`，同时同步到 in-process Service 包仓库。
- 预览、校验、审批、运行时使用真实组件调用；例如 `log`、`delay`、`file-write` 会进入服务运行时，`ola-*` 会通过 OLA Runtime Provider 分流为 `Mock`、`Unavailable`、`RealCom` 或 `RealDll`，不会把未配置的真实 OLA 执行伪装成成功。

## 联网核对

2026-06-10 以 OLA 官方文档目录为准同步函数面：https://doc.olaplug.com/olaplug/

当前生成目录覆盖 885 个 OLA 函数，包含授权、窗口、鼠标、键盘、图像处理、图像识别、视频、OCR、数据库、图像数据库、内存、汇编、算法、配置、DMA、YOLO、文件、驱动内核、注册表、系统、注入、屏幕绘制、快捷键、JSON、网络访问、远程调用、消息传递、加密、日志、设置、XML、其他等模块。

## 运行边界

当前真实可执行范围：

- 纯进程内组件：`log`、控制流、变量、文本转换、JSON 查询等。
- 沙箱文件组件：`file-read`、`file-write`、`file-delete`。审批后仍只能访问每次运行的工作目录，不能写任意用户路径。
- 原生 OLA 组件：`ola-*` 通过 `Ola:DllPath`、`Ola:ComProgId`、`Ola:EnableRealRuntime` 分流。未配置官方运行库时返回 `Unavailable`；配置 COM 时通过官方 COM late-bound 调用；DLL 路径会做加载/导出健康检查，但不会在缺少官方签名的情况下乱调用 native 函数。
- Auto Tiny 兼容能力：`autotiny-*` 可搭建、保存、预览和审计；需要外部适配器/运行时时明确标记，不伪造真实副作用。

保留的旧占位能力：

- `euler-window-plugin`
- `screenshot`
- `ocr`
- `find-image`
- `color-detect`
- `click`
- `keyboard-input`
- `bind-window`
- `window-screenshot`
- `window-click`
- `mobile`
- `browser`
- `http-request`
- `run-process`
- `script`

这些旧组件仍会出现在目录中并保持 `Verification = ManifestOnly`。新的官方 OLA 能力以 `ola-*` 组件暴露，必须经过安全门、审批和运行时健康检查。

## Token

HTTP Service 的受保护端点需要显式 token：

- `X-AutoTinyClone-Token`
- `X-AutoTinyClone-Ui-Approval-Token`

配置方式：

```powershell
$env:AUTOTINYCLONE_SERVICE_TOKEN = "replace-with-local-secret"
$env:AUTOTINYCLONE_UI_APPROVAL_TOKEN = "replace-with-separate-approval-secret"
```

等价配置键：

- `AutoTinyClone:ServiceToken`
- `AutoTinyClone:UiApprovalToken`

如果没有配置 token，中间件会生成进程内随机 fallback。公共 `dev-token` 不会默认接受，除非测试或本地配置显式注入。

## 构建和测试

```powershell
dotnet restore
dotnet build AutoTinyClone.sln -c Release
dotnet test AutoTinyClone.sln -c Release --no-build
dotnet format AutoTinyClone.sln --verify-no-changes --no-restore
```

## MCP 烟测

```powershell
'{"id":"1","tool":"get_ola_catalog","arguments":{"query":"BindWindow"}}' | dotnet run --project src\AutoTinyClone.Mcp\AutoTinyClone.Mcp.csproj -c Release --no-build
'{"id":"2","tool":"get_ola_runtime","arguments":{}}' | dotnet run --project src\AutoTinyClone.Mcp\AutoTinyClone.Mcp.csproj -c Release --no-build
```

如果要在 PowerShell 管道中传中文 JSON，请先设置 UTF-8：

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new()
[Console]::InputEncoding = [System.Text.UTF8Encoding]::new()
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
'{"id":"3","tool":"search_components","arguments":{"query":"欧拉"}}' | dotnet run --project src\AutoTinyClone.Mcp\AutoTinyClone.Mcp.csproj -c Release --no-build
```

## 本地运行

启动 HTTP Service 前先配置 token：

```powershell
$env:AUTOTINYCLONE_SERVICE_TOKEN = "replace-with-local-secret"
$env:AUTOTINYCLONE_UI_APPROVAL_TOKEN = "replace-with-separate-approval-secret"
dotnet run --project src\AutoTinyClone.Service\AutoTinyClone.Service.csproj -c Release --launch-profile http
```

默认 launch profile 监听 `http://localhost:5142`。`GET /health` 是唯一不需要 token 的端点。
