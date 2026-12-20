using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SoloScreen;

/// <summary>
/// 获取当前前台窗口所属的程序名称，用于按程序建立截图子文件夹。
/// 以程序（进程）为单位取名称，而不是取窗口标题：
/// 浏览器标签页标题、文件管理器的文件夹路径都会随内容变化，会让同一程序生成多个文件夹。
/// 名称优先取 exe 版本信息里的产品名 / 文件说明，取不到时退回进程名；
/// 前台是本程序或桌面时返回 null。
/// </summary>
internal static class ForegroundWindowUtil
{
    public static string? GetForegroundProgramName()
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == (uint)Environment.ProcessId) return null;

            string windowClass = GetWindowClassName(hwnd);
            if (IsDesktopClass(windowClass)) return null;

            // UWP 应用的外层窗口属于 ApplicationFrameHost，真正的程序在子窗口中
            uint appPid = pid;
            bool isAppFrame = windowClass == "ApplicationFrameWindow";
            if (isAppFrame)
            {
                uint hostedPid = FindHostedAppPid(hwnd, pid);
                if (hostedPid != 0) appPid = hostedPid;
            }
            if (appPid == (uint)Environment.ProcessId) return null;

            string? name = GetProgramName(appPid);
            if (!string.IsNullOrWhiteSpace(name))
            {
                // 没找到宿主进程时，ApplicationFrameHost 不能代表具体应用，退回窗口标题（UWP 标题通常是应用名）
                if (isAppFrame && appPid == pid &&
                    name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                {
                    string? title = GetWindowTitle(hwnd);
                    if (!string.IsNullOrWhiteSpace(title)) return title;
                }
                return name;
            }

            // 极端情况下（进程受保护、恰好退出等）退回窗口标题
            return GetWindowTitle(hwnd);
        }
        catch (Exception ex)
        {
            SimpleLog.Write("获取前台程序名称失败：" + ex.Message);
            return null;
        }
    }

    /// <summary>从进程 exe 的版本信息中取产品名 / 文件说明，取不到则用进程名。</summary>
    private static string? GetProgramName(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            string processName = CleanProgramName(process.ProcessName) ?? "";

            try
            {
                string? exePath = process.MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath))
                {
                    var info = FileVersionInfo.GetVersionInfo(exePath);

                    string? product = CleanProgramName(info.ProductName);
                    if (product is not null && !IsGenericSystemName(product)) return product;

                    string? description = CleanProgramName(info.FileDescription);
                    if (description is not null && !IsGenericSystemName(description)) return description;
                }
            }
            catch (Exception ex)
            {
                SimpleLog.Write($"读取前台程序版本信息失败（pid={pid}）：{ex.Message}");
            }

            return processName.Length > 0 ? processName : null;
        }
        catch (Exception ex)
        {
            SimpleLog.Write($"获取前台程序名称失败（pid={pid}）：{ex.Message}");
            return null;
        }
    }

    private static string? CleanProgramName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string name = raw.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name[..^4].TrimEnd();
        return name.Length > 0 ? name : null;
    }

    /// <summary>Windows 系统组件常把产品名写成笼统的操作系统名，这种不能代表具体程序。</summary>
    private static bool IsGenericSystemName(string name)
    {
        string normalized = name.Replace("®", "").Replace("™", "").Replace("©", "").Trim();
        return normalized.Equals("Microsoft Windows Operating System", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Microsoft Windows", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Windows Operating System", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDesktopClass(string className)
        => className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

    /// <summary>在 ApplicationFrameWindow 的子窗口中找真正应用的进程 PID。</summary>
    private static uint FindHostedAppPid(IntPtr frameHwnd, uint framePid)
    {
        uint hostedPid = 0;
        EnumWindowsProc callback = (child, _) =>
        {
            if (!IsWindowVisible(child)) return true;
            GetWindowThreadProcessId(child, out uint childPid);
            if (childPid != 0 && childPid != framePid)
            {
                hostedPid = childPid;
                return false;
            }
            return true;
        };
        EnumChildWindows(frameHwnd, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return hostedPid;
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        int length = GetClassName(hwnd, sb, sb.Capacity);
        return length > 0 ? sb.ToString(0, length) : string.Empty;
    }

    private static string? GetWindowTitle(IntPtr hwnd)
    {
        int length = GetWindowTextLength(hwnd);
        if (length <= 0) return null;
        var sb = new StringBuilder(length + 2);
        int copied = GetWindowText(hwnd, sb, sb.Capacity);
        if (copied <= 0) return null;
        string title = sb.ToString(0, copied);
        return string.IsNullOrWhiteSpace(title) ? null : title;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
}
