# AutoTinyClone 实施状态

日期：2026-06-08

> 历史快照：本文件记录 2026-06-08 的中间状态。2026-06-10 之后的终局实现已接入官方 OLA 函数目录、`ola-*` 原生组件、运行时 provider、Auto Tiny 兼容能力目录、schema 驱动参数面板和后台输入审计；不要把本文中的 `ManifestOnly` 欧拉结论当作当前状态。

## 当前状态

AutoTinyClone 已在 `D:\AutoTinyClone` 实现为独立 .NET 10 解决方案。

已完成：

- Core `.autoflow.json` schema v1、包模型、校验、序列化、安全相对路径和迁移管线类型。
- 文件型包保存、加载和列表。
- 组件注册表：风险元数据、别名、参数 schema、纯组件、沙箱文件组件、高风险 ManifestOnly 占位组件。
- Service facade：健康检查、组件、能力、预览、校验、审批挑战、运行、取消、事件、证据、审计、完成审计和包持久化。
- MCP stdio JSON-lines：查询/搜索/解释组件、生成草案、预览、校验、运行、读取事件、读取证据、读取完成审计。
- WPF 桌面工作台：中文主界面、项目树、流程编辑器、参数面板、控制台、变量、错误、证据、审批、审计。
- 桌面“视觉/欧拉”页签：展示欧拉窗口插件、后台窗口绑定、截图识别、OCR 识字、找图点击、颜色识别。
- Service 与 MCP 组件目录可以看到 `euler-window-plugin`、`ocr`、`find-image`、`color-detect` 等视觉能力，并明确返回 `ManifestOnly` 边界。
- Knowledge 可以匹配“欧拉”“识图”“颜色”等中文意图。
- No-UI 安全测试和 denied-driver 契约测试覆盖键鼠、窗口、移动端、危险 API 和模板残留。

## 联网核对

已联网核对 AutoTiny 官网：https://autotiny.cn/

公开资料可确认：

- 图片、文字、颜色识别。
- 窗口绑定。
- 后台键盘、鼠标操作。
- OCR 识别。
- 电脑、手机、浏览器、动作库等平台能力入口。

没有找到可验证的“欧拉插件”公开独立说明页。因此当前实现不宣称真实“欧拉插件驱动”已完成，而是把它作为“欧拉窗口视觉插件”能力面登记，并在 UI、Service、MCP 和文档中标注为 ManifestOnly。

## 运行边界

真实可执行：

- `log`、控制/数据类纯组件。
- 经审批的 `file-read`、`file-write`、`file-delete`，且文件路径限制在每次运行的工作目录中。

安全占位：

- 真实键盘/鼠标输入。
- 真实窗口消息或后台窗口控制。
- 真实截图、OCR、找图、颜色识别。
- 真实 ADB/mobile 命令。
- 真实浏览器自动化。
- 真实外部网络调用。
- 真实进程执行。
- 真实脚本执行。
- AI 执行。

这些能力在目录中可见，但在未接真实驱动前不会产生真实副作用。

## 本轮复检结果

已执行并通过：

```powershell
powershell -ExecutionPolicy Bypass -File C:\Users\Administrator\.codex\scripts\check-superpowers-global.ps1
dotnet test D:\AutoTinyClone\AutoTinyClone.sln --no-restore
dotnet build D:\AutoTinyClone\AutoTinyClone.sln -c Release --no-restore
dotnet test D:\AutoTinyClone\AutoTinyClone.sln -c Release --no-build
dotnet format D:\AutoTinyClone\AutoTinyClone.sln --verify-no-changes --no-restore
```

结果：

- Debug 全量测试：138 个通过，0 失败。
- Release 构建：0 警告，0 错误。
- Release 全量测试：138 个通过，0 失败。
- 格式化核验：无未格式化变更。

MCP 烟测：

```powershell
'{"id":"3","tool":"search_components","arguments":{"query":"euler"}}' | dotnet run --project D:\AutoTinyClone\src\AutoTinyClone.Mcp\AutoTinyClone.Mcp.csproj -c Release --no-build
'{"id":"2","tool":"explain_component","arguments":{"componentId":"euler-window-plugin"}}' | dotnet run --project D:\AutoTinyClone\src\AutoTinyClone.Mcp\AutoTinyClone.Mcp.csproj -c Release --no-build
```

结果：

- `search_components` 返回 `euler-window-plugin`，名称为“欧拉窗口插件”，verification 为 `ManifestOnly`。
- `explain_component` 明确说明 ManifestOnly：当前只登记计划、审批和证据边界，不会执行真实驱动。

## 剩余风险

- 当前没有接入真实桌面视觉/OCR/键鼠/窗口驱动；这是有意保留的安全边界。
- Desktop 当前运行路径会把包步骤转成审计代理流执行，不是直接运行任意 `steps[].action.className` 的真实动作。
- Service run/evidence/event 队列是进程内记录，不是持久运行历史。
