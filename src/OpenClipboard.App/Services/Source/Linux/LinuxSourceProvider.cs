using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SkiaSharp;
using Svg.Skia;

namespace OpenClipboard.App.Services.Source.Linux;

internal sealed class LinuxSourceProvider : ISourceAppProvider
{
    public async Task<SourceAppInfo?> GetCurrentSourceAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        try
        {
            return await Task.Run(GetLinuxSource).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static SourceAppInfo? GetLinuxSource()
    {
        var sessionType = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
        var hasWayland = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        var hasX11 = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));

        // Wayland sessions: the X11 window tree only contains XWayland clients,
        // so native Wayland apps are invisible to xprop. Use AT-SPI instead,
        // which exposes the focused/active application through the a11y bus.
        if (string.Equals(sessionType, "wayland", StringComparison.OrdinalIgnoreCase) && hasWayland)
        {
            var atspi = GetAtspiSource();
            if (atspi is not null)
            {
                return atspi;
            }

            // Fall through to X11 for the few XWayland apps that may still be active.
        }

        // X11 path (including XWayland when DISPLAY is available).
        if (hasX11)
        {
            return GetX11Source();
        }

        return null;
    }

    // AT-SPI (a11y) exposes the active application even on Wayland, where xprop
    // cannot see native Wayland windows. Requires toolkit accessibility enabled;
    // we enable it via the a11y bus when possible (best effort).
    private const string AtspiBusName = "org.a11y.atspi.Registry";
    private const string AtspiRootPath = "/org/a11y/atspi/accessible/root";
    private const string AtspiAccessible = "org.a11y.atspi.Accessible";
    private const uint AtspiStateActive = 1u << 1;
    private const int AtspiMaxDepth = 2;

    // The a11y bus address is stable for the session; cache it to avoid a
    // fresh gdbus subprocess on every clipboard capture.
    private static string? _atspiBusAddress;
    private static bool _atspiChecked;

    private static SourceAppInfo? GetAtspiSource()
    {
        if (!_atspiChecked)
        {
            _atspiBusAddress = GetAtspiBusAddress();
            if (!string.IsNullOrWhiteSpace(_atspiBusAddress))
            {
                EnableAccessibilityIfNeeded();
            }
            _atspiChecked = true;
        }

        var address = _atspiBusAddress;
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var apps = AtspiGetChildren(address, AtspiBusName, AtspiRootPath);
        if (apps.Count == 0)
        {
            return null;
        }

        // Find the active object (depth-limited). Apps are probed in parallel
        // because each probe spawns gdbus subprocesses and is I/O bound.
        string? activeBus = null;
        string? activePath = null;
        var gate = new object();
        System.Threading.Tasks.Parallel.ForEach(apps, app =>
        {
            lock (gate)
            {
                if (activeBus is not null) return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (AtspiFindActive(address, app.Bus, app.Path, 0, seen, out var foundBus, out var foundPath))
            {
                lock (gate)
                {
                    if (activeBus is null)
                    {
                        activeBus = foundBus;
                        activePath = foundPath;
                    }
                }
            }
        });

        string? activeAppName = null;
        if (activeBus is not null)
        {
            var appRef = AtspiGetApplication(address, activeBus, activePath ?? AtspiRootPath);
            if (appRef is not null)
            {
                activeAppName = AtspiGetName(address, appRef.Value.Bus, appRef.Value.Path);
            }
        }

        if (string.IsNullOrWhiteSpace(activeAppName) || IsSelf(activeAppName, null, null))
        {
            return null;
        }

        // Reuse the desktop-entry/Icon logic from the X11 path.
        var desktop = FindDesktopEntry(activeAppName, null, NormalizeScalar(activeAppName), null);
        var resolvedName = !string.IsNullOrWhiteSpace(desktop?.Name) ? desktop!.Name! : activeAppName;
        var stableKey = FirstNonEmpty(desktop?.DesktopId, activeAppName, resolvedName) ?? resolvedName;
        var appId = !string.IsNullOrWhiteSpace(desktop?.DesktopId)
            ? desktop!.DesktopId!
            : SourceIconCache.BuildStableId(stableKey);
        var iconCacheKey = SourceIconCache.BuildStableId(stableKey);

        string? iconPath = null;
        if (desktop is not null && !string.IsNullOrWhiteSpace(desktop.Icon))
        {
            iconPath = TryResolveIconFromDesktop(iconCacheKey, desktop.Icon!);
        }
        if (iconPath is null)
        {
            iconPath = TryResolveIconByHints(iconCacheKey, activeAppName, NormalizeScalar(activeAppName));
        }

        return new SourceAppInfo(resolvedName, appId, iconPath);
    }

    private static string? GetAtspiBusAddress()
    {
        // at-spi-bus-launcher publishes the private bus address on the session bus.
        var output = RunProcess("gdbus", 2000, "call", "--session",
            "--dest", "org.a11y.Bus", "--object-path", "/org/a11y/bus",
            "--method", "org.a11y.Bus.GetAddress");
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var m = Regex.Match(output, @"'([^']+)'");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static void EnableAccessibilityIfNeeded()
    {
        // Best effort: if a11y is off, no applications are registered on the bus.
        _ = RunProcess("gdbus", 2000, "call", "--session",
            "--dest", "org.a11y.Bus", "--object-path", "/org/a11y/bus",
            "--method", "org.freedesktop.DBus.Properties.Set",
            "org.a11y.Status", "IsEnabled", "<true>");
    }

    private static List<(string Bus, string Path)> AtspiGetChildren(string address, string bus, string path)
    {
        var result = new List<(string, string)>();
        var output = RunProcess("gdbus", 3000, "call", "--address", address,
            "--dest", bus, "--object-path", path,
            "--method", $"{AtspiAccessible}.GetChildren");
        if (string.IsNullOrWhiteSpace(output))
        {
            return result;
        }

        foreach (Match m in Regex.Matches(output, @"'(:[^']+)',\s*(?:objectpath\s*)?'([^']+)'"))
        {
            result.Add((m.Groups[1].Value, m.Groups[2].Value));
        }
        return result;
    }

    private static string? AtspiGetName(string address, string bus, string path)
    {
        var output = RunProcess("gdbus", 2000, "call", "--address", address,
            "--dest", bus, "--object-path", path,
            "--method", "org.freedesktop.DBus.Properties.Get",
            AtspiAccessible, "Name");
        return ExtractFirstQuoted(output);
    }

    private static uint[] AtspiGetState(string address, string bus, string path)
    {
        var output = RunProcess("gdbus", 2000, "call", "--address", address,
            "--dest", bus, "--object-path", path,
            "--method", $"{AtspiAccessible}.GetState");
        if (string.IsNullOrWhiteSpace(output))
        {
            return Array.Empty<uint>();
        }

        var values = new List<uint>();
        foreach (Match m in Regex.Matches(output, @"uint32\s+(\d+)"))
        {
            if (uint.TryParse(m.Groups[1].Value, out var value))
            {
                values.Add(value);
            }
        }
        return values.ToArray();
    }

    private static bool AtspiFindActive(string address, string bus, string path,
        int depth, HashSet<string> seen, out string? foundBus, out string? foundPath)
    {
        foundBus = null;
        foundPath = null;
        if (depth > AtspiMaxDepth)
        {
            return false;
        }

        var key = bus + "|" + path;
        if (!seen.Add(key))
        {
            return false;
        }

        var state = AtspiGetState(address, bus, path);
        if (state.Length > 0 && (state[0] & AtspiStateActive) != 0)
        {
            // Ignore the generic desktop/root node; a real window is a child.
            if (!string.Equals(path, AtspiRootPath, StringComparison.Ordinal))
            {
                foundBus = bus;
                foundPath = path;
                return true;
            }
        }

        foreach (var child in AtspiGetChildren(address, bus, path))
        {
            if (AtspiFindActive(address, child.Bus, child.Path, depth + 1, seen, out foundBus, out foundPath))
            {
                return true;
            }
        }

        return false;
    }

    private static (string Bus, string Path)? AtspiGetApplication(string address, string bus, string path)
    {
        var output = RunProcess("gdbus", 2000, "call", "--address", address,
            "--dest", bus, "--object-path", path,
            "--method", $"{AtspiAccessible}.GetApplication");
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var m = Regex.Match(output, @"'(:[^']+)',\s*(?:objectpath\s*)?'([^']+)'");
        return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : null;
    }

    private static string? ExtractFirstQuoted(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var m = Regex.Match(text, @"'([^']*)'");
        var value = m.Success ? m.Groups[1].Value : null;
        return NormalizeScalar(value);
    }

    private static SourceAppInfo? GetX11Source()
    {
        var activeWindowId = GetActiveWindowId();
        if (string.IsNullOrWhiteSpace(activeWindowId))
        {
            return null;
        }

        var wmClass = GetWindowProp(activeWindowId, "WM_CLASS");
        var wmName = GetWindowProp(activeWindowId, "_NET_WM_NAME") ?? GetWindowProp(activeWindowId, "WM_NAME");
        var pidText = GetWindowProp(activeWindowId, "_NET_WM_PID");
        _ = int.TryParse(ExtractFirstInt(pidText), out var pid);

        string? exePath = null;
        string? processName = null;
        if (pid > 0)
        {
            exePath = TryReadLink($"/proc/{pid}/exe");
            processName = TryGetProcessName(pid) ?? TryGetProcessNameFromCmdline(pid);
        }

        var wmClassValues = ParseWmClass(wmClass);
        var wmInstance = wmClassValues.instance;
        var wmClassName = wmClassValues.className;

        var appName = FirstNonEmpty(
            wmName,
            wmClassName,
            wmInstance,
            processName,
            TryFileNameWithoutExtension(exePath));

        if (string.IsNullOrWhiteSpace(appName))
        {
            return null;
        }

        if (IsSelf(appName, processName, exePath))
        {
            return null;
        }

        var desktop = FindDesktopEntry(wmClassName, wmInstance, processName, exePath);
        if (!string.IsNullOrWhiteSpace(desktop?.Name))
        {
            appName = desktop!.Name;
        }

        var stableKey = FirstNonEmpty(
            desktop?.DesktopId,
            wmClassName,
            wmInstance,
            exePath,
            processName,
            appName) ?? appName!;

        var appId = !string.IsNullOrWhiteSpace(desktop?.DesktopId)
            ? desktop!.DesktopId!
            : SourceIconCache.BuildStableId(stableKey);
        var iconCacheKey = SourceIconCache.BuildStableId(stableKey);

        string? iconPath = null;
        if (desktop is not null && !string.IsNullOrWhiteSpace(desktop.Icon))
        {
            iconPath = TryResolveIconFromDesktop(iconCacheKey, desktop.Icon!);
        }
        if (iconPath is null)
        {
            iconPath = TryResolveIconByHints(iconCacheKey, wmClassName, wmInstance, processName, TryFileNameWithoutExtension(exePath));
        }

        return new SourceAppInfo(appName, appId, iconPath);
    }

    private static string? GetActiveWindowId()
    {
        // xprop -root _NET_ACTIVE_WINDOW => "_NET_ACTIVE_WINDOW(WINDOW): window id # 0x3a00007"
        var output = RunProcess("xprop", 1200, "-root", "_NET_ACTIVE_WINDOW");
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var m = Regex.Match(output, @"0x[0-9a-fA-F]+");
        if (m.Success)
        {
            var id = m.Value;
            if (!string.Equals(id, "0x0", StringComparison.OrdinalIgnoreCase))
            {
                return id;
            }
        }

        return null;
    }

    private static string? GetWindowProp(string windowId, string prop)
    {
        var output = RunProcess("xprop", 1200, "-id", windowId, prop);
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        // Formats vary: WM_CLASS(STRING) = "code", "Code"  /  _NET_WM_NAME(UTF8_STRING) = "Title" / _NET_WM_PID(CARDINAL) = 1234
        var eq = output.IndexOf('=');
        if (eq < 0)
        {
            return null;
        }

        return output[(eq + 1)..].Trim();
    }

    private static (string? instance, string? className) ParseWmClass(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (null, null);
        }

        // raw like: "code", "Code"  or  0x..., 0x...
        var matches = Regex.Matches(raw, "\"([^\"]*)\"");
        if (matches.Count >= 2)
        {
            return (NormalizeScalar(matches[0].Groups[1].Value), NormalizeScalar(matches[1].Groups[1].Value));
        }
        if (matches.Count == 1)
        {
            var v = NormalizeScalar(matches[0].Groups[1].Value);
            return (v, v);
        }

        // Fallback split
        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length >= 2)
        {
            return (NormalizeScalar(parts[0].Trim().Trim('"')), NormalizeScalar(parts[1].Trim().Trim('"')));
        }
        var single = NormalizeScalar(raw.Trim().Trim('"'));
        return (single, single);
    }

    private static string? ExtractFirstInt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = Regex.Match(text, @"\d+");
        return m.Success ? m.Value : null;
    }

    private static string? TryReadLink(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            var target = fi.ResolveLinkTarget(true);
            return target?.FullName ?? (File.Exists(path) ? path : null);
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetProcessName(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return NormalizeScalar(p.ProcessName);
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetProcessNameFromCmdline(int pid)
    {
        try
        {
            var cmdlinePath = $"/proc/{pid}/cmdline";
            if (!File.Exists(cmdlinePath)) return null;
            var bytes = File.ReadAllBytes(cmdlinePath);
            var text = Encoding.UTF8.GetString(bytes).Split('\0', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(text)) return null;
            return NormalizeScalar(Path.GetFileName(text));
        }
        catch
        {
            return null;
        }
    }

    private sealed record DesktopEntryInfo(string? DesktopId, string? Name, string? Icon, string? StartupWmClass, string? Exec, string? PathHint);

    private static DesktopEntryInfo? FindDesktopEntry(string? wmClassName, string? wmInstance, string? processName, string? exePath)
    {
        try
        {
            var hints = new[] { wmClassName, wmInstance, processName, TryFileNameWithoutExtension(exePath) }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (hints.Length == 0)
            {
                return null;
            }

            foreach (var dir in GetDesktopFileDirectories())
            {
                if (!Directory.Exists(dir)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.desktop", SearchOption.TopDirectoryOnly); }
                catch { continue; }

                foreach (var file in files)
                {
                    var entry = ParseDesktopEntry(file);
                    if (entry is null) continue;
                    if (DesktopEntryMatches(entry, hints))
                    {
                        return entry;
                    }
                }
            }
        }
        catch
        {
            // best effort
        }

        return null;
    }

    private static IEnumerable<string> GetDesktopFileDirectories()
    {
        var list = new List<string>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var dataHome = !string.IsNullOrWhiteSpace(xdgDataHome) && Path.IsPathFullyQualified(xdgDataHome)
            ? xdgDataHome
            : Path.Combine(home, ".local", "share");
        list.Add(Path.Combine(dataHome, "applications"));

        var xdgDataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (!string.IsNullOrWhiteSpace(xdgDataDirs))
        {
            foreach (var part in xdgDataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                list.Add(Path.Combine(part, "applications"));
            }
        }
        else
        {
            list.Add("/usr/local/share/applications");
            list.Add("/usr/share/applications");
        }

        list.Add(Path.Combine(home, ".local", "share", "flatpak", "exports", "share", "applications"));
        list.Add("/var/lib/flatpak/exports/share/applications");
        list.Add("/var/lib/snapd/desktop/applications");

        return list.Distinct(StringComparer.Ordinal);
    }

    private static DesktopEntryInfo? ParseDesktopEntry(string path)
    {
        try
        {
            string? name = null, icon = null, wm = null, exec = null, type = null;
            var inDesktopEntry = false;
            foreach (var rawLine in File.ReadLines(path))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    inDesktopEntry = string.Equals(line, "[Desktop Entry]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inDesktopEntry) continue;

                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim();
                if (key.Equals("Name", StringComparison.OrdinalIgnoreCase)) name ??= value;
                else if (key.Equals("Icon", StringComparison.OrdinalIgnoreCase)) icon ??= value;
                else if (key.Equals("StartupWMClass", StringComparison.OrdinalIgnoreCase)) wm ??= value;
                else if (key.Equals("Exec", StringComparison.OrdinalIgnoreCase)) exec ??= value;
                else if (key.Equals("Type", StringComparison.OrdinalIgnoreCase)) type ??= value;
            }

            if (!string.IsNullOrWhiteSpace(type) && !string.Equals(type, "Application", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var id = Path.GetFileNameWithoutExtension(path);
            return new DesktopEntryInfo(id, NormalizeScalar(name), NormalizeScalar(icon), NormalizeScalar(wm), NormalizeScalar(exec), path);
        }
        catch
        {
            return null;
        }
    }

    private static bool DesktopEntryMatches(DesktopEntryInfo entry, string[] hints)
    {
        var candidates = new List<string?>();
        candidates.Add(entry.DesktopId);
        candidates.Add(entry.Name);
        candidates.Add(entry.StartupWmClass);
        if (!string.IsNullOrWhiteSpace(entry.Exec))
        {
            try
            {
                var exec0 = entry.Exec.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
                candidates.Add(TryFileNameWithoutExtension(exec0));
            }
            catch { }
        }

        foreach (var c in candidates.Where(c => !string.IsNullOrWhiteSpace(c)))
        {
            foreach (var h in hints)
            {
                if (string.Equals(c, h, StringComparison.OrdinalIgnoreCase)) return true;
                if (c!.Contains(h, StringComparison.OrdinalIgnoreCase) || h.Contains(c, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }

        return false;
    }

    private static string? TryResolveIconFromDesktop(string cacheKey, string iconValue)
    {
        try
        {
            if (SourceIconCache.TryGetCachedIconPath(cacheKey, out var cached))
            {
                return cached;
            }

            string? source = null;
            if (Path.IsPathRooted(iconValue) && File.Exists(iconValue))
            {
                source = iconValue;
            }
            else
            {
                source = FindIconByName(iconValue);
            }

            if (string.IsNullOrWhiteSpace(source))
            {
                return null;
            }

            SourceIconCache.EnsureIconsDirectory();
            var dest = SourceIconCache.GetIconPath(cacheKey);
            if (File.Exists(dest))
            {
                return dest;
            }

            if (source.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(source, dest, overwrite: false);
                return dest;
            }

            // Many freedesktop icons (e.g. org.gnome.Nautilus) are SVG-only.
            // Rasterize them into the PNG cache because Avalonia's Bitmap cannot
            // load SVG and the cache/DB only store a PNG file path.
            if (source.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
                && TryRasterizeSvg(source, dest))
            {
                return dest;
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryRasterizeSvg(string source, string dest)
    {
        try
        {
            using var svg = new SKSvg();
            var picture = svg.Load(source);
            if (picture is null)
            {
                return false;
            }

            var bounds = picture.CullRect;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return false;
            }

            const int size = 64;
            var scale = Math.Min(size / bounds.Width, size / bounds.Height);
            using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale, scale);
            canvas.DrawPicture(picture);

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(dest, data.ToArray());
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryResolveIconByHints(string cacheKey, params string?[] hints)
    {
        foreach (var h in hints.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var resolved = TryResolveIconFromDesktop(cacheKey, h);
            if (!string.IsNullOrWhiteSpace(resolved)) return resolved;
            var found = FindIconByName(h);
            if (!string.IsNullOrWhiteSpace(found) && found.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    if (SourceIconCache.TryGetCachedIconPath(cacheKey, out var cached)) return cached;
                    SourceIconCache.EnsureIconsDirectory();
                    var dest = SourceIconCache.GetIconPath(cacheKey);
                    if (!File.Exists(dest)) File.Copy(found, dest, overwrite: false);
                    return dest;
                }
                catch { }
            }
        }
        return null;
    }

    private static string? FindIconByName(string iconName)
    {
        try
        {
            var baseNames = new[] { iconName, iconName.ToLowerInvariant() }.Distinct(StringComparer.Ordinal);
            foreach (var dir in GetIconSearchDirectories())
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var name in baseNames)
                {
                    var png = Path.Combine(dir, name + ".png");
                    if (File.Exists(png)) return png;
                    var svg = Path.Combine(dir, name + ".svg");
                    if (File.Exists(svg)) return svg;
                }

                // Common hicolor layout scans (limited depth/targets for performance)
                var hicolor = Path.Combine(dir, "hicolor");
                if (Directory.Exists(hicolor))
                {
                    var preferredSizes = new[] { "128x128", "64x64", "48x48", "256x256", "scalable" };
                    foreach (var size in preferredSizes)
                    {
                        foreach (var sub in new[] { "apps", "categories", "places" })
                        {
                            foreach (var name in baseNames)
                            {
                                var candidate = Path.Combine(hicolor, size, sub, name + ".png");
                                if (File.Exists(candidate)) return candidate;
                                var svgCandidate = Path.Combine(hicolor, size, sub, name + ".svg");
                                if (File.Exists(svgCandidate)) return svgCandidate;
                            }
                        }
                    }

                    // Last resort: shallow scan for matching png filename
                    try
                    {
                        foreach (var extension in new[] { ".png", ".svg" })
                        {
                            foreach (var file in Directory.EnumerateFiles(hicolor, iconName + extension, SearchOption.AllDirectories))
                            {
                                if (file.Contains(Path.Combine("apps", iconName + extension), StringComparison.OrdinalIgnoreCase)
                                    || file.EndsWith(Path.DirectorySeparatorChar + iconName + extension, StringComparison.OrdinalIgnoreCase))
                                {
                                    return file;
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
        }
        catch
        {
            // best effort
        }

        return null;
    }

    private static IEnumerable<string> GetIconSearchDirectories()
    {
        var dirs = new List<string>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var dataHome = !string.IsNullOrWhiteSpace(xdgDataHome) && Path.IsPathFullyQualified(xdgDataHome)
            ? xdgDataHome
            : Path.Combine(home, ".local", "share");

        dirs.Add(Path.Combine(dataHome, "icons"));
        dirs.Add(Path.Combine(home, ".icons"));

        var xdgDataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (!string.IsNullOrWhiteSpace(xdgDataDirs))
        {
            foreach (var part in xdgDataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                dirs.Add(Path.Combine(part, "icons"));
                dirs.Add(Path.Combine(part, "pixmaps"));
            }
        }
        else
        {
            dirs.Add("/usr/local/share/icons");
            dirs.Add("/usr/share/icons");
            dirs.Add("/usr/local/share/pixmaps");
            dirs.Add("/usr/share/pixmaps");
        }

        dirs.Add("/var/lib/flatpak/exports/share/icons");
        dirs.Add(Path.Combine(home, ".local", "share", "flatpak", "exports", "share", "icons"));

        return dirs.Distinct(StringComparer.Ordinal);
    }

    private static bool IsSelf(string? appName, string? processName, string? exePath)
    {
        bool Match(string? s) => !string.IsNullOrWhiteSpace(s)
            && (s.Contains("OpenClipboard", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "Clipboard.Desktop", StringComparison.OrdinalIgnoreCase));

        return Match(appName) || Match(processName) || Match(exePath);
    }

    private static string? TryFileNameWithoutExtension(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var name = Path.GetFileNameWithoutExtension(path);
            return NormalizeScalar(name);
        }
        catch { return null; }
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private static string? NormalizeScalar(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    private static string? RunProcess(string fileName, int timeoutMs, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi);
            if (process is null) return null;

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            var stdout = stdoutTask.GetAwaiter().GetResult();
            _ = stderrTask.GetAwaiter().GetResult();
            return stdout;
        }
        catch
        {
            return null;
        }
    }
}
