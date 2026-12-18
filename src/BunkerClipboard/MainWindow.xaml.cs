using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace BunkerClipboard;

public partial class MainWindow : Window
{
    private const int HotKeyId = 0xB001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkKeyV = 0x56;
    private const uint WmHotkey = 0x0312;
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "BunkerClipboard";

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly ClipboardStore _store = new();
    private readonly DispatcherTimer _timer;
    private WinForms.NotifyIcon? _trayIcon;
    private HwndSource? _hwndSource;
    private string _lastClipboardText = "";
    private bool _hotkeyRegistered;
    private bool _isExiting;
    private bool _loadingAutoStart;

    public MainWindow()
    {
        InitializeComponent();
        SetupTray();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _timer.Tick += (_, _) => PollClipboard();
        _timer.Start();

        Loaded += (_, _) =>
        {
            RefreshList();
            SyncAutoStart();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            if (_hotkeyRegistered && _hwndSource != null)
            {
                UnregisterHotKey(_hwndSource.Handle, HotKeyId);
                _hotkeyRegistered = false;
            }
            _hwndSource?.RemoveHook(WndProc);
            _trayIcon?.Dispose();
            _trayIcon = null;
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwndSource = (HwndSource)PresentationSource.FromVisual(this);
        if (_hwndSource != null)
        {
            _hwndSource.AddHook(WndProc);
            _hotkeyRegistered = RegisterHotKey(_hwndSource.Handle, HotKeyId, ModControl | ModShift, VkKeyV);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotKeyId)
        {
            ShowFromTray();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void SetupTray()
    {
        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = Drawing.SystemIcons.Application,
            Text = "Bunker Clipboard",
            Visible = true
        };
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => Dispatcher.Invoke(ShowFromTray));
        menu.Items.Add("Очистить всё", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _store.ClearAll();
            RefreshList();
            StatusText.Text = "История очищена";
        }));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => Dispatcher.Invoke(ExitApplication));
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        SearchBox.Focus();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        _timer.Stop();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        System.Windows.Application.Current.Shutdown();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isExiting) return;
        e.Cancel = true;
        Hide();
    }

    private void PollClipboard()
    {
        if (CaptureCheckBox.IsChecked != true) return;
        try
        {
            if (!System.Windows.Clipboard.ContainsText()) return;
            var text = System.Windows.Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text) || text == _lastClipboardText) return;
            _lastClipboardText = text;
            var added = _store.Add(text);
            if (added != null)
            {
                RefreshList(added.Id);
            }
        }
        catch (COMException)
        {
            // Another application briefly holds the clipboard.
        }
        catch
        {
            // Ignore transient clipboard read errors.
        }
    }

    private void RefreshList(string? selectId = null)
    {
        var selectedId = selectId ?? (HistoryList.SelectedItem as ClipboardEntry)?.Id;
        var query = SearchBox.Text.Trim();
        var items = _store.Entries
            .Where(entry => query.Length == 0 || entry.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(entry => entry.Pinned ? 0 : 1)
            .ThenByDescending(entry => entry.CreatedAt)
            .ToList();

        HistoryList.ItemsSource = items;
        if (selectedId != null)
        {
            var selected = items.FirstOrDefault(entry => entry.Id == selectedId);
            if (selected != null)
            {
                HistoryList.SelectedItem = selected;
                HistoryList.ScrollIntoView(selected);
            }
        }
        UpdateButtons();
        StatusText.Text = $"Записей: {items.Count}";
    }

    private void UpdateButtons()
    {
        var selected = HistoryList.SelectedItem as ClipboardEntry;
        CopyButton.IsEnabled = selected != null;
        PinButton.IsEnabled = selected != null;
        DeleteButton.IsEnabled = selected != null;
        PinButton.Content = selected?.Pinned == true ? "ОТКРЕПИТЬ" : "ЗАКРЕПИТЬ";
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) RefreshList();
    }

    private void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateButtons();
    }

    private void CopySelected()
    {
        if (HistoryList.SelectedItem is not ClipboardEntry entry) return;
        try
        {
            _lastClipboardText = entry.Text;
            System.Windows.Clipboard.SetText(entry.Text);
            StatusText.Text = "Скопировано";
        }
        catch
        {
            StatusText.Text = "Не удалось скопировать";
        }
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        CopySelected();
    }

    private void HistoryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        CopySelected();
    }

    private void PinButton_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not ClipboardEntry entry) return;
        _store.TogglePin(entry);
        RefreshList(entry.Id);
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not ClipboardEntry entry) return;
        _store.Remove(entry);
        RefreshList();
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        if (_store.Entries.Count == 0) return;
        var result = System.Windows.MessageBox.Show(
            "Удалить всю историю буфера обмена?",
            "Bunker Clipboard",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question
        );
        if (result != MessageBoxResult.Yes) return;
        _store.ClearAll();
        RefreshList();
        StatusText.Text = "История очищена";
    }

    private void SyncAutoStart()
    {
        _loadingAutoStart = true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
            var value = key?.GetValue(RunValueName) as string;
            AutoStartCheckBox.IsChecked = !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            AutoStartCheckBox.IsChecked = false;
        }
        finally
        {
            _loadingAutoStart = false;
        }
    }

    private void AutoStartCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingAutoStart || !IsLoaded) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (AutoStartCheckBox.IsChecked == true)
            {
                var path = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(path))
                {
                    key.SetValue(RunValueName, $"\"{path}\"");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, false);
            }
        }
        catch
        {
            StatusText.Text = "Не удалось изменить автозапуск";
        }
    }
}
