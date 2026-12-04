using Isotope.UI.Core;
using Isotope.UI.Wrappers.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Isotope.UI.Avalonia.Tests;

/// <summary>
/// Upstream's wrappers generator as built for Avalonia (#12), run through Roslyn's generator driver against a record
/// in a test compilation that references the library and Avalonia.
/// </summary>
public class GeneratorTests
{
    private const string Record = """
        using Isotope.UI.Core;
        using Isotope.UI.Wrappers;
        namespace Probe;
        [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.TextBox))]
        public partial record ProbeTextBoxElement(string? PlaceholderText = null) : Element
        {
            MEMBERS
            internal System.Action<Avalonia.Controls.TextBox>[] Setters { get; init; } = [];
        }
        """;

    private static (IReadOnlyList<Diagnostic> Diagnostics, string? Generated) Run(string members)
    {
        var (diagnostics, generated, _) = Compile(Record.Replace("MEMBERS", members), "ProbeTextBoxElement");
        return (diagnostics, generated);
    }

    // Runs the generator over source; returns its diagnostics, the named record's generated descriptor, and the
    // compiler's errors in the generated code.
    private static (IReadOnlyList<Diagnostic> Diagnostics, string? Generated, IReadOnlyList<Diagnostic> GeneratedErrors) Compile(
        string source, string recordName)
    {
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat([typeof(Element).Assembly.Location, typeof(global::Avalonia.Controls.TextBox).Assembly.Location,
                typeof(global::Avalonia.AvaloniaObject).Assembly.Location])
            .Distinct()
            .Select(p => MetadataReference.CreateFromFile(p));
        var parse = new CSharpParseOptions(LanguageVersion.Preview);
        var compilation = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(source, parse)],
            refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create([new WrapperGenerator().AsSourceGenerator()], parseOptions: parse)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var result = driver.GetRunResult();
        var tree = result.GeneratedTrees.FirstOrDefault(t => t.FilePath.EndsWith(recordName + ".Descriptor.g.cs") || t.FilePath.EndsWith(recordName + ".Wrapper.g.cs"));
        var errors = output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree is { } t && t == tree)
            .ToList();
        return (result.Diagnostics, tree?.ToString(), errors);
    }

    [Fact]
    public void A_record_member_with_no_Avalonia_counterpart_is_reported()
    {
        // Header and IsSpellCheckEnabled are WinUI TextBox members Avalonia's TextBox doesn't have.
        var (diagnostics, generated) = Run("public string? Header { get; init; } public bool? IsSpellCheckEnabled { get; init; }");

        var missing = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1001");
        Assert.Equal(DiagnosticSeverity.Error, missing.Severity);
        var message = missing.GetMessage();
        Assert.Contains("'Header'", message);
        Assert.Contains("'IsSpellCheckEnabled'", message);
        Assert.DoesNotContain("PlaceholderText", message);
        // The descriptor is still generated, for the members that do map.
        Assert.NotNull(generated);
        Assert.Contains("c.PlaceholderText = v", generated);
    }

    [Fact]
    public void Members_that_map_and_callbacks_are_not_reported_as_missing_counterparts()
    {
        var (diagnostics, generated) = Run("""
            public bool? IsReadOnly { get; init; }
            public System.Action<string>? OnChanged { get; init; }
            """);

        Assert.DoesNotContain(diagnostics, d => d.Id == "ISOTOPEGEN1001");
        Assert.Contains("c.IsReadOnly = v", generated);
    }

    [Fact]
    public void An_obsolete_Avalonia_property_is_not_mapped()
    {
        // Avalonia 12's TextBox keeps Watermark as an obsolete alias of PlaceholderText.
        var (diagnostics, generated) = Run("public string? Watermark { get; init; }");

        Assert.DoesNotContain("c.Watermark", generated);
        Assert.Contains("'Watermark'", Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1001").GetMessage());
    }

    [Fact]
    public void An_Avalonia_items_control_gets_the_items_host_strategy()
    {
        // ItemsControl.Items is an ItemCollection: IList, not IList<object>.
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.ListBox))]
            public partial record ProbeListElement(System.Collections.Generic.IReadOnlyList<object> Items) : Element
            {
                internal System.Action<Avalonia.Controls.ListBox>[] Setters { get; init; } = [];
            }
            """, "ProbeListElement");

        Assert.DoesNotContain(diagnostics, d => d.Id == "ISOTOPEGEN1001");
        Assert.Contains("ItemsHost<ProbeListElement, global::Avalonia.Controls.ListBox>", generated);
        // A library's record edits them through the items helper (#281); the vendored rule's ItemsList.Of is what
        // Isotope's own records keep.
        Assert.Contains("ItemsDescriptor.EditableItems(c)", generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void An_interface_typed_member_on_the_ClearValue_channel_compiles()
    {
        // Border.BorderBrush is an IBrush: C# has no implicit conversion from an interface to Optional<IBrush>.
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border), ClearValueOnUnset = true)]
            public partial record ProbeBorderElement(Element? Child) : Element
            {
                public Avalonia.Media.IBrush? BorderBrush { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeBorderElement");

        // The generated descriptor compiles (without the gen-reference-clear-channel-of rule its get lambda doesn't), on the
        // ClearValue channel.
        Assert.Empty(errors);
        Assert.DoesNotContain(diagnostics, d => d.Id == "ISOTOPEGEN1001");
        Assert.Contains("Optional<global::Avalonia.Media.IBrush>.Of(e.BorderBrush)", generated);
        Assert.Contains("global::Avalonia.Controls.Border.BorderBrushProperty", generated);
    }

    // #77: a record outside the library gets the skip members, over each member it declares, as the built-in arms compare.
    [Fact]
    public void A_record_outside_the_library_gets_ShallowEqualsCore_and_HasCallbacks()
    {
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeBorderElement(Element? Child) : Element
            {
                public Avalonia.Media.IBrush? Background { get; init; }
                public System.Action? OnTapped { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeBorderElement");

        Assert.Empty(errors);
        // Tapped's args aren't RoutedEventArgs, so the descriptor doesn't wire OnTapped (#78 reports it); the skip
        // members still count it.
        Assert.Equal("ISOTOPEGEN1002", Assert.Single(diagnostics, d => d.Severity == DiagnosticSeverity.Error).Id);
        Assert.Contains("protected override bool HasCallbacks => this.@OnTapped is not null;", generated);
        Assert.Contains("protected override bool ShallowEqualsCore(global::Isotope.UI.Core.Element other)", generated);
        Assert.Contains("GetType() == typeof(ProbeBorderElement)", generated);
        Assert.Contains("global::System.Object.ReferenceEquals(this.@Child, o.@Child)", generated);
        Assert.Contains("global::System.Object.ReferenceEquals(this.@Setters, o.@Setters)", generated);
        Assert.Contains("(this.@OnTapped is null) == (o.@OnTapped is null)", generated);
        Assert.Contains("EqualityComparer<global::Avalonia.Media.IBrush>.Default.Equals(this.@Background, o.@Background)", generated);
    }

    [Fact]
    public void A_record_that_declares_its_own_skip_members_gets_none()
    {
        var (_, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeBorderElement(Element? Child) : Element
            {
                public System.Action? OnTapped { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
                protected override bool HasCallbacks => OnTapped is not null;
                protected override bool ShallowEqualsCore(Element other) => false;
            }
            """, "ProbeBorderElement");

        Assert.Empty(errors);
        Assert.NotNull(generated);
        Assert.DoesNotContain("ShallowEqualsCore", generated);
        Assert.DoesNotContain("HasCallbacks", generated);
    }

    // #77, what can't be compared safely: another delegate by reference, a computed property not at all, and nothing
    // generated for a struct holding an element, a base's member out of reach, or a HasCallbacks a base declares.
    [Fact]
    public void The_skip_members_compare_only_what_they_safely_can()
    {
        var (_, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeBorderElement(Element? Child) : Element
            {
                public System.Func<double, string>? Format { get; init; }
                public int Computed => Child is null ? 0 : 1;
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeBorderElement");
        Assert.Empty(errors);
        Assert.Contains("global::System.Object.ReferenceEquals(this.@Format, o.@Format)", generated);
        Assert.DoesNotContain("Computed", generated);

        var (_, withOptional, optionalErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeBorderElement(Element? Child) : Element
            {
                public Isotope.UI.Optional<Element> Header { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeBorderElement");
        Assert.Empty(optionalErrors);
        Assert.DoesNotContain("ShallowEqualsCore", withOptional);

        // A base in the same assembly declares HasCallbacks; a member hides the base's; a record member holds an element.
        var (_, overBase, overBaseErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public abstract record BaseElement : Element
            {
                public System.Action? OnTapped { get; init; }
                protected override bool HasCallbacks => OnTapped is not null;
            }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeBorderElement(Element? Child) : BaseElement
            {
                public System.Action? OnOther { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeBorderElement");
        Assert.Empty(overBaseErrors);
        Assert.DoesNotContain("ShallowEqualsCore", overBase);
        Assert.DoesNotContain("HasCallbacks", overBase);

        var (_, holder, holderErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public record HeaderData(string Title, Element Icon);
            public struct Slot { public Element E; }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeBorderElement(Element? Child) : Element
            {
                public HeaderData? Header { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeSlotElement(Element? Child) : Element
            {
                public Slot Slot { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeBorderElement");
        Assert.Empty(holderErrors);
        Assert.Contains("global::System.Object.ReferenceEquals(this.@Header, o.@Header)", holder);
        var (_, slot, _) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public struct Slot { public Element E; }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Border))]
            public partial record ProbeSlotElement(Element? Child) : Element
            {
                public Slot Slot { get; init; }
                internal System.Action<Avalonia.Controls.Border>[] Setters { get; init; } = [];
            }
            """, "ProbeSlotElement");
        Assert.DoesNotContain("ShallowEqualsCore", slot);

        // SliderElement declares HasCallbacks, and its Setters is internal to the library, so the descriptor doesn't read
        // it (#78: before, CS1061 inside the generated file).
        var (_, derived, derivedErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Slider))]
            public partial record ProbeSliderElement : SliderElement
            {
                public System.Action<double>? OnOther { get; init; }
            }
            """, "ProbeSliderElement");
        Assert.NotNull(derived);
        Assert.Empty(derivedErrors);
        Assert.DoesNotContain("GetSetters", derived);
        Assert.DoesNotContain("HasCallbacks", derived);
        Assert.DoesNotContain("ShallowEqualsCore", derived);
    }

    // Runs the generator over source; returns its diagnostics, the hint names of the files it generated, and the
    // compiler's errors in any generated file.
    private static (IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<string> Files, IReadOnlyList<Diagnostic> GeneratedErrors) CompileAll(string source)
    {
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat([typeof(Element).Assembly.Location, typeof(global::Avalonia.Controls.TextBox).Assembly.Location,
                typeof(global::Avalonia.AvaloniaObject).Assembly.Location])
            .Distinct()
            .Select(p => MetadataReference.CreateFromFile(p));
        var parse = new CSharpParseOptions(LanguageVersion.Preview);
        var compilation = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(source, parse)],
            refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create([new WrapperGenerator().AsSourceGenerator()], parseOptions: parse)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var result = driver.GetRunResult();
        var generated = result.GeneratedTrees.ToHashSet();
        var errors = output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree is { } t && generated.Contains(t))
            .ToList();
        return (result.Diagnostics, result.GeneratedTrees.Select(t => Path.GetFileName(t.FilePath)).ToList(), errors);
    }

    // A control whose event is a plain EventHandler (not routed), as spike J's Chip; ATTRS and CALLBACK vary.
    private const string ChipRecord = """
        using Isotope.UI.Core;
        using Isotope.UI.Wrappers;
        namespace Probe;
        public class Chip : Avalonia.Controls.ContentControl
        {
            public event System.EventHandler? Closed;
            public void Close() => Closed?.Invoke(this, System.EventArgs.Empty);
        }
        [GenerateIsotopeDescriptor(typeof(Chip))]
        ATTRS
        public partial record ChipElement(Element Content) : Element
        {
            public CALLBACK OnClosed { get; init; }
            internal System.Action<Chip>[] Setters { get; init; } = [];
        }
        """;

    private static string Chip(string attrs, string callback) => ChipRecord.Replace("ATTRS", attrs).Replace("CALLBACK", callback);

    [Fact]
    public void A_callback_the_descriptor_never_wires_is_reported_at_the_member()
    {
        // #78, gap 2: a plain EventHandler event is neither routed nor [WrapEvent], so upstream dropped OnClosed silently.
        var source = Chip("", "System.Action?");
        var (diagnostics, generated, errors) = Compile(source, "ChipElement");

        var unwired = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1002");
        Assert.Equal(DiagnosticSeverity.Error, unwired.Severity);
        Assert.Contains("'OnClosed'", unwired.GetMessage());
        Assert.Contains("[WrapEvent(\"Closed\")]", unwired.GetMessage());
        Assert.Contains("'Chip.Closed' passes EventArgs, not RoutedEventArgs", unwired.GetMessage());
        // The format ends the advice's sentence (RS1032): one period, not the advice's and the format's.
        Assert.EndsWith("wire it in Customize.", unwired.GetMessage());
        Assert.DoesNotContain("..", unwired.GetMessage());
        Assert.Equal(source.Split('\n').ToList().FindIndex(l => l.Contains("OnClosed { get;")), unwired.Location.GetLineSpan().StartLinePosition.Line);
        Assert.DoesNotContain(diagnostics, d => d.Id is "ISOTOPEGEN1001" or "ISOTOPEGEN1003");
        Assert.NotNull(generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void A_WrapEvent_callback_that_cant_take_the_args_is_reported_at_the_member_not_in_the_generated_file()
    {
        // #78, gap 3: [WrapEvent] passes the whole args, so an Action callback gave CS1501 inside the descriptor.
        var source = Chip("[WrapEvent(\"Closed\")]", "System.Action?");
        var (diagnostics, generated, errors) = Compile(source, "ChipElement");

        var mismatch = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1003");
        Assert.Equal(DiagnosticSeverity.Error, mismatch.Severity);
        Assert.Contains("'Action<EventArgs>'", mismatch.GetMessage());
        Assert.Equal(source.Split('\n').ToList().FindIndex(l => l.Contains("OnClosed { get;")), mismatch.Location.GetLineSpan().StartLinePosition.Line);
        Assert.DoesNotContain(diagnostics, d => d.Id == "ISOTOPEGEN1002");
        Assert.Empty(errors);
        Assert.DoesNotContain("live.OnClosed", generated);

        // Taken over with [WrapManual], it is still called by the generated trampoline, so still checked.
        var manual = Chip("[WrapEvent(\"Closed\")][WrapManual(\"OnClosed\")]", "System.Action?")
            + "\npartial record ChipElement { private static partial Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<ChipElement, Chip> Customize(Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<ChipElement, Chip> d) => d; }";
        var (manualDiagnostics, _, manualErrors) = Compile(manual, "ChipElement");
        Assert.Single(manualDiagnostics, d => d.Id == "ISOTOPEGEN1003");
        Assert.Empty(manualErrors);
    }

    [Theory]
    [InlineData("[WrapEvent(\"Closed\")]", "System.Action<System.EventArgs>?", "live.OnClosed?.Invoke(args)")]
    [InlineData("[WrapEvent(\"Closed\")]", "System.Action<object>?", "live.OnClosed?.Invoke(args)")]
    [InlineData("[WrapManual(\"OnClosed\")]", "System.Action?", null)]
    public void A_callback_that_is_wired_or_taken_over_is_not_reported(string attrs, string callback, string? wiring)
    {
        var source = Chip(attrs, callback);
        if (attrs.Contains("WrapManual"))
            source += "\npartial record ChipElement { private static partial Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<ChipElement, Chip> Customize(Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<ChipElement, Chip> d) => d; }";
        var (diagnostics, generated, errors) = Compile(source, "ChipElement");

        Assert.DoesNotContain(diagnostics, d => d.Id is "ISOTOPEGEN1002" or "ISOTOPEGEN1003");
        Assert.Empty(errors);
        if (wiring is not null) Assert.Contains(wiring, generated);
    }

    [Fact]
    public void A_routed_callback_and_a_controlled_value_callback_are_not_reported()
    {
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Button))]
            public partial record ProbeButtonElement : Element
            {
                public System.Action? OnClick { get; init; }
                internal System.Action<Avalonia.Controls.Button>[] Setters { get; init; } = [];
            }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Slider))]
            public partial record ProbeSliderElement(double Value = 0) : Element
            {
                public System.Action<double>? OnValueChanged { get; init; }
                internal System.Action<Avalonia.Controls.Slider>[] Setters { get; init; } = [];
            }
            """, "ProbeButtonElement");

        Assert.DoesNotContain(diagnostics, d => d.Id is "ISOTOPEGEN1002" or "ISOTOPEGEN1003");
        Assert.Contains("OnClick", generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void A_record_without_Setters_gets_a_descriptor_that_doesnt_read_them()
    {
        // #78, gap 3: the descriptor read e.Setters unconditionally (CS1061 inside the generated file).
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.TextBox))]
            public partial record PlainTextBoxElement(string? PlaceholderText = null) : Element;
            """, "PlainTextBoxElement");

        Assert.Empty(errors);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains("c.PlaceholderText = v", generated);
        Assert.DoesNotContain("GetSetters", generated);
        // A record with Setters still has them read, as a property or a field.
        Assert.Contains("GetSetters = static e => e.Setters", Run("").Generated);
        var (_, withField, fieldErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.TextBox))]
            public partial record FieldTextBoxElement(string? PlaceholderText = null) : Element
            {
                internal System.Action<Avalonia.Controls.TextBox>[] Setters = [];
            }
            """, "FieldTextBoxElement");
        Assert.Empty(fieldErrors);
        Assert.Contains("GetSetters = static e => e.Setters", withField);
    }

    [Theory]
    [InlineData("WrapDecorator", "[WrapDecorator(nameof(Create))]")]
    [InlineData("WrapPolymorphic", "[WrapPolymorphic(nameof(Create))]")]
    public void A_decorator_record_is_reported_at_the_record_and_nothing_is_generated(string name, string attribute)
    {
        // #78, gap 3: the handler these generate calls engine members Isotope doesn't have (CS0117 inside it).
        var source = $$"""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.TextBox))]
            {{attribute}}
            public partial record HandMadeElement(string? Text = null) : Element
            {
                static Avalonia.Controls.TextBox Create(HandMadeElement e) => new() { Text = e.Text };
            }
            """;
        var (diagnostics, files, errors) = CompileAll(source);

        var unsupported = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1004");
        Assert.Equal(DiagnosticSeverity.Error, unsupported.Severity);
        Assert.Contains("[" + name + "]", unsupported.GetMessage());
        Assert.Equal(source.Split('\n').ToList().FindIndex(l => l.Contains(name)), unsupported.Location.GetLineSpan().StartLinePosition.Line);
        Assert.DoesNotContain(files, f => f.StartsWith("HandMadeElement", StringComparison.Ordinal));
        Assert.Empty(errors);
    }

    [Theory]
    // The generator's event filter matches a member of any accessibility, a property or a field (#78).
    [InlineData("", "ISOTOPEGEN1002")]
    [InlineData("[WrapEvent(\"Closed\")]", "ISOTOPEGEN1003")]
    public void A_callback_field_is_checked_as_a_property_is(string attrs, string id)
    {
        var source = Chip(attrs, "System.Action?").Replace("public System.Action? OnClosed { get; init; }", "internal System.Action? OnClosed;");
        var (diagnostics, _, errors) = Compile(source, "ChipElement");

        Assert.Equal(source.Split('\n').ToList().FindIndex(l => l.Contains("OnClosed;")),
            Assert.Single(diagnostics, d => d.Id == id).Location.GetLineSpan().StartLinePosition.Line);
        Assert.Empty(errors);
    }

    [Fact]
    public void A_callback_on_a_base_record_or_with_no_event_is_reported()
    {
        var (diagnostics, _, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public record ProbeBaseElement : Element
            {
                public System.Action? OnInherited { get; init; }
            }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.Button))]
            public partial record ProbeButtonElement : ProbeBaseElement
            {
                public System.Action? OnVanished { get; init; }
                internal System.Action<Avalonia.Controls.Button>[] Setters { get; init; } = [];
            }
            """, "ProbeButtonElement");

        var reported = diagnostics.Where(d => d.Id == "ISOTOPEGEN1002").Select(d => d.GetMessage()).ToList();
        Assert.Equal(2, reported.Count);
        Assert.Contains(reported, m => m.Contains("'OnInherited'") && m.Contains("the base record 'ProbeBaseElement'"));
        Assert.Contains(reported, m => m.Contains("'OnVanished'") && m.Contains("'Button' has no routed event"));
        Assert.All(reported, m => Assert.True(m.EndsWith("wire it in Customize.", StringComparison.Ordinal) && !m.Contains("..", StringComparison.Ordinal), m));
        Assert.Empty(errors);
    }

    [Fact]
    public void A_Setters_of_another_type_is_not_read()
    {
        var (_, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.TextBox))]
            public partial record OddTextBoxElement(string? PlaceholderText = null) : Element
            {
                internal string[] Setters { get; init; } = [];
            }
            """, "OddTextBoxElement");

        Assert.Empty(errors);
        Assert.DoesNotContain("GetSetters", generated);

        // A base record's Setters the record can't reach isn't read either (before: CS0122 inside the generated file).
        // A library's internal one isn't imported from metadata at all, so this one is private, in source.
        var (_, hidden, hiddenErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public record HiddenBaseElement : Element
            {
                private System.Action<Avalonia.Controls.TextBox>[] Setters { get; init; } = [];
            }
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.TextBox))]
            public partial record HiddenTextBoxElement(string? PlaceholderText = null) : HiddenBaseElement;
            """, "HiddenTextBoxElement");
        Assert.Empty(hiddenErrors);
        Assert.DoesNotContain("GetSetters", hidden);
    }

    // A library's pivot (#281): a selecting control, and its page container.
    private const string PivotControls = """
        using Isotope.UI;
        using Isotope.UI.Core;
        using Isotope.UI.Wrappers;
        namespace Probe;
        public class Pivot : Avalonia.Controls.Primitives.SelectingItemsControl { }
        public class PivotItem : Avalonia.Controls.Primitives.HeaderedContentControl
        {
            public int Unread { get; set; } // a plain property, no UnreadProperty
            public int? Priority { get; set; } // a plain property that takes null
            public int c { get; set; } // a name the generated code mustn't clash with (a value that takes no null)
        }
        """;

    [Fact]
    public void A_library_lists_items_and_selection_go_through_the_items_helper()
    {
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.ListBox))]
            public partial record ProbeListElement(System.Collections.Generic.IReadOnlyList<object> Items) : Element
            {
                public int? SelectedIndex { get; init; }
                public System.Action<int>? OnSelectedIndexChanged { get; init; }
            }
            """, "ProbeListElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("ItemsDescriptor.EditableItems(c)", generated);
        Assert.DoesNotContain("ItemsList.Of", generated);
        Assert.Contains("ItemsDescriptor.ControlledSelectedIndex<", generated);
        Assert.Contains("static e => e.OnSelectedIndexChanged", generated);
        Assert.DoesNotContain("c.SelectedIndex = v", generated); // the generator's own one-way write is gone
    }

    [Fact]
    public void An_items_control_that_doesnt_select_gets_the_helpers_items_and_no_selection()
    {
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.ItemsControl))]
            public partial record ProbeItemsElement(Element[] Items) : Element;
            """, "ProbeItemsElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("ItemsDescriptor.EditableItems(c)", generated);
        Assert.DoesNotContain("ControlledSelectedIndex", generated);
    }

    [Fact]
    public void A_control_with_an_Items_list_that_isnt_an_ItemsControl_keeps_the_vendored_host()
    {
        // The helper's items are an ItemsControl's: another control's IList Items (a tag strip's, say) is edited as before.
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public class TagStrip : Avalonia.Controls.Control
            {
                public System.Collections.IList Items { get; } = new System.Collections.ArrayList();
            }
            [GenerateIsotopeDescriptor(typeof(TagStrip))]
            public partial record TagStripElement(System.Collections.Generic.IReadOnlyList<object> Items) : Element;
            """, "TagStripElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("ItemsList.Of(c.Items)", generated);
        Assert.DoesNotContain("ItemsDescriptor", generated);
    }

    [Fact]
    public void WrapItemContainer_makes_each_items_container_and_writes_its_members()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            public sealed record PivotPage(string? Header, Element Content, bool IsEnabled = true)
            {
                internal int Order { get; init; } // not public: not the container's
            }
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapItemContainer(typeof(PivotItem))]
            public partial record PivotElement(PivotPage[] Items) : Element
            {
                public Optional<int> SelectedIndex { get; init; }
                public System.Action<int>? OnSelectedIndexChanged { get; init; }
            }
            """, "PivotElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("ItemsDescriptor.ContainerItems<global::Probe.PivotElement, global::Probe.Pivot, global::Probe.PivotPage>(d,", generated);
        Assert.DoesNotContain("ItemsHost<", generated); // the helper sets the items host
        Assert.Contains("var c = new global::Probe.PivotItem();", generated);
        Assert.Contains("if (item.@Header is { } __Header) c.@Header = __Header;", generated);
        Assert.Contains("c.@IsEnabled = item.@IsEnabled;", generated);
        Assert.Contains("c.ClearValue(global::Probe.PivotItem.HeaderProperty)", generated);
        Assert.Contains("static item => item.Content!", generated);
        Assert.Contains("ItemsDescriptor.ControlledSelectedIndex<", generated);
    }

    [Theory]
    [InlineData("[WrapItemContainer(typeof(Avalonia.Controls.Border))]", "PivotPage[] Items", "isn't a ContentControl")]
    [InlineData("[WrapItemContainer(typeof(PivotItem))]", "PivotPage[] Items, int Count = 0", null)]
    [InlineData("[WrapItemContainer(typeof(PivotItem))]", "System.Collections.Generic.IEnumerable<PivotPage> Items", "isn't a list of items")]
    [InlineData("[WrapItemContainer(typeof(PivotItem))][WrapManual(\"Items\")]", "PivotPage[] Items", "is [WrapManual] or excluded")]
    [InlineData("[WrapItemContainer(typeof(PivotItem))]", "PivotPage?[] Items", "its items can be null")]
    public void WrapItemContainer_that_cant_be_generated_is_reported_at_the_attribute(string attributes, string parameters, string? message)
    {
        var source = PivotControls + $$"""
            public sealed record PivotPage(string Header, Element Content);
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            {{attributes}}
            public partial record PivotElement({{parameters}}) : Element
            {
                {{(attributes.Contains("WrapManual") ? "private static partial Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<PivotElement, Pivot> Customize(Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<PivotElement, Pivot> d) => d;" : "")}}
            }
            """;
        var (diagnostics, _, errors) = Compile(source, "PivotElement");
        if (message is null)
        {
            // Count isn't the item's: it is the record's, which the pivot has no property for.
            Assert.Contains(diagnostics, d => d.Id == "ISOTOPEGEN1001");
            Assert.DoesNotContain(diagnostics, d => d.Id == "ISOTOPEGEN1005");
            return;
        }
        var d = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1005");
        Assert.Contains(message, d.GetMessage());
        Assert.Contains("WrapItemContainer", d.Location.SourceTree!.ToString().Substring(d.Location.SourceSpan.Start, d.Location.SourceSpan.Length));
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("string Header", "no element member")]
    [InlineData("Element Header, Element Content", "more than one element member ('Header', 'Content')")]
    public void An_item_without_one_element_member_is_reported(string members, string message)
    {
        var (diagnostics, _, errors) = Compile(PivotControls + $$"""
            public sealed record PivotPage({{members}});
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapItemContainer(typeof(PivotItem))]
            public partial record PivotElement(PivotPage[] Items) : Element;
            """, "PivotElement");

        Assert.Contains(message, Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1005").GetMessage());
        Assert.Empty(errors);
    }

    [Fact]
    public void An_item_member_the_container_cant_take_is_reported()
    {
        var (diagnostics, _, errors) = Compile(PivotControls + """
            public sealed record PivotPage(string Header, Element Content, int Badge, string Tag);
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapItemContainer(typeof(PivotItem))]
            public partial record PivotElement(PivotPage[] Items) : Element;
            """, "PivotElement");

        var d = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1005");
        Assert.Contains("'Badge'", d.GetMessage()); // PivotItem has no Badge
        Assert.DoesNotContain("'Tag'", d.GetMessage()); // Tag is a Control's, and takes an object
        Assert.Empty(errors);
    }

    [Fact]
    public void A_SelectedIndex_that_isnt_an_int_and_a_callback_that_cant_take_one_are_reported()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            public partial record PivotElement(Element[] Items) : Element
            {
                public string? SelectedIndex { get; init; }
                public System.Action<string>? OnSelectedIndexChanged { get; init; }
            }
            """, "PivotElement");

        Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1006" && d.GetMessage().Contains("'string?'"));
        Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1003" && d.GetMessage().Contains("Pivot.SelectionChanged"));
        Assert.DoesNotContain(diagnostics, d => d.Id is "ISOTOPEGEN1001" or "ISOTOPEGEN1002");
        Assert.Contains("static _ => default", generated); // the selection is still kept, with the control's index
        Assert.Empty(errors);
    }

    [Fact]
    public void Items_written_in_Customize_still_get_the_generated_selection_after_them()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            public sealed record PivotPage(string Header, Element Content);
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapManual("Items")]
            public partial record PivotElement(PivotPage[] Items) : Element
            {
                public int? SelectedIndex { get; init; }
                public System.Action<int>? OnSelectedIndexChanged { get; init; }
                private static partial Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<PivotElement, Pivot> Customize(Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<PivotElement, Pivot> d)
                    => Isotope.UI.Core.V1Protocol.Descriptor.ItemsDescriptor.ContainerItems(d, e => e.Items, p => p.Content,
                        (p, mounted) => new PivotItem { Header = p.Header, Content = mounted });
            }
            """, "PivotElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("ItemsDescriptor.ControlledSelectedIndex<", generated);
        // __Items wraps Customize's descriptor, so the selection's entries follow the items host Customize sets.
        Assert.Matches(@"Value =\s+__Items\(\s+Customize\(", generated);
    }

    [Fact]
    public void A_nullable_item_value_on_a_plain_property_and_a_callback_of_another_delegate_compile()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            public delegate void IndexChanged(int index);
            public sealed record PivotPage(string Header, Element Content, int? Unread = null);
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapItemContainer(typeof(PivotItem))]
            public partial record PivotElement(PivotPage[] Items) : Element
            {
                public IndexChanged? OnSelectedIndexChanged { get; init; }
            }
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            public partial record OtherPivotElement(Element[] Items) : Element
            {
                public System.Action<int?>? OnSelectedIndexChanged { get; init; }
            }
            """, "PivotElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors); // in PivotElement's generated file
        Assert.Contains("{ if (n.@Unread is { } __Unread) c.@Unread = __Unread; }", generated); // a null leaves the last value
        Assert.Contains("e.OnSelectedIndexChanged is { } __cb ? __i => __cb(__i) : null", generated);
        var (_, _, otherErrors) = Compile(PivotControls + """
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            public partial record OtherPivotElement(Element[] Items) : Element
            {
                public System.Action<int?>? OnSelectedIndexChanged { get; init; }
            }
            """, "OtherPivotElement");
        Assert.Empty(otherErrors);
    }

    [Theory]
    [InlineData("string Content")]
    [InlineData("bool IsSelected")]
    public void An_item_member_the_host_or_the_selection_owns_is_reported(string member)
    {
        var (diagnostics, _, errors) = Compile(PivotControls + $$"""
            public sealed record PivotPage(string Header, Element Body, {{member}});
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapItemContainer(typeof(PivotItem))]
            public partial record PivotElement(PivotPage[] Items) : Element;
            """, "PivotElement");

        var d = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1005");
        Assert.Contains("hold the mounted content and the selection", d.GetMessage());
        Assert.Empty(errors);
    }

    [Fact]
    public void A_selecting_control_whose_items_arent_the_helpers_keeps_the_vendored_selection()
    {
        // Items set another way (ItemsSource, in Setters) aren't echo suppressed: the helper's selection would report
        // what Avalonia does while they change, so the generator leaves SelectedIndex as it was.
        var (diagnostics, generated, _) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            [GenerateIsotopeDescriptor(typeof(Avalonia.Controls.ListBox), Include = new[] { "SelectedIndex" }, AutoDiscover = false)]
            public partial record SourcedListElement : Element
            {
                public int? SelectedIndex { get; init; }
                internal System.Action<Avalonia.Controls.ListBox>[] Setters { get; init; } = [];
            }
            """, "SourcedListElement");

        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain("ItemsDescriptor", generated);
        Assert.Contains("c.SelectedIndex = v", generated);
    }

    [Fact]
    public void An_items_control_whose_Items_is_assigned_keeps_the_vendored_host()
    {
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public class TagList : Avalonia.Controls.ItemsControl
            {
                public new System.Collections.Generic.IList<object> Items { get; set; } = new System.Collections.Generic.List<object>();
            }
            [GenerateIsotopeDescriptor(typeof(TagList))]
            public partial record TagListElement(System.Collections.Generic.IReadOnlyList<object> Items) : Element;
            """, "TagListElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("SetCollection", generated);
        Assert.DoesNotContain("ItemsDescriptor", generated);
    }

    [Fact]
    public void A_nullable_item_value_to_a_property_that_takes_null_is_written_null_and_odd_names_compile()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            public sealed record PivotPage(string Header, Element Content, int? Priority = null, int? c = null);
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapItemContainer(typeof(PivotItem))]
            public partial record PivotElement(PivotPage[]? Items) : Element;
            """, "PivotElement");

        Assert.Empty(diagnostics);
        Assert.Empty(errors);
        Assert.Contains("c.@Priority = n.@Priority!;", generated);
        Assert.Contains("{ if (n.@c is { } __c) c.@c = __c; }", generated); // beside the update's container parameter
        Assert.Contains("static e => e.Items ?? global::System.Array.Empty<global::Probe.PivotPage>(),", generated); // a null Items is none
    }

    [Fact]
    public void A_nested_record_with_WrapItemContainer_is_reported()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            public sealed record PivotPage(string Header, Element Content);
            public partial class Outer
            {
                [GenerateIsotopeDescriptor(typeof(Pivot))]
                [WrapItemContainer(typeof(PivotItem))]
                public partial record PivotElement(PivotPage[] Items) : Element;
            }
            """, "PivotElement");

        Assert.Contains("nested or generic", Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN1005").GetMessage());
        Assert.DoesNotContain("ItemsHost<", generated ?? ""); // the pages aren't added to the control as they are
        // The vendored generator emits a nested record's part at the namespace's level, so its file has errors of its own
        // (CS0311), with or without the attribute: the attribute's diagnostic says what to change.
        Assert.All(errors, e => Assert.Equal("CS0311", e.Id));
    }

    [Fact]
    public void Excluded_Items_get_no_generated_selection()
    {
        // Exclude drops Items without taking them over: they may come from ItemsSource, whose edits aren't echo suppressed.
        var (diagnostics, generated, _) = Compile(PivotControls + """
            [GenerateIsotopeDescriptor(typeof(Pivot), Exclude = new[] { "Items" })]
            public partial record PivotElement : Element
            {
                public System.Collections.Generic.IReadOnlyList<object>? Items { get; init; }
                public int? SelectedIndex { get; init; }
            }
            """, "PivotElement");

        Assert.DoesNotContain("ItemsDescriptor", generated);
        Assert.DoesNotContain(diagnostics, d => d.Id == "ISOTOPEGEN1006");
    }

    [Fact]
    public void A_SelectedIndex_the_author_takes_over_is_left_to_Customize()
    {
        var (diagnostics, generated, errors) = Compile(PivotControls + """
            [GenerateIsotopeDescriptor(typeof(Pivot))]
            [WrapManual("SelectedIndex")]
            public partial record PivotElement(Element[] Items) : Element
            {
                public int? SelectedIndex { get; init; }
                public System.Action<int>? OnSelectedIndexChanged { get; init; }
                private static partial Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<PivotElement, Pivot> Customize(Isotope.UI.Core.V1Protocol.Descriptor.ControlDescriptor<PivotElement, Pivot> d)
                    => Isotope.UI.Core.V1Protocol.Descriptor.ItemsDescriptor.ControlledSelectedIndex(d, e => e.SelectedIndex is { } i ? i : default(Optional<int>), e => e.OnSelectedIndexChanged);
            }
            """, "PivotElement");

        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains("ItemsDescriptor.EditableItems(c)", generated);
        Assert.DoesNotContain("ItemsDescriptor.ControlledSelectedIndex", generated);
        Assert.Empty(errors);
    }

    // A third-party control with an object-typed content-like property, a plain string one, and a CLR-only property.
    private const string CardControl = """
        using Isotope.UI.Core;
        using Isotope.UI.Wrappers;
        namespace Probe;
        public class Card : Avalonia.Controls.Primitives.HeaderedContentControl
        {
            public static readonly Avalonia.StyledProperty<object?> FooterProperty = Avalonia.AvaloniaProperty.Register<Card, object?>(nameof(Footer));
            public object? Footer { get => GetValue(FooterProperty); set => SetValue(FooterProperty, value); }
            public static readonly Avalonia.StyledProperty<string?> TitleTextProperty = Avalonia.AvaloniaProperty.Register<Card, string?>(nameof(TitleText));
            public string? TitleText { get => GetValue(TitleTextProperty); set => SetValue(TitleTextProperty, value); }
            public Avalonia.Controls.Control? Badge { get; set; }
        }
        """;

    [Fact]
    public void A_full_wrapper_compiles_with_its_text_or_element_slots_and_fluent_modifiers()
    {
        // Upstream's #1799, #1808 and #1806 (#294): a content-like object property (Header, Footer) is a string plus an
        // element slot, whose state lives in Avalonia attached properties; the wrapper gets type-preserving modifiers,
        // except where Isotope's own assembly has a modifier of the name.
        var (diagnostics, files, errors) = CompileAll(CardControl + """
            [GenerateIsotopeWrapper(typeof(Card))]
            public partial record CardElement;
            """);
        Assert.Empty(errors);
        Assert.Contains("CardElement.Wrapper.g.cs", files);
        var (_, generated, _) = Compile(CardControl + """
            [GenerateIsotopeWrapper(typeof(Card))]
            public partial record CardElement;
            """, "CardElement");
        Assert.DoesNotContain("Microsoft.UI", generated);
        Assert.Contains("public string? Footer { get; init; }", generated);
        Assert.Contains("FooterContent", generated);
        Assert.Contains("global::Avalonia.AttachedProperty<object?> Owned", generated);
        Assert.Contains("public static partial class CardElementExtensions", generated);
        Assert.Contains("public static CardElement FooterContent(this CardElement element", generated);
        Assert.DoesNotContain("RegisterControlAssembly", generated);
        // HorizontalContentAlignment is a modifier of Isotope's: the wrapper doesn't get its own.
        Assert.Contains(diagnostics, d => d.Id == "ISOTOPEGEN022" && d.GetMessage().Contains("HorizontalContentAlignment"));
    }

    [Fact]
    public void A_full_wrapper_of_a_button_gets_a_Reactor_Command_and_another_control_does_not()
    {
        // Upstream's #1805 (#299): its ButtonBase is Avalonia's Button. The wrapper's Command replaces the button's own
        // ICommand-typed one, and the descriptor binds it; a control that isn't a button gets none.
        var (diagnostics, generated, errors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public class Pill : Avalonia.Controls.Primitives.ToggleButton { }
            [GenerateIsotopeWrapper(typeof(Pill))]
            public partial record PillElement;
            """, "PillElement");
        Assert.Empty(errors);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain("Microsoft.UI", generated);
        Assert.Contains("public global::Isotope.UI.Core.Command? Command { get; init; }", generated);
        Assert.Contains("global::Isotope.UI.Core.CommandBindings.BindCommand(", generated);
        Assert.Contains("CommandBindings.EffectiveCallback(el.OnClick, el.Command)", generated);
        Assert.DoesNotContain("ICommand", generated);
        // Isotope writes no access key, so the member's doc names what it writes.
        Assert.Contains("and its\n    /// description (as a tooltip) and accelerator are applied.</summary>", generated!.ReplaceLineEndings("\n"));

        var (_, mapped, mappedErrors) = Compile("""
            using Isotope.UI.Core;
            using Isotope.UI.Wrappers;
            namespace Probe;
            public class Pill : Avalonia.Controls.Primitives.ToggleButton { }
            [GenerateIsotopeWrapper(typeof(Pill))]
            [WrapCommand(Description = "Content")]
            public partial record PillElement;
            """, "PillElement");
        Assert.Empty(mappedErrors);
        Assert.Contains("and its\n    /// accelerator is applied.</summary>", mapped!.ReplaceLineEndings("\n"));

        var (_, card, cardErrors) = Compile(CardControl + """
            [GenerateIsotopeWrapper(typeof(Card))]
            public partial record CardElement;
            """, "CardElement");
        Assert.Empty(cardErrors);
        Assert.DoesNotContain("CommandBindings", card);
    }

    [Fact]
    public void WrapCommand_on_a_control_that_is_not_a_button_is_an_error()
    {
        var (diagnostics, _, _) = Compile(CardControl + """
            [GenerateIsotopeWrapper(typeof(Card))]
            [WrapCommand(Label = "TitleText")]
            public partial record CardElement;
            """, "CardElement");
        var error = Assert.Single(diagnostics, d => d.Id == "ISOTOPEGEN024");
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("doesn't derive from", error.GetMessage());
    }

    [Fact]
    public void Element_slots_of_a_descriptor_compile_on_Avalonia_properties()
    {
        // [WrapElementSlot] with a text property, one on a CLR-only property, and RegisterAssembly (nothing to register
        // on Avalonia) (#294).
        var (diagnostics, generated, errors) = Compile(CardControl + """
            [GenerateIsotopeDescriptor(typeof(Card), RegisterAssembly = true)]
            [WrapElementSlot("FooterContent", ControlProperty = "Footer", TextProperty = "FooterText")]
            [WrapElementSlot("BadgeContent", ControlProperty = "Badge")]
            public partial record CardElement(Element? Content = null) : Element
            {
                public string? FooterText { get; init; }
                public Element? FooterContent { get; init; }
                public Element? BadgeContent { get; init; }
            }
            """, "CardElement");
        Assert.Empty(errors);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain("Microsoft.UI", generated);
        Assert.DoesNotContain("RegisterControlAssembly", generated);
        Assert.Contains("SlotValues.ReadLocalValue(c, global::Probe.Card.FooterProperty)", generated);
    }
}
