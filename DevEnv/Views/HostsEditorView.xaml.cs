using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DevEnv.Core.LavaEnv.Models;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;

namespace DevEnv.Host.Views;

/// <summary>
/// Hosts 编辑器：文本编辑 / 按条编辑双模式，输入时实时校验；
/// 顶部菜单栏提供保存、重新加载、记事本、环境变量，底部状态条显示保存状态与校验摘要。
/// 宿主绑定 <see cref="Text"/> 读写全文，并处理 <see cref="SaveRequested"/> / <see cref="ReloadRequested"/>。
/// </summary>
public partial class HostsEditorView : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(HostsEditorView),
        new FrameworkPropertyMetadata(
            string.Empty,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnTextChanged));

    public static readonly DependencyProperty CanSaveProperty = DependencyProperty.Register(
        nameof(CanSave),
        typeof(bool),
        typeof(HostsEditorView),
        new PropertyMetadata(true));

    public static readonly DependencyProperty StatusMessageProperty = DependencyProperty.Register(
        nameof(StatusMessage),
        typeof(string),
        typeof(HostsEditorView),
        new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty StatusMessageIsErrorProperty = DependencyProperty.Register(
        nameof(StatusMessageIsError),
        typeof(bool),
        typeof(HostsEditorView),
        new PropertyMetadata(false));

    /// <summary>请求宿主保存（菜单「保存」与 Ctrl+S），由宿主写文件。</summary>
    public static readonly RoutedEvent SaveRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(SaveRequested),
        RoutingStrategy.Bubble,
        typeof(RoutedEventHandler),
        typeof(HostsEditorView));

    /// <summary>请求宿主重新加载（菜单「重新加载」）。</summary>
    public static readonly RoutedEvent ReloadRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(ReloadRequested),
        RoutingStrategy.Bubble,
        typeof(RoutedEventHandler),
        typeof(HostsEditorView));

    private bool _syncing;
    private bool _entryMode;

    public HostsEditorView()
    {
        InitializeComponent();
        Entries = [];
        Entries.CollectionChanged += OnEntriesCollectionChanged;
        Loaded += (_, _) => ValidateAndRender();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>是否允许保存（只读时由宿主绑定为 false）。</summary>
    public bool CanSave
    {
        get => (bool)GetValue(CanSaveProperty);
        set => SetValue(CanSaveProperty, value);
    }

    /// <summary>状态条左侧的保存状态文案，如“已保存”“可写（管理员）”。</summary>
    public string StatusMessage
    {
        get => (string)GetValue(StatusMessageProperty);
        set => SetValue(StatusMessageProperty, value);
    }

    /// <summary>为 true 时状态条文案用错误色显示。</summary>
    public bool StatusMessageIsError
    {
        get => (bool)GetValue(StatusMessageIsErrorProperty);
        set => SetValue(StatusMessageIsErrorProperty, value);
    }

    public event RoutedEventHandler SaveRequested
    {
        add => AddHandler(SaveRequestedEvent, value);
        remove => RemoveHandler(SaveRequestedEvent, value);
    }

    public event RoutedEventHandler ReloadRequested
    {
        add => AddHandler(ReloadRequestedEvent, value);
        remove => RemoveHandler(ReloadRequestedEvent, value);
    }

    public ObservableCollection<HostsEntry> Entries { get; }

    public HostsValidationResult Validation { get; private set; } = HostsFileValidator.Validate(string.Empty);

    /// <summary>保存前调用：若在按条模式，先把表格写回文本。</summary>
    public void CommitPendingEdits()
    {
        if (_entryMode)
            FlushEntriesToText();
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((HostsEditorView)d).OnTextPropertyChanged();

    private void OnTextPropertyChanged()
    {
        if (_syncing)
            return;

        ValidateAndRender();
        if (_entryMode)
            ReloadEntriesFromText();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (CanSave && e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            RaiseSaveRequested();
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private void ValidateAndRender()
    {
        if (StatusText is null || Editor is null)
            return;

        Validation = HostsFileValidator.Validate(Text);
        var issues = Validation.Issues;
        var hasIssues = issues.Count > 0;

        ToggleIssuesButton.Visibility = hasIssues ? Visibility.Visible : Visibility.Collapsed;
        ToggleIssuesButton.Content = $"查看问题 ({issues.Count})";
        IssueList.ItemsSource = issues;

        if (!hasIssues && IssuePopup is not null)
            IssuePopup.IsOpen = false;

        if (string.IsNullOrWhiteSpace(Text))
        {
            StatusText.Text = "空文件";
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            CountText.Text = string.Empty;
        }
        else
        {
            CountText.Text = Validation.EntryCount > 0
                ? $"{Validation.EntryCount} 条有效记录"
                : "无有效记录";

            if (Validation.HasErrors)
            {
                StatusText.Text = Validation.WarningCount > 0
                    ? $"✕ {Validation.ErrorCount} 个错误 · {Validation.WarningCount} 个警告"
                    : $"✕ {Validation.ErrorCount} 个错误";
                StatusText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            }
            else if (Validation.WarningCount > 0)
            {
                StatusText.Text = $"⚠ {Validation.WarningCount} 个警告";
                StatusText.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            }
            else
            {
                StatusText.Text = "✓ 格式正常";
                StatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            }
        }
    }

    private void OnToggleIssuesClick(object sender, RoutedEventArgs e) =>
        IssuePopup.IsOpen = !IssuePopup.IsOpen;

    private void OnIssueSelected(object sender, SelectionChangedEventArgs e)
    {
        if (IssueList.SelectedItem is not HostsValidationIssue issue)
            return;

        IssuePopup.IsOpen = false;

        // 问题定位切回文本模式
        if (_entryMode)
        {
            FlushEntriesToText();
            SetEntryMode(false);
        }

        if (Editor.LineCount <= 0)
            return;

        var lineIndex = Math.Clamp(issue.LineNumber - 1, 0, Editor.LineCount - 1);
        var start = Editor.GetCharacterIndexFromLineIndex(lineIndex);
        if (start < 0)
            return;

        Editor.Focus();
        Editor.Select(start, 0);
        Editor.ScrollToLine(lineIndex);
        Dispatcher.BeginInvoke(new Action(() => IssueList.SelectedItem = null), DispatcherPriority.Background);
    }

    private void SetEntryMode(bool wantEntry)
    {
        if (wantEntry == _entryMode)
            return;

        if (wantEntry)
        {
            ReloadEntriesFromText();
            _entryMode = true;
        }
        else
        {
            FlushEntriesToText();
            _entryMode = false;
        }

        EntryPanel.Visibility = wantEntry ? Visibility.Visible : Visibility.Collapsed;
        Editor.Visibility = wantEntry ? Visibility.Collapsed : Visibility.Visible;

        if (TextViewMenuItem is not null && EntryViewMenuItem is not null)
        {
            TextViewMenuItem.IsChecked = !wantEntry;
            EntryViewMenuItem.IsChecked = wantEntry;
        }
    }

    private void OnTextViewClick(object sender, RoutedEventArgs e) => SetEntryMode(false);

    private void OnEntryViewClick(object sender, RoutedEventArgs e) => SetEntryMode(true);

    private void ReloadEntriesFromText()
    {
        _syncing = true;
        try
        {
            UnsubscribeEntryHandlers();
            Entries.Clear();
            foreach (var entry in HostsDocument.ParseEntries(Text))
            {
                entry.PropertyChanged += OnEntryPropertyChanged;
                Entries.Add(entry);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void FlushEntriesToText()
    {
        _syncing = true;
        try
        {
            Text = HostsDocument.ApplyEntries(Text, Entries.ToList());
        }
        finally
        {
            _syncing = false;
        }

        ValidateAndRender();
    }

    private void OnEntriesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_syncing || !_entryMode)
            return;

        if (e.NewItems is not null)
        {
            foreach (HostsEntry entry in e.NewItems)
                entry.PropertyChanged += OnEntryPropertyChanged;
        }

        if (e.OldItems is not null)
        {
            foreach (HostsEntry entry in e.OldItems)
                entry.PropertyChanged -= OnEntryPropertyChanged;
        }

        FlushEntriesToText();
    }

    private void OnEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncing || !_entryMode)
            return;
        FlushEntriesToText();
    }

    private void UnsubscribeEntryHandlers()
    {
        foreach (var entry in Entries)
            entry.PropertyChanged -= OnEntryPropertyChanged;
    }

    private void OnAddEntryClick(object sender, RoutedEventArgs e)
    {
        if (!_entryMode)
            return;

        var entry = new HostsEntry { Ip = "127.0.0.1", Domain = "example.local", LineNumber = 0 };
        Entries.Add(entry);
        EntryGrid.SelectedItem = entry;
        EntryGrid.ScrollIntoView(entry);
    }

    private void OnRemoveEntryClick(object sender, RoutedEventArgs e)
    {
        if (!_entryMode)
            return;

        var selected = EntryGrid.SelectedItems.Cast<HostsEntry>().ToList();
        if (selected.Count == 0)
            return;

        foreach (var entry in selected)
            Entries.Remove(entry);
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => RaiseSaveRequested();

    private void OnReloadClick(object sender, RoutedEventArgs e) =>
        RaiseEvent(new RoutedEventArgs(ReloadRequestedEvent, this));

    private void RaiseSaveRequested() =>
        RaiseEvent(new RoutedEventArgs(SaveRequestedEvent, this));

    private void OnRevealFileClick(object sender, RoutedEventArgs e) =>
        HostServices.OpenFolder(UtilityService.HostsPath);

    private void OnOpenNotepadClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "notepad.exe",
                Arguments = $"\"{UtilityService.HostsPath}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                Window.GetWindow(this),
                ex.Message,
                "无法打开记事本",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnOpenEnvClick(object sender, RoutedEventArgs e)
    {
        try
        {
            SystemTools.OpenEnvironmentVariables();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                Window.GetWindow(this),
                ex.Message,
                "无法打开环境变量",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
