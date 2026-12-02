using Isotope.UI.Tests.PublicApi;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// The public API of the library and the desktop startup package matches its listing in <c>api/</c> (#236), so a change
/// to it is deliberate: it shows in the PR as a change to the listing. The devtools package has its own test.
/// </summary>
public sealed class PublicApiTests
{
    [Fact]
    public void Library_api_matches_its_listing() =>
        Assert.Null(PublicApiCheck.Compare(typeof(IsotopeApp).Assembly));

    [Fact]
    public void Desktop_startup_api_matches_its_listing() =>
        Assert.Null(PublicApiCheck.Compare(typeof(IsotopeAppDesktop).Assembly));
}
