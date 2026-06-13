namespace AutoTinyClone.Core;

public static class SafeRelativePath
{
    public static bool IsValid(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
        {
            return false;
        }

        if (path.StartsWith('/') || path.StartsWith('\\'))
        {
            return false;
        }

        var normalized = path.Replace('\\', '/');
        var segments = normalized.Split('/');
        if (segments.Any(segment => segment is "" or "." or ".."))
        {
            return false;
        }

        return segments.All(segment => segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    public static string Require(string? path, string parameterName)
    {
        if (!IsValid(path))
        {
            throw new ArgumentException("Path must be a safe relative path.", parameterName);
        }

        return path!.Replace('\\', '/');
    }
}