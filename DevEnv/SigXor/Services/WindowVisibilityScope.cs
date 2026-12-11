using System.Windows;
using DevEnv.Host.SigXor.Views;

namespace DevEnv.Host.SigXor.Services;

public sealed class WindowVisibilityScope : IDisposable
{
    private readonly List<Window> _hidden = [];

    public int HiddenCount => _hidden.Count;

    public static WindowVisibilityScope HideOwnedWindows()
    {
        var scope = new WindowVisibilityScope();
        foreach (Window window in Application.Current.Windows)
        {
            if (!window.IsVisible) continue;
            // 截图前隐藏会挡住画面的模块窗口；宿主设置与工具页已在主 WebView 内，
            // 不再有独立设置窗需要处理。
            if (window is not (ShellPreviewWindow or UpdateWindow))
                continue;

            try
            {
                window.Hide();
                scope._hidden.Add(window);
            }
            catch
            {
            }
        }
        return scope;
    }

    public void Restore()
    {
        foreach (Window window in _hidden)
        {
            try
            {
                window.Show();
            }
            catch
            {
            }
        }
        _hidden.Clear();
    }

    public void Dispose() => Restore();
}
