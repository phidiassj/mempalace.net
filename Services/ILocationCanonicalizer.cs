using Mempalace.Net.Models;

namespace Mempalace.Net.Services;

public interface ILocationCanonicalizer
{
    Task<LocationCanonicalizationResult> CanonicalizeAsync(
        LocationCanonicalizationRequest request,
        CancellationToken cancellationToken = default);
}
