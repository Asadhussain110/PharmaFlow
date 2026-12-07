namespace PharmaFlow.Wpf.Services
{
    public interface IWebSocketServerService
    {
        bool IsListening { get; }
        bool IsConnected { get; }
        string? ConnectedClientIp { get; }
        string? LastError { get; }

        void Start(int port = 5051);
        void Stop();
        void Restart(int port = 5051);
        void SendAck(string productName);
        void SendInvalidScan(string reason);
    }
}
