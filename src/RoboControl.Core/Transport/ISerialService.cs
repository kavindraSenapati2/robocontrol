namespace RoboControl.Core.Transport;

/// <summary>
/// Abstraction over physical COM port and simulated robotic arm serial transports.
/// </summary>
public interface ISerialService : IDisposable
{
    bool IsConnected { get; }

    string? PortName { get; }

    IReadOnlyList<string> GetAvailablePorts();

    Task ConnectAsync(string portName, int baudRate, CancellationToken cancellationToken = default);

    Task DisconnectAsync();

    Task SendLineAsync(string line, CancellationToken cancellationToken = default);

    event Action<string>? LineReceived;

    event Action<string>? Disconnected;
}
