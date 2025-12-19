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

        public async Task ReceiveLog(string message)
        {
            var connectionId = Context.ConnectionId;

            if (_connectedAgents.TryGetValue(connectionId, out var agentInfo))
            {
                var formattedMessage = $"[{DateTime.Now:HH:mm:ss}] [{agentInfo.MachineName}] {message}";
                Console.WriteLine(formattedMessage);

                await Clients.All.SendAsync("ReceiveLog", formattedMessage);
            }
        }

        public async Task ReceiveScreenshot(string base64Image)
        {
            var connectionId = Context.ConnectionId;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Screenshot received from {connectionId}");

            await Clients.All.SendAsync("ReceiveScreenshot", base64Image);
        }

        public async Task ReceiveWebcam(string base64Frame)
        {
            await Clients.All.SendAsync("ReceiveWebcam", base64Frame);
        }

        public async Task ReceiveKey(string key)
        {
            await Clients.All.SendAsync("ReceiveKey", key);
        }

        // QUAN TRỌNG: Sửa lại để nhận object thay vì List<ProcessInfo>
        public async Task ReceiveProcesses(object processes)
        {
            var connectionId = Context.ConnectionId;

            // Debug log
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] ReceiveProcesses called from {connectionId}");
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Processes type: {processes.GetType().Name}");

            try
            {
                // Gửi dữ liệu về dashboard
                await Clients.All.SendAsync("ReceiveProcesses", processes);
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Sent processes to all clients");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Error sending processes: {ex.Message}");
            }
        }

        public async Task ReceiveSystemInfo(object systemInfo)
        {
            await Clients.All.SendAsync("ReceiveSystemInfo", systemInfo);
        }

        // ========== CÁC PHƯƠNG THỨC CHO DASHBOARD GỌI ==========

        public async Task GetProcesses()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling GetProcesses");
            await Clients.All.SendAsync("GetProcesses");
        }

        public async Task KillProcess(int pid)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling KillProcess for PID: {pid}");
            await Clients.All.SendAsync("KillProcess", pid);
        }

        public async Task StartWebcam()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling StartWebcam");
            await Clients.All.SendAsync("StartWebcam");
        }

        public async Task StopWebcam()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling StopWebcam");
            await Clients.All.SendAsync("StopWebcam");
        }

        public async Task StartKeylogger()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling StartKeylogger");
            await Clients.All.SendAsync("StartKeylogger");
        }

        public async Task StopKeylogger()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling StopKeylogger");
            await Clients.All.SendAsync("StopKeylogger");
        }

        public async Task RequestScreenshot()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling RequestScreenshot");
            await Clients.All.SendAsync("RequestScreenshot");
        }

        public async Task Shutdown()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling Shutdown");
            await Clients.All.SendAsync("Shutdown");
        }

        public async Task Restart()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling Restart");
            await Clients.All.SendAsync("Restart");
        }

        public async Task StartApplication(string appPath)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling StartApplication: {appPath}");
            await Clients.All.SendAsync("StartApplication", appPath);
        }

        public async Task SetRegistry(string root, string path, string key, string value)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling SetRegistry: {root}\\{path}\\{key} = {value}");
            await Clients.All.SendAsync("SetRegistry", root, path, key, value);
        }

        public async Task GetSystemInfo()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling GetSystemInfo");
            await Clients.All.SendAsync("GetSystemInfo");
        }

        public async Task ExitAgent()
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Dashboard calling ExitAgent");
            await Clients.All.SendAsync("ExitAgent");
        }

        // ========== CÁC PHƯƠNG THỨC TỔNG QUÁT ==========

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