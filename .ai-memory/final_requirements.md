# AutoTinyClone Final Requirements

Date: 2026-06-10

- Current status is `目标未达成`; previous completion claims are invalid.
- Use `D:\AutoTiny\AutoTiny.exe` as the live visual reference every acceptance run.
- Build an automated visual acceptance tool that captures client areas in the background and emits side-by-side, overlay, heatmap, metrics JSON, and Markdown reports.
- Match the real Auto Tiny compact white `1080x730` layout: left project/config area, middle flow/log area, narrow category rail, right module list, and bottom status bar.
- Do not stop after code-level tests; verify real controls with background UIA and preserve cursor and foreground window.
- Build and test the Notepad + Google search end-to-end acceptance workflow described by the user.
- Build a finished independent Chinese Auto Tiny-style automation workbench, not a skeleton.
- Integrate the official OLA function surface through legal user-provided DLL/COM configuration.
- Every OLA module/function must be searchable, configurable, serializable, and routed to a runtime provider: Mock, Unavailable, RealCom, or RealDll.
- Real OLA execution may only be claimed when a valid official runtime is configured and a real runtime test passes.
- Replicate Auto Tiny's visible automation capability surface and builder experience without copying private source, private assets, encrypted formats, license bypasses, or internal endpoints.
- Default desktop input must be background-only and must not move the mouse or steal foreground focus.
- High-risk OLA modules must stay visible but require expert mode, allowlist, approval, administrator state when needed, and audit evidence.
- Desktop, Service, MCP, tests, docs, and memory must all use the project name `AutoTinyClone`.
- Completion requires passing build/tests, UI automation, visual smoke checks, background-input evidence, code review, and verification notes.
- Completion additionally requires automated visual thresholds and explicit user visual approval.

## 2026-06-10 Iteration Note

- Functional builder, explicit Desktop UIA gate, Notepad+Google E2E, full solution tests, Debug/Release builds, and format verification currently pass.
- Desktop now reads legal OLA runtime configuration from `appsettings.json`, `appsettings.local.json`, and environment variables such as `Ola__DllPath`, `Ola__ComProgId`, and `Ola__EnableRealRuntime`.
- Visual acceptance is still failing; latest report is `docs/verification/visual/iteration-10-log-blank/report.md` with global SSIM `0.227140`.
- Keep status as `目标未达成`; do not request user visual confirmation yet.
