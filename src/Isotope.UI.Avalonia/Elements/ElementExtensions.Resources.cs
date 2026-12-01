using Isotope.UI.Core;
using Isotope.UI.Elements;

namespace Isotope.UI;

// Our own version (tier 3, #200) of upstream's .Resources(...) (src/Reactor/Elements/ElementExtensions.cs): per-control
// resource overrides, written into the control's Resources by the reconciler (Reconciler.Resources.cs).

public static partial class ElementExtensions
{
    /// <summary>
    /// Overrides theme resources for this element's control and the controls inside it: each value goes in the control's
    /// <c>Resources</c>, so its theme uses it in every state it styles (pointer over, pressed, disabled) without a new
    /// template. A brand-coloured button:
    /// <code>
    /// Button("Submit").Resources(r =&gt; r
    ///     .Set("ButtonBackground", "#0078D4")
    ///     .Set("ButtonBackgroundPointerOver", "#106EBE")
    ///     .Set("ButtonBackgroundPressed", "#005A9E"))
    /// </code>
    /// <para>The values are written on every render, and a key a later render no longer sets is removed. A
    /// <see cref="ThemeRef"/> value follows the control's theme with no re-render. Calling it again replaces the
    /// overrides, as upstream's does.</para>
    /// </summary>
    public static T Resources<T>(this T el, Action<ResourceBuilder> configure) where T : Element
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new ResourceBuilder();
        configure(builder);
        return el with { ResourceOverrides = builder.Build() };
    }
}
