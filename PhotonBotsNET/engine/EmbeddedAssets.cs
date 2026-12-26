using System;
using System.Collections.Generic;
using System.IO;

namespace BotEngine;

/// <summary>
/// Resolves content assets (fn, atlasemotes, colossalemotes, Sounds\) whether located
/// next to BotEngine.exe or unpacked into the.NET 8 single-file self-extract directory.
/// </summary>
public static class EmbeddedAssets
{
    public static string[] GetSingleFileExtractDirs()
    {
        var dirs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddDir(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            try
            {
                string trimmed = raw.Trim().Trim('"');
                if (trimmed.Length == 0) return;
                string full = Path.GetFullPath(trimmed);
                if (Directory.Exists(full) && seen.Add(full))
                    dirs.Add(full);
            }
            catch { }
        }

        try
        {
            if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string nativeDirs)
            {
                foreach (string part in nativeDirs.Split(new[] { Path.PathSeparator, ';' }, StringSplitOptions.RemoveEmptyEntries))
                    AddDir(part);
            }
        }
        catch { }

        AddDir(AppContext.BaseDirectory);
        return dirs.ToArray();
    }

    public static string FindBundledFile(string fileName, bool includeEmoteWheelFallback = false)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;

        var candidates = new List<string>();
        string baseDir = AppContext.BaseDirectory;
        string cwd = Directory.GetCurrentDirectory();

        candidates.Add(Path.Combine(baseDir, fileName));
        candidates.Add(Path.Combine(cwd, fileName));

        foreach (string dir in GetSingleFileExtractDirs())
            candidates.Add(Path.Combine(dir, fileName));

        try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", fileName))); } catch { }
        try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", fileName))); } catch { }

        if (includeEmoteWheelFallback)
        {
            try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "FortniteEmoteWheel", "Resources", fileName))); } catch { }
            try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", "FortniteEmoteWheel", "Resources", fileName))); } catch { }
        }

        foreach (string c in candidates)
        {
            try
            {
                if (File.Exists(c)) return c;
            }
            catch { }
        }
        return null;
    }

    public static string GetBundledSoundsDir()
    {
        foreach (string dir in GetSingleFileExtractDirs())
        {
            try
            {
                string sDir = Path.Combine(dir, "Sounds");
                if (Directory.Exists(sDir) && Directory.GetFiles(sDir, "*.*", SearchOption.AllDirectories).Length > 0)
                    return sDir;
            }
            catch { }
        }
        return null;
    }
}
