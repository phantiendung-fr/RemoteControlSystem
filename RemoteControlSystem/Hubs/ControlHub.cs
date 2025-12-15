using Microsoft.AspNetCore.SignalR;
using System.Collections.Concurrent;

namespace RemoteControl.Server.Hubs
{
    public class ControlHub : Hub
    {
        private static readonly ConcurrentDictionary<string, AgentInfo> _connectedAgents = new();
        private readonly ILogger<ControlHub> _logger;

        public ControlHub(ILogger<ControlHub> logger)
        {
            _logger = logger;
        }

        public override async Task OnConnectedAsync()
        {
            var connectionId = Context.ConnectionId;

            // Lấy thông tin từ query string (Agent gửi khi kết nối)
            var httpContext = Context.GetHttpContext();
            var machineName = httpContext?.Request.Query["machineName"].ToString()
                            ?? "Unknown-Machine";
            var userName = httpContext?.Request.Query["userName"].ToString()
                         ?? "Unknown-User";

            var agentInfo = new AgentInfo
            {
                ConnectionId = connectionId,
                MachineName = machineName,
                UserName = userName,
                ConnectedAt = DateTime.Now,
                LastSeen = DateTime.Now
            };

            _connectedAgents[connectionId] = agentInfo;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Agent connected: {machineName} ({userName})");

            await Clients.Caller.SendAsync("ConnectedSuccessfully", connectionId);
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var connectionId = Context.ConnectionId;

            if (_connectedAgents.TryRemove(connectionId, out var agentInfo))
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Agent disconnected: {agentInfo.MachineName}");
            }

            await base.OnDisconnectedAsync(exception);
        }

        // ========== CÁC PHƯƠNG THỨC CHO AGENT GỌI ==========

        // **SỬA LỖI: Chỉ nhận 1 tham số (string message)**
        public async Task ReceiveLog(string message)
        {
            var connectionId = Context.ConnectionId;

            if (_connectedAgents.TryGetValue(connectionId, out var agentInfo))
            {
                var formattedMessage = $"[{DateTime.Now:HH:mm:ss}] [{agentInfo.MachineName}] {message}";
                Console.WriteLine(formattedMessage);

                // Gửi log đến tất cả clients (bao gồm cả Dashboard)
                await Clients.All.SendAsync("ReceiveLog", formattedMessage);
            }
        }

        public async Task ReceiveScreenshot(string base64Image)
        {
            var connectionId = Context.ConnectionId;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Screenshot received from {connectionId}");

            // Gửi ảnh đến tất cả clients (Dashboard)
            await Clients.All.SendAsync("ReceiveScreenshot", base64Image);
        }

        public async Task ReceiveWebcam(string base64Frame)
        {
            var connectionId = Context.ConnectionId;

            // Gửi frame webcam đến tất cả clients
            await Clients.All.SendAsync("ReceiveWebcam", base64Frame);
        }

        public async Task ReceiveKey(string key)
        {
            // Gửi phím đến tất cả clients
            await Clients.All.SendAsync("ReceiveKey", key);
        }

        public async Task ReceiveProcesses(object processes)
        {
            var connectionId = Context.ConnectionId;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Processes received from {connectionId}");

            // Gửi danh sách processes đến caller (Dashboard đã yêu cầu)
            await Clients.Caller.SendAsync("ReceiveProcesses", processes);
        }

        public async Task ReceiveSystemInfo(object systemInfo)
        {
            var connectionId = Context.ConnectionId;

            // Gửi thông tin hệ thống đến caller
            await Clients.Caller.SendAsync("ReceiveSystemInfo", systemInfo);
        }

        // ========== CÁC PHƯƠNG THỨC CHO DASHBOARD GỌI ==========

        public async Task SendCommandToAgent(string command)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Command to all agents: {command}");
            await Clients.All.SendAsync(command);
        }

        public async Task SendCommandToAgentWithString(string command, string data)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Command: {command} -> {data}");
            await Clients.All.SendAsync(command, data);
        }

        public async Task SendCommandToAgentWithInt(string command, int data)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Command: {command} -> {data}");
            await Clients.All.SendAsync(command, data);
        }

        // Gửi lệnh đến agent cụ thể
        public async Task SendToSpecificAgent(string connectionId, string command, object? data = null)
        {
            if (data == null)
                await Clients.Client(connectionId).SendAsync(command);
            else
                await Clients.Client(connectionId).SendAsync(command, data);

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Command to {connectionId}: {command}");
        }

        // Lấy danh sách agents
        public List<AgentInfo> GetConnectedAgents()
        {
            return _connectedAgents.Values.ToList();
        }

        // Ping - Pong
        public async Task Ping()
        {
            await Clients.Caller.SendAsync("Pong", DateTime.Now);
        }

        // Agent gửi thông tin đăng ký
        public async Task RegisterAgent(string machineName, string userName)
        {
            var connectionId = Context.ConnectionId;
            var agentInfo = new AgentInfo
            {
                ConnectionId = connectionId,
                MachineName = machineName,
                UserName = userName,
                ConnectedAt = DateTime.Now,
                LastSeen = DateTime.Now
            };

            _connectedAgents[connectionId] = agentInfo;

            await Clients.All.SendAsync("AgentRegistered", agentInfo);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Agent registered: {machineName} ({userName})");
        }
    }

    public class AgentInfo
    {
        public string ConnectionId { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public DateTime ConnectedAt { get; set; }
        public DateTime LastSeen { get; set; }
    }
}