using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using AutoTinyClone.Automation;
using AutoTinyClone.Vision;

namespace AutoTinyClone.VisualAcceptance;

internal static class Program
{
    private static int Main(string[] args)
    {
        AcceptanceOptions options = AcceptanceOptions.Parse(args);
        Directory.CreateDirectory(options.OutputDirectory);

        using Process reference = WindowProcess.Start(options.ReferenceExecutable);
        using Process clone = WindowProcess.Start(options.CloneExecutable);
        try
        {
            nint foregroundBefore = NativeMethods.GetForegroundWindow();
            nint referenceWindow = WindowProcess.WaitForMainWindow(reference);
            nint cloneWindow = WindowProcess.WaitForMainWindow(clone);
            WindowProcess.SetClientSize(referenceWindow, 24, 24, options.Width, options.Height);
            WindowProcess.SetClientSize(cloneWindow, 48, 48, options.Width, options.Height);
            var interactionProbe = new Win32DesktopInteractionProbe();
            interactionProbe.RestoreForegroundWindow(foregroundBefore);
            Thread.Sleep(800);

            ImageFrame referenceFrame = WindowCapture.CaptureClientReady(referenceWindow);
            ImageFrame cloneFrame = WindowCapture.CaptureClientReady(cloneWindow);
            Console.WriteLine($"reference-client={referenceFrame.Width}x{referenceFrame.Height}; clone-client={cloneFrame.Width}x{cloneFrame.Height}");
            VisualComparisonResult result = VisualComparisonEngine.Compare(referenceFrame, cloneFrame);
            AutoTinyVisualMetrics autoTinyMetrics = AutoTinyVisualAnalyzer.Analyze(referenceFrame, cloneFrame);
            VisualGateDecision decision = AutoTinyVisualGate.Evaluate(result.Metrics, autoTinyMetrics);
            interactionProbe.RestoreForegroundWindow(foregroundBefore);
            Thread.Sleep(100);
            nint foregroundAfter = NativeMethods.GetForegroundWindow();

            ArtifactWriter.Write(options.OutputDirectory, referenceFrame, cloneFrame, result, autoTinyMetrics, decision, new InteractionEvidence(
                foregroundBefore.ToInt64(),
                foregroundAfter.ToInt64(),
                foregroundBefore == foregroundAfter));

            return decision.Passed && foregroundBefore == foregroundAfter ? 0 : 2;
        }
        finally
        {
            WindowProcess.Close(reference);
            WindowProcess.Close(clone);
        }
    }
}

internal sealed record AcceptanceOptions(string ReferenceExecutable, string CloneExecutable, string OutputDirectory, int Width, int Height)
{
    public static AcceptanceOptions Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length - 1; index += 2)
        {
            values[args[index]] = args[index + 1];
        }

        string reference = Get(values, "--reference");
        string clone = Get(values, "--clone");
        string output = values.GetValueOrDefault("--output")
            ?? Path.Combine(Environment.CurrentDirectory, "docs", "verification", "visual", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        int width = int.TryParse(values.GetValueOrDefault("--width"), out int parsedWidth) ? parsedWidth : 1080;
        int height = int.TryParse(values.GetValueOrDefault("--height"), out int parsedHeight) ? parsedHeight : 730;
        return new AcceptanceOptions(reference, clone, output, width, height);
    }

    private static string Get(IReadOnlyDictionary<string, string> values, string key)
    {
        if (!values.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"缺少参数 {key}。");
        }

        return Path.GetFullPath(value);
    }
}

internal static class WindowProcess
{
    public static Process Start(string executable)
    {
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("未找到验收程序。", executable);
        }

