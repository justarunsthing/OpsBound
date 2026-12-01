using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace OpsBound.Web;

internal static class SelfUri
{
    public static Uri For(IServiceProvider services)
    {
        var addresses = services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses;

        if (addresses is not null)
        {
            foreach (var address in addresses)
            {
                if (TryRewrite(address, out var uri) && uri.Scheme == Uri.UriSchemeHttp)
                {
                    return uri;
                }
            }

            foreach (var address in addresses)
            {
                if (TryRewrite(address, out var uri))
                {
                    return uri;
                }
            }
        }

        return new Uri("http://127.0.0.1:8080/");
    }

    private static bool TryRewrite(string address, out Uri uri)
    {
        var normalized = address
            .Replace("://+", "://127.0.0.1", StringComparison.Ordinal)
            .Replace("://*", "://127.0.0.1", StringComparison.Ordinal)
            .Replace("://[::]", "://127.0.0.1", StringComparison.Ordinal)
            .Replace("://0.0.0.0", "://127.0.0.1", StringComparison.Ordinal);

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var parsed))
        {
            uri = new Uri("http://127.0.0.1:8080/");
            return false;
        }

        var builder = new UriBuilder(parsed);
        if (builder.Host is "+" or "*" or "0.0.0.0" or "::")
        {
            builder.Host = "127.0.0.1";
        }

        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        uri = builder.Uri;
        return true;
    }
}
