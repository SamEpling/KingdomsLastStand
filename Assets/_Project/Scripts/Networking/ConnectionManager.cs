using System.Net;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;


public class ConnectionManager : MonoBehaviour
{
    public static ConnectionManager Instance { get; private set; }

    public string PlayerName = "Player";
    public string JoinAddress = "127.0.0.1";
    public string Port = "7777";
    public string Status = "";

    NetworkManager NM => NetworkManager.Singleton;

    public bool IsActive => NM != null && (NM.IsServer || NM.IsClient);

    void Awake()
    {
        Instance = this;
        PlayerName = "Player" + Random.Range(100, 1000);
    }

    void Start()
    {
        if (NM == null) { Debug.LogError("No NetworkManager found in the scene."); return; }
        NM.OnClientDisconnectCallback += OnClientDisconnect;
        NM.OnTransportFailure += OnTransportFailure;
    }

    void OnDestroy()
    {
        if (NM == null) return;
        NM.OnClientDisconnectCallback -= OnClientDisconnect;
        NM.OnTransportFailure -= OnTransportFailure;
    }

    public void Host()
    {
        if (!TryGetPort(out ushort port)) return;
        var transport = NM.GetComponent<UnityTransport>();
        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
        Status = NM.StartHost() ? "" : "Could not host. Is the port already in use?";
    }

    public void Join()
    {
        if (!TryGetPort(out ushort port)) return;
        string ip = string.IsNullOrWhiteSpace(JoinAddress) ? "127.0.0.1" : JoinAddress.Trim();
        var transport = NM.GetComponent<UnityTransport>();
        transport.SetConnectionData(ip, port);
        Status = NM.StartClient() ? "Connecting..." : "Could not start the client.";
    }

    public void Leave()
    {
        if (NM != null && IsActive) NM.Shutdown();
        Status = "You left the room.";
    }

    bool TryGetPort(out ushort port)
    {
        if (ushort.TryParse(Port, out port)) return true;
        Status = "Port must be a number (e.g. 7777).";
        return false;
    }

    void OnClientDisconnect(ulong clientId)
    {
        if (NM.IsServer) return;
        string reason = NM.DisconnectReason;
        Status = string.IsNullOrEmpty(reason)
            ? "Disconnected (the host left or could not be reached)."
            : "Disconnected: " + reason;
    }

    void OnTransportFailure() { Status = "Network transport failure."; }

    public static string LocalIPv4()
    {
        try
        {
            foreach (var a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                    return a.ToString();
        }
        catch {  }
        return "127.0.0.1";
    }
}
