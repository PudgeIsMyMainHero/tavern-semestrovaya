using System.Net.Sockets;
using taverna_logic;
using taverna_net;
using XProtocol;

namespace taverna_ui;

public class GameClient
{
    private TcpClient? tcp;
    private NetworkStream? stream;
    private readonly SemaphoreSlim sendLock = new(1, 1);

    public ClientState State { get; private set; } = new();     // последнее состояние игры
    public bool GameStarted { get; private set; }
    public List<(string Name, CharacterType Character)> Lobby { get; private set; } = new();

    public event Action<ClientState>? StateChanged;
    public event Action? LobbyChanged;
    public event Action<ErrorCode, string>? ErrorReceived;
    public event Action? Disconnected;

    public bool IsConnected => tcp is { Connected: true };

    public async Task ConnectAsync(string host, int port)
    {
        tcp = new TcpClient();
        await tcp.ConnectAsync(host, port);
        stream = tcp.GetStream();
        _ = Task.Run(ReceiveAsync);
    }

    public Task JoinAsync(string name, CharacterType character) => SendAsync(Packets.Join(name, character));

    public async Task SendAsync(XPacket packet)
    {
        await sendLock.WaitAsync();
        try { await Wire.WriteAsync(stream!, packet); }
        finally { sendLock.Release(); }
    }


    private async Task ReceiveAsync()
    {
        try
        {
            while (true)
            {
                var packet = await Wire.ReadAsync(stream!);
                if (packet == null) break;

                switch (XPacketTypeManager.GetTypeFromPacket(packet))
                {
                    case XPacketType.Lobby:
                        var lobby = Packets.ParseLobby(packet);
                        GameStarted = lobby.Started;
                        Lobby = lobby.Players;
                        LobbyChanged?.Invoke();
                        break;

                    case XPacketType.State:
                        State = ClientState.Parse(packet);
                        StateChanged?.Invoke(State);
                        break;

                    case XPacketType.Error:
                        var (code, text) = Packets.ParseError(packet);
                        ErrorReceived?.Invoke(code, text);
                        break;
                }
            }
        }
        catch (Exception e)
        {
            ErrorReceived?.Invoke(ErrorCode.BadPacket, $"Не удалось разобрать пакет сервера: {e.Message}. Перезапустите сервер и клиент.");
        }

        Disconnected?.Invoke();
    }
}