namespace Isotope.UI.Wrappers;

/// <summary>
/// On a <c>[GenerateIsotopeDescriptor]</c> record over an items control (#281): each of the record's <c>Items</c> is
/// shown in a container of <see cref="ContainerType"/>, which the generated descriptor makes, as Isotope's
/// <c>TabControl</c> makes a <c>TabItem</c> for each tab. The items are data (a record of the library's, say a pivot page
/// with a <c>Header</c> and an element <c>Content</c>): the item's one element member is the container's content, mounted
/// and reconciled in place, and each other member is written to the container's property of the same name (a header that
/// is an element isn't mounted, so an item has no other element member). Items match by
/// position, as upstream's tab host: a container stays at its index, and its content is reconciled against the item now
/// there. An item that is itself an element is the container's content, with nothing else written.
/// </summary>
/// <remarks>
/// The container must be a <c>ContentControl</c> with a public parameterless constructor. On a selecting control the
/// record's <c>SelectedIndex</c> and <c>OnSelectedIndexChanged</c> are wired as Isotope's <c>TabControl</c> wires them
/// (<c>ItemsDescriptor.ControlledSelectedIndex</c>), with or without this attribute.
/// </remarks>
[global::System.AttributeUsage(global::System.AttributeTargets.Class, AllowMultiple = false)]
public sealed class WrapItemContainerAttribute : global::System.Attribute
{
    /// <summary>Shows each item in a container of <paramref name="containerType"/>.</summary>
    public WrapItemContainerAttribute(global::System.Type containerType) { ContainerType = containerType; }

    /// <summary>The container made for each item: a <c>ContentControl</c> with a public parameterless constructor.</summary>
    public global::System.Type ContainerType { get; }
}
