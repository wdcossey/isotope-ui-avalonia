using Avalonia.Controls;
using Isotope.UI;
using Isotope.UI.Core;
using Isotope.UI.Core.V1Protocol;
using Isotope.UI.Core.V1Protocol.Descriptor;
using Isotope.UI.Wrappers;

namespace Isotope.UI.Avalonia.TestRecords;

// Records outside the library (#77), over Avalonia's Slider, the built-in SliderElement's control, so the tests can mount
// both side by side. Setters is internal, as a record's
// is (a public one would be ISOTOPEGEN1001); the tests see it to count the escape hatch's runs.

/// <summary>
/// A library's slider record with nothing but its members: the generator writes its descriptor and its skip
/// (ShallowEqualsCore, HasCallbacks).
/// </summary>
[GenerateIsotopeDescriptor(typeof(Slider))]
public partial record LibrarySliderElement(Optional<double> Value = default, Action<double>? OnValueChanged = null) : Element
{
    public double Maximum { get; init; } = 100;

    internal Action<Slider>[] Setters { get; init; } = [];
}

/// <summary>
/// A library's slider record that decides its own skip: the generator writes its descriptor and leaves ShallowEqualsCore
/// and HasCallbacks to it. It compares only Value and Setters, so a change to Maximum alone is skipped, which shows that
/// this override, not a generated one, is used.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Slider))]
public partial record HandSliderElement(Optional<double> Value = default, Action<double>? OnValueChanged = null) : Element
{
    public double Maximum { get; init; } = 100;

    internal Action<Slider>[] Setters { get; init; } = [];

    protected override bool HasCallbacks => OnValueChanged is not null;

    protected override bool ShallowEqualsCore(Element other)
        => other is HandSliderElement o && Value.Equals(o.Value) && ReferenceEquals(Setters, o.Setters)
            && (OnValueChanged is null) == (o.OnValueChanged is null);
}

/// <summary>
/// A library's record whose descriptor takes its control out of its parent when it is unmounted, as a Win2D canvas
/// does upstream (#1742): a replace after the unmount must insert into the gap, not replace the next sibling.
/// </summary>
[GenerateIsotopeDescriptor(typeof(Border))]
[WrapManual("Width")]
public partial record DetachingElement(double Width = double.NaN) : Element
{
    private static partial ControlDescriptor<DetachingElement, Border> Customize(ControlDescriptor<DetachingElement, Border> d)
        => d.WithUnmount(static (in UnmountContext _, Border control) => (control.Parent as Panel)?.Children.Remove(control));
}
