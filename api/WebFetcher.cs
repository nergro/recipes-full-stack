using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace Recipes.Api;

/// <summary>A page or image downloaded from another website.</summary>
public record WebContent(byte[] Body, string? MediaType, string? Charset, Uri Url)
{
    public string Text()
    {
        Encoding encoding;
        try
        {
            encoding = Charset is null ? Encoding.UTF8 : Encoding.GetEncoding(Charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8; // unknown charset name
        }
        return encoding.GetString(Body);
    }
}

/// <summary>A download that failed; Message is safe to show to the user.</summary>
public class WebFetchException(string message) : Exception(message);

/// <summary>
/// Downloads pages and images from other websites (recipe import).
///
/// The server fetches whatever URL it's given, so it must not be usable to reach things that
/// are only reachable from inside: localhost, the home network, the Tailscale network, cloud
/// metadata addresses. <see cref="ConnectToPublicAddress"/> enforces that on every connection,
/// including after redirects and whatever the DNS name resolves to.
/// </summary>
public class WebFetcher(HttpClient http)
{
    public const long MaxPageBytes = 5 * 1024 * 1024; // 5 MB

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    // Registered in Program.cs: builder.Services.AddHttpClient<WebFetcher>(WebFetcher.Configure)...
    public static void Configure(HttpClient client)
    {
        client.Timeout = Timeout;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RecipesImporter/1.0)");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("lt,en;q=0.8");
    }

    public static SocketsHttpHandler CreateHandler() => new()
    {
        ConnectCallback = ConnectToPublicAddress,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    /// <summary>An absolute http(s) URL on the default port, or null.</summary>
    public static Uri? ParseWebUrl(string? value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }
        var web = uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        return web && uri.IsDefaultPort && uri.UserInfo == "" ? uri : null;
    }

    /// <param name="headers">Extra request headers, for sites that need them.</param>
    public async Task<WebContent> GetAsync(Uri url, string accept, long maxBytes, CancellationToken ct,
        Action<HttpRequestHeaders>? headers = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd(accept);
        headers?.Invoke(request.Headers);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException e) when (e.InnerException is BlockedAddressException)
        {
            throw new WebFetchException("That address isn't on the public internet, so the app won't open it.");
        }
        catch (HttpRequestException)
        {
            throw new WebFetchException($"Couldn't reach {url.Host}. Check the link and try again.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new WebFetchException($"{url.Host} took too long to answer.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new WebFetchException($"{url.Host} answered with an error ({(int)response.StatusCode}).");
            }
            if (response.Content.Headers.ContentLength > maxBytes)
            {
                throw new WebFetchException("The file is too large.");
            }

            var body = await ReadLimitedAsync(response.Content, maxBytes, ct);
            MediaTypeHeaderValue? type = response.Content.Headers.ContentType;
            return new WebContent(body, type?.MediaType, type?.CharSet, response.RequestMessage?.RequestUri ?? url);
        }
    }

    // Content-Length can be missing or wrong, so count while reading.
    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, long maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new WebFetchException("The file is too large.");
            }
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    // ---------- Only public addresses ----------

    private class BlockedAddressException(string message) : Exception(message);

    // Runs for every new connection (first request and redirects). Resolves the name itself and
    // connects to that exact address, so a DNS answer can't change between the check and the connect.
    private static async ValueTask<Stream> ConnectToPublicAddress(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var endpoint = context.DnsEndPoint;
        if (endpoint.Port is not (80 or 443))
        {
            throw new BlockedAddressException($"Port {endpoint.Port} is not allowed.");
        }

        var addresses = IPAddress.TryParse(endpoint.Host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(endpoint.Host, ct);
        if (addresses.Length == 0 || !addresses.All(IsPublicAddress))
        {
            throw new BlockedAddressException($"{endpoint.Host} is not a public address.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(addresses[0], endpoint.Port), ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>False for loopback, private, link-local, carrier-grade NAT (Tailscale) and other non-internet ranges.</summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0                                   // "this network"
                || b[0] == 10                                    // private
                || b[0] == 127                                   // loopback
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)    // carrier-grade NAT, used by Tailscale
                || (b[0] == 169 && b[1] == 254)                  // link-local, cloud metadata
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)     // private
                || (b[0] == 192 && b[1] == 168)                  // private
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)       // IETF protocol assignments
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))   // benchmarking
                || b[0] >= 224);                                 // multicast and reserved
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return !(IPAddress.IsLoopback(address)
                || address.Equals(IPAddress.IPv6None)            // ::
                || address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast
                || (b[0] & 0xFE) == 0xFC);                       // unique local fc00::/7 (Tailscale uses fd7a:...)
        }

        return false;
    }
}
