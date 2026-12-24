using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices(services =>
    {
        services.AddApplicationInsightsTelemetryWorkerService();
        services.ConfigureFunctionsApplicationInsights();
        services.AddHttpClient();

        // R154: a server that requires a key reads it from one header. The factory's client
        // carries a handler that adds it to requests for the Snowstorm host, and only those.
        // Unset means no header is sent. The value never reaches a log: request telemetry
        // records the address, not the headers.
        var key = Environment.GetEnvironmentVariable(SnowstormKeyHandler.Setting)?.Trim();
        if (!string.IsNullOrEmpty(key))
        {
            var snowstormHost = new Uri(SnowstormKeyHandler.SnowstormUrl).Host;
            // The unnamed client: what CreateClient() returns, which every Snowstorm call uses.
            // No automatic redirects: .NET drops Authorization on a redirect but keeps custom
            // headers, so a redirect to another host would carry the key there.
            services.AddHttpClient(string.Empty)
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
                .AddHttpMessageHandler(() => new SnowstormKeyHandler(snowstormHost, key));
        }
    })
    .Build();

host.Run();

internal sealed class SnowstormKeyHandler(string snowstormHost, string key) : DelegatingHandler
{
    public const string Setting = "SNOWSTORM_API_KEY";
    public const string Header = "X-Snowstorm-Key";

    public static string SnowstormUrl =>
        (Environment.GetEnvironmentVariable("SNOWSTORM_URL") ?? "https://snowstorm.snomed.example.org").TrimEnd('/');

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // HTTPS only, so the key never crosses the network in clear text.
        if (request.RequestUri is { Scheme: "https" } uri
            && string.Equals(uri.Host, snowstormHost, StringComparison.OrdinalIgnoreCase))
            request.Headers.TryAddWithoutValidation(Header, key);
        return base.SendAsync(request, cancellationToken);
    }
}
