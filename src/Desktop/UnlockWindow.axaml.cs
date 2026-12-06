using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Crypto;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Desktop;

/// <summary>Asks for a passphrase or key file and unlocks a LUKS volume; enforces the brute-force delay visibly.</summary>
public partial class UnlockWindow : Window
{
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#C62828"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#6B7280"));
    private readonly VolumeNode? _volume;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly CancellationTokenSource _cts = new();
    private DateTime _lockedUntil = DateTime.MinValue;
    private string? _lockReason;
    private string? _keyfile;
    private bool _working;

    public UnlockWindow()
    {
        InitializeComponent();
    }

    internal UnlockWindow(VolumeNode volume) : this()
    {
        _volume = volume;
        VolumeText.Text = volume.Title;
        DetailsText.Text = Loc.T("unlock.encryption", volume.EncryptionDetails ?? "?")
            + (volume.IsBitLocker ? "\n" + Loc.T("unlock.bitlockerHint") : "");
        _timer.Tick += (_, _) => UpdateLock();
        Opened += (_, _) =>
        {
            PasswordBox.Focus();
            var left = UnlockGuard.Remaining(UnlockGuard.KeyFor(volume.Session.SourcePath, volume.Identity));
            if (left > TimeSpan.Zero)
            {
                StartLock(left, null);
            }
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _cts.Cancel();
        };
    }

    /// <summary>Volumes found inside the unlocked volume.</summary>
    public IReadOnlyList<VolumeNode> Result { get; private set; } = [];

    private bool HasSecret => _keyfile != null || !string.IsNullOrEmpty(PasswordBox.Text);

    private void PasswordBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (!string.IsNullOrEmpty(PasswordBox.Text) && _keyfile != null)
        {
            _keyfile = null;
            KeyfileText.Text = "";
        }

        UpdateButtons();
    }

    private async void Keyfile_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Loc.T("unlock.keyfile").TrimEnd('…') });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            _keyfile = path;
            KeyfileText.Text = Loc.T("unlock.keyfileChosen", Path.GetFileName(path));
            PasswordBox.Text = "";
            UpdateButtons();
        }
    }

    private async void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (!OkButton.IsEnabled || _volume == null)
        {
            return;
        }

        byte[] secret;
        try
        {
            secret = _keyfile != null ? await File.ReadAllBytesAsync(_keyfile) : Encoding.UTF8.GetBytes(PasswordBox.Text ?? "");
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
            return;
        }

        _working = true;
        UpdateButtons();
        Busy.IsVisible = true;
        ShowStatus(Loc.T("unlock.working"), false);
        try
        {
            var volume = _volume;
            Result = await Task.Run(() => volume.Session.Unlock(volume, secret, _cts.Token));
            Close(true);
        }
        catch (WrongKeyException ex)
        {
            PasswordBox.Text = "";
            StartLock(ex.Delay, Loc.T("unlock.wrong", ex.Failures));
        }
        catch (UnlockThrottledException ex)
        {
            StartLock(ex.Remaining, null);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ShowStatus(Loc.T("unlock.failed", ex.Message), true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
            _working = false;
            Busy.IsVisible = false;
            UpdateButtons();
        }
    }

    private void StartLock(TimeSpan delay, string? reason)
    {
        _lockedUntil = DateTime.UtcNow + delay;
        _lockReason = reason;
        UpdateLock();
        _timer.Start();
    }

    private void UpdateLock()
    {
        var left = _lockedUntil - DateTime.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            _timer.Stop();
            if (_lockReason != null)
            {
                ShowStatus(_lockReason, true);
            }
            else
            {
                StatusText.IsVisible = false;
            }

            UpdateButtons();
            PasswordBox.Focus();
            return;
        }

        var wait = Loc.T("unlock.wait", (int)Math.Ceiling(left.TotalSeconds));
        ShowStatus(_lockReason != null ? _lockReason + "\n" + wait : wait, true);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var locked = DateTime.UtcNow < _lockedUntil;
        OkButton.IsEnabled = !_working && !locked && HasSecret;
        PasswordBox.IsEnabled = !_working;
        KeyfileButton.IsEnabled = !_working;
    }

    private void ShowStatus(string text, bool error)
    {
        StatusText.Text = text;
        StatusText.Foreground = error ? ErrorBrush : MutedBrush;
        StatusText.IsVisible = true;
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        Close(false);
    }
}
