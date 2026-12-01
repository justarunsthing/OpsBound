extern alias Gateway;

using Gateway::OpsBound.Gateway;

namespace OpsBound.Web;

public sealed class DemoSiteReset(DemoSetup setup, IWebHostEnvironment environment)
{
    public Task<DemoSetupResult> PrepareAsync(CancellationToken cancellationToken) =>
        setup.PrepareAsync(environment.ContentRootPath, cancellationToken);
}
