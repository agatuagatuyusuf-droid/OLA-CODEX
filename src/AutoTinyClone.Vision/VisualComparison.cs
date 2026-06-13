namespace AutoTinyClone.Vision;

public sealed record ImageFrame(int Width, int Height, byte[] Pixels)
{
    public int Stride => Width * 4;

    public static ImageFrame Solid(int width, int height, byte red, byte green, byte blue, byte alpha)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        var pixels = new byte[width * height * 4];
        for (var index = 0; index < pixels.Length; index += 4)
        {
            pixels[index] = red;
            pixels[index + 1] = green;
            pixels[index + 2] = blue;
            pixels[index + 3] = alpha;
        }

        return new ImageFrame(width, height, pixels);
    }

    public ImageFrame WithPixel(int x, int y, byte red, byte green, byte blue, byte alpha)
    {
        ValidateCoordinates(x, y);
        byte[] copy = [.. Pixels];
        int offset = ((y * Width) + x) * 4;
        copy[offset] = red;
        copy[offset + 1] = green;
        copy[offset + 2] = blue;
        copy[offset + 3] = alpha;
        return new ImageFrame(Width, Height, copy);
    }

    public ImageFrame Crop(int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || width < 1 || height < 1 || x + width > Width || y + height > Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), "裁剪区域超出图像范围。");
        }

        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Buffer.BlockCopy(Pixels, ((y + row) * Stride) + (x * 4), pixels, row * width * 4, width * 4);
        }

        return new ImageFrame(width, height, pixels);
    }

    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(Height, 1);
        if (Pixels.Length != Width * Height * 4)
        {
            throw new ArgumentException("图像像素数据长度必须等于 Width * Height * 4。", nameof(Pixels));
        }
    }

    private void ValidateCoordinates(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"坐标 ({x},{y}) 超出图像范围。");
        }
    }
}

public sealed record VisualMetrics(
    double GlobalSsim,
    double SignificantPixelDifferenceRatio,
    double MeanAbsoluteChannelDifference,
    int DifferentPixelCount,
    int TotalPixelCount);

public sealed record VisualComparisonResult(
    VisualMetrics Metrics,
    ImageFrame SideBySide,
    ImageFrame Overlay,
    ImageFrame Heatmap);

public static class VisualComparisonEngine
{
    public static VisualComparisonResult Compare(ImageFrame reference, ImageFrame clone, int significantChannelDelta = 8)
    {
        reference.Validate();
        clone.Validate();
        if (reference.Width != clone.Width || reference.Height != clone.Height)
        {
            throw new ArgumentException("参考图与 Clone 图必须具有相同尺寸。");
        }

        int pixelCount = reference.Width * reference.Height;
        int differentPixels = 0;
        long absoluteChannelDifference = 0;
        var heatmap = new byte[reference.Pixels.Length];
        var overlay = new byte[reference.Pixels.Length];

        for (var offset = 0; offset < reference.Pixels.Length; offset += 4)
        {
            int red = Math.Abs(reference.Pixels[offset] - clone.Pixels[offset]);
            int green = Math.Abs(reference.Pixels[offset + 1] - clone.Pixels[offset + 1]);
            int blue = Math.Abs(reference.Pixels[offset + 2] - clone.Pixels[offset + 2]);
            int maxDifference = Math.Max(red, Math.Max(green, blue));
            if (maxDifference > significantChannelDelta)
            {
                differentPixels++;
            }

            absoluteChannelDifference += red + green + blue;
            heatmap[offset] = (byte)maxDifference;
            heatmap[offset + 1] = (byte)Math.Max(0, 128 - maxDifference);
            heatmap[offset + 2] = 0;
            heatmap[offset + 3] = 255;

            overlay[offset] = Average(reference.Pixels[offset], clone.Pixels[offset]);
            overlay[offset + 1] = Average(reference.Pixels[offset + 1], clone.Pixels[offset + 1]);
            overlay[offset + 2] = Average(reference.Pixels[offset + 2], clone.Pixels[offset + 2]);
            overlay[offset + 3] = 255;
        }

        var metrics = new VisualMetrics(
            CalculateSsim(reference, clone),
            differentPixels / (double)pixelCount,
            absoluteChannelDifference / (double)(pixelCount * 3),
            differentPixels,
            pixelCount);

        return new VisualComparisonResult(
            metrics,
            CreateSideBySide(reference, clone),
            new ImageFrame(reference.Width, reference.Height, overlay),
            new ImageFrame(reference.Width, reference.Height, heatmap));
    }

