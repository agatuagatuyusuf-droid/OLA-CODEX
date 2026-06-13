# AutoTinyClone 自动截图对比视觉验收终局计划

> **For Codex:** REQUIRED SUB-SKILL: Use superpowers:executing-plans and superpowers:test-driven-development task-by-task. Do not use subagents.

**Goal:** 让 AutoTinyClone 在真实 Auto Tiny 参考程序驱动的自动截图、结构和后台 UIA 验收中达到可量化的高度一致，同时完成真实可搭建、保存、重开和运行的自动化流程。

**Architecture:** 保留现有 .NET 10 服务、MCP、欧拉目录和流程模型。重做 WPF 主工作台，并新增独立视觉验收工具，通过 Win32 `SetWindowPos`、`PrintWindow`、UIA 和像素指标生成对照证据。真实欧拉执行只允许使用用户提供的合法 DLL/COM 与授权。

**Tech Stack:** .NET 10, WPF, xUnit, Win32, UI Automation, PNG/WPF Imaging.

## 当前状态

- 项目状态：目标未达成。
- 真实参考：`D:\AutoTiny\AutoTiny.exe`，默认窗口 `1080x730`。
- 当前 Clone 仍是深色卡片式旧界面，与参考结构明显不一致。
- 2026-06-10 基线全量测试存在 1 个失败：后台 UIA 测试检测到前台窗口发生变化。
- `docs/verification/2026-06-10-final-verification.md` 的旧完成声明已失效。

## 强制验收

- 每轮重新启动真实 Auto Tiny 与 Clone，后台设为相同尺寸和状态。
- 客户区截图输出 `reference.png`、`clone.png`、`side-by-side.png`、`overlay-50.png`、`diff-heatmap.png`、`metrics.json`、`report.md`。
- 只遮罩产品名、用户名、服务 IP、版本和时间；不得遮罩工具栏、分栏、列表、按钮、文字位置和交互区域。
- 默认 `1080x730` 主边界误差不超过 2px；其他尺寸和 150% DPI 不超过 3 个逻辑像素。
- 主分隔线位置重合率至少 99%；全局与主区域 SSIM 至少 0.97；参数窗口和工具栏至少 0.95；显著像素差异不超过 5%。
- UIA 全流程不得移动鼠标、不得改变前台窗口。
- 所有可见按钮必须绑定真实命令，或明确报告缺少的合法依赖。
- 未配置合法欧拉运行时时必须返回 `Unavailable`，不得伪造成功。
- 只有视觉门禁、功能矩阵、Debug/Release、全量测试、真实 UIA 流程和用户视觉确认全部满足后，才能改变“目标未达成”状态。

## 执行顺序

1. 先写失败测试：主窗口尺寸/分栏/工具栏/按钮命令/扁平步骤契约。
2. 建立独立视觉验收工具与图像指标测试。
3. 按真实 UIA 边界和参考截图重做 WPF 主界面。
4. 实现撤销、复制、粘贴、移动、编辑参数、双击/回车添加等真实交互。
5. 实现固定视觉场景与后台截图采集。
6. 实现并测试记事本输入 `123456`、Google 搜索 `123446`、把第一段结果写回记事本的验收流程；若浏览器或网络阻止自动化，必须产出明确失败证据。
7. 运行视觉差异迭代、后台 UIA、功能矩阵、Debug/Release 和全量测试。
8. 全局重读需求并复查遗漏；最终状态保持“等待用户视觉验收”直到用户确认。
