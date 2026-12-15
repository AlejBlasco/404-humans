namespace RepoAuditor.Cli.Tools;

/// <summary>
/// The source of the proxy that the restore goes through. It runs inside the SDK image as a file-based
/// program, so that no second image is needed and the same digest pins it. It tunnels CONNECT requests to
/// port 443 of the allowed hosts and refuses everything else.
/// </summary>
public static class PackageProxy
{
    public const int Port = 8888;

    public const string FileName = "Proxy.cs";

    public const string Source = """
        using System.Net;
        using System.Net.Sockets;
        using System.Text;

        var port = int.Parse(args[0]);
        var allowed = args[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Console.WriteLine($"listening {port}");
        while (true)
        {
            var client = await listener.AcceptTcpClientAsync();
            _ = Handle(client);
        }

        async Task Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    var header = new StringBuilder();
                    var one = new byte[1];
                    while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && header.Length < 8192)
                    {
                        if (await stream.ReadAsync(one) == 0)
                        {
                            return;
                        }

                        header.Append((char)one[0]);
                    }

                    var line = header.ToString().Split("\r\n")[0].Split(' ');
                    if (line.Length < 2 || line[0] != "CONNECT")
                    {
                        await Reply(stream, "405 Method Not Allowed");
                        return;
                    }

                    var separator = line[1].LastIndexOf(':');
                    var host = separator < 0 ? line[1] : line[1][..separator];
                    var target = separator < 0 ? 443 : int.Parse(line[1][(separator + 1)..]);
                    if (target != 443 || !allowed.Contains(host))
                    {
                        Console.WriteLine($"denied {line[1]}");
                        await Reply(stream, "403 Forbidden");
                        return;
                    }

                    using var remote = new TcpClient();
                    await remote.ConnectAsync(host, target);
                    await Reply(stream, "200 Connection established");
                    var tunnel = remote.GetStream();
                    await Task.WhenAny(stream.CopyToAsync(tunnel), tunnel.CopyToAsync(stream));
                }
                catch (Exception)
                {
                    // A broken tunnel only ends that connection.
                }
            }
        }

        static async Task Reply(NetworkStream stream, string status) =>
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\n\r\n"));
        """;
}
