using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using VirtualDiskInspector.Core;
using VirtualDiskInspector.Core.Crypto;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.App;

/// <summary>Asks for a passphrase or key file and unlocks a LUKS volume; enforces the brute-force delay visibly.</summary>
public partial class UnlockWindow : Window
{
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
    private readonly VolumeNode _volume;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly CancellationTokenSource _cts = new();
    private DateTime _lockedUntil = DateTime.MinValue;
    private string? _keyfile;
    private bool _working;

    internal UnlockWindow(VolumeNode volume)
    {
        InitializeComponent();
        _volume = volume;
        VolumeText.Text = volume.Title;
        DetailsText.Text = Loc.T("unlock.encryption", volume.EncryptionDetails ?? "?")
            + (volume.IsBitLocker ? "\n" + Loc.T("unlock.bitlockerHint") : "");
        _timer.Tick += (_, _) => UpdateLock();
        Loaded += (_, _) =>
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

    /// <summary>Volumes found inside the unlocked volume (set when DialogResult is true).</summary>
    public IReadOnlyList<VolumeNode> Result { get; private set; } = [];

    private bool HasSecret => _keyfile != null || PasswordBox.SecurePassword.Length > 0;

    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (PasswordBox.SecurePassword.Length > 0 && _keyfile != null)
        {
            _keyfile = null;
            KeyfileText.Text = "";
        }

        UpdateButtons();
    }

    private void Keyfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Loc.T("unlock.keyfile").TrimEnd('…') };
        if (dlg.ShowDialog(this) == true)
        {
            _keyfile = dlg.FileName;
            KeyfileText.Text = Loc.T("unlock.keyfileChosen", Path.GetFileName(dlg.FileName));
            PasswordBox.Clear();
            UpdateButtons();
        }
    }

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!OkButton.IsEnabled)
        {
            return;
        }

        byte[] secret;
        try
        {
            secret = _keyfile != null ? await File.ReadAllBytesAsync(_keyfile) : Encoding.UTF8.GetBytes(PasswordBox.Password);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
            return;
        }

        _working = true;
        UpdateButtons();
        Busy.Visibility = Visibility.Visible;
        ShowStatus(Loc.T("unlock.working"), false);
        try
        {
            var session = _volume.Session;
            Result = await Task.Run(() => session.Unlock(_volume, secret, _cts.Token));
            DialogResult = true;
        }
        catch (WrongKeyException ex)
        {
            PasswordBox.Clear();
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
            Busy.Visibility = Visibility.Collapsed;
            if (IsLoaded)
            {
                UpdateButtons();
            }
        }
    }

    private void StartLock(TimeSpan delay, string? reason)
    {
        _lockedUntil = DateTime.UtcNow + delay;
        _lockReason = reason;
        UpdateLock();
        _timer.Start();
    }

    private string? _lockReason;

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
                StatusText.Visibility = Visibility.Collapsed;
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
        StatusText.Foreground = error ? ErrorBrush : (Brush)FindResource("MutedBrush");
        StatusText.Visibility = Visibility.Visible;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        DialogResult = false;
    }
}
