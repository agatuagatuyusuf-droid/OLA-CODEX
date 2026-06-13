using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Automation;

using AutoTinyClone.Automation;

namespace AutoTinyClone.EndToEndAcceptance;

internal static class Program
{
    private static int Main(string[] args)
    {
        string output = GetOutputDirectory(args);
        Directory.CreateDirectory(output);
        var probe = new Win32DesktopInteractionProbe();
        DesktopInteractionSnapshot before = probe.Capture();
        Process? notepad = null;
        var evidence = new AcceptanceEvidence { StartedAt = DateTimeOffset.Now, SearchQuery = "123446" };

        try
        {
            notepad = StartNoActivate("notepad.exe");
            nint notepadWindow = WaitForMainWindow(notepad, "Notepad");
            probe.RestoreForegroundWindow(before.ForegroundWindow);
            AutomationElement editor = WaitForEditableElement(notepadWindow);
            SetText(editor, "123456");
            evidence.NotepadInitialText = ReadText(editor);

            string browser = FindBrowser();
            StartBrowserNoActivate(browser, "https://www.google.com/search?q=123446");
            probe.RestoreForegroundWindow(before.ForegroundWindow);
            string firstResult = ReadFirstGoogleResultFromBrowser(Path.GetFileNameWithoutExtension(browser), "123446");
            evidence.FirstGoogleResult = firstResult;

            SetText(editor, $"123456{Environment.NewLine}{firstResult}");
            evidence.NotepadFinalText = ReadText(editor);
            evidence.Passed = evidence.NotepadInitialText.Contains("123456", StringComparison.Ordinal)
                && evidence.NotepadFinalText.Contains(firstResult, StringComparison.Ordinal);
            evidence.Message = evidence.Passed ? "真实记事本与 Google 搜索验收通过。" : "记事本回读内容与预期不一致。";
        }
        catch (Exception exception)
        {
            evidence.Passed = false;
            evidence.Message = exception.Message;
            evidence.Error = exception.ToString();
        }
        finally
        {
            probe.RestoreForegroundWindow(before.ForegroundWindow);
            DesktopInteractionSnapshot after = probe.Capture();
            evidence.CursorUnchanged = before.CursorX == after.CursorX && before.CursorY == after.CursorY;
            evidence.ForegroundUnchanged = before.ForegroundWindow == after.ForegroundWindow;
            evidence.FinishedAt = DateTimeOffset.Now;
            evidence.Passed = evidence.Passed && evidence.CursorUnchanged && evidence.ForegroundUnchanged;
            File.WriteAllText(
                Path.Combine(output, "notepad-google-evidence.json"),
                JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));

            if (notepad is { HasExited: false })
            {
                notepad.CloseMainWindow();
            }
        }

        Console.WriteLine(evidence.Message);
        return evidence.Passed ? 0 : 2;
    }

    private static string GetOutputDirectory(string[] args)
    {
        int index = Array.FindIndex(args, item => string.Equals(item, "--output", StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length
            ? Path.GetFullPath(args[index + 1])
            : Path.Combine(Environment.CurrentDirectory, "docs", "verification", "end-to-end");
    }

    private static Process StartNoActivate(string fileName)
    {
        return Process.Start(new ProcessStartInfo(fileName)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Normal
        }) ?? throw new InvalidOperationException($"无法启动 {fileName}。");
    }

    private static void StartBrowserNoActivate(string browser, string url)
    {
        var startInfo = new ProcessStartInfo(browser)
        {
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Minimized
        };
        startInfo.ArgumentList.Add("--new-window");
        startInfo.ArgumentList.Add(url);
        _ = Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动浏览器。");
    }

    private static string FindBrowser()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe")
        ];
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("未找到 Microsoft Edge 或 Google Chrome，无法执行 Google 打开验收。");
    }

    private static nint WaitForMainWindow(Process process, string fallbackProcessName)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            process.Refresh();
            if (!process.HasExited && process.MainWindowHandle != 0)
            {
                return process.MainWindowHandle;
            }

            foreach (Process candidate in Process.GetProcessesByName(fallbackProcessName))
            {
                using (candidate)
                {
                    candidate.Refresh();
                    if (candidate.MainWindowHandle != 0)
                    {
                        return candidate.MainWindowHandle;
                    }
                }
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException($"等待 {process.ProcessName} 主窗口超时。");
    }

    private static AutomationElement WaitForEditableElement(nint window)
    {
        AutomationElement root = AutomationElement.FromHandle(window);
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        var condition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        while (DateTime.UtcNow < deadline)
        {
            AutomationElement? editor = root.FindFirst(TreeScope.Descendants, condition);
            if (editor is not null && editor.TryGetCurrentPattern(ValuePattern.Pattern, out _))
            {
                return editor;
            }

            Thread.Sleep(150);
        }

        throw new InvalidOperationException("记事本编辑区不支持后台 UIA ValuePattern，未执行前台键盘输入。");
    }

    private static void SetText(AutomationElement editor, string text)
    {
        if (!editor.TryGetCurrentPattern(ValuePattern.Pattern, out object? pattern))
        {
            throw new InvalidOperationException("记事本编辑区不支持 ValuePattern。");
        }

        ((ValuePattern)pattern).SetValue(text);
    }

    private static string ReadText(AutomationElement editor)
    {
        return editor.TryGetCurrentPattern(ValuePattern.Pattern, out object? pattern)
            ? ((ValuePattern)pattern).Current.Value
            : string.Empty;
    }

    private static string ReadFirstGoogleResultFromBrowser(string processName, string query)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline)
        {
            foreach (Process process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    process.Refresh();
                    if (process.MainWindowHandle == 0 || !process.MainWindowTitle.Contains(query, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    AutomationElement root = AutomationElement.FromHandle(process.MainWindowHandle);
                    AutomationElement? document = root.FindFirst(
                        TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
                    if (document is null || !document.TryGetCurrentPattern(TextPattern.Pattern, out object? pattern))
                    {
                        continue;
                    }

                    string text = ((TextPattern)pattern).DocumentRange.GetText(20_000);
                    string? result = text
                        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .FirstOrDefault(line => line.Length >= 60 && line.Contains(query, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(result))
                    {
                        return Regex.Replace(result, @"\s+", " ").Trim();
                    }
                }
            }

            Thread.Sleep(250);
        }

        throw new InvalidOperationException("Google 已打开，但浏览器 UIA 文档未返回可解析的第一段真实结果；未伪造内容。");
    }
}

internal sealed class AcceptanceEvidence
{
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public string SearchQuery { get; set; } = string.Empty;
    public string NotepadInitialText { get; set; } = string.Empty;
    public string FirstGoogleResult { get; set; } = string.Empty;
    public string NotepadFinalText { get; set; } = string.Empty;
    public bool CursorUnchanged { get; set; }
    public bool ForegroundUnchanged { get; set; }
    public bool Passed { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Error { get; set; }
}