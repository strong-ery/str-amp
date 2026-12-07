using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QRCoder;
using Stramp.App.Services;
using Stramp.Core.Settings;
using Stramp.Remote;

namespace Stramp.App.ViewModels;

/// <summary>Backs the Phone remote section of Settings: turning the remote on and off, and pairing phones.</summary>
/// <remarks>
/// <see cref="IsEnabled"/> is saved as it changes and starts or stops the server straight away. A port
/// that cannot be opened, or a PC with no network address, becomes a message in <see cref="StatusText"/>
/// rather than an error; otherwise it counts the connected phones. The pairing token is made the first
/// time the remote is turned on and kept in settings, so a paired phone stays paired across restarts
/// until <see cref="ResetPairingCommand"/> makes a new one, which also drops every connected phone.
/// <see cref="ConnectUrl"/> and <see cref="QrCode"/> carry the token in the link's fragment and are
/// rebuilt whenever the remote starts or the pairing is reset. Anything the server fails to answer or push
/// is handed to the status callback as a message, since it happens outside the Settings panel.
/// </remarks>
public partial class PhoneRemoteViewModel : ViewModelBase, IDisposable
{
    private const int QrPixelsPerModule = 6;

    private readonly AppSettings _settings;
    private readonly RemoteControlHost _host;
    private readonly Action<string> _showStatus;

    // Why phones can't reach the remote right now, shown instead of the phone count.
    private string? _problem;

    public PhoneRemoteViewModel(AppSettings settings, RemoteControlHost host, Action<string> showStatus)
    {
        _settings = settings;
        _host = host;
        _showStatus = showStatus;
        _host.ClientsChanged += UpdateStatus;
        _host.Failed += OnFailed;
        IsEnabled = settings.PhoneRemoteEnabled;
    }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial string ConnectUrl { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLink))]
    public partial Bitmap? QrCode { get; set; }

    public bool HasLink => QrCode is not null;

    partial void OnIsEnabledChanged(bool value)
    {
        _settings.PhoneRemoteEnabled = value;
        SettingsService.Save(_settings);
        Apply();
    }

    [RelayCommand]
    private void ResetPairing()
    {
        _settings.PhoneRemoteToken = RemoteToken.Create();
        SettingsService.Save(_settings);
        _host.DisconnectAll();
        ShowLink();
        UpdateStatus();
    }

    private void Apply()
    {
        _problem = null;
        if (!IsEnabled)
        {
            _host.Stop();
            SetQrCode(null);
            ConnectUrl = "";
            UpdateStatus();
            return;
        }

        if (string.IsNullOrEmpty(_settings.PhoneRemoteToken))
        {
            _settings.PhoneRemoteToken = RemoteToken.Create();
            SettingsService.Save(_settings);
        }

        try
        {
            _host.Start(_settings.PhoneRemotePort, () => _settings.PhoneRemoteToken!);
            ShowLink();
        }
        catch (RemoteServerException ex)
        {
            _problem = ex.Message;
            SetQrCode(null);
            ConnectUrl = "";
        }

        UpdateStatus();
    }

    private void ShowLink()
    {
        var address = RemoteAddresses.FindLanAddresses().FirstOrDefault();
        if (address is null)
        {
            _problem = "This PC isn't connected to a network. Connect it to Wi-Fi or Ethernet, then turn the remote off and on again.";
            SetQrCode(null);
            ConnectUrl = "";
            return;
        }

        ConnectUrl = $"http://{address}:{_settings.PhoneRemotePort}/#k={_settings.PhoneRemoteToken}";
        SetQrCode(RenderQrCode(ConnectUrl));
    }

    private void OnFailed(Exception ex) =>
        _showStatus($"The phone remote couldn't answer a phone: {ex.Message}");

    private void UpdateStatus() => StatusText = !IsEnabled ? "" : _problem ?? _host.ClientCount switch
    {
        0 => "Waiting for a phone. Scan the code with your phone's camera.",
        1 => "1 phone connected.",
        var count => $"{count} phones connected.",
    };

    private void SetQrCode(Bitmap? code)
    {
        var previous = QrCode;
        QrCode = code;
        previous?.Dispose();
    }

    private static Bitmap RenderQrCode(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(QrPixelsPerModule);
        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }

    public void Dispose()
    {
        _host.ClientsChanged -= UpdateStatus;
        _host.Failed -= OnFailed;
        _host.Dispose();
        SetQrCode(null);
    }
}