        return Process.Start(new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable) ?? Environment.CurrentDirectory,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Minimized
        }) ?? throw new InvalidOperationException($"无法启动 {executable}。");
    }

    public static nint WaitForMainWindow(Process process)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            process.Refresh();
            if (process.HasExited)
            {
                throw new InvalidOperationException($"进程 {process.ProcessName} 已退出，代码 {process.ExitCode}。");
            }

            if (process.MainWindowHandle != 0)
            {
                return process.MainWindowHandle;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException($"等待 {process.ProcessName} 主窗口超时。");
    }

    public static void SetClientSize(nint window, int x, int y, int targetWidth, int targetHeight)
    {
        NativeMethods.ShowWindow(window, NativeMethods.SwShowNoActivate);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            NativeMethods.GetClientRect(window, out NativeMethods.Rect client);
            NativeMethods.GetWindowRect(window, out NativeMethods.Rect outer);
            int clientWidth = client.Right - client.Left;
            int clientHeight = client.Bottom - client.Top;
            int outerWidth = outer.Right - outer.Left;
            int outerHeight = outer.Bottom - outer.Top;
            int requestedOuterWidth = outerWidth + (targetWidth - clientWidth);
            int requestedOuterHeight = outerHeight + (targetHeight - clientHeight);
            NativeMethods.SetWindowPos(window, 0, x, y, requestedOuterWidth, requestedOuterHeight, NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder);
            Thread.Sleep(150);

            NativeMethods.GetClientRect(window, out client);
            if ((client.Right - client.Left) == targetWidth && (client.Bottom - client.Top) == targetHeight)
            {
                return;
            }
        }

        throw new InvalidOperationException($"无法把客户区校准为 {targetWidth}x{targetHeight}。");
    }

    public static void Close(Process process)
    {
        if (process.HasExited)
        {
            return;
        }

        process.CloseMainWindow();
        if (!process.WaitForExit(3000))
        {
            process.Kill(entireProcessTree: true);
        }
    }
}

internal static class WindowCapture
{
    public static ImageFrame CaptureClientReady(nint window)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            ImageFrame frame = CaptureClient(window);
            if (!IsMostlyBlack(frame))
            {
                return frame;
            }

            Thread.Sleep(500);
        }

        throw new InvalidOperationException("窗口客户区连续返回近乎全黑图像，拒绝生成误导性视觉报告。");
    }

    public static ImageFrame CaptureClient(nint window)
    {
        NativeMethods.GetClientRect(window, out NativeMethods.Rect rect);
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("窗口客户区尺寸无效。");
        }

        nint windowDc = NativeMethods.GetDC(window);
        nint memoryDc = NativeMethods.CreateCompatibleDC(windowDc);
        var info = new NativeMethods.BitmapInfo
        {
            Header = new NativeMethods.BitmapInfoHeader
            {
                Size = Marshal.SizeOf<NativeMethods.BitmapInfoHeader>(),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32,
                Compression = 0
            }
        };
        nint bitmap = NativeMethods.CreateDIBSection(memoryDc, ref info, 0, out nint bits, 0, 0);
        nint previous = NativeMethods.SelectObject(memoryDc, bitmap);

        try
        {
            if (!NativeMethods.PrintWindow(window, memoryDc, NativeMethods.PwClientOnly | NativeMethods.PwRenderFullContent))
            {
                throw new InvalidOperationException("PrintWindow 捕获失败。");
            }

            var bgra = new byte[width * height * 4];
            Marshal.Copy(bits, bgra, 0, bgra.Length);
            var rgba = new byte[bgra.Length];
            for (var offset = 0; offset < bgra.Length; offset += 4)
            {
                rgba[offset] = bgra[offset + 2];
                rgba[offset + 1] = bgra[offset + 1];
                rgba[offset + 2] = bgra[offset];
                rgba[offset + 3] = 255;
            }

            return new ImageFrame(width, height, rgba);
        }
        finally
        {
            NativeMethods.SelectObject(memoryDc, previous);
            NativeMethods.DeleteObject(bitmap);
            NativeMethods.DeleteDC(memoryDc);
            NativeMethods.ReleaseDC(window, windowDc);
        }
    }

    private static bool IsMostlyBlack(ImageFrame frame)
    {
        int dark = 0;
        int total = frame.Width * frame.Height;
        for (var offset = 0; offset < frame.Pixels.Length; offset += 4)
        {
            if (frame.Pixels[offset] < 4 && frame.Pixels[offset + 1] < 4 && frame.Pixels[offset + 2] < 4)
            {
                dark++;
            }
        }

        return dark / (double)total > 0.98;
    }
}

