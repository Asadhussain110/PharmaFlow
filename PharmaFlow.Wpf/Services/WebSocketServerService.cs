using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.Messaging;
using Fleck;
using PharmaFlow.Wpf.Messages;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>
    /// Embedded Fleck WebSocket server for the PharmaFlow mobile scanner companion app.
    /// Listens on ws://0.0.0.0:5051. Accepts one connection at a time.
    /// Protocol:
    ///   Phone → Desktop:  "SCAN:[gs1_string]" | "PING"
    ///   Desktop → Phone:  "ACK:[product_name]" | "PONG" | "ERROR:[reason]"
    /// </summary>
    public class WebSocketServerService : IDisposable
    {
        public const int DefaultPort = 5051;

        private WebSocketServer? _server;
        private IWebSocketConnection? _currentClient;
        private readonly object _connectionLock = new object();
        private bool _disposed;

        public bool IsListening { get; private set; }
        public bool IsConnected
        {
            get { lock (_connectionLock) return _currentClient != null && _currentClient.IsAvailable; }
        }
        private string? _connectedClientIp;
        public string? ConnectedClientIp
        {
            get { lock (_connectionLock) return _connectedClientIp; }
            private set { lock (_connectionLock) _connectedClientIp = value; }
        }
        public string? LastError { get; private set; }
        public int Port { get; private set; } = DefaultPort;

        public void Start(int port = DefaultPort)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WebSocketServerService));
            if (IsListening) return;

            Port = port;
            LastError = null;

            TryEnsureFirewallRule(port);

            FleckLog.LogAction = (level, msg, ex) =>
            {
                Debug.WriteLine($"[Fleck {level}] {msg}");
                if (ex != null) Debug.WriteLine($"[Fleck Exception] {ex}");
            };

            try
            {
                // Bind all interfaces so phones on Wi-Fi / hotspot can reach us.
                _server = new WebSocketServer($"ws://0.0.0.0:{port}");
                _server.Start(socket =>
                {
                    socket.OnOpen = () =>
                    {
                        // CRITICAL SECTION: check-assign must be atomic to prevent race condition
                        lock (_connectionLock)
                        {
                            if (_currentClient != null && _currentClient.IsAvailable && !ReferenceEquals(_currentClient, socket))
                            {
                                try { socket.Send("ERROR:Already connected to another device"); } catch { }
                                socket.Close();
                                return;
                            }

                            _currentClient = socket;
                            _connectedClientIp = socket.ConnectionInfo.ClientIpAddress;
                        }
                        Debug.WriteLine($"[WS] Connected: {ConnectedClientIp} at {DateTime.UtcNow:O}");
                        WeakReferenceMessenger.Default.Send(
                            new ConnectionChangedMessage(true, ConnectedClientIp));
                    };

                    socket.OnClose = () =>
                    {
                        bool disconnected;
                        lock (_connectionLock)
                        {
                            disconnected = _currentClient == socket;
                            if (disconnected)
                            {
                                _currentClient = null;
                                _connectedClientIp = null;
                            }
                        }
                        if (disconnected)
                        {
                            Debug.WriteLine($"[WS] Disconnected: {socket.ConnectionInfo.ClientIpAddress} at {DateTime.UtcNow:O}");
                            WeakReferenceMessenger.Default.Send(
                                new ConnectionChangedMessage(false, null));
                        }
                    };

                    socket.OnMessage = message =>
                    {
                        if (string.IsNullOrWhiteSpace(message)) return;

                        if (message == "PING")
                        {
                            try { socket.Send("PONG"); } catch { }
                            return;
                        }

                        if (message.StartsWith("SCAN:", StringComparison.Ordinal))
                        {
                            var gs1 = message[5..];
                            var sourceIp = socket.ConnectionInfo.ClientIpAddress;
                            Debug.WriteLine($"[WS] SCAN received from {sourceIp}: '{gs1}'");
                            WeakReferenceMessenger.Default.Send(
                                new ScanReceivedMessage(gs1, sourceIp));
                        }
                    };

                    socket.OnError = _ =>
                    {
                        bool disconnected;
                        lock (_connectionLock)
                        {
                            disconnected = _currentClient == socket;
                            if (disconnected)
                            {
                                _currentClient = null;
                                _connectedClientIp = null;
                            }
                        }
                        if (disconnected)
                        {
                            Debug.WriteLine($"[WS] Disconnected: {socket.ConnectionInfo.ClientIpAddress} at {DateTime.UtcNow:O}");
                            WeakReferenceMessenger.Default.Send(
                                new ConnectionChangedMessage(false, null));
                        }
                    };
                });

                IsListening = true;
                Debug.WriteLine($"WebSocket server listening on ws://0.0.0.0:{port}");
            }
            catch (Exception ex)
            {
                IsListening = false;
                LastError = ex.Message;
                Debug.WriteLine($"WebSocket startup failed: {ex}");
                throw;
            }
        }

        public void Stop()
        {
            lock (_connectionLock)
            {
                try { _currentClient?.Close(); } catch { }
                _currentClient = null;
                _connectedClientIp = null;
            }
            try { _server?.Dispose(); } catch { }
            _server = null;
            IsListening = false;
        }

        public void Restart(int port = DefaultPort)
        {
            Stop();
            Start(port);
        }

        public void SendAck(string productName)
        {
            try
            {
                lock (_connectionLock)
                {
                    if (_currentClient?.IsAvailable == true)
                        _currentClient.Send($"ACK:{productName}");
                }
            }
            catch { }
        }

        public void SendInvalidScan(string reason)
        {
            try
            {
                lock (_connectionLock)
                {
                    if (_currentClient?.IsAvailable == true)
                        _currentClient.Send($"ERROR:INVALID_SCAN:{reason}");
                }
            }
            catch { }
        }

        /// <summary>
        /// Best LAN IPv4 for pairing QR. Prefers the NIC used for the default route,
        /// then private Wi-Fi/Ethernet addresses (skips APIPA / loopback).
        /// </summary>
        public static string GetLocalIpAddress()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("8.8.8.8", 65530);
                if (socket.LocalEndPoint is IPEndPoint ep && IsUsableLanAddress(ep.Address))
                    return ep.Address.ToString();
            }
            catch { }

            foreach (var ip in GetCandidateLanAddresses())
                return ip;

            return "127.0.0.1";
        }

        /// <summary>All usable LAN IPv4 addresses (for Settings diagnostics).</summary>
        public static IReadOnlyList<string> GetCandidateLanAddresses()
        {
            var results = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback
                        or NetworkInterfaceType.Tunnel)
                        continue;

                    var props = ni.GetIPProperties();
                    foreach (var uni in props.UnicastAddresses)
                    {
                        if (uni.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (!IsUsableLanAddress(uni.Address)) continue;
                        var s = uni.Address.ToString();
                        if (!results.Contains(s))
                            results.Add(s);
                    }
                }
            }
            catch { }

            // Prefer 192.168.* then 10.* then 172.16-31.*
            return results
                .OrderBy(a => a.StartsWith("192.168.") ? 0 : a.StartsWith("10.") ? 1 : 2)
                .ThenBy(a => a)
                .ToList();
        }

        private static bool IsUsableLanAddress(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return false;
            var bytes = address.GetAddressBytes();
            if (bytes.Length != 4) return false;

            // Skip APIPA 169.254.x.x
            if (bytes[0] == 169 && bytes[1] == 254) return false;

            // Private ranges: 10/8, 172.16/12, 192.168/16
            if (bytes[0] == 10) return true;
            if (bytes[0] == 192 && bytes[1] == 168) return true;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;

            return false;
        }

        private static void TryEnsureFirewallRule(int port)
        {
            try
            {
                var name = "PharmaFlow Scanner WebSocket";
                var psi = new ProcessStartInfo
                {
                    FileName = "netsh",
                    Arguments = $"advfirewall firewall show rule name=\"{name}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var check = Process.Start(psi))
                {
                    var output = check?.StandardOutput.ReadToEnd() ?? "";
                    check?.WaitForExit(3000);
                    if (output.Contains(name, StringComparison.OrdinalIgnoreCase)
                        && !output.Contains("No rules match", StringComparison.OrdinalIgnoreCase))
                        return;
                }

                psi = new ProcessStartInfo
                {
                    FileName = "netsh",
                    Arguments =
                        $"advfirewall firewall add rule name=\"{name}\" dir=in action=allow protocol=TCP localport={port} profile=any",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var add = Process.Start(psi);
                add?.WaitForExit(5000);
            }
            catch
            {
                // Firewall changes often need elevation — non-fatal.
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
