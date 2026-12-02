using Isotope.UI.Tests.PublicApi;
using Xunit;

namespace Isotope.UI.Devtools.Tests;

/// <summary>
/// The devtools package's public API matches its listing in <c>api/</c> (#236), so a change to it is deliberate: it
/// shows in the PR as a change to the listing.
/// </summary>
public sealed class PublicApiTests
{
    [Fact]
    public void Devtools_api_matches_its_listing() =>
        Assert.Null(PublicApiCheck.Compare(typeof(DevtoolsAppBuilderExtensions).Assembly));
}
