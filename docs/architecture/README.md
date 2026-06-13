# AutoTinyClone 架构说明

AutoTinyClone 使用一个统一的应用门面连接所有控制面：桌面工作台、本地 HTTP API、MCP stdio 工具注册表都不能直接调用运行驱动。

```text
Desktop / HTTP Service / MCP stdio
-> Application Facade
-> Preview
-> Validate
-> Approval
-> Service Runtime Queue
-> Component Runtime
-> Target Driver Boundary
-> Evidence / Audit
```

## 关键边界

- 桌面端只通过 `IDesktopFacadeClient` 进入 Service facade。
- HTTP Service 暴露预览、校验、审批、运行、事件、证据、审计和包持久化。
- MCP stdio 与 HTTP Service 复用同一套 facade 语义，不开放 raw 键鼠、raw ADB、raw 窗口消息等危险工具。
- 组件注册表是能力目录的唯一来源；Service `/components`、Knowledge、MCP 搜索都应从注册表派生，官方 OLA 函数以 `ola-*` 组件进入同一条路径。
- `TargetToken`、target guard 和后台输入审计是桌面输入的安全前提。窗口绑定、后台截图、后台点击、OCR、识图、颜色识别必须记录目标、运行时 provider、鼠标坐标变化和前台窗口变化。
- OLA 真实运行只通过用户合法配置的 DLL/COM 进入：`Mock` 用于测试，`Unavailable` 明确提示未配置，`RealCom` 做 late-bound COM 调用，`RealDll` 只做加载/导出健康检查，不在缺少官方签名时乱调 native 函数。

## 运行路径

1. 用户在桌面端或 MCP/HTTP 入口提交流程。
2. Preview 生成 `planId + planHash`，不执行副作用。
3. Validate 锁定计划哈希，防止预览后被替换。
4. Approval 对高风险计划记录审批挑战。
5. Run 只执行已校验且满足审批条件的计划。
6. Evidence/Audit 记录运行事件、证据项和完成审计。

## OLA 与视觉能力

官方 OLA 文档目录同步为 `OlaFunctionCatalog`，并生成 885 个 `ola-*` 组件。桌面、Service 和 MCP 都可以查询 OLA 模块、函数、参数、风险等级、后台输入支持和运行时健康状态。

核心链路：

- `ola-bind-window` / `ola-bind-window-ex`：窗口绑定与后台输入模式。
- `ola-ocr`：OCR 识字。
- `ola-find-pic`：找图/识图。
- OLA 鼠标/键盘函数：默认要求后台模式，禁止前台 `SendInput` 和 `SetCursorPos` 式抢鼠标路径。
- OLA 驱动内核、DMA、注入、内存、注册表、系统、远程调用等危险模块：必须经过专家模式、模块 allowlist、审批和审计。

旧的 `euler-window-plugin`、`screenshot`、`ocr`、`find-image`、`color-detect`、`bind-window` 等兼容组件继续保留为能力入口；真实 OLA 执行应优先使用 `ola-*` 原生组件。