    private static ImageFrame CreateSideBySide(ImageFrame reference, ImageFrame clone)
    {
        int width = reference.Width + clone.Width;
        var pixels = new byte[width * reference.Height * 4];
        for (var y = 0; y < reference.Height; y++)
        {
            Buffer.BlockCopy(reference.Pixels, y * reference.Stride, pixels, y * width * 4, reference.Stride);
            Buffer.BlockCopy(clone.Pixels, y * clone.Stride, pixels, (y * width * 4) + reference.Stride, clone.Stride);
        }

        return new ImageFrame(width, reference.Height, pixels);
    }

    private static double CalculateSsim(ImageFrame reference, ImageFrame clone)
    {
        int count = reference.Width * reference.Height;
        double referenceMean = 0;
        double cloneMean = 0;

        for (var offset = 0; offset < reference.Pixels.Length; offset += 4)
        {
            referenceMean += Luminance(reference.Pixels, offset);
            cloneMean += Luminance(clone.Pixels, offset);
        }

        referenceMean /= count;
        cloneMean /= count;
        double referenceVariance = 0;
        double cloneVariance = 0;
        double covariance = 0;

        for (var offset = 0; offset < reference.Pixels.Length; offset += 4)
        {
            double referenceDelta = Luminance(reference.Pixels, offset) - referenceMean;
            double cloneDelta = Luminance(clone.Pixels, offset) - cloneMean;
            referenceVariance += referenceDelta * referenceDelta;
            cloneVariance += cloneDelta * cloneDelta;
            covariance += referenceDelta * cloneDelta;
        }

        int divisor = Math.Max(1, count - 1);
        referenceVariance /= divisor;
        cloneVariance /= divisor;
        covariance /= divisor;

        const double c1 = 6.5025;
        const double c2 = 58.5225;
        double numerator = ((2 * referenceMean * cloneMean) + c1) * ((2 * covariance) + c2);
        double denominator = ((referenceMean * referenceMean) + (cloneMean * cloneMean) + c1)
            * (referenceVariance + cloneVariance + c2);
        return denominator == 0 ? 1 : Math.Clamp(numerator / denominator, -1, 1);
    }

    private static double Luminance(byte[] pixels, int offset)
    {
        return (0.2126 * pixels[offset]) + (0.7152 * pixels[offset + 1]) + (0.0722 * pixels[offset + 2]);
    }

    private static byte Average(byte left, byte right) => (byte)((left + right) / 2);
}

public sealed record VisualGateDecision(bool Passed, IReadOnlyList<string> Failures);

public sealed record AutoTinyVisualMetrics(
    IReadOnlyDictionary<string, VisualMetrics> Regions,
    IReadOnlyDictionary<string, int> BoundaryOffsets,
    int MaximumBoundaryOffset,
    double MainSeparatorOverlap);

public static class AutoTinyVisualAnalyzer
{
    private static readonly (string Name, double Ratio)[] VerticalBoundaries =
    [
        ("左栏边界", 258d / 1080),
        ("流程区边界", 824d / 1080),
        ("模式栏边界", 859d / 1080)
    ];

    public static AutoTinyVisualMetrics Analyze(ImageFrame reference, ImageFrame clone)
    {
        reference.Validate();
        clone.Validate();
        if (reference.Width != clone.Width || reference.Height != clone.Height)
        {
            throw new ArgumentException("参考图与 Clone 图必须具有相同尺寸。");
        }

        int left = Scale(reference.Width, 258, 1080);
        int flowRight = Scale(reference.Width, 824, 1080);
        int railRight = Scale(reference.Width, 859, 1080);
        int statusTop = Scale(reference.Height, 705, 730);
        var regions = new Dictionary<string, VisualMetrics>(StringComparer.Ordinal)
        {
            ["左侧项目区"] = CompareRegion(reference, clone, 0, 57, left, statusTop - 57),
            ["中间流程区"] = CompareRegion(reference, clone, left, 57, flowRight - left, statusTop - 57),
            ["竖向模式栏"] = CompareRegion(reference, clone, flowRight, 57, railRight - flowRight, statusTop - 57),
            ["右侧模块库"] = CompareRegion(reference, clone, railRight, 57, reference.Width - railRight, statusTop - 57),
            ["顶部工具栏"] = CompareRegion(reference, clone, 0, 0, reference.Width, 57),
            ["底部状态栏"] = CompareRegion(reference, clone, 0, statusTop, reference.Width, reference.Height - statusTop)
        };

        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((string name, double ratio) in VerticalBoundaries)
        {
            int expected = Math.Clamp((int)Math.Round(reference.Width * ratio), 1, reference.Width - 2);
            int referenceEdge = FindStrongVerticalEdge(reference, expected, 8);
            int cloneEdge = FindStrongVerticalEdge(clone, expected, 8);
            offsets[name] = Math.Abs(referenceEdge - cloneEdge);
        }

        int expectedStatus = Math.Clamp(statusTop, 1, reference.Height - 2);
        offsets["状态栏边界"] = Math.Abs(
            FindStrongHorizontalEdge(reference, expectedStatus, 8)
            - FindStrongHorizontalEdge(clone, expectedStatus, 8));

        int maximum = offsets.Values.Max();
        double overlap = offsets.Values.Count(offset => offset <= 2) / (double)offsets.Count;
        return new AutoTinyVisualMetrics(regions, offsets, maximum, overlap);
    }

