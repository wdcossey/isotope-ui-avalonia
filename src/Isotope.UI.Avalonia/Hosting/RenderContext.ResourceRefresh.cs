using Isotope.UI.Hosting;

namespace Isotope.UI.Core;

public sealed partial class RenderContext
{
    /// <summary>
    /// Whether this render is part of a resource-refresh pass (<c>Theme.NotifyResourcesChanged()</c>, a change of contrast
    /// or accent): the host renders the whole tree past memoized components so a token a render resolves
    /// (<c>ThemeRef.Resolve</c>, <c>ThemeResource.Brush</c>) is resolved again. The cell-memo hooks (UseMemoCells and its
    /// variants, #233) treat it as a change of dependencies, through the memo-cells-resource-refresh rule, so their cells
    /// are built again too. <c>false</c> outside a host.
    /// </summary>
    internal bool InResourceRefreshPass => (_owner as IsotopeHostControl)?.Reconciler.ResourceRefreshActive == true;
}
