using System.Net;
using System.Net.Http.Headers;
using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Source;

public interface IHttpFetcher
{
    /// <summary>Only accepts "206 Partial Content". When <paramref name="total"/> is known, the length reported by the server has to match it.</summary>
    Task<byte[]> FetchAsync(Uri address, long offset, int count, long? total, Action<int>? progress, CancellationToken cancellation);

    /// <summary>Reads a small file and stops once it exceeds <paramref name="limit"/> bytes.</summary>
    Task<byte[]> FetchAsync(Uri address, int limit, CancellationToken cancellation);
}

/// <summary>Judges the status as soon as the headers arrive, so that a server returning the whole file is stopped at once.</summary>
public sealed class HttpFetcher : IHttpFetcher, IDisposable
{
    private readonly HttpClient client;
    private readonly TimeSpan timeout;

    /// <param name="timeout">The longest pause without any data. A large file may take longer than this as a whole.</param>
    public HttpFetcher(TimeSpan? timeout = null)
    {
        this.timeout = timeout ?? TimeSpan.FromSeconds(30);
        // Redirects are followed, except from HTTPS to HTTP.
        client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = this.timeout, AutomaticDecompression = DecompressionMethods.None, UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };
        // GitHub rejects requests without a name.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("IELTS-Expert", BuildInfo.Version));
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
    }

    public async Task<byte[]> FetchAsync(Uri address, long offset, int count, long? total, Action<int>? progress, CancellationToken cancellation)
    {
        if (count == 0) return [];
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Range = new RangeHeaderValue(offset, offset + count - 1);
        // Compressed transfers would make byte ranges meaningless.
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
        var data = await PerformAsync(request, response => CheckPart(response, offset, count, total), count, progress, cancellation).ConfigureAwait(false);
        return data.Length == count ? data : throw PackException.Network("the connection was interrupted");
    }

    public async Task<byte[]> FetchAsync(Uri address, int limit, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        return await PerformAsync(request, response => response.StatusCode == HttpStatusCode.OK ? null : PackException.Http((int)response.StatusCode), limit, null, cancellation).ConfigureAwait(false);
    }

    public void Dispose() => client.Dispose();

    private async Task<byte[]> PerformAsync(HttpRequestMessage request, Func<HttpResponseMessage, PackException?> check, int limit, Action<int>? progress, CancellationToken cancellation)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        idle.CancelAfter(timeout);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
            if (check(response) is { } failure) throw failure;
            using var stream = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
            // One more byte shows that the server sent too much.
            var expected = Math.Min(response.Content.Headers.ContentLength ?? 64 << 10, (long)limit) + 1;
            using var data = new MemoryStream((int)expected);
            var buffer = new byte[64 << 10];
            while (true)
            {
                idle.CancelAfter(timeout);
                var read = await stream.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
                if (read == 0) return data.ToArray();
                data.Write(buffer, 0, read);
                if (data.Length > limit) throw PackException.Corrupted("the server returned too much data");
                progress?.Invoke((int)data.Length);
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw PackException.Network("the server didn’t answer in time");
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            cancellation.ThrowIfCancellationRequested();
            throw PackException.Network(error.InnerException?.Message ?? error.Message, error);
        }
    }

    private static PackException? CheckPart(HttpResponseMessage response, long offset, int count, long? total)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.PartialContent: break;
            case HttpStatusCode.OK: return PackException.RangeNotSupported();
            case HttpStatusCode.RequestedRangeNotSatisfiable: return PackException.RemoteChanged();
            default: return PackException.Http((int)response.StatusCode);
        }
        if (response.Content.Headers.ContentRange is not { Unit: "bytes", From: { } from, To: { } to } range || from != offset || to != offset + count - 1) return PackException.RangeNotSupported();
        return total is { } expected && range.Length is { } actual && actual != expected ? PackException.RemoteChanged() : null;
    }
}