internal sealed record InteractionEvidence(long ForegroundBefore, long ForegroundAfter, bool ForegroundUnchanged);

internal static class ArtifactWriter
{
    public static void Write(
        string directory,
        ImageFrame reference,
        ImageFrame clone,
        VisualComparisonResult result,
        AutoTinyVisualMetrics autoTinyMetrics,
        VisualGateDecision decision,
        InteractionEvidence interaction)
    {
        SavePng(reference, Path.Combine(directory, "reference.png"));
        SavePng(clone, Path.Combine(directory, "clone.png"));
        SavePng(result.SideBySide, Path.Combine(directory, "side-by-side.png"));
        SavePng(result.Overlay, Path.Combine(directory, "overlay-50.png"));
        SavePng(result.Heatmap, Path.Combine(directory, "diff-heatmap.png"));

        var reportData = new { result.Metrics, AutoTiny = autoTinyMetrics, decision.Passed, decision.Failures, interaction };
        File.WriteAllText(Path.Combine(directory, "metrics.json"), JsonSerializer.Serialize(reportData, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(directory, "report.md"), $"""
            # AutoTinyClone 自动视觉验收

            - 结果：{(decision.Passed && interaction.ForegroundUnchanged ? "通过" : "失败")}
            - 全局 SSIM：{result.Metrics.GlobalSsim:F6}
            - 显著像素差异：{result.Metrics.SignificantPixelDifferenceRatio:P4}
            - 平均通道差异：{result.Metrics.MeanAbsoluteChannelDifference:F4}
            - 主分隔线最大偏移：{autoTinyMetrics.MaximumBoundaryOffset}px
            - 主分隔线重合率：{autoTinyMetrics.MainSeparatorOverlap:P2}
            - 前台窗口保持：{interaction.ForegroundUnchanged}

            ## 分区 SSIM

            {string.Join(Environment.NewLine, autoTinyMetrics.Regions.Select(region => $"- {region.Key}: {region.Value.GlobalSsim:F6}"))}

            ## 失败原因

            {string.Join(Environment.NewLine, decision.Failures.Select(failure => $"- {failure}"))}
            """);
    }

    private static void SavePng(ImageFrame frame, string path)
    {
        var bgra = new byte[frame.Pixels.Length];
        for (var offset = 0; offset < frame.Pixels.Length; offset += 4)
        {
            bgra[offset] = frame.Pixels[offset + 2];
            bgra[offset + 1] = frame.Pixels[offset + 1];
            bgra[offset + 2] = frame.Pixels[offset];
            bgra[offset + 3] = frame.Pixels[offset + 3];
        }

        BitmapSource source = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, bgra, frame.Width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }
}

internal static partial class NativeMethods
{
    internal const uint SwpNoZOrder = 0x0004;
    internal const uint SwpNoActivate = 0x0010;
    internal const uint PwClientOnly = 0x00000001;
    internal const uint PwRenderFullContent = 0x00000002;
    internal const int SwShowNoActivate = 4;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfoHeader
    {
        internal int Size;
        internal int Width;
        internal int Height;
        internal short Planes;
        internal short BitCount;
        internal int Compression;
        internal int SizeImage;
        internal int XPelsPerMeter;
        internal int YPelsPerMeter;
        internal int ClrUsed;
        internal int ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        internal BitmapInfoHeader Header;
        internal uint Colors;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetClientRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    internal static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    internal static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    internal static partial nint SelectObject(nint dc, nint value);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeleteObject(nint value);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeleteDC(nint dc);

    [LibraryImport("gdi32.dll")]
    internal static partial nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);
}