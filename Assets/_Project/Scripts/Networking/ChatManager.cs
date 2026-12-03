using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;


public class ChatManager : NetworkBehaviour
{
    public static ChatManager Instance { get; private set; }

    public const int MaxMessageLength = 100;
    const int MaxLogLines = 60;
    const float MinSecondsBetweenMessages = 0.4f;

    public readonly List<string> Log = new List<string>();
    readonly Dictionary<ulong, float> lastMessageTime = new Dictionary<ulong, float>();

    void Awake() { Instance = this; }

    public override void OnNetworkSpawn()
    {
        Log.Clear();
        lastMessageTime.Clear();
    }

    public void Send(string text)
    {
        if (!IsSpawned || string.IsNullOrWhiteSpace(text)) return;
        text = text.Trim();
        if (text.Length > MaxMessageLength) text = text.Substring(0, MaxMessageLength);
        SendChatRpc(text);
    }

    [Rpc(SendTo.Server)]
    void SendChatRpc(string text, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;

        if (lastMessageTime.TryGetValue(sender, out float last) && Time.unscaledTime - last < MinSecondsBetweenMessages) return;
        lastMessageTime[sender] = Time.unscaledTime;

        text = Clean(text);
        if (text.Length == 0) return;

        string from = MatchManager.Instance != null ? MatchManager.Instance.NameOf(sender) : "Player";
        BroadcastRpc(from, text);
    }

    public void ServerSystemMessage(string text)
    {
        if (!IsServer || !IsSpawned) return;
        BroadcastRpc("", Clean(text));
    }

    [Rpc(SendTo.ClientsAndHost)]
    void BroadcastRpc(string from, string text)
    {
        Log.Add(string.IsNullOrEmpty(from) ? $"<color=#FFD966>* {text}</color>" : $"<b>{from}:</b> {text}");
        if (Log.Count > MaxLogLines) Log.RemoveAt(0);
    }

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", " ").Trim();
        return s.Length > MaxMessageLength ? s.Substring(0, MaxMessageLength) : s;
    }
}
