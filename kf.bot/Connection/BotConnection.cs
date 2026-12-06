using System.Text;
using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed record BotConnection(string BaseUrl, string UdpHost, int UdpPort)
{
    public static BotConnection FromConfig(BotConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Name) || string.IsNullOrWhiteSpace(config.Secret) ||
            config.UdpPort is < 1 or > 65535)
            throw new ArgumentException("Config must contain a name, secret, and valid UDP port.");

        if (!Uri.TryCreate(config.ApiUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme is not ("http" or "https") ||
            baseUri.UserInfo.Length != 0 || baseUri.Query.Length != 0 || baseUri.Fragment.Length != 0)
            throw new ArgumentException("API URL must be an absolute HTTP or HTTPS base URL.");

        var baseUrl = baseUri.AbsoluteUri.TrimEnd('/');
        var host = config.UdpHost ?? baseUri.IdnHost;
        if (host.StartsWith('[') && host.EndsWith(']'))
            host = host[1..^1];
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown || Encoding.UTF8.GetByteCount(host) >= 64)
            throw new ArgumentException("UDP host must be a hostname or IP address of at most 63 bytes.");
        if (Encoding.UTF8.GetByteCount(baseUrl) >= 256 || Encoding.UTF8.GetByteCount(config.Name) >= 64)
            throw new ArgumentException("The SDK supports API URLs up to 255 bytes and names up to 63 bytes.");

        return new BotConnection(baseUrl, host, config.UdpPort);
    }

    public Client Open() => Client.Open(new Config { BaseUrl = BaseUrl, UdpHost = UdpHost, UdpPort = UdpPort });

    public Client OpenForRun(BotConfig config)
    {
        var client = Open();
        if (config.UdpHost is not null)
            return client;

        string advertisedHost;
        try
        {
            var login = client.Login(config.Name, config.Secret);
            if (string.IsNullOrWhiteSpace(login.UdpHost))
                throw new InvalidDataException("Login response did not include a UDP host.");
            if (string.Equals(UdpHost, login.UdpHost, StringComparison.OrdinalIgnoreCase))
                return client;

            advertisedHost = login.UdpHost;
        }
        catch
        {
            client.Dispose();
            throw;
        }

        client.Dispose();
        return (this with { UdpHost = advertisedHost }).Open();
    }
}
