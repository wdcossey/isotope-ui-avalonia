using Isotope.UI;
using Isotope.UI.Core;
using static Isotope.UI.Factories;

namespace Isotope.UI.Devtools.TestApp;

/// <summary>
/// The app the devtools tests start: <c>dotnet Isotope.UI.Devtools.TestApp.dll --isotope-devtools</c>, with the start-up
/// code the guide shows.
/// </summary>
public static class Program
{
    #region devtools-start
    public static int Main(string[] args)
    {
        var builder = ReactorApp.CreateDefaultAppBuilder();
        #if DEBUG
        builder.UseDevtools(); // with --isotope-devtools: headless, and an MCP server over stdin and stdout
        #endif
        return ReactorApp.Run(builder, "Devtools test app", App, args, width: 600, height: 600);
    }
    #endregion

    // The app's own console output, which devtools move to stderr: stdout is the protocol's.
    private static Element App(RenderContext ctx)
    {
        ctx.UseEffect(() => Console.WriteLine("Devtools test app rendered"), []);
        return TestComponents.Root(ctx);
    }
}

/// <summary>The app's components: a control of each kind the tools drive, each with an automation id.</summary>
public static class TestComponents
{
    public static Element Root(RenderContext ctx) => VStack(
        Component(Counter),
        Component(Form),
        Component(Choices),
        Component(Rows));

    #region devtools-counter
    public static Element Counter(RenderContext ctx)
    {
        var (count, setCount) = ctx.UseState(0);
        return HStack(
            TextBlock($"Clicked {count} times").AutomationId("count"),
            Button("Increment", () => setCount(count + 1)).AutomationId("increment"));
    }
    #endregion

    public static Element Form(RenderContext ctx)
    {
        var (name, setName) = ctx.UseState("");
        var (agreed, setAgreed) = ctx.UseState(false);
        return VStack(
            TextBox(name, setName).AutomationId("name"),
            TextBlock($"Hello, {name}").AutomationId("greeting"),
            CheckBox(agreed, setAgreed, "Agree").AutomationId("agree"),
            TextBlock(agreed ? "Agreed" : "Not agreed").AutomationId("agreement"));
    }

    public static readonly string[] Fruit = ["Apples", "Pears", "Plums"];
    public static readonly string[] Sizes = ["Small", "Medium", "Large"];

    public static Element Choices(RenderContext ctx)
    {
        var (fruit, setFruit) = ctx.UseState(0);
        var (size, setSize) = ctx.UseState(0);
        return HStack(
            ListBox(Fruit, fruit, setFruit).AutomationId("fruit"),
            ComboBox(Sizes, size, setSize).AutomationId("size"),
            TextBlock($"{Fruit[fruit]}, {Sizes[size]}").AutomationId("choice"));
    }

    public static Element Rows(RenderContext ctx) =>
        ScrollViewer(VStack([.. Enumerable.Range(0, 30).Select(i => (Element?)TextBlock($"Row {i}").Height(30))]))
            .Height(120).AutomationId("rows");
}