    private static VisualMetrics CompareRegion(ImageFrame reference, ImageFrame clone, int x, int y, int width, int height)
    {
        return VisualComparisonEngine.Compare(reference.Crop(x, y, width, height), clone.Crop(x, y, width, height)).Metrics;
    }

    private static int FindStrongVerticalEdge(ImageFrame frame, int expected, int tolerance)
    {
        int best = expected;
        double bestScore = 0;
        for (int x = Math.Max(1, expected - tolerance); x <= Math.Min(frame.Width - 2, expected + tolerance); x++)
        {
            double score = 0;
            for (var y = 0; y < frame.Height; y += 2)
            {
                score += Math.Abs(Luminance(frame, x - 1, y) - Luminance(frame, x + 1, y));
            }

            if (score > bestScore)
            {
                best = x;
                bestScore = score;
            }
        }

        return best;
    }

    private static int FindStrongHorizontalEdge(ImageFrame frame, int expected, int tolerance)
    {
        int best = expected;
        double bestScore = 0;
        for (int y = Math.Max(1, expected - tolerance); y <= Math.Min(frame.Height - 2, expected + tolerance); y++)
        {
            double score = 0;
            for (var x = 0; x < frame.Width; x += 2)
            {
                score += Math.Abs(Luminance(frame, x, y - 1) - Luminance(frame, x, y + 1));
            }

            if (score > bestScore)
            {
                best = y;
                bestScore = score;
            }
        }

        return best;
    }

    private static double Luminance(ImageFrame frame, int x, int y)
    {
        int offset = ((y * frame.Width) + x) * 4;
        return (0.2126 * frame.Pixels[offset]) + (0.7152 * frame.Pixels[offset + 1]) + (0.0722 * frame.Pixels[offset + 2]);
    }

    private static int Scale(int current, int value, int baseline)
    {
        return Math.Clamp((int)Math.Round(current * (value / (double)baseline)), 1, current - 1);
    }
}

public static class AutoTinyVisualGate
{
    public static VisualGateDecision Evaluate(VisualMetrics global, AutoTinyVisualMetrics autoTiny)
    {
        var failures = VisualThresholds.AutoTinyStrict.Evaluate(global).Failures.ToList();
        foreach ((string name, VisualMetrics metrics) in autoTiny.Regions)
        {
            if (metrics.GlobalSsim < 0.97)
            {
                failures.Add($"{name} SSIM {metrics.GlobalSsim:F4} 低于 0.9700。");
            }
        }

        if (autoTiny.MaximumBoundaryOffset > 2)
        {
            failures.Add($"主分隔线最大偏移 {autoTiny.MaximumBoundaryOffset}px 超过 2px。");
        }

        if (autoTiny.MainSeparatorOverlap < 0.99)
        {
            failures.Add($"主分隔线重合率 {autoTiny.MainSeparatorOverlap:P2} 低于 99%。");
        }

        return new VisualGateDecision(failures.Count == 0, failures);
    }
}

public sealed record VisualThresholds(double MinimumGlobalSsim, double MaximumSignificantPixelDifferenceRatio)
{
    public static VisualThresholds AutoTinyStrict { get; } = new(0.97, 0.05);

    public VisualGateDecision Evaluate(VisualMetrics metrics)
    {
        var failures = new List<string>();
        if (metrics.GlobalSsim < MinimumGlobalSsim)
        {
            failures.Add($"全局 SSIM {metrics.GlobalSsim:F4} 低于 {MinimumGlobalSsim:F4}。");
        }

        if (metrics.SignificantPixelDifferenceRatio > MaximumSignificantPixelDifferenceRatio)
        {
            failures.Add($"显著像素差异 {metrics.SignificantPixelDifferenceRatio:P2} 超过 {MaximumSignificantPixelDifferenceRatio:P2}。");
        }

        return new VisualGateDecision(failures.Count == 0, failures);
    }
}