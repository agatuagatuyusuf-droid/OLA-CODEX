# AutoTinyClone 迭代验收状态 - 2026-06-10

## 状态

项目状态仍为：**目标未达成**。

本轮已经完成的改进：

- 主界面改为 Auto Tiny 式紧凑白色四栏工作台，默认 `1080x730`。
- 右侧默认模块列表改为常用视觉顺序：文字识别、查找图片、查找文字、多色找图、验证码、Yolo检测、图片截取、加载图片、获取坐标颜色、获取颜色数量。
- 默认流程改为单步 `空项目 / Hello AutoTiny`，更接近真实参考首屏。
- 参数编辑窗口改为 schema 驱动控件：文本、下拉、开关、多行/JSON、文件/目录/颜色/窗口选择器。
- 参数窗口加 `WS_EX_NOACTIVATE`，减少 UIA 验收时抢前台和系统鼠标吸附。
- Desktop 端现在读取 `appsettings.json`、`appsettings.local.json` 和环境变量中的 `Ola:DllPath`、`Ola:ComProgId`、`Ola:EnableRealRuntime`。未提供合法运行库时仍明确显示 Unavailable，不伪造真实执行。
- 显式 UIA 门禁可完成：新建项目、搜索 BindWindow、添加欧拉步骤、编辑参数、保存、重新导入、预览、校验、审批、运行，并在未配置欧拉运行时时返回明确状态。
- 真实 E2E 样例已通过：打开记事本输入 `123456`，Google 搜索 `123446`，读取第一段结果并写回记事本。

## 最新验证

- `dotnet test AutoTinyClone.sln --no-restore --verbosity minimal`：181 个测试通过。
- `AUTOTINYCLONE_RUN_UIA=1` 后单独运行完整 Desktop UIA 门禁：通过。
- `dotnet build AutoTinyClone.sln --no-restore -c Debug -warnaserror`：0 警告，0 错误。
- `dotnet build AutoTinyClone.sln --no-restore -c Release -warnaserror`：0 警告，0 错误。
- `dotnet format AutoTinyClone.sln --verify-no-changes --no-restore`：通过。
- Notepad + Google E2E 证据：`docs/verification/end-to-end/notepad-google-04/notepad-google-evidence.json`，`Passed=true`，`CursorUnchanged=true`，`ForegroundUnchanged=true`。

## 视觉门禁

最新视觉报告：`docs/verification/visual/iteration-10-log-blank/report.md`。

当前结果仍失败：

- 全局 SSIM：`0.227140`，要求 `>= 0.97`。
- 显著像素差异：`13.9372%`，要求 `<= 5%`。
- 主分隔线最大偏移：`6px`，要求 `<= 2px`。
- 主分隔线重合率：`25.00%`，要求 `>= 99%`。
- 所有主要区域 SSIM 均低于阈值。

主要未达成项：

- 顶部工具栏图标、文字、模式高亮和参考仍有明显差异。
- 左侧应用配置图标和局部间距仍不一致。
- 中间流程工具栏、步骤行图标和底部日志区域仍有结构差异。
- 竖向模式栏图标风格和位置仍不一致。
- 右侧模块库已改善，但图标、缩进和字体权重仍不一致。
- 还没有完成 1366x768、1920x1080、150% DPI 的全场景视觉通过。

## 结论

不能请求用户视觉确认，不能宣称完成。下一轮应继续围绕自动视觉报告中差异最大的顶部工具栏、竖向模式栏、右侧模块库和底部日志区域迭代。
