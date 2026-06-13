# AutoTinyClone Final Goal Implementation Plan

> **For Claude:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** Ship AutoTinyClone as a finished Chinese desktop automation workbench with native OLA function catalog/runtime integration, Auto Tiny-compatible capability coverage, and default background input that does not move the user mouse or steal focus.

**Architecture:** Keep the existing .NET 10 solution and extend it through typed catalogs, runtime adapters, and schema-driven desktop view models. OLA functions are exposed as normal components, routed through a safety gate, and executed through configured official COM/DLL runtimes or an explicit Mock/Unavailable runtime.

**Tech Stack:** .NET 10, WPF, xUnit, local HTTP service, MCP stdio, official OLA documentation/runtime configuration.

---

## Non-Negotiable Acceptance

- All UI text is Chinese and usable without mojibake.
- OLA official modules and functions are searchable, configurable, serializable, executable through runtime adapters, and visible from Desktop, Service, MCP, and tests.
- Auto Tiny-compatible capabilities cover flow control, variables, files/folders, Excel, compression, clipboard, window, mouse, keyboard, browser/WebUI/WinUI/Selenium, ADB/Android, OCR/YOLO/image/color, HTTP/download, scripts, logging, notifications, captcha, and test case execution.
- Default mouse/keyboard automation is background-only. Tests must assert cursor position and foreground window are unchanged.
- High-risk OLA modules remain present but gated: driver kernel, DMA, injection, memory write, registry write, remote/system operations.
- No cracking, no reverse engineering, no bundled unauthorized OLA runtime, no copied private Auto Tiny source/assets/license logic.

## Implementation Tasks

1. Add failing tests for OLA catalog coverage, runtime factory behavior, command building, safety gating, and background-input evidence.
2. Implement `OlaFunctionCatalog`, `OlaFunctionDescriptor`, `OlaParameterDescriptor`, and generated component definitions from the official OLA docs.
3. Implement `IOlaRuntime`, `OlaRuntimeOptions`, `OlaRuntimeFactory`, `MockOlaRuntime`, `UnavailableOlaRuntime`, `OlaComRuntime`, and `OlaDllRuntime` health/loading boundaries.
4. Implement `OlaCommandBuilder`, `OlaSafetyGate`, `OlaResourceTracker`, `OlaTargetSession`, and `OlaComponent`.
5. Add Auto Tiny-compatible capability catalog and expose it through component discovery.
6. Extend service contracts and facade endpoints for OLA catalog, function explanation, runtime health, and single-step invocation.
7. Rebuild WPF workbench copy/layout to Chinese Auto Tiny-style three-pane builder with OLA status, component/function search, canvas, schema parameters, logs, evidence, and approval.
8. Add UI automation and visual smoke tests that exercise actual controls without stealing the user's mouse.
9. Run Debug/Release build, all tests, format check, MCP smoke, desktop launch, and produce verification notes.
